using Controllarr.Common.Messaging;
using Controllarr.Core.Platforms;

namespace Controllarr.Core.MediaFiles.Events
{
    public class RomFileRenamedEvent : IEvent
    {
        public Platform Series { get; private set; }
        public RomFile RomFile { get; private set; }
        public string OriginalPath { get; private set; }

        public RomFileRenamedEvent(Platform series, RomFile romFile, string originalPath)
        {
            Series = series;
            RomFile = romFile;
            OriginalPath = originalPath;
        }
    }
}
