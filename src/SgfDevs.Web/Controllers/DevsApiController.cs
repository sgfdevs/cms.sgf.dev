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
using Umbraco.Cms.Web.Common;
using Umbraco.Cms.Web.Common.Filters;
using Umbraco.Extensions;
using Home = Umbraco.Cms.Web.Common.PublishedModels.Home;
using Member = Umbraco.Cms.Web.Common.PublishedModels.Member;
using MemberProfile = Umbraco.Cms.Web.Common.PublishedModels.MemberProfile;
using Tag = Umbraco.Cms.Web.Common.PublishedModels.Tag;

namespace SGFDevs.Controllers;

[ApiController]
public class DevsApiController : Controller
{
    private DirectoryHelper _directoryHelper;
    private IMemberService _memberService;
    private IExamineManager _examineManager;
    private UmbracoHelper _helper;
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
        UmbracoHelper helper,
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
        _helper = helper;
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
    public IEnumerable<string> GetAllSkills()
    {
        var skills = _directoryHelper.GetSkills().ToList();
        return skills.Select(x => string.IsNullOrEmpty(x.DisplayName) ? x.Name : x.DisplayName);
    }

    [HttpGet("api/directory/filters/skills")]
    public ActionResult<IEnumerable<SkillFilter>> GetSkillsFilters()
    {
        return Ok(_directoryHelper.GetSkills().Select(skill =>
            new SkillFilter(SkillLabel(skill), skill.Id, skill.Key, false)));
    }

    private const string DirectoryTotalHeader = "X-Directory-Total";

