using System;
using System.Collections.Generic;
using System.Linq;
using SgfDevs.Events.Sync.Sessionize;

namespace SgfDevs.Events.Sync;

public class EventSyncImportFilter
{
    public IReadOnlyList<ImportedEventPlan> GetUpcomingEvents(IEnumerable<ImportedEventPlan> eventPlans, DateTime nowLocal)
    {
        return eventPlans
            .Where(plan => plan.StartsAtLocal >= nowLocal)
            .OrderBy(plan => plan.StartsAtLocal)
            .ToList();
    }
}
