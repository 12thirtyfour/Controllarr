using System;
using System.Collections.Generic;
using Controllarr.Common.Extensions;
using Controllarr.Core.Configuration;
using Controllarr.Core.History;
using Controllarr.Core.Parser.Model;
using NLog;

namespace Controllarr.Core.DecisionEngine.Specifications.RssSync
{
    public class HistorySpecification : IDownloadDecisionEngineSpecification
    {
        private readonly IHistoryService _historyService;
        private readonly UpgradableSpecification _upgradableSpecification;
        private readonly IConfigService _configService;
        private readonly Logger _logger;

        public HistorySpecification(IHistoryService historyService,
                                    UpgradableSpecification upgradableSpecification,
                                    IConfigService configService,
                                    Logger logger)
        {
            _historyService = historyService;
            _upgradableSpecification = upgradableSpecification;
            _configService = configService;
            _logger = logger;
        }

        public SpecificationPriority Priority => SpecificationPriority.Database;
        public RejectionType Type => RejectionType.Permanent;

        public virtual DownloadSpecDecision IsSatisfiedBy(RemoteGame subject, ReleaseDecisionInformation information)
        {
            if (information.SearchCriteria != null)
            {
                _logger.Debug("Skipping history check during search");
                return DownloadSpecDecision.Accept();
            }

            var cdhEnabled = _configService.EnableCompletedDownloadHandling;
            var qualityProfile = subject.Series.QualityProfile.Value;

            _logger.Debug("Performing history status check on report");

            Dictionary<int, GameHistory> latestHistoryByEpisode = null;
            if (subject.Episodes.Count > 1 && subject.Series != null)
            {
                latestHistoryByEpisode = new Dictionary<int, GameHistory>();
                foreach (var entry in _historyService.GetBySeries(subject.Series.Id, null))
                {
                    if (!latestHistoryByEpisode.TryGetValue(entry.GameId, out var existing) ||
                        entry.Date > existing.Date ||
                        (entry.Date == existing.Date && entry.Id > existing.Id))
                    {
                        latestHistoryByEpisode[entry.GameId] = entry;
                    }
                }

                if (latestHistoryByEpisode.Count == 0)
                {
                    return DownloadSpecDecision.Accept();
                }
            }

            foreach (var episode in subject.Episodes)
            {
                _logger.Debug("Checking current status of game [{0}] in history", episode.Id);
                GameHistory mostRecent;
                if (latestHistoryByEpisode != null)
                {
                    latestHistoryByEpisode.TryGetValue(episode.Id, out mostRecent);
                }
                else
                {
                    mostRecent = _historyService.MostRecentForEpisode(episode.Id);
                }

                if (mostRecent != null && mostRecent.EventType == GameHistoryEventType.Grabbed)
                {
                    var recent = mostRecent.Date.After(DateTime.UtcNow.AddHours(-12));

                    if (!recent && cdhEnabled)
                    {
                        continue;
                    }

                    // The series will be the same as the one in history since it's the same episode.
                    // Instead of fetching the series from the DB reuse the known series.
                    var cutoffUnmet = _upgradableSpecification.CutoffNotMet(
                        subject.Series.QualityProfile,
                        mostRecent.Quality,
                        subject.ParsedEpisodeInfo.Quality);

                    var upgradeableRejectReason = _upgradableSpecification.IsUpgradable(
                        subject.Series.QualityProfile,
                        mostRecent.Quality,
                        subject.ParsedEpisodeInfo.Quality);

                    if (!cutoffUnmet)
                    {
                        if (recent)
                        {
                            return DownloadSpecDecision.Reject(DownloadRejectionReason.HistoryRecentCutoffMet, "Recent grab event in history already meets cutoff: {0}", mostRecent.Quality);
                        }

                        return DownloadSpecDecision.Reject(DownloadRejectionReason.HistoryCdhDisabledCutoffMet, "CDH is disabled and grab event in history already meets cutoff: {0}", mostRecent.Quality);
                    }

                    var rejectionSubject = recent ? "Recent" : "CDH is disabled and";

                    switch (upgradeableRejectReason)
                    {
                        case UpgradeableRejectReason.None:
                            continue;

                        case UpgradeableRejectReason.BetterQuality:
                            return DownloadSpecDecision.Reject(DownloadRejectionReason.HistoryHigherPreference, "{0} grab event in history is of equal or higher preference: {1}", rejectionSubject, mostRecent.Quality);

                        case UpgradeableRejectReason.BetterRevision:
                            return DownloadSpecDecision.Reject(DownloadRejectionReason.HistoryHigherRevision, "{0} grab event in history is of equal or higher revision: {1}", rejectionSubject, mostRecent.Quality.Revision);

                        case UpgradeableRejectReason.QualityCutoff:
                            return DownloadSpecDecision.Reject(DownloadRejectionReason.HistoryCutoffMet, "{0} grab event in history meets quality cutoff: {1}", rejectionSubject, qualityProfile.Items[qualityProfile.GetIndex(qualityProfile.Cutoff).Index]);

                        case UpgradeableRejectReason.UpgradesNotAllowed:
                            return DownloadSpecDecision.Reject(DownloadRejectionReason.HistoryUpgradesNotAllowed, "{0} grab event in history and Quality Profile '{1}' does not allow upgrades", rejectionSubject, qualityProfile.Name);
                    }
                }
            }

            return DownloadSpecDecision.Accept();
        }
    }
}
