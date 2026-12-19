using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;
using NLog;
using NzbDrone.Common.Disk;
using NzbDrone.Common.EnvironmentInfo;
using NzbDrone.Core.Dat;
using NzbDrone.Core.MediaFiles.LibraryImport;
using NzbDrone.Core.MetadataSource.Game;
using NzbDrone.Core.Platforms;
using NzbDrone.Core.RootFolders;

namespace NzbDrone.Core.MediaFiles.Triage
{
    public class LibraryTriageService : ILibraryTriageService
    {
        private static readonly Logger StaticLogger = LogManager.GetCurrentClassLogger();

        private static readonly HashSet<string> ExcludedSubdirectories = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "media",
            "BIOS",
            "SaveStates",
            "Saves",
            "cheats",
            "screenshots",
            "manuals"
        };

        private static readonly HashSet<string> NonRomExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".xml",
            ".txt",
            ".nfo",
            ".json",
            ".png",
            ".jpg",
            ".jpeg",
            ".webp",
            ".mp4",
            ".pdf",
            ".srm",
            ".sav",
            ".state",
            ".ips",
            ".bps",
            ".ups",
            ".xdelta",
            ".sbi",
            ".m3u",
            ".db",
            ".sqlite",
            ".diz"
        };

        private static readonly HashSet<string> ZipSidecarExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".txt",
            ".nfo",
            ".xml",
            ".diz"
        };

        private static readonly uint[] Crc32Table = BuildCrc32Table();
        private static readonly object IgnoreFileLock = new object();

        private readonly IPlatformService _seriesService;
        private readonly IMediaFileService _mediaFileService;
        private readonly IDatCacheService _datCacheService;
        private readonly IDiskProvider _diskProvider;
        private readonly IAppFolderInfo _appFolderInfo;
        private readonly Logger _logger;
        private readonly IFileHashCacheService _fileHashCacheService;
        private readonly IAddPlatformService _addPlatformService;
        private readonly IRootFolderService _rootFolderService;
        private readonly object _summaryCacheLock = new object();
        private LibraryTriageGlobalSummary _cachedGlobalSummary;
        private DateTime _cachedGlobalSummaryAtUtc;

        public LibraryTriageService(
            IPlatformService seriesService,
            IMediaFileService mediaFileService,
            IDatCacheService datCacheService,
            IDiskProvider diskProvider,
            IAppFolderInfo appFolderInfo,
            Logger logger,
            IFileHashCacheService fileHashCacheService = null,
            IAddPlatformService addPlatformService = null,
            IRootFolderService rootFolderService = null)
        {
            _seriesService = seriesService;
            _mediaFileService = mediaFileService;
            _datCacheService = datCacheService;
            _diskProvider = diskProvider;
            _appFolderInfo = appFolderInfo;
            _logger = logger;
            _fileHashCacheService = fileHashCacheService ?? FileHashCacheStore.DefaultInstance;
            _addPlatformService = addPlatformService;
            _rootFolderService = rootFolderService;
        }

        public LibraryTriageGlobalSummary GetGlobalSummary(bool forceRefresh = false)
        {
            lock (_summaryCacheLock)
            {
                if (!forceRefresh &&
                    _cachedGlobalSummary != null &&
                    (DateTime.UtcNow - _cachedGlobalSummaryAtUtc).TotalMinutes < 5)
                {
                    return _cachedGlobalSummary;
                }
            }

            var summary = new LibraryTriageGlobalSummary
            {
                ScannedAtUtc = DateTime.UtcNow
            };

            var platforms = _seriesService.GetAllSeries() ?? new List<Platform>();
            foreach (var platform in platforms.OrderBy(p => p.Title))
            {
                if (platform == null || string.IsNullOrWhiteSpace(platform.Path) || !_diskProvider.FolderExists(platform.Path))
                {
                    continue;
                }

                var scan = ScanPlatform(platform.Id, includeIgnored: false);
                summary.ScannedPlatforms++;
                summary.TotalUnmappedCount += scan.TotalUnmappedCount;
                summary.MisfiledCount += scan.MisfiledCount;
                summary.DuplicateCount += scan.DuplicateCount;
                summary.CorruptCount += scan.CorruptCount;
                summary.UnverifiedCount += scan.UnverifiedCount;
                summary.CompressionMismatchCount += scan.CompressionMismatchCount;
                summary.ReclaimableBytes += scan.ReclaimableBytes;

                if (scan.MisfiledCount > 0 || scan.DuplicateCount > 0 || scan.CorruptCount > 0 || scan.UnverifiedCount > 0)
                {
                    summary.Platforms.Add(new LibraryTriagePlatformSummary
                    {
                        PlatformId = scan.PlatformId,
                        PlatformTitle = scan.PlatformTitle,
                        PlatformSlug = scan.PlatformSlug,
                        TotalUnmappedCount = scan.TotalUnmappedCount,
                        MisfiledCount = scan.MisfiledCount,
                        DuplicateCount = scan.DuplicateCount,
                        CorruptCount = scan.CorruptCount,
                        UnverifiedCount = scan.UnverifiedCount,
                        CompressionMismatchCount = scan.CompressionMismatchCount,
                        ReclaimableBytes = scan.ReclaimableBytes
                    });
                }
            }

            lock (_summaryCacheLock)
            {
                _cachedGlobalSummary = summary;
                _cachedGlobalSummaryAtUtc = summary.ScannedAtUtc;
            }

            return summary;
        }

        private void InvalidateGlobalSummaryCache()
        {
            lock (_summaryCacheLock)
            {
                _cachedGlobalSummary = null;
                _cachedGlobalSummaryAtUtc = DateTime.MinValue;
            }
        }

        public LibraryTriageScanResult ScanPlatform(int platformId, bool includeIgnored = false)
        {
            var platform = _seriesService.GetSeries(platformId);
            var result = new LibraryTriageScanResult
            {
                PlatformId = platformId,
                PlatformTitle = platform?.Title ?? string.Empty,
                PlatformSlug = platform?.TitleSlug ?? string.Empty,
                PlatformPath = platform?.Path ?? string.Empty
            };

            if (platform == null || string.IsNullOrWhiteSpace(platform.Path) || !_diskProvider.FolderExists(platform.Path))
            {
                return result;
            }

            var rootPath = Path.GetFullPath(platform.Path);
            var trackedFiles = _mediaFileService.GetFilesBySeries(platformId) ?? new List<RomFile>();
            var trackedPathSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var trackedByHash = new Dictionary<string, RomFile>(StringComparer.OrdinalIgnoreCase);

            foreach (var rf in trackedFiles)
            {
                var fullTracked = ResolveTrackedPath(rootPath, rf);
                if (!string.IsNullOrWhiteSpace(fullTracked))
                {
                    trackedPathSet.Add(fullTracked);
                    IndexTrackedRomHashes(fullTracked, rf, trackedByHash, _fileHashCacheService);
                }

                if (!string.IsNullOrWhiteSpace(rf.ChdHash))
                {
                    trackedByHash.TryAdd("CHD:" + rf.ChdHash.Trim().ToLowerInvariant(), rf);
                }
            }

            var allPlatforms = _seriesService.GetAllSeries() ?? new List<Platform>();
            var platformsBySlug = new Dictionary<string, Platform>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in allPlatforms)
            {
                if (!string.IsNullOrWhiteSpace(p.TitleSlug))
                {
                    platformsBySlug.TryAdd(p.TitleSlug, p);
                }
            }

            var ignoredPaths = LoadIgnoredPaths();
            var unmappedHashSeen = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            var allDiskFiles = _diskProvider.GetFiles(rootPath, true);
            foreach (var rawFilePath in allDiskFiles.OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
            {
                var fullPath = Path.GetFullPath(rawFilePath);
                if (!IsWithinRoot(rootPath, fullPath))
                {
                    continue;
                }

                var relativePath = Path.GetRelativePath(rootPath, fullPath);
                if (IsExcludedPath(relativePath, fullPath))
                {
                    continue;
                }

                if (trackedPathSet.Contains(fullPath))
                {
                    continue;
                }

                var isIgnored = ignoredPaths.Contains(fullPath);
                if (isIgnored)
                {
                    result.IgnoredCount++;
                    if (!includeIgnored)
                    {
                        continue;
                    }
                }

                LibraryTriageItem item;
                try
                {
                    item = InspectUnmappedFile(
                        platform,
                        fullPath,
                        relativePath,
                        isIgnored,
                        trackedByHash,
                        unmappedHashSeen,
                        platformsBySlug);
                }
                catch (Exception ex) when (ex is FileNotFoundException || ex is DirectoryNotFoundException)
                {
                    _logger.Debug("Skipping unmapped file '{0}' that disappeared during triage scan: {1}", fullPath, ex.Message);
                    continue;
                }

                result.Items.Add(item);
                result.TotalUnmappedCount++;

                switch (item.Category)
                {
                    case LibraryTriageCategory.Duplicate:
                        result.DuplicateCount++;
                        result.ReclaimableBytes += item.Size;
                        break;
                    case LibraryTriageCategory.Misfiled:
                        result.MisfiledCount++;
                        break;
                    case LibraryTriageCategory.Corrupt:
                        result.CorruptCount++;
                        result.ReclaimableBytes += item.Size;
                        break;
                    default:
                        result.UnverifiedCount++;
                        break;
                }
            }

            foreach (var rf in trackedFiles)
            {
                if (!LibraryCompressionService.IsFileCompressionMismatched(rf, platform, out var mismatchReason))
                {
                    continue;
                }

                var fullTrackedPath = ResolveTrackedPath(rootPath, rf);
                if (string.IsNullOrWhiteSpace(fullTrackedPath) || !File.Exists(fullTrackedPath))
                {
                    continue;
                }

                result.CompressionMismatchCount++;
                result.Items.Add(new LibraryTriageItem
                {
                    FilePath = fullTrackedPath,
                    RelativePath = rf.RelativePath,
                    FileName = Path.GetFileName(rf.RelativePath),
                    Size = rf.Size,
                    Category = LibraryTriageCategory.CompressionMismatch,
                    Reason = mismatchReason,
                    RomFileId = rf.Id
                });
            }

            return result;
        }

        public LibraryTriageActionResult MoveFilesToPlatform(int sourcePlatformId, int targetPlatformId, List<string> filePaths)
        {
            var result = new LibraryTriageActionResult();
            if (filePaths == null || filePaths.Count == 0)
            {
                return result;
            }

            var sourcePlatform = _seriesService.GetSeries(sourcePlatformId);
            var targetPlatform = _seriesService.GetSeries(targetPlatformId);

            if (sourcePlatform == null || string.IsNullOrWhiteSpace(sourcePlatform.Path) ||
                targetPlatform == null || string.IsNullOrWhiteSpace(targetPlatform.Path))
            {
                result.FailedCount = filePaths.Count;
                result.Errors.Add("Source or target platform path is missing.");
                return result;
            }

            var sourceRoot = Path.GetFullPath(sourcePlatform.Path);
            var targetRoot = Path.GetFullPath(targetPlatform.Path);
            var trackedSet = BuildTrackedPathSet(sourcePlatformId, sourceRoot);

            foreach (var rawPath in filePaths.Where(p => !string.IsNullOrWhiteSpace(p)).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                try
                {
                    var fullSource = Path.GetFullPath(rawPath);
                    if (!IsWithinRoot(sourceRoot, fullSource) || trackedSet.Contains(fullSource))
                    {
                        result.SkippedCount++;
                        continue;
                    }

                    if (!_diskProvider.FileExists(fullSource))
                    {
                        result.SkippedCount++;
                        continue;
                    }

                    var fileName = Path.GetFileName(fullSource);
                    var destPath = Path.GetFullPath(Path.Combine(targetRoot, fileName));
                    if (!IsWithinRoot(targetRoot, destPath))
                    {
                        result.SkippedCount++;
                        continue;
                    }

                    if (_diskProvider.FileExists(destPath))
                    {
                        result.FailedCount++;
                        result.Errors.Add($"Destination file already exists: {destPath}");
                        continue;
                    }

                    var destDir = Path.GetDirectoryName(destPath);
                    if (!string.IsNullOrWhiteSpace(destDir) && !_diskProvider.FolderExists(destDir))
                    {
                        _diskProvider.CreateFolder(destDir);
                    }

                    _diskProvider.MoveFile(fullSource, destPath);
                    RemoveIgnoredPaths(new[] { fullSource });
                    result.ProcessedCount++;
                }
                catch (Exception ex)
                {
                    _logger.Warn(ex, "Failed to move triage file {0}", rawPath);
                    result.FailedCount++;
                    result.Errors.Add($"{Path.GetFileName(rawPath)}: {ex.Message}");
                }
            }

            InvalidateGlobalSummaryCache();
            return result;
        }

        public LibraryTriageActionResult AddPlatformAndMoveFiles(int sourcePlatformId, string targetPlatformSlug, List<string> filePaths)
        {
            var result = new LibraryTriageActionResult();
            if (filePaths == null || filePaths.Count == 0 || string.IsNullOrWhiteSpace(targetPlatformSlug))
            {
                return result;
            }

            var sourcePlatform = _seriesService.GetSeries(sourcePlatformId);
            if (sourcePlatform == null || string.IsNullOrWhiteSpace(sourcePlatform.Path))
            {
                result.FailedCount = filePaths.Count;
                result.Errors.Add("Source platform path is missing.");
                return result;
            }

            var existingTarget = (_seriesService.GetAllSeries() ?? new List<Platform>())
                .FirstOrDefault(p => string.Equals(p.TitleSlug, targetPlatformSlug, StringComparison.OrdinalIgnoreCase));

            if (existingTarget == null)
            {
                if (_addPlatformService == null ||
                    !GameCatalogProxy.TryResolveBuiltInPlatform(0, targetPlatformSlug, null, out var builtIn))
                {
                    result.FailedCount = filePaths.Count;
                    result.Errors.Add($"Platform '{targetPlatformSlug}' could not be resolved or provisioned.");
                    return result;
                }

                var rootFolder = !string.IsNullOrWhiteSpace(sourcePlatform.RootFolderPath)
                    ? sourcePlatform.RootFolderPath
                    : _rootFolderService?.All()?.FirstOrDefault(r => !string.IsNullOrWhiteSpace(r.Path))?.Path
                    ?? Path.GetDirectoryName(Path.GetDirectoryName(sourcePlatform.Path));

                existingTarget = _addPlatformService.AddSeries(new Platform
                {
                    CatalogId = builtIn.CatalogId,
                    Title = builtIn.Name,
                    TitleSlug = builtIn.Slug,
                    RootFolderPath = rootFolder,
                    Monitored = true,
                    RegionFolder = true,
                    AddOptions = new AddPlatformOptions { Monitor = MonitorTypes.Skip }
                });
            }

            if (existingTarget == null || existingTarget.Id <= 0)
            {
                result.FailedCount = filePaths.Count;
                result.Errors.Add($"Failed to provision target platform '{targetPlatformSlug}'.");
                return result;
            }

            return MoveFilesToPlatform(sourcePlatformId, existingTarget.Id, filePaths);
        }

        public LibraryTriageActionResult AutoMoveMisfiled(int sourcePlatformId, List<string> filePaths = null)
        {
            var scan = ScanPlatform(sourcePlatformId, includeIgnored: false);
            var misfiledItems = scan.Items
                .Where(i => i.Category == LibraryTriageCategory.Misfiled &&
                            (i.SuggestedPlatformId.HasValue || !string.IsNullOrWhiteSpace(i.SuggestedPlatformSlug)))
                .ToList();

            if (filePaths != null && filePaths.Count > 0)
            {
                var requested = new HashSet<string>(filePaths.Select(Path.GetFullPath), StringComparer.OrdinalIgnoreCase);
                misfiledItems = misfiledItems.Where(i => requested.Contains(i.FilePath)).ToList();
            }

            var totalResult = new LibraryTriageActionResult();
            foreach (var group in misfiledItems.Where(i => i.SuggestedPlatformId.HasValue).GroupBy(i => i.SuggestedPlatformId.Value))
            {
                var sub = MoveFilesToPlatform(sourcePlatformId, group.Key, group.Select(i => i.FilePath).ToList());
                totalResult.ProcessedCount += sub.ProcessedCount;
                totalResult.SkippedCount += sub.SkippedCount;
                totalResult.FailedCount += sub.FailedCount;
                totalResult.Errors.AddRange(sub.Errors);
            }

            foreach (var group in misfiledItems
                .Where(i => !i.SuggestedPlatformId.HasValue && !string.IsNullOrWhiteSpace(i.SuggestedPlatformSlug))
                .GroupBy(i => i.SuggestedPlatformSlug, StringComparer.OrdinalIgnoreCase))
            {
                var sub = AddPlatformAndMoveFiles(sourcePlatformId, group.Key, group.Select(i => i.FilePath).ToList());
                totalResult.ProcessedCount += sub.ProcessedCount;
                totalResult.SkippedCount += sub.SkippedCount;
                totalResult.FailedCount += sub.FailedCount;
                totalResult.Errors.AddRange(sub.Errors);
            }

            InvalidateGlobalSummaryCache();
            return totalResult;
        }

        public LibraryTriageActionResult DeleteFiles(int platformId, List<string> filePaths)
        {
            var result = new LibraryTriageActionResult();
            if (filePaths == null || filePaths.Count == 0)
            {
                return result;
            }

            var platform = _seriesService.GetSeries(platformId);
            if (platform == null || string.IsNullOrWhiteSpace(platform.Path))
            {
                result.FailedCount = filePaths.Count;
                result.Errors.Add("Platform path is missing.");
                return result;
            }

            var rootPath = Path.GetFullPath(platform.Path);
            var trackedSet = BuildTrackedPathSet(platformId, rootPath);
            var deleted = new List<string>();

            foreach (var rawPath in filePaths.Where(p => !string.IsNullOrWhiteSpace(p)).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                try
                {
                    var fullPath = Path.GetFullPath(rawPath);
                    if (!IsWithinRoot(rootPath, fullPath) || trackedSet.Contains(fullPath))
                    {
                        result.SkippedCount++;
                        continue;
                    }

                    if (!_diskProvider.FileExists(fullPath))
                    {
                        result.SkippedCount++;
                        continue;
                    }

                    var size = _diskProvider.GetFileSize(fullPath);
                    _diskProvider.DeleteFile(fullPath);
                    deleted.Add(fullPath);
                    result.ProcessedCount++;
                    result.BytesReclaimed += size;
                }
                catch (Exception ex)
                {
                    _logger.Warn(ex, "Failed to delete triage file {0}", rawPath);
                    result.FailedCount++;
                    result.Errors.Add($"{Path.GetFileName(rawPath)}: {ex.Message}");
                }
            }

            if (deleted.Count > 0)
            {
                RemoveIgnoredPaths(deleted);
            }

            InvalidateGlobalSummaryCache();
            return result;
        }

        public LibraryTriageActionResult SetIgnored(int platformId, List<string> filePaths, bool ignored)
        {
            var result = new LibraryTriageActionResult();
            if (filePaths == null || filePaths.Count == 0)
            {
                return result;
            }

            var platform = _seriesService.GetSeries(platformId);
            if (platform == null || string.IsNullOrWhiteSpace(platform.Path))
            {
                return result;
            }

            var rootPath = Path.GetFullPath(platform.Path);
            var validPaths = new List<string>();
            foreach (var rawPath in filePaths.Where(p => !string.IsNullOrWhiteSpace(p)))
            {
                var fullPath = Path.GetFullPath(rawPath);
                if (IsWithinRoot(rootPath, fullPath))
                {
                    validPaths.Add(fullPath);
                }
                else
                {
                    result.SkippedCount++;
                }
            }

            if (ignored)
            {
                AddIgnoredPaths(validPaths);
            }
            else
            {
                RemoveIgnoredPaths(validPaths);
            }

            result.ProcessedCount = validPaths.Count;
            InvalidateGlobalSummaryCache();
            return result;
        }

        private LibraryTriageItem InspectUnmappedFile(
            Platform platform,
            string fullPath,
            string relativePath,
            bool isIgnored,
            Dictionary<string, RomFile> trackedByHash,
            Dictionary<string, string> unmappedHashSeen,
            Dictionary<string, Platform> platformsBySlug)
        {
            var size = _diskProvider.GetFileSize(fullPath);
            var item = new LibraryTriageItem
            {
                FilePath = fullPath,
                RelativePath = relativePath,
                FileName = Path.GetFileName(fullPath),
                Size = size,
                IsIgnored = isIgnored,
                Category = LibraryTriageCategory.Unverified,
                Reason = "Not matched to a verified DAT entry for this platform"
            };

            if (!TryComputeHashes(fullPath, size, out var crc32, out var sha1, out var chdSha1, out var corruptReason))
            {
                item.Category = LibraryTriageCategory.Corrupt;
                item.Reason = corruptReason ?? "Corrupt or unreadable archive";
                return item;
            }

            item.Crc32 = crc32;
            item.Sha1 = sha1;
            item.ChdSha1 = chdSha1;

            var hashKeys = BuildHashKeys(crc32, sha1, chdSha1);
            foreach (var key in hashKeys)
            {
                if (trackedByHash.TryGetValue(key, out var existingRom))
                {
                    item.Category = LibraryTriageCategory.Duplicate;
                    item.DuplicateOfRomFileId = existingRom.Id;
                    item.DuplicateOfRelativePath = existingRom.RelativePath;
                    item.Reason = $"Duplicate of tracked library file: {existingRom.RelativePath}";
                    return item;
                }
            }

            foreach (var key in hashKeys)
            {
                if (unmappedHashSeen.TryGetValue(key, out var firstUnmappedRel))
                {
                    item.Category = LibraryTriageCategory.Duplicate;
                    item.DuplicateOfRelativePath = firstUnmappedRel;
                    item.Reason = $"Duplicate of unmapped file: {firstUnmappedRel}";
                    return item;
                }
            }

            foreach (var key in hashKeys)
            {
                unmappedHashSeen.TryAdd(key, relativePath);
            }

            var crossMatch = !string.IsNullOrWhiteSpace(chdSha1)
                ? _datCacheService.FindPlatformByChdSha1(chdSha1, platform.TitleSlug)
                : _datCacheService.FindPlatformByHash(crc32, sha1, preferredPlatformSlug: platform.TitleSlug);

            if (crossMatch?.PlatformSlug != null &&
                !string.Equals(crossMatch.PlatformSlug, platform.TitleSlug, StringComparison.OrdinalIgnoreCase))
            {
                if (platformsBySlug.TryGetValue(crossMatch.PlatformSlug, out var targetPlatform))
                {
                    item.Category = LibraryTriageCategory.Misfiled;
                    item.SuggestedPlatformId = targetPlatform.Id;
                    item.SuggestedPlatformName = targetPlatform.Title;
                    item.SuggestedPlatformSlug = targetPlatform.TitleSlug;
                    item.SuggestedGameName = crossMatch.DatEntry?.GameName;
                    item.Reason = !string.IsNullOrWhiteSpace(crossMatch.DatEntry?.GameName)
                        ? $"Hash matches {targetPlatform.Title}: {crossMatch.DatEntry.GameName}"
                        : $"Hash matches {targetPlatform.Title}";
                    return item;
                }

                if (GameCatalogProxy.TryResolveBuiltInPlatform(0, crossMatch.PlatformSlug, null, out var builtInPlatform))
                {
                    item.Category = LibraryTriageCategory.Misfiled;
                    item.SuggestedPlatformId = null;
                    item.SuggestedPlatformName = builtInPlatform.Name;
                    item.SuggestedPlatformSlug = builtInPlatform.Slug;
                    item.SuggestedPlatformCatalogId = builtInPlatform.CatalogId;
                    item.SuggestedGameName = crossMatch.DatEntry?.GameName;
                    item.Reason = !string.IsNullOrWhiteSpace(crossMatch.DatEntry?.GameName)
                        ? $"Hash matches {builtInPlatform.Name} (not yet in library): {crossMatch.DatEntry.GameName}"
                        : $"Hash matches {builtInPlatform.Name} (not yet in library)";
                    return item;
                }
            }

            return item;
        }

        private bool TryComputeHashes(
            string fullPath,
            long fileSize,
            out string crc32,
            out string sha1,
            out string chdSha1,
            out string corruptReason)
        {
            crc32 = null;
            sha1 = null;
            chdSha1 = null;
            corruptReason = null;

            try
            {
                var info = new FileInfo(fullPath);
                if (_fileHashCacheService.TryGet(fullPath, fileSize, info.LastWriteTimeUtc.Ticks, false, out var cached) &&
                    cached != null)
                {
                    cached.TryGetValue("CRC32", out crc32);
                    cached.TryGetValue("SHA1", out sha1);
                    cached.TryGetValue("CHDSHA1", out chdSha1);
                    if (!string.IsNullOrWhiteSpace(crc32) || !string.IsNullOrWhiteSpace(sha1) || !string.IsNullOrWhiteSpace(chdSha1))
                    {
                        return true;
                    }
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException)
            {
                _logger.Trace(ex, "Unable to read FileHashCache for {0}", fullPath);

                // Ignore cache errors and hash directly
            }

            var ext = Path.GetExtension(fullPath);
            if (string.Equals(ext, ".zip", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    using var stream = _diskProvider.OpenReadStream(fullPath);
                    using var archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: false);
                    var entry = archive.Entries
                        .Where(e => !string.IsNullOrEmpty(e.Name) && !ZipSidecarExtensions.Contains(Path.GetExtension(e.Name)))
                        .OrderByDescending(e => e.Length)
                        .FirstOrDefault();

                    if (entry == null)
                    {
                        corruptReason = "ZIP archive contains no ROM entries";
                        return false;
                    }

                    using var entryStream = entry.Open();
                    ComputeStreamHashes(entryStream, out crc32, out sha1);
                    return true;
                }
                catch (InvalidDataException)
                {
                    corruptReason = "Corrupt or truncated ZIP archive";
                    return false;
                }
                catch (IOException ex)
                {
                    corruptReason = $"Unreadable ZIP archive: {ex.Message}";
                    return false;
                }
            }

            if (string.Equals(ext, ".chd", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    chdSha1 = ReadChdHeaderSha1(fullPath);
                    return true;
                }
                catch (Exception ex)
                {
                    corruptReason = $"Unreadable CHD header: {ex.Message}";
                    return false;
                }
            }

            try
            {
                using var stream = _diskProvider.OpenReadStream(fullPath);
                ComputeStreamHashes(stream, out crc32, out sha1);
                return true;
            }
            catch (Exception ex)
            {
                corruptReason = $"Unreadable file: {ex.Message}";
                return false;
            }
        }

        private string ReadChdHeaderSha1(string fullPath)
        {
            using var stream = _diskProvider.OpenReadStream(fullPath);
            var header = new byte[124];
            var read = stream.Read(header, 0, header.Length);
            if (read < 104 || Encoding.ASCII.GetString(header, 0, 8) != "MComprHD")
            {
                return null;
            }

            var version = (uint)((header[12] << 24) | (header[13] << 16) | (header[14] << 8) | header[15]);
            if (version != 5)
            {
                return null;
            }

            var dataSha1 = ToHexOrNull(header, 84, 20);
            return dataSha1 ?? ToHexOrNull(header, 64, 20);
        }

        private static string ToHexOrNull(byte[] buffer, int offset, int length)
        {
            var allZero = true;
            for (var i = 0; i < length; i++)
            {
                if (buffer[offset + i] != 0)
                {
                    allZero = false;
                    break;
                }
            }

            if (allZero)
            {
                return null;
            }

            var sb = new StringBuilder(length * 2);
            for (var i = 0; i < length; i++)
            {
                sb.Append(buffer[offset + i].ToString("x2"));
            }

            return sb.ToString();
        }

        private static void ComputeStreamHashes(Stream stream, out string crc32Hex, out string sha1Hex)
        {
            var buffer = new byte[81920];
            var crc = 0xFFFFFFFFu;
            using var sha1 = SHA1.Create();

            int bytesRead;
            while ((bytesRead = stream.Read(buffer, 0, buffer.Length)) > 0)
            {
                sha1.TransformBlock(buffer, 0, bytesRead, null, 0);
                for (var i = 0; i < bytesRead; i++)
                {
                    crc = (crc >> 8) ^ Crc32Table[(crc ^ buffer[i]) & 0xFF];
                }
            }

            sha1.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
            crc ^= 0xFFFFFFFFu;

            crc32Hex = crc.ToString("x8");
            sha1Hex = Convert.ToHexString(sha1.Hash ?? Array.Empty<byte>()).ToLowerInvariant();
        }

        private static uint[] BuildCrc32Table()
        {
            var table = new uint[256];
            for (uint i = 0; i < 256; i++)
            {
                var c = i;
                for (var k = 0; k < 8; k++)
                {
                    c = (c & 1) != 0 ? (0xEDB88320u ^ (c >> 1)) : (c >> 1);
                }

                table[i] = c;
            }

            return table;
        }

        private static List<string> BuildHashKeys(string crc32, string sha1, string chdSha1)
        {
            var keys = new List<string>(3);
            if (!string.IsNullOrWhiteSpace(sha1))
            {
                keys.Add("SHA1:" + sha1.Trim().ToLowerInvariant());
            }

            if (!string.IsNullOrWhiteSpace(crc32))
            {
                keys.Add("CRC32:" + crc32.Trim().ToLowerInvariant());
            }

            if (!string.IsNullOrWhiteSpace(chdSha1))
            {
                keys.Add("CHD:" + chdSha1.Trim().ToLowerInvariant());
            }

            return keys;
        }

        private static void IndexTrackedRomHashes(string fullPath, RomFile romFile, Dictionary<string, RomFile> trackedByHash, IFileHashCacheService fileHashCacheService = null)
        {
            try
            {
                var info = new FileInfo(fullPath);
                if (!info.Exists)
                {
                    return;
                }

                if ((fileHashCacheService ?? FileHashCacheStore.DefaultInstance).TryGet(fullPath, info.Length, info.LastWriteTimeUtc.Ticks, false, out var cached) &&
                    cached != null)
                {
                    cached.TryGetValue("CRC32", out var crc);
                    cached.TryGetValue("SHA1", out var sha1);
                    cached.TryGetValue("CHDSHA1", out var chd);

                    foreach (var key in BuildHashKeys(crc, sha1, chd))
                    {
                        trackedByHash.TryAdd(key, romFile);
                    }
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException)
            {
                StaticLogger.Trace(ex, "Unable to index tracked ROM hashes for {0}", fullPath);

                // Best-effort index
            }
        }

        private HashSet<string> BuildTrackedPathSet(int platformId, string rootPath)
        {
            var trackedFiles = _mediaFileService.GetFilesBySeries(platformId) ?? new List<RomFile>();
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var rf in trackedFiles)
            {
                var full = ResolveTrackedPath(rootPath, rf);
                if (!string.IsNullOrWhiteSpace(full))
                {
                    set.Add(full);
                }
            }

            return set;
        }

        private static string ResolveTrackedPath(string rootPath, RomFile romFile)
        {
            if (romFile == null)
            {
                return null;
            }

            if (!string.IsNullOrWhiteSpace(romFile.Path) && Path.IsPathRooted(romFile.Path))
            {
                return Path.GetFullPath(romFile.Path);
            }

            if (!string.IsNullOrWhiteSpace(romFile.RelativePath))
            {
                return Path.GetFullPath(Path.Combine(rootPath, romFile.RelativePath));
            }

            return null;
        }

        private static bool IsExcludedPath(string relativePath, string fullPath)
        {
            var segments = relativePath.Split(new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar }, StringSplitOptions.RemoveEmptyEntries);
            for (var i = 0; i < segments.Length - 1; i++)
            {
                if (ExcludedSubdirectories.Contains(segments[i]))
                {
                    return true;
                }
            }

            var ext = Path.GetExtension(fullPath);
            return NonRomExtensions.Contains(ext);
        }

        private static bool IsWithinRoot(string rootPath, string candidatePath)
        {
            var normalizedRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(rootPath)) + Path.DirectorySeparatorChar;
            var normalizedCandidate = Path.GetFullPath(candidatePath);
            return normalizedCandidate.StartsWith(normalizedRoot, StringComparison.OrdinalIgnoreCase);
        }

        private string GetIgnoredStorePath()
        {
            return Path.Combine(_appFolderInfo.AppDataFolder, "triage_ignored_paths.json");
        }

        private HashSet<string> LoadIgnoredPaths()
        {
            lock (IgnoreFileLock)
            {
                try
                {
                    var storePath = GetIgnoredStorePath();
                    if (!File.Exists(storePath))
                    {
                        return new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    }

                    var json = File.ReadAllText(storePath);
                    var list = JsonConvert.DeserializeObject<List<string>>(json) ?? new List<string>();
                    return new HashSet<string>(list.Where(p => !string.IsNullOrWhiteSpace(p)), StringComparer.OrdinalIgnoreCase);
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is Newtonsoft.Json.JsonException || ex is ArgumentException)
                {
                    _logger.Debug(ex, "Unable to load ignored triage paths from {0}", GetIgnoredStorePath());
                    return new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                }
            }
        }

        private void AddIgnoredPaths(IEnumerable<string> paths)
        {
            lock (IgnoreFileLock)
            {
                var set = LoadIgnoredPaths();
                foreach (var path in paths)
                {
                    set.Add(path);
                }

                SaveIgnoredPaths(set);
            }
        }

        private void RemoveIgnoredPaths(IEnumerable<string> paths)
        {
            lock (IgnoreFileLock)
            {
                var set = LoadIgnoredPaths();
                var changed = false;
                foreach (var path in paths)
                {
                    if (set.Remove(path))
                    {
                        changed = true;
                    }
                }

                if (changed)
                {
                    SaveIgnoredPaths(set);
                }
            }
        }

        private void SaveIgnoredPaths(HashSet<string> set)
        {
            var storePath = GetIgnoredStorePath();
            var dir = Path.GetDirectoryName(storePath);
            if (!string.IsNullOrWhiteSpace(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

            File.WriteAllText(storePath, JsonConvert.SerializeObject(set.OrderBy(p => p, StringComparer.OrdinalIgnoreCase).ToList()));
        }
    }
}
