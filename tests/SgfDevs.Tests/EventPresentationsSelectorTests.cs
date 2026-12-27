using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Primitives;
using SgfDevs.Configuration;
using Xunit;

namespace SgfDevs.Tests;

public class EventPresentationsSelectorTests
{
    private const string EventId = "57573c3e-b924-42b7-8851-e8d1106ce42e";
    private const string Fetch = "eventPresentations:" + EventId;
    private const string Filter = "contentType:presentation";

    private static QueryCollection PresentationQuery(string fetch) =>
        new(new Dictionary<string, StringValues> { ["fetch"] = fetch, ["filter"] = Filter });

    [Fact]
    public async Task Filter_RejectsBlankFirstFetchBeforeRunningTheAction()
    {
        var http = new DefaultHttpContext();
        http.Request.QueryString = new QueryString($"?fetch=&fetch={Fetch}&filter={Filter}");
        var action = new ActionContext(http, new RouteData(), new ActionDescriptor());
        var context = new ActionExecutingContext(action, [], new Dictionary<string, object?>(), new object());
        var filter = new EventPresentationsFilter(preview: null!, cache: null!, publicAccess: null!, navigation: null!);

        await filter.OnActionExecutionAsync(context, () => throw new InvalidOperationException("Action should not run"));

        Assert.IsType<BadRequestResult>(context.Result);
    }

    [Fact]
    public void Selector_RequiresABatchFeatureMatchingTheFetch()
    {
        var context = new DefaultHttpContext();
        var selector = new EventPresentationsSelector(new HttpContextAccessor { HttpContext = context });
        var query = PresentationQuery(Fetch);

        Assert.False(selector.CanHandle(Fetch));

        var batch = EventPresentationBatch.Parse(query);
        Assert.NotNull(batch);
        context.Features.Set(batch);

        Assert.True(selector.CanHandle(Fetch));
        Assert.False(selector.CanHandle($"children:{EventId}"));
        Assert.False(selector.CanHandle($"{Fetch},{Guid.NewGuid()}"));
    }

    [Fact]
    public void Selector_UsesDirectParentIdsForUpToFortyEvents()
    {
        var ids = Enumerable.Range(0, 40).Select(_ => Guid.NewGuid().ToString("D")).ToArray();
        var fetch = $"eventPresentations:{string.Join(",", ids)}";
        var query = PresentationQuery(fetch);
        var batch = EventPresentationBatch.Parse(query);
        Assert.NotNull(batch);

        var context = new DefaultHttpContext();
        context.Features.Set(batch);
        var selector = new EventPresentationsSelector(new HttpContextAccessor { HttpContext = context });
        var option = selector.BuildSelectorOption(fetch);

        Assert.Equal("parentId", option.FieldName);
        Assert.Equal(ids.Order(), option.Values.Order());
    }

    [Fact]
    public void Parse_DeduplicatesCaseVariants()
    {
        var fetch = $"{Fetch},{EventId.ToUpperInvariant()}";
        var query = PresentationQuery(fetch);

        var batch = EventPresentationBatch.Parse(query);

        Assert.NotNull(batch);
        Assert.Equal(Guid.Parse(EventId), Assert.Single(batch.EventIds));
    }

    [Fact]
    public void Parse_RejectsMoreThanFortyEvenWithDuplicates()
    {
        var fetch = "eventPresentations:" + string.Join(",", Enumerable.Repeat(EventId, 41));
        var query = PresentationQuery(fetch);

        Assert.Null(EventPresentationBatch.Parse(query));
    }

    [Theory]
    [InlineData("")]
    [InlineData("invalid")]
    [InlineData("00000000-0000-0000-0000-000000000000")]
    [InlineData("11111111111111111111111111111111")]
    [InlineData(" " + EventId)]
    [InlineData(EventId + " ")]
    [InlineData("{" + EventId + "}")]
    public void Parse_RejectsEntireBatchForOneInvalidId(string invalidId)
    {
        var query = PresentationQuery($"{Fetch},{invalidId}");

        Assert.Null(EventPresentationBatch.Parse(query));
    }

    [Theory]
    [InlineData("?fetch=" + Fetch)]
    [InlineData("?filter=" + Filter)]
    [InlineData("?fetch=eventPresentations:&filter=" + Filter)]
    [InlineData("?fetch=&fetch=" + Fetch + "&filter=" + Filter)]
    [InlineData("?fetch=" + Fetch + "&fetch=" + Fetch + "&filter=" + Filter)]
    [InlineData("?fetch=" + Fetch + "&filter=contentType:event")]
    [InlineData("?fetch=" + Fetch + "&filter=contentType:!presentation")]
    [InlineData("?fetch=" + Fetch + "&filter=contentType:presentation,event")]
    [InlineData("?fetch=" + Fetch + "&filter=" + Filter + "&filter=" + Filter)]
    public void Parse_RequiresOneFetchAndOnlyThePresentationFilter(string queryString)
    {
        var request = new DefaultHttpContext().Request;
        request.QueryString = new QueryString(queryString);

        Assert.Null(EventPresentationBatch.Parse(request.Query));
    }
}
