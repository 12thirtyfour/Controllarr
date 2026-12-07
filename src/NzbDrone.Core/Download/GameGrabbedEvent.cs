using NzbDrone.Common.Messaging;
using NzbDrone.Core.Parser.Model;

namespace NzbDrone.Core.Download
{
    public class GameGrabbedEvent : IEvent
    {
        public RemoteGame Episode { get; private set; }
        public int DownloadClientId { get; set; }
        public string DownloadClient { get; set; }
        public string DownloadClientName { get; set; }
        public string DownloadId { get; set; }

        public GameGrabbedEvent(RemoteGame episode)
        {
            Episode = episode;
        }
    }
}
