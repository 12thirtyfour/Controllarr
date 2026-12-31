using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Controllarr.Common.Disk;
using Controllarr.Common.EnsureThat;
using Controllarr.Common.EnvironmentInfo;
using Controllarr.Core.Dat;
using Controllarr.Core.MediaFiles.Archive;
using Controllarr.Core.MediaFiles.Commands;
using Controllarr.Core.MediaFiles.Disc;
using Controllarr.Core.MediaFiles.Intake;
using Controllarr.Core.MediaFiles.LibraryImport;
using Controllarr.Core.Messaging.Commands;
using Controllarr.Core.MetadataSource.Game;
using Controllarr.Core.Parser;
using Controllarr.Core.Platforms;
using Controllarr.Core.Platforms.Commands;
using Controllarr.Core.RootFolders;
using Newtonsoft.Json;
using NLog;

namespace Controllarr.Core.MediaFiles.Triage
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

        private static readonly object IgnoreFileLock = new object();

        private readonly IPlatformService _seriesService;
        private readonly IMediaFileService _mediaFileService;
        private readonly IDatCacheService _datCacheService;
        private readonly IDiskProvider _diskProvider;
        private readonly IAppFolderInfo _appFolderInfo;
        private readonly IRomIntakePipeline _romIntakePipeline;
        private readonly Logger _logger;
        private readonly IFileHashCacheService _fileHashCacheService;
        private readonly IAddPlatformService _addPlatformService;
        private readonly IRootFolderService _rootFolderService;
        private readonly IManageCommandQueue _commandQueueManager;
        private readonly ISmartLibraryImportService _smartLibraryImportService;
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
            IRomIntakePipeline romIntakePipeline,
            IFileHashCacheService fileHashCacheService = null,
            IAddPlatformService addPlatformService = null,
            IRootFolderService rootFolderService = null,
            IManageCommandQueue commandQueueManager = null,
            ISmartLibraryImportService smartLibraryImportService = null)
        {
            Ensure.That(romIntakePipeline, () => romIntakePipeline).IsNotNull();

            _seriesService = seriesService;
            _mediaFileService = mediaFileService;
            _datCacheService = datCacheService;
            _diskProvider = diskProvider;
            _appFolderInfo = appFolderInfo;
            _romIntakePipeline = romIntakePipeline;
            _logger = logger;
            _fileHashCacheService = fileHashCacheService ?? FileHashCacheStore.DefaultInstance;
            _addPlatformService = addPlatformService;
            _rootFolderService = rootFolderService;
            _commandQueueManager = commandQueueManager;
            _smartLibraryImportService = smartLibraryImportService;
        }

        public LibraryTriageGlobalSummary GetGlobalSummary(bool forceRefresh = false)
        {
            if (IsAnyLibraryImportActive())
            {
                return new LibraryTriageGlobalSummary
                {
                    ScannedAtUtc = DateTime.UtcNow
                };
            }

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

            if (IsImportActiveForPlatform(platform))
            {
                return result;
            }

            var rootPath = Path.GetFullPath(platform.Path);
            var trackedFiles = _mediaFileService.GetFilesBySeries(platformId) ?? new List<RomFile>();
            var trackedPathSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var trackedByHash = new Dictionary<string, RomFile>(StringComparer.OrdinalIgnoreCase);
            var trackedById = new Dictionary<int, RomFile>();
            var targetTrackedByHashCache = new Dictionary<int, Dictionary<string, RomFile>>();
            var targetTrackedByIdCache = new Dictionary<int, Dictionary<int, RomFile>>();

            foreach (var rf in trackedFiles)
            {
                if (rf != null && rf.Id > 0)
                {
                    trackedById[rf.Id] = rf;
                }

                var fullTracked = ResolveTrackedPath(rootPath, rf);
                if (!string.IsNullOrWhiteSpace(fullTracked))
                {
                    AddTrackedPathAndCompanions(trackedPathSet, fullTracked);
                    IndexTrackedRomHashes(fullTracked, rf, trackedByHash, _fileHashCacheService);
                }

                if (!string.IsNullOrWhiteSpace(rf.ChdHash))
                {
                    trackedByHash.TryAdd("CHD:" + rf.ChdHash.Trim().ToLowerInvariant(), rf);
                }
            }

            targetTrackedByHashCache[platformId] = trackedByHash;
            targetTrackedByIdCache[platformId] = trackedById;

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
                if (IsExcludedPath(relativePath, fullPath) || IsTransientStagingFile(fullPath))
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
                        trackedById,
                        unmappedHashSeen,
                        platformsBySlug,
                        targetTrackedByHashCache,
                        targetTrackedByIdCache);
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

            var incompleteTrackedRomIds = new HashSet<int>();
            var isDiscPlatform = Games.PlatformCatalogService.IsDiscBasedPlatform(platform.TitleSlug, platform.Title);

            foreach (var rf in trackedFiles)
            {
                var fullTrackedPath = ResolveTrackedPath(rootPath, rf);
                if (isDiscPlatform &&
                    !string.IsNullOrWhiteSpace(fullTrackedPath) &&
                    File.Exists(fullTrackedPath) &&
                    DiscSheetHelper.IsDiscSheetExtension(Path.GetExtension(fullTrackedPath)) &&
                    !DiscSheetHelper.TryValidateOrRepairDiscSheet(fullTrackedPath, out var sheetFailureReason))
                {
                    incompleteTrackedRomIds.Add(rf.Id);
                    var isIgnored = ignoredPaths.Contains(fullTrackedPath);
                    if (isIgnored)
                    {
                        result.IgnoredCount++;
                        if (!includeIgnored)
                        {
                            continue;
                        }
                    }

                    result.CorruptCount++;
                    result.ReclaimableBytes += rf.Size;
                    result.Items.Add(new LibraryTriageItem
                    {
                        FilePath = fullTrackedPath,
                        RelativePath = rf.RelativePath,
                        FileName = Path.GetFileName(rf.RelativePath),
                        Size = rf.Size,
                        Category = LibraryTriageCategory.Corrupt,
                        Reason = sheetFailureReason,
                        IsIgnored = isIgnored,
                        RomFileId = rf.Id
                    });
                    continue;
                }

                if (incompleteTrackedRomIds.Contains(rf.Id) ||
                    !LibraryCompressionService.IsFileCompressionMismatched(rf, platform, out var mismatchReason))
                {
                    continue;
                }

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
            var targetTrackedByHash = BuildTrackedHashMap(targetPlatformId, targetRoot);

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
                    if (targetTrackedByHash.Count > 0)
                    {
                        var candidate = _romIntakePipeline.IdentifyFile(
                            fullSource,
                            new RomIntakeContext
                            {
                                PreferredPlatform = targetPlatform,
                                CheckLibraryDuplicates = false,
                                AllowDiscConversionVerification = false
                            });

                        if (candidate != null)
                        {
                            var candidateKeys = BuildHashKeys(candidate.Crc32, candidate.Sha1, candidate.ChdSha1);
                            RomFile existingTargetRom = null;
                            foreach (var key in candidateKeys)
                            {
                                if (targetTrackedByHash.TryGetValue(key, out existingTargetRom))
                                {
                                    break;
                                }
                            }

                            if (existingTargetRom != null)
                            {
                                result.SkippedCount++;
                                result.Errors.Add($"{fileName}: Already exists in {targetPlatform.Title} ({existingTargetRom.RelativePath}); skipped move.");
                                continue;
                            }
                        }
                    }

                    var destPath = Path.GetFullPath(Path.Combine(targetRoot, fileName));
                    if (!IsWithinRoot(targetRoot, destPath))
                    {
                        result.SkippedCount++;
                        continue;
                    }

                    var companionTracks = ResolveUnsharedCompanionTracks(fullSource, sourceRoot, trackedSet);
                    var sourceDir = Path.GetDirectoryName(fullSource) ?? sourceRoot;
                    var destDir = Path.GetDirectoryName(destPath) ?? targetRoot;
                    var plannedTrackMoves = new List<(string SourcePath, string DestPath)>(companionTracks.Count);
                    var trackCollisionOrEscape = false;

                    foreach (var trackPath in companionTracks)
                    {
                        var relTrackPath = Path.GetRelativePath(sourceDir, trackPath);
                        var destTrackPath = Path.GetFullPath(Path.Combine(destDir, relTrackPath));
                        if (!IsWithinRoot(targetRoot, destTrackPath))
                        {
                            result.SkippedCount++;
                            trackCollisionOrEscape = true;
                            break;
                        }

                        if (_diskProvider.FileExists(destTrackPath))
                        {
                            result.FailedCount++;
                            result.Errors.Add($"Destination file already exists: {destTrackPath}");
                            trackCollisionOrEscape = true;
                            break;
                        }

                        plannedTrackMoves.Add((trackPath, destTrackPath));
                    }

                    if (trackCollisionOrEscape)
                    {
                        continue;
                    }

                    if (_diskProvider.FileExists(destPath))
                    {
                        result.FailedCount++;
                        result.Errors.Add($"Destination file already exists: {destPath}");
                        continue;
                    }

                    if (!string.IsNullOrWhiteSpace(destDir) && !_diskProvider.FolderExists(destDir))
                    {
                        _diskProvider.CreateFolder(destDir);
                    }

                    _diskProvider.MoveFile(fullSource, destPath);
                    var movedSources = new List<string> { fullSource };

                    foreach (var (trackSource, trackDest) in plannedTrackMoves)
                    {
                        var trackDestDir = Path.GetDirectoryName(trackDest);
                        if (!string.IsNullOrWhiteSpace(trackDestDir) && !_diskProvider.FolderExists(trackDestDir))
                        {
                            _diskProvider.CreateFolder(trackDestDir);
                        }

                        _diskProvider.MoveFile(trackSource, trackDest);
                        movedSources.Add(trackSource);
                    }

                    RemoveIgnoredPaths(movedSources);
                    result.ProcessedCount++;
                }
                catch (Exception ex)
                {
                    _logger.Warn(ex, "Failed to move triage file {0}", rawPath);
                    result.FailedCount++;
                    result.Errors.Add($"{Path.GetFileName(rawPath)}: {ex.Message}");
                }
            }

            if (result.ProcessedCount > 0)
            {
                _commandQueueManager?.Push(new RefreshPlatformCommand(new List<int> { targetPlatformId }, true));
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
            var isDiscPlatform = Games.PlatformCatalogService.IsDiscBasedPlatform(platform.TitleSlug, platform.Title);
            var trackedByFullPath = new Dictionary<string, RomFile>(StringComparer.OrdinalIgnoreCase);
            foreach (var rf in _mediaFileService.GetFilesBySeries(platformId) ?? new List<RomFile>())
            {
                var fullTracked = ResolveTrackedPath(rootPath, rf);
                if (!string.IsNullOrWhiteSpace(fullTracked))
                {
                    trackedByFullPath.TryAdd(fullTracked, rf);
                }
            }

            var deleted = new List<string>();

            foreach (var rawPath in filePaths.Where(p => !string.IsNullOrWhiteSpace(p)).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                try
                {
                    var fullPath = Path.GetFullPath(rawPath);
                    if (!IsWithinRoot(rootPath, fullPath))
                    {
                        result.SkippedCount++;
                        continue;
                    }

                    if (trackedSet.Contains(fullPath))
                    {
                        if (isDiscPlatform &&
                            trackedByFullPath.TryGetValue(fullPath, out var trackedRom) &&
                            DiscSheetHelper.IsDiscSheetExtension(Path.GetExtension(fullPath)) &&
                            _diskProvider.FileExists(fullPath) &&
                            !DiscSheetHelper.TryValidateOrRepairDiscSheet(fullPath, out _))
                        {
                            var remainingCompanions = DiscSheetHelper.ResolveTrackFiles(fullPath)
                                .Where(p => !string.IsNullOrWhiteSpace(p) &&
                                            !string.Equals(p, fullPath, StringComparison.OrdinalIgnoreCase) &&
                                            IsWithinRoot(rootPath, Path.GetFullPath(p)) &&
                                            _diskProvider.FileExists(p))
                                .ToList();

                            var sheetSize = _diskProvider.GetFileSize(fullPath);
                            _diskProvider.DeleteFile(fullPath);
                            deleted.Add(fullPath);
                            result.BytesReclaimed += sheetSize;

                            foreach (var companion in remainingCompanions)
                            {
                                var companionSize = _diskProvider.GetFileSize(companion);
                                _diskProvider.DeleteFile(companion);
                                deleted.Add(companion);
                                result.BytesReclaimed += companionSize;
                            }

                            _mediaFileService.Delete(trackedRom, DeleteMediaFileReason.Manual);
                            result.ProcessedCount++;
                            continue;
                        }

                        result.SkippedCount++;
                        continue;
                    }

                    if (!_diskProvider.FileExists(fullPath))
                    {
                        result.SkippedCount++;
                        continue;
                    }

                    var unmappedCompanions = ResolveUnsharedCompanionTracks(fullPath, rootPath, trackedSet);
                    var size = _diskProvider.GetFileSize(fullPath);
                    _diskProvider.DeleteFile(fullPath);
                    deleted.Add(fullPath);
                    result.BytesReclaimed += size;

                    foreach (var companion in unmappedCompanions)
                    {
                        var companionSize = _diskProvider.GetFileSize(companion);
                        _diskProvider.DeleteFile(companion);
                        deleted.Add(companion);
                        result.BytesReclaimed += companionSize;
                    }

                    result.ProcessedCount++;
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
            Dictionary<int, RomFile> trackedById,
            Dictionary<string, string> unmappedHashSeen,
            Dictionary<string, Platform> platformsBySlug,
            Dictionary<int, Dictionary<string, RomFile>> targetTrackedByHashCache,
            Dictionary<int, Dictionary<int, RomFile>> targetTrackedByIdCache)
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

            if (Games.PlatformCatalogService.IsDiscBasedPlatform(platform.TitleSlug, platform.Title) &&
                DiscSheetHelper.IsDiscSheetExtension(Path.GetExtension(fullPath)) &&
                !DiscSheetHelper.TryValidateOrRepairDiscSheet(fullPath, out var unmappedSheetReason))
            {
                item.Category = LibraryTriageCategory.Corrupt;
                item.Reason = unmappedSheetReason;
                return item;
            }

            var candidate = _romIntakePipeline.IdentifyFile(
                fullPath,
                new RomIntakeContext
                {
                    PreferredPlatform = platform,
                    CheckLibraryDuplicates = false,
                    AllowDiscConversionVerification = false
                });

            if (candidate == null ||
                candidate.Status == RomIntakeStatus.Corrupt ||
                (ArchiveRepackService.IsArchiveExtension(Path.GetExtension(fullPath)) &&
                 candidate.Status != RomIntakeStatus.Bios &&
                 !RomHashHelper.HasAnyComputedHash(candidate.Hashes)))
            {
                item.Category = LibraryTriageCategory.Corrupt;
                item.Reason = candidate?.Reason ?? "Corrupt or unreadable archive";
                return item;
            }

            item.Crc32 = candidate.Crc32;
            item.Sha1 = candidate.Sha1;
            item.ChdSha1 = candidate.ChdSha1;

            var hashKeys = BuildHashKeys(candidate.Crc32, candidate.Sha1, candidate.ChdSha1);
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

            if (candidate.DatEntry != null &&
                !string.IsNullOrWhiteSpace(candidate.PlatformSlug) &&
                !string.Equals(candidate.PlatformSlug, platform.TitleSlug, StringComparison.OrdinalIgnoreCase) &&
                !PlatformCompatibilityValidator.IsPlatformMatch(candidate.PlatformSlug, platform.TitleSlug))
            {
                var targetPlatform = candidate.ExistingPlatform;
                if (targetPlatform == null)
                {
                    platformsBySlug.TryGetValue(candidate.PlatformSlug, out targetPlatform);
                }

                if (targetPlatform != null)
                {
                    var targetTrackedByHash = GetOrBuildTrackedHashMap(targetPlatform, targetTrackedByHashCache);
                    foreach (var key in hashKeys)
                    {
                        if (targetTrackedByHash.TryGetValue(key, out var existingTargetRom))
                        {
                            item.Category = LibraryTriageCategory.Duplicate;
                            item.DuplicateOfRomFileId = existingTargetRom.Id;
                            item.DuplicateOfRelativePath = $"{targetPlatform.Title}: {existingTargetRom.RelativePath}";
                            item.Reason = $"Duplicate of tracked file in {targetPlatform.Title}: {existingTargetRom.RelativePath}";
                            return item;
                        }
                    }

                    if (candidate.MatchedGame != null &&
                        candidate.MatchedGame.HasFile &&
                        (candidate.MatchedGame.PlatformId == 0 || candidate.MatchedGame.PlatformId == targetPlatform.Id))
                    {
                        var targetTrackedById = GetOrBuildTrackedIdMap(targetPlatform, targetTrackedByIdCache);
                        RomFile existingTargetRom = null;
                        if (candidate.MatchedGame.RomFileId > 0 &&
                            !targetTrackedById.TryGetValue(candidate.MatchedGame.RomFileId, out existingTargetRom))
                        {
                            existingTargetRom = _mediaFileService.Get(candidate.MatchedGame.RomFileId);
                        }

                        item.Category = LibraryTriageCategory.Duplicate;
                        item.DuplicateOfRomFileId = existingTargetRom?.Id ?? (candidate.MatchedGame.RomFileId > 0 ? candidate.MatchedGame.RomFileId : (int?)null);
                        item.DuplicateOfRelativePath = existingTargetRom != null
                            ? $"{targetPlatform.Title}: {existingTargetRom.RelativePath}"
                            : $"{targetPlatform.Title}: {candidate.MatchedGame.Title}";
                        item.Reason = existingTargetRom != null
                            ? $"Duplicate of tracked file in {targetPlatform.Title}: {existingTargetRom.RelativePath}"
                            : $"Duplicate of tracked game in {targetPlatform.Title}: {candidate.MatchedGame.Title}";
                        return item;
                    }

                    item.Category = LibraryTriageCategory.Misfiled;
                    item.SuggestedPlatformId = targetPlatform.Id;
                    item.SuggestedPlatformName = targetPlatform.Title;
                    item.SuggestedPlatformSlug = targetPlatform.TitleSlug;
                    item.SuggestedGameName = candidate.DatEntry.GameName;
                    item.Reason = !string.IsNullOrWhiteSpace(candidate.DatEntry.GameName)
                        ? $"Hash matches {targetPlatform.Title}: {candidate.DatEntry.GameName}"
                        : $"Hash matches {targetPlatform.Title}";
                    return item;
                }

                if (GameCatalogProxy.TryResolveBuiltInPlatform(0, candidate.PlatformSlug, null, out var builtInPlatform))
                {
                    item.Category = LibraryTriageCategory.Misfiled;
                    item.SuggestedPlatformId = null;
                    item.SuggestedPlatformName = builtInPlatform.Name;
                    item.SuggestedPlatformSlug = builtInPlatform.Slug;
                    item.SuggestedPlatformCatalogId = builtInPlatform.CatalogId;
                    item.SuggestedGameName = candidate.DatEntry.GameName;
                    item.Reason = !string.IsNullOrWhiteSpace(candidate.DatEntry.GameName)
                        ? $"Hash matches {builtInPlatform.Name} (not yet in library): {candidate.DatEntry.GameName}"
                        : $"Hash matches {builtInPlatform.Name} (not yet in library)";
                    return item;
                }
            }

            if (candidate.MatchedGame != null &&
                candidate.MatchedGame.HasFile &&
                (candidate.MatchedGame.PlatformId == 0 || candidate.MatchedGame.PlatformId == platform.Id))
            {
                RomFile existingRom = null;
                if (candidate.MatchedGame.RomFileId > 0 &&
                    !trackedById.TryGetValue(candidate.MatchedGame.RomFileId, out existingRom))
                {
                    existingRom = _mediaFileService.Get(candidate.MatchedGame.RomFileId);
                }

                item.Category = LibraryTriageCategory.Duplicate;
                item.DuplicateOfRomFileId = existingRom?.Id ?? (candidate.MatchedGame.RomFileId > 0 ? candidate.MatchedGame.RomFileId : (int?)null);
                item.DuplicateOfRelativePath = existingRom?.RelativePath;
                item.Reason = existingRom != null
                    ? $"Duplicate of tracked library file: {existingRom.RelativePath}"
                    : $"Duplicate of tracked library game: {candidate.MatchedGame.Title}";
                return item;
            }

            if (candidate.DatEntry != null)
            {
                item.Reason = candidate.MatchedGame != null && !candidate.MatchedGame.HasFile
                    ? $"DAT-verified ROM ({candidate.DatEntry.GameName ?? candidate.FileName}) matches unlinked library game '{candidate.MatchedGame.Title}' — run platform refresh/disk scan to link"
                    : $"DAT-verified ROM ({candidate.DatEntry.GameName ?? candidate.FileName}) is not linked to a library game entry";
            }

            return item;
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

                if (!string.IsNullOrWhiteSpace(romFile?.ReleaseHash))
                {
                    var releaseHash = romFile.ReleaseHash.Trim().ToLowerInvariant();
                    if (releaseHash.Length == 40)
                    {
                        trackedByHash.TryAdd("SHA1:" + releaseHash, romFile);
                    }
                    else if (releaseHash.Length == 8)
                    {
                        trackedByHash.TryAdd("CRC32:" + releaseHash, romFile);
                    }
                }

                if ((fileHashCacheService ?? FileHashCacheStore.DefaultInstance).TryGet(fullPath, info.Length, info.LastWriteTimeUtc.Ticks, false, out var cached) &&
                    cached != null)
                {
                    cached.TryGetValue("CRC32", out var crc);
                    if (!cached.TryGetValue("SHA1", out var sha1))
                    {
                        cached.TryGetValue("SHA-1", out sha1);
                    }

                    if (!cached.TryGetValue("CHDSHA1", out var chd))
                    {
                        cached.TryGetValue("CHD-SHA1", out chd);
                    }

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

        private Dictionary<int, RomFile> GetOrBuildTrackedIdMap(
            Platform targetPlatform,
            Dictionary<int, Dictionary<int, RomFile>> cache)
        {
            if (targetPlatform == null || targetPlatform.Id <= 0)
            {
                return new Dictionary<int, RomFile>();
            }

            if (cache != null && cache.TryGetValue(targetPlatform.Id, out var existing))
            {
                return existing;
            }

            var map = new Dictionary<int, RomFile>();
            var trackedFiles = _mediaFileService.GetFilesBySeries(targetPlatform.Id) ?? new List<RomFile>();
            foreach (var rf in trackedFiles)
            {
                if (rf != null && rf.Id > 0)
                {
                    map[rf.Id] = rf;
                }
            }

            if (cache != null)
            {
                cache[targetPlatform.Id] = map;
            }

            return map;
        }

        private Dictionary<string, RomFile> GetOrBuildTrackedHashMap(
            Platform targetPlatform,
            Dictionary<int, Dictionary<string, RomFile>> cache)
        {
            if (targetPlatform == null || targetPlatform.Id <= 0 || string.IsNullOrWhiteSpace(targetPlatform.Path))
            {
                return new Dictionary<string, RomFile>(StringComparer.OrdinalIgnoreCase);
            }

            if (cache != null && cache.TryGetValue(targetPlatform.Id, out var existing))
            {
                return existing;
            }

            var map = BuildTrackedHashMap(targetPlatform.Id, Path.GetFullPath(targetPlatform.Path));
            if (cache != null)
            {
                cache[targetPlatform.Id] = map;
            }

            return map;
        }

        private Dictionary<string, RomFile> BuildTrackedHashMap(int platformId, string rootPath)
        {
            var map = new Dictionary<string, RomFile>(StringComparer.OrdinalIgnoreCase);
            var trackedFiles = _mediaFileService.GetFilesBySeries(platformId) ?? new List<RomFile>();
            foreach (var rf in trackedFiles)
            {
                var fullTracked = ResolveTrackedPath(rootPath, rf);
                if (!string.IsNullOrWhiteSpace(fullTracked))
                {
                    IndexTrackedRomHashes(fullTracked, rf, map, _fileHashCacheService);
                }

                if (!string.IsNullOrWhiteSpace(rf?.ChdHash))
                {
                    map.TryAdd("CHD:" + rf.ChdHash.Trim().ToLowerInvariant(), rf);
                }
            }

            return map;
        }

        private List<string> ResolveUnsharedCompanionTracks(string sheetPath, string rootPath, HashSet<string> trackedSet)
        {
            if (string.IsNullOrWhiteSpace(sheetPath) ||
                !DiscSheetHelper.IsDiscSheetExtension(Path.GetExtension(sheetPath)) ||
                !File.Exists(sheetPath))
            {
                return new List<string>();
            }

            var candidates = DiscSheetHelper.ResolveTrackFiles(sheetPath);
            if (candidates.Count == 0)
            {
                return new List<string>();
            }

            var sharedTracks = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var rootFiles = _diskProvider.GetFiles(rootPath, true) ?? Array.Empty<string>();
            foreach (var otherFile in rootFiles)
            {
                if (string.IsNullOrWhiteSpace(otherFile) ||
                    !DiscSheetHelper.IsDiscSheetExtension(Path.GetExtension(otherFile)))
                {
                    continue;
                }

                var fullOther = Path.GetFullPath(otherFile);
                if (string.Equals(fullOther, sheetPath, StringComparison.OrdinalIgnoreCase) || !File.Exists(fullOther))
                {
                    continue;
                }

                foreach (var otherTrack in DiscSheetHelper.ResolveTrackFiles(fullOther))
                {
                    if (!string.IsNullOrWhiteSpace(otherTrack))
                    {
                        sharedTracks.Add(Path.GetFullPath(otherTrack));
                    }
                }
            }

            var result = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var track in candidates)
            {
                if (string.IsNullOrWhiteSpace(track))
                {
                    continue;
                }

                var fullTrack = Path.GetFullPath(track);
                if (string.Equals(fullTrack, sheetPath, StringComparison.OrdinalIgnoreCase) ||
                    !IsWithinRoot(rootPath, fullTrack) ||
                    trackedSet.Contains(fullTrack) ||
                    sharedTracks.Contains(fullTrack) ||
                    !_diskProvider.FileExists(fullTrack) ||
                    !seen.Add(fullTrack))
                {
                    continue;
                }

                result.Add(fullTrack);
            }

            return result;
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
                    AddTrackedPathAndCompanions(set, full);
                }
            }

            return set;
        }

        private static void AddTrackedPathAndCompanions(HashSet<string> trackedPathSet, string fullTrackedPath)
        {
            if (trackedPathSet == null || string.IsNullOrWhiteSpace(fullTrackedPath))
            {
                return;
            }

            trackedPathSet.Add(fullTrackedPath);
            if (!DiscSheetHelper.IsDiscSheetExtension(Path.GetExtension(fullTrackedPath)) || !File.Exists(fullTrackedPath))
            {
                return;
            }

            foreach (var trackPath in DiscSheetHelper.ResolveTrackFiles(fullTrackedPath))
            {
                if (!string.IsNullOrWhiteSpace(trackPath))
                {
                    trackedPathSet.Add(Path.GetFullPath(trackPath));
                }
            }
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

        private bool IsAnyLibraryImportActive()
        {
            var activeJobs = _smartLibraryImportService?.GetJobs();
            if (activeJobs != null && activeJobs.Any(j =>
                    j != null &&
                    j.State is SmartImportJobState.Queued or SmartImportJobState.Scanning or SmartImportJobState.Importing))
            {
                return true;
            }

            var activeCommands = _commandQueueManager?.GetStarted();
            return activeCommands != null && activeCommands.Any(IsActiveImportCommand);
        }

        private bool IsImportActiveForPlatform(Platform platform)
        {
            if (platform == null)
            {
                return false;
            }

            var activeJobs = _smartLibraryImportService?.GetJobs();
            if (activeJobs != null)
            {
                foreach (var job in activeJobs)
                {
                    if (job == null ||
                        job.State is not (SmartImportJobState.Queued or SmartImportJobState.Scanning or SmartImportJobState.Importing))
                    {
                        continue;
                    }

                    if (PathsOverlap(platform.Path, job.FolderPath) ||
                        PathsOverlap(platform.Path, job.RootFolderPath))
                    {
                        return true;
                    }
                }
            }

            var activeCommands = _commandQueueManager?.GetStarted();
            return activeCommands != null && activeCommands.Any(IsActiveImportCommand);
        }

        private static bool IsActiveImportCommand(CommandModel c)
        {
            return c != null &&
                   (c.Body is SmartLibraryImportCommand ||
                    string.Equals(c.Name, "SmartLibraryImport", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(c.Name, "DownloadedGamesScan", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(c.Name, "ManualImport", StringComparison.OrdinalIgnoreCase));
        }

        private static bool PathsOverlap(string pathA, string pathB)
        {
            if (string.IsNullOrWhiteSpace(pathA) || string.IsNullOrWhiteSpace(pathB))
            {
                return false;
            }

            var normA = Path.GetFullPath(pathA).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            var normB = Path.GetFullPath(pathB).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;

            return normA.StartsWith(normB, StringComparison.OrdinalIgnoreCase) ||
                   normB.StartsWith(normA, StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsTransientStagingFile(string fullPath)
        {
            if (string.IsNullOrWhiteSpace(fullPath))
            {
                return false;
            }

            var ext = Path.GetExtension(fullPath);
            return string.Equals(ext, ".tmp", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(ext, ".part", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(ext, ".partial", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(ext, ".!qB", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(ext, ".crdownload", StringComparison.OrdinalIgnoreCase);
        }
    }
}
