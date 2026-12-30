using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Controllarr.Common;
using Controllarr.Common.EnvironmentInfo;
using Controllarr.Common.Extensions;
using Controllarr.Core.Bios;
using Controllarr.Core.Dat;
using Controllarr.Core.Datastore;
using Controllarr.Core.Games;
using Controllarr.Core.MediaFiles.Archive;
using Controllarr.Core.MediaFiles.Disc;
using Controllarr.Core.MediaFiles.GameImport.Manual;
using Controllarr.Core.MediaFiles.Intake;
using Controllarr.Core.MetadataSource.Game;
using Controllarr.Core.Parser;
using Controllarr.Core.Parser.Model;
using Controllarr.Core.Platforms;
using Controllarr.Core.Qualities;
using NLog;

namespace Controllarr.Core.MediaFiles.LibraryImport
{
    public interface IUnmanagedDiskScanner
    {
        List<ManualImportItem> Scan(string rootFolder);
        void EnrichItem(ManualImportItem item);
        void VerifyAndEnrichLocalEpisode(LocalGame localEpisode);
        void PrecomputeHashes(IReadOnlyList<string> filePaths, Platform series)
        {
        }
    }

    public partial class UnmanagedDiskScanner : IUnmanagedDiskScanner
    {
        private static readonly Logger StaticLogger = LogManager.GetCurrentClassLogger();

        private static readonly HashSet<string> OpticalDiscExtensions = new(StringComparer.OrdinalIgnoreCase)
        {
            ".iso", ".xiso", ".bin", ".img", ".cue", ".gdi", ".cdi", ".chd", ".rvz", ".cso", ".wbfs", ".gcm", ".nrg", ".mdf", ".pbp", ".wud", ".wux"
        };

