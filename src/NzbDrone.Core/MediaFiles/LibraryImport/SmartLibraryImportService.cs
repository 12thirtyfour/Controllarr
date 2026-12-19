using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NLog;
using NzbDrone.Common.Disk;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Dat;
using NzbDrone.Core.Games;
using NzbDrone.Core.MediaFiles.Archive;
using NzbDrone.Core.MediaFiles.Disc;
using NzbDrone.Core.Messaging.Commands;
using NzbDrone.Core.MetadataSource.Game;
using NzbDrone.Core.Organizer;
using NzbDrone.Core.Platforms;
using NzbDrone.Core.Platforms.Commands;
using NzbDrone.Core.RootFolders;

namespace NzbDrone.Core.MediaFiles.LibraryImport
{
    public enum SmartImportMode
    {
        Move = 0,
        Copy = 1,
        AdoptInPlace = 2
    }

    public enum SmartImportItemStatus
    {
        Verified = 0,
        Duplicate = 1,
        Unverified = 2
    }

    public class SmartImportScanItem
    {
        public string FilePath { get; set; }
        public string FileName { get; set; }
        public long Size { get; set; }
        public SmartImportItemStatus Status { get; set; }
        public string PlatformSlug { get; set; }
        public string PlatformName { get; set; }
        public int? ExistingPlatformId { get; set; }
        public int PlatformCatalogId { get; set; }
        public string GameName { get; set; }
        public string RegionFolder { get; set; }
        public string Crc32 { get; set; }
        public string Sha1 { get; set; }
        public string ChdSha1 { get; set; }
        public string Reason { get; set; }
    }

    public class SmartImportPlatformGroup
    {
        public string PlatformSlug { get; set; }
        public string PlatformName { get; set; }
        public int PlatformCatalogId { get; set; }
        public int? ExistingPlatformId { get; set; }
        public bool IsNewPlatform => !ExistingPlatformId.HasValue;
        public int VerifiedCount { get; set; }
        public int DuplicateCount { get; set; }
        public long VerifiedBytes { get; set; }
        public List<SmartImportScanItem> Items { get; set; } = new List<SmartImportScanItem>();
    }

    public class SmartImportScanResult
    {
        public string FolderPath { get; set; }
        public int TotalFilesScanned { get; set; }
        public int VerifiedCount { get; set; }
        public int DuplicateCount { get; set; }
        public int UnverifiedCount { get; set; }
        public List<SmartImportPlatformGroup> Platforms { get; set; } = new List<SmartImportPlatformGroup>();
        public List<SmartImportScanItem> UnverifiedItems { get; set; } = new List<SmartImportScanItem>();
    }

    public class SmartImportExecuteRequest
    {
        public string FolderPath { get; set; }
        public string RootFolderPath { get; set; }
        public SmartImportMode Mode { get; set; } = SmartImportMode.Move;
        public bool AutoAddMissingPlatforms { get; set; } = true;
        public List<string> FilePaths { get; set; } = new List<string>();
    }

    public class SmartImportExecuteResult
    {
        public int ImportedCount { get; set; }
        public int SkippedDuplicateCount { get; set; }
        public int SkippedUnverifiedCount { get; set; }
        public int FailedCount { get; set; }
        public int PlatformsProvisionedCount { get; set; }
        public List<int> AffectedPlatformIds { get; set; } = new List<int>();
        public List<string> Errors { get; set; } = new List<string>();
    }

    public interface ISmartLibraryImportService
    {
        SmartImportScanResult ScanFolder(string folderPath);
        SmartImportExecuteResult ExecuteImport(SmartImportExecuteRequest request);
    }

    public class SmartLibraryImportService : ISmartLibraryImportService
    {
        private readonly IDiskProvider _diskProvider;
        private readonly IPlatformService _platformService;
        private readonly IAddPlatformService _addPlatformService;
        private readonly IRootFolderService _rootFolderService;
        private readonly IMediaFileService _mediaFileService;
        private readonly IDatCacheService _datCacheService;
        private readonly IFileHashCacheService _fileHashCacheService;
        private readonly IChdCacheService _chdCacheService;
        private readonly IDiscCompressionService _discCompressionService;
        private readonly IManageCommandQueue _commandQueueManager;
        private readonly Logger _logger;

