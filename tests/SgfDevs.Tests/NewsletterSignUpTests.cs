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
        var provider = new NewsletterProvider(HttpStatusCode.OK, body);
        using var client = new HttpClient(provider);
        var controller = CreateController(client);

        var result = await controller.NewsletterSignUp(Email, honeypot);

        Assert.IsType<OkResult>(result);
        Assert.NotNull(provider.Request);
        Assert.Equal(HttpMethod.Post, provider.Request.Method);
        Assert.Equal(new Uri(Endpoint), provider.Request.RequestUri);

        var requestBody = await provider.Request.Content!.ReadAsStringAsync(TestContext.Current.CancellationToken);
        var payload = JsonElement.Parse(requestBody);
        Assert.Equal(2, payload.GetPropertyCount());
        Assert.Equal(Email, payload.GetProperty("email").GetString());
        Assert.Equal(ListId, Assert.Single(payload.GetProperty("list_uuids").EnumerateArray()).GetString());
    }

    [Fact]
    public async Task FilledHoneypotReturnsSuccessWithoutContactingTheProvider()
    {
        var provider = new NewsletterProvider();
        using var client = new HttpClient(provider);
        var controller = CreateController(client);

        var result = await controller.NewsletterSignUp(Email, honeypot: "filled");

        Assert.IsType<OkResult>(result);
        Assert.Null(provider.Request);
    }

    [Theory]
    [InlineData(null, ListId)]
    [InlineData(Endpoint, " ")]
    public async Task IncompleteConfigurationReturnsUnavailableWithoutSending(string? endpoint, string? listId)
    {
        var provider = new NewsletterProvider();
        using var client = new HttpClient(provider);
        var controller = CreateController(client, endpoint, listId);

        var result = await controller.NewsletterSignUp(Email, honeypot: null);

        Assert.Equal(StatusCodes.Status503ServiceUnavailable, Assert.IsType<ObjectResult>(result).StatusCode);
        Assert.Null(provider.Request);
    }

    [Theory]
    [InlineData(HttpStatusCode.TemporaryRedirect, "{\"data\":true}")]
    [InlineData(HttpStatusCode.BadRequest, "{\"data\":true}")]
    [InlineData(HttpStatusCode.OK, "{\"data\":false}")]
    [InlineData(HttpStatusCode.OK, "{}")]
    [InlineData(HttpStatusCode.OK, "not JSON")]
    [InlineData(HttpStatusCode.NoContent, "")]
    [InlineData(null, "")]
    public async Task FailedOrUnconfirmedSignupReturnsUnavailable(HttpStatusCode? status, string body)
    {
        var provider = new NewsletterProvider(status, body);
        using var client = new HttpClient(provider);
        var controller = CreateController(client);

        var result = await controller.NewsletterSignUp(Email, honeypot: null);

        Assert.Equal(StatusCodes.Status503ServiceUnavailable, Assert.IsType<ObjectResult>(result).StatusCode);
        Assert.Equal(HttpMethod.Post, provider.Request?.Method);
    }

    private static NewsletterController CreateController(HttpClient client, string? endpoint = Endpoint, string? listId = ListId)
    {
        var configuration = new ConfigurationManager
        {
            ["SGFDevs:NewsletterEndpoint"] = endpoint,
            ["SGFDevs:NewsletterListId"] = listId
        };
        var helper = new NewsletterHelper(client, configuration);

        return new NewsletterController(helper);
    }

    private sealed class NewsletterProvider(HttpStatusCode? status = null, string body = "") : HttpMessageHandler
    {
        public HttpRequestMessage? Request { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Request = request;
            if (status == null)
            {
                throw new HttpRequestException();
            }

            return Task.FromResult(new HttpResponseMessage(status.Value) { Content = new StringContent(body) });
        }
    }
}
