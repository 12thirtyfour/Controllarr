using System.Collections.Generic;
using NzbDrone.Common.Messaging;

namespace NzbDrone.Core.Platforms.Events
{
    public class PlatformDeletedEvent : IEvent
    {
        public List<Platform> Series { get; private set; }
        public bool DeleteFiles { get; private set; }
        public bool AddImportListExclusion { get; private set; }

        public PlatformDeletedEvent(List<Platform> series, bool deleteFiles, bool addImportListExclusion)
        {
            Series = series;
            DeleteFiles = deleteFiles;
            AddImportListExclusion = addImportListExclusion;
        }
    }
}
