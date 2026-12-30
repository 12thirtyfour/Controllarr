using System.Linq;
using Controllarr.Common.Extensions;
using Controllarr.Core.DecisionEngine;
using Controllarr.Core.Download;
using Controllarr.Core.History;
using Controllarr.Core.Parser.Model;
using NLog;

namespace Controllarr.Core.MediaFiles.GameImport.Specifications
{
    public class AlreadyImportedSpecification : IImportDecisionEngineSpecification
    {
        private readonly IHistoryService _historyService;
        private readonly Logger _logger;

        public AlreadyImportedSpecification(IHistoryService historyService,
                                            Logger logger)
        {
            _historyService = historyService;
            _logger = logger;
        }

        public SpecificationPriority Priority => SpecificationPriority.Database;

        public ImportSpecDecision IsSatisfiedBy(LocalGame localEpisode, DownloadClientItem downloadClientItem)
        {
            if (downloadClientItem == null)
            {
                _logger.Debug("No download client information is available, skipping");
                return ImportSpecDecision.Accept();
            }

            foreach (var episode in localEpisode.Episodes)
            {
                if (!episode.HasFile)
                {
                    _logger.Debug("Skipping already imported check for game without file");
                    continue;
                }

                var episodeHistory = _historyService.FindByEpisodeId(episode.Id);
                var lastImported = episodeHistory.FirstOrDefault(h =>
                    h.DownloadId == downloadClientItem.DownloadId &&
                    h.EventType == GameHistoryEventType.DownloadFolderImported);
                var lastGrabbed = episodeHistory.FirstOrDefault(h =>
                    h.DownloadId == downloadClientItem.DownloadId && h.EventType == GameHistoryEventType.Grabbed);

                if (lastImported == null)
                {
                    _logger.Trace("ROM file has not been imported");
                    continue;
                }

                if (lastGrabbed != null)
                {
                    // If the release was grabbed again after importing don't reject it
                    if (lastGrabbed.Date.After(lastImported.Date))
                    {
                        _logger.Trace("ROM file was grabbed again after importing");
                        continue;
                    }

                    // If the release was imported after the last grab reject it
                    if (lastImported.Date.After(lastGrabbed.Date))
                    {
                        _logger.Debug("ROM file previously imported at {0}", lastImported.Date);
                        return ImportSpecDecision.Reject(ImportRejectionReason.GameAlreadyImported, "ROM file already imported at {0}", lastImported.Date.ToLocalTime());
                    }
                }
                else
                {
                    _logger.Debug("ROM file previously imported at {0}", lastImported.Date);
                    return ImportSpecDecision.Reject(ImportRejectionReason.GameAlreadyImported, "ROM file already imported at {0}", lastImported.Date.ToLocalTime());
                }
            }

            return ImportSpecDecision.Accept();
        }
    }
}