        public SmartLibraryImportService(
            IDiskProvider diskProvider,
            IPlatformService platformService,
            IAddPlatformService addPlatformService,
            IRootFolderService rootFolderService,
            IMediaFileService mediaFileService,
            IDatCacheService datCacheService,
            Logger logger,
            IFileHashCacheService fileHashCacheService = null,
            IChdCacheService chdCacheService = null,
            IDiscCompressionService discCompressionService = null,
            IManageCommandQueue commandQueueManager = null)
        {
            _diskProvider = diskProvider;
            _platformService = platformService;
            _addPlatformService = addPlatformService;
            _rootFolderService = rootFolderService;
            _mediaFileService = mediaFileService;
            _datCacheService = datCacheService;
            _fileHashCacheService = fileHashCacheService ?? FileHashCacheStore.DefaultInstance;
            _chdCacheService = chdCacheService ?? UnmanagedDiskScanner.DefaultChdCache;
            _discCompressionService = discCompressionService;
            _commandQueueManager = commandQueueManager;
            _logger = logger;
        }

        public SmartImportScanResult ScanFolder(string folderPath)
        {
            var result = new SmartImportScanResult { FolderPath = folderPath };
            if (string.IsNullOrWhiteSpace(folderPath) || !_diskProvider.FolderExists(folderPath))
            {
                return result;
            }

            var allPlatforms = _platformService.GetAllSeries() ?? new List<Platform>();
            var existingBySlug = new Dictionary<string, Platform>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in allPlatforms)
            {
                if (!string.IsNullOrWhiteSpace(p.TitleSlug))
                {
                    existingBySlug.TryAdd(p.TitleSlug, p);
                }
            }

            var existingHashesByPlatform = new Dictionary<int, HashSet<string>>();
            var seenBatchHashesBySlug = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
            var groupsBySlug = new Dictionary<string, SmartImportPlatformGroup>(StringComparer.OrdinalIgnoreCase);

            var allFiles = (_diskProvider.GetFiles(folderPath, true) ?? Array.Empty<string>()).ToList();
            var sheetDirs = new HashSet<string>(
                allFiles
                    .Where(f => DiscSheetHelper.IsDiscSheetExtension(Path.GetExtension(f)))
                    .Select(f => Path.GetDirectoryName(f) ?? string.Empty),
                StringComparer.OrdinalIgnoreCase);

