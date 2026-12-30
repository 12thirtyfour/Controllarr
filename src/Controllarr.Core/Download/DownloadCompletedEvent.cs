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
        public int SeriesId { get; private set; }
        public List<RomFile> EpisodeFiles { get; private set; }
        public GrabbedReleaseInfo Release { get; private set; }

        public DownloadCompletedEvent(TrackedDownload trackedDownload, int seriesId, List<RomFile> episodeFiles, GrabbedReleaseInfo release)
        {
            TrackedDownload = trackedDownload;
            SeriesId = seriesId;
            EpisodeFiles = episodeFiles;
            Release = release;
        }
    }
}
