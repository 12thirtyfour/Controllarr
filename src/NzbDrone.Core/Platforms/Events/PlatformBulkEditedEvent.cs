using System.Collections.Generic;
using NzbDrone.Common.Messaging;

namespace NzbDrone.Core.Platforms.Events
{
    public class PlatformBulkEditedEvent : IEvent
    {
        public List<Platform> Series { get; private set; }

        public PlatformBulkEditedEvent(List<Platform> series)
        {
            Series = series;
        }
    }
}
