using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using Controllarr.Common;
using Controllarr.Common.Disk;
using Controllarr.Common.Extensions;
using Controllarr.Core.Bios;
using Controllarr.Core.Configuration;
using Controllarr.Core.Dat;
using Controllarr.Core.Download;
using Controllarr.Core.Games;
using Controllarr.Core.MediaFiles.Archive;
using Controllarr.Core.MediaFiles.Disc;
using Controllarr.Core.MediaFiles.GameImport;
using Controllarr.Core.MediaFiles.LibraryImport;
using Controllarr.Core.MetadataSource.Game;
using Controllarr.Core.Organizer;
using Controllarr.Core.Parser;
using Controllarr.Core.Parser.Model;
using Controllarr.Core.Platforms;
using Controllarr.Core.Qualities;
using Controllarr.Core.Queue;
using NLog;

namespace Controllarr.Core.MediaFiles.Intake
{
    public class RomIntakePipeline : IRomIntakePipeline
    {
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
        private readonly IGameCatalogService _gameCatalogService;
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
            IChdCacheService chdCacheService = null,
            IGameCatalogService gameCatalogService = null)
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
            _gameCatalogService = gameCatalogService;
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
                candidate.DuplicateLibraryFile = FindMatchingLibraryFileForContext(filePath, size, hashes, context);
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

                if (!RomHashHelper.IsMeaningfulDatMatch(match?.DatEntry) ||
                    !IsDatMatchCompatibleWithCandidate(match, filePath, hashes, size))
                {
                    match = null;
                }

                if (match == null &&
                    !string.IsNullOrWhiteSpace(candidate.ChdSha1) &&
                    (!string.IsNullOrWhiteSpace(candidate.Crc32) || !string.IsNullOrWhiteSpace(candidate.Sha1)))
                {
                    match = _datCacheService.FindPlatformByHash(candidate.Crc32, candidate.Sha1, candidate.Md5, candidate.Sha256, preferredSlug);
                    if (!RomHashHelper.IsMeaningfulDatMatch(match?.DatEntry) ||
                        !IsDatMatchCompatibleWithCandidate(match, filePath, hashes, size))
                    {
                        match = null;
                    }
                }

                if (match == null && context.PreferredPlatform != null)
                {
                    if (!string.IsNullOrWhiteSpace(candidate.ChdSha1))
                    {
                        var chdEntry = _datCacheService.FindByChdSha1(
                            candidate.ChdSha1,
                            context.PreferredPlatform.TitleSlug,
                            context.PreferredPlatform.Title);
                        if (RomHashHelper.IsMeaningfulDatMatch(chdEntry))
                        {
                            var candidateMatch = BuildFallbackDatMatch(chdEntry, preferredSlug, context.PreferredPlatform, context);
                            if (IsDatMatchCompatibleWithCandidate(candidateMatch, filePath, hashes, size))
                            {
                                match = candidateMatch;
                            }
                        }
                    }

                    if (match == null)
                    {
                        var bestEntry = _datCacheService.FindBestMatch(
                            candidate.Crc32,
                            candidate.Md5,
                            candidate.Sha1,
                            candidate.Sha256,
                            context.PreferredPlatform.TitleSlug,
                            context.PreferredPlatform.Title);
                        if (RomHashHelper.IsMeaningfulDatMatch(bestEntry))
                        {
                            var candidateMatch = BuildFallbackDatMatch(bestEntry, preferredSlug, context.PreferredPlatform, context);
                            if (IsDatMatchCompatibleWithCandidate(candidateMatch, filePath, hashes, size))
                            {
                                match = candidateMatch;
                            }
                        }
                    }
                }

                if (match == null &&
                    context.AllowDiscConversionVerification &&
                    !hashes.ContainsKey("INNER_TRACKS_HASHED") &&
                    _discCompressionService != null &&
                    IsConvertibleDiscExtension(Path.GetExtension(filePath)))
                {
                    using var discVerification = TryDecompressAndVerifyDisc(filePath, context.PreferredPlatform);
                    if (discVerification is { Success: true } &&
                        RomHashHelper.IsMeaningfulDatMatch(discVerification.DatMatch?.DatEntry) &&
                        IsDatMatchCompatibleWithCandidate(discVerification.DatMatch, filePath, discVerification.Hashes ?? hashes, size))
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
            return ScanPathStreaming(path, options, sharedContext: null);
        }

        public RomIntakeScanResult ScanPathStreaming(
            string path,
            RomIntakeScanOptions options = null,
            RomIntakeContext sharedContext = null)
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

            options.CancellationToken.ThrowIfCancellationRequested();

            var allFiles = isFolder
                ? (_diskProvider.GetFiles(path, true) ?? Array.Empty<string>()).ToList()
                : new List<string> { path };

            var companionTrackFiles = DiscSheetHelper.FindCompanionTrackFiles(allFiles);
            var allFileSet = new HashSet<string>(allFiles, StringComparer.OrdinalIgnoreCase);

            var looseFiles = new List<(string FilePath, string FileName, bool IsBios)>();
            var multiGameArchives = new List<string>();

            foreach (var filePath in allFiles)
            {
                options.CancellationToken.ThrowIfCancellationRequested();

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

                if (!File.Exists(filePath) && !_diskProvider.FileExists(filePath))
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

                    looseFiles.Add((filePath, fileName, true));
                    continue;
                }

