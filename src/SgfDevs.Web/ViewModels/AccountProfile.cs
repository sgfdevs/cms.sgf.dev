using System;
using System.ComponentModel.DataAnnotations;

namespace SGFDevs.ViewModels;

public class ProfileFields
{
    [Required, EmailAddress, MaxLength(255)]
    public string Email { get; init; } = string.Empty;
    [MaxLength(255)]
    public string? FirstName { get; init; }
    [MaxLength(255)]
    public string? LastName { get; init; }
    [MaxLength(255)]
    public string? JobTitle { get; init; }
    public string? AboutText { get; init; }
    [Required]
    public Guid[] Skills { get; init; } = null!;
    [Required]
    public Guid[] Groups { get; init; } = null!;
    [MaxLength(255)]
    public string? City { get; init; }
    [MaxLength(255)]
    public string? State { get; init; }
    public bool AvailableForHire { get; init; }
    public bool AvailableForContractWork { get; init; }
    [MaxLength(255)]
    public string? TwitterUrl { get; init; }
    [MaxLength(255)]
    public string? TwitchUrl { get; init; }
    [MaxLength(255)]
    public string? FacebookUrl { get; init; }
    [MaxLength(255)]
    public string? InstagramUrl { get; init; }
    [MaxLength(255)]
    public string? LinkedInUrl { get; init; }
    [MaxLength(255)]
    public string? MeetupUrl { get; init; }
    [MaxLength(255)]
    public string? WebsiteUrl { get; init; }
    [MaxLength(255)]
    public string? YouTubeUrl { get; init; }
}

public sealed class AccountProfile : ProfileFields
{
    public string? Image { get; init; }
    public required ProfileOption[] SkillOptions { get; init; }
    public required ProfileOption[] GroupOptions { get; init; }
}

public sealed class ProfileUpdateRequest : ProfileFields
{
    [Required]
    public Guid[] OriginalSkills { get; init; } = null!;
    [Required]
    public Guid[] OriginalGroups { get; init; } = null!;
    [MaxLength(1024)]
    public string? ImageToken { get; init; }
}

public sealed record ProfileOption(Guid Key, string Label);
public sealed record ProfileImageResult(string ImageToken);
