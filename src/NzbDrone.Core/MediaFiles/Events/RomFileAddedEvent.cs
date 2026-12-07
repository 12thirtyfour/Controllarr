using NzbDrone.Common.Messaging;

namespace NzbDrone.Core.MediaFiles.Events
{
    public class RomFileAddedEvent : IEvent
    {
        public RomFile EpisodeFile { get; private set; }

        public RomFileAddedEvent(RomFile episodeFile)
        {
            EpisodeFile = episodeFile;
        }
    }
}
