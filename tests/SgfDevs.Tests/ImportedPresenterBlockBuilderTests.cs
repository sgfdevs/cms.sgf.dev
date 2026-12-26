using System.Collections.Generic;
using System.Text.Json;
using SgfDevs.Events.Sync;
using SgfDevs.Events.Sync.Sessionize;
using Xunit;

namespace SgfDevs.Tests;

public class ImportedPresenterBlockBuilderTests
{
    private static readonly Guid PresentationKey = new("11111111-1111-1111-1111-111111111111");

    private const string OriginalImage = "umb://media/aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
    private const string ReplacementImage = "umb://media/bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";
    private static readonly ExternalPresenter Speaker = new("speaker-1", "Dinesh Chugtai", "https://sessionize.example/dinesh.jpg");

    private readonly ImportedPresenterBlockBuilder _builder = new(
        new Guid("1bdea08d-8393-4e70-85a9-2ca27bef54f1"),
        new Guid("5ff3a2c3-9dc3-4131-8f07-99c2c0a38be5"));

    [Fact]
    public void Build_ReturnsEmptyStringWhenNoPresentersExist()
    {
        var result = _builder.Build(PresentationKey, []);

        Assert.Equal(string.Empty, result);
    }

    [Fact]
    public void Build_CreatesMemberAndExternalPresenterBlocks()
    {
        var result = _builder.Build(
            PresentationKey,
            [
                new MemberPresenter(new Guid("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa")),
                new ExternalPresenter("speaker-2", "Dinesh Chugtai", null)
            ]);

        Assert.NotNull(result);
        using var document = JsonDocument.Parse(result);
        var root = document.RootElement;

        Assert.Equal(2, root.GetProperty("contentData").GetArrayLength());
        Assert.Equal(2, root.GetProperty("expose").GetArrayLength());
        Assert.Equal(2, root.GetProperty("Layout").GetProperty("Umbraco.BlockList").GetArrayLength());

        var firstValues = root.GetProperty("contentData")[0].GetProperty("values");
        Assert.Equal("member", firstValues[0].GetProperty("alias").GetString());
        Assert.Equal("umb://member/aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", firstValues[0].GetProperty("value").GetString());

        var secondValues = root.GetProperty("contentData")[1].GetProperty("values");
        Assert.Equal("presenterName", secondValues[0].GetProperty("alias").GetString());
        Assert.Equal("Dinesh Chugtai", secondValues[0].GetProperty("value").GetString());
        Assert.Equal(string.Empty, secondValues[1].GetProperty("value").GetString());
    }

    [Fact]
    public void Build_ReturnsSamePayloadForSamePresenters()
    {
        var presenters = new ImportedPresenter[]
        {
            new MemberPresenter(new Guid("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa")),
            new ExternalPresenter("speaker-2", "Dinesh Chugtai", null)
        };

        var first = _builder.Build(PresentationKey, presenters);
        var second = _builder.Build(PresentationKey, presenters);

        Assert.Equal(first, second);
    }

    [Fact]
    public void Build_ReturnsDifferentBlockKeysForDifferentPresentations()
    {
        var presenters = new ImportedPresenter[]
        {
            new ExternalPresenter("speaker-1", "Bertram Gilfoyle", null)
        };

        var first = GetFirstBlockKey(_builder.Build(PresentationKey, presenters));
        var second = GetFirstBlockKey(_builder.Build(new Guid("22222222-2222-2222-2222-222222222222"), presenters));

        Assert.NotEqual(first, second);
    }

    [Fact]
    public void Build_FailedRefreshKeepsThePublishedImageBySpeakerIdNotNameOrPosition()
    {
        var published = _builder.Build(PresentationKey, [Speaker with { ProfileImageUdi = OriginalImage }]);
        var renamed = Speaker with { Name = "Dinesh" };
        var other = Speaker with { SessionizeSpeakerId = "speaker-2" };

        var result = _builder.Build(PresentationKey, [other, renamed], published);

        Assert.Equal(string.Empty, GetImage(result, 0));
        Assert.Equal(OriginalImage, GetImage(result, 1));
    }

    [Fact]
    public void Build_FailedRefreshUsesEachPresentationsOwnPublishedImage()
    {
        var otherKey = new Guid("22222222-2222-2222-2222-222222222222");
        var first = _builder.Build(PresentationKey, [Speaker with { ProfileImageUdi = OriginalImage }]);
        var second = _builder.Build(otherKey, [Speaker with { ProfileImageUdi = ReplacementImage }]);

        Assert.Equal(first, _builder.Build(PresentationKey, [Speaker], first));
        Assert.Equal(second, _builder.Build(otherKey, [Speaker], second));
        Assert.Equal(string.Empty, GetImage(_builder.Build(otherKey, [Speaker], first)));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(" ")]
    public void Build_RemovesPublishedImageWhenSourcePictureIsRemoved(string? imageUrl)
    {
        var published = _builder.Build(PresentationKey, [Speaker with { ProfileImageUdi = OriginalImage }]);
        var removed = Speaker with { ProfileImageUrl = imageUrl };

        var result = _builder.Build(PresentationKey, [removed], published);

        Assert.Equal(string.Empty, GetImage(result));
    }

    [Fact]
    public void Build_SuccessfulRefreshReplacesPublishedImage()
    {
        var published = _builder.Build(PresentationKey, [Speaker with { ProfileImageUdi = OriginalImage }]);
        var refreshed = Speaker with { ProfileImageUdi = ReplacementImage };

        var result = _builder.Build(PresentationKey, [refreshed], published);

        Assert.Equal(ReplacementImage, GetImage(result));
    }

    [Fact]
    public void Build_MissingSpeakerDetailsKeepThePublishedImage()
    {
        var published = _builder.Build(PresentationKey, [Speaker with { ProfileImageUdi = OriginalImage }]);
        var missing = Speaker with { ProfileImageUrl = null, SpeakerDetailsMissing = true };

        var result = _builder.Build(PresentationKey, [missing], published);

        Assert.Equal(OriginalImage, GetImage(result));
    }

    [Theory]
    [InlineData("{")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("""{"contentData":[null]}""")]
    [InlineData("""{"contentData":[{"key":"bad key"}]}""")]
    public void Build_UnreadablePublishedBlocksPreventOnlyTheAffectedFallback(string published)
    {
        var refreshed = Speaker with { ProfileImageUdi = ReplacementImage };

        Assert.Null(_builder.Build(PresentationKey, [Speaker], published));
        Assert.Equal(ReplacementImage, GetImage(_builder.Build(PresentationKey, [refreshed], published)));
    }

    [Theory]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("[null]")]
    public void Build_InvalidPublishedValuesPreventFallback(string values)
    {
        var published = $$"""
            {"contentData":[{
                "key":"11111111-1111-1111-1111-111111111111",
                "contentTypeKey":"5ff3a2c3-9dc3-4131-8f07-99c2c0a38be5",
                "values":{{values}}
            }]}
            """;

        Assert.Null(_builder.Build(PresentationKey, [Speaker], published));
    }

    private static string? GetImage(string? payload, int index = 0)
    {
        Assert.NotNull(payload);
        var values = JsonElement.Parse(payload).GetProperty("contentData")[index].GetProperty("values");
        var image = values.EnumerateArray().Single(value => value.GetProperty("alias").GetString() == "profileImage");
        return image.GetProperty("value").GetString();
    }

    private static Guid GetFirstBlockKey(string? payload)
    {
        Assert.NotNull(payload);
        using var document = JsonDocument.Parse(payload);
        return document.RootElement.GetProperty("contentData")[0].GetProperty("key").GetGuid();
    }
}