    [HttpGet("api/directory/search")]
    [ProducesResponseType(StatusCodes.Status200OK, Description =
        $"With includeTotal=true, the {DirectoryTotalHeader} header contains the unfiltered directory count, even when no skills match.")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable, "application/problem+json")]
    public ActionResult<IEnumerable<DirectoryResult>> GetSearch(
        [FromQuery] string[]? skills, [FromServices] ILogger<DevsApiController> logger,
        [FromQuery] bool includeTotal = false)
    {
        var filters = ParseSkills(skills);
        if (filters.Length == 0)
        {
            var directory = PublicMembers(_directoryHelper.GetAllMembers()).ToList();
            return SearchResults(Response.Headers, BuildCards(directory, 500), includeTotal ? directory.Count : null);
        }

        int[] ids;
        try
        {
            if (!_examineManager.TryGetIndex(Constants.UmbracoIndexes.MembersIndexName, out var index))
                return Problem(statusCode: StatusCodes.Status503ServiceUnavailable);

            ids = index.Searcher.CreateQuery("member")
                .GroupedOr(["nodeName", "skillKeys", "skillsTags", "skills", "skillIds"], filters)
                .Execute()
                .Select(result => int.Parse(result.Id))
                .ToArray();
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Member index search failed");
            return Problem(statusCode: StatusCodes.Status503ServiceUnavailable);
        }

        int? total = includeTotal ? PublicMembers(_directoryHelper.GetMembersWithLocation()).Count() : null;
        if (ids.Length == 0)
            return SearchResults(Response.Headers, [], total);

        var members = PublicMembers(_memberService.GetAllMembers(ids)).OrderBy(member => member.Name);
        return SearchResults(Response.Headers, BuildCards(members, 500), total);
    }

    internal static OkObjectResult SearchResults(IHeaderDictionary headers, IEnumerable<DirectoryResult> cards, int? total)
    {
        if (total.HasValue)
            headers[DirectoryTotalHeader] = total.Value.ToString(CultureInfo.InvariantCulture);

        return new OkObjectResult(cards);
    }

    [HttpGet("api/directory/featured")]
    public ActionResult<FeaturedMembers> GetFeatured()
    {
        var members = PublicMembers(_directoryHelper.GetAllMembers()).ToList();
        return new FeaturedMembers(members.Count, BuildCards(members.GetDailyRandomItems(15), 250));
    }

    [HttpGet("api/members/{username}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public ActionResult<MemberProfileResult> GetProfile(string? username,
        [FromServices] IScopeProvider scopes, [FromServices] IMemberRepository repository)
    {
        if (!IsProfileUsername(username))
            return Problem(statusCode: StatusCodes.Status404NotFound);

        using var scope = scopes.CreateScope(autoComplete: true);
        var query = scope.SqlContext.Query<IMember>()
            .Where(m => m.PropertyTypeAlias == "username" && m.ShortStringPropertyValue == username);
        var matches = PublicMembers(repository.Get(query))
            .Where(m => string.Equals(m.Username, username, StringComparison.OrdinalIgnoreCase));
        if (matches.Take(2).ToList() is not [var member])
            return Problem(statusCode: StatusCodes.Status404NotFound);

        return new MemberProfileResult(
            $"{member.FirstName} {member.LastName}",
            member.Name,
            member.JobTitle,
            $"{member.City}, {member.State}",
            member.ProfileImage?.GetImageUrl(width: 800) ?? "/images/pipey.jpg",
            _memberTagDisplayService.GetDisplayMemberTags(member),
            (member.GetProperty("CreateDate")?.GetValue() as DateTime?)?.ToString("MMMM yyyy"),
            member.AvailableForContractWork || member.AvailableForHire,
            member.WebsiteUrl,
            member.TwitterUrl,
            member.LinkedInUrl,
            member.FacebookUrl,
            member.InstagramUrl,
            member.YouTubeUrl,
            member.AboutText?.ToHtmlString(),
            member.SkillsTags?.OfType<Tag>()
                .Select(skill => new ProfileSkill(SkillLabel(skill), skill.UrlSegment()))
                .ToList() ?? []);
    }

    [Route("api/profile/image-process")]
    [UmbracoMemberAuthorize]
    public async Task<IActionResult> UploadProfileImage()
    {
        var currentMember = await _memberManager.GetCurrentMemberAsync();
        if (currentMember == null || _memberManager.AsPublishedMember(currentMember) is not { } content)
            return Forbid();

        var username = _memberConverter.FromContent(content).Username;
        if (string.IsNullOrWhiteSpace(username))
            return Forbid();

        if (Request.Form.Files.Count > 0)
        {
            var file = Request.Form.Files[0];

            if (file.Length > 0)
            {
                var filesExtension = System.IO.Path.GetExtension(file.FileName);
                var newFileName = username + filesExtension;
                var membersMediaFolder = _mediaService.GetRootMedia().FirstOrDefault(x => x.Name.InvariantEquals("Members"));
                if (membersMediaFolder == null)
                    return Problem("The Members media folder is missing.");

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

    internal static string[] ParseSkills(string[]? skills) =>
        string.Join(',', skills ?? []).Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

    private static string SkillLabel(Tag skill) =>
        string.IsNullOrEmpty(skill.DisplayName) ? skill.Name : skill.DisplayName;

    private IEnumerable<Member> PublicMembers(IEnumerable<IMember> members) =>
        members.Where(member => member.IsApproved)
            .Select(_memberConverter.FromMember)
            .OfType<Member>()
            .Where(member => !string.IsNullOrWhiteSpace(member.Username));

    private IEnumerable<DirectoryResult> BuildCards(IEnumerable<Member> members, int width)
    {
        var root = _helper.ContentAtRoot().OfType<Home>().FirstOrDefault()
            ?.Descendants<MemberProfile>().FirstOrDefault()?.Url();

        return members.Select(member => new DirectoryResult
        {
            Name = member.Name,
            Location = $"{member.City}, {member.State}",
            Image = member.ProfileImage?.GetImageUrl(width) ?? "/images/pipey.jpg",
            Url = ProfileUrl(root, member.Username),
            Tags = _memberTagDisplayService.GetDisplayMemberTags(member)
        });
    }

    internal static bool IsProfileUsername(string? username) =>
        !string.IsNullOrEmpty(username) && username.All(char.IsAsciiLetterOrDigit);

    internal static string? ProfileUrl(string? root, string? username) =>
        string.IsNullOrWhiteSpace(root) || root == "#" || !IsProfileUsername(username)
            ? null
            : $"{root.TrimEnd('/')}/{username}";
}
