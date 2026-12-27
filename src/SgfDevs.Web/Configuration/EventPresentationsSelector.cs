using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Umbraco.Cms.Core.DeliveryApi;
using Umbraco.Cms.Web.Common.PublishedModels;

namespace SgfDevs.Configuration;

public sealed class EventPresentationsSelector(IHttpContextAccessor context) : ISelectorHandler
{
    public bool CanHandle(string query) =>
        context.HttpContext?.Features.Get<EventPresentationBatch>() is { } batch && batch.Fetch == query;

    public SelectorOption BuildSelectorOption(string selector)
    {
        var batch = context.HttpContext!.Features.GetRequiredFeature<EventPresentationBatch>();
        return new SelectorOption
        {
            FieldName = "parentId",
            Values = batch.EventIds.Select(id => id.ToString("D")).ToArray()
        };
    }
}

internal sealed record EventPresentationBatch(string Fetch, IReadOnlySet<Guid> EventIds)
{
    private const string Prefix = "eventPresentations:";
    private const int MaxEvents = 40;

    public static bool IsSelector(string? value) =>
        value?.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase) == true;

    public static EventPresentationBatch? Parse(IQueryCollection query)
    {
        var fetch = query["fetch"];
        if (fetch is not [string selector] || !IsSelector(selector))
        {
            return null;
        }

        if (query["filter"] != "contentType:" + Presentation.ModelTypeAlias)
        {
            return null;
        }

        var parts = selector[Prefix.Length..].Split(',', MaxEvents + 1);
        if (parts.Length > MaxEvents)
        {
            return null;
        }

        var ids = new HashSet<Guid>();
        foreach (var part in parts)
        {
            var parsed = Guid.TryParseExact(part, "D", out var id);
            if (!parsed || id == Guid.Empty || !part.Equals(id.ToString("D"), StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            ids.Add(id);
        }

        return new EventPresentationBatch(selector, ids);
    }
}
