using System.Collections.Generic;
using Controllarr.Common.Messaging;

namespace Controllarr.Core.Platforms.Events
{
    public class PlatformImportedEvent : IEvent
    {
        public List<int> SeriesIds { get; private set; }

        public PlatformImportedEvent(List<int> seriesIds)
        {
            SeriesIds = seriesIds;
        }
    }
}
