using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using NLog;
using NzbDrone.Core.Dat;
using NzbDrone.Core.Dat.Events;
using NzbDrone.Core.Download;
using NzbDrone.Core.Messaging.Events;
using NzbDrone.Core.Parser.Model;

namespace NzbDrone.Core.MediaFiles.GameImport.Specifications
{
    public class VerifiedRomHashSpecification : IImportDecisionEngineSpecification, IHandle<DatDatabaseUpdatedEvent>
    {
        private static readonly HashSet<string> ContainerFormatsMissingDatHashes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".chd",
            ".rvz",
            ".cso",
            ".zso",
            ".wbfs",
            ".wux",
            ".wua",
            ".pbp",
            ".ciso",
            ".gcz",
            ".wia",
            ".nsz",
            ".xcz",
            ".cia",
            ".zar",
            ".gnw"
        };

        private readonly IDatCacheService _datCacheService;
        private readonly Logger _logger;
        private readonly ConcurrentDictionary<string, (bool HasAnyHashedEntries, HashSet<string> HashedExtensions)> _platformHashedExtensionsCache
            = new ConcurrentDictionary<string, (bool, HashSet<string>)>(StringComparer.OrdinalIgnoreCase);

        public VerifiedRomHashSpecification(IDatCacheService datCacheService, Logger logger)
        {
            _datCacheService = datCacheService;
            _logger = logger;
        }

        public void Handle(DatDatabaseUpdatedEvent message)
        {
            _platformHashedExtensionsCache.Clear();
        }

        public ImportSpecDecision IsSatisfiedBy(LocalGame localEpisode, DownloadClientItem downloadClientItem)
        {
            if (localEpisode == null || _datCacheService == null)
            {
                return ImportSpecDecision.Accept();
            }

            if (localEpisode.RomHashVerified)
            {
                return ImportSpecDecision.Accept();
            }

            var hasComputedRomHashes = HasAnyComputedHash(localEpisode.RomHashes);
            if (hasComputedRomHashes)
            {
                localEpisode.RomHashes.TryGetValue("SHA-256", out var sha256);
                localEpisode.RomHashes.TryGetValue("SHA-1", out var sha1);
                localEpisode.RomHashes.TryGetValue("MD5", out var md5);
                localEpisode.RomHashes.TryGetValue("CRC32", out var crc32);
                localEpisode.RomHashes.TryGetValue("CHD-SHA1", out var chdSha1);

                var matchedDat = _datCacheService.FindBestMatch(crc32, md5, sha1, sha256, localEpisode.Series?.TitleSlug, localEpisode.Series?.Title);
                if (IsValidDatEntry(matchedDat) ||
                    (chdSha1 != null && IsValidDatEntry(_datCacheService.FindByChdSha1(chdSha1, localEpisode.Series?.TitleSlug, localEpisode.Series?.Title))))
                {
                    localEpisode.RomHashVerified = true;
                    return ImportSpecDecision.Accept();
                }

                if (IsMissingFormatHashException(localEpisode, hasComputedRomHashes))
                {
                    _logger.Info(
                        "Accepting {0} under missing-format-hash exception: platform DATs contain verified hashes for other formats but lack hashes for '{1}'.",
                        localEpisode.Path,
                        Path.GetExtension(localEpisode.Path));
                    return ImportSpecDecision.Accept();
                }
            }

            _logger.Warn("Rejecting ROM with unverified DAT hash: {0}", localEpisode.Path);
            return ImportSpecDecision.Reject(
                ImportRejectionReason.UnverifiedRomHash,
                "Unverified ROM Hash: Checksum does not match any verified No-Intro, Redump, TOSEC, or SmokeMonster SMDB DAT entry.");
        }

        private bool IsMissingFormatHashException(LocalGame localEpisode, bool hasComputedRomHashes)
        {
            if (!hasComputedRomHashes ||
                localEpisode.Series == null ||
                localEpisode.Episodes == null ||
                localEpisode.Episodes.Count == 0)
            {
                return false;
            }

            if (localEpisode.RomHashes != null &&
                localEpisode.RomHashes.TryGetValue("INNER_TRACKS_HASHED", out var tracksHashed) &&
                string.Equals(tracksHashed, "true", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            var extension = Path.GetExtension(localEpisode.Path);
            if ((string.Equals(extension, ".zip", StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(extension, ".7z", StringComparison.OrdinalIgnoreCase)) &&
                localEpisode.RomHashes != null &&
                localEpisode.RomHashes.TryGetValue("ROM_NAME", out var innerRomName) &&
                !string.IsNullOrWhiteSpace(innerRomName))
            {
                var innerExt = Path.GetExtension(innerRomName);
                if (!string.IsNullOrWhiteSpace(innerExt))
                {
                    extension = innerExt;
                }
            }

            if (string.IsNullOrWhiteSpace(extension) || !ContainerFormatsMissingDatHashes.Contains(extension))
            {
                return false;
            }

            var platformKey = $"{localEpisode.Series.TitleSlug ?? string.Empty}|{localEpisode.Series.Title ?? string.Empty}";
            var cachedPlatformInfo = _platformHashedExtensionsCache.GetOrAdd(
                platformKey,
                _ =>
                {
                    var platformEntries = _datCacheService.GetEntriesForPlatform(localEpisode.Series.TitleSlug, localEpisode.Series.Title);
                    if (platformEntries == null || platformEntries.Count == 0)
                    {
                        return (false, new HashSet<string>(StringComparer.OrdinalIgnoreCase));
                    }

                    var hasAnyHashed = false;
                    var extensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var entry in platformEntries)
                    {
                        if (!DatEntryHashHelper.HasAnyHash(entry))
                        {
                            continue;
                        }

                        hasAnyHashed = true;
                        if (!string.IsNullOrWhiteSpace(entry.RomName))
                        {
                            var romExt = Path.GetExtension(entry.RomName);
                            if (!string.IsNullOrWhiteSpace(romExt))
                            {
                                extensions.Add(romExt);
                            }
                        }
                    }

                    return (hasAnyHashed, extensions);
                });

            if (!cachedPlatformInfo.HasAnyHashedEntries)
            {
                return false;
            }

            return !cachedPlatformInfo.HashedExtensions.Contains(extension);
        }

        private static readonly string[] CryptographicHashKeys =
        {
            "CRC32",
            "MD5",
            "SHA-1",
            "SHA-256",
            "CHD-SHA1",
            "CHD-RAW-SHA1"
        };

        private static bool HasAnyComputedHash(Dictionary<string, string> hashes)
        {
            if (hashes == null || hashes.Count == 0 || hashes.ContainsKey("CORRUPT_ARCHIVE"))
            {
                return false;
            }

            foreach (var key in CryptographicHashKeys)
            {
                if (hashes.TryGetValue(key, out var val) && !string.IsNullOrWhiteSpace(val))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsValidDatEntry(DatEntry entry)
        {
            return entry != null &&
                   (entry.Id > 0 ||
                    !string.IsNullOrWhiteSpace(entry.GameName) ||
                    !string.IsNullOrWhiteSpace(entry.RomName) ||
                    !string.IsNullOrWhiteSpace(entry.Crc32) ||
                    !string.IsNullOrWhiteSpace(entry.Sha1) ||
                    !string.IsNullOrWhiteSpace(entry.ChdSha1) ||
                    !string.IsNullOrWhiteSpace(entry.Md5) ||
                    !string.IsNullOrWhiteSpace(entry.Sha256));
        }
    }
}
