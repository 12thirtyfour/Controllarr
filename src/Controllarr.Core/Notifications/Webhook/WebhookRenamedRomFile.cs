using Controllarr.Core.MediaFiles;

namespace Controllarr.Core.Notifications.Webhook
{
    public class WebhookRenamedRomFile : WebhookRomFile
    {
        public WebhookRenamedRomFile(RenamedRomFile renamedEpisode)
            : base(renamedEpisode.EpisodeFile)
        {
            PreviousRelativePath = renamedEpisode.PreviousRelativePath;
            PreviousPath = renamedEpisode.PreviousPath;
        }

        public string PreviousRelativePath { get; set; }
        public string PreviousPath { get; set; }
    }
}
