using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.Platforms;

namespace NzbDrone.Core.Notifications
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