                if (companionTrackFiles.Contains(filePath))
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
                    multiGameArchives.Add(filePath);
                    continue;
                }

                looseFiles.Add((filePath, fileName, false));
            }

            var totalDiscovered = looseFiles.Count + multiGameArchives.Count;
            options.OnTotalDiscoveredChanged?.Invoke(totalDiscovered);

            var context = sharedContext ?? new RomIntakeContext
            {
                PreferredPlatform = options.PreferredPlatform,
                CheckLibraryDuplicates = true,
                AllowBackfillLibraryHash = false,
                AllowDiscConversionVerification = options.AllowDiscConversionVerification,
                TreatNullDatCacheAsVerified = options.TreatNullDatCacheAsVerified
            };

            context.PlatformsBySlugCache ??= BuildPlatformsBySlugCache();
            if (context.CheckLibraryDuplicates && !context.AllowBackfillLibraryHash)
            {
                EnsureLibraryFileByHashCacheLoaded(context);
            }

            void EmitCandidate(RomIntakeCandidate candidate)
            {
                result.TotalFilesScanned++;
                if (options.RetainCandidates)
                {
                    result.Candidates.Add(candidate);
                }

                options.OnCandidateProcessed?.Invoke(candidate);
            }

            ProcessLooseFilesStreaming(looseFiles, options, context, EmitCandidate);

            foreach (var archivePath in multiGameArchives)
            {
                options.CancellationToken.ThrowIfCancellationRequested();
                var emittedForArchive = StreamArchiveCandidates(archivePath, options, context, ref totalDiscovered, EmitCandidate);
                options.OnArchiveCompleted?.Invoke(archivePath, emittedForArchive);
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

            var companionTrackFiles = DiscSheetHelper.FindCompanionTrackFiles(allFiles);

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

                if (companionTrackFiles.Contains(filePath))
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

        private static readonly ConditionalWeakTable<Dictionary<int, List<RomFile>>, LibraryFileHashIndex> BatchLibraryHashIndices =
            new ConditionalWeakTable<Dictionary<int, List<RomFile>>, LibraryFileHashIndex>();

        private sealed class LibraryFileHashIndex
        {
            public object SyncRoot { get; } = new object();
            public bool Initialized { get; set; }
            public Dictionary<string, RomFile> ByReleaseHash { get; } = new Dictionary<string, RomFile>(StringComparer.OrdinalIgnoreCase);
            public Dictionary<string, RomFile> ByChdHash { get; } = new Dictionary<string, RomFile>(StringComparer.OrdinalIgnoreCase);
            public Dictionary<long, List<RomFile>> BySize { get; } = new Dictionary<long, List<RomFile>>();

            public void EnsureInitialized(IEnumerable<RomFile> libraryFiles)
            {
                lock (SyncRoot)
                {
                    if (Initialized)
                    {
                        return;
                    }

                    foreach (var libraryFile in libraryFiles)
                    {
                        if (libraryFile == null)
                        {
                            continue;
                        }

                        if (!string.IsNullOrWhiteSpace(libraryFile.ReleaseHash))
                        {
                            ByReleaseHash.TryAdd(libraryFile.ReleaseHash.Trim(), libraryFile);
                        }

                        if (!string.IsNullOrWhiteSpace(libraryFile.ChdHash))
                        {
                            ByChdHash.TryAdd(libraryFile.ChdHash.Trim(), libraryFile);
                        }

                        if (!BySize.TryGetValue(libraryFile.Size, out var sizeList))
                        {
                            sizeList = new List<RomFile>();
                            BySize[libraryFile.Size] = sizeList;
                        }

                        sizeList.Add(libraryFile);
                    }

                    Initialized = true;
                }
            }

            public RomFile FindByHashes(string crc32, string sha1, string md5, string sha256, string chdSha1)
            {
                lock (SyncRoot)
                {
                    if (!string.IsNullOrWhiteSpace(crc32) && ByReleaseHash.TryGetValue(crc32.Trim(), out var match))
                    {
                        return match;
                    }

                    if (!string.IsNullOrWhiteSpace(sha1) && ByReleaseHash.TryGetValue(sha1.Trim(), out match))
                    {
                        return match;
                    }

                    if (!string.IsNullOrWhiteSpace(md5) && ByReleaseHash.TryGetValue(md5.Trim(), out match))
                    {
                        return match;
                    }

                    if (!string.IsNullOrWhiteSpace(sha256) && ByReleaseHash.TryGetValue(sha256.Trim(), out match))
                    {
                        return match;
                    }

                    if (!string.IsNullOrWhiteSpace(chdSha1) && ByChdHash.TryGetValue(chdSha1.Trim(), out match))
                    {
                        return match;
                    }
                }

                return null;
            }

            public void UpdateFileHashes(RomFile libraryFile)
            {
                if (libraryFile == null)
                {
                    return;
                }

                lock (SyncRoot)
                {
                    if (!string.IsNullOrWhiteSpace(libraryFile.ReleaseHash))
                    {
                        ByReleaseHash.TryAdd(libraryFile.ReleaseHash.Trim(), libraryFile);
                    }

                    if (!string.IsNullOrWhiteSpace(libraryFile.ChdHash))
                    {
                        ByChdHash.TryAdd(libraryFile.ChdHash.Trim(), libraryFile);
                    }
                }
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

            var hashIndex = libraryFilesByPlatformCache != null
                ? BatchLibraryHashIndices.GetOrCreateValue(libraryFilesByPlatformCache)
                : new LibraryFileHashIndex();
            hashIndex.EnsureInitialized(libraryFiles);

            hashes.TryGetValue("CRC32", out var crc32);
            hashes.TryGetValue("SHA-1", out var sha1);
            hashes.TryGetValue("MD5", out var md5);
            hashes.TryGetValue("SHA-256", out var sha256);
            hashes.TryGetValue("CHD-SHA1", out var chdSha1);

            var directHashMatch = hashIndex.FindByHashes(crc32, sha1, md5, sha256, chdSha1);
            if (directHashMatch != null)
            {
                return directHashMatch;
            }

            if (!allowDiskBackfill)
            {
                return null;
            }

            List<RomFile> sizeCandidates;
            lock (hashIndex.SyncRoot)
            {
                if (!hashIndex.BySize.TryGetValue(fileSize, out var candidates) || candidates.Count == 0)
                {
                    return null;
                }

                sizeCandidates = candidates.ToList();
            }

            var platformById = allPlatforms.ToDictionary(s => s.Id);

            foreach (var libraryFile in sizeCandidates)
            {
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
                    hashIndex.UpdateFileHashes(libraryFile);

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

        public void PrecomputeHashes(IReadOnlyList<string> filePaths, Platform series)
        {
            if (filePaths == null || filePaths.Count < 2)
            {
                return;
            }

            var validExtensions = MediaFileExtensions.RomExtensions;
            var eligibleFiles = filePaths
                .Where(p => !string.IsNullOrWhiteSpace(p) &&
                            !p.Contains(".zip#") &&
                            validExtensions.Contains(Path.GetExtension(p)) &&
                            File.Exists(p) &&
                            (series == null || PlatformCompatibilityValidator.IsLocalFileCompatible(p, series.TitleSlug, series.Title)))
                .Distinct(PathEqualityComparer.Instance)
                .ToList();

            if (eligibleFiles.Count < 2)
            {
                return;
            }

            var maxParallelism = Math.Clamp(Environment.ProcessorCount / 2, 2, 4);
            Parallel.ForEach(
                eligibleFiles,
                new ParallelOptions { MaxDegreeOfParallelism = maxParallelism },
                path =>
                {
                    try
                    {
                        UnmanagedDiskScanner.ComputeFileOrArchiveHashes(
                            path,
                            validExtensions,
                            _datCacheService,
                            _logger,
                            _discCompressionService,
                            _fileHashCacheService,
                            _chdCacheService);
                    }
                    catch (Exception ex)
                    {
                        _logger?.Debug(ex, "Parallel hash precomputation failed for {0}", path);
                    }
                });

            FileHashCacheStore.Flush();
        }

        public void EnrichLocalGame(LocalGame localGame)
        {
            EnrichLocalGame(localGame, null);
        }

        public void EnrichLocalGame(LocalGame localGame, RomIntakeContext batchContext)
        {
            if (localGame == null || string.IsNullOrWhiteSpace(localGame.Path))
            {
                return;
            }

            try
            {
                if (localGame.Series != null &&
                    !PlatformCompatibilityValidator.IsLocalFileCompatible(localGame.Path, localGame.Series.TitleSlug, localGame.Series.Title))
                {
                    _logger.Debug("Skipping ROM hash calculation for {0}: format not compatible with platform {1}", localGame.Path, localGame.Series.Title);
                    return;
                }

                if (batchContext != null)
                {
                    batchContext.PlatformsBySlugCache ??= BuildPlatformsBySlugCache();
                }

                RomIntakeCandidate candidate = null;
                if (localGame.Path.Contains(".zip#"))
                {
                    var parts = localGame.Path.Split(new[] { ".zip#" }, StringSplitOptions.None);
                    var zipPath = parts[0] + ".zip";
                    var entryName = parts[1];

                    if (!File.Exists(zipPath))
                    {
                        return;
                    }

                    using var archive = ZipFile.OpenRead(zipPath);
                    var entry = archive.GetEntry(entryName) ?? archive.Entries.FirstOrDefault(e => e.FullName == entryName || e.Name == Path.GetFileName(entryName));
                    if (entry == null)
                    {
                        return;
                    }

                    var crc32 = entry.Crc32.ToString("x8").ToLowerInvariant();
                    var resolvedName = Path.GetFileName(entry.Name);
                    var entryContext = CreateEnrichContext(
                        localGame.Series,
                        batchContext,
                        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["CRC32"] = crc32 });
                    candidate = IdentifyFile(resolvedName, entryContext);
                }
                else
                {
                    if (!File.Exists(localGame.Path))
                    {
                        return;
                    }

                    var fileContext = batchContext != null &&
                                      batchContext.PrecomputedHashes == null &&
                                      ReferenceEquals(batchContext.PreferredPlatform, localGame.Series) &&
                                      !batchContext.CheckLibraryDuplicates &&
                                      !batchContext.AllowDiscConversionVerification
                        ? batchContext
                        : CreateEnrichContext(localGame.Series, batchContext, precomputedHashes: null);
                    candidate = IdentifyFile(localGame.Path, fileContext);
                }

                if (candidate == null)
                {
                    return;
                }

                if (candidate.Status == RomIntakeStatus.Corrupt)
                {
                    localGame.IsCorruptArchive = true;
                    return;
                }

                localGame.RomHashes = candidate.Hashes ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                if (string.IsNullOrWhiteSpace(localGame.ReleaseHash))
                {
                    if (localGame.RomHashes.TryGetValue("SHA-1", out var s1) && !string.IsNullOrWhiteSpace(s1))
                    {
                        localGame.ReleaseHash = s1;
                    }
                    else if (localGame.RomHashes.TryGetValue("CRC32", out var c32) && !string.IsNullOrWhiteSpace(c32))
                    {
                        localGame.ReleaseHash = c32;
                    }
                }

                if (string.IsNullOrWhiteSpace(localGame.ChdHash))
                {
                    if (localGame.RomHashes.TryGetValue("CHD-SHA1", out var chdSha1) && !string.IsNullOrWhiteSpace(chdSha1))
                    {
                        localGame.ChdHash = chdSha1;
                    }
                    else if (localGame.RomHashes.TryGetValue("CHD-RAW-SHA1", out var chdRawSha1) && !string.IsNullOrWhiteSpace(chdRawSha1))
                    {
                        localGame.ChdHash = chdRawSha1;
                    }
                }

                localGame.RomHashVerified = candidate.DatEntry != null;
                if (localGame.RomHashVerified && (localGame.Quality == null || localGame.Quality.Quality == Quality.Unknown))
                {
                    localGame.Quality = new QualityModel(Quality.VerifiedGoodDump);
                }

                localGame.Series ??= candidate.ExistingPlatform;
                if (localGame.RomHashVerified && candidate.MatchedGame != null)
                {
                    localGame.Episodes = new List<Game> { candidate.MatchedGame };
                    if (localGame.FileEpisodeInfo != null)
                    {
                        localGame.FileEpisodeInfo.RegionNumber = candidate.MatchedGame.RegionNumber;
                        localGame.FileEpisodeInfo.GameNumbers = new[] { candidate.MatchedGame.GameNumber };
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.Debug(ex, "Unable to verify and enrich local game {0}", localGame.Path);
            }
        }

        public RomIntakeCommitResult CommitLibraryCandidate(
            RomIntakeCandidate candidate,
            Platform targetPlatform,
            RomIntakeCommitMode mode,
            DownloadClientItem downloadClientItem = null)
        {
            return CommitLibraryCandidate(candidate, targetPlatform, mode, downloadClientItem, batchContext: null);
        }

        public RomIntakeCommitResult CommitLibraryCandidate(
            RomIntakeCandidate candidate,
            Platform targetPlatform,
            RomIntakeCommitMode mode,
            DownloadClientItem downloadClientItem,
            RomIntakeContext batchContext)
        {
            var result = new RomIntakeCommitResult();
            if (candidate == null || targetPlatform == null || string.IsNullOrWhiteSpace(targetPlatform.Path))
            {
                result.Failed = true;
                result.Error = "Missing candidate or target platform path";
                return result;
            }

            var candidateRegion = candidate.Status == RomIntakeStatus.Bios
                ? GameCatalogProxy.RegionBios
                : (candidate.MatchedGame?.RegionNumber ?? candidate.RegionNumber);
            if (candidate.Status == RomIntakeStatus.HiddenRegion ||
                (candidateRegion.HasValue && HiddenRegionsHelper.IsRegionHidden(_configService, candidateRegion.Value)))
            {
                result.SkippedHiddenRegion = true;
                result.Error = candidateRegion.HasValue
                    ? $"Region '{GameCatalogProxy.GetRegionDisplayName(candidateRegion.Value)}' is hidden in Collection Settings"
                    : "Region is hidden in Collection Settings";
                return result;
            }

            string tempExtractDir = null;
            try
            {
                var effectivePath = candidate.FilePath;
                var isFromTempExtract = false;
                if (!string.IsNullOrWhiteSpace(candidate.PreExtractedFilePath) && File.Exists(candidate.PreExtractedFilePath))
                {
                    effectivePath = candidate.PreExtractedFilePath;
                    isFromTempExtract = true;

                    var preExtractedExt = Path.GetExtension(effectivePath);
                    if (ArchiveRepackService.IsArchiveExtension(preExtractedExt) &&
                        !ArchiveRepackService.IsSplitChipRomZip(effectivePath, targetPlatform.TitleSlug) &&
                        RomFileMovingService.ShouldUnwrapArchiveBeforeMove(
                            effectivePath,
                            preExtractedExt,
                            RomFileMovingService.IsPlatformCompressionEnabled(targetPlatform),
                            targetPlatform))
                    {
                        tempExtractDir = Path.Combine(Path.GetTempPath(), "ControllarrIntake", Guid.NewGuid().ToString("N"));
                        var unwrapDir = Path.Combine(tempExtractDir, "nested");
                        if (ArchiveRepackService.TryUnwrapGameFromArchive(effectivePath, unwrapDir, out var unwrappedPath, out _))
                        {
                            effectivePath = unwrappedPath;
                        }
                    }
                }
                else if (!string.IsNullOrWhiteSpace(candidate.SourceArchivePath) &&
                         !string.IsNullOrWhiteSpace(candidate.ArchiveEntryPath))
                {
                    tempExtractDir = Path.Combine(Path.GetTempPath(), "ControllarrIntake", Guid.NewGuid().ToString("N"));
                    effectivePath = ArchiveIntakeExtractor.ExtractSingleArchiveEntry(
                        candidate.SourceArchivePath,
                        candidate.ArchiveEntryPath,
                        tempExtractDir,
                        out _);
                    isFromTempExtract = true;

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

                if (!string.IsNullOrWhiteSpace(effectivePath) &&
                    File.Exists(effectivePath) &&
                    DiscSheetHelper.IsDiscSheetExtension(Path.GetExtension(effectivePath)) &&
                    !DiscSheetHelper.TryValidateOrRepairDiscSheet(effectivePath, out var intakeSheetError))
                {
                    _logger.Warn("Rejecting incomplete disc sheet during intake commit for '{0}': {1}", effectivePath, intakeSheetError);
                    result.Failed = true;
                    result.Error = intakeSheetError;
                    return result;
                }

                if (candidate.Status == RomIntakeStatus.Bios)
                {
                    var biosMode = isFromTempExtract && mode == RomIntakeCommitMode.Move
                        ? RomIntakeCommitMode.Copy
                        : mode;
                    return CommitBiosCandidate(effectivePath, candidate.FileName, targetPlatform, biosMode);
                }

                var effectiveMode = isFromTempExtract && mode == RomIntakeCommitMode.Move
                    ? RomIntakeCommitMode.Copy
                    : mode;

                var importMode = isFromTempExtract
                    ? ImportMode.Move
                    : (effectiveMode == RomIntakeCommitMode.Copy ? ImportMode.Copy : ImportMode.Move);

                PlatformGameIndex cachedGameIndex = null;
                if (targetPlatform.Id > 0 && _gameService != null)
                {
                    if (batchContext != null && batchContext.GameIndexByPlatformCache.TryGetValue(targetPlatform.Id, out var existingIndex))
                    {
                        cachedGameIndex = existingIndex;
                    }
                    else
                    {
                        List<Game> games = null;
                        if (batchContext != null && batchContext.GamesByPlatformCache.TryGetValue(targetPlatform.Id, out var cachedGames))
                        {
                            games = cachedGames;
                        }
                        else if (candidate.MatchedGame == null)
                        {
                            games = _gameService.GetEpisodeBySeries(targetPlatform.Id) ?? new List<Game>();
                            if (batchContext != null)
                            {
                                batchContext.GamesByPlatformCache[targetPlatform.Id] = games;
                            }
                        }

                        if (games != null)
                        {
                            cachedGameIndex = PlatformGameIndex.Build(games);
                            if (batchContext != null)
                            {
                                batchContext.GameIndexByPlatformCache[targetPlatform.Id] = cachedGameIndex;
                            }
                        }
                    }
                }

                if (candidate.MatchedGame == null &&
                    targetPlatform.Id > 0 &&
                    candidate.DatEntry != null &&
                    cachedGameIndex != null &&
                    cachedGameIndex.Games.Count > 0)
                {
                    var resolveContext = batchContext ?? new RomIntakeContext { PreferredPlatform = targetPlatform };
                    var matchWrapper = new DatEntryWithPlatform
                    {
                        DatEntry = candidate.DatEntry,
                        PlatformSlug = candidate.PlatformSlug ?? targetPlatform.TitleSlug
                    };
                    candidate.MatchedGame = ResolveMatchedGame(candidate, matchWrapper, targetPlatform, cachedGameIndex, resolveContext);
                }

                if (candidate.MatchedGame != null &&
                    HiddenRegionsHelper.IsRegionHidden(_configService, candidate.MatchedGame.RegionNumber))
                {
                    result.SkippedHiddenRegion = true;
                    result.Error = $"Region '{GameCatalogProxy.GetRegionDisplayName(candidate.MatchedGame.RegionNumber)}' is hidden in Collection Settings";
                    return result;
                }

                if (!isFromTempExtract &&
                    mode is RomIntakeCommitMode.AdoptInPlace or RomIntakeCommitMode.Move &&
                    !string.IsNullOrWhiteSpace(effectivePath) &&
                    targetPlatform.Path.IsParentPath(effectivePath))
                {
                    if (candidate.MatchedGame != null && _importApprovedGames != null)
                    {
                        var adoptDecision = new ImportDecision(BuildLocalGameForCandidate(candidate, effectivePath, targetPlatform, existingFile: true));
                        var adoptResults = _importApprovedGames.Import(new List<ImportDecision> { adoptDecision }, false, downloadClientItem, ImportMode.Auto);
                        result.ImportResults = adoptResults ?? new List<ImportResult>();
                        var adoptedItem = result.ImportResults.FirstOrDefault(r => r.Result == ImportResultType.Imported);
                        if (adoptedItem != null)
                        {
                            result.Imported = true;
                            result.UsedDirectImportApproved = true;
                            result.DestinationPath = adoptedItem.RomFile != null && !string.IsNullOrWhiteSpace(adoptedItem.RomFile.RelativePath)
                                ? Path.Combine(targetPlatform.Path, adoptedItem.RomFile.RelativePath)
                                : effectivePath;
                            RecordImportedInBatchContext(candidate, targetPlatform, adoptedItem.RomFile, batchContext);
                            return result;
                        }

                        if (result.ImportResults.Any(IsDuplicateImportResult))
                        {
                            result.SkippedDuplicate = true;
                            return result;
                        }
                    }

                    result.Imported = true;
                    result.NeedsPlatformRefresh = true;
                    result.DestinationPath = effectivePath;
                    RecordImportedInBatchContext(candidate, targetPlatform, null, batchContext);
                    return result;
                }

                if (candidate.MatchedGame != null && _importApprovedGames != null)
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
                        result.DestinationPath = importedItem.RomFile != null && !string.IsNullOrWhiteSpace(importedItem.RomFile.RelativePath)
                            ? Path.Combine(targetPlatform.Path, importedItem.RomFile.RelativePath)
                            : targetPlatform.Path;
                        RecordImportedInBatchContext(candidate, targetPlatform, importedItem.RomFile, batchContext);
                        return result;
                    }

                    if (result.ImportResults.Any(IsDuplicateImportResult))
                    {
                        result.SkippedDuplicate = true;
                        return result;
                    }

                    var rejectedItem = result.ImportResults.FirstOrDefault(r => r.Result != ImportResultType.Imported);
                    result.Failed = true;
                    result.Error = rejectedItem?.Errors?.FirstOrDefault()
                        ?? rejectedItem?.ImportDecision?.Rejections?.FirstOrDefault()?.Message
                        ?? "Import rejected";
                    return result;
                }

                var existingPlatformHashes = RomHashHelper.GetExistingPlatformHashes(
                    _mediaFileService,
                    targetPlatform.Id,
                    batchContext?.ExistingHashesByPlatform);
                if (RomHashHelper.MatchesHashSet(candidate.Hashes, existingPlatformHashes))
                {
                    result.SkippedDuplicate = true;
                    return result;
                }

                if (candidate.MatchedGame == null && targetPlatform.Id > 0 && _gameService != null)
                {
                    if (cachedGameIndex != null && cachedGameIndex.Games.Count > 0)
                    {
                        result.Failed = true;
                        result.Error = $"Verified ROM '{candidate.FileName}' has no matching game entry in '{targetPlatform.Title}' catalog.";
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
                    RecordImportedInBatchContext(candidate, targetPlatform, null, batchContext);
                    return result;
                }

                var shouldCompressTarget = RomFileMovingService.IsPlatformCompressionEnabled(targetPlatform) &&
                                           !isDisc &&
                                           RomFileMovingService.IsZipCompressibleRom(Path.GetExtension(destPath), targetPlatform, destPath);

                if (_diskProvider.FileExists(destPath))
                {
                    result.SkippedDuplicate = true;
                    result.DestinationPath = destPath;
                    return result;
                }

                if (shouldCompressTarget)
                {
                    var expectedZipPath = Path.ChangeExtension(destPath, ".zip");
                    if (_diskProvider.FileExists(expectedZipPath))
                    {
                        result.SkippedDuplicate = true;
                        result.DestinationPath = expectedZipPath;
                        return result;
                    }
                }

                TransferItemWithCompanions(effectivePath, destPath, effectiveMode);

                if (shouldCompressTarget &&
                    File.Exists(destPath) &&
                    ArchiveRepackService.TryCompressFileToZipInPlace(destPath, out var zippedPath, _logger) &&
                    !string.IsNullOrWhiteSpace(zippedPath))
                {
                    destPath = zippedPath;
                }

                result.Imported = true;
                result.NeedsPlatformRefresh = true;
                result.DestinationPath = destPath;
                RecordImportedInBatchContext(candidate, targetPlatform, null, batchContext);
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

        private readonly struct PreHashedLooseItem
        {
            public PreHashedLooseItem(string filePath, string fileName, long size, bool isBios, Dictionary<string, string> hashes)
            {
                FilePath = filePath;
                FileName = fileName;
                Size = size;
                IsBios = isBios;
                Hashes = hashes;
            }

            public string FilePath { get; }
            public string FileName { get; }
            public long Size { get; }
            public bool IsBios { get; }
            public Dictionary<string, string> Hashes { get; }
        }

        private void ProcessLooseFilesStreaming(
            List<(string FilePath, string FileName, bool IsBios)> looseFiles,
            RomIntakeScanOptions options,
            RomIntakeContext context,
            Action<RomIntakeCandidate> emitCandidate)
        {
            if (looseFiles.Count == 0)
            {
                return;
            }

            var workerCount = looseFiles.Count <= 1 || options.MaxParallelHashers == 1
                ? 1
                : options.MaxParallelHashers > 1
                    ? Math.Min(options.MaxParallelHashers, looseFiles.Count)
                    : Math.Min(Math.Clamp(Environment.ProcessorCount / 2, 2, 4), looseFiles.Count);

            if (workerCount <= 1)
            {
                foreach (var (filePath, fileName, isBios) in looseFiles)
                {
                    options.CancellationToken.ThrowIfCancellationRequested();
                    options.OnCurrentFileChanged?.Invoke(fileName);

                    if (isBios)
                    {
                        emitCandidate(BuildBiosCandidate(filePath, fileName, GetSafeFileSize(filePath), context));
                        continue;
                    }

                    emitCandidate(IdentifyFile(filePath, context));
                }

                return;
            }

            var workQueue = new ConcurrentQueue<(string FilePath, string FileName, bool IsBios)>(looseFiles);
            var channel = Channel.CreateBounded<PreHashedLooseItem>(new BoundedChannelOptions(32)
            {
                SingleWriter = false,
                SingleReader = true
            });

            using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(options.CancellationToken);
            Exception firstError = null;
            var remainingWorkers = workerCount;

            var workers = new Task[workerCount];
            for (var i = 0; i < workerCount; i++)
            {
                workers[i] = Task.Run(() =>
                {
                    try
                    {
                        while (workQueue.TryDequeue(out var entry))
                        {
                            linkedCts.Token.ThrowIfCancellationRequested();
                            var size = GetSafeFileSize(entry.FilePath);
                            Dictionary<string, string> hashes = null;

                            if (!entry.IsBios)
                            {
                                hashes = UnmanagedDiskScanner.ComputeFileOrArchiveHashes(
                                    entry.FilePath,
                                    MediaFileExtensions.RomExtensions,
                                    _datCacheService,
                                    _logger,
                                    _discCompressionService,
                                    _fileHashCacheService,
                                    _chdCacheService);
                            }

                            var item = new PreHashedLooseItem(entry.FilePath, entry.FileName, size, entry.IsBios, hashes);
                            channel.Writer.WriteAsync(item, linkedCts.Token).AsTask().GetAwaiter().GetResult();
                        }
                    }
                    catch (OperationCanceledException) when (linkedCts.IsCancellationRequested)
                    {
                        // Cancellation propagated via token
                    }
                    catch (Exception ex)
                    {
                        Interlocked.CompareExchange(ref firstError, ex, null);
                        linkedCts.Cancel();
                    }
                    finally
                    {
                        if (Interlocked.Decrement(ref remainingWorkers) == 0)
                        {
                            var completionError = firstError ?? (options.CancellationToken.IsCancellationRequested
                                ? new OperationCanceledException(options.CancellationToken)
                                : null);
                            channel.Writer.TryComplete(completionError);
                        }
                    }
                });
            }

            try
            {
                while (channel.Reader.WaitToReadAsync(options.CancellationToken).AsTask().GetAwaiter().GetResult())
                {
                    while (channel.Reader.TryRead(out var item))
                    {
                        options.CancellationToken.ThrowIfCancellationRequested();
                        options.OnCurrentFileChanged?.Invoke(item.FileName);

                        if (item.IsBios)
                        {
                            emitCandidate(BuildBiosCandidate(item.FilePath, item.FileName, item.Size, context));
                            continue;
                        }

                        var entryContext = CreateChildContext(context, item.Hashes, options.AllowDiscConversionVerification);
                        emitCandidate(IdentifyFile(item.FilePath, entryContext));
                    }
                }
            }
            finally
            {
                linkedCts.Cancel();
                try
                {
                    Task.WaitAll(workers);
                }
                catch (AggregateException)
                {
                    // Errors captured in firstError or propagated by channel completion
                }
            }

            options.CancellationToken.ThrowIfCancellationRequested();
            if (firstError != null)
            {
                throw firstError;
            }
        }

        private static RomIntakeContext CreateChildContext(
            RomIntakeContext context,
            Dictionary<string, string> entryHashes,
            bool allowDiscConversion)
        {
            return new RomIntakeContext
            {
                PreferredPlatform = context.PreferredPlatform,
                PrecomputedHashes = entryHashes,
                CheckLibraryDuplicates = context.CheckLibraryDuplicates,
                AllowBackfillLibraryHash = false,
                AllowDiscConversionVerification = allowDiscConversion,
                TreatNullDatCacheAsVerified = context.TreatNullDatCacheAsVerified,
                SeenBatchHashesBySlug = context.SeenBatchHashesBySlug,
                ExistingHashesByPlatform = context.ExistingHashesByPlatform,
                LibraryFilesByPlatformCache = context.LibraryFilesByPlatformCache,
                LibraryFileByHashCache = context.LibraryFileByHashCache,
                PlatformsBySlugCache = context.PlatformsBySlugCache,
                GamesByPlatformCache = context.GamesByPlatformCache,
                GameIndexByPlatformCache = context.GameIndexByPlatformCache,
                DatFileByIdCache = context.DatFileByIdCache,
                AllNonChdDatEntriesHaveCrc32 = context.AllNonChdDatEntriesHaveCrc32
            };
        }

        private int StreamArchiveCandidates(
            string archivePath,
            RomIntakeScanOptions options,
            RomIntakeContext context,
            ref int totalDiscovered,
            Action<RomIntakeCandidate> emitCandidate)
        {
            context.PlatformsBySlugCache ??= BuildPlatformsBySlugCache();
            var ext = Path.GetExtension(archivePath)?.ToLowerInvariant() ?? string.Empty;
            var emitted = 0;

            if (ext == ".zip")
            {
                try
                {
                    return StreamZipArchiveCandidates(archivePath, options, context, ref totalDiscovered, emitCandidate);
                }
                catch (InvalidDataException)
                {
                    // Fall through to SharpCompress for Deflate64 / LZMA / BZip2 / ZIP64 variants
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    _logger.Debug(ex, "Failed to stream zip archive '{0}'; falling back to single-file identification", archivePath);
                    options.OnCurrentFileChanged?.Invoke(Path.GetFileName(archivePath));
                    emitCandidate(IdentifyFile(archivePath, context));
                    return 1;
                }
            }

            if (ext is ".7z" or ".rar")
            {
                var nativeCount = TryStreamNativeSevenZipArchive(archivePath, options, context, ref totalDiscovered, emitCandidate);
                if (nativeCount.HasValue)
                {
                    return nativeCount.Value;
                }
            }

            var sharpCount = TryStreamSharpCompressArchive(archivePath, options, context, ref totalDiscovered, emitCandidate);
            if (sharpCount.HasValue)
            {
                return sharpCount.Value;
            }

            options.OnCurrentFileChanged?.Invoke(Path.GetFileName(archivePath));
            emitCandidate(IdentifyFile(archivePath, context));
            emitted++;
            return emitted;
        }

        private int StreamZipArchiveCandidates(
            string archivePath,
            RomIntakeScanOptions options,
            RomIntakeContext context,
            ref int totalDiscovered,
            Action<RomIntakeCandidate> emitCandidate)
        {
            var validExtensions = MediaFileExtensions.RomExtensions;
            var archiveName = Path.GetFileName(archivePath);
            var canSkipUnmatchedByCrc32 = CanSkipUnmatchedZipByCrc32(context);
            var emitted = 0;

            using var zipArchive = ZipFile.OpenRead(archivePath);
            var sheetDirsInArchive = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var filteredEntries = new List<(ZipArchiveEntry Entry, string EntryKey, string EntryName, string EntryExt, string EntryDir)>();

            foreach (var entry in zipArchive.Entries)
            {
                if (entry.FullName.EndsWith("/") || entry.FullName.EndsWith("\\"))
                {
                    continue;
                }

                var entryKey = ArchiveRepackService.NormalizeArchiveEntryPath(entry.FullName);
                var entryName = Path.GetFileName(entryKey);
                var entryExt = Path.GetExtension(entryName);
                if (string.IsNullOrWhiteSpace(entryName) ||
                    entryName.StartsWith("._", StringComparison.Ordinal) ||
                    ArchiveRepackService.IsJunkEntry(entryKey, entryName) ||
                    ArchiveRepackService.IsNonRomArchiveJunkFile(entryKey) ||
                    ArchiveIntakeExtractor.ShouldSkipExtractedExtension(entryExt, options.UserRejectedExtensions))
                {
                    continue;
                }

                var entryDir = GetArchiveEntryDirectory(entryKey);
                if (DiscSheetHelper.IsDiscSheetExtension(entryExt))
                {
                    sheetDirsInArchive.Add(entryDir);
                }

                filteredEntries.Add((entry, entryKey, entryName, entryExt, entryDir));
            }

            var regularEntries = new List<(ZipArchiveEntry Entry, string EntryKey, string EntryName, string EntryExt, string EntryDir)>();
            var discDirEntries = new Dictionary<string, List<(ZipArchiveEntry Entry, string EntryKey, string EntryName, string EntryExt)>>(StringComparer.OrdinalIgnoreCase);
            var eligibleCount = 0;

            foreach (var item in filteredEntries)
            {
                if (sheetDirsInArchive.Contains(item.EntryDir) &&
                    (DiscSheetHelper.IsCompanionTrackExtension(item.EntryExt) || DiscSheetHelper.IsDiscSheetExtension(item.EntryExt)))
                {
                    if (!discDirEntries.TryGetValue(item.EntryDir, out var list))
                    {
                        list = new List<(ZipArchiveEntry, string, string, string)>();
                        discDirEntries[item.EntryDir] = list;
                    }

                    list.Add((item.Entry, item.EntryKey, item.EntryName, item.EntryExt));
                    if (DiscSheetHelper.IsDiscSheetExtension(item.EntryExt))
                    {
                        eligibleCount++;
                    }

                    continue;
                }

                if (IsBiosFile(item.EntryName, item.EntryKey))
                {
                    if (options.IncludeBios)
                    {
                        regularEntries.Add(item);
                        eligibleCount++;
                    }

                    continue;
                }

                if (validExtensions.Contains(item.EntryExt) || item.EntryExt.Equals(".zip", StringComparison.OrdinalIgnoreCase))
                {
                    regularEntries.Add(item);
                    eligibleCount++;
                }
            }

            if (eligibleCount == 0)
            {
                return 0;
            }

            if (eligibleCount > 1)
            {
                totalDiscovered += eligibleCount - 1;
                options.OnTotalDiscoveredChanged?.Invoke(totalDiscovered);
            }

            foreach (var (entry, entryKey, entryName, entryExt, _) in regularEntries)
            {
                options.CancellationToken.ThrowIfCancellationRequested();
                options.OnCurrentFileChanged?.Invoke($"{archiveName} / {entryName}");

                if (IsBiosFile(entryName, entryKey))
                {
                    string biosTempDir = null;
                    try
                    {
                        var biosCandidate = BuildBiosCandidate($"{archivePath}#{entryKey}", entryName, entry.Length, context);
                        biosCandidate.SourceArchivePath = archivePath;
                        biosCandidate.ArchiveEntryPath = entryKey;

                        if (options.ExtractArchiveEntriesForCommit)
                        {
                            biosTempDir = CreateTempIntakeDirectory();
                            var biosTempPath = Path.Combine(biosTempDir, SanitizeTempFileName(entryName));
                            using (var src = entry.Open())
                            using (var dst = File.Create(biosTempPath))
                            {
                                src.CopyTo(dst);
                            }

                            biosCandidate.PreExtractedFilePath = biosTempPath;
                        }

                        emitCandidate(biosCandidate);
                        emitted++;
                    }
                    finally
                    {
                        TryDeleteDirectory(biosTempDir);
                    }

                    continue;
                }

                var isNestedZip = entryExt.Equals(".zip", StringComparison.OrdinalIgnoreCase);
                if (!isNestedZip &&
                    !entryExt.Equals(".chd", StringComparison.OrdinalIgnoreCase) &&
                    entry.Crc32 != 0 &&
                    TryFastSkipZipEntryByHeaderCrc(
                        entryKey,
                        entryName,
                        entry.Length,
                        entry.Crc32.ToString("x8").ToLowerInvariant(),
                        archivePath,
                        canSkipUnmatchedByCrc32,
                        context,
                        out var skippedCandidate))
                {
                    emitCandidate(skippedCandidate);
                    emitted++;
                    continue;
                }

                string entryTempDir = null;
                try
                {
                    var hashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    var entrySize = entry.Length;
                    string tempEntryPath = null;

                    if (options.ExtractArchiveEntriesForCommit)
                    {
                        entryTempDir = CreateTempIntakeDirectory();
                        tempEntryPath = Path.Combine(entryTempDir, SanitizeTempFileName(entryName));

                        if (isNestedZip)
                        {
                            using (var src = entry.Open())
                            using (var dst = File.Create(tempEntryPath))
                            {
                                src.CopyTo(dst);
                            }

                            entrySize = HashNestedZipFile(tempEntryPath, validExtensions, hashes, entryKey, archivePath, entrySize, options.CancellationToken);
                        }
                        else
                        {
                            using var src = entry.Open();
                            using var dst = File.Create(tempEntryPath);
                            entrySize = RomStreamHasher.CopyAndComputeStreamHashes(src, dst, hashes, computeCrc32: true, computeSha256: true, options.CancellationToken);
                        }
                    }
                    else
                    {
                        using var stream = entry.Open();
                        if (isNestedZip)
                        {
                            entrySize = HashNestedZipStream(stream, validExtensions, hashes, entryKey, archivePath, entrySize);
                        }
                        else
                        {
                            RomStreamHasher.ComputeStreamHashes(stream, hashes, computeCrc32: true, computeSha256: true);
                        }
                    }

                    var candidate = IdentifyFile(entryKey, CreateChildContext(context, hashes, allowDiscConversion: false));
                    candidate.FilePath = $"{archivePath}#{entryKey}";
                    candidate.SourceArchivePath = archivePath;
                    candidate.ArchiveEntryPath = entryKey;
                    candidate.FileName = entryName;
                    candidate.Size = entrySize;
                    candidate.PreExtractedFilePath = tempEntryPath;
                    emitCandidate(candidate);
                    emitted++;
                }
                finally
                {
                    TryDeleteDirectory(entryTempDir);
                }
            }

            foreach (var (sheetDir, dirEntries) in discDirEntries)
            {
                options.CancellationToken.ThrowIfCancellationRequested();
                emitted += ProcessZipDiscSheetDirectory(archivePath, archiveName, sheetDir, dirEntries, options, context, emitCandidate);
            }

            return emitted;
        }

        private int ProcessZipDiscSheetDirectory(
            string archivePath,
            string archiveName,
            string sheetDir,
            List<(ZipArchiveEntry Entry, string EntryKey, string EntryName, string EntryExt)> dirEntries,
            RomIntakeScanOptions options,
            RomIntakeContext context,
            Action<RomIntakeCandidate> emitCandidate)
        {
            var emitted = 0;
            string discTempDir = null;

            try
            {
                var trackHashesByName = new Dictionary<string, (Dictionary<string, string> Hashes, long Size)>(StringComparer.OrdinalIgnoreCase);
                var totalTrackSize = 0L;
                var sheetItems = new List<(string EntryKey, string EntryName, long SheetSize, List<string> TrackRefs, Dictionary<string, string> FallbackHashes, string TempPath)>();

                if (options.ExtractArchiveEntriesForCommit)
                {
                    discTempDir = CreateTempIntakeDirectory();
                }

                foreach (var (entry, entryKey, entryName, entryExt) in dirEntries)
                {
                    options.CancellationToken.ThrowIfCancellationRequested();

                    if (DiscSheetHelper.IsCompanionTrackExtension(entryExt))
                    {
                        var trackHashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                        var trackSize = entry.Length;
                        var isDataTrackCandidate = entryExt.ToLowerInvariant() is ".bin" or ".img" or ".iso" or ".raw" or ".mdf";

                        using var trackStream = entry.Open();
                        if (options.ExtractArchiveEntriesForCommit)
                        {
                            var trackTempPath = Path.Combine(discTempDir, SanitizeTempFileName(entryName));
                            using var dst = File.Create(trackTempPath);
                            if (isDataTrackCandidate)
                            {
                                trackSize = RomStreamHasher.CopyAndComputeStreamHashes(trackStream, dst, trackHashes, computeCrc32: true, computeSha256: true, options.CancellationToken);
                            }
                            else
                            {
                                trackStream.CopyTo(dst);
                                trackSize = dst.Length;
                            }
                        }
                        else if (isDataTrackCandidate)
                        {
                            RomStreamHasher.ComputeStreamHashes(trackStream, trackHashes, computeCrc32: true, computeSha256: true);
                        }

                        trackHashesByName[entryName] = (trackHashes, trackSize);
                        totalTrackSize += trackSize;
                        continue;
                    }

                    var sheetHashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    var trackRefs = new List<string>();
                    long sheetSize;
                    string tempSheetPath = null;

                    using (var stream = entry.Open())
                    using (var memStream = new MemoryStream())
                    {
                        stream.CopyTo(memStream);
                        sheetSize = memStream.Length;
                        memStream.Position = 0;
                        RomStreamHasher.ComputeStreamHashes(memStream, sheetHashes, computeCrc32: true, computeSha256: true);

                        if (sheetSize <= 512 * 1024)
                        {
                            var sheetText = System.Text.Encoding.UTF8.GetString(memStream.ToArray());
                            trackRefs = DiscSheetHelper.ParseTrackReferencesFromText(entryExt, entryName, sheetText);
                        }

                        if (options.ExtractArchiveEntriesForCommit)
                        {
                            tempSheetPath = Path.Combine(discTempDir, SanitizeTempFileName(entryName));
                            File.WriteAllBytes(tempSheetPath, memStream.ToArray());
                        }
                    }

                    sheetItems.Add((entryKey, entryName, sheetSize, trackRefs, sheetHashes, tempSheetPath));
                }

                foreach (var (entryKey, entryName, sheetSize, trackRefs, fallbackHashes, tempSheetPath) in sheetItems)
                {
                    options.CancellationToken.ThrowIfCancellationRequested();
                    options.OnCurrentFileChanged?.Invoke($"{archiveName} / {entryName}");

                    var selectedHashes = SelectBestDiscTrackHashes(trackRefs, trackHashesByName, fallbackHashes);
                    var candidate = IdentifyFile(entryKey, CreateChildContext(context, selectedHashes, allowDiscConversion: false));
                    candidate.FilePath = $"{archivePath}#{entryKey}";
                    candidate.SourceArchivePath = archivePath;
                    candidate.ArchiveEntryPath = entryKey;
                    candidate.FileName = entryName;
                    candidate.Size = sheetSize + totalTrackSize;
                    candidate.PreExtractedFilePath = tempSheetPath;
                    emitCandidate(candidate);
                    emitted++;
                }
            }
            finally
            {
                TryDeleteDirectory(discTempDir);
            }

            return emitted;
        }

        private int? TryStreamNativeSevenZipArchive(
            string archivePath,
            RomIntakeScanOptions options,
            RomIntakeContext context,
            ref int totalDiscovered,
            Action<RomIntakeCandidate> emitCandidate)
        {
            var tempArchiveDir = CreateTempIntakeDirectory();
            try
            {
                if (!ArchiveRepackService.TryExtractArchiveWithNativeSevenZip(archivePath, tempArchiveDir, options.CancellationToken))
                {
                    return null;
                }

                var extractedFiles = Directory.GetFiles(tempArchiveDir, "*", SearchOption.AllDirectories);
                var companionTrackFiles = DiscSheetHelper.FindCompanionTrackFiles(extractedFiles);
                var allExtractedSet = new HashSet<string>(extractedFiles, StringComparer.OrdinalIgnoreCase);
                var validExtensions = MediaFileExtensions.RomExtensions;
                var archiveName = Path.GetFileName(archivePath);
                var eligibleFiles = new List<(string FullPath, string RelativeKey, string FileName, bool IsBios)>();

                foreach (var extractedFile in extractedFiles)
                {
                    var relativeKey = ArchiveRepackService.NormalizeArchiveEntryPath(Path.GetRelativePath(tempArchiveDir, extractedFile));
                    var entryName = Path.GetFileName(relativeKey);
                    var entryExt = Path.GetExtension(entryName);

                    if (string.IsNullOrWhiteSpace(entryName) ||
                        entryName.StartsWith("._", StringComparison.Ordinal) ||
                        ArchiveRepackService.IsJunkEntry(relativeKey, entryName) ||
                        ArchiveRepackService.IsNonRomArchiveJunkFile(relativeKey) ||
                        ArchiveIntakeExtractor.ShouldSkipExtractedExtension(entryExt, options.UserRejectedExtensions) ||
                        ArchiveIntakeExtractor.IsSecondaryMultiPartRar(extractedFile, allExtractedSet))
                    {
                        continue;
                    }

                    if (IsBiosFile(entryName, relativeKey))
                    {
                        if (options.IncludeBios)
                        {
                            eligibleFiles.Add((extractedFile, relativeKey, entryName, true));
                        }

                        continue;
                    }

                    if (companionTrackFiles.Contains(extractedFile))
                    {
                        continue;
                    }

                    if (!validExtensions.Contains(entryExt) &&
                        !ArchiveRepackService.IsArchiveExtension(entryExt) &&
                        !DiscSheetHelper.IsDiscSheetExtension(entryExt))
                    {
                        continue;
                    }

                    eligibleFiles.Add((extractedFile, relativeKey, entryName, false));
                }

                if (eligibleFiles.Count > 1)
                {
                    totalDiscovered += eligibleFiles.Count - 1;
                    options.OnTotalDiscoveredChanged?.Invoke(totalDiscovered);
                }

                var emitted = 0;
                foreach (var (extractedFile, relativeKey, entryName, isBios) in eligibleFiles)
                {
                    options.CancellationToken.ThrowIfCancellationRequested();
                    options.OnCurrentFileChanged?.Invoke($"{archiveName} / {entryName}");

                    if (isBios)
                    {
                        var biosCandidate = BuildBiosCandidate($"{archivePath}#{relativeKey}", entryName, GetSafeFileSize(extractedFile), context);
                        biosCandidate.SourceArchivePath = archivePath;
                        biosCandidate.ArchiveEntryPath = relativeKey;
                        biosCandidate.PreExtractedFilePath = options.ExtractArchiveEntriesForCommit ? extractedFile : null;
                        emitCandidate(biosCandidate);
                        emitted++;
                        continue;
                    }

                    var hashes = UnmanagedDiskScanner.ComputeFileOrArchiveHashes(
                        extractedFile,
                        validExtensions,
                        _datCacheService,
                        _logger,
                        _discCompressionService,
                        _fileHashCacheService,
                        _chdCacheService);

                    var candidate = IdentifyFile(relativeKey, CreateChildContext(context, hashes, allowDiscConversion: false));
                    candidate.FilePath = $"{archivePath}#{relativeKey}";
                    candidate.SourceArchivePath = archivePath;
                    candidate.ArchiveEntryPath = relativeKey;
                    candidate.FileName = entryName;
                    candidate.Size = GetSafeFileSize(extractedFile);
                    candidate.PreExtractedFilePath = options.ExtractArchiveEntriesForCommit ? extractedFile : null;
                    emitCandidate(candidate);
                    emitted++;
                }

                return emitted;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.Debug(ex, "Native 7z streaming extraction failed for '{0}'; falling back to SharpCompress", archivePath);
                return null;
            }
            finally
            {
                TryDeleteDirectory(tempArchiveDir);
            }
        }

        private int? TryStreamSharpCompressArchive(
            string archivePath,
            RomIntakeScanOptions options,
            RomIntakeContext context,
            ref int totalDiscovered,
            Action<RomIntakeCandidate> emitCandidate)
        {
            string tempArchiveDir = null;
            try
            {
                var validExtensions = MediaFileExtensions.RomExtensions;
                var archiveName = Path.GetFileName(archivePath);
                var rawArchiveEntries = ArchiveIntakeExtractor.ListArchiveEntries(archivePath);
                var sheetDirsInArchive = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var eligibleEstimate = 0;

                foreach (var rawEntry in rawArchiveEntries)
                {
                    var normEntry = ArchiveRepackService.NormalizeArchiveEntryPath(rawEntry);
                    var normName = Path.GetFileName(normEntry);
                    var normExt = Path.GetExtension(normName);
                    if (string.IsNullOrWhiteSpace(normName) ||
                        normName.StartsWith("._", StringComparison.Ordinal) ||
                        ArchiveRepackService.IsJunkEntry(normEntry, normName) ||
                        ArchiveRepackService.IsNonRomArchiveJunkFile(normEntry) ||
                        ArchiveIntakeExtractor.ShouldSkipExtractedExtension(normExt, options.UserRejectedExtensions))
                    {
                        continue;
                    }

                    if (DiscSheetHelper.IsDiscSheetExtension(normExt))
                    {
                        sheetDirsInArchive.Add(GetArchiveEntryDirectory(normEntry));
                        eligibleEstimate++;
                    }
                    else if ((IsBiosFile(normName, normEntry) && options.IncludeBios) ||
                             validExtensions.Contains(normExt) ||
                             normExt.Equals(".zip", StringComparison.OrdinalIgnoreCase))
                    {
                        eligibleEstimate++;
                    }
                }

                if (eligibleEstimate > 1)
                {
                    totalDiscovered += eligibleEstimate - 1;
                    options.OnTotalDiscoveredChanged?.Invoke(totalDiscovered);
                }

                if (options.ExtractArchiveEntriesForCommit && sheetDirsInArchive.Count > 0)
                {
                    tempArchiveDir = CreateTempIntakeDirectory();
                }

                var emitted = 0;
                var deferredDiscSheets = new List<(string EntryKey, string EntryName, string EntryDir, long EntrySize, List<string> TrackRefs, Dictionary<string, string> FallbackHashes, string TempPath)>();
                var trackEntriesByDir = new Dictionary<string, Dictionary<string, (Dictionary<string, string> Hashes, long Size)>>(StringComparer.OrdinalIgnoreCase);
                var trackTotalSizeByDir = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);

                ArchiveRepackService.ForEachArchiveEntry(archivePath, (rawKey, openStream) =>
                {
                    options.CancellationToken.ThrowIfCancellationRequested();

                    var entryKey = ArchiveRepackService.NormalizeArchiveEntryPath(rawKey);
                    var entryName = Path.GetFileName(entryKey);
                    var entryExt = Path.GetExtension(entryName);
                    var entryDir = GetArchiveEntryDirectory(entryKey);

                    if (string.IsNullOrWhiteSpace(entryName) ||
                        entryName.StartsWith("._", StringComparison.Ordinal) ||
                        ArchiveRepackService.IsJunkEntry(entryKey, entryName) ||
                        ArchiveRepackService.IsNonRomArchiveJunkFile(entryKey) ||
                        ArchiveIntakeExtractor.ShouldSkipExtractedExtension(entryExt, options.UserRejectedExtensions))
                    {
                        return;
                    }

                    options.OnCurrentFileChanged?.Invoke($"{archiveName} / {entryName}");

                    if (IsBiosFile(entryName, entryKey))
                    {
                        if (!options.IncludeBios)
                        {
                            return;
                        }

                        string biosTempDir = null;
                        try
                        {
                            var biosCandidate = BuildBiosCandidate($"{archivePath}#{entryKey}", entryName, 0, context);
                            biosCandidate.SourceArchivePath = archivePath;
                            biosCandidate.ArchiveEntryPath = entryKey;

                            if (options.ExtractArchiveEntriesForCommit)
                            {
                                biosTempDir = CreateTempIntakeDirectory();
                                var biosTempPath = Path.Combine(biosTempDir, SanitizeTempFileName(entryName));
                                using (var src = openStream())
                                using (var dst = File.Create(biosTempPath))
                                {
                                    src.CopyTo(dst);
                                }

                                biosCandidate.Size = GetSafeFileSize(biosTempPath);
                                biosCandidate.PreExtractedFilePath = biosTempPath;
                            }

                            emitCandidate(biosCandidate);
                            emitted++;
                        }
                        finally
                        {
                            TryDeleteDirectory(biosTempDir);
                        }

                        return;
                    }

                    if (DiscSheetHelper.IsCompanionTrackExtension(entryExt) && sheetDirsInArchive.Contains(entryDir))
                    {
                        var trackHashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                        var trackSize = 0L;
                        var isDataTrackCandidate = entryExt.ToLowerInvariant() is ".bin" or ".img" or ".iso" or ".raw" or ".mdf";

                        using (var trackStream = openStream())
                        {
                            if (options.ExtractArchiveEntriesForCommit && tempArchiveDir != null)
                            {
                                var dirFolder = Path.Combine(tempArchiveDir, RomStreamHasher.ComputeStablePositiveInt32(entryDir).ToString());
                                Directory.CreateDirectory(dirFolder);
                                var trackTempPath = Path.Combine(dirFolder, SanitizeTempFileName(entryName));
                                using var dst = File.Create(trackTempPath);
                                if (isDataTrackCandidate)
                                {
                                    trackSize = RomStreamHasher.CopyAndComputeStreamHashes(trackStream, dst, trackHashes, computeCrc32: true, computeSha256: true, options.CancellationToken);
                                }
                                else
                                {
                                    trackStream.CopyTo(dst);
                                    trackSize = dst.Length;
                                }
                            }
                            else
                            {
                                if (isDataTrackCandidate)
                                {
                                    RomStreamHasher.ComputeStreamHashes(trackStream, trackHashes, computeCrc32: true, computeSha256: true);
                                }

                                if (trackStream.CanSeek)
                                {
                                    trackSize = trackStream.Length;
                                }
                            }
                        }

                        if (!trackEntriesByDir.TryGetValue(entryDir, out var dirTracks))
                        {
                            dirTracks = new Dictionary<string, (Dictionary<string, string>, long)>(StringComparer.OrdinalIgnoreCase);
                            trackEntriesByDir[entryDir] = dirTracks;
                        }

                        dirTracks[entryName] = (trackHashes, trackSize);
                        trackTotalSizeByDir[entryDir] = trackTotalSizeByDir.GetValueOrDefault(entryDir) + trackSize;
                        return;
                    }

                    if (DiscSheetHelper.IsDiscSheetExtension(entryExt))
                    {
                        var sheetHashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                        long sheetSize;
                        var trackRefs = new List<string>();
                        string tempSheetPath = null;

                        using (var stream = openStream())
                        using (var memStream = new MemoryStream())
                        {
                            stream.CopyTo(memStream);
                            sheetSize = memStream.Length;
                            memStream.Position = 0;
                            RomStreamHasher.ComputeStreamHashes(memStream, sheetHashes, computeCrc32: true, computeSha256: true);

                            if (sheetSize <= 512 * 1024)
                            {
                                var sheetText = System.Text.Encoding.UTF8.GetString(memStream.ToArray());
                                trackRefs = DiscSheetHelper.ParseTrackReferencesFromText(entryExt, entryName, sheetText);
                            }

                            if (options.ExtractArchiveEntriesForCommit && tempArchiveDir != null)
                            {
                                var dirFolder = Path.Combine(tempArchiveDir, RomStreamHasher.ComputeStablePositiveInt32(entryDir).ToString());
                                Directory.CreateDirectory(dirFolder);
                                tempSheetPath = Path.Combine(dirFolder, SanitizeTempFileName(entryName));
                                File.WriteAllBytes(tempSheetPath, memStream.ToArray());
                            }
                        }

                        deferredDiscSheets.Add((entryKey, entryName, entryDir, sheetSize, trackRefs, sheetHashes, tempSheetPath));
                        return;
                    }

                    if (!validExtensions.Contains(entryExt) && !entryExt.Equals(".zip", StringComparison.OrdinalIgnoreCase))
                    {
                        return;
                    }

                    string entryTempDir = null;
                    try
                    {
                        var hashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                        long entrySize = 0;
                        string tempEntryPath = null;
                        var isNestedZip = entryExt.Equals(".zip", StringComparison.OrdinalIgnoreCase);

                        if (options.ExtractArchiveEntriesForCommit)
                        {
                            entryTempDir = CreateTempIntakeDirectory();
                            tempEntryPath = Path.Combine(entryTempDir, SanitizeTempFileName(entryName));

                            using (var stream = openStream())
                            using (var dst = File.Create(tempEntryPath))
                            {
                                if (isNestedZip)
                                {
                                    stream.CopyTo(dst);
                                    entrySize = dst.Length;
                                }
                                else
                                {
                                    entrySize = RomStreamHasher.CopyAndComputeStreamHashes(stream, dst, hashes, computeCrc32: true, computeSha256: true, options.CancellationToken);
                                }
                            }

                            if (isNestedZip)
                            {
                                entrySize = HashNestedZipFile(tempEntryPath, validExtensions, hashes, entryKey, archivePath, entrySize, options.CancellationToken);
                            }
                        }
                        else
                        {
                            using var stream = openStream();
                            if (isNestedZip)
                            {
                                entrySize = HashNestedZipStream(stream, validExtensions, hashes, entryKey, archivePath, 0);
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

                        var candidate = IdentifyFile(entryKey, CreateChildContext(context, hashes, allowDiscConversion: false));
                        candidate.FilePath = $"{archivePath}#{entryKey}";
                        candidate.SourceArchivePath = archivePath;
                        candidate.ArchiveEntryPath = entryKey;
                        candidate.FileName = entryName;
                        candidate.Size = entrySize;
                        candidate.PreExtractedFilePath = tempEntryPath;
                        emitCandidate(candidate);
                        emitted++;
                    }
                    finally
                    {
                        TryDeleteDirectory(entryTempDir);
                    }
                });

                foreach (var (entryKey, entryName, entryDir, sheetSize, trackRefs, fallbackHashes, tempSheetPath) in deferredDiscSheets)
                {
                    options.CancellationToken.ThrowIfCancellationRequested();
                    trackEntriesByDir.TryGetValue(entryDir, out var dirTracks);
                    var selectedHashes = SelectBestDiscTrackHashes(trackRefs, dirTracks, fallbackHashes);
                    var effectiveSize = sheetSize + trackTotalSizeByDir.GetValueOrDefault(entryDir);

                    var candidate = IdentifyFile(entryKey, CreateChildContext(context, selectedHashes, allowDiscConversion: false));
                    candidate.FilePath = $"{archivePath}#{entryKey}";
                    candidate.SourceArchivePath = archivePath;
                    candidate.ArchiveEntryPath = entryKey;
                    candidate.FileName = entryName;
                    candidate.Size = effectiveSize;
                    candidate.PreExtractedFilePath = tempSheetPath;
                    emitCandidate(candidate);
                    emitted++;
                }

                return emitted;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.Debug(ex, "Failed to inspect archive '{0}' in memory; falling back to single-file identification", archivePath);
                return null;
            }
            finally
            {
                TryDeleteDirectory(tempArchiveDir);
            }
        }

        private bool CanSkipUnmatchedZipByCrc32(RomIntakeContext context)
        {
            if (context.AllNonChdDatEntriesHaveCrc32.HasValue)
            {
                return context.AllNonChdDatEntriesHaveCrc32.Value;
            }

            if (_datCacheService == null)
            {
                context.AllNonChdDatEntriesHaveCrc32 = false;
                return false;
            }

            try
            {
                var stats = _datCacheService.GetDatFileEntryStats();
                var canSkip = stats != null &&
                              stats.Count > 0 &&
                              stats.Sum(s => s.TotalEntries) > 0 &&
                              stats.All(s => s.TotalEntries == 0 || s.Crc32Count + s.ChdSha1Count >= s.TotalEntries);
                context.AllNonChdDatEntriesHaveCrc32 = canSkip;
                return canSkip;
            }
            catch (Exception ex)
            {
                _logger.Trace(ex, "Unable to inspect DAT CRC32 coverage; disabling CRC32 unverified fast-skip");
                context.AllNonChdDatEntriesHaveCrc32 = false;
                return false;
            }
        }

        private bool TryFastSkipZipEntryByHeaderCrc(
            string entryKey,
            string entryName,
            long entrySize,
            string headerCrc,
            string archivePath,
            bool canSkipUnmatchedByCrc32,
            RomIntakeContext context,
            out RomIntakeCandidate skippedCandidate)
        {
            skippedCandidate = null;
            if (_datCacheService == null || string.IsNullOrWhiteSpace(headerCrc) || headerCrc == "00000000")
            {
                return false;
            }

            var preferredSlug = context.PreferredPlatform != null
                ? PlatformCompatibilityValidator.NormalizePlatformSlug(context.PreferredPlatform.TitleSlug, context.PreferredPlatform.Title)
                : null;

            var crcMatch = _datCacheService.FindPlatformByHash(headerCrc, preferredPlatformSlug: preferredSlug);
            var headerCheckHashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["CRC32"] = headerCrc,
                ["ROM_NAME"] = entryName
            };
            if (entrySize > 0)
            {
                headerCheckHashes["ROM_SIZE"] = entrySize.ToString();
            }

            if (crcMatch != null && !IsDatMatchCompatibleWithCandidate(crcMatch, entryName, headerCheckHashes, entrySize))
            {
                crcMatch = null;
            }

            if (!RomHashHelper.IsMeaningfulDatMatch(crcMatch?.DatEntry))
            {
                if (canSkipUnmatchedByCrc32 &&
                    (context.LibraryFileByHashCache == null || !context.LibraryFileByHashCache.ContainsKey(headerCrc)))
                {
                    skippedCandidate = new RomIntakeCandidate
                    {
                        FilePath = $"{archivePath}#{entryKey}",
                        SourceArchivePath = archivePath,
                        ArchiveEntryPath = entryKey,
                        FileName = entryName,
                        Size = entrySize,
                        Crc32 = headerCrc,
                        Hashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["CRC32"] = headerCrc },
                        Status = RomIntakeStatus.Unverified,
                        Reason = "No verified DAT hash match found (ZIP CRC32 pre-check)"
                    };
                    return true;
                }

                return false;
            }

            var minimalHashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["CRC32"] = headerCrc
            };
            if (!string.IsNullOrWhiteSpace(crcMatch.DatEntry.Sha1))
            {
                minimalHashes["SHA-1"] = crcMatch.DatEntry.Sha1.Trim().ToLowerInvariant();
            }

            if (!string.IsNullOrWhiteSpace(crcMatch.DatEntry.Md5))
            {
                minimalHashes["MD5"] = crcMatch.DatEntry.Md5.Trim().ToLowerInvariant();
            }

            if (!string.IsNullOrWhiteSpace(crcMatch.DatEntry.Sha256))
            {
                minimalHashes["SHA-256"] = crcMatch.DatEntry.Sha256.Trim().ToLowerInvariant();
            }

            var rawSlug = crcMatch.PlatformSlug ?? crcMatch.DatFile?.Name;
            var normalizedSlug = PlatformCompatibilityValidator.NormalizePlatformSlug(rawSlug, crcMatch.DatFile?.Name);
            var slug = !string.IsNullOrWhiteSpace(normalizedSlug) ? normalizedSlug : rawSlug;

            var platformsBySlug = context.PlatformsBySlugCache ?? BuildPlatformsBySlugCache();
            Platform existingPlatform = null;
            if (!string.IsNullOrWhiteSpace(rawSlug))
            {
                platformsBySlug.TryGetValue(rawSlug, out existingPlatform);
            }

            if (existingPlatform == null && !string.IsNullOrWhiteSpace(slug))
            {
                platformsBySlug.TryGetValue(slug, out existingPlatform);
            }

            var platformName = existingPlatform?.Title ?? crcMatch.DatFile?.Name ?? slug;
            var platformCatalogId = existingPlatform?.CatalogId ?? 0;
            if (GameCatalogProxy.TryResolveBuiltInPlatform(0, slug, null, out var builtIn))
            {
                platformName = existingPlatform?.Title ?? builtIn.Name;
                platformCatalogId = builtIn.CatalogId;
                slug = builtIn.Slug;
                existingPlatform ??= platformsBySlug.TryGetValue(slug, out var byBuiltInSlug) ? byBuiltInSlug : null;
            }

            var isDuplicate = false;
            RomFile dupLibFile = null;
            if (context.CheckLibraryDuplicates)
            {
                dupLibFile = FindMatchingLibraryFileForContext(entryKey, entrySize, minimalHashes, context);
                isDuplicate = dupLibFile != null;

                if (!isDuplicate && existingPlatform != null)
                {
                    var libHashes = RomHashHelper.GetExistingPlatformHashes(_mediaFileService, existingPlatform.Id, context.ExistingHashesByPlatform);
                    isDuplicate = RomHashHelper.MatchesHashSet(minimalHashes, libHashes);
                }

                if (!isDuplicate &&
                    !string.IsNullOrWhiteSpace(slug) &&
                    context.SeenBatchHashesBySlug.TryGetValue(slug, out var batchSet))
                {
                    isDuplicate = RomHashHelper.MatchesHashSet(minimalHashes, batchSet);
                }

                if (!isDuplicate && existingPlatform != null && _gameService != null)
                {
                    if (!context.GameIndexByPlatformCache.TryGetValue(existingPlatform.Id, out var gameIndex))
                    {
                        if (!context.GamesByPlatformCache.TryGetValue(existingPlatform.Id, out var games))
                        {
                            games = _gameService.GetEpisodeBySeries(existingPlatform.Id) ?? new List<Game>();
                            context.GamesByPlatformCache[existingPlatform.Id] = games;
                        }

                        gameIndex = PlatformGameIndex.Build(games);
                        context.GameIndexByPlatformCache[existingPlatform.Id] = gameIndex;
                    }

                    var probeCandidate = new RomIntakeCandidate
                    {
                        FileName = entryName,
                        Crc32 = headerCrc,
                        Sha1 = crcMatch.DatEntry.Sha1,
                        Md5 = crcMatch.DatEntry.Md5,
                        Sha256 = crcMatch.DatEntry.Sha256
                    };
                    var matchedGame = ResolveMatchedGame(probeCandidate, crcMatch, existingPlatform, gameIndex, context);
                    isDuplicate = matchedGame != null && matchedGame.HasFile;
                }
            }

            if (!isDuplicate)
            {
                return false;
            }

            skippedCandidate = new RomIntakeCandidate
            {
                FilePath = $"{archivePath}#{entryKey}",
                SourceArchivePath = archivePath,
                ArchiveEntryPath = entryKey,
                FileName = entryName,
                Size = entrySize,
                Hashes = minimalHashes,
                Crc32 = headerCrc,
                Sha1 = crcMatch.DatEntry.Sha1,
                Md5 = crcMatch.DatEntry.Md5,
                Sha256 = crcMatch.DatEntry.Sha256,
                DatEntry = crcMatch.DatEntry,
                DatFileName = crcMatch.DatFile?.Name,
                PlatformSlug = slug,
                PlatformName = platformName,
                PlatformCatalogId = platformCatalogId,
                ExistingPlatform = existingPlatform,
                DuplicateLibraryFile = dupLibFile,
                GameName = crcMatch.DatEntry.GameName ?? Path.GetFileNameWithoutExtension(entryName),
                RegionFolder = GameCatalogProxy.ResolveCanonicalRegionFolderForRom(
                    entryKey,
                    crcMatch.DatEntry.RomName ?? crcMatch.DatEntry.GameName ?? entryName),
                Status = RomIntakeStatus.Duplicate,
                Reason = "Duplicate of existing or batch ROM (ZIP CRC32 pre-check)"
            };
            return true;
        }

        private long HashNestedZipFile(
            string nestedZipPath,
            HashSet<string> validExtensions,
            Dictionary<string, string> hashes,
            string entryKey,
            string archivePath,
            long fallbackSize,
            CancellationToken cancellationToken)
        {
            try
            {
                using var innerZip = ZipFile.OpenRead(nestedZipPath);
                var innerEntry = innerZip.Entries.FirstOrDefault(e =>
                    !e.FullName.EndsWith("/") &&
                    !e.FullName.EndsWith("\\") &&
                    !ArchiveRepackService.IsJunkEntry(e.FullName, e.Name) &&
                    validExtensions.Contains(Path.GetExtension(e.Name)));

                if (innerEntry == null)
                {
                    return fallbackSize;
                }

                using var innerStream = innerEntry.Open();
                RomStreamHasher.CopyAndComputeStreamHashes(innerStream, null, hashes, computeCrc32: true, computeSha256: true, cancellationToken);
                return innerEntry.Length;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.Trace(ex, "Unable to inspect nested zip entry '{0}' inside '{1}'", entryKey, archivePath);
                hashes["CORRUPT_ARCHIVE"] = "true";
                return fallbackSize;
            }
        }

        private long HashNestedZipStream(
            Stream stream,
            HashSet<string> validExtensions,
            Dictionary<string, string> hashes,
            string entryKey,
            string archivePath,
            long fallbackSize)
        {
            using var memStream = new MemoryStream();
            stream.CopyTo(memStream);
            var size = memStream.Length > 0 ? memStream.Length : fallbackSize;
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
                    return size;
                }

                using var innerStream = innerEntry.Open();
                RomStreamHasher.ComputeStreamHashes(innerStream, hashes, computeCrc32: true, computeSha256: true);
                return innerEntry.Length;
            }
            catch (Exception ex)
            {
                _logger.Trace(ex, "Unable to inspect nested zip entry '{0}' inside '{1}'", entryKey, archivePath);
                hashes["CORRUPT_ARCHIVE"] = "true";
                return size;
            }
        }

        private static Dictionary<string, string> SelectBestDiscTrackHashes(
            List<string> trackRefs,
            Dictionary<string, (Dictionary<string, string> Hashes, long Size)> dirTracks,
            Dictionary<string, string> fallbackHashes)
        {
            if (dirTracks == null || dirTracks.Count == 0)
            {
                return fallbackHashes;
            }

            Dictionary<string, string> resolvedHashes = null;
            if (trackRefs != null)
            {
                foreach (var rawRef in trackRefs)
                {
                    var refFileName = Path.GetFileName(rawRef.Replace('\\', '/'));
                    if (!string.IsNullOrWhiteSpace(refFileName) &&
                        dirTracks.TryGetValue(refFileName, out var refTrack) &&
                        RomHashHelper.HasAnyComputedHash(refTrack.Hashes))
                    {
                        resolvedHashes = refTrack.Hashes;
                        break;
                    }
                }
            }

            if (resolvedHashes == null)
            {
                var largestTrack = dirTracks.Values
                    .Where(t => RomHashHelper.HasAnyComputedHash(t.Hashes))
                    .OrderByDescending(t => t.Size)
                    .FirstOrDefault();
                resolvedHashes = largestTrack.Hashes;
            }

            return RomHashHelper.HasAnyComputedHash(resolvedHashes) ? resolvedHashes : fallbackHashes;
        }

        private static string CreateTempIntakeDirectory()
        {
            var dir = Path.Combine(Path.GetTempPath(), "ControllarrIntake", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            return dir;
        }

        private static string SanitizeTempFileName(string entryName)
        {
            var name = Path.GetFileName(entryName);
            return string.IsNullOrWhiteSpace(name) ? Guid.NewGuid().ToString("N") : name;
        }

        private void TryDeleteDirectory(string directoryPath)
        {
            if (string.IsNullOrWhiteSpace(directoryPath) || !Directory.Exists(directoryPath))
            {
                return;
            }

            try
            {
                Directory.Delete(directoryPath, true);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException)
            {
                _logger.Trace(ex, "Unable to clean up intake temp directory '{0}'", directoryPath);
            }
        }

        private static void RecordImportedInBatchContext(
            RomIntakeCandidate candidate,
            Platform targetPlatform,
            RomFile importedFile,
            RomIntakeContext batchContext)
        {
            if (batchContext == null || targetPlatform == null)
            {
                return;
            }

            if (targetPlatform.Id > 0)
            {
                if (!batchContext.ExistingHashesByPlatform.TryGetValue(targetPlatform.Id, out var existingSet))
                {
                    existingSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    batchContext.ExistingHashesByPlatform[targetPlatform.Id] = existingSet;
                }

                RomHashHelper.AddHashesToSet(candidate.Hashes, existingSet);
            }

            if (batchContext.LibraryFileByHashCache != null && candidate.Hashes != null && candidate.Hashes.Count > 0)
            {
                var trackingFile = importedFile ?? new RomFile
                {
                    PlatformId = targetPlatform.Id,
                    ReleaseHash = !string.IsNullOrWhiteSpace(candidate.Sha1) ? candidate.Sha1 : candidate.Crc32,
                    ChdHash = candidate.ChdSha1
                };

                foreach (var key in RomHashHelper.CryptographicHashKeys)
                {
                    if (candidate.Hashes.TryGetValue(key, out var val) && !string.IsNullOrWhiteSpace(val))
                    {
                        batchContext.LibraryFileByHashCache.TryAdd(val.Trim(), trackingFile);
                    }
                }
            }

            if (candidate.MatchedGame != null && candidate.MatchedGame.RomFileId <= 0)
            {
                candidate.MatchedGame.RomFileId = importedFile?.Id > 0 ? importedFile.Id : 1;
            }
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
                var rawBiosPlatform = biosFile.GamePlatform.Trim();
                if (string.Equals(rawBiosPlatform, "gamegear", StringComparison.OrdinalIgnoreCase))
                {
                    rawBiosPlatform = "gg";
                }
                else if (string.Equals(rawBiosPlatform, "sgb", StringComparison.OrdinalIgnoreCase))
                {
                    rawBiosPlatform = "snes";
                }

                var normalizedSlug = PlatformCompatibilityValidator.NormalizePlatformSlug(rawBiosPlatform, rawBiosPlatform);
                if (string.Equals(normalizedSlug, "gamegear", StringComparison.OrdinalIgnoreCase))
                {
                    normalizedSlug = "gg";
                }
                else if (string.Equals(normalizedSlug, "sgb", StringComparison.OrdinalIgnoreCase))
                {
                    normalizedSlug = "snes";
                }

                platformsBySlug.TryGetValue(normalizedSlug, out matchedPlatform);
                if (matchedPlatform == null &&
                    GameCatalogProxy.TryResolveBuiltInPlatform(0, normalizedSlug, null, out var resolvedBiosPlatform))
                {
                    platformsBySlug.TryGetValue(resolvedBiosPlatform.Slug, out matchedPlatform);
                    if (matchedPlatform == null)
                    {
                        biosFile = new BiosFile
                        {
                            GamePlatform = resolvedBiosPlatform.Slug,
                            Description = biosFile.Description,
                            FileName = biosFile.FileName
                        };
                    }
                }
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

            var isBiosHidden = HiddenRegionsHelper.IsBiosHidden(_configService);
            return new RomIntakeCandidate
            {
                FilePath = filePath,
                FileName = fileName,
                Size = size,
                Status = isBiosHidden ? RomIntakeStatus.HiddenRegion : RomIntakeStatus.Bios,
                RegionNumber = GameCatalogProxy.RegionBios,
                PlatformSlug = slug,
                PlatformName = name,
                PlatformCatalogId = catalogId,
                ExistingPlatform = matchedPlatform,
                RegionFolder = "BIOS",
                GameName = biosFile?.Description ?? fileName,
                Reason = isBiosHidden ? "Region 'BIOS' is hidden in Collection Settings" : "Verified BIOS file"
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
            PlatformGameIndex gameIndex = null;
            if (existingPlatform != null && _gameService != null)
            {
                if (!context.GameIndexByPlatformCache.TryGetValue(existingPlatform.Id, out gameIndex))
                {
                    if (!context.GamesByPlatformCache.TryGetValue(existingPlatform.Id, out var games))
                    {
                        games = _gameService.GetEpisodeBySeries(existingPlatform.Id) ?? new List<Game>();
                        context.GamesByPlatformCache[existingPlatform.Id] = games;
                    }

                    gameIndex = PlatformGameIndex.Build(games);
                    context.GameIndexByPlatformCache[existingPlatform.Id] = gameIndex;
                }

                matchedGame = ResolveMatchedGame(candidate, match, existingPlatform, gameIndex, context);
            }

            var resolvedRegion = ResolveCandidateRegionNumber(candidate, match, matchedGame, context);
            candidate.RegionNumber = resolvedRegion;
            if (HiddenRegionsHelper.IsRegionHidden(_configService, resolvedRegion))
            {
                candidate.DatEntry = match.DatEntry;
                candidate.DatFileName = match.DatFile?.Name;
                candidate.PlatformSlug = slug;
                candidate.PlatformName = platformName;
                candidate.PlatformCatalogId = platformCatalogId;
                candidate.ExistingPlatform = existingPlatform;
                candidate.MatchedGame = matchedGame;
                candidate.GameName = match.DatEntry.GameName ?? Path.GetFileNameWithoutExtension(candidate.FileName);
                candidate.RegionFolder = GameCatalogProxy.GetRegionFolderName(resolvedRegion);
                candidate.Status = RomIntakeStatus.HiddenRegion;
                candidate.Reason = $"Region '{GameCatalogProxy.GetRegionDisplayName(resolvedRegion)}' is hidden in Collection Settings";
                return candidate;
            }

            var isDuplicate = false;
            if (context.CheckLibraryDuplicates)
            {
                isDuplicate = candidate.DuplicateLibraryFile != null || (matchedGame != null && matchedGame.HasFile);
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
            if (isDuplicate)
            {
                candidate.Status = RomIntakeStatus.Duplicate;
                candidate.Reason = "Duplicate of existing or batch ROM";
            }
            else if (context.CheckLibraryDuplicates &&
                     existingPlatform != null &&
                     matchedGame == null &&
                     gameIndex != null &&
                     gameIndex.Games.Count > 0)
            {
                candidate.Status = RomIntakeStatus.Unverified;
                candidate.Reason = $"Verified DAT match has no matching game entry in '{existingPlatform.Title}' catalog";
            }
            else
            {
                candidate.Status = RomIntakeStatus.Verified;
                candidate.Reason = "Verified DAT match";
            }

            return candidate;
        }

        private int ResolveCandidateRegionNumber(
            RomIntakeCandidate candidate,
            DatEntryWithPlatform match,
            Game matchedGame,
            RomIntakeContext context)
        {
            if (candidate?.Status == RomIntakeStatus.Bios)
            {
                return GameCatalogProxy.RegionBios;
            }

            if (matchedGame != null)
            {
                return matchedGame.RegionNumber;
            }

            if (match?.DatEntry != null)
            {
                var matchedDatEntry = match.DatEntry;
                var rawFileName = candidate?.FileName ?? string.Empty;
                var fileNameNoExt = Path.GetFileNameWithoutExtension(rawFileName);
                var romName = matchedDatEntry.RomName;
                var datRawName = ResolvePreferredDatRawName(matchedDatEntry);
                var parsedRom = RomParser.ParseRomName(rawFileName);
                var parsedDat = !string.IsNullOrWhiteSpace(datRawName) ? RomParser.ParseRomName(datRawName) : null;
                var bestTitle = !string.IsNullOrWhiteSpace(matchedDatEntry.GameName)
                    ? matchedDatEntry.GameName
                    : (parsedRom?.GameTitle ?? fileNameNoExt);

                var matchedDatFile = match.DatFile;
                if (matchedDatFile == null && matchedDatEntry.DatFileId > 0 && _datCacheService != null && context != null)
                {
                    if (!context.DatFileByIdCache.TryGetValue(matchedDatEntry.DatFileId, out matchedDatFile))
                    {
                        matchedDatFile = _datCacheService.GetDatFileById(matchedDatEntry.DatFileId);
                        context.DatFileByIdCache[matchedDatEntry.DatFileId] = matchedDatFile;
                    }
                }

                var datCategoryOrName = !string.IsNullOrWhiteSpace(matchedDatFile?.Category)
                    ? matchedDatFile.Category
                    : matchedDatFile?.Name;
                var effectiveVerificationSource = string.IsNullOrWhiteSpace(matchedDatEntry.SmdbPath)
                    ? datCategoryOrName
                    : (string.IsNullOrWhiteSpace(datCategoryOrName)
                        ? $"HTGDB | {matchedDatEntry.SmdbPath}"
                        : $"{datCategoryOrName} | {matchedDatEntry.SmdbPath}");

                if (RegionHelper.IsBios(bestTitle, datRawName ?? romName, parsedDat?.DumpTags ?? parsedRom?.DumpTags, effectiveVerificationSource))
                {
                    return GameCatalogProxy.RegionBios;
                }

                return GameCatalogProxy.ClassifyRegionAndCategoryDetailed(
                    datRawName ?? fileNameNoExt,
                    parsedDat,
                    effectiveVerificationSource,
                    allowMagazinesAndBooks: true,
                    explicitDatRegion: matchedDatEntry.Region,
                    out _);
            }

            return candidate?.RegionFolder?.Trim().ToUpperInvariant() switch
            {
                "BIOS" => GameCatalogProxy.RegionBios,
                "US" => GameCatalogProxy.RegionUsa,
                "EUR" => GameCatalogProxy.RegionEurope,
                "JPN" => GameCatalogProxy.RegionJapan,
                "UNLICENSED" => GameCatalogProxy.RegionUnlicensed,
                "AFTERMARKET & HOMEBREW" => GameCatalogProxy.RegionAftermarketAndHomebrew,
                "ROM HACKS" => GameCatalogProxy.RegionRomHacks,
                "UTILITIES" => GameCatalogProxy.RegionUtilities,
                "MISCELLANEOUS" => GameCatalogProxy.RegionBooksMagazinesAndSamplers,
                "TRANSLATIONS" => GameCatalogProxy.RegionTranslations,
                _ => GameCatalogProxy.RegionOtherRegions
            };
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
                if (!DiscSheetHelper.TryValidateOrRepairDiscSheet(sourcePath, out var failureReason))
                {
                    throw new InvalidDataException(failureReason);
                }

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
            else
            {
                var sourceDir = Path.GetDirectoryName(sourcePath) ?? string.Empty;
                var destDir = Path.GetDirectoryName(destPath) ?? string.Empty;
                foreach (var companionPath in DiscSheetHelper.ResolveRomCompanionFiles(sourcePath))
                {
                    if (_diskProvider.FileExists(companionPath))
                    {
                        var rel = Path.GetRelativePath(sourceDir, companionPath);
                        filesToTransfer.Add((companionPath, Path.Combine(destDir, rel)));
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

        private RomFile FindMatchingLibraryFileForContext(
            string filePath,
            long fileSize,
            Dictionary<string, string> hashes,
            RomIntakeContext context)
        {
            if (context.AllowBackfillLibraryHash)
            {
                return FindMatchingLibraryFile(
                    filePath,
                    fileSize,
                    hashes,
                    allowDiskBackfill: true,
                    context.LibraryFilesByPlatformCache);
            }

            if (_mediaFileService == null || hashes == null || hashes.Count == 0)
            {
                return null;
            }

            EnsureLibraryFileByHashCacheLoaded(context);

            if (context.LibraryFileByHashCache.Count == 0)
            {
                return null;
            }

            foreach (var key in new[] { "SHA-256", "SHA-1", "MD5", "CRC32", "CHD-SHA1" })
            {
                if (hashes.TryGetValue(key, out var val) &&
                    !string.IsNullOrWhiteSpace(val) &&
                    context.LibraryFileByHashCache.TryGetValue(val.Trim(), out var match))
                {
                    return match;
                }
            }

            return null;
        }

        private void EnsureLibraryFileByHashCacheLoaded(RomIntakeContext context)
        {
            if (_mediaFileService == null || context.LibraryFileByHashCache != null)
            {
                return;
            }

            context.LibraryFileByHashCache = new Dictionary<string, RomFile>(StringComparer.OrdinalIgnoreCase);
            context.PlatformsBySlugCache ??= BuildPlatformsBySlugCache();

            var platformIds = context.PlatformsBySlugCache.Values
                .Where(p => p != null && p.Id > 0)
                .Select(p => p.Id)
                .Distinct()
                .ToList();

            if (platformIds.Count > 0)
            {
                var libraryFiles = _mediaFileService.GetFilesBySeriesIds(platformIds);
                if (libraryFiles != null)
                {
                    foreach (var rf in libraryFiles)
                    {
                        if (rf == null)
                        {
                            continue;
                        }

                        if (!string.IsNullOrWhiteSpace(rf.ReleaseHash))
                        {
                            context.LibraryFileByHashCache.TryAdd(rf.ReleaseHash.Trim(), rf);
                        }

                        if (!string.IsNullOrWhiteSpace(rf.ChdHash))
                        {
                            context.LibraryFileByHashCache.TryAdd(rf.ChdHash.Trim(), rf);
                        }
                    }
                }
            }
        }

        private static bool IsDuplicateImportResult(ImportResult importResult)
        {
            if (importResult == null)
            {
                return false;
            }

            if (importResult.ImportDecision?.Rejections?.Any(rej =>
                rej.Reason is ImportRejectionReason.DuplicateLibraryHash or ImportRejectionReason.GameAlreadyImported) == true)
            {
                return true;
            }

            return importResult.Errors?.Any(err =>
                !string.IsNullOrWhiteSpace(err) &&
                (err.Contains("already been imported", StringComparison.OrdinalIgnoreCase) ||
                 err.Contains("matching hash", StringComparison.OrdinalIgnoreCase))) == true;
        }

        private static string GetArchiveEntryDirectory(string normalizedEntryKey)
        {
            if (string.IsNullOrWhiteSpace(normalizedEntryKey))
            {
                return string.Empty;
            }

            var lastSlash = normalizedEntryKey.LastIndexOf('/');
            return lastSlash > 0 ? normalizedEntryKey.Substring(0, lastSlash) : string.Empty;
        }

        private long GetSafeFileSize(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath) || _diskProvider == null || !Path.IsPathRooted(filePath))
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

        private static bool IsCrc32OnlyDatEntry(DatEntry entry)
        {
            return entry != null &&
                   !string.IsNullOrWhiteSpace(entry.Crc32) &&
                   string.IsNullOrWhiteSpace(entry.Sha256) &&
                   string.IsNullOrWhiteSpace(entry.Sha1) &&
                   string.IsNullOrWhiteSpace(entry.Md5) &&
                   string.IsNullOrWhiteSpace(entry.ChdSha1);
        }

        private DatEntryWithPlatform BuildFallbackDatMatch(
            DatEntry entry,
            string preferredSlug,
            Platform preferredPlatform,
            RomIntakeContext context)
        {
            DatFile datFile = null;
            string resolvedSlug = null;

            if (entry != null && entry.DatFileId > 0 && _datCacheService != null)
            {
                if (context?.DatFileByIdCache != null && context.DatFileByIdCache.TryGetValue(entry.DatFileId, out var cachedDatFile))
                {
                    datFile = cachedDatFile;
                }
                else
                {
                    datFile = _datCacheService.GetDatFileById(entry.DatFileId);
                    if (context?.DatFileByIdCache != null)
                    {
                        context.DatFileByIdCache[entry.DatFileId] = datFile;
                    }
                }

                if (datFile != null)
                {
                    var desc = datFile.Description?.Trim();
                    if (!string.IsNullOrWhiteSpace(desc) && PlatformCatalogService.KnownPlatformSlugs.Contains(desc))
                    {
                        resolvedSlug = desc.ToLowerInvariant();
                    }
                    else
                    {
                        var normalized = PlatformCompatibilityValidator.NormalizePlatformSlug(null, datFile.Name ?? datFile.Description);
                        if (!string.IsNullOrWhiteSpace(normalized) && PlatformCatalogService.KnownPlatformSlugs.Contains(normalized))
                        {
                            resolvedSlug = normalized;
                        }
                    }
                }
            }

            return new DatEntryWithPlatform
            {
                DatEntry = entry,
                DatFile = datFile,
                PlatformSlug = !string.IsNullOrWhiteSpace(resolvedSlug)
                    ? resolvedSlug
                    : (preferredSlug ?? preferredPlatform.TitleSlug)
            };
        }

        private static bool IsDatMatchCompatibleWithCandidate(
            DatEntryWithPlatform match,
            string filePath,
            Dictionary<string, string> hashes,
            long fileSize)
        {
            if (!RomHashHelper.IsMeaningfulDatMatch(match?.DatEntry))
            {
                return false;
            }

            var rawSlug = match.PlatformSlug ?? match.DatFile?.Name;
            var matchedSlug = PlatformCompatibilityValidator.NormalizePlatformSlug(rawSlug, match.DatFile?.Name);
            if (string.IsNullOrWhiteSpace(matchedSlug))
            {
                matchedSlug = rawSlug;
            }

            var innerRomName = hashes != null &&
                               hashes.TryGetValue("ROM_NAME", out var rn) &&
                               !string.IsNullOrWhiteSpace(rn)
                ? rn
                : null;
            var effectiveNameOrPath = !string.IsNullOrWhiteSpace(innerRomName) ? innerRomName : filePath;
            var effectiveExt = Path.GetExtension(effectiveNameOrPath)?.ToLowerInvariant() ?? string.Empty;

            if (!string.IsNullOrWhiteSpace(matchedSlug))
            {
                if (!string.IsNullOrWhiteSpace(effectiveNameOrPath) &&
                    !PlatformCompatibilityValidator.IsLocalFileCompatible(effectiveNameOrPath, matchedSlug))
                {
                    return false;
                }

                if (!string.IsNullOrWhiteSpace(filePath) &&
                    File.Exists(filePath) &&
                    ArchiveRepackService.IsArchiveExtension(Path.GetExtension(filePath)) &&
                    !PlatformCompatibilityValidator.IsLocalFileCompatible(filePath, matchedSlug))
                {
                    return false;
                }
            }

            if (IsCrc32OnlyDatEntry(match.DatEntry))
            {
                if (string.IsNullOrWhiteSpace(effectiveExt) ||
                    ArchiveRepackService.IsArchiveExtension(effectiveExt))
                {
                    return false;
                }

                if (!MediaFileExtensions.RomExtensions.Contains(effectiveExt) &&
                    !DiscSheetHelper.IsDiscSheetExtension(effectiveExt) &&
                    !DiscSheetHelper.IsCompanionTrackExtension(effectiveExt))
                {
                    return false;
                }

                long knownSize = 0;
                if (hashes != null &&
                    hashes.TryGetValue("ROM_SIZE", out var romSizeStr) &&
                    long.TryParse(romSizeStr, out var parsedRomSize) &&
                    parsedRomSize > 0)
                {
                    knownSize = parsedRomSize;
                }
                else if (!ArchiveRepackService.IsArchiveExtension(Path.GetExtension(filePath)) && fileSize > 0)
                {
                    knownSize = fileSize;
                }

                if (match.DatEntry.Size > 0 && knownSize > 0 && knownSize != match.DatEntry.Size)
                {
                    return false;
                }

                if (!string.IsNullOrWhiteSpace(matchedSlug) &&
                    GameCatalogProxy.TryResolveBuiltInPlatform(0, matchedSlug, null, out var builtIn) &&
                    builtIn?.Extensions != null &&
                    builtIn.Extensions.Count > 0)
                {
                    var allowedExts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var ext in builtIn.Extensions)
                    {
                        if (!string.IsNullOrWhiteSpace(ext))
                        {
                            allowedExts.Add(ext.StartsWith(".", StringComparison.Ordinal) ? ext : "." + ext);
                        }
                    }

                    var datRomExt = !string.IsNullOrWhiteSpace(match.DatEntry.RomName)
                        ? Path.GetExtension(match.DatEntry.RomName)
                        : null;
                    if (!string.IsNullOrWhiteSpace(datRomExt))
                    {
                        allowedExts.Add(datRomExt);
                    }

                    if (PlatformCatalogService.ExclusiveExtensionsByPlatform.TryGetValue(matchedSlug, out var exclusiveExts))
                    {
                        foreach (var ext in exclusiveExts)
                        {
                            allowedExts.Add(ext);
                        }
                    }

                    if (!PlatformCatalogService.CartridgePlatforms.Contains(matchedSlug))
                    {
                        allowedExts.Add(".chd");
                        allowedExts.Add(".cue");
                        allowedExts.Add(".gdi");
                        allowedExts.Add(".ccd");
                        allowedExts.Add(".bin");
                        allowedExts.Add(".img");
                        allowedExts.Add(".iso");
                        allowedExts.Add(".rvz");
                    }

                    if (!allowedExts.Contains(effectiveExt))
                    {
                        return false;
                    }
                }
            }

            return true;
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

        private Game ResolveMatchedGame(
            RomIntakeCandidate candidate,
            DatEntryWithPlatform match,
            Platform existingPlatform,
            PlatformGameIndex gameIndex,
            RomIntakeContext context)
        {
            var matchedDatEntry = match?.DatEntry;
            if (matchedDatEntry == null || existingPlatform == null || gameIndex == null)
            {
                return null;
            }

            if (_gameCatalogService != null)
            {
                var lookupSha256 = candidate.Sha256 ?? matchedDatEntry.Sha256;
                var lookupSha1 = candidate.Sha1 ?? matchedDatEntry.Sha1;
                var lookupMd5 = candidate.Md5 ?? matchedDatEntry.Md5;
                var lookupCrc = candidate.Crc32 ?? matchedDatEntry.Crc32;

                if (_gameCatalogService.TryFindGameByHash(existingPlatform.CatalogId, lookupSha256, lookupSha1, lookupMd5, lookupCrc, out var catalogMatch) &&
                    catalogMatch != null &&
                    gameIndex.TryGetByCatalogId(catalogMatch.CatalogId, out var hashMatchedGame))
                {
                    return hashMatchedGame;
                }
            }

            var romName = candidate.FileName ?? string.Empty;
            var candidateTitles = new HashSet<string>(StringComparer.InvariantCultureIgnoreCase);

            var fileNameNoExt = Path.GetFileNameWithoutExtension(romName);
            if (!string.IsNullOrWhiteSpace(fileNameNoExt))
            {
                candidateTitles.Add(fileNameNoExt);
                var spaceNormalized = fileNameNoExt.Replace('_', ' ');
                if (!string.IsNullOrWhiteSpace(spaceNormalized))
                {
                    candidateTitles.Add(spaceNormalized);
                }
            }

            var rawFileName = Path.GetFileName(romName);
            var parsedRom = !string.IsNullOrWhiteSpace(rawFileName)
                ? (RomParser.ParseRomName(rawFileName) ?? RomParser.ParseRomName(rawFileName.Replace('_', ' ')))
                : null;
            if (!string.IsNullOrWhiteSpace(parsedRom?.GameTitle))
            {
                candidateTitles.Add(parsedRom.GameTitle);
                var parsedSpaceNormalized = parsedRom.GameTitle.Replace('_', ' ');
                if (!string.IsNullOrWhiteSpace(parsedSpaceNormalized))
                {
                    candidateTitles.Add(parsedSpaceNormalized);
                }

                var normalizedArticle = RomParser.NormalizeTitleArticle(parsedSpaceNormalized);
                if (!string.IsNullOrWhiteSpace(normalizedArticle))
                {
                    candidateTitles.Add(normalizedArticle);
                }
            }

            if (!string.IsNullOrWhiteSpace(matchedDatEntry.GameName))
            {
                candidateTitles.Add(matchedDatEntry.GameName);
                var normalizedDatArticle = RomParser.NormalizeTitleArticle(matchedDatEntry.GameName);
                if (!string.IsNullOrWhiteSpace(normalizedDatArticle))
                {
                    candidateTitles.Add(normalizedDatArticle);
                }

                var parsedDatTitle = RomParser.ParseRomName(matchedDatEntry.GameName)?.GameTitle;
                if (!string.IsNullOrWhiteSpace(parsedDatTitle))
                {
                    candidateTitles.Add(parsedDatTitle);
                    var normalizedParsedDat = RomParser.NormalizeTitleArticle(parsedDatTitle);
                    if (!string.IsNullOrWhiteSpace(normalizedParsedDat))
                    {
                        candidateTitles.Add(normalizedParsedDat);
                    }
                }
            }

            if (!string.IsNullOrWhiteSpace(matchedDatEntry.RomName))
            {
                var datRomNoExt = Path.GetFileNameWithoutExtension(matchedDatEntry.RomName);
                if (!string.IsNullOrWhiteSpace(datRomNoExt))
                {
                    candidateTitles.Add(datRomNoExt);
                    var normalizedRomArticle = RomParser.NormalizeTitleArticle(datRomNoExt);
                    if (!string.IsNullOrWhiteSpace(normalizedRomArticle))
                    {
                        candidateTitles.Add(normalizedRomArticle);
                    }
                }

                var parsedDatRom = RomParser.ParseRomName(matchedDatEntry.RomName)?.GameTitle;
                if (!string.IsNullOrWhiteSpace(parsedDatRom))
                {
                    candidateTitles.Add(parsedDatRom);
                    var normalizedParsedRom = RomParser.NormalizeTitleArticle(parsedDatRom);
                    if (!string.IsNullOrWhiteSpace(normalizedParsedRom))
                    {
                        candidateTitles.Add(normalizedParsedRom);
                    }
                }
            }

            var cleanCandidates = candidateTitles
                .Select(c => c.CleanSeriesTitle())
                .Where(c => !string.IsNullOrWhiteSpace(c))
                .ToHashSet(StringComparer.InvariantCultureIgnoreCase);

            var datRawName = ResolvePreferredDatRawName(matchedDatEntry);
            var parsedDat = !string.IsNullOrWhiteSpace(datRawName)
                ? RomParser.ParseRomName(datRawName)
                : null;
            var datTitle = !string.IsNullOrWhiteSpace(parsedDat?.GameTitle)
                ? RomParser.NormalizeTitleArticle(parsedDat.GameTitle)
                : (!string.IsNullOrWhiteSpace(datRawName)
                    ? RomParser.NormalizeTitleArticle(datRawName)
                    : null);
            var bestTitle = !string.IsNullOrWhiteSpace(datTitle)
                ? datTitle
                : (!string.IsNullOrWhiteSpace(parsedRom?.GameTitle)
                    ? RomParser.NormalizeTitleArticle(parsedRom.GameTitle)
                    : fileNameNoExt);

            var matchedDatFile = match.DatFile;
            if (matchedDatFile == null && matchedDatEntry.DatFileId > 0 && _datCacheService != null)
            {
                if (!context.DatFileByIdCache.TryGetValue(matchedDatEntry.DatFileId, out matchedDatFile))
                {
                    matchedDatFile = _datCacheService.GetDatFileById(matchedDatEntry.DatFileId);
                    context.DatFileByIdCache[matchedDatEntry.DatFileId] = matchedDatFile;
                }
            }

            var datCategoryOrName = !string.IsNullOrWhiteSpace(matchedDatFile?.Category)
                ? matchedDatFile.Category
                : matchedDatFile?.Name;
            var effectiveVerificationSource = string.IsNullOrWhiteSpace(matchedDatEntry.SmdbPath)
                ? datCategoryOrName
                : (string.IsNullOrWhiteSpace(datCategoryOrName)
                    ? $"HTGDB | {matchedDatEntry.SmdbPath}"
                    : $"{datCategoryOrName} | {matchedDatEntry.SmdbPath}");

            int regionNum;
            bool hasExplicitRegion;
            if (RegionHelper.IsBios(bestTitle, datRawName ?? romName, parsedDat?.DumpTags ?? parsedRom?.DumpTags, effectiveVerificationSource))
            {
                regionNum = GameCatalogProxy.RegionBios;
                hasExplicitRegion = true;
            }
            else
            {
                regionNum = GameCatalogProxy.ClassifyRegionAndCategoryDetailed(
                    datRawName ?? fileNameNoExt,
                    parsedDat,
                    effectiveVerificationSource,
                    allowMagazinesAndBooks: true,
                    explicitDatRegion: matchedDatEntry.Region,
                    out hasExplicitRegion);
            }

            var targetVersion = !string.IsNullOrWhiteSpace(datRawName)
                ? GameCatalogProxy.ExtractRevisionTag(datRawName, parsedDat, regionNum)
                : GameCatalogProxy.ExtractRevisionTag(rawFileName, parsedRom, regionNum);

            var regionMatches = gameIndex.FindRegionMatches(regionNum, candidateTitles, cleanCandidates);

            var matched = SelectBestEditionMatch(regionMatches, datRawName, targetVersion);

            if (matched == null && !hasExplicitRegion)
            {
                var crossRegionMatches = gameIndex.FindCrossRegionMatches(candidateTitles, cleanCandidates);

                matched = SelectBestEditionMatch(crossRegionMatches, datRawName, targetVersion);
            }

            if (matched != null)
            {
                return matched;
            }

            if (gameIndex.Games.Count > 0)
            {
                var substringMatched = gameIndex.FindByTitleSubstringInRegion(regionNum, candidateTitles);
                if (substringMatched != null)
                {
                    return substringMatched;
                }
            }
            else
            {
                foreach (var cand in candidateTitles)
                {
                    var ep = _gameService.FindEpisodeByTitle(existingPlatform.Id, regionNum, cand);
                    if (ep != null)
                    {
                        return ep;
                    }
                }
            }

            var fuzzyMatched = gameIndex.FindFuzzyRegionMatch(regionNum, cleanCandidates);
            if (fuzzyMatched != null)
            {
                return fuzzyMatched;
            }

            var normalizedTargetName = CleanTitleForMatch(matchedDatEntry.GameName ?? matchedDatEntry.RomName);
            if (!string.IsNullOrWhiteSpace(normalizedTargetName) &&
                gameIndex.TryGetByNormalizedTitle(normalizedTargetName, out var normalizedMatch))
            {
                return normalizedMatch;
            }

            return null;
        }

        private static RomIntakeContext CreateEnrichContext(
            Platform preferredPlatform,
            RomIntakeContext batchContext,
            Dictionary<string, string> precomputedHashes)
        {
            return new RomIntakeContext
            {
                PreferredPlatform = preferredPlatform,
                PrecomputedHashes = precomputedHashes,
                CheckLibraryDuplicates = false,
                AllowDiscConversionVerification = false,
                SeenBatchHashesBySlug = batchContext?.SeenBatchHashesBySlug ?? new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase),
                ExistingHashesByPlatform = batchContext?.ExistingHashesByPlatform ?? new Dictionary<int, HashSet<string>>(),
                LibraryFilesByPlatformCache = batchContext?.LibraryFilesByPlatformCache ?? new Dictionary<int, List<RomFile>>(),
                PlatformsBySlugCache = batchContext?.PlatformsBySlugCache,
                GamesByPlatformCache = batchContext?.GamesByPlatformCache ?? new Dictionary<int, List<Game>>(),
                GameIndexByPlatformCache = batchContext?.GameIndexByPlatformCache ?? new Dictionary<int, PlatformGameIndex>(),
                DatFileByIdCache = batchContext?.DatFileByIdCache ?? new Dictionary<int, DatFile>()
            };
        }

        internal static Game SelectBestEditionMatch(List<Game> matches, string datRawName, string targetVersion)
        {
            if (matches == null || matches.Count == 0)
            {
                return null;
            }

            if (matches.Count == 1)
            {
                return matches[0];
            }

            if (!string.IsNullOrWhiteSpace(datRawName))
            {
                var exactReleaseToken = $"({datRawName})";
                var overviewMatches = matches
                    .Where(g => !string.IsNullOrWhiteSpace(g.Overview) &&
                                g.Overview.Contains(exactReleaseToken, StringComparison.OrdinalIgnoreCase))
                    .ToList();

                if (overviewMatches.Count > 0)
                {
                    return overviewMatches
                        .OrderBy(g => g.HasFile ? 1 : 0)
                        .ThenBy(g => g.Id)
                        .First();
                }
            }

            return matches
                .OrderByDescending(g => ScoreEditionMatch(g, datRawName, targetVersion))
                .ThenBy(g => g.HasFile ? 1 : 0)
                .ThenBy(g => g.Id)
                .First();
        }

        private static int ScoreEditionMatch(Game game, string datRawName, string targetVersion)
        {
            var rawFinale = string.IsNullOrWhiteSpace(game?.FinaleType) ? "Retail (v1.0)" : game.FinaleType;
            var parts = rawFinale.Split('•', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var basePart = parts.Length > 0 ? parts[0] : "Retail (v1.0)";
            var extraParts = parts.Skip(1).ToList();
            var baseMatches = string.Equals(basePart, targetVersion, StringComparison.OrdinalIgnoreCase);

            if (extraParts.Count > 0)
            {
                if (!string.IsNullOrWhiteSpace(datRawName) &&
                    extraParts.All(part => ContainsDisambiguatorToken(datRawName, part)))
                {
                    return (baseMatches ? 100 : 50) + (extraParts.Count * 25);
                }

                return -50;
            }

            return baseMatches ? 80 : 0;
        }

        private static bool ContainsDisambiguatorToken(string datRawName, string token)
        {
            if (string.IsNullOrWhiteSpace(datRawName) || string.IsNullOrWhiteSpace(token))
            {
                return false;
            }

            if (datRawName.Contains($"({token})", StringComparison.OrdinalIgnoreCase) ||
                datRawName.Contains($"[{token}]", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            return Regex.IsMatch(
                datRawName,
                $@"(?:^|[^A-Za-z0-9]){Regex.Escape(token)}(?:$|[^A-Za-z0-9])",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        }

        private static string ResolvePreferredDatRawName(DatEntry matchedDatEntry)
        {
            if (matchedDatEntry == null)
            {
                return null;
            }

            var gameName = matchedDatEntry.GameName?.Trim();
            var strippedRomName = !string.IsNullOrWhiteSpace(matchedDatEntry.RomName)
                ? GameCatalogProxy.StripKnownRomExtension(Path.GetFileName(matchedDatEntry.RomName.Replace('\\', '/')))
                : null;

            if (string.IsNullOrWhiteSpace(gameName))
            {
                return !string.IsNullOrWhiteSpace(strippedRomName) ? strippedRomName : null;
            }

            if (!string.IsNullOrWhiteSpace(strippedRomName) &&
                strippedRomName.Length > gameName.Length &&
                (strippedRomName.Contains(' ') || strippedRomName.Contains('(')) &&
                GameCatalogProxy.IsValidGameTitle(strippedRomName) &&
                !strippedRomName.Contains("(Track", StringComparison.OrdinalIgnoreCase) &&
                !strippedRomName.Contains("[Track", StringComparison.OrdinalIgnoreCase) &&
                !GameCatalogProxy.IsSecondaryDiscTrack(strippedRomName))
            {
                return strippedRomName;
            }

            return gameName;
        }

        internal static string CleanTitleForMatch(string title)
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
