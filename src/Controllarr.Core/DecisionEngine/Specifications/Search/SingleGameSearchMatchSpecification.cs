using System.Linq;
using Controllarr.Core.IndexerSearch.Definitions;
using Controllarr.Core.Parser.Model;
using NLog;

namespace Controllarr.Core.DecisionEngine.Specifications.Search
{
    public class SingleGameSearchMatchSpecification : IDownloadDecisionEngineSpecification
    {
        private readonly Logger _logger;

        public SingleGameSearchMatchSpecification(Logger logger)
        {
            _logger = logger;
        }

        public SpecificationPriority Priority => SpecificationPriority.Parsing;
        public RejectionType Type => RejectionType.Permanent;

        public DownloadSpecDecision IsSatisfiedBy(RemoteGame remoteGame, ReleaseDecisionInformation information)
        {
            var searchCriteria = information.SearchCriteria;

            if (searchCriteria == null)
            {
                return DownloadSpecDecision.Accept();
            }

            if (searchCriteria is SingleEpisodeSearchCriteria singleEpisodeSpec)
            {
                return IsSatisfiedBy(remoteGame, singleEpisodeSpec);
            }

            if (searchCriteria is AnimeEpisodeSearchCriteria animeEpisodeSpec)
            {
                return IsSatisfiedBy(remoteGame, animeEpisodeSpec);
            }

            return DownloadSpecDecision.Accept();
        }

        private DownloadSpecDecision IsSatisfiedBy(RemoteGame remoteGame, SingleEpisodeSearchCriteria singleEpisodeSpec)
        {
            var regionNumbers = remoteGame.ParsedGameInfo.RegionNumbers;

            var seasonMatches = regionNumbers.Count > 0
                ? regionNumbers.Contains(singleEpisodeSpec.RegionNumber)
                : singleEpisodeSpec.RegionNumber == remoteGame.MappedSeasonNumber;

            if (!seasonMatches)
            {
                _logger.Debug("Region does not match searched region, skipping.");
                return DownloadSpecDecision.Reject(DownloadRejectionReason.WrongRegion, "Wrong region");
            }

            if (!remoteGame.ParsedGameInfo.GameNumbers.Any())
            {
                _logger.Debug("Full region result during single game search, skipping.");
                return DownloadSpecDecision.Reject(DownloadRejectionReason.FullRegion, "Full region pack");
            }

            if (!remoteGame.ParsedGameInfo.GameNumbers.Contains(singleEpisodeSpec.GameNumber))
            {
                _logger.Debug("Game number does not match searched game number, skipping.");
                return DownloadSpecDecision.Reject(DownloadRejectionReason.WrongGame, "Wrong game");
            }

            return DownloadSpecDecision.Accept();
        }

        private DownloadSpecDecision IsSatisfiedBy(RemoteGame remoteGame, AnimeEpisodeSearchCriteria animeEpisodeSpec)
        {
            if (remoteGame.ParsedGameInfo.FullSeason && !animeEpisodeSpec.IsSeasonSearch)
            {
                _logger.Debug("Full region result during single game search, skipping.");
                return DownloadSpecDecision.Reject(DownloadRejectionReason.FullRegion, "Full region pack");
            }

            return DownloadSpecDecision.Accept();
        }
    }
}
