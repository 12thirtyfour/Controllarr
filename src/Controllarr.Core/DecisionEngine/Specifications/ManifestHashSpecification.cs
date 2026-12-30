using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Controllarr.Core.Dat;
using Controllarr.Core.Dat.Events;
using Controllarr.Core.MediaFiles;
using Controllarr.Core.MediaFiles.Events;
using Controllarr.Core.MediaFiles.Intake;
using Controllarr.Core.Messaging.Events;
using Controllarr.Core.Parser.Model;
using NLog;

namespace Controllarr.Core.DecisionEngine.Specifications
{
    public class ManifestHashSpecification :
        IDownloadDecisionEngineSpecification,
        IHandle<RomFileAddedEvent>,
        IHandle<RomFileDeletedEvent>,
        IHandle<GameImportedEvent>,
        IHandle<DatDatabaseUpdatedEvent>
    {
        private static readonly TimeSpan LibraryHashCacheTtl = TimeSpan.FromSeconds(15);

        private static readonly HashSet<string> StrictlyUnheaderedRawRomExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".gba", ".gb", ".gbc", ".gg", ".sms", ".md", ".gen", ".32x",
            ".pce", ".ngp", ".ngc", ".ws", ".wsc", ".vb", ".sg", ".sc",
            ".col", ".a26", ".a52", ".vec", ".j64", ".jag", ".z64", ".nds"
        };

        private readonly IMediaFileService _mediaFileService;
        private readonly IDatCacheService _datCacheService;
        private readonly Logger _logger;
        private readonly ConcurrentDictionary<int, (DateTime ExpiresAtUtc, HashSet<string> Hashes)> _platformLibraryHashesCache =
            new ConcurrentDictionary<int, (DateTime, HashSet<string>)>();
        private readonly ConcurrentDictionary<string, bool> _platformHasHashedDatCache =
            new ConcurrentDictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

        public ManifestHashSpecification(
            IMediaFileService mediaFileService,
            IDatCacheService datCacheService,
            Logger logger)
        {
            _mediaFileService = mediaFileService;
            _datCacheService = datCacheService;
            _logger = logger;
        }

        public SpecificationPriority Priority => SpecificationPriority.Database;
        public RejectionType Type => RejectionType.Permanent;

        public void Handle(RomFileAddedEvent message)
        {
            _platformLibraryHashesCache.Clear();
        }

        public void Handle(RomFileDeletedEvent message)
        {
            _platformLibraryHashesCache.Clear();
        }

        public void Handle(GameImportedEvent message)
        {
            _platformLibraryHashesCache.Clear();
        }

        public void Handle(DatDatabaseUpdatedEvent message)
        {
            _platformHasHashedDatCache.Clear();
        }

        public DownloadSpecDecision IsSatisfiedBy(RemoteGame subject, ReleaseDecisionInformation information)
        {
            var release = subject?.Release;
            if (release == null)
            {
                return DownloadSpecDecision.Accept();
            }

            var sha1 = release.ManifestSha1?.Trim();
            var crc32 = release.ManifestCrc32?.Trim();
            var md5 = release.ManifestMd5?.Trim();

            if (string.IsNullOrWhiteSpace(sha1) &&
                string.IsNullOrWhiteSpace(crc32) &&
                string.IsNullOrWhiteSpace(md5))
            {
                return DownloadSpecDecision.Accept();
            }

            var platform = subject.Series;
            if (platform != null && platform.Id > 0 && _mediaFileService != null)
            {
                var existingHashes = GetCachedPlatformHashes(platform.Id);
                if ((!string.IsNullOrWhiteSpace(sha1) && existingHashes.Contains(sha1)) ||
                    (!string.IsNullOrWhiteSpace(crc32) && existingHashes.Contains(crc32)) ||
                    (!string.IsNullOrWhiteSpace(md5) && existingHashes.Contains(md5)))
                {
                    _logger.Debug(
                        "Rejecting release '{0}' before download: manifest hash matches an already-imported file on platform '{1}'.",
                        release.Title,
                        platform.Title);
                    return DownloadSpecDecision.Reject(
                        DownloadRejectionReason.AlreadyImportedSameHash,
                        "ROM manifest hash matches an already-imported library file");
                }
            }

            if (!release.IsDatVerifiedHash && _datCacheService != null && platform != null)
            {
                var extension = ResolveExtension(release);
                if (!string.IsNullOrWhiteSpace(extension) &&
                    StrictlyUnheaderedRawRomExtensions.Contains(extension) &&
                    HasHashedDatEntries(platform.TitleSlug, platform.Title))
                {
                    var directMatch = _datCacheService.FindBestMatch(crc32, md5, sha1, null, platform.TitleSlug, platform.Title);
                    var crossMatch = RomHashHelper.IsMeaningfulDatMatch(directMatch)
                        ? null
                        : _datCacheService.FindPlatformByHash(crc32, sha1, md5, null, platform.TitleSlug)?.DatEntry;

                    if (!RomHashHelper.IsMeaningfulDatMatch(directMatch) &&
                        !RomHashHelper.IsMeaningfulDatMatch(crossMatch))
                    {
                        _logger.Debug(
                            "Rejecting release '{0}' before download: uncompressed '{1}' manifest hash does not match any verified DAT entry for '{2}'.",
                            release.Title,
                            extension,
                            platform.Title);
                        return DownloadSpecDecision.Reject(
                            DownloadRejectionReason.UnverifiedRomHash,
                            "Uncompressed ROM manifest hash does not match any verified DAT entry");
                    }
                }
            }

            return DownloadSpecDecision.Accept();
        }

        private HashSet<string> GetCachedPlatformHashes(int platformId)
        {
            var now = DateTime.UtcNow;
            if (_platformLibraryHashesCache.TryGetValue(platformId, out var cached) &&
                cached.ExpiresAtUtc > now)
            {
                return cached.Hashes;
            }

            var files = _mediaFileService.GetFilesBySeries(platformId) ?? new List<RomFile>();
            var hashes = RomHashHelper.BuildPlatformHashSet(files);
            _platformLibraryHashesCache[platformId] = (now.Add(LibraryHashCacheTtl), hashes);
            return hashes;
        }

        private bool HasHashedDatEntries(string platformSlug, string platformTitle)
        {
            var cacheKey = $"{platformSlug ?? string.Empty}|{platformTitle ?? string.Empty}";
            return _platformHasHashedDatCache.GetOrAdd(
                cacheKey,
                _ =>
                {
                    var entries = _datCacheService.GetEntriesForPlatform(platformSlug, platformTitle);
                    return entries != null && entries.Any(DatEntryHashHelper.HasAnyHash);
                });
        }

        private static string ResolveExtension(ReleaseInfo release)
        {
            if (!string.IsNullOrWhiteSpace(release.Origin))
            {
                var originExt = Path.GetExtension(release.Origin);
                if (!string.IsNullOrWhiteSpace(originExt))
                {
                    return originExt;
                }
            }

            if (!string.IsNullOrWhiteSpace(release.DownloadUrl))
            {
                var urlPath = release.DownloadUrl;
                var cutIdx = urlPath.IndexOfAny(new[] { '?', '#' });
                if (cutIdx >= 0)
                {
                    urlPath = urlPath[..cutIdx];
                }

                var urlExt = Path.GetExtension(urlPath);
                if (!string.IsNullOrWhiteSpace(urlExt))
                {
                    return urlExt;
                }
            }

            if (!string.IsNullOrWhiteSpace(release.Container))
            {
                return release.Container.StartsWith(".", StringComparison.Ordinal)
                    ? release.Container
                    : "." + release.Container;
            }

            return null;
        }
    }
}
