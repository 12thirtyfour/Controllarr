using System.IO;
using System.Linq;
using Controllarr.Core.Download;
using Controllarr.Core.Parser.Model;
using NLog;

namespace Controllarr.Core.MediaFiles.GameImport.Specifications
{
    public class MonitoredGameImportSpecification : IImportDecisionEngineSpecification
    {
        private readonly Logger _logger;

        public MonitoredGameImportSpecification(Logger logger)
        {
            _logger = logger;
        }

        public ImportSpecDecision IsSatisfiedBy(LocalGame localEpisode, DownloadClientItem downloadClientItem)
        {
            if (localEpisode == null || localEpisode.ExistingFile || downloadClientItem == null)
            {
                return ImportSpecDecision.Accept();
            }

            if (localEpisode.Episodes == null || localEpisode.Episodes.Count == 0)
            {
                return ImportSpecDecision.Accept();
            }

            var platformUnmonitored = localEpisode.Series != null && !localEpisode.Series.Monitored;
            var unmonitoredGame = localEpisode.Episodes.FirstOrDefault(e => e != null && !e.Monitored);

            if (!platformUnmonitored && unmonitoredGame == null)
            {
                return ImportSpecDecision.Accept();
            }

            var targetGame = unmonitoredGame ?? localEpisode.Episodes.First();
            var gameLabel = !string.IsNullOrWhiteSpace(targetGame?.Title)
                ? targetGame.Title
                : Path.GetFileName(localEpisode.Path);
            var platformLabel = localEpisode.Series?.Title ?? "Unknown Platform";
            var message = $"Held for review (unmonitored ROM): '{gameLabel}' on '{platformLabel}' is a valid DAT-verified ROM, but it is unmonitored in your library. Use Manual Import to keep it, or remove from queue to discard.";

            _logger.Warn("No Wasted Downloads: {0}", message);
            return ImportSpecDecision.Reject(ImportRejectionReason.UnmonitoredDatMatch, message);
        }
    }
}
