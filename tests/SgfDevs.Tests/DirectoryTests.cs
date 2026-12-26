using Microsoft.AspNetCore.Http;
using SGFDevs.Controllers;
using SGFDevs.ViewModels;
using Xunit;

namespace SgfDevs.Tests;

public class DirectoryTests
{
    [Theory]
    [InlineData(11, "11")]
    [InlineData(0, "0")]
    [InlineData(null, null)]
    public void EmptySearchKeepsTheArrayAndOnlyReportsTheRequestedDirectoryTotal(int? total, string? expected)
    {
        var headers = new HeaderDictionary();
        DirectoryResult[] cards = [];

        var result = DevsApiController.SearchResults(headers, cards, total);

        Assert.Same(cards, result.Value);
        Assert.Equal(expected, headers["X-Directory-Total"].SingleOrDefault());
    }

    [Fact]
    public void SkillFiltersIgnoreEmptyTokensWithoutDroppingUnknownValues()
    {
        Assert.Empty(DevsApiController.ParseSkills(null));
        Assert.Empty(DevsApiController.ParseSkills(["", ", ,"]));
        Assert.Equal(["12", "34", "unknown"], DevsApiController.ParseSkills(["", ",12,,34,", "unknown", ""]));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(" Ada")]
    [InlineData("Ada\n")]
    [InlineData("Ada-L")]
    [InlineData("Ada_L")]
    [InlineData("Ada/L")]
    [InlineData("Áda")]
    [InlineData("Ada９")]
    public void ProfilesRejectNamesOutsideTheAsciiRoute(string? username)
    {
        Assert.False(DevsApiController.IsProfileUsername(username));
        Assert.Null(DevsApiController.ProfileUrl("/people/", username));
    }

    [Theory]
    [InlineData("/community/people/")]
    [InlineData("/community/people")]
    public void CardsUseThePublishedRootAndKeepUsernameCase(string root)
    {
        Assert.Equal("/community/people/MiXeD42", DevsApiController.ProfileUrl(root, "MiXeD42"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("#")]
    public void CardsHaveNoLinkWithoutAPublishedRoot(string? root)
    {
        Assert.Null(DevsApiController.ProfileUrl(root, "Ada"));
    }
}
