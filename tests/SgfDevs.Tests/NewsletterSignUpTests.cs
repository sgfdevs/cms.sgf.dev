using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using SgfDevs.Newsletter;
using SGFDevs.Controllers;
using Xunit;

namespace SgfDevs.Tests;

public class NewsletterSignUpTests
{
    private const string Email = "reader@example.test";
    private const string Endpoint = "https://newsletter.example.test/subscribe";
    private const string ListId = "newsletter-list";

    [Theory]
    [InlineData(null, "{\"data\":true}")]
    [InlineData("", "{\"Data\":true}")]
    public async Task AcceptedSignupPostsTheEmailAndConfiguredList(string? honeypot, string body)
    {
        using var provider = new NewsletterProvider(HttpStatusCode.OK, body);
        var controller = CreateController(provider);

        var result = await controller.NewsletterSignUp(Email, honeypot);

        Assert.IsType<OkResult>(result);
        Assert.Equal(nameof(NewsletterHelper), provider.ClientName);
        Assert.Equal(HttpMethod.Post, provider.Method);
        Assert.Equal(new Uri(Endpoint), provider.RequestUri);
        var payload = JsonElement.Parse(provider.Payload!);
        Assert.Equal(2, payload.GetPropertyCount());
        Assert.Equal(Email, payload.GetProperty("email").GetString());
        Assert.Equal(ListId, Assert.Single(payload.GetProperty("list_uuids").EnumerateArray()).GetString());
    }

    [Fact]
    public async Task FilledHoneypotReturnsSuccessWithoutContactingTheProvider()
    {
        using var provider = new NewsletterProvider();
        var controller = CreateController(provider);

        var result = await controller.NewsletterSignUp(Email, honeypot: "filled");

        Assert.IsType<OkResult>(result);
        Assert.Null(provider.Method);
    }

    [Theory]
    [InlineData(null, ListId)]
    [InlineData(Endpoint, " ")]
    public async Task IncompleteConfigurationReturnsUnavailableWithoutSending(string? endpoint, string? listId)
    {
        using var provider = new NewsletterProvider();
        var controller = CreateController(provider, endpoint, listId);

        var result = await controller.NewsletterSignUp(Email, honeypot: null);

        Assert.Equal(StatusCodes.Status503ServiceUnavailable, Assert.IsType<ObjectResult>(result).StatusCode);
        Assert.Null(provider.Method);
    }

    [Theory]
    [InlineData(HttpStatusCode.TemporaryRedirect, "{\"data\":true}")]
    [InlineData(HttpStatusCode.PermanentRedirect, "{\"data\":true}")]
    [InlineData(HttpStatusCode.BadRequest, "{\"data\":true}")]
    [InlineData(HttpStatusCode.OK, "{\"data\":false}")]
    [InlineData(HttpStatusCode.OK, "{}")]
    [InlineData(HttpStatusCode.OK, "not JSON")]
    [InlineData(HttpStatusCode.NoContent, "")]
    [InlineData(null, "")]
    public async Task FailedOrUnconfirmedSignupReturnsUnavailable(HttpStatusCode? status, string body)
    {
        using var provider = new NewsletterProvider(status, body);
        var controller = CreateController(provider);

        var result = await controller.NewsletterSignUp(Email, honeypot: null);

        Assert.Equal(StatusCodes.Status503ServiceUnavailable, Assert.IsType<ObjectResult>(result).StatusCode);
        Assert.Equal(HttpMethod.Post, provider.Method);
    }

    private static NewsletterController CreateController(IHttpClientFactory provider, string? endpoint = Endpoint, string? listId = ListId)
    {
        var configuration = new ConfigurationManager
        {
            ["SGFDevs:NewsletterEndpoint"] = endpoint,
            ["SGFDevs:NewsletterListId"] = listId
        };
        var helper = new NewsletterHelper(configuration, provider);

        return new NewsletterController(helper);
    }

    private sealed class NewsletterProvider(HttpStatusCode? status = null, string body = "") : HttpMessageHandler, IHttpClientFactory
    {
        public string? ClientName { get; private set; }
        public HttpMethod? Method { get; private set; }
        public Uri? RequestUri { get; private set; }
        public string? Payload { get; private set; }

        public HttpClient CreateClient(string name)
        {
            ClientName = name;
            return new HttpClient(this, disposeHandler: false);
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Method = request.Method;
            RequestUri = request.RequestUri;
            Payload = await request.Content!.ReadAsStringAsync(cancellationToken);
            if (status == null)
            {
                throw new HttpRequestException();
            }

            return new HttpResponseMessage(status.Value) { Content = new StringContent(body) };
        }
    }
}
