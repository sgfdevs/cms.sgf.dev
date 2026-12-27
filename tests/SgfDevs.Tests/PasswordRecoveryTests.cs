using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Identity;
using SgfDevs.Controllers;
using SgfDevs.Members;
using SgfDevs.Models;
using Umbraco.Cms.Core.Security;
using Xunit;

namespace SgfDevs.Tests;

public class PasswordRecoveryTests
{
    [Theory]
    [InlineData("https://public.example.test")]
    [InlineData("https://public.example.test:443/")]
    [InlineData("https://public.example.test:8443/")]
    [InlineData("http://localhost:5173")]
    [InlineData("http://127.0.0.1:5173")]
    [InlineData("http://[::1]:5173")]
    public void AcceptsHttpsAndLocalDevelopmentOrigins(string origin)
    {
        Assert.Equal(new Uri(origin), PasswordRecoveryController.PublicOrigin(origin));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("//public.example.test")]
    [InlineData("http://public.example.test")]
    [InlineData("http://localhost.example.test")]
    [InlineData("http://loopback")]
    [InlineData("ftp://localhost")]
    [InlineData("https://user:pass@public.example.test")]
    [InlineData("https://public.example.test/reset")]
    [InlineData("https://public.example.test/reset/..")]
    [InlineData("https://@public.example.test")]
    [InlineData("https://public.example.test/?x=1")]
    [InlineData("https://public.example.test/#anchor")]
    public void RejectsMissingInsecureOrNonOriginConfiguration(string? origin)
    {
        Assert.Null(PasswordRecoveryController.PublicOrigin(origin));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("#")]
    [InlineData("reset")]
    [InlineData("https://elsewhere.example.test/reset")]
    [InlineData("//elsewhere.example.test/reset")]
    [InlineData("/.//elsewhere.example.test/reset")]
    [InlineData("/\\elsewhere.example.test/reset")]
    [InlineData("/\t/elsewhere.example.test/reset")]
    [InlineData("/reset?TOKEN=old")]
    [InlineData("/reset?member%49d=old")]
    public void RejectsMissingNonlocalOrAmbiguousResetPaths(string? path)
    {
        var origin = new Uri("https://public.example.test");
        Assert.Null(PasswordRecoveryController.ResetPageUrl(origin, path));
    }

    [Fact]
    public void EmailUsesPublishedPathWithEncodedNameQueryAndToken()
    {
        var origin = new Uri("https://public.example.test:8443");
        var page = PasswordRecoveryController.ResetPageUrl(origin, "/account/new-password/?a=1&b=a%2Bb#form");
        Assert.NotNull(page);

        var member = MemberIdentityUser.CreateNew("ada", "ada@example.test", "Member", true, "<Ada> & Co");
        member.Id = "31";
        var email = PasswordRecoveryController.ResetEmail("site@example.test", member, page, "x+/y=");

        Assert.Contains("<p>Hi &lt;Ada&gt; &amp; Co,</p>", email.Body);
        Assert.Contains("href=\"https://public.example.test:8443/account/new-password/?a=1&amp;b=a%2Bb&amp;memberId=31&amp;token=x%2B%2Fy%3D#form\"", email.Body);
    }

    [Theory]
    [InlineData(true, "new", "new", "new hash", "new hash", true)]
    [InlineData(false, "new", "new", "new hash", "new hash", false)]
    [InlineData(true, "new", "old", "new hash", "new hash", false)]
    [InlineData(true, "new", "new", "new hash", "old hash", false)]
    [InlineData(true, null, "old", "new hash", "new hash", false)]
    [InlineData(true, null, null, "new hash", "new hash", true)]
    [InlineData(true, null, null, "new hash", "old hash", false)]
    [InlineData(true, null, null, null, null, false)]
    public void ResetRequiresApprovalAndTheSavedPasswordAndStamp(
        bool approved, string? newStamp, string? savedStamp, string? newHash, string? savedHash, bool expected)
    {
        var reset = MemberIdentityUser.CreateNew("ada", "ada@example.test", "Member", true, "Ada");
        reset.SecurityStamp = newStamp;
        reset.PasswordHash = newHash;

        var saved = MemberIdentityUser.CreateNew("ada", "ada@example.test", "Member", approved, "Ada");
        saved.SecurityStamp = savedStamp;
        saved.PasswordHash = savedHash;

        Assert.Equal(expected, MemberAccess.MatchesStoredMember(reset, saved));
    }

    [Fact]
    public void ResetFailsWhenTheMemberIsMissingOnReload()
    {
        var reset = MemberIdentityUser.CreateNew("ada", "ada@example.test", "Member", true, "Ada");
        reset.PasswordHash = "new hash";
        reset.SecurityStamp = "new stamp";

        Assert.False(MemberAccess.MatchesStoredMember(reset, stored: null));
    }

    [Theory]
    [InlineData("InvalidToken", "This reset link is invalid or has expired.")]
    [InlineData("Unknown", "This reset link is invalid or has expired.")]
    [InlineData("PasswordTooShort", "Passwords must be at least 12 characters.")]
    public void ResetErrorsHideIdentityDetails(string code, string expected)
    {
        var result = IdentityResult.Failed(new IdentityError { Code = code, Description = "Sensitive detail" });

        Assert.Equal(expected, PasswordRecoveryController.ResetError(result, requiredLength: 12));
    }

    [Fact]
    public void ResetChecksPasswordStrengthAndConfirmationOnTheirOwnFields()
    {
        var model = new ResetPasswordModel
        {
            MemberId = "31",
            Token = "example",
            Password = "weak",
            ConfirmPassword = "different"
        };
        var errors = new List<ValidationResult>();

        Validator.TryValidateObject(model, new ValidationContext(model), errors, validateAllProperties: true);

        var fields = errors.ToDictionary(error => error.MemberNames.Single(), error => error.ErrorMessage);
        Assert.Equal("You know the drill.. Password must contain at least one upper and lowercase letter, " +
            "a numeric digit, a special character, and be at least 8 characters long.", fields["Password"]);
        Assert.Equal("Passwords do not match.", fields["ConfirmPassword"]);
    }
}
