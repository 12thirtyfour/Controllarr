using System.Collections.Generic;
using Controllarr.Core.Download;
using Controllarr.Core.MediaFiles;
using Controllarr.Core.Parser.Model;
using Controllarr.Core.Platforms;
using Controllarr.Core.Qualities;

namespace Controllarr.Core.Notifications
{
    public class ImportCompleteMessage
    {
        public string Message { get; set; }
        public Platform Series { get; set; }
        public List<Game> Episodes { get; set; }
        public List<RomFile> EpisodeFiles { get; set; }
        public string SourcePath { get; set; }
        public string SourceTitle { get; set; }
        public DownloadClientItemClientInfo DownloadClientInfo { get; set; }
        public string DownloadId { get; set; }
        public GrabbedReleaseInfo Release { get; set; }
        public string DestinationPath { get; set; }
        public string ReleaseGroup { get; set; }
        public QualityModel ReleaseQuality { get; set; }

        public override string ToString()
        {
            return Message;
        }
    }
}
