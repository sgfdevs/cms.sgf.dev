using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Examine;
using Microsoft.Extensions.Logging;
using SgfDevs.Extensions;
using SGFDevs.ViewModels;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Cache;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Services;
using Umbraco.Extensions;
using Member = Umbraco.Cms.Web.Common.PublishedModels.Member;

namespace SgfDevs.Members;

public sealed class MemberDirectory(
    IMemberService memberService,
    AppCaches caches,
    IExamineManager examineManager,
    MemberConverter converter,
    MemberTagDisplayService tags,
    ILogger<MemberDirectory> logger)
{
    public DirectoryResponse? Search(int[]? skills)
    {
        if (skills is not { Length: > 0 })
        {
            var members = NewestFirst();
            var profiles = converter.ApprovedMembersWithUsernames(members);
            return new DirectoryResponse(members.Count, BuildCards(profiles, width: 500));
        }

        var ids = FindMemberIds(skills);
        if (ids == null)
        {
            return null;
        }

        var total = caches.RuntimeCache.GetCacheItem(
            "SgfDevs.MemberDirectory.EligibleCount",
            () => EligibleMembers().Count(),
            timeout: TimeSpan.FromMinutes(1),
            isSliding: false);
        if (ids.Length == 0)
        {
            return new DirectoryResponse(total, []);
        }

        var matches = converter.ApprovedMembersWithUsernames(memberService.GetAllMembers(ids))
            .OrderBy(member => member.Name);
        return new DirectoryResponse(total, BuildCards(matches, width: 500));
    }

    public DirectoryResponse GetFeatured()
    {
        var members = NewestFirst();
        var selected = members.GetDailyRandomItems(15);
        var profiles = converter.ApprovedMembersWithUsernames(selected);
        return new DirectoryResponse(members.Count, BuildCards(profiles, width: 250));
    }

    private IEnumerable<IMember> EligibleMembers() =>
        memberService.GetAll(0, 500, out _)
            .Where(member => member.IsApproved
                && !string.IsNullOrWhiteSpace(member.GetValue<string>("username")));

    private List<IMember> NewestFirst() =>
        EligibleMembers().OrderByDescending(member => member.CreateDate).ToList();

    private int[]? FindMemberIds(int[] skills)
    {
        try
        {
            var foundIndex = examineManager.TryGetIndex(Constants.UmbracoIndexes.MembersIndexName, out var index);
            if (!foundIndex)
            {
                return null;
            }

            var terms = SkillTerms(skills);
            if (terms.Length == 0)
            {
                return [];
            }

            return index.Searcher.CreateQuery("member")
                .GroupedOr(["skillIds"], terms)
                .Execute()
                .Select(result => int.Parse(result.Id))
                .ToArray();
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Member index search failed");
            return null;
        }
    }

    internal static string[] SkillTerms(int[] skills) =>
        skills
            .Where(id => id > 0)
            .Distinct()
            .Select(id => id.ToString(CultureInfo.InvariantCulture))
            .ToArray();

    private IEnumerable<DirectoryResult> BuildCards(IEnumerable<Member> members, int width) =>
        members.Select(member => new DirectoryResult
        {
            Name = member.Name,
            Location = string.Join(", ", new[] { member.City, member.State }
                .Where(part => !string.IsNullOrWhiteSpace(part))),
            Image = member.ProfileImage?.GetImageUrl(width) ?? "/images/pipey.jpg",
            Username = member.Username!,
            Tags = tags.GetDisplayMemberTags(member)
        });
}
