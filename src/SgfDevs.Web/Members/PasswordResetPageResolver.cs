using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;
using SgfDevs.Configuration;
using SgfDevs.Extensions;
using Umbraco.Cms.Core.Models.PublishedContent;
using Umbraco.Cms.Core.PublishedCache;
using Umbraco.Cms.Core.Routing;
using Umbraco.Cms.Core.Services.Navigation;
using ResetPasswordPage = Umbraco.Cms.Web.Common.PublishedModels.ResetPassword;

namespace SgfDevs.Members;

public sealed class PasswordResetPageResolver(
    IOptions<SiteFeaturesOptions> site,
    IDocumentNavigationQueryService navigation,
    IDocumentCacheService documents,
    IPublishedUrlProvider urls)
{
    public async Task<Uri?> ResolveAsync()
    {
        var origin = PublicOrigin(site.Value.PublicOrigin);
        if (origin == null)
        {
            return null;
        }

        var pages = await documents.GetHomeDescendantsAsync(navigation, ResetPasswordPage.ModelTypeAlias);
        var page = pages?.OfType<ResetPasswordPage>().FirstOrDefault();
        if (page == null)
        {
            return null;
        }

        var path = urls.GetUrl(page, UrlMode.Relative, current: origin);
        return ResetPageUrl(origin, path);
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
}
