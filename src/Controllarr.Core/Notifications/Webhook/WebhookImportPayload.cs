using System.Collections.Generic;

namespace Controllarr.Core.Notifications.Webhook
{
    public class WebhookImportPayload : WebhookPayload
    {
        public WebhookPlatform Platform { get; set; }
        public List<WebhookGame> Games { get; set; }
        public WebhookRomFile RomFile { get; set; }
        public bool IsUpgrade { get; set; }
        public string DownloadClient { get; set; }
        public string DownloadClientType { get; set; }
        public string DownloadId { get; set; }
        public List<WebhookRomFile> DeletedFiles { get; set; }
        public WebhookGrabbedRelease Release { get; set; }
    }
}
