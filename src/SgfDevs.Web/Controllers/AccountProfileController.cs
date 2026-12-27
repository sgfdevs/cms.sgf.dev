using System;
using System.IO;
using System.Linq;
using System.Net.Mail;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using SgfDevs.Extensions;
using SgfDevs.Members;
using SGFDevs.ViewModels;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.IO;
using Umbraco.Cms.Core.Mapping;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.PropertyEditors;
using Umbraco.Cms.Core.PublishedCache;
using Umbraco.Cms.Core.Security;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Core.Services.Navigation;
using Umbraco.Cms.Core.Strings;
using Umbraco.Extensions;
using Group = Umbraco.Cms.Web.Common.PublishedModels.Group;

namespace SGFDevs.Controllers;

[ApiController]
[Route("api/account")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[TypeFilter<ProfileMemberFilter>]
[AutoValidateAntiforgeryToken]
[ProducesResponseType(StatusCodes.Status401Unauthorized)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable, "application/problem+json")]
public sealed class AccountProfileController(
    IMemberService members,
    IUmbracoMapper mapper,
    DirectoryHelper directory,
    IDocumentCacheService documents,
    IDocumentNavigationQueryService navigation,
    IMediaService media,
    IDataProtectionProvider protection) : ControllerBase
{
    private async Task<IMember?> RefreshMemberAsync()
    {
        var memberKey = HttpContext.Features.GetRequiredFeature<IMember>().Key;
        var member = await MemberAccess.GetSessionMemberAsync(members, mapper, memberKey);
        if (member == null)
        {
            await HttpContext.SignOutAsync(IdentityConstants.ApplicationScheme);
        }

        return member;
    }

    [HttpGet("profile")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult<AccountProfile>> GetProfile([FromServices] MemberConverter converter)
    {
        var member = HttpContext.Features.GetRequiredFeature<IMember>();
        var profile = converter.FromMember(member);
        if (profile == null)
        {
            return Problem(statusCode: StatusCodes.Status503ServiceUnavailable);
        }

        var skills = await SkillOptionsAsync();
        var groups = await GroupOptionsAsync();
        if (skills == null || groups == null)
        {
            return Problem(statusCode: StatusCodes.Status503ServiceUnavailable);
        }

        return new AccountProfile
        {
            Email = member.Email,
            FirstName = profile.FirstName,
            LastName = profile.LastName,
            JobTitle = profile.JobTitle,
            Image = profile.ProfileImage?.GetImageUrl(width: 200, height: 200),
            AboutText = member.GetValue<string>("aboutText") ?? string.Empty,
            SkillOptions = skills,
            GroupOptions = groups,
            Skills = new ProfilePicker(member.GetValue<string>("skillsTags"), skills).Visible,
            Groups = new ProfilePicker(member.GetValue<string>("groups"), groups).Visible,
            City = profile.City,
            State = profile.State,
            AvailableForHire = profile.AvailableForHire,
            AvailableForContractWork = profile.AvailableForContractWork,
            TwitterUrl = profile.TwitterUrl,
            TwitchUrl = profile.TwitchUrl,
            FacebookUrl = profile.FacebookUrl,
            InstagramUrl = profile.InstagramUrl,
            LinkedInUrl = profile.LinkedInUrl,
            MeetupUrl = profile.MeetupUrl,
            WebsiteUrl = profile.WebsiteUrl,
            YouTubeUrl = profile.YouTubeUrl
        };
    }

    [HttpPost("profile")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> UpdateProfile([FromBody] ProfileUpdateRequest profile)
    {
        var email = profile.Email.Trim();
        var validAddress = MailAddress.TryCreate(email, out var address);
        if (!validAddress || address?.Address != email)
        {
            ModelState.AddModelError(nameof(profile.Email), "The Email field is not a valid e-mail address.");
        }

        var fullName = string.Join(" ", new[] { profile.FirstName, profile.LastName }
            .Where(value => !string.IsNullOrWhiteSpace(value)));
        if (fullName.Length > 255)
        {
            ModelState.AddModelError(string.Empty, "The full name cannot exceed 255 characters.");
        }

        var skills = await SkillOptionsAsync();
        var groups = await GroupOptionsAsync();
        if (skills == null || groups == null)
        {
            return Problem(statusCode: StatusCodes.Status503ServiceUnavailable);
        }

        var member = await RefreshMemberAsync();
        if (member == null)
        {
            return Unauthorized();
        }

        var skillPicker = new ProfilePicker(member.GetValue<string>("skillsTags"), skills);
        var groupPicker = new ProfilePicker(member.GetValue<string>("groups"), groups);
        if (!skillPicker.MatchesOriginal(profile.OriginalSkills) || !groupPicker.MatchesOriginal(profile.OriginalGroups))
        {
            return ProfileUpdateFailed();
        }

        var updatedSkills = skillPicker.Update(profile.Skills);
        if (updatedSkills == null)
        {
            ModelState.AddModelError(nameof(profile.Skills), "Select valid skills.");
        }

        var updatedGroups = groupPicker.Update(profile.Groups);
        if (updatedGroups == null)
        {
            ModelState.AddModelError(nameof(profile.Groups), "Select valid groups.");
        }

        if (!ModelState.IsValid)
        {
            return ValidationProblem(ModelState);
        }

        Guid? imageKey = null;
        if (!string.IsNullOrEmpty(profile.ImageToken))
        {
            imageKey = ProfileImageUpload.ReadToken(protection, member.Key, profile.ImageToken);
            if (imageKey == null || !IsMemberImage(imageKey.Value))
            {
                ModelState.AddModelError(nameof(profile.ImageToken), "Upload your profile image again.");
                return ValidationProblem(ModelState);
            }
        }

        if (members.GetMembersByEmail(email).Any(other => other.Key != member.Key))
        {
            ModelState.AddModelError(nameof(profile.Email), "A member with that email already exists.");
            return ValidationProblem(ModelState);
        }

        if (!string.IsNullOrWhiteSpace(fullName))
        {
            member.Name = fullName;
        }

        if (!string.Equals(member.Email, email, StringComparison.OrdinalIgnoreCase))
        {
            member.EmailConfirmedDate = null;
        }

        member.Email = email;
        SetProfileFields(member, profile);
        member.SetValue("skillsTags", updatedSkills);
        member.SetValue("groups", updatedGroups);
        if (imageKey.HasValue)
        {
            member.SetValue("profileImage", ImagePicker(imageKey.Value));
        }

        var saved = members.Save(member);
        if (!saved.Success)
        {
            return ProfileUpdateFailed();
        }

        return NoContent();
    }

    private static void SetProfileFields(IMember member, ProfileFields profile)
    {
        member.SetValue("firstName", profile.FirstName);
        member.SetValue("lastName", profile.LastName);
        member.SetValue("jobTitle", profile.JobTitle);
        member.SetValue("aboutText", profile.AboutText);
        member.SetValue("city", profile.City);
        member.SetValue("state", profile.State);
        member.SetValue("availableForHire", profile.AvailableForHire);
        member.SetValue("availableForContractWork", profile.AvailableForContractWork);
        member.SetValue("twitterUrl", profile.TwitterUrl);
        member.SetValue("twitchUrl", profile.TwitchUrl);
        member.SetValue("facebookUrl", profile.FacebookUrl);
        member.SetValue("instagramUrl", profile.InstagramUrl);
        member.SetValue("linkedInUrl", profile.LinkedInUrl);
        member.SetValue("meetupUrl", profile.MeetupUrl);
        member.SetValue("websiteUrl", profile.WebsiteUrl);
        member.SetValue("youTubeUrl", profile.YouTubeUrl);
    }

    private ActionResult ProfileUpdateFailed()
    {
        ModelState.AddModelError(string.Empty, "Unable to update your profile.");
        return ValidationProblem(ModelState);
    }

    [HttpPost("image")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(ProfileImageUpload.MaxBytes + 64 * 1024)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<ActionResult<ProfileImageResult>> UploadImage(IFormFile image,
        [FromServices] MediaFileManager files,
        [FromServices] MediaUrlGeneratorCollection mediaUrls,
        [FromServices] IShortStringHelper strings,
        [FromServices] IContentTypeBaseServiceProvider contentTypes)
    {
        using var output = new MemoryStream();
        var extension = ProfileImageUpload.Encode(image, output);
        if (extension == null)
        {
            ModelState.AddModelError(nameof(image), "Upload a valid PNG, JPEG or GIF image.");
            return ValidationProblem(ModelState);
        }

        var member = await RefreshMemberAsync();
        if (member == null || string.IsNullOrWhiteSpace(member.GetValue<string>("username")))
        {
            return Unauthorized();
        }

        var folder = MemberMediaFolder();
        if (folder == null)
        {
            return Problem(statusCode: StatusCodes.Status503ServiceUnavailable);
        }

        var name = Guid.NewGuid().ToString("N");
        var item = media.CreateMedia(name, folder, Constants.Conventions.MediaTypes.Image);

        output.Position = 0;
        item.SetValue(files, mediaUrls, strings, contentTypes, Constants.Conventions.Media.File, name + extension, output);

        var saved = media.Save(item);
        if (!saved.Success)
        {
            ModelState.AddModelError(nameof(image), "Unable to save your profile image.");
            return ValidationProblem(ModelState);
        }

        var token = ProfileImageUpload.CreateToken(protection, member.Key, item.Key);
        return new ProfileImageResult(token);
    }

    private IMedia? MemberMediaFolder()
    {
        return media.GetRootMedia().FirstOrDefault(item =>
            item.Name.InvariantEquals("Members") &&
            !item.Trashed &&
            item.ContentType.Alias == Constants.Conventions.MediaTypes.Folder);
    }

    private bool IsMemberImage(Guid key)
    {
        var folder = MemberMediaFolder();
        var image = media.GetById(key);
        return folder != null && image is { Trashed: false, ContentType.Alias: Constants.Conventions.MediaTypes.Image }
            && image.ParentId == folder.Id;
    }

    private async Task<ProfileOption[]?> SkillOptionsAsync()
    {
        var skills = await directory.TryGetSkillsAsync();
        return skills?.Select(skill => new ProfileOption(skill.Key,
            string.IsNullOrEmpty(skill.DisplayName) ? skill.Name : skill.DisplayName)).ToArray();
    }

    private async Task<ProfileOption[]?> GroupOptionsAsync()
    {
        var groups = await documents.GetHomeDescendantsAsync(navigation, Group.ModelTypeAlias);
        return groups?.OfType<Group>().Select(group => new ProfileOption(group.Key, group.Name)).ToArray();
    }

    internal static string ImagePicker(Guid mediaKey) => JsonSerializer.Serialize(new[]
    {
        new { key = Guid.NewGuid(), mediaKey, crops = Array.Empty<object>() }
    });
}

internal sealed class ProfileMemberFilter(IMemberManager manager, IMemberService members, IUmbracoMapper mapper)
    : IAsyncAuthorizationFilter
{
    public async Task OnAuthorizationAsync(AuthorizationFilterContext context)
    {
        var current = await manager.GetCurrentMemberAsync();
        var member = await MemberAccess.GetSessionMemberAsync(members, mapper, current?.Key);
        if (member == null)
        {
            if (context.HttpContext.User.Identity?.IsAuthenticated == true)
            {
                await context.HttpContext.SignOutAsync(IdentityConstants.ApplicationScheme);
            }

            context.Result = new UnauthorizedResult();
            return;
        }

        context.HttpContext.Features.Set(member);
    }
}
