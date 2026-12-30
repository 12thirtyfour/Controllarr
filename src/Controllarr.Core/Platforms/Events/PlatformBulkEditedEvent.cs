using System.Collections.Generic;
using Controllarr.Common.Messaging;

namespace Controllarr.Core.Platforms.Events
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
