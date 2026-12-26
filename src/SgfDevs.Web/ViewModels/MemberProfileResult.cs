using System.Collections.Generic;

namespace SGFDevs.ViewModels;

public sealed record MemberProfileResult(
    string Name,
    string DisplayName,
    string? JobTitle,
    string Location,
    string Image,
    IReadOnlyList<string> Tags,
    string? MemberSince,
    bool AvailableForWork,
    string? WebsiteUrl,
    string? TwitterUrl,
    string? LinkedInUrl,
    string? FacebookUrl,
    string? InstagramUrl,
    string? YouTubeUrl,
    string? AboutText,
    IReadOnlyList<ProfileSkill> Skills);

public sealed record ProfileSkill(string Label, string? Segment);
