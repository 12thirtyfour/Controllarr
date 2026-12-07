using System.Collections.Generic;
using NzbDrone.Common.Messaging;
using NzbDrone.Core.Platforms;

namespace NzbDrone.Core.MediaFiles.Events
{
    public class PlatformRenamedEvent : IEvent
    {
        public Platform Series { get; private set; }
        public List<RenamedRomFile> RenamedFiles { get; private set; }

        public PlatformRenamedEvent(Platform series, List<RenamedRomFile> renamedFiles)
        {
            Series = series;
            RenamedFiles = renamedFiles;
        }
    }
}
