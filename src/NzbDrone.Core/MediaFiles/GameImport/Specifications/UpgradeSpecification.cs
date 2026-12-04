using System;
using System.Linq;
using NLog;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.CustomFormats;
using NzbDrone.Core.Download;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Qualities;

namespace NzbDrone.Core.MediaFiles.GameImport.Specifications
{
    public class UpgradeSpecification : IImportDecisionEngineSpecification
    {
        private readonly IConfigService _configService;
        private readonly ICustomFormatCalculationService _formatService;
        private readonly Logger _logger;

        public UpgradeSpecification(IConfigService configService,
                                    ICustomFormatCalculationService formatService,
                                    Logger logger)
        {
            _configService = configService;
            _formatService = formatService;
            _logger = logger;
        }

        public ImportSpecDecision IsSatisfiedBy(LocalEpisode localEpisode, DownloadClientItem downloadClientItem)
        {
            var downloadPropersAndRepacks = _configService.DownloadPropersAndRepacks;
            var qualityProfile = localEpisode.Series.QualityProfile.Value;
            var qualityComparer = new QualityModelComparer(qualityProfile);

            foreach (var episode in localEpisode.Episodes.Where(e => e.EpisodeFileId > 0))
            {
                var episodeFile = episode.EpisodeFile.Value;

                if (episodeFile == null)
                {
                    _logger.Trace("Unable to get episode file details from the DB. EpisodeId: {0} EpisodeFileId: {1}", episode.Id, episode.EpisodeFileId);
                    continue;
                }

                var qualityCompare = qualityComparer.Compare(localEpisode.Quality.Quality, episodeFile.Quality.Quality);

                if (qualityCompare < 0)
                {
                    _logger.Debug("This file isn't a quality upgrade for all games. Existing quality: {0}. New Quality {1}. Skipping {2}", episodeFile.Quality.Quality, localEpisode.Quality.Quality, localEpisode.Path);
                    return ImportSpecDecision.Reject(ImportRejectionReason.NotQualityUpgrade, "Not an upgrade for existing ROM file(s). Existing quality: {0}. New Quality {1}.", episodeFile.Quality.Quality, localEpisode.Quality.Quality);
                }

                // Same quality, propers/repacks are preferred and it is not a revision update. Reject revision downgrade.

                if (qualityCompare == 0 &&
                    downloadPropersAndRepacks != ProperDownloadTypes.DoNotPrefer &&
                    localEpisode.Quality.Revision.CompareTo(episodeFile.Quality.Revision) < 0)
                {
                    _logger.Debug("This file isn't a quality revision upgrade for all games. Skipping {0}", localEpisode.Path);
                    return ImportSpecDecision.Reject(ImportRejectionReason.NotRevisionUpgrade, "Not a quality revision upgrade for existing ROM file(s)");
                }

                var currentFormats = _formatService.ParseCustomFormat(episodeFile);
                var currentFormatScore = qualityProfile.CalculateCustomFormatScore(currentFormats);
                var newFormats = localEpisode.CustomFormats;
                var newFormatScore = localEpisode.CustomFormatScore;
                var newFormatsBeforeRename = localEpisode.OriginalFileNameCustomFormats;
                var newFormatScoreBeforeRename = localEpisode.OriginalFileNameCustomFormatScore;

                if (qualityCompare == 0 &&
                    newFormatScore <= currentFormatScore &&
                    HasMatchingRomHash(localEpisode, episodeFile))
                {
                    _logger.Debug("Candidate ROM hash matches existing library file {0}; skipping redundant replacement of {1}", episodeFile, localEpisode.Path);
                    return ImportSpecDecision.Reject(ImportRejectionReason.DuplicateLibraryHash,
                        "ROM hash matches existing library file ({0}); skipping duplicate replacement.",
                        episodeFile.RelativePath ?? episodeFile.Path);
                }

                if (qualityCompare == 0 && newFormatScore < currentFormatScore)
                {
                    _logger.Debug("New item's custom formats [{0}] ({1}) do not improve on [{2}] ({3}), skipping",
                        newFormats != null ? newFormats.ConcatToString() : "",
                        newFormatScore,
                        currentFormats != null ? currentFormats.ConcatToString() : "",
                        currentFormatScore);

                    if (newFormatScoreBeforeRename > currentFormatScore)
                    {
                        return ImportSpecDecision.Reject(ImportRejectionReason.NotCustomFormatUpgradeAfterRename,
                            "Not a Custom Format upgrade for existing episode file(s). AfterRename: [{0}] ({1}) do not improve on Existing: [{2}] ({3}) even though BeforeRename: [{4}] ({5}) did.",
                            newFormats != null ? newFormats.ConcatToString() : "",
                            newFormatScore,
                            currentFormats != null ? currentFormats.ConcatToString() : "",
                            currentFormatScore,
                            newFormatsBeforeRename != null ? newFormatsBeforeRename.ConcatToString() : "",
                            newFormatScoreBeforeRename);
                    }

                    return ImportSpecDecision.Reject(ImportRejectionReason.NotCustomFormatUpgrade,
                        "Not a Custom Format upgrade for existing episode file(s). New: [{0}] ({1}) do not improve on Existing: [{2}] ({3})",
                        newFormats != null ? newFormats.ConcatToString() : "",
                        newFormatScore,
                        currentFormats != null ? currentFormats.ConcatToString() : "",
                        currentFormatScore);
                }

                if (localEpisode.ExistingFile &&
                    downloadClientItem == null &&
                    qualityCompare == 0 &&
                    localEpisode.Quality.Revision.CompareTo(episodeFile.Quality.Revision) <= 0 &&
                    newFormatScore == currentFormatScore)
                {
                    _logger.Debug("Existing library file {0} already has equal quality ({1}) and custom format score ({2}); skipping replacement with {3}",
                        episodeFile,
                        episodeFile.Quality.Quality,
                        currentFormatScore,
                        localEpisode.Path);
                    return ImportSpecDecision.Reject(ImportRejectionReason.NotQualityUpgrade,
                        "Existing library file already has equal quality ({0}) and custom format score ({1}); skipping replacement.",
                        episodeFile.Quality.Quality,
                        currentFormatScore);
                }

                _logger.Debug("New item's custom formats [{0}] ({1}) improve on [{2}] ({3}), accepting",
                    newFormats != null ? newFormats.ConcatToString() : "",
                    newFormatScore,
                    currentFormats != null ? currentFormats.ConcatToString() : "",
                    currentFormatScore);
            }

            return ImportSpecDecision.Accept();
        }

