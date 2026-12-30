using System.Collections.Generic;
using Controllarr.Core.Download;
using Controllarr.Core.MediaFiles;
using Controllarr.Core.Parser.Model;
using Controllarr.Core.Platforms;

namespace Controllarr.Core.Notifications
{
    public class DownloadMessage
    {
        public string Message { get; set; }
        public Platform Series { get; set; }
        public LocalGame EpisodeInfo { get; set; }
        public RomFile EpisodeFile { get; set; }
        public List<DeletedRomFile> OldFiles { get; set; }
        public string SourcePath { get; set; }
        public DownloadClientItemClientInfo DownloadClientInfo { get; set; }
        public string DownloadId { get; set; }
        public GrabbedReleaseInfo Release { get; set; }

        public override string ToString()
        {
            return Message;
        }
    }
}
