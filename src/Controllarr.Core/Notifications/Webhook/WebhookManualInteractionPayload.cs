using System.Collections.Generic;

namespace Controllarr.Core.Notifications.Webhook
{
    public class WebhookManualInteractionPayload : WebhookPayload
    {
        public WebhookPlatform Platform { get; set; }
        public List<WebhookGame> Games { get; set; }
        public WebhookDownloadClientItem DownloadInfo { get; set; }
        public string DownloadClient { get; set; }
        public string DownloadClientType { get; set; }
        public string DownloadId { get; set; }
        public string DownloadStatus { get; set; }
        public List<WebhookDownloadStatusMessage> DownloadStatusMessages { get; set; }
        public WebhookGrabbedRelease Release { get; set; }
    }
}
