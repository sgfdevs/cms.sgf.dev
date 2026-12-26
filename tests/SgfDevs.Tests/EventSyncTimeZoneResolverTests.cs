using SgfDevs.Events.Sync;
using Xunit;

namespace SgfDevs.Tests;

public class EventSyncTimeZoneResolverTests
{
    [Fact]
    public void ResolvesChicagoEventTime()
    {
        var zone = EventSyncTimeZoneResolver.Resolve("America/Chicago");
        var utc = new DateTime(2026, 5, 6, 20, 46, 0, DateTimeKind.Utc);

        Assert.Equal(new DateTime(2026, 5, 6, 15, 46, 0), TimeZoneInfo.ConvertTimeFromUtc(utc, zone));
    }
}
