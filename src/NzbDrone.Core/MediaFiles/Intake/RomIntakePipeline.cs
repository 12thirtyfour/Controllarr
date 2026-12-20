using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.RegularExpressions;
using NLog;
using NzbDrone.Common.Disk;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Bios;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.Dat;
using NzbDrone.Core.Download;
using NzbDrone.Core.Games;
using NzbDrone.Core.MediaFiles.Archive;
using NzbDrone.Core.MediaFiles.Disc;
using NzbDrone.Core.MediaFiles.GameImport;
using NzbDrone.Core.MediaFiles.LibraryImport;
using NzbDrone.Core.MetadataSource.Game;
using NzbDrone.Core.Organizer;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Platforms;
using NzbDrone.Core.Qualities;
using NzbDrone.Core.Queue;

namespace NzbDrone.Core.MediaFiles.Intake
{
    public class RomIntakePipeline : IRomIntakePipeline
    {
        private const int MaxNestedArchiveDepth = 5;

        private readonly IDiskProvider _diskProvider;
        private readonly IPlatformService _platformService;
        private readonly IGameService _gameService;
        private readonly IMediaFileService _mediaFileService;
        private readonly IDatCacheService _datCacheService;
        private readonly IImportApprovedGames _importApprovedGames;
        private readonly IBiosService _biosService;
        private readonly IDiscCompressionService _discCompressionService;
        private readonly IConfigService _configService;
        private readonly IImportActivityService _importActivityService;
        private readonly IFileHashCacheService _fileHashCacheService;
        private readonly IChdCacheService _chdCacheService;
        private readonly Logger _logger;

        public RomIntakePipeline(
            IDiskProvider diskProvider,
            IPlatformService platformService,
            IGameService gameService,
            IMediaFileService mediaFileService,
            IDatCacheService datCacheService,
            Logger logger,
            IImportApprovedGames importApprovedGames = null,
            IBiosService biosService = null,
            IDiscCompressionService discCompressionService = null,
            IConfigService configService = null,
            IImportActivityService importActivityService = null,
            IFileHashCacheService fileHashCacheService = null,
            IChdCacheService chdCacheService = null)
        {
            _diskProvider = diskProvider;
            _platformService = platformService;
            _gameService = gameService;
            _mediaFileService = mediaFileService;
            _datCacheService = datCacheService;
            _importApprovedGames = importApprovedGames;
            _biosService = biosService;
            _discCompressionService = discCompressionService;
            _configService = configService;
            _importActivityService = importActivityService;
            _fileHashCacheService = fileHashCacheService ?? FileHashCacheStore.DefaultInstance;
            _chdCacheService = chdCacheService ?? UnmanagedDiskScanner.DefaultChdCache;
            _logger = logger;
        }

        public RomIntakeCandidate IdentifyFile(string filePath, RomIntakeContext context = null)
        {
            context ??= new RomIntakeContext();
            var fileName = Path.GetFileName(filePath);
            var size = GetSafeFileSize(filePath);

            var candidate = new RomIntakeCandidate
            {
                FilePath = filePath,
                FileName = fileName,
                Size = size
            };

            if (string.IsNullOrWhiteSpace(filePath))
            {
                candidate.Status = RomIntakeStatus.Unverified;
                candidate.Reason = "Empty file path";
                return candidate;
            }

            if (IsBiosFile(fileName, filePath))
            {
                return BuildBiosCandidate(filePath, fileName, size, context);
            }

            var hashes = context.PrecomputedHashes != null && context.PrecomputedHashes.Count > 0
                ? new Dictionary<string, string>(context.PrecomputedHashes, StringComparer.OrdinalIgnoreCase)
                : UnmanagedDiskScanner.ComputeFileOrArchiveHashes(
                    filePath,
                    MediaFileExtensions.RomExtensions,
                    _datCacheService,
                    _logger,
                    _discCompressionService,
                    _fileHashCacheService,
                    _chdCacheService);

            PopulateHashFields(candidate, hashes);

            if (hashes.ContainsKey("CORRUPT_ARCHIVE"))
            {
                candidate.Status = RomIntakeStatus.Corrupt;
                candidate.Reason = "Corrupt or unreadable archive";
                return candidate;
            }

            if (context.CheckLibraryDuplicates)
            {
                candidate.DuplicateLibraryFile = FindMatchingLibraryFile(
                    filePath,
                    size,
                    hashes,
                    allowDiskBackfill: context.AllowBackfillLibraryHash,
                    context.LibraryFilesByPlatformCache);
            }

            var preferredSlug = context.PreferredPlatform != null
                ? PlatformCompatibilityValidator.NormalizePlatformSlug(context.PreferredPlatform.TitleSlug, context.PreferredPlatform.Title)
                : null;

            DatEntryWithPlatform match = null;
            if (_datCacheService != null && RomHashHelper.HasAnyComputedHash(hashes))
            {
                match = !string.IsNullOrWhiteSpace(candidate.ChdSha1)
                    ? _datCacheService.FindPlatformByChdSha1(candidate.ChdSha1, preferredSlug)
                    : _datCacheService.FindPlatformByHash(candidate.Crc32, candidate.Sha1, candidate.Md5, candidate.Sha256, preferredSlug);

                if (match?.DatEntry == null &&
                    !string.IsNullOrWhiteSpace(candidate.ChdSha1) &&
                    (!string.IsNullOrWhiteSpace(candidate.Crc32) || !string.IsNullOrWhiteSpace(candidate.Sha1)))
                {
                    match = _datCacheService.FindPlatformByHash(candidate.Crc32, candidate.Sha1, candidate.Md5, candidate.Sha256, preferredSlug);
                }

                if (match?.DatEntry == null &&
                    context.AllowDiscConversionVerification &&
                    _discCompressionService != null &&
                    IsConvertibleDiscExtension(Path.GetExtension(filePath)))
                {
                    using var discVerification = TryDecompressAndVerifyDisc(filePath, context.PreferredPlatform);
                    if (discVerification is { Success: true, DatMatch.DatEntry: not null })
                    {
                        match = discVerification.DatMatch;
                        hashes = discVerification.Hashes ?? hashes;
                        PopulateHashFields(candidate, hashes);
                        candidate.VerifiedViaDiscConversion = true;
                    }
                }
            }

            if (match?.DatEntry == null)
            {
                if (_datCacheService == null &&
                    context.TreatNullDatCacheAsVerified &&
                    RomHashHelper.HasAnyComputedHash(hashes) &&
                    context.PreferredPlatform != null)
                {
                    return FinalizeFallbackVerifiedCandidate(candidate, context.PreferredPlatform, context);
                }

                candidate.Status = candidate.DuplicateLibraryFile != null
                    ? RomIntakeStatus.Duplicate
                    : RomIntakeStatus.Unverified;
                candidate.Reason = candidate.DuplicateLibraryFile != null
                    ? "Matches existing library file hash"
                    : "No verified DAT hash match found";
                return candidate;
            }

            return FinalizeMatchedCandidate(candidate, match, hashes, context);
        }

