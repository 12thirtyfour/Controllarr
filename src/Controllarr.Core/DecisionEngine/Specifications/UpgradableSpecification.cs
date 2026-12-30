using Controllarr.Core.Profiles.Qualities;
using Controllarr.Core.Qualities;
using NLog;

namespace Controllarr.Core.DecisionEngine.Specifications
{
    public interface IUpgradableSpecification
    {
        UpgradeableRejectReason IsUpgradable(QualityProfile profile, QualityModel currentQuality, QualityModel newQuality);
        bool QualityCutoffNotMet(QualityProfile profile, QualityModel currentQuality, QualityModel newQuality = null);
        bool CutoffNotMet(QualityProfile profile, QualityModel currentQuality, QualityModel newQuality = null);
        bool IsRevisionUpgrade(QualityModel currentQuality, QualityModel newQuality);
        bool IsUpgradeAllowed(QualityProfile qualityProfile, QualityModel currentQuality, QualityModel newQuality);
    }

    public class UpgradableSpecification : IUpgradableSpecification
    {
        private readonly Logger _logger;

        public UpgradableSpecification(Logger logger)
        {
            _logger = logger;
        }

        public UpgradeableRejectReason IsUpgradable(QualityProfile qualityProfile, QualityModel currentQuality, QualityModel newQuality)
        {
            if (currentQuality == null)
            {
                return UpgradeableRejectReason.None;
            }

            var qualityComparer = new QualityModelComparer(qualityProfile);
            var qualityCompare = qualityComparer.Compare(newQuality?.Quality, currentQuality.Quality);

            if (qualityCompare > 0 && QualityCutoffNotMet(qualityProfile, currentQuality, newQuality))
            {
                _logger.Debug("New item has a better quality. Existing: {0}. New: {1}", currentQuality, newQuality);
                return UpgradeableRejectReason.None;
            }

            if (qualityCompare < 0)
            {
                _logger.Debug("Existing item has better quality, skipping. Existing: {0}. New: {1}", currentQuality, newQuality);
                return UpgradeableRejectReason.BetterQuality;
            }

            var qualityRevisionCompare = newQuality?.Revision.CompareTo(currentQuality.Revision) ?? 0;

            if (qualityRevisionCompare > 0)
            {
                _logger.Debug("New item has a better quality revision, skipping. Existing: {0}. New: {1}", currentQuality, newQuality);
                return UpgradeableRejectReason.None;
            }

            if (qualityProfile != null && !qualityProfile.UpgradeAllowed)
            {
                _logger.Debug("Quality profile '{0}' does not allow upgrading. Skipping.", qualityProfile.Name);

                return UpgradeableRejectReason.UpgradesNotAllowed;
            }

            if (qualityRevisionCompare < 0)
            {
                _logger.Debug("Existing item has a better quality revision, skipping. Existing: {0}. New: {1}", currentQuality, newQuality);
                return UpgradeableRejectReason.BetterRevision;
            }

            if (qualityCompare > 0)
            {
                if (qualityProfile != null && qualityProfile.Items != null && qualityProfile.Items.Count > 0)
                {
                    _logger.Debug("Existing item meets cut-off for quality, skipping. Existing: {0}. Cutoff: {1}",
                        currentQuality,
                        qualityProfile.Items[qualityProfile.GetIndex(qualityProfile.Cutoff).Index]);
                }

                return UpgradeableRejectReason.QualityCutoff;
            }

            return UpgradeableRejectReason.BetterQuality;
        }

        public bool QualityCutoffNotMet(QualityProfile profile, QualityModel currentQuality, QualityModel newQuality = null)
        {
            if (currentQuality == null)
            {
                return true;
            }

            if (profile == null)
            {
                return true;
            }

            var cutoff = profile.UpgradeAllowed ? profile.Cutoff : profile.FirststAllowedQuality().Id;
            var cutoffCompare = new QualityModelComparer(profile).Compare(currentQuality.Quality.Id, cutoff);

            if (cutoffCompare < 0)
            {
                return true;
            }

            if (newQuality != null && IsRevisionUpgrade(currentQuality, newQuality))
            {
                return true;
            }

            return false;
        }

        public bool CutoffNotMet(QualityProfile profile, QualityModel currentQuality, QualityModel newQuality = null)
        {
            if (QualityCutoffNotMet(profile, currentQuality, newQuality))
            {
                return true;
            }

            _logger.Debug("Existing item meets cut-off, skipping. Existing: {0}", currentQuality);

            return false;
        }

        public bool IsRevisionUpgrade(QualityModel currentQuality, QualityModel newQuality)
        {
            if (currentQuality == null || newQuality == null)
            {
                return false;
            }

            var compare = newQuality.Revision.CompareTo(currentQuality.Revision);

            if (currentQuality.Quality == newQuality.Quality && compare > 0)
            {
                _logger.Debug("New quality is a better revision for existing quality. Existing: {0}. New: {1}", currentQuality, newQuality);
                return true;
            }

            return false;
        }

        public bool IsUpgradeAllowed(QualityProfile qualityProfile, QualityModel currentQuality, QualityModel newQuality)
        {
            var isQualityUpgrade = new QualityModelComparer(qualityProfile).Compare(newQuality, currentQuality) > 0;

            if (IsRevisionUpgrade(currentQuality, newQuality))
            {
                _logger.Debug("New quality '{0}' is a revision upgrade for '{1}'", newQuality, currentQuality);
                return true;
            }

            if (isQualityUpgrade && (qualityProfile?.UpgradeAllowed ?? false))
            {
                _logger.Debug("Quality profile allows upgrading");
                return true;
            }

            if (isQualityUpgrade && !(qualityProfile?.UpgradeAllowed ?? false))
            {
                _logger.Debug("Quality profile does not allow upgrades, skipping");
                return false;
            }

            return true;
        }
    }
}
