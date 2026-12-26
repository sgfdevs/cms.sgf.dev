using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Umbraco.Cms.Api.Common.ViewModels.Pagination;
using Umbraco.Cms.Core.DeliveryApi;
using Umbraco.Cms.Core.Models.DeliveryApi;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Core.Services.Navigation;
using Umbraco.Cms.Web.Common.PublishedModels;

namespace SgfDevs.Configuration;

public sealed class EventPresentationsFilter(
    IRequestPreviewService preview,
    IApiPublishedContentCache cache,
    IPublicAccessService publicAccess,
    IDocumentNavigationQueryService navigation) : IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        // MVC binds only the first fetch value. Umbraco treats a blank first value as a query for all content.
        var query = context.HttpContext.Request.Query;
        if (!query["fetch"].Any(EventPresentationBatch.IsSelector))
        {
            await next();
            return;
        }

        var batch = EventPresentationBatch.Parse(query);
        if (batch is null || preview.IsPreview() || !batch.EventIds.All(IsPublicEvent))
        {
            context.Result = new BadRequestResult();
            return;
        }

        context.HttpContext.Features.Set(batch);
        var executed = await next();
        if (executed.Result is not OkObjectResult { Value: PagedViewModel<IApiContentResponse> page })
        {
            return;
        }

        foreach (var item in page.Items)
        {
            var parent = PublicParentEventId(item, batch);
            if (parent is null)
            {
                executed.Result = new BadRequestResult();
                return;
            }

            item.Properties["parentEventId"] = parent.Value;
        }
    }

    private bool IsPublicEvent(Guid id) =>
        cache.GetById(id) is Event parent && !publicAccess.IsProtected(parent.Path).Success;

    private Guid? PublicParentEventId(IApiContentResponse item, EventPresentationBatch batch)
    {
        if (item.ContentType != Presentation.ModelTypeAlias || cache.GetById(item.Id) is not Presentation presentation)
        {
            return null;
        }

        if (publicAccess.IsProtected(presentation.Path).Success)
        {
            return null;
        }

        var found = navigation.TryGetParentKey(item.Id, out var parent);
        if (!found || parent is not Guid eventId || !batch.EventIds.Contains(eventId))
        {
            return null;
        }

        return eventId;
    }
}
