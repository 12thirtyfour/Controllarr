using Controllarr.Core.IndexerSearch.Definitions;
using Controllarr.Core.Parser.Model;
using NLog;

namespace Controllarr.Core.DecisionEngine.Specifications.Search
{
    public class RegionMatchSpecification : IDownloadDecisionEngineSpecification
    {
        private readonly Logger _logger;

        public RegionMatchSpecification(Logger logger)
        {
            _logger = logger;
        }

        public SpecificationPriority Priority => SpecificationPriority.Parsing;
        public RejectionType Type => RejectionType.Permanent;

        public DownloadSpecDecision IsSatisfiedBy(RemoteGame remoteGame, ReleaseDecisionInformation information)
        {
            if (information.SearchCriteria == null)
            {
                return DownloadSpecDecision.Accept();
            }

            var singleEpisodeSpec = information.SearchCriteria as SeasonSearchCriteria;

            if (singleEpisodeSpec == null)
            {
                return DownloadSpecDecision.Accept();
            }

            if (singleEpisodeSpec.IsPlatformCollectionSearch || singleEpisodeSpec.RegionNumber <= 0)
            {
                return DownloadSpecDecision.Accept();
            }

            var regionNumbers = remoteGame.ParsedGameInfo.RegionNumbers;

            var matches = regionNumbers.Count > 0
                ? regionNumbers.Contains(singleEpisodeSpec.RegionNumber)
                : singleEpisodeSpec.RegionNumber == remoteGame.MappedSeasonNumber;

            if (!matches)
            {
                _logger.Debug("Region does not match searched region, skipping.");
                return DownloadSpecDecision.Reject(DownloadRejectionReason.WrongRegion, "Wrong region");
            }

            return DownloadSpecDecision.Accept();
        }
    }
}
