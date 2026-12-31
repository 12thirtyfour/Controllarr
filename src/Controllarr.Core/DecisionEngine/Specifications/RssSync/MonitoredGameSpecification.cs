using System.Linq;
using Controllarr.Core.Parser.Model;
using NLog;

namespace Controllarr.Core.DecisionEngine.Specifications.RssSync
{
    public class MonitoredGameSpecification : IDownloadDecisionEngineSpecification
    {
        private readonly Logger _logger;

        public MonitoredGameSpecification(Logger logger)
        {
            _logger = logger;
        }

        public SpecificationPriority Priority => SpecificationPriority.Default;
        public RejectionType Type => RejectionType.Permanent;

        public virtual DownloadSpecDecision IsSatisfiedBy(RemoteGame subject, ReleaseDecisionInformation information)
        {
            if (information.SearchCriteria is { MonitoredEpisodesOnly: false })
            {
                _logger.Debug("Skipping monitored check during search");
                return DownloadSpecDecision.Accept();
            }

            if (!subject.Series.Monitored)
            {
                _logger.Debug("{0} is present in the DB but not tracked. Rejecting", subject.Series);
                return DownloadSpecDecision.Reject(DownloadRejectionReason.PlatformNotMonitored, "Platform is not monitored");
            }

            var hasSeasons = subject.Series.Seasons != null && subject.Series.Seasons.Any();
            var monitoredSeasons = hasSeasons
                ? subject.Series.Seasons.Where(s => s.Monitored).Select(s => s.RegionNumber).ToHashSet()
                : null;

            var monitoredCount = subject.Episodes.Count(episode =>
                episode.Monitored &&
                (!hasSeasons || monitoredSeasons.Contains(episode.RegionNumber)));
            if (monitoredCount == subject.Episodes.Count)
            {
                return DownloadSpecDecision.Accept();
            }

            if (subject.Episodes.Count == 1)
            {
                _logger.Debug("Game is not monitored. Rejecting", monitoredCount, subject.Episodes.Count);
                return DownloadSpecDecision.Reject(DownloadRejectionReason.GameNotMonitored, "Game is not monitored");
            }

            if (monitoredCount == 0)
            {
                _logger.Debug("No games in the release are monitored. Rejecting", monitoredCount, subject.Episodes.Count);
            }
            else
            {
                _logger.Debug("Only {0}/{1} games in the release are monitored. Rejecting", monitoredCount, subject.Episodes.Count);
            }

            return DownloadSpecDecision.Reject(DownloadRejectionReason.GameNotMonitored, "One or more games is not monitored");
        }
    }
}
