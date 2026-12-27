using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SgfDevs.Events.Sync.Meetup;
using SgfDevs.Events.Sync.Sessionize;

namespace SgfDevs.Events.Sync;

public class SessionizeEventSyncService
{
    private readonly SessionizeApiClient _sessionizeApiClient;
    private readonly MeetupApiClient _meetupApiClient;
    private readonly EventSyncImportFilter _eventSyncImportFilter;
    private readonly PresenterMemberMatcher _presenterMemberMatcher;
    private readonly SessionizeSyncPlanner _planner;
    private readonly MeetupEventMatcher _meetupEventMatcher;
    private readonly SessionizeContentWriter _contentWriter;
    private readonly SessionizeSpeakerMediaService _speakerMediaService;
    private readonly IOptions<EventSyncOptions> _options;
    private readonly ILogger<SessionizeEventSyncService> _logger;

    public SessionizeEventSyncService(
        SessionizeApiClient sessionizeApiClient,
        MeetupApiClient meetupApiClient,
        EventSyncImportFilter eventSyncImportFilter,
        PresenterMemberMatcher presenterMemberMatcher,
        SessionizeSyncPlanner planner,
        MeetupEventMatcher meetupEventMatcher,
        SessionizeContentWriter contentWriter,
        SessionizeSpeakerMediaService speakerMediaService,
        IOptions<EventSyncOptions> options,
        ILogger<SessionizeEventSyncService> logger)
    {
        _sessionizeApiClient = sessionizeApiClient;
        _meetupApiClient = meetupApiClient;
        _eventSyncImportFilter = eventSyncImportFilter;
        _presenterMemberMatcher = presenterMemberMatcher;
        _planner = planner;
        _meetupEventMatcher = meetupEventMatcher;
        _contentWriter = contentWriter;
        _speakerMediaService = speakerMediaService;
        _options = options;
        _logger = logger;
    }

    public async Task SyncAsync(CancellationToken cancellationToken = default)
    {
        var timeZone = EventSyncTimeZoneResolver.Resolve(_options.Value.EventTimeZoneId);
        var nowLocal = TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, timeZone).DateTime;
        var sessionGroups = await _sessionizeApiClient.GetSessionsAsync(cancellationToken);
        var speakers = await _sessionizeApiClient.GetSpeakersAsync(cancellationToken);
        var eventPlans = _eventSyncImportFilter.GetUpcomingEvents(
            _planner.BuildEventPlans(sessionGroups, speakers, timeZone),
            nowLocal);

        if (eventPlans.Count == 0)
        {
            _logger.LogInformation("No upcoming accepted Sessionize sessions were found to import.");
            return;
        }

        var references = _contentWriter.GetContentReferences();
        var meetupEvents = await _meetupApiClient.GetEventsAsync(cancellationToken);
        var speakerImageUdis = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        var existingEvents = _contentWriter.GetEvents(references.EventsContainerId);

        foreach (var eventPlan in eventPlans)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var eventId = _contentWriter.SaveEvent(existingEvents, references.EventsContainerId, eventPlan);
            var existingPresentations = _contentWriter.GetPresentations(eventId);

            foreach (var presentationPlan in eventPlan.Presentations)
            {
                var matchedPresenters = _presenterMemberMatcher.MatchPresenters(presentationPlan.Presenters);
                var presentersWithImages = await ImportPresenterImagesAsync(matchedPresenters, speakerImageUdis, cancellationToken);
                var meetupMatch = _meetupEventMatcher.FindMatch(meetupEvents, presentationPlan.Title, eventPlan.StartsAtLocal);

                if (meetupMatch == null)
                {
                    _logger.LogInformation(
                        "No meetup event match found for Sessionize session {SessionizeId} ({Title}).",
                        presentationPlan.SessionizeId,
                        presentationPlan.Title);
                }

                _contentWriter.SavePresentation(
                    existingPresentations,
                    eventId,
                    references.HostGroupKey,
                    presentationPlan,
                    presentersWithImages,
                    meetupMatch?.EventUrl);
            }
        }
    }

    private async Task<IReadOnlyList<ImportedPresenter>> ImportPresenterImagesAsync(
        IReadOnlyList<ImportedPresenter> presenters,
        Dictionary<string, string?> speakerImageUdis,
        CancellationToken cancellationToken)
    {
        var enrichedPresenters = new List<ImportedPresenter>(presenters.Count);

        foreach (var presenter in presenters)
        {
            if (presenter is not ExternalPresenter speaker || string.IsNullOrWhiteSpace(speaker.SessionizeSpeakerId))
            {
                enrichedPresenters.Add(presenter);
                continue;
            }

            if (speakerImageUdis.TryGetValue(speaker.SessionizeSpeakerId, out var existingUdi))
            {
                enrichedPresenters.Add(speaker with { ProfileImageUdi = existingUdi });
                continue;
            }

            var imported = await _speakerMediaService.ImportProfileImageAsync(speaker, cancellationToken);
            speakerImageUdis[speaker.SessionizeSpeakerId] = imported.ProfileImageUdi;
            enrichedPresenters.Add(imported);
        }

        return enrichedPresenters;
    }
}
