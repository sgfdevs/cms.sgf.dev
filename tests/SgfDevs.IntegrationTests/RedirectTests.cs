using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Skybrud.Umbraco.Redirects.Models;
using Skybrud.Umbraco.Redirects.Services;
using Xunit;

namespace SgfDevs.IntegrationTests;

[Collection<CmsCollection>]
public sealed class RedirectTests(CmsFixture cms)
{
    [Fact]
    public async Task ShortcutsPreferHomeAndFallBackToMatchingGlobalRedirects()
    {
        using var client = cms.CreateClient();
        var token = TestContext.Current.CancellationToken;
        const string content = "/umbraco/delivery/api/v2/content?filter=contentType:home,about";
        var result = await client.GetFromJsonAsync<JsonElement>(content, token);
        var items = result.GetProperty("items").EnumerateArray();
        var home = Assert.Single(items, item => item.GetProperty("contentType").GetString() == "home");
        var about = Assert.Single(items, item => item.GetProperty("contentType").GetString() == "about");
        var aboutPath = about.GetProperty("route").GetProperty("path").GetString();

        var redirects = cms.Services.GetRequiredService<IRedirectsService>();
        var path = $"/shortcut-{Guid.NewGuid():N}";

        // Outside an Umbraco context, Skybrud keeps the old URL until the request resolves the content key.
        redirects.AddRedirect(new AddRedirectOptions
        {
            OriginalUrl = path,
            RootNodeKey = home.GetProperty("id").GetGuid(),
            Type = RedirectType.Temporary,
            Destination = new RedirectDestination
            {
                Type = RedirectDestinationType.Content,
                Key = about.GetProperty("id").GetGuid(),
                Url = "/former-location/"
            }
        });
        redirects.AddRedirect(new AddRedirectOptions
        {
            OriginalUrl = path,
            RootNodeKey = Guid.Empty,
            Type = RedirectType.Permanent,
            ForwardQueryString = true,
            Destination = new RedirectDestination
            {
                Type = RedirectDestinationType.Url,
                Key = Guid.Empty,
                Url = "https://example.test/signup",
                Query = "event=9",
                Fragment = "#details"
            }
        });

        const string endpoint = "/api/redirects/resolve";
        using var local = await client.PostAsJsonAsync(endpoint, new { path, query = "" }, token);
        Assert.Equal(HttpStatusCode.OK, local.StatusCode);
        Assert.True(local.Headers.CacheControl?.NoStore);
        var page = await local.Content.ReadFromJsonAsync<JsonElement>(token);
        Assert.Equal(aboutPath, page.GetProperty("location").GetString());
        Assert.False(page.GetProperty("permanent").GetBoolean());

        using var global = await client.PostAsJsonAsync(endpoint, new { path, query = "?src=a%2Fb" }, token);
        Assert.Equal(HttpStatusCode.OK, global.StatusCode);
        Assert.True(global.Headers.CacheControl?.NoStore);
        var external = await global.Content.ReadFromJsonAsync<JsonElement>(token);
        Assert.Equal("https://example.test/signup?event=9&src=a%2Fb#details", external.GetProperty("location").GetString());
        Assert.True(external.GetProperty("permanent").GetBoolean());

        using var miss = await client.PostAsJsonAsync(endpoint, new { path = $"{path}-missing", query = "" }, token);
        Assert.Equal(HttpStatusCode.NoContent, miss.StatusCode);
        Assert.True(miss.Headers.CacheControl?.NoStore);

        var reservedPath = $"/UmBrAcO{path}";
        redirects.AddRedirect(new AddRedirectOptions
        {
            OriginalUrl = reservedPath,
            RootNodeKey = Guid.Empty,
            Type = RedirectType.Permanent,
            Destination = new RedirectDestination
            {
                Type = RedirectDestinationType.Url,
                Key = Guid.Empty,
                Url = "https://example.test/signup"
            }
        });

        using var reserved = await client.PostAsJsonAsync(endpoint, new { path = reservedPath, query = "" }, token);
        Assert.Equal(HttpStatusCode.NoContent, reserved.StatusCode);
    }
}
