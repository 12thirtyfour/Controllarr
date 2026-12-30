using Controllarr.Common.Messaging;
using Controllarr.Core.Download.TrackedDownloads;
using Controllarr.Core.Parser.Model;

namespace Controllarr.Core.Download
{
    public class ManualInteractionRequiredEvent : IEvent
    {
        public RemoteGame Episode { get; private set; }
        public TrackedDownload TrackedDownload { get; private set; }
        public GrabbedReleaseInfo Release { get; private set; }

        public ManualInteractionRequiredEvent(TrackedDownload trackedDownload, GrabbedReleaseInfo release)
        {
            TrackedDownload = trackedDownload;
            Episode = trackedDownload.RemoteEpisode;
            Release = release;
        }
    }
}