        private static bool HasMatchingRomHash(LocalEpisode localEpisode, EpisodeFile episodeFile)
        {
            if (localEpisode == null || episodeFile == null)
            {
                return false;
            }

            if (!string.IsNullOrWhiteSpace(episodeFile.ReleaseHash))
            {
                if (string.Equals(episodeFile.ReleaseHash, localEpisode.ReleaseHash, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }

                if (localEpisode.RomHashes != null &&
                    ((localEpisode.RomHashes.TryGetValue("CRC32", out var crc32) && string.Equals(episodeFile.ReleaseHash, crc32, StringComparison.OrdinalIgnoreCase)) ||
                     (localEpisode.RomHashes.TryGetValue("SHA-1", out var sha1) && string.Equals(episodeFile.ReleaseHash, sha1, StringComparison.OrdinalIgnoreCase)) ||
                     (localEpisode.RomHashes.TryGetValue("MD5", out var md5) && string.Equals(episodeFile.ReleaseHash, md5, StringComparison.OrdinalIgnoreCase)) ||
                     (localEpisode.RomHashes.TryGetValue("SHA-256", out var sha256) && string.Equals(episodeFile.ReleaseHash, sha256, StringComparison.OrdinalIgnoreCase))))
                {
                    return true;
                }
            }

            if (!string.IsNullOrWhiteSpace(episodeFile.ChdHash))
            {
                if (string.Equals(episodeFile.ChdHash, localEpisode.ChdHash, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }

                if (localEpisode.RomHashes != null &&
                    ((localEpisode.RomHashes.TryGetValue("CHD-SHA1", out var chdSha1) && string.Equals(episodeFile.ChdHash, chdSha1, StringComparison.OrdinalIgnoreCase)) ||
                     (localEpisode.RomHashes.TryGetValue("CHD-RAW-SHA1", out var chdRawSha1) && string.Equals(episodeFile.ChdHash, chdRawSha1, StringComparison.OrdinalIgnoreCase))))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
