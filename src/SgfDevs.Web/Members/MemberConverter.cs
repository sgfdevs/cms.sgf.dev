using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Models.PublishedContent;
using Umbraco.Cms.Core.PublishedCache;
using Umbraco.Extensions;
using Member = Umbraco.Cms.Web.Common.PublishedModels.Member;

namespace SgfDevs.Members;

public class MemberConverter(
    IPublishedValueFallback publishedValueFallback,
    IPublishedMemberCache publishedMemberCache,
    MemberTagDisplayService tags)
{

    public Member FromContent(IPublishedContent publishedContent)
    {
        return new Member(publishedContent, publishedValueFallback);
    }

    public Member? FromMember(IMember member)
    {
        var content = publishedMemberCache.Get(member);
        return content == null ? null : FromContent(content);
    }

    public PublicMember? ToPublicMember(IPublishedContent? content)
    {
        if (content is not IPublishedMember { IsApproved: true } ||
            content.ContentType is not { ItemType: Member.ModelItemType, Alias: Member.ModelTypeAlias })
        {
            return null;
        }

        var member = FromContent(content);
        return new PublicMember(
            member.Name,
            member.FirstName,
            member.LastName,
            member.Username,
            member.ProfileImage?.Url(),
            member.City,
            member.State,
            member.JobTitle,
            member.OfficerTitle,
            member.OfficerBio?.ToHtmlString(),
            tags.GetDisplayMemberTags(member));
    }
}
