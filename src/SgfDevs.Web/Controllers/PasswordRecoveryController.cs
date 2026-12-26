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
using SgfDevs.Configuration;
using SgfDevs.Models;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Configuration.Models;
using Umbraco.Cms.Core.Mail;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Models.Email;
using Umbraco.Cms.Core.Models.PublishedContent;
using Umbraco.Cms.Core.PublishedCache;
using Umbraco.Cms.Core.Routing;
using Umbraco.Cms.Core.Scoping;
using Umbraco.Cms.Core.Security;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Core.Services.Navigation;
using Home = Umbraco.Cms.Web.Common.PublishedModels.Home;
using ResetPasswordPage = Umbraco.Cms.Web.Common.PublishedModels.ResetPassword;

namespace SgfDevs.Controllers;

[ApiController]
[Route("api/account")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[AutoValidateAntiforgeryToken]
public class PasswordRecoveryController(
    IMemberManager members,
    IEmailSender emailSender,
    IOptions<GlobalSettings> globalSettings,
    IOptions<SiteFeaturesOptions> site,
    IDocumentNavigationQueryService navigation,
    IDocumentCacheService documents,
    IPublishedUrlProvider urls,
    ILogger<PasswordRecoveryController> logger) : ControllerBase
{
    private const string InvalidLink = "This reset link is invalid or has expired.";

    [HttpPost("forgot-password")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> ForgotPassword([FromBody] ForgotPasswordModel model)
    {
        var from = globalSettings.Value.Smtp?.From;
        var origin = PublicOrigin(site.Value.PublicOrigin);
        if (!emailSender.IsEmailConfigured() || string.IsNullOrWhiteSpace(from) || origin == null)
        {
            return RecoveryUnavailable();
        }

        var resetPage = await FindResetPageAsync(origin);
        if (resetPage == null)
        {
            return RecoveryUnavailable();
        }

        Response.OnCompleted(() => SendResetEmailAsync(model.Email, from, resetPage));
        return NoContent();
    }

    [HttpPost("reset-password")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> ResetPassword([FromBody] ResetPasswordModel model,
        [FromServices] IOptions<MemberPasswordConfigurationSettings> passwordSettings,
        [FromServices] ICoreScopeProvider scopes,
        [FromServices] IMemberService memberService)
    {
        using var scope = scopes.CreateCoreScope(repositoryCacheMode: RepositoryCacheMode.None);
        scope.EagerWriteLock(Constants.Locks.MemberTree);

        var member = await members.FindByIdAsync(model.MemberId);
        if (member is not { IsApproved: true })
        {
            return ResetFailure(InvalidLink);
        }

        // Umbraco's key query bypasses the ID cache used by the identity store.
        var current = await memberService.GetByKeysAsync([member.Key]);
        if (!MatchesStoredMember(member, current.SingleOrDefault()))
        {
            return ResetFailure(InvalidLink);
        }

        var result = await members.ResetPasswordAsync(member, model.Token, model.Password);
        if (!result.Succeeded)
        {
            return ResetFailure(ResetError(result, passwordSettings.Value.RequiredLength));
        }

        var saved = await memberService.GetByKeysAsync([member.Key]);
        if (!MatchesStoredMember(member, saved.SingleOrDefault()))
        {
            return ResetFailure(InvalidLink);
        }

        var completed = scope.Complete();
        if (!completed)
        {
            return ResetFailure(InvalidLink);
        }

        return NoContent();
    }

    internal static bool MatchesStoredMember(MemberIdentityUser member, IMember? stored)
    {
        if (stored is not { IsApproved: true } || stored.SecurityStamp != member.SecurityStamp)
        {
            return false;
        }

        // Umbraco derives the token stamp from the password hash when no stamp is stored.
        return !string.IsNullOrWhiteSpace(stored.SecurityStamp) || stored.RawPasswordValue == member.PasswordHash;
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

    internal static Uri? PublicOrigin(string? value)
    {
        Uri.TryCreate(value, UriKind.Absolute, out var origin);
        if (origin == null || !origin.IsWellFormedOriginalString())
        {
            return null;
        }

        var localHttp = origin.Scheme == Uri.UriSchemeHttp && origin.IsLoopback;
        if (origin.Scheme != Uri.UriSchemeHttps && !localHttp)
        {
            return null;
        }

        var configured = origin.OriginalString;
        if (configured.EndsWith('/'))
        {
            configured = configured[..^1];
        }

        var authority = origin.GetComponents(UriComponents.SchemeAndServer, UriFormat.UriEscaped);
        var withPort = origin.GetComponents(UriComponents.SchemeAndServer | UriComponents.StrongPort, UriFormat.UriEscaped);
        if (!configured.Equals(authority, StringComparison.OrdinalIgnoreCase) &&
            !configured.Equals(withPort, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return origin;
    }

    private async Task<Uri?> FindResetPageAsync(Uri origin)
    {
        var foundRoots = navigation.TryGetRootKeysOfType(Home.ModelTypeAlias, out var rootKeys);
        if (!foundRoots)
        {
            return null;
        }

        var roots = await documents.GetByKeysAsync(rootKeys.ToArray(), preview: false);
        var home = roots.OfType<Home>().FirstOrDefault();
        if (home == null)
        {
            return null;
        }

        var foundPages = navigation.TryGetDescendantsKeysOfType(home.Key, ResetPasswordPage.ModelTypeAlias, out var keys);
        if (!foundPages)
        {
            return null;
        }

        var pages = await documents.GetByKeysAsync(keys.ToArray(), preview: false);
        var page = pages.OfType<ResetPasswordPage>().FirstOrDefault();
        if (page == null)
        {
            return null;
        }

        var path = urls.GetUrl(page, UrlMode.Relative, current: origin);
        return ResetPageUrl(origin, path);
    }

    internal static Uri? ResetPageUrl(Uri origin, string? path)
    {
        if (string.IsNullOrEmpty(path) || !path.StartsWith('/') || path.StartsWith("//", StringComparison.Ordinal) ||
            path.Contains('\\') || path.Any(char.IsControl))
        {
            return null;
        }

        Uri.TryCreate(origin, path, out var page);
        if (page == null || !origin.IsBaseOf(page) || page.AbsolutePath.StartsWith("//", StringComparison.Ordinal))
        {
            return null;
        }

        var query = QueryHelpers.ParseQuery(page.Query);
        if (query.ContainsKey("memberId") || query.ContainsKey("token"))
        {
            return null;
        }

        return page;
    }

    private async Task SendResetEmailAsync(string email, string from, Uri resetPage)
    {
        try
        {
            var member = await members.FindByEmailAsync(email);
            if (member is not { IsApproved: true } || string.IsNullOrWhiteSpace(member.Email))
            {
                return;
            }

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
