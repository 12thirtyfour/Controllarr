using System.Collections.Generic;
using Controllarr.Common.Messaging;
using Controllarr.Core.Platforms;

namespace Controllarr.Core.MediaFiles.Events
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
