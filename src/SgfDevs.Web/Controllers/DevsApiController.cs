using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Examine;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using SgfDevs.Extensions;
using SgfDevs.Members;
using SgfDevs.Newsletter;
using SGFDevs.ViewModels;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.IO;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Persistence.Repositories;
using Umbraco.Cms.Core.PropertyEditors;
using Umbraco.Cms.Core.Security;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Core.Strings;
using Umbraco.Cms.Infrastructure.Scoping;
using Umbraco.Cms.Web.Common.Filters;
using Umbraco.Extensions;
using Member = Umbraco.Cms.Web.Common.PublishedModels.Member;
using Tag = Umbraco.Cms.Web.Common.PublishedModels.Tag;

namespace SGFDevs.Controllers;

[ApiController]
public class DevsApiController : Controller
{
    private DirectoryHelper _directoryHelper;
    private IMemberService _memberService;
    private IExamineManager _examineManager;
    private IMemberManager _memberManager;
    private IMediaService _mediaService;
    private MediaFileManager _mediaFileManager;
    private IShortStringHelper _shortStringHelper;
    private IContentTypeBaseServiceProvider _contentTypeBaseServiceProvider;
    private MediaUrlGeneratorCollection _mediaUrlGeneratorCollection;
    private NewsletterHelper _newsletterHelper;
    private readonly MemberConverter _memberConverter;
    private readonly MemberTagDisplayService _memberTagDisplayService;


    public DevsApiController(
        DirectoryHelper directoryHelper,
        IMemberService memberService,
        IExamineManager examineManager,
        IMemberManager memberManager,
        IMediaService mediaService,
        MediaFileManager mediaFileManager,
        IShortStringHelper shortStringHelper,
        IContentTypeBaseServiceProvider contentTypeBaseServiceProvider,
        MediaUrlGeneratorCollection mediaUrlGeneratorCollection,
        NewsletterHelper newsletterHelper,
        MemberConverter memberConverter,
        MemberTagDisplayService memberTagDisplayService
    )
    {
        _directoryHelper = directoryHelper;
        _memberService = memberService;
        _examineManager = examineManager;
        _memberManager = memberManager;
        _mediaService = mediaService;
        _mediaFileManager = mediaFileManager;
        _shortStringHelper = shortStringHelper;
        _contentTypeBaseServiceProvider = contentTypeBaseServiceProvider;
        _mediaUrlGeneratorCollection = mediaUrlGeneratorCollection;
        _newsletterHelper = newsletterHelper;
        _memberConverter = memberConverter;
        _memberTagDisplayService = memberTagDisplayService;
    }

    // GET
    [Route("api/tags/skills")]
    public async Task<IEnumerable<string>> GetAllSkills()
    {
        var skills = await _directoryHelper.GetSkillsAsync();
        return skills.Select(SkillLabel);
    }

    [HttpGet("api/directory/filters/skills")]
    public async Task<ActionResult<IEnumerable<SkillFilter>>> GetSkillsFilters()
    {
        var skills = await _directoryHelper.GetSkillsAsync();
        return Ok(skills.Select(skill => new SkillFilter(skill.Id, SkillLabel(skill))));
    }

