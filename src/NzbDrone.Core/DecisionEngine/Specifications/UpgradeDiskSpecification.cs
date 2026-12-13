using System.Linq;
using NLog;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.CustomFormats;
using NzbDrone.Core.IndexerSearch.Definitions;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.Parser.Model;

namespace NzbDrone.Core.DecisionEngine.Specifications
{
    public class UpgradeDiskSpecification : IDownloadDecisionEngineSpecification
    {
        private readonly IConfigService _configService;
        private readonly Logger _logger;

        public UpgradeDiskSpecification(UpgradableSpecification upgradableSpecification,
                                        IConfigService configService,
                                        ICustomFormatCalculationService formatService,
                                        Logger logger)
        {
            _configService = configService;
            _logger = logger;
        }

        public SpecificationPriority Priority => SpecificationPriority.Database;
        public RejectionType Type => RejectionType.Permanent;

        public virtual DownloadSpecDecision IsSatisfiedBy(RemoteGame subject, ReleaseDecisionInformation information)
        {
            if (subject.ParsedEpisodeInfo.FullSeason)
            {
                var totalEpisodesInPack = subject.Episodes.Count;

                if (totalEpisodesInPack == 0)
                {
                    // Should not happen, but good to guard against it.
                    return DownloadSpecDecision.Accept();
                }

                // Count missing episodes
                var missingEpisodesCount = subject.Episodes.Count(c => c.RomFileId == 0);
                var upgradedCount = missingEpisodesCount;
                _logger.Debug("{0} games are missing from disk.", upgradedCount);

                if (missingEpisodesCount == 0)
                {
                    return DownloadSpecDecision.Reject(DownloadRejectionReason.DiskCutoffMet, "All games in this pack are already imported on disk");
                }

                // If all episodes in the pack are missing, accept it immediately.
                if (missingEpisodesCount == totalEpisodesInPack)
                {
                    _logger.Debug("All games in region pack are missing, accepting.");
                    return DownloadSpecDecision.Accept();
                }

                var isPlatformCollectionPack = (subject.ParsedRomInfo?.IsFullSetArchive ?? false) ||
                                               (subject.Release?.ParsedRomInfo?.IsFullSetArchive ?? false) ||
                                               information?.SearchCriteria is SeasonSearchCriteria { IsPlatformCollectionSearch: true };

                if (missingEpisodesCount > 0 && isPlatformCollectionPack)
                {
                    _logger.Debug("Full platform collection pack fills {0} missing games; accepting.", missingEpisodesCount);
                    return DownloadSpecDecision.Accept();
                }

                var seasonPackUpgrade = _configService.SeasonPackUpgrade;
                var seasonPackUpgradeThreshold = _configService.SeasonPackUpgradeThreshold;
                if (seasonPackUpgrade == PlatformPackUpgradeType.Any && upgradedCount > 0)
                {
                    return DownloadSpecDecision.Accept();
                }

                var threshold = seasonPackUpgrade == PlatformPackUpgradeType.All
                    ? 100.0
                    : seasonPackUpgradeThreshold;

                if (seasonPackUpgrade != PlatformPackUpgradeType.Any && (double)upgradedCount / totalEpisodesInPack * 100 >= threshold)
                {
                    return DownloadSpecDecision.Accept();
                }

                _logger.Debug("Missing games: {0} out of {1}. Region import setting: {2}, Threshold: {3}%", upgradedCount, totalEpisodesInPack, seasonPackUpgrade, seasonPackUpgradeThreshold);
                var missingPercentage = (double)upgradedCount / totalEpisodesInPack * 100;

                return DownloadSpecDecision.Reject(DownloadRejectionReason.DiskNotUpgrade, $"Region pack does not meet the import criteria. Missing: {upgradedCount}/{totalEpisodesInPack} ({missingPercentage:0.##}%), Mode: {seasonPackUpgrade}, Threshold: {seasonPackUpgradeThreshold}%");
            }

            if (subject.Episodes.Any(c => c.RomFileId != 0))
            {
                _logger.Debug("Game is already imported on disk; hash-verified ROMs do not perform quality upgrades.");
                return DownloadSpecDecision.Reject(DownloadRejectionReason.DiskCutoffMet, "Game is already imported on disk");
            }

            return DownloadSpecDecision.Accept();
        }
    }
}
