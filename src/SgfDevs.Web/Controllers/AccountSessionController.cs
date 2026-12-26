using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using SGFDevs.ViewModels;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Security;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Web.Common.Security;

namespace SGFDevs.Controllers;

[ApiController]
[Route("api/account")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[AutoValidateAntiforgeryToken]
public class AccountSessionController(
    IMemberManager members,
    IMemberService memberService,
    IMemberSignInManager signIn,
    IAntiforgery antiforgery) : ControllerBase
{
    [HttpGet("session")]
    public async Task<MemberSession> Session()
    {
        var member = await GetCurrentMemberAsync();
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
        var identity = await members.FindByNameAsync(request.Username.Trim());
        var member = await GetApprovedMemberAsync(identity);
        if (member != null)
        {
            var result = await signIn.PasswordSignInAsync(
                request.Username, request.Password, isPersistent: true, lockoutOnFailure: false);

            if (result.Succeeded)
            {
                return NoContent();
            }
        }

        ModelState.AddModelError(string.Empty, "Unable to log in.");
        return ValidationProblem(ModelState);
    }

    [HttpPost("logout")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Logout()
    {
        var member = await GetCurrentMemberAsync();
        if (member == null)
        {
            return Unauthorized();
        }

        await signIn.SignOutAsync();
        return NoContent();
    }

    private async Task<IMember?> GetCurrentMemberAsync()
    {
        if (!members.IsLoggedIn())
        {
            return null;
        }

        var identity = await members.GetCurrentMemberAsync();
        var member = await GetApprovedMemberAsync(identity);
        if (member == null)
        {
            // Umbraco's full sign-out also writes the security stamp using the cached identity.
            await HttpContext.SignOutAsync(IdentityConstants.ApplicationScheme);
        }

        return member;
    }

    private async Task<IMember?> GetApprovedMemberAsync(MemberIdentityUser? identity)
    {
        if (identity == null)
        {
            return null;
        }

        var matches = await memberService.GetByKeysAsync([identity.Key]);
        return matches.SingleOrDefault(member => member.IsApproved && !member.IsLockedOut);
    }

    private string GetRequestToken()
    {
        var tokens = antiforgery.GetAndStoreTokens(HttpContext);
        return tokens.RequestToken ?? throw new InvalidOperationException();
    }
}
