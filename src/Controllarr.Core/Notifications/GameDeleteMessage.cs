using Controllarr.Core.MediaFiles;
using Controllarr.Core.Platforms;

namespace Controllarr.Core.Notifications
{
    public class GameDeleteMessage
    {
        public string Message { get; set; }
        public Platform Series { get; set; }
        public RomFile EpisodeFile { get; set; }

        public DeleteMediaFileReason Reason { get; set; }

        public override string ToString()
        {
            return Message;
        }
    }
}
