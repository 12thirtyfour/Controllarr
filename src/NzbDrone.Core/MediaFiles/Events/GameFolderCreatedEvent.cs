using NzbDrone.Common.Messaging;
using NzbDrone.Core.Platforms;

namespace NzbDrone.Core.MediaFiles.Events
{
    public class GameFolderCreatedEvent : IEvent
    {
        public Platform Series { get; private set; }
        public RomFile EpisodeFile { get; private set; }
        public string SeriesFolder { get; set; }
        public string SeasonFolder { get; set; }
        public string EpisodeFolder { get; set; }

        public GameFolderCreatedEvent(Platform series, RomFile episodeFile)
        {
            Series = series;
            EpisodeFile = episodeFile;
        }
    }
}
