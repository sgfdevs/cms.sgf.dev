using System.Text.Json;
using SgfDevs.Members;
using SGFDevs.Controllers;
using SGFDevs.ViewModels;
using Xunit;

namespace SgfDevs.Tests;

public class DirectoryTests
{
    [Fact]
    public void SkillsUseTheConfiguredContentRoot()
    {
        var key = Guid.NewGuid();
        Assert.Equal(key, DirectoryHelper.SkillGroupKey(new() { ObjectType = "content", StartNodeId = key }));
    }

    [Theory]
    [InlineData("media")]
    [InlineData("member")]
    public void SkillsRejectNonContentRoots(string objectType)
    {
        Assert.Null(DirectoryHelper.SkillGroupKey(new() { ObjectType = objectType, StartNodeId = Guid.NewGuid() }));
    }

    [Fact]
    public void SkillsRequireAStaticRoot()
    {
        Assert.Null(DirectoryHelper.SkillGroupKey(null));
        Assert.Null(DirectoryHelper.SkillGroupKey(new() { ObjectType = "content" }));
        Assert.Null(DirectoryHelper.SkillGroupKey(new() { ObjectType = "content", StartNodeId = Guid.Empty }));
        Assert.Null(DirectoryHelper.SkillGroupKey(new()
        {
            ObjectType = "content", StartNodeId = Guid.NewGuid(), DynamicRoot = new()
        }));
        Assert.Null(DirectoryHelper.SkillGroupKey(new()
        {
            ObjectType = "content", StartNodeId = Guid.NewGuid(), StartNodeQuery = "$root"
        }));
    }

    [Fact]
    public void SkillTermsKeepDistinctPositiveIdsIncludingUnknownOnes()
    {
        var terms = DevsApiController.SkillTerms([12, 34, 12, 0, -56, int.MaxValue]);

        Assert.Equal(["12", "34", "2147483647"], terms);
        Assert.Empty(DevsApiController.SkillTerms([-12, 0]));
    }

    [Fact]
    public void DirectoryResponseKeepsTheTotalWhenNoMembersMatch()
    {
        var result = JsonSerializer.SerializeToElement(new DirectoryResponse(11, []), JsonSerializerOptions.Web);

        Assert.Equal(11, result.GetProperty("total").GetInt32());
        Assert.Empty(result.GetProperty("members").EnumerateArray());
    }

    [Fact]
    public void SkillFiltersOnlyExposeTheIdAndLabel()
    {
        var filter = JsonSerializer.SerializeToElement(new SkillFilter(12, "C#"), JsonSerializerOptions.Web);

        Assert.Equal(2, filter.GetPropertyCount());
        Assert.Equal(12, filter.GetProperty("id").GetInt32());
        Assert.Equal("C#", filter.GetProperty("name").GetString());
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
    }
}
