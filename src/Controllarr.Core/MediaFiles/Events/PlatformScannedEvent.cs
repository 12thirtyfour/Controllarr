using System.Collections.Generic;
using Controllarr.Common.Messaging;
using Controllarr.Core.Platforms;

namespace Controllarr.Core.MediaFiles.Events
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
