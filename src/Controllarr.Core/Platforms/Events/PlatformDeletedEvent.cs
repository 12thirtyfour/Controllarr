using System.Collections.Generic;
using Controllarr.Common.Messaging;

namespace Controllarr.Core.Platforms.Events
{
    public class PlatformDeletedEvent : IEvent
    {
        public List<Platform> Series { get; private set; }
        public bool DeleteFiles { get; private set; }

        public PlatformDeletedEvent(List<Platform> series, bool deleteFiles)
        {
            Series = series;
            DeleteFiles = deleteFiles;
        }
    }
}
