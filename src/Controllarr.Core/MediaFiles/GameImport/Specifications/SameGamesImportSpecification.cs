using Controllarr.Core.DecisionEngine;
using Controllarr.Core.DecisionEngine.Specifications;
using Controllarr.Core.Download;
using Controllarr.Core.Parser.Model;
using NLog;

namespace Controllarr.Core.MediaFiles.GameImport.Specifications
{
    public class SameGamesImportSpecification : IImportDecisionEngineSpecification
    {
        private readonly SameGamesSpecification _sameEpisodesSpecification;
        private readonly Logger _logger;

        public SameGamesImportSpecification(SameGamesSpecification sameEpisodesSpecification, Logger logger)
        {
            _sameEpisodesSpecification = sameEpisodesSpecification;
            _logger = logger;
        }

        public RejectionType Type => RejectionType.Permanent;

        public ImportSpecDecision IsSatisfiedBy(LocalGame localEpisode, DownloadClientItem downloadClientItem)
        {
            if (_sameEpisodesSpecification.IsSatisfiedBy(localEpisode.Episodes))
            {
                return ImportSpecDecision.Accept();
            }

            _logger.Debug("ROM file on disk contains more games than this file contains");
            return ImportSpecDecision.Reject(ImportRejectionReason.ExistingFileHasMoreGames, "ROM file on disk contains more games than this file contains");
        }
    }
}
