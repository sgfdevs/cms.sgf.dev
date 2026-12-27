using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using SgfDevs.Models;

namespace SGFDevs.ViewModels;

public sealed class MemberSession
{
    public string? Name { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? RequestToken { get; init; }
}

public sealed class AccountAntiforgeryToken(string requestToken)
{
    public string RequestToken { get; } = requestToken;
}

public sealed class MemberLoginRequest
{
    [Required]
    [Display(Name = "User name")]
    public string Username { get; init; } = string.Empty;

    [Required]
    [DataType(DataType.Password)]
    [StringLength(PasswordValidationRules.MaximumLength)]
    public string Password { get; init; } = string.Empty;
}
