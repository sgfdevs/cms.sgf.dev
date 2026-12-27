using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Encodings.Web;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SgfDevs.Members;
using SgfDevs.Models;
using Umbraco.Cms.Core.Configuration.Models;
using Umbraco.Cms.Core.Mail;
using Umbraco.Cms.Core.Mapping;
using Umbraco.Cms.Core.Models.Email;
using Umbraco.Cms.Core.Security;
using Umbraco.Cms.Core.Services;

namespace SgfDevs.Controllers;

[ApiController]
[Route("api/account")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[AutoValidateAntiforgeryToken]
public class PasswordRecoveryController(
    IMemberManager members,
    IEmailSender emailSender,
    IOptions<GlobalSettings> globalSettings,
    PasswordResetPageResolver resetPages,
    ILogger<PasswordRecoveryController> logger) : ControllerBase
{
    private const string InvalidLink = "This reset link is invalid or has expired.";

    [HttpPost("forgot-password")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> ForgotPassword([FromBody] ForgotPasswordModel model)
    {
        var from = globalSettings.Value.Smtp?.From;
        if (!emailSender.IsEmailConfigured() || string.IsNullOrWhiteSpace(from))
        {
            return RecoveryUnavailable();
        }

        var resetPage = await resetPages.ResolveAsync();
        if (resetPage == null)
        {
            return RecoveryUnavailable();
        }

        await SendResetEmailAsync(model.Email, from, resetPage);
        return NoContent();
    }

    [HttpPost("reset-password")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> ResetPassword([FromBody] ResetPasswordModel model,
        [FromServices] IOptions<MemberPasswordConfigurationSettings> passwordSettings,
        [FromServices] IMemberService memberService,
        [FromServices] IUmbracoMapper mapper)
    {
        var identity = await members.FindByIdAsync(model.MemberId);
        var member = await MemberAccess.GetFreshIdentityAsync(memberService, mapper, identity);
        if (member == null)
        {
            return ResetFailure(InvalidLink);
        }

        var result = await members.ResetPasswordAsync(member, model.Token, model.Password);
        if (!result.Succeeded)
        {
            return ResetFailure(ResetError(result, passwordSettings.Value.RequiredLength));
        }

        // Umbraco's member store reports success even when a saving notification cancels the update.
        var saved = await MemberAccess.GetFreshIdentityAsync(memberService, mapper, member);
        if (!MemberAccess.MatchesStoredMember(member, saved))
        {
            return ResetFailure(InvalidLink);
        }

        return NoContent();
    }

    private ActionResult ResetFailure(string message)
    {
        ModelState.AddModelError(string.Empty, message);
        return ValidationProblem();
    }

    internal static string ResetError(IdentityResult result, int requiredLength)
    {
        var tooShort = new IdentityErrorDescriber().PasswordTooShort(requiredLength);
        if (result.Errors.Any(error => error.Code == tooShort.Code))
        {
            return tooShort.Description;
        }

        return InvalidLink;
    }

    private ActionResult RecoveryUnavailable()
    {
        ModelState.AddModelError(string.Empty, "Password reset is unavailable right now.");
        return ValidationProblem();
    }

    private async Task SendResetEmailAsync(string email, string from, Uri resetPage)
    {
        var member = await members.FindByEmailAsync(email);
        if (member is not { IsApproved: true, IsExternalOnly: false } || string.IsNullOrWhiteSpace(member.Email))
        {
            return;
        }

        try
        {
            var token = await members.GeneratePasswordResetTokenAsync(member);
            var message = ResetEmail(from, member, resetPage, token);
            await emailSender.SendAsync(message, "PasswordReset", enableNotification: true,
                expires: globalSettings.Value.Smtp?.EmailExpiration);
        }
        catch (Exception)
        {
            logger.LogError("Failed to send a password reset email.");
        }
    }

    internal static EmailMessage ResetEmail(string from, MemberIdentityUser member, Uri resetPage, string token)
    {
        var link = QueryHelpers.AddQueryString(resetPage.AbsoluteUri, new Dictionary<string, string?>
        {
            ["memberId"] = member.Id,
            ["token"] = token
        });

        var name = HtmlEncoder.Default.Encode(member.Name ?? string.Empty);
        var href = HtmlEncoder.Default.Encode(link);
        const string subject = "Reset your Springfield Devs password";
        var body = $"<p>Hi {name},</p><p>Someone requested a password reset for your Springfield Devs account.</p>" +
            $"<p>If that was you, use the link below to choose a new password:</p><p><a href=\"{href}\">Reset your password</a></p>" +
            "<p>If you did not request this, you can ignore this email.</p>";
        return new EmailMessage(from, member.Email, subject, body, true);
    }
}
