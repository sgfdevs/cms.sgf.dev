using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using SGFDevs.Controllers;
using SgfDevs.Members;
using SGFDevs.ViewModels;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats;
using SixLabors.ImageSharp.Formats.Gif;
using SixLabors.ImageSharp.Formats.Jpeg;
using SixLabors.ImageSharp.Formats.Png;
using SixLabors.ImageSharp.PixelFormats;
using Xunit;

namespace SgfDevs.Tests;

public class AccountProfileTests
{
    [Theory]
    [InlineData("")]
    [InlineData("invalid")]
    [InlineData("member@example.org\r\nother")]
    public void ProfileRequiresAnEmailAddress(string email)
    {
        var context = new ValidationContext(new ProfileUpdateRequest())
        {
            MemberName = nameof(ProfileUpdateRequest.Email)
        };

        Assert.False(Validator.TryValidateProperty(email, context, validationResults: null));
    }

    [Theory]
    [InlineData("""{"email":"member@example.org","groups":[],"originalSkills":[],"originalGroups":[]}""", "Skills")]
    [InlineData("""{"email":"member@example.org","skills":[],"originalSkills":[],"originalGroups":[]}""", "Groups")]
    [InlineData("""{"email":"member@example.org","skills":[],"groups":[],"originalGroups":[]}""", "OriginalSkills")]
    [InlineData("""{"email":"member@example.org","skills":[],"groups":[],"originalSkills":[]}""", "OriginalGroups")]
    [InlineData("""{"email":"member@example.org","skills":null,"groups":[],"originalSkills":[],"originalGroups":[]}""", "Skills")]
    [InlineData("""{"email":"member@example.org","skills":[],"groups":null,"originalSkills":[],"originalGroups":[]}""", "Groups")]
    [InlineData("""{"email":"member@example.org","skills":[],"groups":[],"originalSkills":null,"originalGroups":[]}""", "OriginalSkills")]
    [InlineData("""{"email":"member@example.org","skills":[],"groups":[],"originalSkills":[],"originalGroups":null}""", "OriginalGroups")]
    public void OmittedAndNullPickersAreNotClearRequests(string json, string field)
    {
        var request = JsonSerializer.Deserialize<ProfileUpdateRequest>(json, JsonSerializerOptions.Web)!;
        var errors = new List<ValidationResult>();
        Validator.TryValidateObject(request, new ValidationContext(request), errors, validateAllProperties: true);

        var error = Assert.Single(errors);
        Assert.Equal([field], error.MemberNames);
    }

    [Fact]
    public void ExplicitEmptySelectionsAreValid()
    {
        const string json = """{"email":"member@example.org","skills":[],"groups":[],"originalSkills":[],"originalGroups":[]}""";
        var request = JsonSerializer.Deserialize<ProfileUpdateRequest>(json, JsonSerializerOptions.Web)!;

        Validator.ValidateObject(request, new ValidationContext(request), validateAllProperties: true);
    }

    [Fact]
    public void SelectionsAcceptOnlyDistinctKeysFromTheirOwnPicker()
    {
        var first = new ProfileOption(Guid.NewGuid(), "C#");
        var second = new ProfileOption(Guid.NewGuid(), "CSS");
        var group = new ProfileOption(Guid.NewGuid(), "Workshop");
        var skills = new ProfilePicker(null, [first, second]);

        Assert.Equal(string.Empty, skills.Update([]));
        Assert.Equal($"umb://document/{first.Key:N}", skills.Update([first.Key]));
        Assert.Null(skills.Update([first.Key, second.Key, first.Key]));
        Assert.Null(skills.Update([first.Key, group.Key]));
        Assert.Null(new ProfilePicker(null, []).Update([first.Key]));
    }

    [Fact]
    public void DocumentPickersKeepSelectionOrderAndSupportClearing()
    {
        var first = new ProfileOption(Guid.NewGuid(), "First");
        var second = new ProfileOption(Guid.NewGuid(), "Second");
        ProfileOption[] options = [first, second];
        var expected = $"umb://document/{second.Key:N},umb://document/{first.Key:N}";

        Assert.Equal(expected, new ProfilePicker(null, options).Update([second.Key, first.Key]));
        Assert.Equal(string.Empty, new ProfilePicker(expected, options).Update([]));
    }