    [HttpGet("api/directory/search")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable, "application/problem+json")]
    public ActionResult<DirectoryResponse> GetSearch(
        [FromQuery] int[]? skills, [FromServices] ILogger<DevsApiController> logger)
    {
        if (skills is not { Length: > 0 })
        {
            return DirectoryMembers(featured: false);
        }

        int[] ids = [];
        try
        {
            if (!_examineManager.TryGetIndex(Constants.UmbracoIndexes.MembersIndexName, out var index))
            {
                return Problem(statusCode: StatusCodes.Status503ServiceUnavailable);
            }

            var terms = SkillTerms(skills);
            if (terms.Length > 0)
            {
                ids = index.Searcher.CreateQuery("member")
                    .GroupedOr(["skillIds"], terms)
                    .Execute()
                    .Select(result => int.Parse(result.Id))
                    .ToArray();
            }
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Member index search failed");
            return Problem(statusCode: StatusCodes.Status503ServiceUnavailable);
        }

        var total = _directoryHelper.GetDirectoryMembers().Count();
        if (ids.Length == 0)
        {
            return new DirectoryResponse(total, []);
        }

        var members = ApprovedMembersWithUsernames(_memberService.GetAllMembers(ids))
            .OrderBy(member => member.Name);
        return new DirectoryResponse(total, BuildCards(members, width: 500));
    }

    [HttpGet("api/directory/featured")]
    public ActionResult<DirectoryResponse> GetFeatured() => DirectoryMembers(featured: true);

    private DirectoryResponse DirectoryMembers(bool featured)
    {
        var members = _directoryHelper.GetDirectoryMembers().OrderByDescending(member => member.CreateDate).ToList();
        var selected = featured ? members.GetDailyRandomItems(15) : members;
        var imageWidth = featured ? 250 : 500;
        var cards = BuildCards(ApprovedMembersWithUsernames(selected), imageWidth);
        return new DirectoryResponse(members.Count, cards);
    }

    [HttpGet("api/members/{username}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public ActionResult<MemberProfileResult> GetProfile(string? username,
        [FromServices] IScopeProvider scopes, [FromServices] IMemberRepository repository)
    {
        if (!IsProfileUsername(username))
        {
            return Problem(statusCode: StatusCodes.Status404NotFound);
        }

        using var scope = scopes.CreateScope(autoComplete: true);
        var query = scope.SqlContext.Query<IMember>()
            .Where(m => m.PropertyTypeAlias == "username" && m.ShortStringPropertyValue == username);
        var matches = ApprovedMembersWithUsernames(repository.Get(query))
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
            .Select(skill => new ProfileSkill(SkillLabel(skill), skill.UrlSegment()))
            .ToList() ?? [];

        return new MemberProfileResult(
            Name: $"{member.FirstName} {member.LastName}",
            DisplayName: member.Name,
            JobTitle: member.JobTitle,
            Location: $"{member.City}, {member.State}",
            Image: member.ProfileImage?.GetImageUrl(width: 800) ?? "/images/pipey.jpg",
            Tags: _memberTagDisplayService.GetDisplayMemberTags(member),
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

    [Route("api/profile/image-process")]
    [UmbracoMemberAuthorize]
    public async Task<IActionResult> UploadProfileImage()
    {
        var currentMember = await _memberManager.GetCurrentMemberAsync();
        if (currentMember == null || _memberManager.AsPublishedMember(currentMember) is not { } content)
        {
            return Forbid();
        }

        var username = _memberConverter.FromContent(content).Username;
        if (string.IsNullOrWhiteSpace(username))
        {
            return Forbid();
        }

        if (Request.Form.Files.Count > 0)
        {
            var file = Request.Form.Files[0];

            if (file.Length > 0)
            {
                var filesExtension = System.IO.Path.GetExtension(file.FileName);
                var newFileName = username + filesExtension;
                var membersMediaFolder = _mediaService.GetRootMedia().FirstOrDefault(x => x.Name.InvariantEquals("Members"));
                if (membersMediaFolder == null)
                {
                    return Problem("The Members media folder is missing.");
                }

                var media = _mediaService.CreateMedia(username, membersMediaFolder, Constants.Conventions.MediaTypes.Image);

                media.SetValue(
                    _mediaFileManager,
                    _mediaUrlGeneratorCollection,
                    _shortStringHelper,
                    _contentTypeBaseServiceProvider,
                    Constants.Conventions.Media.File,
                    newFileName,
                    file.OpenReadStream()
                );
                _mediaService.Save(media);

                var imageUdi = new GuidUdi("media", media.Key).ToString();

                return Ok(imageUdi);
            }
        }

        return BadRequest();
    }

    [HttpPost]
    [Route("api/newsletter/signup")]
    public async Task<IActionResult> NewsletterSignUp([FromForm] string email, [FromForm(Name = "name")] string? honeypot)
    {
        if (string.IsNullOrEmpty(honeypot))
        {
            await _newsletterHelper.Subscribe(email);
        }

        return Ok();
    }

    internal static string[] SkillTerms(int[] skills) =>
        skills
            .Where(id => id > 0)
            .Distinct()
            .Select(id => id.ToString(CultureInfo.InvariantCulture))
            .ToArray();

    private static string SkillLabel(Tag skill) =>
        string.IsNullOrEmpty(skill.DisplayName) ? skill.Name : skill.DisplayName;

    private IEnumerable<Member> ApprovedMembersWithUsernames(IEnumerable<IMember> members) =>
        members.Where(member => member.IsApproved)
            .Select(_memberConverter.FromMember)
            .OfType<Member>()
            .Where(member => !string.IsNullOrWhiteSpace(member.Username));

    private IEnumerable<DirectoryResult> BuildCards(IEnumerable<Member> members, int width) =>
        members.Select(member => new DirectoryResult
        {
            Name = member.Name,
            Location = $"{member.City}, {member.State}",
            Image = member.ProfileImage?.GetImageUrl(width) ?? "/images/pipey.jpg",
            Username = member.Username!,
            Tags = _memberTagDisplayService.GetDisplayMemberTags(member)
        });

    internal static bool IsProfileUsername(string? username) =>
        !string.IsNullOrEmpty(username) && username.All(char.IsAsciiLetterOrDigit);
}
