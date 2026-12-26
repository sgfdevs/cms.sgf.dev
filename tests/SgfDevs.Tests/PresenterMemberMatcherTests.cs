using System;
using System.Collections.Generic;
using SgfDevs.Events.Sync;
using SgfDevs.Events.Sync.Sessionize;
using Xunit;

namespace SgfDevs.Tests;

public class PresenterMemberMatcherTests
{
    [Fact]
    public void MatchPresenters_AssignsMemberKeyWhenExactlyOneMemberMatches()
    {
        var memberKey = Guid.NewGuid();
        var matcher = CreateMatcher(new Dictionary<string, IReadOnlyList<Guid>>
        {
            ["bertram gilfoyle"] = [memberKey]
        });

        var presenter = new ExternalPresenter("speaker-1", "Bertram   Gilfoyle", null);

        var results = matcher.MatchPresenters([presenter]);

        var result = Assert.Single(results);
        var member = Assert.IsAssignableFrom<MemberPresenter>(result.Value);
        Assert.Equal(memberKey, member.MemberKey);
    }

    [Fact]
    public void MatchPresenters_LeavesPresenterUnchangedWhenNoMembersMatch()
    {
        var matcher = CreateMatcher(new Dictionary<string, IReadOnlyList<Guid>>());

        var presenter = new ExternalPresenter("speaker-1", "Bertram Gilfoyle", null);

        var results = matcher.MatchPresenters([presenter]);

        var result = Assert.Single(results);
        var external = Assert.IsAssignableFrom<ExternalPresenter>(result.Value);
        Assert.Equal("speaker-1", external.SessionizeSpeakerId);
        Assert.Equal("Bertram Gilfoyle", external.Name);
    }

    [Fact]
    public void MatchPresenters_LeavesPresenterUnchangedWhenMultipleMembersMatch()
    {
        var matcher = CreateMatcher(new Dictionary<string, IReadOnlyList<Guid>>
        {
            ["bertram gilfoyle"] = [Guid.NewGuid(), Guid.NewGuid()]
        });

        var presenter = new ExternalPresenter("speaker-1", "Bertram Gilfoyle", null);

        var results = matcher.MatchPresenters([presenter]);

        var result = Assert.Single(results);
        var external = Assert.IsAssignableFrom<ExternalPresenter>(result.Value);
        Assert.Equal("speaker-1", external.SessionizeSpeakerId);
        Assert.Equal("Bertram Gilfoyle", external.Name);
    }

    [Fact]
    public void MatchPresenters_DeduplicatesSameMemberReturnedByMultipleSearchTerms()
    {
        var memberKey = Guid.NewGuid();
        var matcher = CreateMatcher(new Dictionary<string, IReadOnlyList<Guid>>
        {
            ["bertram gilfoyle"] = [memberKey],
            ["Bertram   Gilfoyle"] = [memberKey]
        });

        var presenter = new ExternalPresenter("speaker-1", "Bertram   Gilfoyle", null);

        var results = matcher.MatchPresenters([presenter]);

        var result = Assert.Single(results);
        var member = Assert.IsAssignableFrom<MemberPresenter>(result.Value);
        Assert.Equal(memberKey, member.MemberKey);
    }

    private static PresenterMemberMatcher CreateMatcher(IReadOnlyDictionary<string, IReadOnlyList<Guid>> resultsBySearchTerm)
    {
        return new PresenterMemberMatcher(searchTerm => resultsBySearchTerm.GetValueOrDefault(searchTerm, []));
    }
}
