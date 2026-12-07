using System.Collections.Generic;
using NzbDrone.Common.Messaging;
using NzbDrone.Core.Platforms;

namespace NzbDrone.Core.MediaFiles.Events
{
    public class PlatformScannedEvent : IEvent
    {
        public Platform Series { get; private set; }
        public List<string> PossibleExtraFiles { get; set; }

        public PlatformScannedEvent(Platform series, List<string> possibleExtraFiles)
        {
            Series = series;
            PossibleExtraFiles = possibleExtraFiles;
        }
    }
}