        public RomIntakeScanResult ScanPath(string path, RomIntakeScanOptions options = null)
        {
            options ??= new RomIntakeScanOptions();
            var result = new RomIntakeScanResult { SourcePath = path };

            if (string.IsNullOrWhiteSpace(path))
            {
                return result;
            }

            var isFolder = _diskProvider != null && _diskProvider.FolderExists(path);
            var isFile = !isFolder && _diskProvider != null && _diskProvider.FileExists(path);

            if (!isFolder && !isFile)
            {
                return result;
            }

            var allFiles = isFolder
                ? (_diskProvider.GetFiles(path, true) ?? Array.Empty<string>()).ToList()
                : new List<string> { path };

            var sheetDirs = new HashSet<string>(
                allFiles
                    .Where(f => DiscSheetHelper.IsDiscSheetExtension(Path.GetExtension(f)))
                    .Select(f => Path.GetDirectoryName(f) ?? string.Empty),
                StringComparer.OrdinalIgnoreCase);

            var allFileSet = new HashSet<string>(allFiles, StringComparer.OrdinalIgnoreCase);
            var context = new RomIntakeContext
            {
                PreferredPlatform = options.PreferredPlatform,
                CheckLibraryDuplicates = true,
                AllowBackfillLibraryHash = false,
                AllowDiscConversionVerification = options.AllowDiscConversionVerification,
                TreatNullDatCacheAsVerified = options.TreatNullDatCacheAsVerified,
                PlatformsBySlugCache = BuildPlatformsBySlugCache()
            };

            foreach (var filePath in allFiles)
            {
                var fileName = Path.GetFileName(filePath);
                var ext = Path.GetExtension(fileName);
                if (string.IsNullOrWhiteSpace(fileName) ||
                    fileName.StartsWith("._", StringComparison.Ordinal) ||
                    ArchiveRepackService.IsJunkEntry(filePath, fileName) ||
                    ArchiveRepackService.IsNonRomArchiveJunkFile(filePath) ||
                    ArchiveIntakeExtractor.ShouldSkipExtractedExtension(ext, options.UserRejectedExtensions) ||
                    ArchiveIntakeExtractor.IsSecondaryMultiPartRar(filePath, allFileSet))
                {
                    continue;
                }

                var isBios = IsBiosFile(fileName, filePath);
                if (isBios)
                {
                    if (!options.IncludeBios)
                    {
                        continue;
                    }

                    result.TotalFilesScanned++;
                    result.Candidates.Add(BuildBiosCandidate(filePath, fileName, GetSafeFileSize(filePath), context));
                    continue;
                }

                if (DiscSheetHelper.IsCompanionTrackExtension(ext) &&
                    sheetDirs.Contains(Path.GetDirectoryName(filePath) ?? string.Empty))
                {
                    continue;
                }

                var isArchive = ArchiveRepackService.IsArchiveExtension(ext);
                if (!MediaFileExtensions.RomExtensions.Contains(ext) &&
                    !isArchive &&
                    !DiscSheetHelper.IsDiscSheetExtension(ext))
                {
                    continue;
                }

                if (isArchive &&
                    options.InspectArchivesInMemory &&
                    File.Exists(filePath) &&
                    !ArchiveRepackService.IsSplitChipRomZip(filePath, options.PreferredPlatform?.TitleSlug) &&
                    (ArchiveRepackService.IsMultiGameArchive(filePath, _biosService, options.PreferredPlatform?.TitleSlug) ||
                     ArchiveRepackService.HasNestedArchiveEntries(filePath)))
                {
                    var virtualCandidates = ScanArchiveEntriesInMemory(filePath, options, context);
                    if (virtualCandidates.Count > 0)
                    {
                        result.TotalFilesScanned += virtualCandidates.Count;
                        result.Candidates.AddRange(virtualCandidates);
                        continue;
                    }
                }

                result.TotalFilesScanned++;
                result.Candidates.Add(IdentifyFile(filePath, context));
            }

            return result;
        }

        public Platform IdentifyPlatformForPath(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || _datCacheService == null)
            {
                return null;
            }

            var isFolder = Directory.Exists(path);
            var isFile = !isFolder && File.Exists(path);
            if (!isFolder && !isFile)
            {
                return null;
            }

            var allPlatforms = _platformService?.GetAllSeries();
            if (allPlatforms == null || allPlatforms.Count == 0)
            {
                return null;
            }

            var allFiles = isFolder
                ? Directory.GetFiles(path, "*", SearchOption.AllDirectories)
                : new[] { path };

            var sheetDirs = new HashSet<string>(
                allFiles
                    .Where(f => DiscSheetHelper.IsDiscSheetExtension(Path.GetExtension(f)))
                    .Select(f => Path.GetDirectoryName(f) ?? string.Empty),
                StringComparer.OrdinalIgnoreCase);

            var context = new RomIntakeContext
            {
                CheckLibraryDuplicates = false,
                AllowBackfillLibraryHash = false,
                AllowDiscConversionVerification = false,
                PlatformsBySlugCache = BuildPlatformsBySlugCache(allPlatforms)
            };

            foreach (var filePath in allFiles)
            {
                var fileName = Path.GetFileName(filePath);
                var ext = Path.GetExtension(fileName);
                if (string.IsNullOrWhiteSpace(fileName) ||
                    fileName.StartsWith("._", StringComparison.Ordinal) ||
                    ArchiveRepackService.IsJunkEntry(filePath, fileName) ||
                    ArchiveRepackService.IsNonRomArchiveJunkFile(filePath) ||
                    IsBiosFile(fileName, filePath))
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

                var candidate = IdentifyFile(filePath, context);
                if (candidate.Status is RomIntakeStatus.Verified or RomIntakeStatus.Duplicate &&
                    candidate.ExistingPlatform != null)
                {
                    return candidate.ExistingPlatform;
                }
            }

            return null;
        }

