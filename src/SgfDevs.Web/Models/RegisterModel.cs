using System.ComponentModel.DataAnnotations;

namespace SgfDevs.Models;

public sealed class RegisterModel
{
    [Required]
    [Display(Name = "First Name")]
    public string FirstName { get; set; } = string.Empty;

    [Required]
    [Display(Name = "Last Name")]
    public string LastName { get; set; } = string.Empty;

    [Required]
    [EmailAddress]
    public string Email
    {
        get;
        set => field = value?.ToLower().Trim() ?? string.Empty;
    } = string.Empty;

    [Required]
    [RegularExpression("^[a-zA-Z0-9]*$", ErrorMessage = "Only alpha numeric characters allowed.")]
    public string Username { get; set; } = string.Empty;

    [Required]
    [DataType(DataType.Password)]
    [StringLength(PasswordValidationRules.MaximumLength)]
    [RegularExpression(PasswordValidationRules.Pattern, ErrorMessage = PasswordValidationRules.ErrorMessage)]
    public string Password { get; set; } = string.Empty;

    [Required]
    [Display(Name = "Null Check")]
    [RegularExpression("SGF|sgf", ErrorMessage = "Better luck next time.")]
    public string ChallengeQuestion { get; set; } = string.Empty;
}