    [Fact]
    public void SelectingAnEarlierOptionSavesItBeforeTheExistingSelection()
    {
        var first = new ProfileOption(Guid.NewGuid(), "First");
        var second = new ProfileOption(Guid.NewGuid(), "Second");
        var stored = $"umb://document/{second.Key:N}";

        var updated = new ProfilePicker(stored, [first, second]).Update([first.Key, second.Key]);

        Assert.Equal($"umb://document/{first.Key:N},umb://document/{second.Key:N}", updated);
    }

    [Fact]
    public void UndisplayedDocumentsKeepTheirPlaceAndCannotBeSubmitted()
    {
        var first = new ProfileOption(Guid.NewGuid(), "First");
        var second = new ProfileOption(Guid.NewGuid(), "Second");
        ProfileOption[] options = [first, second];
        var hidden = Guid.NewGuid();
        var stored = $"umb://document/{first.Key:N},umb://document/{hidden:N},umb://document/{second.Key:N}";

        var picker = new ProfilePicker(stored, options);

        Assert.Equal([first.Key, second.Key], picker.Visible);
        Assert.Equal(stored, picker.Update([second.Key, first.Key]));
        Assert.Equal($"umb://document/{hidden:N},umb://document/{second.Key:N}", picker.Update([second.Key]));
        Assert.Equal($"umb://document/{hidden:N}", picker.Update([]));
        Assert.Null(picker.Update([hidden]));
    }

    [Fact]
    public void RepublishedSelectionInvalidatesTheOriginalVisibleSelection()
    {
        var visible = new ProfileOption(Guid.NewGuid(), "Visible");
        var hidden = new ProfileOption(Guid.NewGuid(), "Hidden");
        var stored = $"umb://document/{visible.Key:N},umb://document/{hidden.Key:N}";
        var picker = new ProfilePicker(stored, [visible]);
        var republished = new ProfilePicker(stored, [visible, hidden]);

        Assert.True(picker.MatchesOriginal(picker.Visible));
        Assert.False(republished.MatchesOriginal(picker.Visible));
    }

    [Fact]
    public void OriginalSelectionMustMatchSelectedKeysRegardlessOfOrder()
    {
        var first = new ProfileOption(Guid.NewGuid(), "First");
        var second = new ProfileOption(Guid.NewGuid(), "Second");
        var other = new ProfileOption(Guid.NewGuid(), "Other");
        ProfileOption[] options = [first, second, other];
        var stored = $"umb://document/{first.Key:N},umb://document/{second.Key:N}";

        var picker = new ProfilePicker(stored, options);

        Assert.True(picker.MatchesOriginal([second.Key, first.Key]));
        Assert.False(picker.MatchesOriginal([first.Key, other.Key]));
        Assert.False(picker.MatchesOriginal([first.Key, first.Key]));
        Assert.False(picker.MatchesOriginal([first.Key, second.Key, first.Key]));
        Assert.True(new ProfilePicker(null, options).MatchesOriginal([]));
    }

    [Fact]
    public void ChangingTheSelectionSavesVisibleDocumentsInSubmittedOrder()
    {
        var removed = new ProfileOption(Guid.NewGuid(), "Removed");
        var hiddenBefore = Guid.NewGuid();
        var hiddenBetween = Guid.NewGuid();
        var retained = new ProfileOption(Guid.NewGuid(), "Retained");
        var first = new ProfileOption(Guid.NewGuid(), "First");
        var second = new ProfileOption(Guid.NewGuid(), "Second");
        ProfileOption[] options = [removed, retained, first, second];
        var stored = $"umb://document/{removed.Key:N},umb://document/{hiddenBefore:N}," +
            $"umb://document/{retained.Key:N},umb://document/{hiddenBetween:N},umb://document/{second.Key:N}";
        var expected = $"umb://document/{hiddenBefore:N},umb://document/{second.Key:N}," +
            $"umb://document/{hiddenBetween:N},umb://document/{retained.Key:N},umb://document/{first.Key:N}";

        var updated = new ProfilePicker(stored, options).Update([second.Key, retained.Key, first.Key]);

        Assert.Equal(expected, updated);
    }

    [Fact]
    public void EmptyOptionsPreserveOnlyStoredDocumentKeys()
    {
        var hidden = $"umb://document/{Guid.NewGuid():N}";
        var stored = $"umb://media/{Guid.NewGuid():N},{hidden},umb://document/{Guid.Empty:N},invalid,{hidden}";

        Assert.Equal(hidden, new ProfilePicker(stored, []).Update([]));
    }

