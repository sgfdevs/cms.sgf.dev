using System.Collections.Generic;

namespace SgfDevs.Members;

public sealed record PublicMember(
    string Name,
    string? FirstName,
    string? LastName,
    string? Username,
    string? ImageUrl,
    string? City,
    string? State,
    string? JobTitle,
    string? OfficerTitle,
    string? OfficerBio,
    IReadOnlyList<string> Tags);
