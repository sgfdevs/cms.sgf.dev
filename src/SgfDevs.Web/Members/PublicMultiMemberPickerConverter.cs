using System;
using System.Collections.Generic;
using System.Linq;
using Umbraco.Cms.Core.DeliveryApi;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Models.PublishedContent;
using Umbraco.Cms.Core.PropertyEditors;
using Umbraco.Cms.Core.PropertyEditors.DeliveryApi;
using Umbraco.Cms.Core.PropertyEditors.ValueConverters;
using Umbraco.Cms.Core.PublishedCache;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Core.Web;

namespace SgfDevs.Members;

public sealed class PublicMultiMemberPickerConverter(
    IUmbracoContextAccessor context, IMemberService members, IApiContentBuilder contentBuilder,
    IApiMediaBuilder mediaBuilder, IPublishedContentCache contentCache, IPublishedMediaCache mediaCache,
    IPublishedMemberCache memberCache, IIdKeyMap keys, MemberConverter converter)
    : MultiNodeTreePickerValueConverter(context, members, contentBuilder, mediaBuilder, contentCache, mediaCache, memberCache),
        IDeliveryApiPropertyValueConverter
{
    // Only the MultiMemberPicker data type in uSync opts into public member output.
    private static readonly Guid DataTypeKey = new("b66f1159-6943-40e6-9ac3-f0c52e8b0174");

    public override bool IsConverter(IPublishedPropertyType propertyType) =>
        base.IsConverter(propertyType) &&
        propertyType.DataType.ConfigurationAs<MultiNodePickerConfiguration>() is
            { TreeSource.ObjectType: "member", MaxNumber: not 1 } &&
        keys.GetKeyForId(propertyType.DataType.Id, UmbracoObjectTypes.DataType).Result == DataTypeKey;

    Type IDeliveryApiPropertyValueConverter.GetDeliveryApiPropertyValueType(IPublishedPropertyType propertyType) =>
        typeof(PublicMember[]);

    object? IDeliveryApiPropertyValueConverter.ConvertIntermediateToDeliveryApiObject(
        IPublishedElement owner, IPublishedPropertyType propertyType, PropertyCacheLevel referenceCacheLevel,
        object? inter, bool preview, bool expanding)
    {
        var selected = base.ConvertIntermediateToObject(owner, propertyType, referenceCacheLevel, inter, preview);
        return (selected as IEnumerable<IPublishedContent>)?.Select(converter.ToPublicMember).OfType<PublicMember>().ToArray();
    }
}
