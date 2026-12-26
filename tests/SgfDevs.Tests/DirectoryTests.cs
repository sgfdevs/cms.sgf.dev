using SGFDevs.Controllers;
using Xunit;

namespace SgfDevs.Tests;

public class DirectoryTests
{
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
