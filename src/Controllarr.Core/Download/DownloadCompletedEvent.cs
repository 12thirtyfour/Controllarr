using System.Collections.Generic;
using Controllarr.Common.Messaging;
using Controllarr.Core.Download.TrackedDownloads;
using Controllarr.Core.MediaFiles;
using Controllarr.Core.Parser.Model;

namespace Controllarr.Core.Download
{
    public class DownloadCompletedEvent : IEvent
    {
        public TrackedDownload TrackedDownload { get; private set; }
        public int PlatformId { get; private set; }
        public List<RomFile> RomFiles { get; private set; }
        public GrabbedReleaseInfo Release { get; private set; }

        public DownloadCompletedEvent(TrackedDownload trackedDownload, int platformId, List<RomFile> romFiles, GrabbedReleaseInfo release)
        {
            TrackedDownload = trackedDownload;
            PlatformId = platformId;
            RomFiles = romFiles;
            Release = release;
        }
    }
}
