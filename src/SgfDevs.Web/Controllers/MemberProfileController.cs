using System;
using System.Linq;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using SgfDevs.Extensions;
using SgfDevs.Members;
using SGFDevs.ViewModels;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Persistence.Repositories;
using Umbraco.Cms.Infrastructure.Scoping;
using Umbraco.Extensions;
using Tag = Umbraco.Cms.Web.Common.PublishedModels.Tag;

namespace SGFDevs.Controllers;

[ApiController]
public sealed class MemberProfileController(
    IScopeProvider scopes,
    IMemberRepository repository,
    MemberConverter converter,
    MemberTagDisplayService tags) : ControllerBase
{
    [HttpGet("api/members/{username}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public ActionResult<MemberProfileResult> GetProfile(string? username)
    {
        if (!IsProfileUsername(username))
        {
            return Problem(statusCode: StatusCodes.Status404NotFound);
        }

        using var scope = scopes.CreateScope(autoComplete: true);
        var query = scope.SqlContext.Query<IMember>()
            .Where(m => m.PropertyTypeAlias == "username" && m.ShortStringPropertyValue == username);
        var matches = converter.ApprovedMembersWithUsernames(repository.Get(query))
            .Where(candidate => string.Equals(candidate.Username, username, StringComparison.OrdinalIgnoreCase))
            .Take(2)
            .ToList();

        if (matches.Count != 1)
        {
            return Problem(statusCode: StatusCodes.Status404NotFound);
        }

        var member = matches[0];
        var createDate = member.GetProperty("CreateDate")?.GetValue() as DateTime?;
        var memberSince = createDate?.ToString("MMMM yyyy");
        var skills = member.SkillsTags?.OfType<Tag>()
            .Select(skill => new ProfileSkill(MemberSkills.Label(skill), skill.UrlSegment()))
            .ToList() ?? [];

        return new MemberProfileResult(
            Name: $"{member.FirstName} {member.LastName}",
            DisplayName: member.Name,
            JobTitle: member.JobTitle,
            Location: $"{member.City}, {member.State}",
            Image: member.ProfileImage?.GetImageUrl(width: 800) ?? "/images/pipey.jpg",
            Tags: tags.GetDisplayMemberTags(member),
            MemberSince: memberSince,
            AvailableForWork: member.AvailableForContractWork || member.AvailableForHire,
            WebsiteUrl: member.WebsiteUrl,
            TwitterUrl: member.TwitterUrl,
            LinkedInUrl: member.LinkedInUrl,
            FacebookUrl: member.FacebookUrl,
            InstagramUrl: member.InstagramUrl,
            YouTubeUrl: member.YouTubeUrl,
            AboutText: member.AboutText?.ToHtmlString(),
            Skills: skills);
    }

    internal static bool IsProfileUsername(string? username) =>
        !string.IsNullOrEmpty(username) && username.All(char.IsAsciiLetterOrDigit);
}
