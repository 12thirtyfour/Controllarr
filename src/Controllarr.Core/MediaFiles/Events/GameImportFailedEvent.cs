using System;
using Controllarr.Common.Messaging;
using Controllarr.Core.Download;
using Controllarr.Core.Parser.Model;

namespace Controllarr.Core.MediaFiles.Events
{
    public class GameImportFailedEvent : IEvent
    {
        public Exception Exception { get; set; }
        public LocalGame EpisodeInfo { get; }
        public bool NewDownload { get; }
        public DownloadClientItemClientInfo DownloadClientInfo { get;  }
        public string DownloadId { get; }

        public GameImportFailedEvent(Exception exception, LocalGame episodeInfo, bool newDownload, DownloadClientItem downloadClientItem)
        {
            Exception = exception;
            EpisodeInfo = episodeInfo;
            NewDownload = newDownload;

            if (downloadClientItem != null)
            {
                DownloadClientInfo = downloadClientItem.DownloadClientInfo;
                DownloadId = downloadClientItem.DownloadId;
            }
        }
    }
}
