using System.Collections.Generic;
using Controllarr.Core.MediaFiles;

namespace Controllarr.Core.Notifications.Webhook
{
    public class WebhookGameDeletePayload : WebhookPayload
    {
        public WebhookPlatform Platform { get; set; }
        public List<WebhookGame> Games { get; set; }
        public WebhookRomFile RomFile { get; set; }
        public DeleteMediaFileReason DeleteReason { get; set; }
    }
}