        public DiscVerificationResult TryDecompressAndVerifyDisc(string filePath, Platform preferredPlatform = null)
        {
            if (_discCompressionService == null || string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
            {
                return null;
            }

            var ext = Path.GetExtension(filePath)?.ToLowerInvariant();
            if (!IsConvertibleDiscExtension(ext))
            {
                return null;
            }

            var tempDir = Path.Combine(Path.GetTempPath(), "controllarr-disc-verify-" + Guid.NewGuid().ToString("N"));
            var result = new DiscVerificationResult { TempDirectory = tempDir };

            try
            {
                Directory.CreateDirectory(tempDir);
                _importActivityService?.SetCurrentActivity($"Converting {Path.GetFileName(filePath)} for hash verification...");

                if (!_discCompressionService.DecompressDisc(
                        filePath,
                        tempDir,
                        out var primaryOutputPath,
                        Path.GetFileNameWithoutExtension(filePath),
                        preferredPlatform?.TitleSlug) ||
                    string.IsNullOrWhiteSpace(primaryOutputPath) ||
                    !File.Exists(primaryOutputPath))
                {
                    result.Dispose();
                    return null;
                }

                var hashes = UnmanagedDiskScanner.ComputeFileOrArchiveHashes(
                    primaryOutputPath,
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

                var preferredSlug = preferredPlatform != null
                    ? PlatformCompatibilityValidator.NormalizePlatformSlug(preferredPlatform.TitleSlug, preferredPlatform.Title)
                    : null;

                DatEntryWithPlatform datMatch = null;
                if (_datCacheService != null && RomHashHelper.HasAnyComputedHash(hashes))
                {
                    datMatch = !string.IsNullOrWhiteSpace(chdSha1)
                        ? _datCacheService.FindPlatformByChdSha1(chdSha1, preferredSlug)
                        : _datCacheService.FindPlatformByHash(crc32, sha1, md5, sha256, preferredSlug);
                }

                result.Success = true;
                result.PrimaryOutputPath = primaryOutputPath;
                result.Hashes = hashes;
                result.DatMatch = datMatch;
                return result;
            }
            catch (Exception ex)
            {
                _logger.Debug(ex, "Unable to convert and verify disc file '{0}'", filePath);
                result.Dispose();
                return null;
            }
        }

        public RomFile FindMatchingLibraryFile(
            string filePath,
            long fileSize,
            Dictionary<string, string> hashes,
            bool allowDiskBackfill = true,
            Dictionary<int, List<RomFile>> libraryFilesByPlatformCache = null)
        {
            if (_mediaFileService == null || hashes == null || hashes.Count == 0)
            {
                return null;
            }

            var allPlatforms = _platformService?.GetAllSeries();
            if (allPlatforms == null || allPlatforms.Count == 0)
            {
                return null;
            }

            var platformIds = allPlatforms.Select(s => s.Id).ToList();
            List<RomFile> libraryFiles;

            if (libraryFilesByPlatformCache != null && platformIds.All(libraryFilesByPlatformCache.ContainsKey))
            {
                libraryFiles = platformIds.SelectMany(id => libraryFilesByPlatformCache[id]).ToList();
            }
            else
            {
                libraryFiles = _mediaFileService.GetFilesBySeriesIds(platformIds) ?? new List<RomFile>();
                if (libraryFilesByPlatformCache != null)
                {
                    foreach (var id in platformIds)
                    {
                        libraryFilesByPlatformCache[id] = new List<RomFile>();
                    }

                    foreach (var f in libraryFiles)
                    {
                        if (!libraryFilesByPlatformCache.TryGetValue(f.PlatformId, out var list))
                        {
                            list = new List<RomFile>();
                            libraryFilesByPlatformCache[f.PlatformId] = list;
                        }

                        list.Add(f);
                    }
                }
            }

            if (libraryFiles.Count == 0)
            {
                return null;
            }

            var platformById = allPlatforms.ToDictionary(s => s.Id);
            hashes.TryGetValue("CRC32", out var crc32);
            hashes.TryGetValue("SHA-1", out var sha1);
            hashes.TryGetValue("MD5", out var md5);
            hashes.TryGetValue("SHA-256", out var sha256);
            hashes.TryGetValue("CHD-SHA1", out var chdSha1);

            foreach (var libraryFile in libraryFiles)
            {
                if (!string.IsNullOrWhiteSpace(libraryFile.ReleaseHash) &&
                    (string.Equals(libraryFile.ReleaseHash, crc32, StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(libraryFile.ReleaseHash, sha1, StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(libraryFile.ReleaseHash, md5, StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(libraryFile.ReleaseHash, sha256, StringComparison.OrdinalIgnoreCase)))
                {
                    return libraryFile;
                }

                if (!string.IsNullOrWhiteSpace(libraryFile.ChdHash) &&
                    !string.IsNullOrWhiteSpace(chdSha1) &&
                    string.Equals(libraryFile.ChdHash, chdSha1, StringComparison.OrdinalIgnoreCase))
                {
                    return libraryFile;
                }

                var hasComparableReleaseHash = !string.IsNullOrWhiteSpace(libraryFile.ReleaseHash) &&
                                               (!string.IsNullOrWhiteSpace(crc32) ||
                                                !string.IsNullOrWhiteSpace(sha1) ||
                                                !string.IsNullOrWhiteSpace(md5) ||
                                                !string.IsNullOrWhiteSpace(sha256));
                var hasComparableChdHash = !string.IsNullOrWhiteSpace(libraryFile.ChdHash) &&
                                           !string.IsNullOrWhiteSpace(chdSha1);

                if (hasComparableReleaseHash || hasComparableChdHash)
                {
                    continue;
                }

                if (!allowDiskBackfill || libraryFile.Size != fileSize)
                {
                    continue;
                }

                platformById.TryGetValue(libraryFile.PlatformId, out var platform);
                var candidatePath = !string.IsNullOrWhiteSpace(libraryFile.Path) && Path.IsPathRooted(libraryFile.Path)
                    ? libraryFile.Path
                    : (platform != null && !string.IsNullOrWhiteSpace(platform.Path) && !string.IsNullOrWhiteSpace(libraryFile.RelativePath)
                        ? Path.Combine(platform.Path, libraryFile.RelativePath)
                        : null);

                if (string.IsNullOrWhiteSpace(candidatePath) || !_diskProvider.FileExists(candidatePath))
                {
                    continue;
                }

                var candidateHashes = UnmanagedDiskScanner.ComputeFileOrArchiveHashes(
                    candidatePath,
                    MediaFileExtensions.RomExtensions,
                    _datCacheService,
                    _logger,
                    _discCompressionService,
                    _fileHashCacheService,
                    _chdCacheService);

                var updatedHash = false;
                if (string.IsNullOrWhiteSpace(libraryFile.ReleaseHash))
                {
                    if (candidateHashes.TryGetValue("SHA-1", out var candidateSha1) && !string.IsNullOrWhiteSpace(candidateSha1))
                    {
                        libraryFile.ReleaseHash = candidateSha1;
                        updatedHash = true;
                    }
                    else if (candidateHashes.TryGetValue("CRC32", out var candidateCrc32) && !string.IsNullOrWhiteSpace(candidateCrc32))
                    {
                        libraryFile.ReleaseHash = candidateCrc32;
                        updatedHash = true;
                    }
                }

                if (string.IsNullOrWhiteSpace(libraryFile.ChdHash))
                {
                    if (candidateHashes.TryGetValue("CHD-SHA1", out var candidateChdSha1) && !string.IsNullOrWhiteSpace(candidateChdSha1))
                    {
                        libraryFile.ChdHash = candidateChdSha1;
                        updatedHash = true;
                    }
                    else if (candidateHashes.TryGetValue("CHD-RAW-SHA1", out var candidateChdRawSha1) && !string.IsNullOrWhiteSpace(candidateChdRawSha1))
                    {
                        libraryFile.ChdHash = candidateChdRawSha1;
                        updatedHash = true;
                    }
                }

                if (updatedHash)
                {
                    try
                    {
                        _mediaFileService.Update(libraryFile);
                    }
                    catch (Exception ex)
                    {
                        _logger.Debug(ex, "Failed to backfill hash metadata for library file {0}", libraryFile);
                    }
                }

                if (RomHashHelper.HashesOverlap(hashes, candidateHashes))
                {
                    return libraryFile;
                }
            }

            return null;
        }

        public RomIntakeCommitResult CommitLibraryCandidate(
            RomIntakeCandidate candidate,
            Platform targetPlatform,
            RomIntakeCommitMode mode,
            DownloadClientItem downloadClientItem = null)
        {
            var result = new RomIntakeCommitResult();
            if (candidate == null || targetPlatform == null || string.IsNullOrWhiteSpace(targetPlatform.Path))
            {
                result.Failed = true;
                result.Error = "Missing candidate or target platform path";
                return result;
            }

            string tempExtractDir = null;
            try
            {
                var effectivePath = candidate.FilePath;
                if (!string.IsNullOrWhiteSpace(candidate.SourceArchivePath) &&
                    !string.IsNullOrWhiteSpace(candidate.ArchiveEntryPath))
                {
                    tempExtractDir = Path.Combine(Path.GetTempPath(), "ControllarrIntake", Guid.NewGuid().ToString("N"));
                    effectivePath = ArchiveIntakeExtractor.ExtractSingleArchiveEntry(
                        candidate.SourceArchivePath,
                        candidate.ArchiveEntryPath,
                        tempExtractDir,
                        out _);

                    if (string.IsNullOrWhiteSpace(effectivePath) || !File.Exists(effectivePath))
                    {
                        result.Failed = true;
                        result.Error = $"Unable to extract entry '{candidate.ArchiveEntryPath}' from '{candidate.SourceArchivePath}'";
                        return result;
                    }

                    var extractedExt = Path.GetExtension(effectivePath);
                    if (ArchiveRepackService.IsArchiveExtension(extractedExt) &&
                        !ArchiveRepackService.IsSplitChipRomZip(effectivePath, targetPlatform.TitleSlug) &&
                        RomFileMovingService.ShouldUnwrapArchiveBeforeMove(
                            effectivePath,
                            extractedExt,
                            RomFileMovingService.IsPlatformCompressionEnabled(targetPlatform),
                            targetPlatform))
                    {
                        var unwrapDir = Path.Combine(tempExtractDir, "nested");
                        if (ArchiveRepackService.TryUnwrapGameFromArchive(effectivePath, unwrapDir, out var unwrappedPath, out _))
                        {
                            effectivePath = unwrappedPath;
                        }
                    }
                }

                if (candidate.Status == RomIntakeStatus.Bios)
                {
                    return CommitBiosCandidate(effectivePath, candidate.FileName, targetPlatform, mode);
                }

                var effectiveMode = tempExtractDir != null && mode == RomIntakeCommitMode.Move
                    ? RomIntakeCommitMode.Copy
                    : mode;

                if (mode == RomIntakeCommitMode.AdoptInPlace &&
                    !string.IsNullOrWhiteSpace(effectivePath) &&
                    targetPlatform.Path.IsParentPath(effectivePath))
                {
                    if (candidate.MatchedGame != null && _importApprovedGames != null)
                    {
                        var adoptDecision = new ImportDecision(BuildLocalGameForCandidate(candidate, effectivePath, targetPlatform, existingFile: true));
                        var adoptResults = _importApprovedGames.Import(new List<ImportDecision> { adoptDecision }, false, downloadClientItem, ImportMode.Auto);
                        result.ImportResults = adoptResults ?? new List<ImportResult>();
                        if (result.ImportResults.Any(r => r.Result == ImportResultType.Imported))
                        {
                            result.Imported = true;
                            result.UsedDirectImportApproved = true;
                            result.DestinationPath = effectivePath;
                            return result;
                        }
                    }

                    result.Imported = true;
                    result.NeedsPlatformRefresh = true;
                    result.DestinationPath = effectivePath;
                    return result;
                }

                var importMode = effectiveMode == RomIntakeCommitMode.Copy ? ImportMode.Copy : ImportMode.Move;

                if (candidate.MatchedGame != null && _importApprovedGames != null && tempExtractDir == null)
                {
                    var localGame = BuildLocalGameForCandidate(candidate, effectivePath, targetPlatform, existingFile: false);
                    var importResults = _importApprovedGames.Import(
                        new List<ImportDecision> { new ImportDecision(localGame) },
                        true,
                        downloadClientItem,
                        importMode);

                    result.ImportResults = importResults ?? new List<ImportResult>();
                    var importedItem = result.ImportResults.FirstOrDefault(r => r.Result == ImportResultType.Imported);
                    if (importedItem != null)
                    {
                        result.Imported = true;
                        result.UsedDirectImportApproved = true;
                        result.DestinationPath = importedItem.EpisodeFile != null && !string.IsNullOrWhiteSpace(importedItem.EpisodeFile.RelativePath)
                            ? Path.Combine(targetPlatform.Path, importedItem.EpisodeFile.RelativePath)
                            : targetPlatform.Path;
                        return result;
                    }

                    if (result.ImportResults.Any(r =>
                        r.ImportDecision?.Rejections?.Any(rej =>
                            rej.Reason is ImportRejectionReason.DuplicateLibraryHash or ImportRejectionReason.GameAlreadyImported) == true))
                    {
                        result.SkippedDuplicate = true;
                        return result;
                    }
                }

                if (candidate.MatchedGame != null && _importApprovedGames != null && tempExtractDir != null)
                {
                    var localGame = BuildLocalGameForCandidate(candidate, effectivePath, targetPlatform, existingFile: false);
                    var importResults = _importApprovedGames.Import(
                        new List<ImportDecision> { new ImportDecision(localGame) },
                        true,
                        downloadClientItem,
                        ImportMode.Move);

                    result.ImportResults = importResults ?? new List<ImportResult>();
                    var importedItem = result.ImportResults.FirstOrDefault(r => r.Result == ImportResultType.Imported);
                    if (importedItem != null)
                    {
                        result.Imported = true;
                        result.UsedDirectImportApproved = true;
                        result.DestinationPath = importedItem.EpisodeFile != null && !string.IsNullOrWhiteSpace(importedItem.EpisodeFile.RelativePath)
                            ? Path.Combine(targetPlatform.Path, importedItem.EpisodeFile.RelativePath)
                            : targetPlatform.Path;
                        return result;
                    }
                }

                var regionDir = Path.Combine(targetPlatform.Path, candidate.RegionFolder ?? "Other Regions");
                var effectiveFileName = Path.GetFileName(effectivePath);
                var isDisc = FileNameBuilder.IsDiscBasedGame(targetPlatform, MediaFileExtensions.GetRomExtension(effectivePath), candidate.GameName);
                var targetDir = isDisc
                    ? Path.Combine(regionDir, FileNameBuilder.CleanFolderName(Path.GetFileNameWithoutExtension(effectiveFileName)))
                    : regionDir;

                if (!_diskProvider.FolderExists(targetDir))
                {
                    _diskProvider.CreateFolder(targetDir);
                }

                var destPath = Path.Combine(targetDir, effectiveFileName);
                if (effectivePath.PathEquals(destPath))
                {
                    result.Imported = true;
                    result.NeedsPlatformRefresh = true;
                    result.DestinationPath = destPath;
                    return result;
                }

                if (_diskProvider.FileExists(destPath))
                {
                    result.SkippedDuplicate = true;
                    result.DestinationPath = destPath;
                    return result;
                }

                TransferItemWithCompanions(effectivePath, destPath, effectiveMode);

                result.Imported = true;
                result.NeedsPlatformRefresh = true;
                result.DestinationPath = destPath;
                return result;
            }
            catch (Exception ex)
            {
                _logger.Warn(ex, "Unified ROM intake commit failed for '{0}'", candidate.FilePath);
                result.Failed = true;
                result.Error = ex.Message;
                return result;
            }
            finally
            {
                if (tempExtractDir != null && Directory.Exists(tempExtractDir))
                {
                    try
                    {
                        Directory.Delete(tempExtractDir, true);
                    }
                    catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException)
                    {
                        _logger.Trace(ex, "Unable to clean up intake temp directory '{0}'", tempExtractDir);
                    }
                }
            }
        }

        public void ImportIncomingToPlatform(Platform targetPlatform, string incomingSourcePath, HashSet<int> routedPlatformIds = null)
        {
            if (_diskProvider == null || targetPlatform == null || string.IsNullOrWhiteSpace(targetPlatform.Path))
            {
                return;
            }

            try
            {
                var platformHashesCache = new Dictionary<int, HashSet<string>>();
                var candidateArchive = ArchiveIntakeExtractor.ResolveCandidateArchivePath(_diskProvider, incomingSourcePath);
                if (string.IsNullOrWhiteSpace(candidateArchive))
                {
                    candidateArchive = ArchiveIntakeExtractor.ResolveCandidateArchivePath(_diskProvider, targetPlatform.Path);
                }

                if (!string.IsNullOrWhiteSpace(candidateArchive) && _diskProvider.FileExists(candidateArchive))
                {
                    ExtractArchiveIntoPlatformDirectory(candidateArchive, targetPlatform.Path, targetPlatform, platformHashesCache);
                }
                else if (!string.IsNullOrWhiteSpace(incomingSourcePath) &&
                         _diskProvider.FolderExists(incomingSourcePath) &&
                         !incomingSourcePath.PathEquals(targetPlatform.Path))
                {
                    CopyFolderContentToPlatform(incomingSourcePath, targetPlatform.Path, targetPlatform, routedPlatformIds, platformHashesCache);
                }

                if (_diskProvider.FolderExists(targetPlatform.Path))
                {
                    var directFiles = _diskProvider.GetFiles(targetPlatform.Path, false);
                    OrganizeRomFilesIntoRegions(directFiles, targetPlatform.Path, targetPlatform, routedPlatformIds, platformHashesCache);
                }
            }
            catch (Exception ex)
            {
                _logger.Warn(ex, "Unable to import incoming files for {0} from {1}", targetPlatform.Title, incomingSourcePath);
            }
        }

        private List<RomIntakeCandidate> ScanArchiveEntriesInMemory(
            string archivePath,
            RomIntakeScanOptions options,
            RomIntakeContext context)
        {
            var candidates = new List<RomIntakeCandidate>();
            try
            {
                var validExtensions = MediaFileExtensions.RomExtensions;
                ArchiveRepackService.ForEachArchiveEntry(archivePath, (rawKey, openStream) =>
                {
                    var entryKey = ArchiveRepackService.NormalizeArchiveEntryPath(rawKey);
                    var entryName = Path.GetFileName(entryKey);
                    var entryExt = Path.GetExtension(entryName);

                    if (string.IsNullOrWhiteSpace(entryName) ||
                        entryName.StartsWith("._", StringComparison.Ordinal) ||
                        ArchiveRepackService.IsJunkEntry(entryKey, entryName) ||
                        ArchiveRepackService.IsNonRomArchiveJunkFile(entryKey) ||
                        ArchiveIntakeExtractor.ShouldSkipExtractedExtension(entryExt, options.UserRejectedExtensions) ||
                        DiscSheetHelper.IsCompanionTrackExtension(entryExt))
                    {
                        return;
                    }

                    if (IsBiosFile(entryName, entryKey))
                    {
                        if (options.IncludeBios)
                        {
                            var biosCandidate = BuildBiosCandidate($"{archivePath}#{entryKey}", entryName, 0, context);
                            biosCandidate.SourceArchivePath = archivePath;
                            biosCandidate.ArchiveEntryPath = entryKey;
                            candidates.Add(biosCandidate);
                        }

                        return;
                    }

                    if (!validExtensions.Contains(entryExt) &&
                        !DiscSheetHelper.IsDiscSheetExtension(entryExt) &&
                        !entryExt.Equals(".zip", StringComparison.OrdinalIgnoreCase))
                    {
                        return;
                    }

                    var hashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    long entrySize = 0;

                    using (var stream = openStream())
                    {
                        if (entryExt.Equals(".zip", StringComparison.OrdinalIgnoreCase))
                        {
                            using var memStream = new MemoryStream();
                            stream.CopyTo(memStream);
                            entrySize = memStream.Length;
                            memStream.Position = 0;
                            try
                            {
                                using var innerZip = new ZipArchive(memStream, ZipArchiveMode.Read);
                                var innerEntry = innerZip.Entries.FirstOrDefault(e =>
                                    !e.FullName.EndsWith("/") &&
                                    !e.FullName.EndsWith("\\") &&
                                    !ArchiveRepackService.IsJunkEntry(e.FullName, e.Name) &&
                                    validExtensions.Contains(Path.GetExtension(e.Name)));

                                if (innerEntry == null)
                                {
                                    return;
                                }

                                entrySize = innerEntry.Length;
                                using var innerStream = innerEntry.Open();
                                RomStreamHasher.ComputeStreamHashes(innerStream, hashes, computeCrc32: true, computeSha256: true);
                            }
                            catch (Exception ex)
                            {
                                _logger.Trace(ex, "Unable to inspect nested zip entry '{0}' inside '{1}'", entryKey, archivePath);
                                hashes["CORRUPT_ARCHIVE"] = "true";
                            }
                        }
                        else
                        {
                            RomStreamHasher.ComputeStreamHashes(stream, hashes, computeCrc32: true, computeSha256: true);
                            if (stream.CanSeek)
                            {
                                entrySize = stream.Length;
                            }
                        }
                    }

                    var entryContext = new RomIntakeContext
                    {
                        PreferredPlatform = context.PreferredPlatform,
                        PrecomputedHashes = hashes,
                        CheckLibraryDuplicates = false,
                        AllowBackfillLibraryHash = false,
                        AllowDiscConversionVerification = false,
                        TreatNullDatCacheAsVerified = context.TreatNullDatCacheAsVerified,
                        SeenBatchHashesBySlug = context.SeenBatchHashesBySlug,
                        ExistingHashesByPlatform = context.ExistingHashesByPlatform,
                        LibraryFilesByPlatformCache = context.LibraryFilesByPlatformCache,
                        PlatformsBySlugCache = context.PlatformsBySlugCache,
                        GamesByPlatformCache = context.GamesByPlatformCache
                    };

                    var candidate = IdentifyFile(entryKey, entryContext);
                    candidate.FilePath = $"{archivePath}#{entryKey}";
                    candidate.SourceArchivePath = archivePath;
                    candidate.ArchiveEntryPath = entryKey;
                    candidate.FileName = entryName;
                    candidate.Size = entrySize;
                    candidates.Add(candidate);
                });
            }
            catch (Exception ex)
            {
                _logger.Debug(ex, "Failed to inspect archive '{0}' in memory; falling back to single-file identification", archivePath);
                return new List<RomIntakeCandidate>();
            }

            return candidates;
        }

        private RomIntakeCandidate BuildBiosCandidate(string filePath, string fileName, long size, RomIntakeContext context)
        {
            BiosFile biosFile = null;
            if (_biosService != null)
            {
                _biosService.TryGetBiosFile(fileName, out biosFile);
            }

            var platformsBySlug = context.PlatformsBySlugCache ?? BuildPlatformsBySlugCache();
            Platform matchedPlatform = null;

            if (biosFile != null && !string.IsNullOrWhiteSpace(biosFile.GamePlatform))
            {
                var normalizedSlug = PlatformCompatibilityValidator.NormalizePlatformSlug(biosFile.GamePlatform, biosFile.GamePlatform);
                platformsBySlug.TryGetValue(normalizedSlug, out matchedPlatform);
            }

            matchedPlatform ??= context.PreferredPlatform;

            var slug = matchedPlatform?.TitleSlug ?? biosFile?.GamePlatform;
            var name = matchedPlatform?.Title ?? slug ?? "BIOS";
            var catalogId = matchedPlatform?.CatalogId ?? 0;

            if (!string.IsNullOrWhiteSpace(slug) &&
                GameCatalogProxy.TryResolveBuiltInPlatform(0, slug, null, out var builtIn))
            {
                name = matchedPlatform?.Title ?? builtIn.Name;
                catalogId = builtIn.CatalogId;
                slug = builtIn.Slug;
            }

            return new RomIntakeCandidate
            {
                FilePath = filePath,
                FileName = fileName,
                Size = size,
                Status = RomIntakeStatus.Bios,
                PlatformSlug = slug,
                PlatformName = name,
                PlatformCatalogId = catalogId,
                ExistingPlatform = matchedPlatform,
                RegionFolder = "BIOS",
                GameName = biosFile?.Description ?? fileName,
                Reason = "Verified BIOS file"
            };
        }

        private RomIntakeCandidate FinalizeFallbackVerifiedCandidate(
            RomIntakeCandidate candidate,
            Platform preferredPlatform,
            RomIntakeContext context)
        {
            var slug = preferredPlatform.TitleSlug ?? PlatformCompatibilityValidator.NormalizePlatformSlug(preferredPlatform.TitleSlug, preferredPlatform.Title);
            var existingHashes = RomHashHelper.GetExistingPlatformHashes(_mediaFileService, preferredPlatform.Id, context.ExistingHashesByPlatform);
            var isDuplicate = RomHashHelper.MatchesHashSet(candidate.Hashes, existingHashes);

            if (!isDuplicate)
            {
                if (!context.SeenBatchHashesBySlug.TryGetValue(slug ?? string.Empty, out var batchSet))
                {
                    batchSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    context.SeenBatchHashesBySlug[slug ?? string.Empty] = batchSet;
                }

                if (RomHashHelper.MatchesHashSet(candidate.Hashes, batchSet))
                {
                    isDuplicate = true;
                }
                else
                {
                    RomHashHelper.AddHashesToSet(candidate.Hashes, batchSet);
                }
            }

            candidate.PlatformSlug = slug;
            candidate.PlatformName = preferredPlatform.Title ?? slug;
            candidate.PlatformCatalogId = preferredPlatform.CatalogId;
            candidate.ExistingPlatform = preferredPlatform;
            candidate.GameName = Path.GetFileNameWithoutExtension(candidate.FileName);
            candidate.RegionFolder = GameCatalogProxy.ResolveCanonicalRegionFolderForRom(candidate.FilePath, candidate.FileName);
            candidate.Status = isDuplicate ? RomIntakeStatus.Duplicate : RomIntakeStatus.Verified;
            candidate.Reason = isDuplicate ? "Duplicate of existing or batch ROM" : "Hash computed (DAT cache unavailable)";
            return candidate;
        }

        private RomIntakeCandidate FinalizeMatchedCandidate(
            RomIntakeCandidate candidate,
            DatEntryWithPlatform match,
            Dictionary<string, string> hashes,
            RomIntakeContext context)
        {
            var rawSlug = match.PlatformSlug ?? match.DatFile?.Name;
            var normalizedSlug = PlatformCompatibilityValidator.NormalizePlatformSlug(rawSlug, match.DatFile?.Name);
            var slug = !string.IsNullOrWhiteSpace(normalizedSlug) ? normalizedSlug : rawSlug;

            var platformsBySlug = context.PlatformsBySlugCache ?? BuildPlatformsBySlugCache();
            context.PlatformsBySlugCache = platformsBySlug;

            Platform existingPlatform = null;
            if (!string.IsNullOrWhiteSpace(rawSlug))
            {
                platformsBySlug.TryGetValue(rawSlug, out existingPlatform);
            }

            if (existingPlatform == null && !string.IsNullOrWhiteSpace(slug))
            {
                platformsBySlug.TryGetValue(slug, out existingPlatform);
            }

            var platformName = existingPlatform?.Title ?? match.DatFile?.Name ?? slug;
            var platformCatalogId = existingPlatform?.CatalogId ?? 0;

            if (GameCatalogProxy.TryResolveBuiltInPlatform(0, slug, null, out var builtIn))
            {
                platformName = existingPlatform?.Title ?? builtIn.Name;
                platformCatalogId = builtIn.CatalogId;
                slug = builtIn.Slug;
                existingPlatform ??= platformsBySlug.TryGetValue(slug, out var byBuiltInSlug) ? byBuiltInSlug : null;
            }

            Game matchedGame = null;
            if (existingPlatform != null && _gameService != null)
            {
                if (!context.GamesByPlatformCache.TryGetValue(existingPlatform.Id, out var games))
                {
                    games = _gameService.GetEpisodeBySeries(existingPlatform.Id) ?? new List<Game>();
                    context.GamesByPlatformCache[existingPlatform.Id] = games;
                }

                var normalizedTargetName = CleanTitleForMatch(match.DatEntry.GameName ?? match.DatEntry.RomName);
                if (!string.IsNullOrWhiteSpace(normalizedTargetName))
                {
                    matchedGame = games.FirstOrDefault(g =>
                        string.Equals(CleanTitleForMatch(g.Title), normalizedTargetName, StringComparison.OrdinalIgnoreCase));
                }
            }

            var isDuplicate = candidate.DuplicateLibraryFile != null || (matchedGame != null && matchedGame.HasFile);
            if (!isDuplicate && existingPlatform != null)
            {
                var libHashes = RomHashHelper.GetExistingPlatformHashes(_mediaFileService, existingPlatform.Id, context.ExistingHashesByPlatform);
                isDuplicate = RomHashHelper.MatchesHashSet(hashes, libHashes);
            }

            if (!isDuplicate)
            {
                if (!context.SeenBatchHashesBySlug.TryGetValue(slug ?? string.Empty, out var batchSet))
                {
                    batchSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    context.SeenBatchHashesBySlug[slug ?? string.Empty] = batchSet;
                }

                if (RomHashHelper.MatchesHashSet(hashes, batchSet))
                {
                    isDuplicate = true;
                }
                else
                {
                    RomHashHelper.AddHashesToSet(hashes, batchSet);
                }
            }

            candidate.DatEntry = match.DatEntry;
            candidate.DatFileName = match.DatFile?.Name;
            candidate.PlatformSlug = slug;
            candidate.PlatformName = platformName;
            candidate.PlatformCatalogId = platformCatalogId;
            candidate.ExistingPlatform = existingPlatform;
            candidate.MatchedGame = matchedGame;
            candidate.GameName = match.DatEntry.GameName ?? Path.GetFileNameWithoutExtension(candidate.FileName);
            candidate.RegionFolder = GameCatalogProxy.ResolveCanonicalRegionFolderForRom(
                candidate.FilePath,
                match.DatEntry.RomName ?? match.DatEntry.GameName ?? candidate.FileName);
            candidate.Status = isDuplicate ? RomIntakeStatus.Duplicate : RomIntakeStatus.Verified;
            candidate.Reason = isDuplicate ? "Duplicate of existing or batch ROM" : "Verified DAT match";

            return candidate;
        }

        private RomIntakeCommitResult CommitBiosCandidate(
            string sourcePath,
            string fileName,
            Platform targetPlatform,
            RomIntakeCommitMode mode)
        {
            var result = new RomIntakeCommitResult();
            var move = mode == RomIntakeCommitMode.Move;

            if (_biosService != null && _biosService.ProcessCandidateBiosFile(sourcePath, targetPlatform, move: move))
            {
                result.Imported = true;
                result.DestinationPath = Path.Combine(targetPlatform.Path, "BIOS", fileName);
                return result;
            }

            var biosDir = Path.Combine(targetPlatform.Path, "BIOS");
            if (!_diskProvider.FolderExists(biosDir))
            {
                _diskProvider.CreateFolder(biosDir);
            }

            var destPath = Path.Combine(biosDir, fileName);
            if (!sourcePath.PathEquals(destPath))
            {
                if (mode == RomIntakeCommitMode.Copy)
                {
                    _diskProvider.CopyFile(sourcePath, destPath, true);
                }
                else
                {
                    _diskProvider.MoveFile(sourcePath, destPath, true);
                }
            }

            result.Imported = true;
            result.DestinationPath = destPath;
            return result;
        }

        private static LocalGame BuildLocalGameForCandidate(
            RomIntakeCandidate candidate,
            string effectivePath,
            Platform targetPlatform,
            bool existingFile)
        {
            var size = DiscSheetHelper.IsDiscSheetExtension(Path.GetExtension(effectivePath)) && File.Exists(effectivePath)
                ? DiscSheetHelper.GetEffectiveFileSize(effectivePath)
                : (File.Exists(effectivePath) ? new FileInfo(effectivePath).Length : candidate.Size);

            return new LocalGame
            {
                Path = effectivePath,
                Size = size,
                Series = targetPlatform,
                Episodes = new List<Game> { candidate.MatchedGame },
                FileEpisodeInfo = Parser.Parser.ParsePath(effectivePath),
                RomHashes = candidate.Hashes ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase),
                ReleaseHash = !string.IsNullOrWhiteSpace(candidate.Sha1) ? candidate.Sha1 : candidate.Crc32,
                ChdHash = candidate.ChdSha1,
                RomHashVerified = true,
                Quality = new QualityModel(Quality.VerifiedGoodDump),
                ExistingFile = existingFile
            };
        }

        private void TransferItemWithCompanions(string sourcePath, string destPath, RomIntakeCommitMode mode)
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

                if (mode == RomIntakeCommitMode.Copy)
                {
                    _diskProvider.CopyFile(src, dst, false);
                }
                else
                {
                    _diskProvider.MoveFile(src, dst, false);
                }
            }
        }

        private void ExtractArchiveIntoPlatformDirectory(
            string archivePath,
            string destinationDirectory,
            Platform platform,
            Dictionary<int, HashSet<string>> platformHashesCache)
        {
            if (!_diskProvider.FolderExists(destinationDirectory))
            {
                _diskProvider.CreateFolder(destinationDirectory);
            }

            var archiveExt = Path.GetExtension(archivePath);
            if (!ArchiveRepackService.IsArchiveExtension(archiveExt))
            {
                _logger.Warn("Skipping unsupported archive format '{0}' for platform '{1}'", archivePath, platform?.Title);
                return;
            }

            var archiveFileName = Path.GetFileName(archivePath);
            var stopwatch = Stopwatch.StartNew();
            var extractedCount = 0;
            var lastProgressLogMs = 0L;

            _logger.Info("Extracting archive '{0}' into platform directory '{1}'...", archiveFileName, destinationDirectory);

            try
            {
                var validExtensions = MediaFileExtensions.RomExtensions;
                var nestedArchiveQueue = new Queue<(string ArchivePath, string OuterEntryPath, int Depth)>();
                var savedThisRun = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var shouldCompress = RomFileMovingService.IsPlatformCompressionEnabled(platform);

                void ProcessExtractedEntry(string entryFullName, Func<Stream> openEntryStream, string sourceVirtualPrefix, int currentDepth, string multiTrackGameDir)
                {
                    var normalizedFullName = ArchiveRepackService.NormalizeArchiveEntryPath(entryFullName);
                    var entryFileName = Path.GetFileName(normalizedFullName);
                    if (string.IsNullOrWhiteSpace(entryFileName) ||
                        ArchiveRepackService.IsJunkEntry(normalizedFullName, entryFileName) ||
                        ArchiveRepackService.IsNonRomArchiveJunkFile(normalizedFullName))
                    {
                        return;
                    }

                    var ext = Path.GetExtension(entryFileName);
                    var isArchive = ArchiveRepackService.IsArchiveExtension(ext);
                    var isValidRomOrTrack = validExtensions.Contains(ext) || DiscSheetHelper.IsCompanionTrackExtension(ext);
                    if (!isArchive && !isValidRomOrTrack)
                    {
                        return;
                    }

                    var virtualPath = string.IsNullOrWhiteSpace(sourceVirtualPrefix)
                        ? normalizedFullName
                        : sourceVirtualPrefix + "/" + normalizedFullName;

                    var regionFolder = GameCatalogProxy.ResolveCanonicalRegionFolderForRom(virtualPath, entryFileName);
                    var targetRegionDir = !string.IsNullOrWhiteSpace(multiTrackGameDir) && !regionFolder.Equals("BIOS", StringComparison.OrdinalIgnoreCase) && !isArchive
                        ? multiTrackGameDir
                        : Path.Combine(destinationDirectory, regionFolder);

                    if (!_diskProvider.FolderExists(targetRegionDir))
                    {
                        _diskProvider.CreateFolder(targetRegionDir);
                    }

                    var destFile = Path.Combine(targetRegionDir, entryFileName);
                    if (isArchive && (_diskProvider.FileExists(destFile) && !savedThisRun.Contains(destFile)))
                    {
                        destFile = Path.Combine(targetRegionDir, Guid.NewGuid().ToString("N")[..8] + "_" + entryFileName);
                    }

                    var wroteFile = false;
                    if (!_diskProvider.FileExists(destFile) || savedThisRun.Contains(destFile))
                    {
                        using var stream = openEntryStream();
                        _diskProvider.SaveStream(stream, destFile);
                        savedThisRun.Add(destFile);
                        wroteFile = true;
                    }

                    if (isArchive)
                    {
                        if (currentDepth < MaxNestedArchiveDepth)
                        {
                            nestedArchiveQueue.Enqueue((destFile, virtualPath, currentDepth + 1));
                        }

                        return;
                    }

                    if (string.IsNullOrWhiteSpace(multiTrackGameDir) &&
                        !regionFolder.Equals("BIOS", StringComparison.OrdinalIgnoreCase) &&
                        File.Exists(destFile))
                    {
                        var context = new RomIntakeContext
                        {
                            PreferredPlatform = platform,
                            CheckLibraryDuplicates = false,
                            AllowBackfillLibraryHash = false,
                            AllowDiscConversionVerification = false,
                            TreatNullDatCacheAsVerified = true,
                            ExistingHashesByPlatform = platformHashesCache
                        };

                        var candidate = IdentifyFile(destFile, context);
                        if (candidate.Status is RomIntakeStatus.Unverified or RomIntakeStatus.Corrupt)
                        {
                            _logger.Warn("Skipping extracted ROM '{0}' with no verified DAT hash", entryFileName);
                            if (wroteFile && _diskProvider.FileExists(destFile))
                            {
                                _diskProvider.DeleteFile(destFile);
                            }

                            return;
                        }

                        var targetHashes = RomHashHelper.GetExistingPlatformHashes(_mediaFileService, platform?.Id ?? 0, platformHashesCache);
                        if (RomHashHelper.MatchesHashSet(candidate.Hashes, targetHashes))
                        {
                            _logger.Debug("Skipping extracted duplicate ROM '{0}'; hash already exists in {1}", entryFileName, platform?.Title ?? "library");
                            if (wroteFile && _diskProvider.FileExists(destFile))
                            {
                                _diskProvider.DeleteFile(destFile);
                            }

                            return;
                        }

                        RomHashHelper.AddHashesToSet(candidate.Hashes, targetHashes);
                    }

                    if (shouldCompress &&
                        string.IsNullOrWhiteSpace(multiTrackGameDir) &&
                        !regionFolder.Equals("BIOS", StringComparison.OrdinalIgnoreCase) &&
                        RomFileMovingService.IsZipCompressibleRom(ext, platform, destFile))
                    {
                        ArchiveRepackService.TryCompressFileToZipInPlace(destFile, out _, _logger);
                    }

                    extractedCount++;
                    var elapsedMs = stopwatch.ElapsedMilliseconds;
                    if (extractedCount % 100 == 0 || elapsedMs - lastProgressLogMs >= 30000)
                    {
                        lastProgressLogMs = elapsedMs;
                        _logger.Info("Extracting '{0}': {1} ROM file(s) extracted so far ({2:F1}s elapsed)...", archiveFileName, extractedCount, stopwatch.Elapsed.TotalSeconds);
                    }
                }

                ArchiveRepackService.ForEachArchiveEntry(archivePath, (rawKey, openStream) =>
                    ProcessExtractedEntry(rawKey, openStream, null, 0, null));

                while (nestedArchiveQueue.Count > 0)
                {
                    var (innerArchivePath, outerEntryFullName, depth) = nestedArchiveQueue.Dequeue();
                    if (!_diskProvider.FileExists(innerArchivePath))
                    {
                        continue;
                    }

                    try
                    {
                        var innerEntryPaths = ArchiveRepackService.ListArchiveEntryPaths(innerArchivePath);
                        var validEntries = innerEntryPaths
                            .Select(ArchiveRepackService.NormalizeArchiveEntryPath)
                            .Where(p =>
                            {
                                var name = Path.GetFileName(p);
                                var ext = Path.GetExtension(name);
                                return !ArchiveRepackService.IsJunkEntry(p, name) &&
                                       !ArchiveRepackService.IsNonRomArchiveJunkFile(p) &&
                                       (ArchiveRepackService.IsArchiveExtension(ext) ||
                                        validExtensions.Contains(ext) ||
                                        DiscSheetHelper.IsCompanionTrackExtension(ext));
                            })
                            .ToList();

                        if (validEntries.Count == 0)
                        {
                            continue;
                        }

                        var innerExtOfArchive = Path.GetExtension(innerArchivePath);
                        var hasNestedArchives = validEntries.Any(p => ArchiveRepackService.IsArchiveExtension(Path.GetExtension(p)));
                        var hasCueSheet = validEntries.Any(p => DiscSheetHelper.IsDiscSheetExtension(Path.GetExtension(p)));
                        var singleEntryPath = !hasNestedArchives && !hasCueSheet && validEntries.Count == 1 ? validEntries[0] : null;
                        var singleEntryName = singleEntryPath != null ? Path.GetFileName(singleEntryPath) : null;
                        var singleEntryExt = singleEntryName != null ? Path.GetExtension(singleEntryName) : null;
                        var singleVirtualPath = singleEntryName != null ? outerEntryFullName + "/" + singleEntryPath : null;
                        var singleRegionFolder = singleEntryName != null
                            ? GameCatalogProxy.ResolveCanonicalRegionFolderForRom(singleVirtualPath, singleEntryName)
                            : null;

                        var keptAsCleanSingleZip = false;
                        if (singleEntryName != null &&
                            innerExtOfArchive.Equals(".zip", StringComparison.OrdinalIgnoreCase) &&
                            shouldCompress &&
                            !singleRegionFolder.Equals("BIOS", StringComparison.OrdinalIgnoreCase) &&
                            RomFileMovingService.IsZipCompressibleRom(singleEntryExt, platform))
                        {
                            try
                            {
                                using var testZip = ZipFile.OpenRead(innerArchivePath);
                                var matchingZipEntry = testZip.Entries.FirstOrDefault(e =>
                                    !e.FullName.EndsWith("/") && !e.FullName.EndsWith("\\") &&
                                    !e.FullName.Contains('/') && !e.FullName.Contains('\\') &&
                                    string.Equals(e.Name, singleEntryName, StringComparison.OrdinalIgnoreCase));

                                if (matchingZipEntry != null)
                                {
                                    testZip.Dispose();

                                    if (File.Exists(innerArchivePath))
                                    {
                                        var zipContext = new RomIntakeContext
                                        {
                                            PreferredPlatform = platform,
                                            CheckLibraryDuplicates = false,
                                            AllowBackfillLibraryHash = false,
                                            AllowDiscConversionVerification = false,
                                            TreatNullDatCacheAsVerified = true,
                                            ExistingHashesByPlatform = platformHashesCache
                                        };
                                        var zipCandidate = IdentifyFile(innerArchivePath, zipContext);
                                        var targetHashes = RomHashHelper.GetExistingPlatformHashes(_mediaFileService, platform?.Id ?? 0, platformHashesCache);

                                        if (zipCandidate.Status is RomIntakeStatus.Unverified or RomIntakeStatus.Corrupt ||
                                            RomHashHelper.MatchesHashSet(zipCandidate.Hashes, targetHashes))
                                        {
                                            _logger.Debug("Skipping nested ROM archive '{0}' (missing hash or duplicate)", Path.GetFileName(innerArchivePath));
                                            if (_diskProvider.FileExists(innerArchivePath))
                                            {
                                                _diskProvider.DeleteFile(innerArchivePath);
                                            }

                                            keptAsCleanSingleZip = true;
                                            continue;
                                        }

                                        RomHashHelper.AddHashesToSet(zipCandidate.Hashes, targetHashes);
                                    }

                                    var singleRegionDir = Path.Combine(destinationDirectory, singleRegionFolder);
                                    if (!_diskProvider.FolderExists(singleRegionDir))
                                    {
                                        _diskProvider.CreateFolder(singleRegionDir);
                                    }

                                    var targetZipName = Path.ChangeExtension(singleEntryName, ".zip");
                                    var targetZipPath = Path.Combine(singleRegionDir, targetZipName);
                                    if (!innerArchivePath.PathEquals(targetZipPath))
                                    {
                                        if (!_diskProvider.FileExists(targetZipPath))
                                        {
                                            _diskProvider.MoveFile(innerArchivePath, targetZipPath);
                                        }
                                        else
                                        {
                                            _diskProvider.DeleteFile(innerArchivePath);
                                        }
                                    }

                                    ArchiveRepackService.SanitizeSingleRomZip(targetZipPath);
                                    keptAsCleanSingleZip = true;
                                }
                            }
                            catch (InvalidDataException)
                            {
                                // Extract via SharpCompress and recompress cleanly below
                            }
                        }

                        if (!keptAsCleanSingleZip)
                        {
                            string multiTrackGameDir = null;
                            if (hasCueSheet)
                            {
                                var sheetPath = validEntries.First(p => DiscSheetHelper.IsDiscSheetExtension(Path.GetExtension(p)));
                                var sheetName = Path.GetFileName(sheetPath);
                                var discRegion = GameCatalogProxy.ResolveCanonicalRegionFolderForRom(outerEntryFullName + "/" + sheetPath, sheetName);
                                var discRegionDir = Path.Combine(destinationDirectory, discRegion);
                                var gameFolderName = Path.GetFileNameWithoutExtension(innerArchivePath);
                                multiTrackGameDir = Path.Combine(discRegionDir, gameFolderName);
                            }

                            ArchiveRepackService.ForEachArchiveEntry(innerArchivePath, (rawKey, openStream) =>
                                ProcessExtractedEntry(rawKey, openStream, outerEntryFullName, depth, multiTrackGameDir));

                            if (_diskProvider.FileExists(innerArchivePath))
                            {
                                _diskProvider.DeleteFile(innerArchivePath);
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        _logger.Debug(ex, "Failed to process nested archive '{0}'", innerArchivePath);
                    }
                }

                if ((_configService == null || _configService.DeleteOriginalAfterConversion) &&
                    _diskProvider.FileExists(archivePath))
                {
                    _diskProvider.DeleteFile(archivePath);
                }

                _logger.Info("Extracted {0} ROM file(s) from archive '{1}' into platform directory '{2}' ({3:F1}s)", extractedCount, archiveFileName, destinationDirectory, stopwatch.Elapsed.TotalSeconds);
            }
            catch (Exception ex)
            {
                _logger.Warn(ex, "Failed to extract archive '{0}' to '{1}'", archivePath, destinationDirectory);
            }
        }

        private void CopyFolderContentToPlatform(
            string sourceDirectory,
            string destinationDirectory,
            Platform platform,
            HashSet<int> routedPlatformIds,
            Dictionary<int, HashSet<string>> platformHashesCache)
        {
            try
            {
                if (!_diskProvider.FolderExists(destinationDirectory))
                {
                    _diskProvider.CreateFolder(destinationDirectory);
                }

                var files = _diskProvider.GetFiles(sourceDirectory, true).ToList();
                _logger.Info("Organizing {0} file(s) from '{1}' into platform directory '{2}'", files.Count, sourceDirectory, destinationDirectory);
                OrganizeRomFilesIntoRegions(files, destinationDirectory, platform, routedPlatformIds, platformHashesCache);

                if (!sourceDirectory.PathEquals(destinationDirectory) && _diskProvider.FolderExists(sourceDirectory))
                {
                    CleanupSourceDirectoryAfterMove(sourceDirectory);
                }

                _logger.Info("Finished organizing incoming folder '{0}' for platform '{1}'", sourceDirectory, platform?.Title);
            }
            catch (Exception ex)
            {
                _logger.Warn(ex, "Failed to move folder contents from '{0}' to '{1}'", sourceDirectory, destinationDirectory);
            }
        }

        private void OrganizeRomFilesIntoRegions(
            IEnumerable<string> files,
            string destinationDirectory,
            Platform platform,
            HashSet<int> routedPlatformIds,
            Dictionary<int, HashSet<string>> platformHashesCache)
        {
            var validExtensions = MediaFileExtensions.RomExtensions;
            platformHashesCache ??= new Dictionary<int, HashSet<string>>();
            var platformsBySlug = BuildPlatformsBySlugCache();

            foreach (var file in files)
            {
                var fileName = Path.GetFileName(file);
                if (string.IsNullOrWhiteSpace(fileName) ||
                    ArchiveRepackService.IsJunkEntry(file, fileName))
                {
                    continue;
                }

                var ext = Path.GetExtension(file);
                if (!validExtensions.Contains(ext) && !ArchiveRepackService.IsArchiveExtension(ext))
                {
                    continue;
                }

                if (ArchiveRepackService.IsArchiveExtension(ext) &&
                    File.Exists(file) &&
                    !ArchiveRepackService.IsSplitChipRomZip(file, platform?.TitleSlug) &&
                    (ArchiveRepackService.IsMultiGameArchive(file, _biosService, platform?.TitleSlug) ||
                     ArchiveRepackService.HasNestedArchiveEntries(file) ||
                     !ext.Equals(".zip", StringComparison.OrdinalIgnoreCase) ||
                     !RomFileMovingService.IsPlatformCompressionEnabled(platform)))
                {
                    ExtractArchiveIntoPlatformDirectory(file, destinationDirectory, platform, platformHashesCache);
                    continue;
                }

                var effectivePlatform = platform;
                var effectiveDestinationDir = destinationDirectory;
                var regionFolder = GameCatalogProxy.ResolveCanonicalRegionFolderForRom(file, fileName);
                var isBios = regionFolder.Equals("BIOS", StringComparison.OrdinalIgnoreCase) ||
                             IsBiosFile(fileName, file);

                if (!isBios && File.Exists(file))
                {
                    var context = new RomIntakeContext
                    {
                        PreferredPlatform = platform,
                        CheckLibraryDuplicates = false,
                        AllowBackfillLibraryHash = false,
                        AllowDiscConversionVerification = false,
                        TreatNullDatCacheAsVerified = true,
                        ExistingHashesByPlatform = platformHashesCache,
                        PlatformsBySlugCache = platformsBySlug
                    };

                    var candidate = IdentifyFile(file, context);
                    if (candidate.Status is RomIntakeStatus.Unverified or RomIntakeStatus.Corrupt)
                    {
                        _logger.Warn("Skipping incoming ROM '{0}' with no verified DAT hash", fileName);
                        continue;
                    }

                    var targetHashes = RomHashHelper.GetExistingPlatformHashes(_mediaFileService, platform?.Id ?? 0, platformHashesCache);
                    if (RomHashHelper.MatchesHashSet(candidate.Hashes, targetHashes))
                    {
                        _logger.Debug("Skipping incoming duplicate ROM '{0}'; hash already exists in {1}", fileName, platform?.Title ?? "library");
                        continue;
                    }

                    var currentSlug = platform != null
                        ? PlatformCompatibilityValidator.NormalizePlatformSlug(platform.TitleSlug, platform.Title)
                        : null;

                    var currentHasBestMatch = !string.IsNullOrWhiteSpace(currentSlug) &&
                                              _datCacheService != null &&
                                              _datCacheService.FindBestMatch(candidate.Crc32, candidate.Md5, candidate.Sha1, candidate.Sha256, currentSlug, platform.Title) != null;

                    if (!currentHasBestMatch &&
                        candidate.ExistingPlatform != null &&
                        (platform == null || candidate.ExistingPlatform.Id != platform.Id) &&
                        !string.IsNullOrWhiteSpace(candidate.ExistingPlatform.Path))
                    {
                        var routedPlatform = candidate.ExistingPlatform;
                        var routedHashes = RomHashHelper.GetExistingPlatformHashes(_mediaFileService, routedPlatform.Id, platformHashesCache);
                        if (RomHashHelper.MatchesHashSet(candidate.Hashes, routedHashes))
                        {
                            _logger.Debug("Skipping incoming cross-platform duplicate ROM '{0}'; hash already exists in {1}", fileName, routedPlatform.Title);
                            continue;
                        }

                        _logger.Info("Routing cross-platform ROM '{0}' to '{1}' based on verified DAT hash", fileName, routedPlatform.Title);
                        effectivePlatform = routedPlatform;
                        effectiveDestinationDir = routedPlatform.Path;
                        routedPlatformIds?.Add(routedPlatform.Id);
                    }

                    var effectiveHashes = RomHashHelper.GetExistingPlatformHashes(_mediaFileService, effectivePlatform?.Id ?? 0, platformHashesCache);
                    RomHashHelper.AddHashesToSet(candidate.Hashes, effectiveHashes);
                }

                var shouldCompress = RomFileMovingService.IsPlatformCompressionEnabled(effectivePlatform);
                var targetRegionDir = Path.Combine(effectiveDestinationDir, regionFolder);
                if (!_diskProvider.FolderExists(targetRegionDir))
                {
                    _diskProvider.CreateFolder(targetRegionDir);
                }

                var destFile = Path.Combine(targetRegionDir, fileName);
                if (!file.PathEquals(destFile))
                {
                    if (!_diskProvider.FileExists(destFile))
                    {
                        _diskProvider.MoveFile(file, destFile);
                    }
                    else
                    {
                        _diskProvider.DeleteFile(file);
                    }
                }

                if (shouldCompress &&
                    !ext.Equals(".zip", StringComparison.OrdinalIgnoreCase) &&
                    !regionFolder.Equals("BIOS", StringComparison.OrdinalIgnoreCase) &&
                    RomFileMovingService.IsZipCompressibleRom(ext, effectivePlatform, destFile))
                {
                    ArchiveRepackService.TryCompressFileToZipInPlace(destFile, out _, _logger);
                }
            }
        }

        private void CleanupSourceDirectoryAfterMove(string sourceDirectory)
        {
            try
            {
                if (_configService != null &&
                    _configService.DeleteEmptyFolders &&
                    _diskProvider.GetFiles(sourceDirectory, true).Empty())
                {
                    _diskProvider.DeleteFolder(sourceDirectory, true);
                }
            }
            catch (Exception ex)
            {
                _logger.Debug(ex, "Unable to clean up source directory '{0}' after import", sourceDirectory);
            }
        }

        private Dictionary<string, Platform> BuildPlatformsBySlugCache(IEnumerable<Platform> platforms = null)
        {
            var dict = new Dictionary<string, Platform>(StringComparer.OrdinalIgnoreCase);
            var list = platforms ?? _platformService?.GetAllSeries();
            if (list == null)
            {
                return dict;
            }

            foreach (var p in list)
            {
                if (p == null)
                {
                    continue;
                }

                if (!string.IsNullOrWhiteSpace(p.TitleSlug))
                {
                    dict.TryAdd(p.TitleSlug, p);
                }

                var normalized = PlatformCompatibilityValidator.NormalizePlatformSlug(p.TitleSlug, p.Title);
                if (!string.IsNullOrWhiteSpace(normalized))
                {
                    dict.TryAdd(normalized, p);
                }
            }

            return dict;
        }

        private bool IsBiosFile(string fileName, string filePath)
        {
            return (_biosService != null && _biosService.IsKnownBiosFileName(fileName)) ||
                   RegionHelper.IsBios(fileName, null, null, filePath);
        }

        private long GetSafeFileSize(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath) || _diskProvider == null)
            {
                return 0;
            }

            try
            {
                if (DiscSheetHelper.IsDiscSheetExtension(Path.GetExtension(filePath)) && File.Exists(filePath))
                {
                    return DiscSheetHelper.GetEffectiveFileSize(filePath);
                }

                return _diskProvider.GetFileSize(filePath);
            }
            catch (Exception)
            {
                return 0;
            }
        }

        private static bool IsConvertibleDiscExtension(string ext)
        {
            return !string.IsNullOrWhiteSpace(ext) &&
                   ext.ToLowerInvariant() is ".rvz" or ".chd";
        }

        private static void PopulateHashFields(RomIntakeCandidate candidate, Dictionary<string, string> hashes)
        {
            candidate.Hashes = hashes ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            candidate.Hashes.TryGetValue("CRC32", out var crc32);
            candidate.Hashes.TryGetValue("SHA-1", out var sha1);
            candidate.Hashes.TryGetValue("MD5", out var md5);
            candidate.Hashes.TryGetValue("SHA-256", out var sha256);
            candidate.Hashes.TryGetValue("CHD-SHA1", out var chdSha1);

            candidate.Crc32 = crc32;
            candidate.Sha1 = sha1;
            candidate.Md5 = md5;
            candidate.Sha256 = sha256;
            candidate.ChdSha1 = chdSha1;
        }

        private static string CleanTitleForMatch(string title)
        {
            if (string.IsNullOrWhiteSpace(title))
            {
                return string.Empty;
            }

            var noExt = Path.GetFileNameWithoutExtension(title);
            return Regex.Replace(noExt, @"\s*[(\[][^)\]]*[)\]]", string.Empty).Trim();
        }
    }
}