        private static readonly string[] ArchiveExtensions = { ".zip" };
        private static readonly Regex SplitRomChipExtensionRegex = new(
            @"^\.(?:[pmscv]\d{1,2}[a-z]?|ep\d{1,2}|sp\d{1,2}|rom\d*)$",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly HashSet<string> ExcludedNonGameExtensions = new(StringComparer.OrdinalIgnoreCase)
        {
            ".txt", ".nfo", ".url", ".xml", ".jpg", ".jpeg", ".png", ".bmp", ".gif", ".db", ".ini",
            ".mkv", ".mp4", ".avi", ".wmv", ".mov", ".flv", ".webm", ".ts", ".m2ts", ".srt", ".sub", ".idx",
            ".exe", ".bat", ".cmd", ".sh", ".html", ".htm", ".pdf", ".doc", ".docx", ".torrent", ".rtf", ".log",
            ".msi", ".com", ".appimage", ".dmg", ".apk", ".ipa", ".rbxl", ".rbxm",
            ".atr", ".xfd", ".dcm", ".cas", ".jar", ".jad", ".sis", ".sisx",
            ".z80", ".tzx", ".tap", ".sna", ".szx", ".trd", ".scl",
            ".woz", ".2mg", ".nib", ".d64", ".t64", ".prg", ".g64", ".d81",
            ".scr", ".mgl", ".rbf", ".vhd", ".pcm", ".msu", ".bml"
        };

        internal static void ClearFileHashCache() => FileHashCacheStore.Clear();

        internal static void ConfigureFileHashCachePath(string cacheFilePath) => FileHashCacheStore.ConfigureLegacyJsonPath(cacheFilePath);

        internal static void ReloadFileHashCacheForTests() => FileHashCacheStore.ReloadForTests();

        public static void FlushFileHashCache() => FileHashCacheStore.Flush();

        private readonly IPlatformService _seriesService;
        private readonly IGameService _episodeService;
        private readonly IPlatformCatalogService _platformCatalogService;
        private readonly IDatCacheService _datCacheService;
        private readonly Logger _logger;
        private readonly IBiosService _biosService;
        private readonly IGameCatalogService _gameCatalogService;
        private readonly IDiscCompressionService _discCompressionService;
        private readonly IFileHashCacheService _fileHashCacheService;
        private readonly IChdCacheService _chdCacheService;

        public UnmanagedDiskScanner(
            IPlatformService seriesService,
            IGameService episodeService,
            IPlatformCatalogService platformCatalogService,
            IDatCacheService datCacheService,
            Logger logger,
            IBiosService biosService = null,
            IGameCatalogService gameCatalogService = null,
            IDiscCompressionService discCompressionService = null,
            IAppFolderInfo appFolderInfo = null,
            IMainDatabase mainDatabase = null,
            IFileHashCacheService fileHashCacheService = null,
            IChdCacheService chdCacheService = null)
        {
            _seriesService = seriesService;
            _episodeService = episodeService;
            _platformCatalogService = platformCatalogService;
            _datCacheService = datCacheService;
            _logger = logger;
            _biosService = biosService;
            _gameCatalogService = gameCatalogService;
            _discCompressionService = discCompressionService;
            _fileHashCacheService = fileHashCacheService ?? FileHashCacheStore.DefaultInstance;
            _chdCacheService = chdCacheService ?? DefaultChdCache;

            if (fileHashCacheService == null && mainDatabase != null)
            {
                FileHashCacheStore.ConfigureDatabase(mainDatabase);
            }

            if (chdCacheService == null && !string.IsNullOrWhiteSpace(appFolderInfo?.AppDataFolder))
            {
                ConfigureUnverifiedChdCachePath(Path.Combine(appFolderInfo.AppDataFolder, "unverified_chd_cache.json"));
                ConfigureVerifiedChdCachePath(Path.Combine(appFolderInfo.AppDataFolder, "verified_chd_cache.json"));
            }

            if (fileHashCacheService == null && !string.IsNullOrWhiteSpace(appFolderInfo?.AppDataFolder))
            {
                ConfigureFileHashCachePath(Path.Combine(appFolderInfo.AppDataFolder, "file_hash_cache.json"));
            }
        }

        public List<ManualImportItem> Scan(string rootFolder)
        {
            var results = new List<ManualImportItem>();

            if (string.IsNullOrWhiteSpace(rootFolder))
            {
                return results;
            }

            var validExtensions = GetValidRomExtensions();
            var cachedSeries = new Lazy<List<Platform>>(() => _seriesService?.GetAllSeries() ?? new List<Platform>());

            if (File.Exists(rootFolder))
            {
                var ext = Path.GetExtension(rootFolder).ToLowerInvariant();
                var baseFolder = Path.GetDirectoryName(rootFolder);
                if (ArchiveExtensions.Contains(ext))
                {
                    ProcessZipArchive(rootFolder, baseFolder, validExtensions, results, cachedSeries);
                    return results;
                }

                if (validExtensions.Count == 0 || validExtensions.Contains(ext))
                {
                    var item = ProcessSingleFile(rootFolder, baseFolder, validExtensions, cachedSeries: cachedSeries);
                    if (item != null)
                    {
                        results.Add(item);
                    }

                    return results;
                }

                return results;
            }

            if (!Directory.Exists(rootFolder))
            {
                _logger.Warn("Root folder does not exist: {0}", rootFolder);
                return results;
            }

            var files = Directory.GetFiles(rootFolder, "*.*", SearchOption.AllDirectories);
            var companionTracks = DiscSheetHelper.FindCompanionTrackFiles(files);

            foreach (var file in files)
            {
                if (companionTracks.Contains(file) || ArchiveRepackService.IsNonRomArchiveJunkFile(file))
                {
                    continue;
                }

                var fileName = Path.GetFileName(file);
                var isBios = (_biosService != null && _biosService.IsKnownBiosFileName(fileName)) ||
                             RegionHelper.IsBios(fileName, null, null, file);
                if (isBios)
                {
                    var biosItem = ProcessBiosFile(file, rootFolder, cachedSeries);
                    if (biosItem != null)
                    {
                        results.Add(biosItem);
                        continue;
                    }
                }

                var extension = Path.GetExtension(file).ToLowerInvariant();

                if (ExcludedNonGameExtensions.Contains(extension) || ArchiveRepackService.IsMarkdownDocumentationFile(fileName))
                {
                    continue;
                }

                if (ArchiveExtensions.Contains(extension))
                {
                    ProcessZipArchive(file, rootFolder, validExtensions, results, cachedSeries);
                }
                else if (validExtensions.Count == 0 || validExtensions.Contains(extension) || DiscSheetHelper.IsDiscSheetExtension(extension))
                {
                    var item = ProcessSingleFile(file, rootFolder, validExtensions, cachedSeries: cachedSeries);
                    if (item != null)
                    {
                        results.Add(item);
                    }
                }
            }

            return results;
        }

        public void EnrichItem(ManualImportItem item)
        {
            if (item == null || string.IsNullOrWhiteSpace(item.Path))
            {
                return;
            }

            try
            {
                var validExtensions = GetValidRomExtensions();

                if (item.Path.Contains(".zip#"))
                {
                    var parts = item.Path.Split(new[] { ".zip#" }, StringSplitOptions.None);
                    var zipPath = parts[0] + ".zip";
                    var entryName = parts[1];

                    if (File.Exists(zipPath))
                    {
                        using var archive = ZipFile.OpenRead(zipPath);
                        var entry = archive.GetEntry(entryName) ?? archive.Entries.FirstOrDefault(e => e.FullName == entryName || e.Name == Path.GetFileName(entryName));
                        if (entry != null)
                        {
                            var (resolvedName, crc32) = GetInnerRomDetails(entry);
                            item.Hashes ??= new Dictionary<string, string>();
                            item.Hashes["CRC32"] = crc32;

                            var (series, episode, highConfidence, _) = ResolvePlatformAndGame(crc32, resolvedName, zipPath, item.Hashes, preferredSeries: item.Series);
                            item.Series ??= series;
                            if (episode != null)
                            {
                                if (highConfidence || string.IsNullOrWhiteSpace(item.Name))
                                {
                                    item.Name = episode.Title;
                                }

                                if (highConfidence)
                                {
                                    item.SeasonNumber = episode.RegionNumber;
                                    item.Episodes = new List<Game> { episode };
                                }
                                else
                                {
                                    item.SeasonNumber ??= episode.RegionNumber;
                                    if (item.Episodes == null || item.Episodes.Count == 0)
                                    {
                                        item.Episodes = new List<Game> { episode };
                                    }
                                }
                            }

                            item.IsHighConfidenceMatch = highConfidence;
                        }
                    }

                    return;
                }

                if (!File.Exists(item.Path))
                {
                    return;
                }

                var processed = ProcessSingleFile(item.Path, Path.GetDirectoryName(item.Path), validExtensions, item.Series);
                if (processed != null)
                {
                    item.Hashes = processed.Hashes ?? new Dictionary<string, string>();
                    item.Series ??= processed.Series;
                    if (processed.IsHighConfidenceMatch)
                    {
                        if (!string.IsNullOrWhiteSpace(processed.Name))
                        {
                            item.Name = processed.Name;
                        }

                        if (processed.SeasonNumber.HasValue)
                        {
                            item.SeasonNumber = processed.SeasonNumber;
                        }

                        if (processed.Episodes != null && processed.Episodes.Count > 0)
                        {
                            item.Episodes = processed.Episodes;
                        }
                    }
                    else
                    {
                        item.SeasonNumber ??= processed.SeasonNumber;
                        if ((item.Episodes == null || item.Episodes.Count == 0) && processed.Episodes != null)
                        {
                            item.Episodes = processed.Episodes;
                        }
                    }

                    item.IsHighConfidenceMatch = processed.IsHighConfidenceMatch;
                }
            }
            catch (Exception ex)
            {
                _logger.Debug(ex, "Unable to enrich manual import item hashes for {0}", item.Path);
            }
        }

        public void PrecomputeHashes(IReadOnlyList<string> filePaths, Platform series)
        {
            if (filePaths == null || filePaths.Count < 2)
            {
                return;
            }

            var validExtensions = GetValidRomExtensions();
            var eligibleFiles = filePaths
                .Where(p => !string.IsNullOrWhiteSpace(p) &&
                            !p.Contains(".zip#") &&
                            MediaFileExtensions.RomExtensions.Contains(Path.GetExtension(p)) &&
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
                        ComputeFileOrArchiveHashes(path, validExtensions, _datCacheService, _logger, _discCompressionService);
                    }
                    catch (Exception ex)
                    {
                        _logger?.Debug(ex, "Parallel hash precomputation failed for {0}", path);
                    }
                });

            FlushFileHashCache();
        }

