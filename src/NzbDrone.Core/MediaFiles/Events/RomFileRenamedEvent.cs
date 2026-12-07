using NzbDrone.Common.Messaging;
using NzbDrone.Core.Platforms;

namespace NzbDrone.Core.MediaFiles.Events
{
    public class RomFileRenamedEvent : IEvent
    {
        public Platform Series { get; private set; }
        public RomFile EpisodeFile { get; private set; }
        public string OriginalPath { get; private set; }

        public RomFileRenamedEvent(Platform series, RomFile episodeFile, string originalPath)
        {
            Series = series;
            EpisodeFile = episodeFile;
            OriginalPath = originalPath;
        }
    }
}
