using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using SGFDevs.ViewModels;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using Xunit;

namespace SgfDevs.IntegrationTests;

[Collection<CmsCollection>]
public sealed class AccountTests(CmsFixture cms)
{
    private const string TokenHeader = "RequestVerificationToken";

    [Fact]
    public async Task RegistrationSignsInAndLoginAfterLogoutRequiresAnAntiforgeryToken()
    {
        var ct = TestContext.Current.CancellationToken;
        using var client = cms.CreateClient();
        var login = await RegisterAsync(client, "Morgan");

        using var logout = await client.PostAsync("/api/account/logout", null, ct);
        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        client.DefaultRequestHeaders.Remove(TokenHeader);

        var anonymous = await client.GetFromJsonAsync<JsonElement>("/api/account/session", ct);
        Assert.Null(anonymous.GetProperty("name").GetString());
        Assert.False(anonymous.TryGetProperty("requestToken", out _));
        using var profile = await client.GetAsync("/api/account/profile", ct);
        Assert.Equal(HttpStatusCode.Unauthorized, profile.StatusCode);

        using var rejected = await client.PostAsJsonAsync("/api/account/login", login, ct);
        Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);

        await SetAnonymousTokenAsync(client);
        var wrongPassword = new { login.Username, Password = "Incorrect7!" };
        using var failed = await client.PostAsJsonAsync("/api/account/login", wrongPassword, ct);
        Assert.Equal(HttpStatusCode.BadRequest, failed.StatusCode);
        var problem = await failed.Content.ReadFromJsonAsync<JsonElement>(ct);
        var error = Assert.Single(problem.GetProperty("errors").GetProperty("").EnumerateArray());
        Assert.Equal("Unable to log in.", error.GetString());

        var stillAnonymous = await client.GetFromJsonAsync<JsonElement>("/api/account/session", ct);
        Assert.Null(stillAnonymous.GetProperty("name").GetString());
        Assert.False(stillAnonymous.TryGetProperty("requestToken", out _));

        using var accepted = await client.PostAsJsonAsync("/api/account/login", login, ct);
        Assert.Equal(HttpStatusCode.NoContent, accepted.StatusCode);
        var signedIn = await client.GetFromJsonAsync<JsonElement>("/api/account/session", ct);
        Assert.Equal("Morgan Example", signedIn.GetProperty("name").GetString());
    }

    [Fact]
    public async Task OnlyTheUploaderCanSaveTheImageToTheirProfile()
    {
        var ct = TestContext.Current.CancellationToken;
        using var owner = cms.CreateClient();
        using var other = cms.CreateClient();
        await RegisterAsync(owner, "Robin");
        await RegisterAsync(other, "Casey");

        using var avatar = new Image<Rgba32>(200, 200, Color.CornflowerBlue);
        using var png = new MemoryStream();
        avatar.SaveAsPng(png);
        var file = new ByteArrayContent(png.ToArray());
        file.Headers.ContentType = new("image/png");
        using var form = new MultipartFormDataContent();
        form.Add(file, "image", "avatar.png");
        using var upload = await owner.PostAsync("/api/account/image", form, ct);
        Assert.Equal(HttpStatusCode.OK, upload.StatusCode);
        var image = await upload.Content.ReadFromJsonAsync<ProfileImageResult>(ct);
        Assert.NotNull(image);

        var profile = await owner.GetFromJsonAsync<AccountProfile>("/api/account/profile", ct);
        var otherProfile = await other.GetFromJsonAsync<AccountProfile>("/api/account/profile", ct);
        Assert.NotNull(profile);
        Assert.NotNull(otherProfile);
        var update = new
        {
            profile.Email,
            profile.FirstName,
            LastName = "River",
            profile.Skills,
            OriginalSkills = profile.Skills,
            Groups = new[] { profile.GroupOptions.First().Key },
            OriginalGroups = profile.Groups,
            image.ImageToken
        };

        var otherUpdate = update with { Email = otherProfile.Email };
        using var rejected = await other.PostAsJsonAsync("/api/account/profile", otherUpdate, ct);
        Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
        var problem = await rejected.Content.ReadFromJsonAsync<JsonElement>(ct);
        var fields = problem.GetProperty("errors").EnumerateObject().Select(error => error.Name);
        Assert.Contains("ImageToken", fields);

        using var saved = await owner.PostAsJsonAsync("/api/account/profile", update, ct);
        Assert.Equal(HttpStatusCode.NoContent, saved.StatusCode);
        var edited = await owner.GetFromJsonAsync<AccountProfile>("/api/account/profile", ct);
        Assert.NotNull(edited);
        Assert.Equal(update.LastName, edited.LastName);
        Assert.Equal(update.Groups, edited.Groups);
        Assert.NotNull(edited.Image);

        using var visitor = cms.CreateClient();
        var bytes = await visitor.GetByteArrayAsync(edited.Image, ct);
        using var published = Image.Load<Rgba32>(bytes);
        Assert.Equal(avatar[0, 0], published[0, 0]);
    }

    private static async Task<MemberLoginRequest> RegisterAsync(HttpClient client, string firstName)
    {
        var ct = TestContext.Current.CancellationToken;
        var login = new MemberLoginRequest
        {
            Username = $"member{Guid.NewGuid():N}",
            Password = $"Test7!{Guid.NewGuid():N}"
        };
        var registration = new
        {
            login.Username,
            login.Password,
            FirstName = firstName,
            LastName = "Example",
            Email = $"{login.Username}@example.test",
            ChallengeQuestion = "SGF"
        };

        await SetAnonymousTokenAsync(client);
        using var registered = await client.PostAsJsonAsync("/api/account/register", registration, ct);
        Assert.Equal(HttpStatusCode.NoContent, registered.StatusCode);

        using var response = await client.GetAsync("/api/account/session", ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        var session = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
        Assert.Equal($"{firstName} Example", session.GetProperty("name").GetString());
        client.DefaultRequestHeaders.Remove(TokenHeader);
        client.DefaultRequestHeaders.Add(TokenHeader, session.GetProperty("requestToken").GetString());
        return login;
    }

    private static async Task SetAnonymousTokenAsync(HttpClient client)
    {
        var ct = TestContext.Current.CancellationToken;
        var token = await client.GetFromJsonAsync<JsonElement>("/api/account/antiforgery", ct);
        client.DefaultRequestHeaders.Add(TokenHeader, token.GetProperty("requestToken").GetString());
    }
}
