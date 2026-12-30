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

        public DownloadSpecDecision IsSatisfiedBy(RemoteGame remoteEpisode, ReleaseDecisionInformation information)
        {
            var searchCriteria = information.SearchCriteria;

            if (searchCriteria == null)
            {
                return DownloadSpecDecision.Accept();
            }

            if (searchCriteria is SingleEpisodeSearchCriteria singleEpisodeSpec)
            {
                return IsSatisfiedBy(remoteEpisode, singleEpisodeSpec);
            }

            if (searchCriteria is AnimeEpisodeSearchCriteria animeEpisodeSpec)
            {
                return IsSatisfiedBy(remoteEpisode, animeEpisodeSpec);
            }

            return DownloadSpecDecision.Accept();
        }

        private DownloadSpecDecision IsSatisfiedBy(RemoteGame remoteEpisode, SingleEpisodeSearchCriteria singleEpisodeSpec)
        {
            var seasonNumbers = remoteEpisode.ParsedEpisodeInfo.SeasonNumbers;

            var seasonMatches = seasonNumbers.Count > 0
                ? seasonNumbers.Contains(singleEpisodeSpec.SeasonNumber)
                : singleEpisodeSpec.SeasonNumber == remoteEpisode.MappedSeasonNumber;

            if (!seasonMatches)
            {
                _logger.Debug("Region does not match searched region, skipping.");
                return DownloadSpecDecision.Reject(DownloadRejectionReason.WrongRegion, "Wrong region");
            }

            if (!remoteEpisode.ParsedEpisodeInfo.EpisodeNumbers.Any())
            {
                _logger.Debug("Full region result during single game search, skipping.");
                return DownloadSpecDecision.Reject(DownloadRejectionReason.FullRegion, "Full region pack");
            }

            if (!remoteEpisode.ParsedEpisodeInfo.EpisodeNumbers.Contains(singleEpisodeSpec.EpisodeNumber))
            {
                _logger.Debug("Game number does not match searched game number, skipping.");
                return DownloadSpecDecision.Reject(DownloadRejectionReason.WrongGame, "Wrong game");
            }

            return DownloadSpecDecision.Accept();
        }

        private DownloadSpecDecision IsSatisfiedBy(RemoteGame remoteEpisode, AnimeEpisodeSearchCriteria animeEpisodeSpec)
        {
            if (remoteEpisode.ParsedEpisodeInfo.FullSeason && !animeEpisodeSpec.IsSeasonSearch)
            {
                _logger.Debug("Full region result during single game search, skipping.");
                return DownloadSpecDecision.Reject(DownloadRejectionReason.FullRegion, "Full region pack");
            }

            return DownloadSpecDecision.Accept();
        }
    }
}