            foreach (var filePath in allFiles)
            {
                var fileName = Path.GetFileName(filePath);
                var ext = Path.GetExtension(fileName);
                if (string.IsNullOrWhiteSpace(fileName) ||
                    ArchiveRepackService.IsJunkEntry(filePath, fileName) ||
                    RegionHelper.IsBios(fileName, null, null, filePath))
                {
                    continue;
                }

                if (DiscSheetHelper.IsCompanionTrackExtension(ext) &&
                    sheetDirs.Contains(Path.GetDirectoryName(filePath) ?? string.Empty))
                {
                    continue;
                }

                if (!MediaFileExtensions.RomExtensions.Contains(ext) &&
                    !ArchiveRepackService.IsArchiveExtension(ext) &&
                    !DiscSheetHelper.IsDiscSheetExtension(ext))
                {
                    continue;
                }

                result.TotalFilesScanned++;
                var size = _diskProvider.GetFileSize(filePath);

                var hashes = UnmanagedDiskScanner.ComputeFileOrArchiveHashes(
                    filePath,
                    MediaFileExtensions.RomExtensions,
                    _datCacheService,
                    _logger,
                    _discCompressionService,
                    _fileHashCacheService,
                    _chdCacheService);

                hashes.TryGetValue("CRC32", out var crc32);
                hashes.TryGetValue("SHA-1", out var sha1);
                hashes.TryGetValue("MD5", out var md5);
                hashes.TryGetValue("SHA-256", out var sha256);
                hashes.TryGetValue("CHD-SHA1", out var chdSha1);

                DatEntryWithPlatform match = null;
                if (_datCacheService != null && !hashes.ContainsKey("CORRUPT_ARCHIVE"))
                {
                    match = !string.IsNullOrWhiteSpace(chdSha1)
                        ? _datCacheService.FindPlatformByChdSha1(chdSha1)
                        : _datCacheService.FindPlatformByHash(crc32, sha1, md5, sha256);
                }

                if (match?.DatEntry == null || string.IsNullOrWhiteSpace(match.PlatformSlug))
                {
                    result.UnverifiedCount++;
                    result.UnverifiedItems.Add(new SmartImportScanItem
                    {
                        FilePath = filePath,
                        FileName = fileName,
                        Size = size,
                        Status = SmartImportItemStatus.Unverified,
                        Crc32 = crc32,
                        Sha1 = sha1,
                        ChdSha1 = chdSha1,
                        Reason = hashes.ContainsKey("CORRUPT_ARCHIVE")
                            ? "Corrupt or unreadable archive"
                            : "No verified DAT hash match found"
                    });
                    continue;
                }

                var slug = match.PlatformSlug;
                existingBySlug.TryGetValue(slug, out var existingPlatform);

                var platformName = existingPlatform?.Title ?? slug;
                var platformCatalogId = existingPlatform?.CatalogId ?? 0;
                if (GameCatalogProxy.TryResolveBuiltInPlatform(0, slug, null, out var builtIn))
                {
                    platformName = existingPlatform?.Title ?? builtIn.Name;
                    platformCatalogId = builtIn.CatalogId;
                    slug = builtIn.Slug;
                }

                if (!groupsBySlug.TryGetValue(slug, out var group))
                {
                    group = new SmartImportPlatformGroup
                    {
                        PlatformSlug = slug,
                        PlatformName = platformName,
                        PlatformCatalogId = platformCatalogId,
                        ExistingPlatformId = existingPlatform?.Id
                    };
                    groupsBySlug[slug] = group;
                }

                var isDuplicate = false;
                if (existingPlatform != null)
                {
                    var libHashes = GetExistingHashes(existingPlatform.Id, existingHashesByPlatform);
                    isDuplicate = MatchesHashSet(hashes, libHashes);
                }

                if (!isDuplicate)
                {
                    if (!seenBatchHashesBySlug.TryGetValue(slug, out var batchSet))
                    {
                        batchSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        seenBatchHashesBySlug[slug] = batchSet;
                    }

                    if (MatchesHashSet(hashes, batchSet))
                    {
                        isDuplicate = true;
                    }
                    else
                    {
                        AddHashes(hashes, batchSet);
                    }
                }

                var regionFolder = GameCatalogProxy.ResolveCanonicalRegionFolderForRom(
                    filePath,
                    match.DatEntry.RomName ?? match.DatEntry.GameName ?? fileName);

                var scanItem = new SmartImportScanItem
                {
                    FilePath = filePath,
                    FileName = fileName,
                    Size = size,
                    Status = isDuplicate ? SmartImportItemStatus.Duplicate : SmartImportItemStatus.Verified,
                    PlatformSlug = slug,
                    PlatformName = platformName,
                    ExistingPlatformId = existingPlatform?.Id,
                    PlatformCatalogId = platformCatalogId,
                    GameName = match.DatEntry.GameName ?? Path.GetFileNameWithoutExtension(fileName),
                    RegionFolder = regionFolder,
                    Crc32 = crc32,
                    Sha1 = sha1,
                    ChdSha1 = chdSha1,
                    Reason = isDuplicate ? "Duplicate of existing or batch ROM" : "Verified DAT match"
                };

                group.Items.Add(scanItem);
                if (isDuplicate)
                {
                    group.DuplicateCount++;
                    result.DuplicateCount++;
                }
                else
                {
                    group.VerifiedCount++;
                    group.VerifiedBytes += size;
                    result.VerifiedCount++;
                }
            }

