using System;
using System.Linq;
using System.Threading.Tasks;
using System.Web;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using SGFDevs.ViewModels;
using Skybrud.Umbraco.Redirects.Exceptions;
using Skybrud.Umbraco.Redirects.Models;
using Skybrud.Umbraco.Redirects.Services;
using Umbraco.Cms.Core.PublishedCache;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Core.Services.Navigation;
using Umbraco.Cms.Core.Web;
using Home = Umbraco.Cms.Web.Common.PublishedModels.Home;

namespace SGFDevs.Controllers;

[ApiController]
public sealed class RedirectsController(
    IDocumentNavigationQueryService navigation,
    IDocumentCacheService documents,
    IUmbracoContextFactory contexts,
    IPublicAccessService publicAccess,
    IRedirectsService redirects) : ControllerBase
{
    [HttpPost("api/redirects/resolve")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable, "application/problem+json")]
    public async Task<ActionResult<RedirectResponse>> Resolve([FromBody] RedirectRequest request)
    {
        Response.Headers.CacheControl = "private, no-store";

        var inbound = GetInboundUri(request);
        if (inbound == null)
        {
            return NoContent();
        }

        // Match Skybrud's GetRedirectByUri parsing without using the CMS host to pick a root.
        var decodedPath = HttpUtility.UrlDecode(inbound.AbsolutePath);
        if (!Url.IsLocalUrl(decodedPath) || decodedPath.Contains('\\') ||
            new PathString(decodedPath).StartsWithSegments("/umbraco"))
        {
            return NoContent();
        }

        using var context = contexts.EnsureUmbracoContext();
        if (context.UmbracoContext.InPreviewMode)
        {
            return NoContent();
        }

        var foundRoots = navigation.TryGetRootKeysOfType(Home.ModelTypeAlias, out var roots);
        if (!foundRoots)
        {
            return Problem(statusCode: StatusCodes.Status503ServiceUnavailable);
        }

        var published = await documents.GetByKeysAsync(roots.ToArray(), preview: false);
        var home = published.OfType<Home>().FirstOrDefault();
        if (home == null)
        {
            return Problem(statusCode: StatusCodes.Status503ServiceUnavailable);
        }

        if (publicAccess.IsProtected(home.Path).Success)
        {
            return NoContent();
        }

        var lookupQuery = inbound.PathAndQuery.Split('?').Skip(1).FirstOrDefault();
        IRedirect? redirect;
        try
        {
            redirect = redirects.GetRedirectByPathAndQuery(home.Key, decodedPath, lookupQuery);
        }
        catch (RedirectsException)
        {
            // Skybrud throws during lookup when the stored destination type is unknown.
            return NoContent();
        }

        if (string.IsNullOrWhiteSpace(redirect?.Destination?.Url) ||
            !Enum.IsDefined(redirect.Destination.Type))
        {
            return NoContent();
        }

        var location = redirects.GetDestinationUrl(redirect, inbound);
        if (!IsSafeDestination(location, inbound))
        {
            return NoContent();
        }

        return new RedirectResponse(location, redirect.IsPermanent);
    }

    private Uri? GetInboundUri(RedirectRequest request)
    {
        var (path, query) = request;
        if (string.IsNullOrEmpty(path) || !path.StartsWith('/') || !Url.IsLocalUrl(path) ||
            path.AsSpan().ContainsAny('?', '#', '\\'))
        {
            return null;
        }

        if (query == null || (query.Length > 0 && !query.StartsWith('?')) ||
            query.Contains('#') || query.Any(char.IsControl))
        {
            return null;
        }

        Uri.TryCreate($"https://redirect.invalid{path}{query}", UriKind.Absolute, out var inbound);
        return inbound;
    }

    private bool IsSafeDestination(string location, Uri inbound)
    {
        if (string.IsNullOrWhiteSpace(location) || location != location.Trim() ||
            location.Contains('\\') || location.Any(char.IsControl))
        {
            return false;
        }

        if (location.StartsWith('/'))
        {
            Uri.TryCreate(inbound, location, out var local);
            return Url.IsLocalUrl(location) && local != null && Url.IsLocalUrl(local.AbsolutePath);
        }

        Uri.TryCreate(location, UriKind.Absolute, out var uri);
        return uri != null && uri.Scheme is "http" or "https" && uri.UserInfo.Length == 0;
    }
}
