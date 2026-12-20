using System;
using System.Collections.Generic;
using System.Linq;
using NLog;
using NzbDrone.Common.Disk;
using NzbDrone.Core.Bios;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.Dat;
using NzbDrone.Core.MediaFiles.Disc;
using NzbDrone.Core.MediaFiles.GameImport;
using NzbDrone.Core.MediaFiles.Intake;
using NzbDrone.Core.Messaging.Commands;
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
        private readonly IManageCommandQueue _commandQueueManager;
        private readonly IRomIntakePipeline _romIntakePipeline;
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
            IManageCommandQueue commandQueueManager = null,
            IGameService gameService = null,
            IImportApprovedGames importApprovedGames = null,
            IBiosService biosService = null,
            IConfigService configService = null,
            IRomIntakePipeline romIntakePipeline = null)
        {
            _diskProvider = diskProvider;
            _platformService = platformService;
            _addPlatformService = addPlatformService;
            _rootFolderService = rootFolderService;
            _commandQueueManager = commandQueueManager;
            _logger = logger;
            _romIntakePipeline = romIntakePipeline ?? new RomIntakePipeline(
                diskProvider,
                platformService,
                gameService,
                mediaFileService,
                datCacheService,
                logger,
                importApprovedGames,
                biosService,
                discCompressionService,
                configService,
                importActivityService: null,
                fileHashCacheService: fileHashCacheService,
                chdCacheService: chdCacheService);
        }

        public SmartImportScanResult ScanFolder(string folderPath)
        {
            var scan = _romIntakePipeline.ScanPath(folderPath, new RomIntakeScanOptions
            {
                InspectArchivesInMemory = true,
                IncludeBios = true,
                AllowDiscConversionVerification = true
            });

            return BuildScanResult(folderPath, scan);
        }

        public SmartImportExecuteResult ExecuteImport(SmartImportExecuteRequest request)
        {
            var result = new SmartImportExecuteResult();
            if (request == null || string.IsNullOrWhiteSpace(request.FolderPath))
            {
                return result;
            }

            var intakeScan = _romIntakePipeline.ScanPath(request.FolderPath, new RomIntakeScanOptions
            {
                InspectArchivesInMemory = true,
                IncludeBios = true,
                AllowDiscConversionVerification = true
            });

            var scan = BuildScanResult(request.FolderPath, intakeScan);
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
            var platformsNeedingRefresh = new HashSet<int>();
            var totalCandidatesByArchive = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var importedCandidatesByArchive = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

            foreach (var c in intakeScan.Candidates.Where(c => !string.IsNullOrWhiteSpace(c.SourceArchivePath)))
            {
                totalCandidatesByArchive[c.SourceArchivePath] = totalCandidatesByArchive.GetValueOrDefault(c.SourceArchivePath) + 1;
            }

            var commitMode = request.Mode switch
            {
                SmartImportMode.Copy => RomIntakeCommitMode.Copy,
                SmartImportMode.AdoptInPlace => RomIntakeCommitMode.AdoptInPlace,
                _ => RomIntakeCommitMode.Move
            };

            var groupedCandidates = intakeScan.Candidates
                .Where(c => (c.Status is RomIntakeStatus.Verified or RomIntakeStatus.Bios) &&
                            !string.IsNullOrWhiteSpace(c.PlatformSlug) &&
                            (selectedSet == null || selectedSet.Contains(c.FilePath)))
                .GroupBy(c => c.PlatformSlug, StringComparer.OrdinalIgnoreCase);

            foreach (var group in groupedCandidates)
            {
                var candidates = group.ToList();
                var sample = candidates[0];

                if (!platformsBySlug.TryGetValue(sample.PlatformSlug, out var targetPlatform))
                {
                    if (!request.AutoAddMissingPlatforms || sample.PlatformCatalogId <= 0 || string.IsNullOrWhiteSpace(effectiveRoot))
                    {
                        result.FailedCount += candidates.Count;
                        result.Errors.Add($"Platform '{sample.PlatformName}' is not in library and could not be auto-provisioned.");
                        continue;
                    }

                    targetPlatform = _addPlatformService.AddSeries(new Platform
                    {
                        CatalogId = sample.PlatformCatalogId,
                        Title = sample.PlatformName,
                        TitleSlug = sample.PlatformSlug,
                        RootFolderPath = effectiveRoot,
                        Monitored = true,
                        RegionFolder = true,
                        AddOptions = new AddPlatformOptions { Monitor = MonitorTypes.Skip }
                    });

                    if (targetPlatform == null || string.IsNullOrWhiteSpace(targetPlatform.Path))
                    {
                        result.FailedCount += candidates.Count;
                        result.Errors.Add($"Failed to provision platform '{sample.PlatformName}'.");
                        continue;
                    }

                    platformsBySlug[sample.PlatformSlug] = targetPlatform;
                    result.PlatformsProvisionedCount++;
                    platformsNeedingRefresh.Add(targetPlatform.Id);
                }

                affectedPlatformIds.Add(targetPlatform.Id);

                foreach (var candidate in candidates)
                {
                    var commitResult = _romIntakePipeline.CommitLibraryCandidate(candidate, targetPlatform, commitMode);
                    if (commitResult.Imported)
                    {
                        result.ImportedCount++;
                        if (commitResult.NeedsPlatformRefresh)
                        {
                            platformsNeedingRefresh.Add(targetPlatform.Id);
                        }

                        if (!string.IsNullOrWhiteSpace(candidate.SourceArchivePath))
                        {
                            importedCandidatesByArchive[candidate.SourceArchivePath] =
                                importedCandidatesByArchive.GetValueOrDefault(candidate.SourceArchivePath) + 1;
                        }
                    }
                    else if (commitResult.SkippedDuplicate)
                    {
                        result.SkippedDuplicateCount++;
                    }
                    else
                    {
                        result.FailedCount++;
                        if (!string.IsNullOrWhiteSpace(commitResult.Error))
                        {
                            result.Errors.Add($"{candidate.FileName}: {commitResult.Error}");
                        }
                    }
                }
            }

            if (commitMode == RomIntakeCommitMode.Move)
            {
                foreach (var (archivePath, totalCount) in totalCandidatesByArchive)
                {
                    if (importedCandidatesByArchive.GetValueOrDefault(archivePath) == totalCount &&
                        _diskProvider.FileExists(archivePath))
                    {
                        try
                        {
                            _diskProvider.DeleteFile(archivePath);
                        }
                        catch (Exception ex)
                        {
                            _logger.Debug(ex, "Unable to delete source archive '{0}' after smart import", archivePath);
                        }
                    }
                }
            }

            result.AffectedPlatformIds = affectedPlatformIds.OrderBy(id => id).ToList();
            if (platformsNeedingRefresh.Count > 0)
            {
                _commandQueueManager?.Push(new RefreshPlatformCommand(platformsNeedingRefresh.OrderBy(id => id).ToList(), true));
            }

            return result;
        }

        private static SmartImportScanResult BuildScanResult(string folderPath, RomIntakeScanResult intakeScan)
        {
            var result = new SmartImportScanResult
            {
                FolderPath = folderPath,
                TotalFilesScanned = intakeScan?.TotalFilesScanned ?? 0
            };

            if (intakeScan?.Candidates == null)
            {
                return result;
            }

            var groupsBySlug = new Dictionary<string, SmartImportPlatformGroup>(StringComparer.OrdinalIgnoreCase);

            foreach (var candidate in intakeScan.Candidates)
            {
                if (candidate.Status is RomIntakeStatus.Unverified or RomIntakeStatus.Corrupt ||
                    string.IsNullOrWhiteSpace(candidate.PlatformSlug))
                {
                    result.UnverifiedCount++;
                    result.UnverifiedItems.Add(new SmartImportScanItem
                    {
                        FilePath = candidate.FilePath,
                        FileName = candidate.FileName,
                        Size = candidate.Size,
                        Status = SmartImportItemStatus.Unverified,
                        Crc32 = candidate.Crc32,
                        Sha1 = candidate.Sha1,
                        ChdSha1 = candidate.ChdSha1,
                        Reason = candidate.Reason
                    });
                    continue;
                }

                if (!groupsBySlug.TryGetValue(candidate.PlatformSlug, out var group))
                {
                    group = new SmartImportPlatformGroup
                    {
                        PlatformSlug = candidate.PlatformSlug,
                        PlatformName = candidate.PlatformName,
                        PlatformCatalogId = candidate.PlatformCatalogId,
                        ExistingPlatformId = candidate.ExistingPlatform?.Id
                    };
                    groupsBySlug[candidate.PlatformSlug] = group;
                }

                var isDuplicate = candidate.Status == RomIntakeStatus.Duplicate;
                var scanItem = new SmartImportScanItem
                {
                    FilePath = candidate.FilePath,
                    FileName = candidate.FileName,
                    Size = candidate.Size,
                    Status = isDuplicate ? SmartImportItemStatus.Duplicate : SmartImportItemStatus.Verified,
                    PlatformSlug = candidate.PlatformSlug,
                    PlatformName = candidate.PlatformName,
                    ExistingPlatformId = candidate.ExistingPlatform?.Id,
                    PlatformCatalogId = candidate.PlatformCatalogId,
                    GameName = candidate.GameName,
                    RegionFolder = candidate.RegionFolder,
                    Crc32 = candidate.Crc32,
                    Sha1 = candidate.Sha1,
                    ChdSha1 = candidate.ChdSha1,
                    Reason = candidate.Reason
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
                    group.VerifiedBytes += candidate.Size;
                    result.VerifiedCount++;
                }
            }

            result.Platforms = groupsBySlug.Values
                .OrderByDescending(g => g.VerifiedCount)
                .ThenBy(g => g.PlatformName, StringComparer.OrdinalIgnoreCase)
                .ToList();

            return result;
        }
    }
}