            result.Platforms = groupsBySlug.Values
                .OrderByDescending(g => g.VerifiedCount)
                .ThenBy(g => g.PlatformName, StringComparer.OrdinalIgnoreCase)
                .ToList();

            return result;
        }

        public SmartImportExecuteResult ExecuteImport(SmartImportExecuteRequest request)
        {
            var result = new SmartImportExecuteResult();
            if (request == null || string.IsNullOrWhiteSpace(request.FolderPath))
            {
                return result;
            }

            var scan = ScanFolder(request.FolderPath);
            result.SkippedDuplicateCount = scan.DuplicateCount;
            result.SkippedUnverifiedCount = scan.UnverifiedCount;

            var selectedSet = request.FilePaths != null && request.FilePaths.Count > 0
                ? new HashSet<string>(request.FilePaths, StringComparer.OrdinalIgnoreCase)
                : null;

            var effectiveRoot = !string.IsNullOrWhiteSpace(request.RootFolderPath)
                ? request.RootFolderPath
                : _rootFolderService?.All()?.FirstOrDefault(r => !string.IsNullOrWhiteSpace(r.Path))?.Path;

            var platformsBySlug = (_platformService.GetAllSeries() ?? new List<Platform>())
                .Where(p => !string.IsNullOrWhiteSpace(p.TitleSlug))
                .GroupBy(p => p.TitleSlug, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

            var affectedPlatformIds = new HashSet<int>();

            foreach (var group in scan.Platforms)
            {
                var verifiedItems = group.Items
                    .Where(i => i.Status == SmartImportItemStatus.Verified &&
                                (selectedSet == null || selectedSet.Contains(i.FilePath)))
                    .ToList();

                if (verifiedItems.Count == 0)
                {
                    continue;
                }

                if (!platformsBySlug.TryGetValue(group.PlatformSlug, out var targetPlatform))
                {
                    if (!request.AutoAddMissingPlatforms || group.PlatformCatalogId <= 0 || string.IsNullOrWhiteSpace(effectiveRoot))
                    {
                        result.FailedCount += verifiedItems.Count;
                        result.Errors.Add($"Platform '{group.PlatformName}' is not in library and could not be auto-provisioned.");
                        continue;
                    }

                    targetPlatform = _addPlatformService.AddSeries(new Platform
                    {
                        CatalogId = group.PlatformCatalogId,
                        Title = group.PlatformName,
                        TitleSlug = group.PlatformSlug,
                        RootFolderPath = effectiveRoot,
                        Monitored = true,
                        RegionFolder = true,
                        AddOptions = new AddPlatformOptions { Monitor = MonitorTypes.Skip }
                    });

                    if (targetPlatform == null || string.IsNullOrWhiteSpace(targetPlatform.Path))
                    {
                        result.FailedCount += verifiedItems.Count;
                        result.Errors.Add($"Failed to provision platform '{group.PlatformName}'.");
                        continue;
                    }

                    platformsBySlug[group.PlatformSlug] = targetPlatform;
                    result.PlatformsProvisionedCount++;
                }

                affectedPlatformIds.Add(targetPlatform.Id);

                foreach (var item in verifiedItems)
                {
                    try
                    {
                        var regionDir = Path.Combine(targetPlatform.Path, item.RegionFolder ?? "Other Regions");
                        var isDisc = FileNameBuilder.IsDiscBasedGame(targetPlatform, MediaFileExtensions.GetRomExtension(item.FilePath), item.GameName);
                        var targetDir = isDisc
                            ? Path.Combine(regionDir, FileNameBuilder.CleanFolderName(Path.GetFileNameWithoutExtension(item.FileName)))
                            : regionDir;

                        if (!_diskProvider.FolderExists(targetDir))
                        {
                            _diskProvider.CreateFolder(targetDir);
                        }

                        var destPath = Path.Combine(targetDir, item.FileName);
                        if (item.FilePath.PathEquals(destPath))
                        {
                            result.ImportedCount++;
                            continue;
                        }

                        if (_diskProvider.FileExists(destPath))
                        {
                            result.SkippedDuplicateCount++;
                            continue;
                        }

                        TransferItemWithCompanions(item.FilePath, destPath, request.Mode);
                        result.ImportedCount++;
                    }
                    catch (Exception ex)
                    {
                        _logger.Warn(ex, "Smart import failed for '{0}'", item.FilePath);
                        result.FailedCount++;
                        result.Errors.Add($"{item.FileName}: {ex.Message}");
                    }
                }
            }

            result.AffectedPlatformIds = affectedPlatformIds.OrderBy(id => id).ToList();
            if (result.AffectedPlatformIds.Count > 0)
            {
                _commandQueueManager?.Push(new RefreshPlatformCommand(result.AffectedPlatformIds, true));
            }

            return result;
        }

        private void TransferItemWithCompanions(string sourcePath, string destPath, SmartImportMode mode)
        {
            var filesToTransfer = new List<(string Src, string Dst)> { (sourcePath, destPath) };
            var ext = Path.GetExtension(sourcePath);

            if (DiscSheetHelper.IsDiscSheetExtension(ext))
            {
                var sourceDir = Path.GetDirectoryName(sourcePath) ?? string.Empty;
                var destDir = Path.GetDirectoryName(destPath) ?? string.Empty;
                foreach (var trackPath in DiscSheetHelper.ResolveTrackFiles(sourcePath))
                {
                    if (_diskProvider.FileExists(trackPath))
                    {
                        var rel = Path.GetRelativePath(sourceDir, trackPath);
                        filesToTransfer.Add((trackPath, Path.Combine(destDir, rel)));
                    }
                }
            }

            foreach (var (src, dst) in filesToTransfer)
            {
                var dstDir = Path.GetDirectoryName(dst);
                if (!string.IsNullOrWhiteSpace(dstDir) && !_diskProvider.FolderExists(dstDir))
                {
                    _diskProvider.CreateFolder(dstDir);
                }

                if (mode == SmartImportMode.Copy)
                {
                    _diskProvider.CopyFile(src, dst, false);
                }
                else
                {
                    _diskProvider.MoveFile(src, dst, false);
                }
            }
        }

        private HashSet<string> GetExistingHashes(int platformId, Dictionary<int, HashSet<string>> cache)
        {
            if (cache.TryGetValue(platformId, out var set))
            {
                return set;
            }

            set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var files = _mediaFileService?.GetFilesBySeries(platformId);
            if (files != null)
            {
                foreach (var f in files)
                {
                    if (!string.IsNullOrWhiteSpace(f?.ReleaseHash))
                    {
                        set.Add(f.ReleaseHash.Trim());
                    }

                    if (!string.IsNullOrWhiteSpace(f?.ChdHash))
                    {
                        set.Add(f.ChdHash.Trim());
                    }
                }
            }

            cache[platformId] = set;
            return set;
        }

        private static bool MatchesHashSet(Dictionary<string, string> hashes, HashSet<string> set)
        {
            if (hashes == null || set == null || set.Count == 0)
            {
                return false;
            }

            foreach (var key in new[] { "CRC32", "SHA-1", "MD5", "SHA-256", "CHD-SHA1", "CHD-RAW-SHA1" })
            {
                if (hashes.TryGetValue(key, out var val) && !string.IsNullOrWhiteSpace(val) && set.Contains(val.Trim()))
                {
                    return true;
                }
            }

            return false;
        }

        private static void AddHashes(Dictionary<string, string> hashes, HashSet<string> set)
        {
            foreach (var key in new[] { "CRC32", "SHA-1", "MD5", "SHA-256", "CHD-SHA1", "CHD-RAW-SHA1" })
            {
                if (hashes.TryGetValue(key, out var val) && !string.IsNullOrWhiteSpace(val))
                {
                    set.Add(val.Trim());
                }
            }
        }
    }
}
