using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.PropertyEditors;
using Umbraco.Cms.Core.PublishedCache;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Core.Services.Navigation;
using Umbraco.Extensions;
using Member = Umbraco.Cms.Web.Common.PublishedModels.Member;
using Tag = Umbraco.Cms.Web.Common.PublishedModels.Tag;
using TagGroup = Umbraco.Cms.Web.Common.PublishedModels.TagGroup;

namespace SgfDevs.Members;

public class DirectoryHelper(
    IMemberService memberService,
    IPublishedContentTypeCache contentTypes,
    IDocumentCacheService documents,
    IDocumentNavigationQueryService navigation)
{
    public async Task<List<Tag>> GetSkillsAsync() => await TryGetSkillsAsync() ?? [];

    internal async Task<List<Tag>?> TryGetSkillsAsync()
    {
        var property = Member.GetModelPropertyType(contentTypes, member => member.SkillsTags);
        var picker = property?.DataType.ConfigurationObject as MultiNodePickerConfiguration;
        if (SkillGroupKey(picker?.TreeSource) is not Guid key)
        {
            return null;
        }

        var group = await documents.GetByKeyAsync(key, preview: false);
        if (group is not TagGroup)
        {
            return null;
        }

        var foundChildren = navigation.TryGetChildrenKeysOfType(key, Tag.ModelTypeAlias, out var children);
        if (!foundChildren)
        {
            return null;
        }

        var tags = await documents.GetByKeysAsync(children.ToArray(), preview: false);
        return tags.OfType<Tag>().ToList();
    }

    internal static Guid? SkillGroupKey(MultiNodePickerConfigurationTreeSource? source)
    {
        if (source is not { ObjectType: "content", StartNodeId: Guid key, DynamicRoot: null } ||
            key == Guid.Empty || !string.IsNullOrWhiteSpace(source.StartNodeQuery))
        {
            return null;
        }

        return key;
    }

    public IEnumerable<IMember> GetDirectoryMembers() =>
        memberService.GetAll(0, 500, out _)
            .Where(member => member.IsApproved
                && !string.IsNullOrWhiteSpace(member.GetValue<string>("username"))
                && !string.IsNullOrEmpty(member.GetValue<string>("City"))
                && !string.IsNullOrEmpty(member.GetValue<string>("State")));
}
