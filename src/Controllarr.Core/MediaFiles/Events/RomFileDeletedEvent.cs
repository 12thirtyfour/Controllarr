using Controllarr.Common.Messaging;

namespace Controllarr.Core.MediaFiles.Events
{
    public class RomFileDeletedEvent : IEvent
    {
        public RomFile EpisodeFile { get; private set; }
        public DeleteMediaFileReason Reason { get; private set; }

        public RomFileDeletedEvent(RomFile episodeFile, DeleteMediaFileReason reason)
        {
            EpisodeFile = episodeFile;
            Reason = reason;
        }
    }
}
