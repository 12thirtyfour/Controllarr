using Controllarr.Common.Messaging;
using Controllarr.Core.Platforms;

namespace Controllarr.Core.MediaFiles.Events
{
    public class GameFolderCreatedEvent : IEvent
    {
        public Platform Series { get; private set; }
        public RomFile RomFile { get; private set; }
        public string SeriesFolder { get; set; }
        public string RegionFolder { get; set; }
        public string EpisodeFolder { get; set; }

        public GameFolderCreatedEvent(Platform series, RomFile romFile)
        {
            Series = series;
            RomFile = romFile;
        }
    }
}
