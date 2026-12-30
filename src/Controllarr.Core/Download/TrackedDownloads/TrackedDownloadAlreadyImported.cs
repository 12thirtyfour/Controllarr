using System.Collections.Generic;
using System.Linq;
using Controllarr.Common.Extensions;
using Controllarr.Core.History;
using NLog;

namespace Controllarr.Core.Download.TrackedDownloads
{
    public interface ITrackedDownloadAlreadyImported
    {
        bool IsImported(TrackedDownload trackedDownload, List<GameHistory> historyItems);
    }

    public class TrackedDownloadAlreadyImported : ITrackedDownloadAlreadyImported
    {
        private readonly Logger _logger;

        public TrackedDownloadAlreadyImported(Logger logger)
        {
            _logger = logger;
        }

        public bool IsImported(TrackedDownload trackedDownload, List<GameHistory> historyItems)
        {
            _logger.Trace("Checking if all games for '{0}' have been imported", trackedDownload.DownloadItem.Title);

            if (historyItems.Empty())
            {
                _logger.Trace("No history for {0}", trackedDownload.DownloadItem.Title);
                return false;
            }

            var allEpisodesImportedInHistory = trackedDownload.RemoteEpisode.Episodes.All(e =>
            {
                var lastHistoryItem = historyItems.FirstOrDefault(h => h.GameId == e.Id);

                if (lastHistoryItem == null)
                {
                    _logger.Trace("No history for game: {0} [{1}]", e.Title, e.Id);
                    return false;
                }

                _logger.Trace("Last event for game: {0} [{1}] is: {2}", e.Title, e.Id, lastHistoryItem.EventType);

                return lastHistoryItem.EventType == GameHistoryEventType.DownloadFolderImported;
            });

            _logger.Trace("All games for '{0}' have been imported: {1}", trackedDownload.DownloadItem.Title, allEpisodesImportedInHistory);

            return allEpisodesImportedInHistory;
        }
    }
}
