using System;
using System.Collections.Generic;
using System.Linq;
using SgfDevs.Events.Sync.Sessionize;
using Umbraco.Cms.Core.Persistence.Querying;
using Umbraco.Cms.Core.Services;

namespace SgfDevs.Events.Sync;

public class PresenterMemberMatcher
{
    private readonly Func<string, IReadOnlyList<Guid>> _findMembersByDisplayName;

    public PresenterMemberMatcher(IMemberService memberService)
    {
        _findMembersByDisplayName = searchTerm => FindMembersByDisplayName(memberService, searchTerm);
    }

    internal PresenterMemberMatcher(Func<string, IReadOnlyList<Guid>> findMembersByDisplayName)
    {
        _findMembersByDisplayName = findMembersByDisplayName;
    }

    public IReadOnlyList<ImportedPresenter> MatchPresenters(IReadOnlyList<ExternalPresenter> presenters)
    {
        return presenters
            .Select(MatchPresenter)
            .ToList();
    }

    private ImportedPresenter MatchPresenter(ExternalPresenter presenter)
    {
        var memberKeys = BuildSearchTerms(presenter.Name)
            .SelectMany(_findMembersByDisplayName)
            .Distinct()
            .ToList();

        return memberKeys.Count == 1 ? new MemberPresenter(memberKeys[0]) : presenter;
    }

    private static IReadOnlyList<string> BuildSearchTerms(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return [];
        }

        var trimmedName = name.Trim();
        var parts = trimmedName.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var normalizedName = string.Join(' ', parts).ToLowerInvariant();

        if (string.Equals(normalizedName, trimmedName, StringComparison.OrdinalIgnoreCase))
        {
            return [normalizedName];
        }

        return [normalizedName, trimmedName];
    }

    private static IReadOnlyList<Guid> FindMembersByDisplayName(IMemberService memberService, string searchTerm)
    {
        const int pageIndex = 0;
        const int pageSize = 10;
        long totalRecords;

        return memberService
            .FindMembersByDisplayName(searchTerm, pageIndex, pageSize, out totalRecords, StringPropertyMatchType.Exact)
            .Select(member => member.Key)
            .ToList();
    }
}
