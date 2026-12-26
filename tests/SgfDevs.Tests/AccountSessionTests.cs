using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using SgfDevs.Members;
using SGFDevs.ViewModels;
using Umbraco.Cms.Core.Scoping;
using Umbraco.Cms.Core.Security;
using Xunit;

namespace SgfDevs.Tests;

public class AccountSessionTests
{
    [Fact]
    public void AnonymousSessionHasANullNameAndNoRequestToken()
    {
        var session = JsonSerializer.SerializeToElement(new MemberSession(), JsonSerializerOptions.Web);

        Assert.Equal(1, session.GetPropertyCount());
        Assert.Null(session.GetProperty("name").GetString());
    }

    [Fact]
    public void SignedInSessionOnlyReturnsTheNameAndRequestToken()
    {
        var signedIn = new MemberSession { Name = "Ada Example", RequestToken = "test-token" };
        var session = JsonSerializer.SerializeToElement(signedIn, JsonSerializerOptions.Web);

        Assert.Equal(2, session.GetPropertyCount());
        Assert.Equal("Ada Example", session.GetProperty("name").GetString());
        Assert.Equal("test-token", session.GetProperty("requestToken").GetString());
    }

    [Theory]
    [InlineData(true, -1, true)]
    [InlineData(true, 1, false)]
    [InlineData(true, null, true)]
    [InlineData(false, -1, false)]
    public void SessionRequiresApprovalAndRejectsOnlyUnexpiredLockouts(
        bool approved, int? minutesUntilExpiry, bool expected)
    {
        var identity = MemberIdentityUser.CreateNew("ada", "ada@example.test", "Member", approved, "Ada");
        identity.LockoutEnd = minutesUntilExpiry.HasValue
            ? DateTimeOffset.UtcNow.AddMinutes(minutesUntilExpiry.Value)
            : null;

        Assert.Equal(expected, MemberAccess.CanUseSession(identity));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SignInCookiesRequireACommittedMemberScope(bool completed)
    {
        var context = new ScopeContext();
        var response = new DefaultHttpContext().Response;
        response.Cookies.Append("existing", "keep");
        var existing = Assert.Single(response.Headers.SetCookie);

        MemberSignInCookies.Enlist(context, response);
        response.Cookies.Append("member", "session");
        response.Cookies.Append("member-chunk", "more");
        var signedIn = response.Headers.SetCookie.ToArray();
        context.ScopeExit(completed);

        var expected = completed ? signedIn : [existing];
        Assert.Equal(expected, response.Headers.SetCookie.ToArray());
    }

    [Fact]
    public void RolledBackSignInLeavesNoCookieOnAnEmptyResponse()
    {
        var context = new ScopeContext();
        var response = new DefaultHttpContext().Response;

        MemberSignInCookies.Enlist(context, response);
        response.Cookies.Append("member", "session");
        context.ScopeExit(completed: false);

        Assert.Equal(0, response.Headers.SetCookie.Count);
    }

    [Fact]
    public void MissingCredentialsUseTheLoginFormFieldMessages()
    {
        var request = new MemberLoginRequest();
        var errors = new List<ValidationResult>();

        Validator.TryValidateObject(request, new ValidationContext(request), errors, validateAllProperties: true);

        var fields = errors.ToDictionary(error => error.MemberNames.Single(), error => error.ErrorMessage);
        Assert.Equal("The User name field is required.", fields["Username"]);
        Assert.Equal("The Password field is required.", fields["Password"]);
    }

    [Theory]
    [InlineData(256, true)]
    [InlineData(257, false)]
    public void LoginAcceptsUsernamesAndKeepsThePasswordLengthLimit(int length, bool expected)
    {
        var request = new MemberLoginRequest { Username = "ada", Password = new string('x', length) };

        var valid = Validator.TryValidateObject(request, new ValidationContext(request), null, validateAllProperties: true);

        Assert.Equal(expected, valid);
    }
}
