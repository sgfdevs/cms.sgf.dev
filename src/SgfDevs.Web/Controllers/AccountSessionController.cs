using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using SgfDevs.Members;
using SGFDevs.ViewModels;
using Umbraco.Cms.Core.Mapping;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Security;
using Umbraco.Cms.Core.Services;

namespace SGFDevs.Controllers;

[ApiController]
[Route("api/account")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[AutoValidateAntiforgeryToken]
public class AccountSessionController(
    IMemberManager members,
    IMemberService memberService,
    IUmbracoMapper mapper,
    SignInManager<MemberIdentityUser> signIn,
    IAntiforgery antiforgery,
    ILogger<AccountSessionController> logger) : ControllerBase
{
    [HttpGet("session")]
    public async Task<MemberSession> Session()
    {
        var member = await GetSessionMemberOrClearCookieAsync();
        if (member == null)
        {
            return new MemberSession();
        }

        return new MemberSession { Name = member.Name, RequestToken = GetRequestToken() };
    }

    [HttpGet("antiforgery")]
    public AccountAntiforgeryToken Antiforgery() => new(GetRequestToken());

    [HttpPost("login")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> Login([FromBody] MemberLoginRequest request)
    {
        var username = request.Username.Trim();
        var identity = await members.FindByNameAsync(username);
        var member = await MemberAccess.GetFreshIdentityAsync(memberService, mapper, identity);
        if (identity == null)
        {
            return LoginError("Member not found");
        }

        if (!MemberAccess.CanUseSession(member))
        {
            return LoginError("Member not eligible for a session");
        }

        if (!string.Equals(member.UserName, username, StringComparison.OrdinalIgnoreCase))
        {
            return LoginError("Username mismatch");
        }

        var result = await signIn.PasswordSignInAsync(
            member, request.Password, isPersistent: true, lockoutOnFailure: false);
        if (!result.Succeeded)
        {
            return LoginError(result switch
            {
                { IsLockedOut: true } => "Member locked out",
                { IsNotAllowed: true } => "Sign-in not allowed",
                { RequiresTwoFactor: true } => "Two-factor authentication required",
                _ => "Sign-in failed"
            });
        }

        return NoContent();
    }

    private ActionResult LoginError(string reason)
    {
        logger.LogInformation("Member login failed: {Reason}", reason);

        ModelState.AddModelError(string.Empty, "Unable to log in.");
        return ValidationProblem(ModelState);
    }

    [HttpPost("logout")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Logout()
    {
        var member = await GetSessionMemberOrClearCookieAsync();
        if (member == null)
        {
            return Unauthorized();
        }

        await signIn.SignOutAsync();

        return NoContent();
    }

    private async Task<IMember?> GetSessionMemberOrClearCookieAsync()
    {
        if (!members.IsLoggedIn())
        {
            return null;
        }

        var identity = await members.GetCurrentMemberAsync();
        var member = await MemberAccess.GetSessionMemberAsync(memberService, mapper, identity?.Key);
        if (member == null)
        {
            // Umbraco's full sign-out also writes the security stamp using the cached identity.
            await HttpContext.SignOutAsync(IdentityConstants.ApplicationScheme);
        }

        return member;
    }

    private string GetRequestToken()
    {
        var tokens = antiforgery.GetAndStoreTokens(HttpContext);
        return tokens.RequestToken ?? throw new InvalidOperationException();
    }
}
