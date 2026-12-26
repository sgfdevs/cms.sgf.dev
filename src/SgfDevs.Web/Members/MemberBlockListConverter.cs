using System;
using Umbraco.Cms.Core.DeliveryApi;
using Umbraco.Cms.Core.Logging;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Models.PublishedContent;
using Umbraco.Cms.Core.PropertyEditors;
using Umbraco.Cms.Core.PropertyEditors.DeliveryApi;
using Umbraco.Cms.Core.PropertyEditors.ValueConverters;
using Umbraco.Cms.Core.Serialization;
using Umbraco.Cms.Core.Services;

namespace SgfDevs.Members;

public sealed class MemberBlockListConverter(
    IProfilingLogger logger, BlockEditorConverter editor, IContentTypeService contentTypes,
    IApiElementBuilder elements, IJsonSerializer json, BlockListPropertyValueConstructorCache constructors,
    IVariationContextAccessor variations, BlockEditorVarianceHandler variance, ILanguageService languages,
    IPropertyRenderingContextAccessor rendering, IIdKeyMap keys)
    : BlockListPropertyValueConverter(logger, editor, contentTypes, elements, json, constructors, variations,
        variance, languages, rendering), IDeliveryApiPropertyValueConverter
{
    private static readonly Guid Presenter = new("9a0d9983-d0a8-45d6-80a5-0e6ce4aaab0a");
    private static readonly Guid Leaders = new("b378a1de-afc4-4d38-b0c0-404273cc53e1");

    public override bool IsConverter(IPublishedPropertyType propertyType)
    {
        if (!base.IsConverter(propertyType))
        {
            return false;
        }

        var key = keys.GetKeyForId(propertyType.DataType.Id, UmbracoObjectTypes.DataType).Result;
        return key == Presenter || key == Leaders;
    }

    // Umbraco caches the entire block list across requests, even when a picked member loses approval.
    PropertyCacheLevel IDeliveryApiPropertyValueConverter.GetDeliveryApiPropertyCacheLevel(
        IPublishedPropertyType propertyType) => PropertyCacheLevel.None;
}
