using Microsoft.Extensions.DependencyInjection;
using SgfDevs.Events.Sync;
using SgfDevs.Events.Sync.Meetup;
using SgfDevs.Events.Sync.Sessionize;
using Umbraco.Cms.Core.Composing;
using Umbraco.Cms.Core.DependencyInjection;
using Umbraco.Cms.Infrastructure.BackgroundJobs;

namespace SgfDevs.Events;

public sealed class EventsComposer : IComposer
{
    public void Compose(IUmbracoBuilder builder)
    {
        var services = builder.Services;
        var config = builder.Config;

        services.AddScoped<PresentationPresenterDisplayService>();
        services.AddScoped(_ => new EventDisplayService(
            EventSyncTimeZoneResolver.Resolve(config["SGFDevs:EventTimeZoneId"])));

        services.AddOptions<EventSyncOptions>()
            .BindConfiguration("SGFDevs")
            .Validate<EventSyncOptionsValidator>();
        services.AddScoped<EventSyncImportFilter>();
        services.AddScoped<PresenterMemberMatcher>();
        services.AddScoped<SessionizeSyncPlanner>();
        services.AddScoped<MeetupEventMatcher>();
        services.AddScoped<ImportedPresenterBlockBuilder>();
        services.AddScoped<SessionizeApiClient>();
        services.AddScoped<MeetupApiClient>();
        services.AddScoped<SessionizeSpeakerMediaService>();
        services.AddScoped<SessionizeEventSyncService>();

        services.AddSingleton<SessionizeEventSyncBackgroundJob>();
        services.AddHostedService<RecurringBackgroundJobHostedService<SessionizeEventSyncBackgroundJob>>();
    }
}
