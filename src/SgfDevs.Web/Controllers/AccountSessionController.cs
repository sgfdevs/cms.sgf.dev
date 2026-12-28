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
        if (!MemberAccess.CanUseSession(member))
        {
            return LoginError(identity switch
            {
                null => "member_not_found",
                { IsExternalOnly: true } => "external_only",
                _ when member == null => "fresh_identity_unavailable",
                _ => "session_ineligible"
            });
        }

        if (!string.Equals(member.UserName, username, StringComparison.OrdinalIgnoreCase))
        {
            return LoginError("username_mismatch");
        }

        var result = await signIn.PasswordSignInAsync(
            member, request.Password, isPersistent: true, lockoutOnFailure: false);
        if (!result.Succeeded)
        {
            return LoginError(result switch
            {
                { IsLockedOut: true } => "sign_in_locked_out",
                { IsNotAllowed: true } => "sign_in_not_allowed",
                { RequiresTwoFactor: true } => "sign_in_requires_two_factor",
                _ => "sign_in_failed"
            });
        }

        MemberLoginLog.Write(logger, "success", HttpContext.TraceIdentifier);
        return NoContent();
    }

    private ActionResult LoginError(string outcome)
    {
        MemberLoginLog.Write(logger, outcome, HttpContext.TraceIdentifier);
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
