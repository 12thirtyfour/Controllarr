using Controllarr.Core.Parser.Model;
using Controllarr.Core.Platforms;
using Controllarr.Core.Qualities;

namespace Controllarr.Core.Notifications
{
    public class GrabMessage
    {
        public string Message { get; set; }
        public Platform Series { get; set; }
        public RemoteGame Episode { get; set; }
        public QualityModel Quality { get; set; }
        public string DownloadClientType { get; set; }
        public string DownloadClientName { get; set; }
        public string DownloadId { get; set; }

        public override string ToString()
        {
            return Message;
        }
    }
}
