using System.Collections.Generic;
using Controllarr.Common.Messaging;
using Controllarr.Core.Download;
using Controllarr.Core.Parser.Model;

namespace Controllarr.Core.MediaFiles.Events
{
    public class GameImportedEvent : IEvent
    {
        public LocalGame EpisodeInfo { get; private set; }
        public RomFile ImportedEpisode { get; private set; }
        public List<DeletedRomFile> OldFiles { get; private set; }
        public bool NewDownload { get; private set; }
        public DownloadClientItemClientInfo DownloadClientInfo { get; set; }
        public string DownloadId { get; private set; }

        public GameImportedEvent(LocalGame episodeInfo, RomFile importedEpisode, List<DeletedRomFile> oldFiles, bool newDownload, DownloadClientItem downloadClientItem)
        {
            EpisodeInfo = episodeInfo;
            ImportedEpisode = importedEpisode;
            OldFiles = oldFiles;
            NewDownload = newDownload;

            if (downloadClientItem != null)
            {
                DownloadClientInfo = downloadClientItem.DownloadClientInfo;
                DownloadId = downloadClientItem.DownloadId;
            }
        }
    }
}
