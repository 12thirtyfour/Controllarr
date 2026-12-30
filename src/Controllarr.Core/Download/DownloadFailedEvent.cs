using System.Collections.Generic;
using Controllarr.Common.Messaging;
using Controllarr.Core.Download.TrackedDownloads;
using Controllarr.Core.Languages;
using Controllarr.Core.Parser.Model;
using Controllarr.Core.Qualities;

namespace Controllarr.Core.Download
{
    public class DownloadFailedEvent : IEvent
    {
        public DownloadFailedEvent()
        {
            Data = new Dictionary<string, string>();
        }

        public int SeriesId { get; set; }
        public List<int> EpisodeIds { get; set; }
        public QualityModel Quality { get; set; }
        public string SourceTitle { get; set; }
        public string DownloadClient { get; set; }
        public string DownloadId { get; set; }
        public string Message { get; set; }
        public string Source { get; set; }
        public Dictionary<string, string> Data { get; set; }
        public TrackedDownload TrackedDownload { get; set; }
        public List<Language> Languages { get; set; }
        public bool SkipRedownload { get; set; }
        public bool SkipBlocklist { get; set; }
        public ReleaseSourceType ReleaseSource { get; set; }
    }
}
