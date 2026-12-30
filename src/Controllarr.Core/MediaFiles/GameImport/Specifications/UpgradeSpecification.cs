using System;
using System.Linq;
using Controllarr.Core.Download;
using Controllarr.Core.Parser.Model;
using Controllarr.Core.Qualities;
using NLog;

namespace Controllarr.Core.MediaFiles.GameImport.Specifications
{
    public class UpgradeSpecification : IImportDecisionEngineSpecification
    {
        private readonly Logger _logger;

        public UpgradeSpecification(Logger logger)
        {
            _logger = logger;
        }

        public ImportSpecDecision IsSatisfiedBy(LocalGame localEpisode, DownloadClientItem downloadClientItem)
        {
            var qualityProfile = localEpisode.Series.QualityProfile.Value;
            var qualityComparer = new QualityModelComparer(qualityProfile);

            foreach (var episode in localEpisode.Episodes.Where(e => e.RomFileId > 0))
            {
                var episodeFile = episode.RomFile.Value;

                if (episodeFile == null)
                {
                    _logger.Trace("Unable to get episode file details from the DB. EpisodeId: {0} EpisodeFileId: {1}", episode.Id, episode.RomFileId);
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
                    localEpisode.Quality.Revision.CompareTo(episodeFile.Quality.Revision) < 0)
                {
                    _logger.Debug("This file isn't a quality revision upgrade for all games. Skipping {0}", localEpisode.Path);
                    return ImportSpecDecision.Reject(ImportRejectionReason.NotRevisionUpgrade, "Not a quality revision upgrade for existing ROM file(s)");
                }

                if (qualityCompare == 0 && HasMatchingRomHash(localEpisode, episodeFile))
                {
                    _logger.Debug("Candidate ROM hash matches existing library file {0}; skipping redundant replacement of {1}", episodeFile, localEpisode.Path);
                    return ImportSpecDecision.Reject(ImportRejectionReason.DuplicateLibraryHash,
                        "ROM hash matches existing library file ({0}); skipping duplicate replacement.",
                        episodeFile.RelativePath ?? episodeFile.Path);
                }

                if (localEpisode.ExistingFile &&
                    downloadClientItem == null &&
                    qualityCompare == 0 &&
                    localEpisode.Quality.Revision.CompareTo(episodeFile.Quality.Revision) <= 0)
                {
                    _logger.Debug("Existing library file {0} already has equal quality ({1}); skipping replacement with {2}",
                        episodeFile,
                        episodeFile.Quality.Quality,
                        localEpisode.Path);
                    return ImportSpecDecision.Reject(ImportRejectionReason.NotQualityUpgrade,
                        "Existing library file already has equal quality ({0}); skipping replacement.",
                        episodeFile.Quality.Quality);
                }
            }

            return ImportSpecDecision.Accept();
        }

        private static bool HasMatchingRomHash(LocalGame localEpisode, RomFile episodeFile)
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
