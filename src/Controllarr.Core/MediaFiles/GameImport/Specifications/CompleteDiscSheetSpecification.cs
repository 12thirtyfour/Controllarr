using System.IO;
using Controllarr.Core.Download;
using Controllarr.Core.MediaFiles.Disc;
using Controllarr.Core.Parser.Model;
using NLog;

namespace Controllarr.Core.MediaFiles.GameImport.Specifications
{
    public class CompleteDiscSheetSpecification : IImportDecisionEngineSpecification
    {
        private readonly Logger _logger;

        public CompleteDiscSheetSpecification(Logger logger)
        {
            _logger = logger;
        }

        public ImportSpecDecision IsSatisfiedBy(LocalGame localEpisode, DownloadClientItem downloadClientItem)
        {
            if (localEpisode == null ||
                string.IsNullOrWhiteSpace(localEpisode.Path) ||
                !File.Exists(localEpisode.Path))
            {
                return ImportSpecDecision.Accept();
            }

            if (!DiscSheetHelper.IsDiscSheetExtension(Path.GetExtension(localEpisode.Path)))
            {
                return ImportSpecDecision.Accept();
            }

            if (!DiscSheetHelper.TryValidateOrRepairDiscSheet(localEpisode.Path, out var failureReason))
            {
                _logger.Warn("Rejecting incomplete disc sheet {0}: {1}", localEpisode.Path, failureReason);
                return ImportSpecDecision.Reject(ImportRejectionReason.IncompleteDiscSheet, failureReason);
            }

            return ImportSpecDecision.Accept();
        }
    }
}