        public void VerifyAndEnrichLocalEpisode(LocalGame localEpisode)
        {
            if (localEpisode == null || string.IsNullOrWhiteSpace(localEpisode.Path))
            {
                return;
            }

            try
            {
                if (localEpisode.Series != null &&
                    !PlatformCompatibilityValidator.IsLocalFileCompatible(localEpisode.Path, localEpisode.Series.TitleSlug, localEpisode.Series.Title))
                {
                    _logger.Debug("Skipping ROM hash calculation for {0}: format not compatible with platform {1}", localEpisode.Path, localEpisode.Series.Title);
                    return;
                }

                var validExtensions = GetValidRomExtensions();

                if (localEpisode.Path.Contains(".zip#"))
                {
                    var parts = localEpisode.Path.Split(new[] { ".zip#" }, StringSplitOptions.None);
                    var zipPath = parts[0] + ".zip";
                    var entryName = parts[1];

                    if (File.Exists(zipPath))
                    {
                        using var archive = ZipFile.OpenRead(zipPath);
                        var entry = archive.GetEntry(entryName) ?? archive.Entries.FirstOrDefault(e => e.FullName == entryName || e.Name == Path.GetFileName(entryName));
                        if (entry != null)
                        {
                            var (resolvedName, crc32) = GetInnerRomDetails(entry);
                            localEpisode.RomHashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["CRC32"] = crc32 };
                            if (string.IsNullOrWhiteSpace(localEpisode.ReleaseHash) && !string.IsNullOrWhiteSpace(crc32))
                            {
                                localEpisode.ReleaseHash = crc32;
                            }

                            var (series, episode, highConfidence, matchedDatEntry) = ResolvePlatformAndGame(crc32, resolvedName, zipPath, preferredSeries: localEpisode.Series, allowCreateEpisode: false);
                            var isDatVerified = matchedDatEntry != null;
                            localEpisode.Series ??= series;
                            if (isDatVerified && episode != null)
                            {
                                localEpisode.Episodes = new List<Game> { episode };
                            }

                            if (localEpisode.FileEpisodeInfo != null && isDatVerified && episode != null)
                            {
                                localEpisode.FileEpisodeInfo.SeasonNumber = episode.RegionNumber;
                                localEpisode.FileEpisodeInfo.EpisodeNumbers = new[] { episode.GameNumber };
                            }

                            localEpisode.RomHashVerified = isDatVerified;
                            if (localEpisode.RomHashVerified && (localEpisode.Quality == null || localEpisode.Quality.Quality == Quality.Unknown))
                            {
                                localEpisode.Quality = new QualityModel(Quality.VerifiedGoodDump);
                            }
                        }
                    }

                    return;
                }

                if (!File.Exists(localEpisode.Path))
                {
                    return;
                }

                var processed = ProcessSingleFile(localEpisode.Path, Path.GetDirectoryName(localEpisode.Path), validExtensions, localEpisode.Series, allowCreateEpisode: false);
                if (processed != null)
                {
                    if (processed.Hashes != null && processed.Hashes.ContainsKey("CORRUPT_ARCHIVE"))
                    {
                        localEpisode.IsCorruptArchive = true;
                        return;
                    }

                    localEpisode.RomHashes = processed.Hashes ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    if (string.IsNullOrWhiteSpace(localEpisode.ReleaseHash))
                    {
                        if (localEpisode.RomHashes.TryGetValue("SHA-1", out var s1) && !string.IsNullOrWhiteSpace(s1))
                        {
                            localEpisode.ReleaseHash = s1;
                        }
                        else if (localEpisode.RomHashes.TryGetValue("CRC32", out var c32) && !string.IsNullOrWhiteSpace(c32))
                        {
                            localEpisode.ReleaseHash = c32;
                        }
                    }

                    if (string.IsNullOrWhiteSpace(localEpisode.ChdHash))
                    {
                        if (localEpisode.RomHashes.TryGetValue("CHD-SHA1", out var chdSha1) && !string.IsNullOrWhiteSpace(chdSha1))
                        {
                            localEpisode.ChdHash = chdSha1;
                        }
                        else if (localEpisode.RomHashes.TryGetValue("CHD-RAW-SHA1", out var chdRawSha1) && !string.IsNullOrWhiteSpace(chdRawSha1))
                        {
                            localEpisode.ChdHash = chdRawSha1;
                        }
                    }

                    var isDatVerified = processed.IsDatHashVerified;
                    localEpisode.RomHashVerified = isDatVerified;
                    if (localEpisode.RomHashVerified && (localEpisode.Quality == null || localEpisode.Quality.Quality == Quality.Unknown))
                    {
                        localEpisode.Quality = new QualityModel(Quality.VerifiedGoodDump);
                    }

                    localEpisode.Series ??= processed.Series;
                    if (isDatVerified && processed.Episodes != null && processed.Episodes.Count > 0)
                    {
                        localEpisode.Episodes = processed.Episodes;
                    }

                    if (localEpisode.FileEpisodeInfo != null && isDatVerified && processed.Episodes != null && processed.Episodes.Count > 0)
                    {
                        var firstEp = processed.Episodes[0];
                        localEpisode.FileEpisodeInfo.SeasonNumber = firstEp.RegionNumber;
                        localEpisode.FileEpisodeInfo.EpisodeNumbers = new[] { firstEp.GameNumber };
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.Debug(ex, "Unable to verify ROM hash for local episode {0}", localEpisode.Path);
            }
        }

        private static bool IsSingleMultiTrackDisc(List<ZipArchiveEntry> entries)
        {
            if (entries == null || entries.Count == 0)
            {
                return false;
            }

            var cueEntries = entries.Where(e => DiscSheetHelper.IsDiscSheetExtension(Path.GetExtension(e.Name))).ToList();

            if (cueEntries.Count != 1)
            {
                return false;
            }

            var hasNestedArchives = entries.Any(e =>
                Path.GetExtension(e.Name).Equals(".zip", StringComparison.OrdinalIgnoreCase) ||
                Path.GetExtension(e.Name).Equals(".7z", StringComparison.OrdinalIgnoreCase));

            if (hasNestedArchives)
            {
                return false;
            }

            var distinctDirectories = entries
                .Select(e => Path.GetDirectoryName(e.FullName) ?? string.Empty)
                .Distinct()
                .ToList();

            return distinctDirectories.Count <= 1;
        }

        private static (string Name, string Crc32) GetInnerRomDetails(ZipArchiveEntry entry)
        {
            var crc32 = entry.Crc32.ToString("x8").ToLowerInvariant();
            var name = entry.Name;

            if (Path.GetExtension(entry.Name).Equals(".zip", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    using var entryStream = entry.Open();
                    using var innerZip = new ZipArchive(entryStream, ZipArchiveMode.Read);
                    var innerRom = innerZip.Entries.FirstOrDefault(e =>
                        !e.FullName.EndsWith("/") && !e.FullName.EndsWith("\\") &&
                        MediaFileExtensions.RomExtensions.Contains(Path.GetExtension(e.Name)) &&
                        !Path.GetExtension(e.Name).Equals(".zip", StringComparison.OrdinalIgnoreCase) &&
                        !Path.GetExtension(e.Name).Equals(".7z", StringComparison.OrdinalIgnoreCase));

                    if (innerRom != null)
                    {
                        return (innerRom.Name, innerRom.Crc32.ToString("x8").ToLowerInvariant());
                    }
                }
                catch (Exception ex)
                {
                    StaticLogger.Trace(ex, "Unable to inspect inner ROM zip entry {0}", entry.FullName);
                }
            }

            return (name, crc32);
        }

        private List<string> GetValidRomExtensions()
        {
            var validExtensions = new List<string>();

            var allPlatforms = _platformCatalogService != null ? _platformCatalogService.GetAll() : null;
            if (allPlatforms != null)
            {
                foreach (var platform in allPlatforms)
                {
                    if (platform?.RomFileExtensions != null)
                    {
                        validExtensions.AddRange(platform.RomFileExtensions);
                    }
                }
            }

            if (validExtensions.Count == 0)
            {
                validExtensions.AddRange(MediaFileExtensions.RomExtensions);
            }

            return validExtensions.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        private List<Platform> GetAllSeries(Lazy<List<Platform>> cachedSeries)
        {
            if (cachedSeries != null)
            {
                return cachedSeries.Value;
            }

            return _seriesService?.GetAllSeries() ?? new List<Platform>();
        }

        private void ProcessZipArchive(string filePath, string rootFolder, List<string> validExtensions, List<ManualImportItem> results, Lazy<List<Platform>> cachedSeries = null)
        {
            try
            {
                using var archive = ZipFile.OpenRead(filePath);

                var biosEntries = archive.Entries.Where(e =>
                {
                    if (e.FullName.EndsWith("/") || e.FullName.EndsWith("\\"))
                    {
                        return false;
                    }

                    if (e.FullName.Contains("__MACOSX") || e.Name.StartsWith(".") || e.Name.Equals("Thumbs.db", StringComparison.OrdinalIgnoreCase))
                    {
                        return false;
                    }

                    if (_biosService != null && _biosService.IsKnownBiosFileName(e.Name))
                    {
                        return true;
                    }

                    if (RegionHelper.IsBios(e.Name, null, null, e.FullName))
                    {
                        return true;
                    }

                    var segments = e.FullName.Split(new[] { '/', '\\' }, StringSplitOptions.RemoveEmptyEntries);
                    return segments.Any(s => string.Equals(s, "BIOS", StringComparison.OrdinalIgnoreCase));
                }).ToList();

                var allSeries = biosEntries.Count > 0 ? GetAllSeries(cachedSeries) : null;

                foreach (var bEntry in biosEntries)
                {
                    BiosFile biosFile = null;
                    if (_biosService != null)
                    {
                        _biosService.TryGetBiosFile(bEntry.Name, out biosFile);
                    }

                    var matchedSeries = biosFile != null
                        ? allSeries.FirstOrDefault(s =>
                            string.Equals(s.TitleSlug, biosFile.GamePlatform, StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(s.CleanTitle, biosFile.GamePlatform, StringComparison.OrdinalIgnoreCase))
                        : null;

                    if (matchedSeries == null)
                    {
                        var platformSlug = DetectPlatformFromPathClues(filePath) ?? DetectPlatformFromPathClues(bEntry.FullName);
                        matchedSeries = FindPlatformBySlugOrTitle(platformSlug, filePath, cachedSeries);
                    }

                    results.Add(new ManualImportItem
                    {
                        Path = $"{filePath}#{bEntry.FullName}",
                        RelativePath = rootFolder.GetRelativePath(filePath) + "#" + bEntry.FullName,
                        Name = $"[BIOS] {biosFile?.Description ?? bEntry.Name}",
                        Size = bEntry.Length,
                        Series = matchedSeries,
                        SeasonNumber = 99,
                        Episodes = new List<Game>(),
                        Hashes = new Dictionary<string, string>
                        {
                            { "CRC32", bEntry.Crc32.ToString("x8").ToLowerInvariant() },
                            { "MD5", biosFile?.ExpectedMd5 ?? string.Empty },
                            { "SHA-1", biosFile?.ExpectedSha1 ?? string.Empty }
                        },
                        IsHighConfidenceMatch = biosFile != null
                    });
                }

                var gameEntries = archive.Entries.Where(e =>
                {
                    if (e.FullName.EndsWith("/") || e.FullName.EndsWith("\\"))
                    {
                        return false;
                    }

                    if (ArchiveRepackService.IsJunkEntry(e.FullName, e.Name) ||
                        ArchiveRepackService.IsNonRomArchiveJunkFile(e.FullName))
                    {
                        return false;
                    }

                    if (biosEntries.Contains(e) || RegionHelper.IsBios(e.Name, null, null, e.FullName))
                    {
                        return false;
                    }

                    var ext = Path.GetExtension(e.Name);
                    return !ExcludedNonGameExtensions.Contains(ext) &&
                           (validExtensions.Contains(ext) ||
                            MediaFileExtensions.RomExtensions.Contains(ext) ||
                            DiscSheetHelper.IsDiscSheetExtension(ext));
                }).ToList();

                if (gameEntries.Count == 0)
                {
                    return;
                }

                var isSingleMultiTrack = IsSingleMultiTrackDisc(gameEntries);

                if (gameEntries.Count == 1 || isSingleMultiTrack)
                {
                    var primaryEntry = gameEntries.FirstOrDefault(e => DiscSheetHelper.IsDiscSheetExtension(Path.GetExtension(e.Name))) ?? gameEntries[0];

                    var orderedHashEntries = gameEntries
                        .OrderBy(e => GetCandidateHashPriority(e.Name))
                        .ThenBy(e => GetTrackPriorityBoost(e.Name))
                        .ThenByDescending(e => e.Length)
                        .ToList();

                    var selectedEntry = orderedHashEntries.FirstOrDefault(e =>
                    {
                        var (_, candidateCrc) = GetInnerRomDetails(e);
                        return IsMeaningfulDatMatch(_datCacheService?.FindByCrc32(candidateCrc));
                    }) ?? orderedHashEntries[0];

                    var (resolvedName, crc32) = GetInnerRomDetails(selectedEntry);
                    var hashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["CRC32"] = crc32 };

                    var datMatch = _datCacheService?.FindByCrc32(crc32);
                    if (datMatch != null && (!string.IsNullOrWhiteSpace(datMatch.Sha1) || !string.IsNullOrWhiteSpace(datMatch.Md5)))
                    {
                        if (!string.IsNullOrWhiteSpace(datMatch.Sha1))
                        {
                            hashes["SHA-1"] = datMatch.Sha1.ToLowerInvariant();
                        }

                        if (!string.IsNullOrWhiteSpace(datMatch.Md5))
                        {
                            hashes["MD5"] = datMatch.Md5.ToLowerInvariant();
                        }

                        if (!string.IsNullOrWhiteSpace(datMatch.Sha256))
                        {
                            hashes["SHA-256"] = datMatch.Sha256.ToLowerInvariant();
                        }
                    }
                    else
                    {
                        try
                        {
                            using var entryStream = selectedEntry.Open();
                            ComputeStreamHashes(entryStream, hashes, computeCrc32: false);
                        }
                        catch (Exception ex)
                        {
                            _logger?.Trace(ex, "Unable to compute MD5/SHA-1 for zip entry {0} in {1}", selectedEntry.FullName, filePath);
                        }
                    }

                    var (series, episode, highConfidence, matchedDat) = ResolvePlatformAndGame(crc32, isSingleMultiTrack ? primaryEntry.Name : resolvedName, filePath, hashes, cachedSeries: cachedSeries);
                    var hasDatIdentity = !string.IsNullOrWhiteSpace(matchedDat?.GameName) || !string.IsNullOrWhiteSpace(matchedDat?.RomName);

                    results.Add(new ManualImportItem
                    {
                        Path = filePath,
                        RelativePath = rootFolder.GetRelativePath(filePath),
                        Name = hasDatIdentity && episode != null ? episode.Title : Path.GetFileNameWithoutExtension(primaryEntry.Name),
                        Size = new FileInfo(filePath).Length,
                        Series = series,
                        SeasonNumber = episode?.RegionNumber,
                        Episodes = episode != null ? new List<Game> { episode } : new List<Game>(),
                        Hashes = hashes,
                        IsHighConfidenceMatch = highConfidence
                    });
                }
                else
                {
                    var cueEntries = gameEntries.Where(e => DiscSheetHelper.IsDiscSheetExtension(Path.GetExtension(e.Name))).ToList();

                    var entriesToProcess = cueEntries.Count > 1 ? cueEntries : gameEntries;

                    foreach (var entry in entriesToProcess)
                    {
                        var (entryName, crc32) = GetInnerRomDetails(entry);
                        var hashes = new Dictionary<string, string> { ["CRC32"] = crc32 };

                        var (series, episode, highConfidence, matchedDat) = ResolvePlatformAndGame(crc32, entryName, filePath, hashes, cachedSeries: cachedSeries);
                        var hasDatIdentity = !string.IsNullOrWhiteSpace(matchedDat?.GameName) || !string.IsNullOrWhiteSpace(matchedDat?.RomName);

                        results.Add(new ManualImportItem
                        {
                            Path = $"{filePath}#{entry.FullName}",
                            RelativePath = $"{rootFolder.GetRelativePath(filePath)}#{entry.FullName}",
                            Name = hasDatIdentity && episode != null ? episode.Title : Path.GetFileNameWithoutExtension(entryName),
                            Size = entry.Length,
                            Series = series,
                            SeasonNumber = episode?.RegionNumber,
                            Episodes = episode != null ? new List<Game> { episode } : new List<Game>(),
                            Hashes = hashes,
                            IsHighConfidenceMatch = highConfidence
                        });
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.Error(ex, $"Failed to inspect archive {filePath}");
            }
        }

        private ManualImportItem ProcessBiosFile(string filePath, string rootFolder, Lazy<List<Platform>> cachedSeries = null)
        {
            if (!File.Exists(filePath))
            {
                return null;
            }

            var fileName = Path.GetFileName(filePath);
            BiosFile biosFile = null;
            if (_biosService != null)
            {
                _biosService.TryGetBiosFile(fileName, out biosFile);
            }

            var allSeries = GetAllSeries(cachedSeries);
            var matchedSeries = biosFile != null
                ? allSeries.FirstOrDefault(s =>
                    string.Equals(s.TitleSlug, biosFile.GamePlatform, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(s.CleanTitle, biosFile.GamePlatform, StringComparison.OrdinalIgnoreCase))
                : null;

            if (matchedSeries == null && biosFile != null && !string.IsNullOrWhiteSpace(biosFile.GamePlatform))
            {
                var normalizedBiosPlatform = PlatformCompatibilityValidator.NormalizePlatformSlug(biosFile.GamePlatform, biosFile.GamePlatform);
                matchedSeries = allSeries.FirstOrDefault(s =>
                {
                    var normalizedSeriesSlug = PlatformCompatibilityValidator.NormalizePlatformSlug(s.TitleSlug, s.Title);
                    return string.Equals(normalizedSeriesSlug, normalizedBiosPlatform, StringComparison.OrdinalIgnoreCase);
                });
            }

            if (matchedSeries == null)
            {
                var platformSlug = DetectPlatformFromPathClues(filePath);
                matchedSeries = FindPlatformBySlugOrTitle(platformSlug, filePath, cachedSeries);
            }

            var isValid = biosFile != null && _biosService != null && _biosService.VerifyBios(filePath, biosFile.ExpectedMd5, biosFile.ExpectedSha1);

            return new ManualImportItem
            {
                Path = filePath,
                RelativePath = rootFolder.GetRelativePath(filePath),
                Name = $"[BIOS] {biosFile?.Description ?? fileName}",
                Size = new FileInfo(filePath).Length,
                Series = matchedSeries,
                SeasonNumber = 99,
                Episodes = new List<Game>(),
                Hashes = new Dictionary<string, string>
                {
                    { "MD5", biosFile?.ExpectedMd5 ?? string.Empty },
                    { "SHA-1", biosFile?.ExpectedSha1 ?? string.Empty }
                },
                IsHighConfidenceMatch = isValid
            };
        }

        private ManualImportItem ProcessSingleFile(string filePath, string rootFolder, List<string> validExtensions, Platform preferredSeries = null, bool allowCreateEpisode = true, Lazy<List<Platform>> cachedSeries = null)
        {
            var fileName = Path.GetFileName(filePath);
            if (RegionHelper.IsBios(fileName, null, null, filePath))
            {
                return ProcessBiosFile(filePath, rootFolder, cachedSeries);
            }

            var hashes = ComputeHashes(filePath, validExtensions);

            var effectiveRomName = fileName;
            if (hashes.TryGetValue("ROM_NAME", out var innerRomName) && !string.IsNullOrWhiteSpace(innerRomName))
            {
                effectiveRomName = innerRomName;
            }

            var parsedInfo = RomParser.ParseRomName(effectiveRomName) ?? RomParser.ParseRomName(fileName);

            var crc32 = hashes.TryGetValue("CRC32", out var c) ? c : null;
            var (matchedSeries, matchedEpisode, isHighConfidence, matchedDatEntry) = ResolvePlatformAndGame(crc32, effectiveRomName, filePath, hashes, preferredSeries, allowCreateEpisode, cachedSeries);
            var effectiveSize = DiscSheetHelper.IsDiscSheetExtension(Path.GetExtension(filePath))
                ? DiscSheetHelper.GetEffectiveFileSize(filePath)
                : new FileInfo(filePath).Length;

            return new ManualImportItem
            {
                Path = filePath,
                RelativePath = rootFolder.GetRelativePath(filePath),
                Name = matchedEpisode?.Title ?? parsedInfo?.GameTitle ?? Path.GetFileNameWithoutExtension(effectiveRomName),
                Size = effectiveSize,
                Series = matchedSeries,
                SeasonNumber = matchedEpisode?.RegionNumber,
                Episodes = matchedEpisode != null ? new List<Game> { matchedEpisode } : new List<Game>(),
                Hashes = hashes,
                IsHighConfidenceMatch = isHighConfidence,
                IsDatHashVerified = matchedDatEntry != null
            };
        }

        private (Platform Series, Game Episode, bool IsHighConfidence, DatEntry MatchedDatEntry) ResolvePlatformAndGame(
            string crc32,
            string romName,
            string filePath,
            Dictionary<string, string> hashes = null,
            Platform preferredSeries = null,
            bool allowCreateEpisode = true,
            Lazy<List<Platform>> cachedSeries = null)
        {
            DatEntry matchedDatEntry = null;
            string platformSlug = null;

            if (_datCacheService != null)
            {
                var sha256 = hashes != null && hashes.TryGetValue("SHA-256", out var s256) ? s256 : null;
                var sha1 = hashes != null && hashes.TryGetValue("SHA-1", out var s1) ? s1 : null;
                var md5 = hashes != null && hashes.TryGetValue("MD5", out var m5) ? m5 : null;

                if (preferredSeries != null)
                {
                    var candidate = _datCacheService.FindBestMatch(crc32, md5, sha1, sha256, preferredSeries.TitleSlug, preferredSeries.Title);
                    if (IsMeaningfulDatMatch(candidate))
                    {
                        matchedDatEntry = candidate;
                    }
                }
                else
                {
                    var datResult = _datCacheService.FindPlatformByHash(crc32, sha1, md5, sha256);
                    if (datResult != null && IsMeaningfulDatMatch(datResult.DatEntry))
                    {
                        matchedDatEntry = datResult.DatEntry;
                        platformSlug = datResult.PlatformSlug;
                    }
                    else if (_datCacheService is not DatCacheService)
                    {
                        if (!string.IsNullOrWhiteSpace(sha256))
                        {
                            var candidate = _datCacheService.FindBySha256(sha256);
                            if (IsMeaningfulDatMatch(candidate))
                            {
                                matchedDatEntry = candidate;
                            }
                        }

                        if (matchedDatEntry == null && !string.IsNullOrWhiteSpace(sha1))
                        {
                            var candidate = _datCacheService.FindBySha1(sha1);
                            if (IsMeaningfulDatMatch(candidate))
                            {
                                matchedDatEntry = candidate;
                            }
                        }

                        if (matchedDatEntry == null && !string.IsNullOrWhiteSpace(md5))
                        {
                            var candidate = _datCacheService.FindByMd5(md5);
                            if (IsMeaningfulDatMatch(candidate))
                            {
                                matchedDatEntry = candidate;
                            }
                        }

                        if (matchedDatEntry == null && !string.IsNullOrWhiteSpace(crc32))
                        {
                            var candidate = _datCacheService.FindByCrc32(crc32);
                            if (IsMeaningfulDatMatch(candidate))
                            {
                                matchedDatEntry = candidate;
                            }
                        }
                    }
                }
            }

            if (preferredSeries == null && string.IsNullOrWhiteSpace(platformSlug))
            {
                string hashedInnerName = null;
                var hasInnerRomName = hashes != null &&
                                      hashes.TryGetValue("ROM_NAME", out hashedInnerName) &&
                                      !string.IsNullOrWhiteSpace(hashedInnerName);
                var ext = Path.GetExtension(hasInnerRomName ? hashedInnerName : romName);

                if (!hasInnerRomName &&
                    (hashes == null || !hashes.ContainsKey("CORRUPT_ARCHIVE")) &&
                    (ext.Equals(".zip", StringComparison.OrdinalIgnoreCase) || ext.Equals(".7z", StringComparison.OrdinalIgnoreCase)) &&
                    !string.IsNullOrWhiteSpace(filePath) && File.Exists(filePath))
                {
                    try
                    {
                        if (ext.Equals(".zip", StringComparison.OrdinalIgnoreCase))
                        {
                            using var archive = ZipFile.OpenRead(filePath);
                            var innerRom = archive.Entries.FirstOrDefault(e =>
                                !e.FullName.EndsWith("/") && !e.FullName.EndsWith("\\") &&
                                MediaFileExtensions.RomExtensions.Contains(Path.GetExtension(e.Name)) &&
                                !Path.GetExtension(e.Name).Equals(".zip", StringComparison.OrdinalIgnoreCase) &&
                                !Path.GetExtension(e.Name).Equals(".7z", StringComparison.OrdinalIgnoreCase));

                            if (innerRom != null)
                            {
                                platformSlug = PlatformCompatibilityValidator.GetPlatformByExtension(Path.GetExtension(innerRom.Name));
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        _logger?.Trace(ex, "Unable to infer platform from inner zip entry in {0}", filePath);
                    }
                }

                if (string.IsNullOrWhiteSpace(platformSlug))
                {
                    platformSlug = PlatformCompatibilityValidator.GetPlatformByExtension(ext);
                }

                if (string.IsNullOrWhiteSpace(platformSlug))
                {
                    platformSlug = DetectPlatformFromPathClues(filePath);
                }
            }

            var matchedSeries = preferredSeries ?? FindPlatformBySlugOrTitle(platformSlug, filePath, cachedSeries);
            if (preferredSeries == null && matchedDatEntry == null && matchedSeries != null &&
                !PlatformCompatibilityValidator.IsLocalFileCompatible(filePath, matchedSeries.TitleSlug, matchedSeries.Title))
            {
                matchedSeries = null;
            }

            var matchedEpisode = matchedDatEntry != null
                ? FindMatchingEpisode(matchedSeries, romName, matchedDatEntry, crc32, hashes, allowCreateEpisode, cachedSeries)
                : null;

            if (matchedSeries == null && matchedEpisode != null)
            {
                matchedSeries = GetAllSeries(cachedSeries).FirstOrDefault(s => s.Id == matchedEpisode.PlatformId);
            }

            var isHighConfidence = matchedDatEntry != null;
            return (matchedSeries, matchedEpisode, isHighConfidence, matchedDatEntry);
        }

        private string DetectPlatformFromPathClues(string filePath)
        {
            var normalized = filePath.Replace('\\', '/');
            var segments = normalized.Split('/');

            for (var i = segments.Length - 1; i >= 0; i--)
            {
                var segment = segments[i].Trim();
                if (string.IsNullOrWhiteSpace(segment) || PlatformCompatibilityValidator.IsRegionOrBucketFolder(segment))
                {
                    continue;
                }

                var clean = Path.GetFileNameWithoutExtension(segment);
                var slug = PlatformCompatibilityValidator.NormalizePlatformSlug(null, clean);
                if (!string.IsNullOrWhiteSpace(slug) && PlatformCompatibilityValidator.CanonicalPlatformNames.ContainsKey(slug))
                {
                    return slug;
                }
            }

            return null;
        }

        private Platform FindPlatformBySlugOrTitle(string platformSlug, string contextualPath = null, Lazy<List<Platform>> cachedSeries = null)
        {
            var allPlatforms = GetAllSeries(cachedSeries);
            if (allPlatforms.Count == 0)
            {
                return null;
            }

            if (!string.IsNullOrWhiteSpace(contextualPath))
            {
                var matchedByPath = allPlatforms
                    .Where(p => !string.IsNullOrWhiteSpace(p.Path) &&
                                (p.Path.PathEquals(contextualPath) || p.Path.IsParentPath(contextualPath)))
                    .OrderByDescending(p => p.Path.Length)
                    .FirstOrDefault();

                if (matchedByPath != null)
                {
                    return matchedByPath;
                }
            }

            if (!string.IsNullOrWhiteSpace(platformSlug))
            {
                var matched = allPlatforms.FirstOrDefault(p =>
                {
                    var pSlug = PlatformCompatibilityValidator.NormalizePlatformSlug(p.CleanTitle, p.Title);
                    return string.Equals(pSlug, platformSlug, StringComparison.OrdinalIgnoreCase);
                });

                if (matched != null)
                {
                    return matched;
                }
            }

            if (!string.IsNullOrWhiteSpace(contextualPath))
            {
                var contextualSlug = DetectPlatformFromPathClues(contextualPath);
                if (!string.IsNullOrWhiteSpace(contextualSlug))
                {
                    var matched = allPlatforms.FirstOrDefault(p =>
                    {
                        var pSlug = PlatformCompatibilityValidator.NormalizePlatformSlug(p.CleanTitle, p.Title);
                        return string.Equals(pSlug, contextualSlug, StringComparison.OrdinalIgnoreCase);
                    });

                    if (matched != null)
                    {
                        return matched;
                    }
                }
            }

            return null;
        }

        private Game FindMatchingEpisode(
            Platform series,
            string romName,
            DatEntry matchedDatEntry,
            string crc32 = null,
            Dictionary<string, string> hashes = null,
            bool allowCreateEpisode = true,
            Lazy<List<Platform>> cachedSeries = null)
        {
            if (matchedDatEntry == null)
            {
                return null;
            }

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
            var parsedRom = RomParser.ParseRomName(rawFileName) ?? RomParser.ParseRomName(rawFileName.Replace('_', ' '));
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

            if (!string.IsNullOrWhiteSpace(matchedDatEntry?.GameName))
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

            if (!string.IsNullOrWhiteSpace(matchedDatEntry?.RomName))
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

            if (series != null)
            {
                var games = _episodeService?.GetEpisodeBySeries(series.Id) ?? new List<Game>();

                if (_gameCatalogService != null)
                {
                    var lookupSha256 = (hashes != null && hashes.TryGetValue("SHA-256", out var h256) ? h256 : null) ?? matchedDatEntry?.Sha256;
                    var lookupSha1 = (hashes != null && hashes.TryGetValue("SHA-1", out var h1) ? h1 : null) ?? matchedDatEntry?.Sha1;
                    var lookupMd5 = (hashes != null && hashes.TryGetValue("MD5", out var h5) ? h5 : null) ?? matchedDatEntry?.Md5;
                    var lookupCrc = !string.IsNullOrWhiteSpace(crc32) ? crc32 : matchedDatEntry?.Crc32;

                    if (_gameCatalogService.TryFindGameByHash(series.CatalogId, lookupSha256, lookupSha1, lookupMd5, lookupCrc, out var catalogMatch) &&
                        catalogMatch != null)
                    {
                        var hashMatchedEpisode = games.FirstOrDefault(g => g.CatalogId > 0 && g.CatalogId == catalogMatch.CatalogId);
                        if (hashMatchedEpisode != null)
                        {
                            return hashMatchedEpisode;
                        }
                    }
                }

                var datRawName = !string.IsNullOrWhiteSpace(matchedDatEntry?.GameName)
                    ? matchedDatEntry.GameName
                    : (!string.IsNullOrWhiteSpace(matchedDatEntry?.RomName)
                        ? Path.GetFileNameWithoutExtension(matchedDatEntry.RomName)
                        : null);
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

                var matchedDatFile = matchedDatEntry != null && matchedDatEntry.DatFileId > 0 && _datCacheService != null
                    ? _datCacheService.GetDatFileById(matchedDatEntry.DatFileId)
                    : null;
                var datCategoryOrName = !string.IsNullOrWhiteSpace(matchedDatFile?.Category)
                    ? matchedDatFile.Category
                    : matchedDatFile?.Name;
                var effectiveVerificationSource = matchedDatEntry != null
                    ? (string.IsNullOrWhiteSpace(matchedDatEntry.SmdbPath)
                        ? datCategoryOrName
                        : (string.IsNullOrWhiteSpace(datCategoryOrName)
                            ? $"HTGDB | {matchedDatEntry.SmdbPath}"
                            : $"{datCategoryOrName} | {matchedDatEntry.SmdbPath}"))
                    : null;

                var isBios = RegionHelper.IsBios(bestTitle, datRawName ?? romName, parsedDat?.DumpTags ?? parsedRom?.DumpTags, effectiveVerificationSource);
                int seasonNum;
                bool hasExplicitRegion;
                if (isBios)
                {
                    seasonNum = GameCatalogProxy.RegionBios;
                    hasExplicitRegion = true;
                }
                else if (matchedDatEntry != null)
                {
                    seasonNum = GameCatalogProxy.ClassifyRegionAndCategoryDetailed(
                        datRawName ?? Path.GetFileNameWithoutExtension(romName),
                        parsedDat,
                        effectiveVerificationSource,
                        allowMagazinesAndBooks: true,
                        explicitDatRegion: matchedDatEntry.Region,
                        out hasExplicitRegion);
                }
                else
                {
                    seasonNum = parsedRom?.RegionNumber ?? GameCatalogProxy.RegionOtherRegions;
                    hasExplicitRegion = parsedRom?.Regions != null && parsedRom.Regions.Count > 0;
                }

                var targetVersion = !string.IsNullOrWhiteSpace(datRawName)
                    ? GameCatalogProxy.ExtractRevisionTag(datRawName, parsedDat, seasonNum)
                    : GameCatalogProxy.ExtractRevisionTag(Path.GetFileName(romName), parsedRom, seasonNum);

                // When a checksum matched a DAT entry, match on authoritative title, region, and version first.
                var regionMatches = games.Where(g => g.Title != null &&
                    g.RegionNumber == seasonNum &&
                    (candidateTitles.Contains(g.Title) ||
                     cleanCandidates.Contains(g.Title.CleanSeriesTitle()))).ToList();

                var matched = RomIntakePipeline.SelectBestEditionMatch(regionMatches, datRawName, targetVersion);

                if (matched == null && !hasExplicitRegion)
                {
                    var crossRegionMatches = games.Where(g => g.Title != null && (
                        candidateTitles.Contains(g.Title) ||
                        cleanCandidates.Contains(g.Title.CleanSeriesTitle()))).ToList();

                    matched = RomIntakePipeline.SelectBestEditionMatch(crossRegionMatches, datRawName, targetVersion);
                }

                if (matched != null)
                {
                    return matched;
                }

                if (_episodeService != null)
                {
                    foreach (var cand in candidateTitles)
                    {
                        var ep = _episodeService.FindEpisodeByTitle(series.Id, seasonNum, cand);
                        if (ep != null)
                        {
                            return ep;
                        }
                    }

                    var fuzzyMatched = games.FirstOrDefault(g => g.Title != null &&
                        g.RegionNumber == seasonNum &&
                        cleanCandidates.Any(c => !string.IsNullOrWhiteSpace(c) && c.Length >= 4 &&
                            (string.Equals(g.Title.CleanSeriesTitle(), c, StringComparison.OrdinalIgnoreCase) ||
                             (Math.Abs(g.Title.CleanSeriesTitle().Length - c.Length) <= 3 &&
                              (g.Title.CleanSeriesTitle().StartsWith(c) || c.StartsWith(g.Title.CleanSeriesTitle()))))));
                    if (fuzzyMatched != null)
                    {
                        return fuzzyMatched;
                    }

                    if (!allowCreateEpisode)
                    {
                        return null;
                    }

                    var nextEpNum = games
                        .Where(e => e.RegionNumber == seasonNum)
                        .Select(e => e.GameNumber)
                        .DefaultIfEmpty(0)
                        .Max() + 1;

                    var deterministicCatalogId = ComputeStablePositiveInt32(series.CatalogId + ":" + seasonNum + ":" + bestTitle + ":" + targetVersion);

                    var newEpisode = new Game
                    {
                        PlatformId = series.Id,
                        CatalogId = deterministicCatalogId,
                        RegionNumber = seasonNum,
                        GameNumber = nextEpNum,
                        AbsoluteGameNumber = nextEpNum,
                        Title = bestTitle,
                        FinaleType = targetVersion,
                        Monitored = true,
                        ReleaseDateUtc = DateTime.UtcNow
                    };

                    _episodeService.InsertMany(new List<Game> { newEpisode });
                    games.Add(newEpisode);
                    return newEpisode;
                }
            }
            else
            {
                var allPlatforms = GetAllSeries(cachedSeries);
                foreach (var platform in allPlatforms)
                {
                    var games = _episodeService?.GetEpisodeBySeries(platform.Id) ?? new List<Game>();
                    var matched = games.FirstOrDefault(g => g.Title != null && (
                        candidateTitles.Contains(g.Title) ||
                        cleanCandidates.Contains(g.Title.CleanSeriesTitle())));

                    if (matched != null)
                    {
                        return matched;
                    }
                }
            }

            return null;
        }
    }
}
