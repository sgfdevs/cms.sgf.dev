using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Identity;
using SgfDevs.Controllers;
using SgfDevs.Models;
using Xunit;

namespace SgfDevs.Tests;

public class RegistrationTests
{
    [Theory]
    [InlineData("SGF")]
    [InlineData("sgf")]
    public void RegistrationAcceptsBothReleasedChallengeAnswers(string answer)
    {
        var registration = new RegisterModel
        {
            FirstName = "Ada",
            LastName = "Example",
            Email = "ada@example.test",
            Username = "Ada42",
            Password = "Example1!",
            ChallengeQuestion = answer
        };

        Validator.ValidateObject(registration, new ValidationContext(registration), validateAllProperties: true);
    }

    [Theory]
    [InlineData("  Ada@Example.test\t", "ada@example.test", true)]
    [InlineData("ada@ ", "ada@", false)]
    [InlineData("   ", "", false)]
    public void RegistrationNormalizesTheStoredEmailBeforeValidation(string input, string expected, bool valid)
    {
        var registration = new RegisterModel { Email = input };
        var context = new ValidationContext(registration) { MemberName = nameof(RegisterModel.Email) };

        Assert.Equal(expected, registration.Email);
        Assert.Equal(valid, Validator.TryValidateProperty(registration.Email, context, null));
    }

    [Theory]
    [InlineData(256, true)]
    [InlineData(257, false)]
    public void RegistrationAndResetRespectTheLoginPasswordLengthLimit(int length, bool expected)
    {
        var password = "Example1!".PadRight(length, 'x');
        var registration = new ValidationContext(new RegisterModel()) { MemberName = nameof(RegisterModel.Password) };
        var reset = new ValidationContext(new ResetPasswordModel()) { MemberName = nameof(ResetPasswordModel.Password) };

        Assert.Equal(expected, Validator.TryValidateProperty(password, registration, null));
        Assert.Equal(expected, Validator.TryValidateProperty(password, reset, null));
    }

    [Theory]
    [InlineData(nameof(RegisterModel.FirstName), " ", "The First Name field is required.")]
    [InlineData(nameof(RegisterModel.LastName), "", "The Last Name field is required.")]
    [InlineData(nameof(RegisterModel.Email), "invalid", "The Email field is not a valid e-mail address.")]
    [InlineData(nameof(RegisterModel.Username), "Ada_42", "Only alpha numeric characters allowed.")]
    [InlineData(nameof(RegisterModel.Password), "Example1_", PasswordValidationRules.ErrorMessage)]
    [InlineData(nameof(RegisterModel.Password), "Short1!", PasswordValidationRules.ErrorMessage)]
    [InlineData(nameof(RegisterModel.ChallengeQuestion), "", "The Null Check field is required.")]
    [InlineData(nameof(RegisterModel.ChallengeQuestion), "Sgf", "Better luck next time.")]
    [InlineData(nameof(RegisterModel.ChallengeQuestion), "SGF ", "Better luck next time.")]
    public void RegistrationReportsTheReleasedFieldError(string field, string value, string expected)
    {
        var context = new ValidationContext(new RegisterModel()) { MemberName = field };
        var errors = new List<ValidationResult>();

        Validator.TryValidateProperty(value, context, errors);

        var error = Assert.Single(errors);
        Assert.Equal(field, Assert.Single(error.MemberNames));
        Assert.Equal(expected, error.ErrorMessage);
    }

    [Theory]
    [InlineData("DuplicateEmail", "A member with that email already exists.")]
    [InlineData("DuplicateUserName", "Ope. This username is already taken.")]
    [InlineData("PasswordTooShort", "Password too weak")]
    [InlineData("Unexpected", "Unable to register this account.")]
    public void CreationFailuresNeverEchoIdentityDescriptions(string code, string expected)
    {
        var result = IdentityResult.Failed(new IdentityError { Code = code, Description = "Untrusted detail" });

        Assert.Equal(expected, RegistrationController.CreationError(result));
    }

    [Fact]
    public void DuplicateEmailTakesPrecedenceOverDuplicateUsername()
    {
        var errors = new IdentityErrorDescriber();
        var result = IdentityResult.Failed(errors.DuplicateUserName("Ada42"), errors.DuplicateEmail("ada@example.test"));

        Assert.Equal("A member with that email already exists.", RegistrationController.CreationError(result));
    }
}
