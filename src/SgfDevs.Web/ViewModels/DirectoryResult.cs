using System.Collections.Generic;

namespace SGFDevs.ViewModels;

public sealed record SkillFilter(int Id, string Name);

public sealed record DirectoryResponse(int Total, IEnumerable<DirectoryResult> Members);

public class DirectoryResult
{
    public required string Name { get; init; }
    public required string Location { get; init; }
    public required string Image { get; init; }
    public required string Username { get; init; }
    public required IEnumerable<string> Tags { get; init; }
}
