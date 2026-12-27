using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Extensions.Logging;
using SgfDevs.Events.Sync.Sessionize;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Core.Web;
using Umbraco.Cms.Web.Common.PublishedModels;
using Umbraco.Extensions;

namespace SgfDevs.Events.Sync;

public sealed class SessionizeContentWriter(
    IContentService contentService,
    IUmbracoContextFactory umbracoContextFactory,
    ImportedPresenterBlockBuilder presenterBlockBuilder,
    ILogger<SessionizeContentWriter> logger)
{
    private const string EventAlias = "event";
    private const string EventsAlias = "events";
    private const string PresentationAlias = "presentation";
    private const string DatePropertyAlias = "date";
    private const string DescriptionPropertyAlias = "description";
    private const string GroupPropertyAlias = "group";
    private const string MeetupUrlPropertyAlias = "meetupURL";
    private const string PresentersPropertyAlias = "presenters";
    private const string SessionizeIdPropertyAlias = "sessionizeId";
    private const int SystemUserId = -1;

    internal (int EventsContainerId, Guid HostGroupKey) GetContentReferences()
    {
        var roots = contentService.GetRootContent().ToList();
        var home = roots.FirstOrDefault(content => content.ContentType.Alias == Home.ModelTypeAlias && content.Published)
            ?? throw new InvalidOperationException("Could not locate a published Home node.");

        var homeChildren = GetChildren(home.Id);
        var eventsContainer = homeChildren
            .FirstOrDefault(content => string.Equals(content.ContentType.Alias, EventsAlias, StringComparison.Ordinal))
            ?? throw new InvalidOperationException("Could not locate the Events container under Home.");

        var groupsContainer = homeChildren
            .FirstOrDefault(content => content.ContentType.Alias == Groups.ModelTypeAlias && content.Published)
            ?? throw new InvalidOperationException("Could not locate a published Groups container under Home.");

        var settingsRoot = roots.FirstOrDefault(content => content.ContentType.Alias == SiteSettings.ModelTypeAlias);
        using var context = umbracoContextFactory.EnsureUmbracoContext();
        var published = context.UmbracoContext.Content;
        if (settingsRoot == null || published.GetById(preview: false, settingsRoot.Key) is not SiteSettings settings)
        {
            throw new InvalidOperationException("Could not locate published Site Settings.");
        }

        if (settings.HostGroup is not Group hostGroup || hostGroup.Parent<Groups>()?.Key != groupsContainer.Key)
        {
            throw new InvalidOperationException("In Site Settings, choose a published Group under Home / Groups as the Host group.");
        }

        return (eventsContainer.Id, hostGroup.Key);
    }

    internal List<IContent> GetEvents(int eventsContainerId)
    {
        return GetChildren(eventsContainerId)
            .Where(content => string.Equals(content.ContentType.Alias, EventAlias, StringComparison.Ordinal))
            .ToList();
    }

    internal int SaveEvent(List<IContent> existingEvents, int eventsContainerId, ImportedEventPlan eventPlan)
    {
        var eventContent = GetOrCreateEvent(existingEvents, eventsContainerId, eventPlan);
        eventContent.Name = eventPlan.Name;
        eventContent.SetValue(DatePropertyAlias, eventPlan.StartsAtLocal);
        SaveAndPublishContent(eventContent, "event", clearSchedule: true);
        return eventContent.Id;
    }

    internal List<IContent> GetPresentations(int eventId)
    {
        return GetChildren(eventId)
            .Where(content => string.Equals(content.ContentType.Alias, PresentationAlias, StringComparison.Ordinal))
            .ToList();
    }

    internal void SavePresentation(
        List<IContent> existingPresentations,
        int eventId,
        Guid hostGroupKey,
        ImportedPresentationPlan presentationPlan,
        IReadOnlyList<ImportedPresenter> presenters,
        string? meetupUrl)
    {
        var presentationContent = GetOrCreatePresentation(existingPresentations, eventId, presentationPlan);
        presentationContent.Name = presentationPlan.Title;
        presentationContent.SetValue(SessionizeIdPropertyAlias, presentationPlan.SessionizeId);
        presentationContent.SetValue(GroupPropertyAlias, new GuidUdi(Constants.UdiEntityType.Document, hostGroupKey).ToString());

        if (string.IsNullOrWhiteSpace(presentationPlan.Description) == false)
        {
            presentationContent.SetValue(DescriptionPropertyAlias, presentationPlan.Description);
        }

        if (string.IsNullOrWhiteSpace(meetupUrl) == false)
        {
            presentationContent.SetValue(MeetupUrlPropertyAlias, meetupUrl);
        }

        presentationContent.SetValue(PresentersPropertyAlias, presenterBlockBuilder.Build(presentationContent.Key, presenters));
        SaveAndPublishContent(presentationContent, "presentation");
    }

    private IContent GetOrCreateEvent(List<IContent> existingEvents, int eventsContainerId, ImportedEventPlan eventPlan)
    {
        var eventContent = existingEvents.FirstOrDefault(content =>
            content.GetValue<DateTime>(DatePropertyAlias).Date == eventPlan.StartsAtLocal.Date);
        if (eventContent != null)
        {
            return eventContent;
        }

        eventContent = contentService.Create(eventPlan.Name, eventsContainerId, EventAlias, SystemUserId);
        existingEvents.Add(eventContent);
        logger.LogInformation("Created event node {EventName} for {EventDate}.", eventPlan.Name, eventPlan.StartsAtLocal);
        return eventContent;
    }

    private IContent GetOrCreatePresentation(List<IContent> existingPresentations, int eventId, ImportedPresentationPlan presentationPlan)
    {
        var presentationContent = existingPresentations.FirstOrDefault(content =>
            string.Equals(content.GetValue(SessionizeIdPropertyAlias)?.ToString(), presentationPlan.SessionizeId, StringComparison.OrdinalIgnoreCase));

        presentationContent ??= existingPresentations.FirstOrDefault(content =>
            string.IsNullOrWhiteSpace(content.GetValue(SessionizeIdPropertyAlias)?.ToString()) &&
            string.Equals(
                MeetupEventMatcher.Normalize(content.Name ?? string.Empty),
                MeetupEventMatcher.Normalize(presentationPlan.Title),
                StringComparison.Ordinal));

        if (presentationContent != null)
        {
            return presentationContent;
        }

        presentationContent = contentService.Create(presentationPlan.Title, eventId, PresentationAlias, SystemUserId);
        existingPresentations.Add(presentationContent);
        logger.LogInformation("Created presentation node {PresentationTitle} ({SessionizeId}).", presentationPlan.Title, presentationPlan.SessionizeId);
        return presentationContent;
    }

    private void SaveAndPublishContent(IContent content, string contentKind, bool clearSchedule = false)
    {
        if (!content.IsDirty())
        {
            return;
        }

        if (clearSchedule && content.HasIdentity)
        {
            contentService.PersistContentSchedule(content, new ContentScheduleCollection());
        }

        var publishResult = contentService.SaveAndPublish(content, [], SystemUserId);
        if (publishResult.Success)
        {
            logger.LogInformation(
                "Saved and published {ContentKind} {ContentName} with result {PublishResult}.",
                contentKind,
                content.Name,
                publishResult.Result);
            return;
        }

        throw new InvalidOperationException(
            $"Failed to save and publish {contentKind} {content.Name}. Publish result was {publishResult.Result}.");
    }

    private IReadOnlyList<IContent> GetChildren(int parentId)
    {
        var children = new List<IContent>();
        long pageIndex = 0;
        const int pageSize = 200;
        long totalRecords;

        do
        {
            var page = contentService.GetPagedChildren(parentId, pageIndex, pageSize, out totalRecords, null, null, null, false).ToList();
            children.AddRange(page);
            pageIndex++;
        }
        while (children.Count < totalRecords);

        return children;
    }
}
