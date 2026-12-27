using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace SgfDevs.IntegrationTests;

[Collection<CmsCollection>]
public sealed class PublishedContentTests(CmsFixture cms)
{
    private const string Content = "/umbraco/delivery/api/v2/content";

    [Fact]
    public async Task RegistrationLinksToThePublishedCodeOfConductUnderHome()
    {
        using var client = cms.CreateClient();
        var token = TestContext.Current.CancellationToken;
        var result = await client.GetFromJsonAsync<JsonElement>($"{Content}?filter=contentType:home,register", token);
        var items = result.GetProperty("items").EnumerateArray();
        var home = Assert.Single(items, item => item.GetProperty("contentType").GetString() == "home");
        var register = Assert.Single(items, item => item.GetProperty("contentType").GetString() == "register");
        var link = register.GetProperty("properties").GetProperty("codeOfConductPage");
        var path = link.GetProperty("route").GetProperty("path").GetString();

        client.DefaultRequestHeaders.Add("Start-Item", home.GetProperty("id").GetString());
        var page = await client.GetFromJsonAsync<JsonElement>($"{Content}/item{path}", token);

        Assert.Equal(link.GetProperty("id").GetGuid(), page.GetProperty("id").GetGuid());
        Assert.Equal("Code of Conduct", page.GetProperty("name").GetString());
    }

    [Fact]
    public async Task LeadershipAndEventPresentersExposeOnlyPublicMemberFieldsInPickerOrder()
    {
        using var client = cms.CreateClient();
        var token = TestContext.Current.CancellationToken;
        var result = await client.GetFromJsonAsync<JsonElement>($"{Content}?filter=contentType:leadership,event", token);
        var items = result.GetProperty("items").EnumerateArray();
        var leadership = Assert.Single(items, item => item.GetProperty("contentType").GetString() == "leadership");
        var officers = leadership.GetProperty("properties").GetProperty("officers").EnumerateArray();

        var usernames = officers.Select(officer => officer.GetProperty("username").GetString());
        Assert.Equal(["richard", "monica", "jared"], usernames);
        Assert.All(officers, AssertPublicMemberFields);

        var devNight = Assert.Single(items, item => item.GetProperty("name").GetString() == "Dev Night");
        var eventId = devNight.GetProperty("id").GetGuid();
        var talks = await client.GetFromJsonAsync<JsonElement>(
            $"{Content}?fetch=eventPresentations:{eventId}&filter=contentType:presentation", token);
        var presentations = talks.GetProperty("items").EnumerateArray();
        Assert.All(presentations, talk =>
            Assert.Equal(eventId, talk.GetProperty("properties").GetProperty("parentEventId").GetGuid()));

        var middleOut = Assert.Single(presentations, talk =>
            talk.GetProperty("name").GetString() == "Middle-Out: How We Beat Nucleus");
        var presenters = middleOut.GetProperty("properties").GetProperty("presenters").GetProperty("items");
        var presenter = Assert.Single(presenters.EnumerateArray()).GetProperty("content");
        var member = presenter.GetProperty("properties").GetProperty("member");

        AssertPublicMemberFields(member);
        Assert.Equal("richard", member.GetProperty("username").GetString());
        Assert.Equal("Mentor", Assert.Single(member.GetProperty("tags").EnumerateArray()).GetString());
    }

    private static void AssertPublicMemberFields(JsonElement member)
    {
        string[] fields =
        [
            "city", "firstName", "imageUrl", "jobTitle", "lastName", "name",
            "officerBio", "officerTitle", "state", "tags", "username"
        ];
        Assert.Equal(fields, member.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal));
    }
}
