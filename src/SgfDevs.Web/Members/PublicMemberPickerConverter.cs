using System;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Models.PublishedContent;
using Umbraco.Cms.Core.PropertyEditors;
using Umbraco.Cms.Core.PropertyEditors.DeliveryApi;
using Umbraco.Cms.Core.PropertyEditors.ValueConverters;
using Umbraco.Cms.Core.PublishedCache;
using Umbraco.Cms.Core.Services;

namespace SgfDevs.Members;

public sealed class PublicMemberPickerConverter(
    IMemberService members, IPublishedMemberCache cache, IExternalMemberService external,
    IIdKeyMap keys, MemberConverter converter)
    : MemberPickerValueConverter(members, cache, external), IDeliveryApiPropertyValueConverter
{
    // Only the MemberPicker data type in uSync opts into public member output.
    private static readonly Guid DataTypeKey = new("1ea2e01f-ebd8-4ce1-8d71-6b1149e63548");

    public override bool IsConverter(IPublishedPropertyType propertyType) =>
        base.IsConverter(propertyType) &&
        keys.GetKeyForId(propertyType.DataType.Id, UmbracoObjectTypes.DataType).Result == DataTypeKey;

    Type IDeliveryApiPropertyValueConverter.GetDeliveryApiPropertyValueType(IPublishedPropertyType propertyType) =>
        typeof(PublicMember);

    object? IDeliveryApiPropertyValueConverter.ConvertIntermediateToDeliveryApiObject(
        IPublishedElement owner, IPublishedPropertyType propertyType, PropertyCacheLevel referenceCacheLevel,
        object? inter, bool preview, bool expanding) =>
        converter.ToPublicMember(
            base.ConvertIntermediateToObject(owner, propertyType, referenceCacheLevel, inter, preview) as IPublishedContent);
}
