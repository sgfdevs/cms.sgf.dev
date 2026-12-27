using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Umbraco.Cms.Core.Models.PublishedContent;
using Umbraco.Cms.Core.PublishedCache;
using Umbraco.Cms.Core.Services.Navigation;
using Home = Umbraco.Cms.Web.Common.PublishedModels.Home;

namespace SgfDevs.Extensions;

internal static class DocumentCacheExtensions
{
    public static async Task<Home?> GetPublishedHomeAsync(
        this IDocumentCacheService documents, IDocumentNavigationQueryService navigation)
    {
        var foundRoots = navigation.TryGetRootKeysOfType(Home.ModelTypeAlias, out var roots);
        if (!foundRoots)
        {
            return null;
        }

        var published = await documents.GetByKeysAsync(roots.ToArray(), preview: false);
        return published.OfType<Home>().FirstOrDefault();
    }

    public static async Task<IEnumerable<IPublishedContent>?> GetHomeDescendantsAsync(
        this IDocumentCacheService documents, IDocumentNavigationQueryService navigation, string contentTypeAlias)
    {
        var home = await documents.GetPublishedHomeAsync(navigation);
        if (home == null)
        {
            return null;
        }

        var foundDescendants = navigation.TryGetDescendantsKeysOfType(home.Key, contentTypeAlias, out var keys);
        if (!foundDescendants)
        {
            return null;
        }

        return await documents.GetByKeysAsync(keys.ToArray(), preview: false);
    }
}
