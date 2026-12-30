using System.Collections.Generic;
using Controllarr.Common.Messaging;

namespace Controllarr.Core.Platforms.Events
{
    public class PlatformImportedEvent : IEvent
    {
        public List<int> PlatformIds { get; private set; }

        public PlatformImportedEvent(List<int> platformIds)
        {
            PlatformIds = platformIds;
        }
    }
}