    [Fact]
    public void UploadTokenOnlyWorksForTheUploadingMemberAndStoresANativeMediaPicker()
    {
        var protection = new EphemeralDataProtectionProvider();
        var member = Guid.NewGuid();
        var media = Guid.NewGuid();
        var token = ProfileImageUpload.CreateToken(protection, member, media);

        Assert.Null(ProfileImageUpload.ReadToken(protection, Guid.NewGuid(), token));
        Assert.Null(ProfileImageUpload.ReadToken(protection, member, $"umb://media/{media:N}"));
        Assert.Null(ProfileImageUpload.ReadToken(protection, member, token[1..]));
        Assert.Equal(media, ProfileImageUpload.ReadToken(protection, member, token));

        using var picker = JsonDocument.Parse(ProfileImageStore.ImagePicker(media));
        var image = Assert.Single(picker.RootElement.EnumerateArray());
        Assert.NotEqual(Guid.Empty, image.GetProperty("key").GetGuid());
        Assert.Equal(media, image.GetProperty("mediaKey").GetGuid());
        Assert.Empty(image.GetProperty("crops").EnumerateArray());
    }

    [Theory]
    [InlineData(".png")]
    [InlineData(".jpg")]
    [InlineData(".gif")]
    public void UploadReencodesFromContentRatherThanTheSuppliedNameOrMimeType(string extension)
    {
        IImageEncoder encoder = extension switch
        {
            ".png" => new PngEncoder(),
            ".jpg" => new JpegEncoder(),
            _ => new GifEncoder()
        };
        using var original = new Image<Rgba32>(2, 3);
        using var input = new MemoryStream();
        original.Save(input, encoder);
        input.Write("untrusted trailer"u8);
        var file = new FormFile(input, 0, input.Length, "image", "../../file.svg")
        {
            Headers = new HeaderDictionary(), ContentType = "image/svg+xml"
        };
        using var output = new MemoryStream();

        Assert.Equal(extension, ProfileImageUpload.Encode(file, output));
        Assert.False(output.ToArray().AsSpan().EndsWith("untrusted trailer"u8));
        output.Position = 0;
        using var decoded = Image.Load(output);
        Assert.Equal(original.Size, decoded.Size);
    }

    [Fact]
    public void UploadRejectsInvalidContent()
    {
        using var input = new MemoryStream("<svg/>"u8.ToArray());
        using var output = new MemoryStream();
        var fake = new FormFile(input, 0, input.Length, "image", "photo.png");

        Assert.Null(ProfileImageUpload.Encode(fake, output));
        Assert.Equal(0, output.Length);
    }

    [Fact]
    public void UploadRejectsAValidPngOneByteOverTheLimit()
    {
        using var image = new Image<Rgba32>(2, 3);
        using var input = new MemoryStream();
        image.SaveAsPng(input);

        const int tenMiB = 10 * 1024 * 1024;
        input.SetLength(tenMiB + 1);
        var atLimit = new FormFile(input, 0, tenMiB, "image", "photo.png");
        var tooLarge = new FormFile(input, 0, input.Length, "image", "photo.png");
        using var accepted = new MemoryStream();
        using var rejected = new MemoryStream();

        Assert.Equal(".png", ProfileImageUpload.Encode(atLimit, accepted));
        Assert.Null(ProfileImageUpload.Encode(tooLarge, rejected));
        Assert.Equal(0, rejected.Length);
    }

    [Fact]
    public void UploadRejectsExcessiveDimensionsAndFrameCounts()
    {
        using var wide = new Image<Rgba32>(8193, 1);
        using var animation = new Image<Rgba32>(1, 1);
        for (var i = 0; i < 100; i++)
        {
            animation.Frames.AddFrame(animation.Frames.RootFrame);
        }

        using var png = new MemoryStream();
        using var gif = new MemoryStream();
        wide.SaveAsPng(png);
        animation.SaveAsGif(gif);
        using var output = new MemoryStream();

        Assert.Null(ProfileImageUpload.Encode(new FormFile(png, 0, png.Length, "image", "wide.png"), output));
        Assert.Null(ProfileImageUpload.Encode(new FormFile(gif, 0, gif.Length, "image", "animated.gif"), output));
        Assert.Equal(0, output.Length);
    }
}
