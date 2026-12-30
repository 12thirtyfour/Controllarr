using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using Controllarr.Common.EnvironmentInfo;
using Controllarr.Common.Http;
using Controllarr.Core.Dat;
using Controllarr.Core.Download;
using Controllarr.Core.Games;
using Controllarr.Core.History;
using Controllarr.Core.Indexers;
using Controllarr.Core.MetadataSource.Game;
using Controllarr.Core.Platforms;
using Controllarr.Core.RootFolders;
using NLog;

namespace Controllarr.Core.Bios
{
    public interface IBiosService
    {
        bool VerifyBios(string filePath, string expectedMd5, string expectedSha1);
        List<BiosFile> GetCatalog(string platformSlug = null);
        List<BiosFile> ScanAndVerifyBiosDirectory(string biosDirectory, string platformSlug = null);
        List<BiosFile> DownloadMissingBios(string platformSlug = null, string fileName = null, bool onlyRequired = false);
        bool IsKnownBiosFileName(string fileName);
        bool TryGetBiosFile(string fileName, out BiosFile biosFile, string platformSlug = null);
        bool ProcessCandidateBiosFile(string sourceFilePath, Platform series, bool move = false);
        void ScanAndVerifyPlatformBios(Platform series);
        void DeletePlatformBiosFiles(Platform series);
        int SyncFirmwareUpdates(IEnumerable<string> platformSlugs = null);
    }

    public partial class BiosService : IBiosService
    {
        private static readonly Logger StaticLogger = LogManager.GetCurrentClassLogger();

        private readonly ConcurrentDictionary<string, (long Length, long LastWriteTicks, string Md5, string Sha1)> _biosHashCache =
            new ConcurrentDictionary<string, (long Length, long LastWriteTicks, string Md5, string Sha1)>(StringComparer.OrdinalIgnoreCase);

        private readonly object _biosFileWriteLock = new object();

        private readonly Logger _logger;
        private readonly IPlatformService _seriesService;
        private readonly IRootFolderService _rootFolderService;
        private readonly IHttpClient _httpClient;
        private readonly IAppFolderInfo _appFolderInfo;
        private readonly IEpisodeRepository _episodeRepository;
        private readonly IHistoryRepository _historyRepository;
        private readonly IGameCatalogService _gameCatalogService;
        private readonly IIndexerFactory _indexerFactory;
        private readonly IDownloadClientRepository _downloadClientRepository;
        private readonly IDatCacheService _datCacheService;
        private readonly object _firmwareSyncLock = new object();
        private bool _firmwareCacheLoaded;
        private List<DarthsternieFirmwareEntry> _syncedFirmwareEntries = new List<DarthsternieFirmwareEntry>();

        public BiosService(
            Logger logger,
            IPlatformService seriesService = null,
            IRootFolderService rootFolderService = null,
            IHttpClient httpClient = null,
            IAppFolderInfo appFolderInfo = null,
            IEpisodeRepository episodeRepository = null,
            IHistoryRepository historyRepository = null,
            IGameCatalogService gameCatalogService = null,
            IIndexerFactory indexerFactory = null,
            IDownloadClientRepository downloadClientRepository = null,
            IDatCacheService datCacheService = null)
        {
            _logger = logger;
            _seriesService = seriesService;
            _rootFolderService = rootFolderService;
            _httpClient = httpClient;
            _appFolderInfo = appFolderInfo;
            _episodeRepository = episodeRepository;
            _historyRepository = historyRepository;
            _gameCatalogService = gameCatalogService;
            _indexerFactory = indexerFactory;
            _downloadClientRepository = downloadClientRepository;
            _datCacheService = datCacheService;
        }

        public List<BiosFile> GetCatalog(string platformSlug = null)
        {
            var query = GetEffectiveCatalogEntries();

            if (!string.IsNullOrWhiteSpace(platformSlug))
            {
                var normalized = ResolveBiosGroupKey(platformSlug.Trim());
                query = query.Where(b => string.Equals(b.GamePlatform, normalized, StringComparison.OrdinalIgnoreCase));
            }

            var catalog = query.ToList();
            AppendDatDiscoveredBiosEntries(catalog, platformSlug);
            PopulatePlatformBiosStatus(catalog, platformSlug);
            return catalog
                .OrderBy(b => b.PlatformTitle, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        public List<BiosFile> ScanAndVerifyBiosDirectory(string biosDirectory, string platformSlug = null)
        {
            var catalog = GetCatalog(platformSlug);

            if (string.IsNullOrWhiteSpace(biosDirectory) || !Directory.Exists(biosDirectory))
            {
                return catalog;
            }

            var existingFiles = Directory.GetFiles(biosDirectory, "*.*", SearchOption.AllDirectories);

            foreach (var entry in catalog)
            {
                var matchingFile = existingFiles.FirstOrDefault(f =>
                        string.Equals(Path.GetFileName(f), entry.FileName, StringComparison.OrdinalIgnoreCase))
                    ?? existingFiles.FirstOrDefault(f =>
                        IsCompressedArchive(f) &&
                        string.Equals(Path.GetFileNameWithoutExtension(f), Path.GetFileNameWithoutExtension(entry.FileName), StringComparison.OrdinalIgnoreCase));

                if (matchingFile != null)
                {
                    entry.ResolvedPath = FormatDisplayPath(matchingFile);
                    var valid = VerifyBios(matchingFile, entry.ExpectedMd5, entry.ExpectedSha1);
                    if (!valid && IsCompressedArchive(matchingFile) && !entry.FileName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                    {
                        var targetRawPath = Path.Combine(Path.GetDirectoryName(matchingFile), entry.FileName);
                        valid = TryExtractBiosFromArchive(matchingFile, targetRawPath, entry);
                        if (valid)
                        {
                            entry.ResolvedPath = FormatDisplayPath(targetRawPath);
                        }
                    }

                    if (valid)
                    {
                        entry.IsVerified = true;
                        entry.Status = 1;
                    }
                    else
                    {
                        _logger.Warn("BIOS file {0} at {1} failed hash verification. Discarding invalid file and replacing with verified copy.", entry.FileName, matchingFile);
                        try
                        {
                            File.Delete(matchingFile);
                        }
                        catch (Exception ex)
                        {
                            _logger.Error(ex, "Failed to discard invalid BIOS file at {0}", matchingFile);
                        }

                        var targetDir = Path.GetDirectoryName(matchingFile);
                        var replaced = TryDownloadAndVerifyBios(entry, targetDir, platformSlug);
                        if (replaced)
                        {
                            entry.IsVerified = true;
                            entry.Status = 1;
                        }
                        else
                        {
                            entry.IsVerified = false;
                            entry.Status = 2;
                        }
                    }
                }
                else
                {
                    var baseName = Path.GetFileNameWithoutExtension(entry.FileName);
                    var candidateArchive = existingFiles.FirstOrDefault(f =>
                        string.Equals(Path.GetFileName(f), $"{entry.FileName}.zip", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(Path.GetFileName(f), $"{baseName}.zip", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(Path.GetFileName(f), $"{entry.FileName}.7z", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(Path.GetFileName(f), $"{baseName}.7z", StringComparison.OrdinalIgnoreCase));

                    if (candidateArchive != null)
                    {
                        var targetExtractPath = Path.Combine(Path.GetDirectoryName(candidateArchive), entry.FileName);
                        if (TryExtractBiosFromArchive(candidateArchive, targetExtractPath, entry))
                        {
                            entry.ResolvedPath = FormatDisplayPath(targetExtractPath);
                            entry.IsVerified = true;
                            entry.Status = 1;
                        }
                    }
                }
            }

            return catalog;
        }

        public List<BiosFile> DownloadMissingBios(string platformSlug = null, string fileName = null, bool onlyRequired = false)
        {
            var catalog = GetCatalog(platformSlug);
            var targets = catalog
                .Where(b => !b.IsVerified &&
                            (!onlyRequired || b.IsRequired) &&
                            (string.IsNullOrWhiteSpace(fileName) ||
                             string.Equals(b.FileName, fileName.Trim(), StringComparison.OrdinalIgnoreCase)))
                .ToList();

            var preloadedSeries = _seriesService?.GetAllSeries() ?? new List<Platform>();
            var preloadedRootFolders = _rootFolderService?.All();

            foreach (var entry in targets)
            {
                var targetDir = ResolveTargetBiosDirectory(entry.GamePlatform, platformSlug, preloadedSeries, preloadedRootFolders);
                if (string.IsNullOrWhiteSpace(targetDir))
                {
                    targetDir = Path.Combine(
                        _appFolderInfo?.AppDataFolder ?? Path.GetTempPath(),
                        "bios",
                        entry.GamePlatform);
                }

                TryDownloadAndVerifyBios(entry, targetDir, platformSlug);
            }

            return catalog;
        }

        public bool IsKnownBiosFileName(string fileName)
        {
            if (string.IsNullOrWhiteSpace(fileName))
            {
                return false;
            }

            var cleanName = Path.GetFileName(fileName);
            return GetEffectiveCatalogEntries().Any(b => string.Equals(b.FileName, cleanName, StringComparison.OrdinalIgnoreCase)) ||
                   AlternateBiosHashesByFileName.ContainsKey(cleanName);
        }

        public bool TryGetBiosFile(string fileName, out BiosFile biosFile, string platformSlug = null)
        {
            biosFile = null;
            if (string.IsNullOrWhiteSpace(fileName))
            {
                return false;
            }

            var cleanName = Path.GetFileName(fileName);
            var normalizedGroup = string.IsNullOrWhiteSpace(platformSlug) ? null : ResolveBiosGroupKey(platformSlug);
            var catalog = GetEffectiveCatalogEntries().ToList();

            var candidate = catalog.FirstOrDefault(b =>
                string.Equals(b.FileName, cleanName, StringComparison.OrdinalIgnoreCase) &&
                (normalizedGroup == null || string.Equals(b.GamePlatform, normalizedGroup, StringComparison.OrdinalIgnoreCase)));

            if (candidate != null)
            {
                biosFile = CloneBiosFile(candidate);
                return true;
            }

            if (AlternateBiosHashesByFileName.ContainsKey(cleanName))
            {
                var altMatch = catalog.FirstOrDefault(b =>
                    string.Equals(b.FileName, cleanName, StringComparison.OrdinalIgnoreCase));
                if (altMatch != null)
                {
                    biosFile = CloneBiosFile(altMatch);
                    return true;
                }
            }

            return false;
        }

        public bool ProcessCandidateBiosFile(string sourceFilePath, Platform series, bool move = false)
        {
            if (series == null || string.IsNullOrWhiteSpace(series.Path) || string.IsNullOrWhiteSpace(sourceFilePath))
            {
                return false;
            }

            if (!File.Exists(sourceFilePath))
            {
                return false;
            }

            var fileName = Path.GetFileName(sourceFilePath);
            if (string.Equals(fileName, "PS3UPDAT.PUP", StringComparison.OrdinalIgnoreCase) &&
                IsInsidePs3DiscUpdateDirectory(sourceFilePath))
            {
                _logger.Debug("Skipping PS3 disc bundled firmware updater '{0}' (not a standalone system BIOS).", sourceFilePath);
                return false;
            }

            if (TryGetBiosFile(fileName, out var biosFile, series.TitleSlug))
            {
                var isValid = VerifyBios(sourceFilePath, biosFile.ExpectedMd5, biosFile.ExpectedSha1);
                if (!isValid)
                {
                    _logger.Warn("Candidate BIOS file {0} at {1} failed cryptographic verification", fileName, sourceFilePath);
                    return false;
                }

                return InstallVerifiedBiosFile(sourceFilePath, biosFile, series, move, sourceFilePath);
            }

            var isBiosNamed = RegionHelper.IsBios(fileName);
            var isInBiosDir = sourceFilePath.Contains($"{Path.DirectorySeparatorChar}BIOS{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase) ||
                              sourceFilePath.Contains($"{Path.DirectorySeparatorChar}bios{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase) ||
                              sourceFilePath.Contains("/BIOS/", StringComparison.OrdinalIgnoreCase) ||
                              sourceFilePath.Contains("/bios/", StringComparison.OrdinalIgnoreCase);

            if (!isBiosNamed && !isInBiosDir)
            {
                return false;
            }

            var biosGroup = ResolveBiosGroupKey(series.TitleSlug);
            var platformEntries = GetEffectiveCatalogEntries()
                .Where(b => string.Equals(b.GamePlatform, biosGroup, StringComparison.OrdinalIgnoreCase))
                .ToList();

            if (platformEntries.Count == 0)
            {
                return false;
            }

            if (IsCompressedArchive(sourceFilePath))
            {
                return ProcessCandidateBiosArchiveByHash(sourceFilePath, series, platformEntries, move);
            }

            var (md5Hash, sha1Hash) = ComputeBiosHashes(sourceFilePath);
            var matchedBios = TryMatchBiosCatalogByHash(platformEntries, md5Hash, sha1Hash);
            if (matchedBios == null)
            {
                _logger.Debug("Candidate BIOS file {0} did not match any catalog hash for platform {1}", fileName, series.Title);
                return false;
            }

            return InstallVerifiedBiosFile(sourceFilePath, matchedBios, series, move, sourceFilePath);
        }

        private static bool IsInsidePs3DiscUpdateDirectory(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath))
            {
                return false;
            }

            var normalized = filePath.Replace('\\', '/');
            return normalized.Contains("/PS3_UPDATE/", StringComparison.OrdinalIgnoreCase);
        }

        private bool InstallVerifiedBiosFile(string sourceFilePath, BiosFile biosFile, Platform series, bool move, string historySourcePath)
        {
            var biosDir = Path.Combine(series.Path, "BIOS");
            var destinationPath = Path.Combine(biosDir, biosFile.FileName);

            if (string.Equals(Path.GetFullPath(sourceFilePath), Path.GetFullPath(destinationPath), StringComparison.OrdinalIgnoreCase))
            {
                _logger.Info("Verified existing BIOS file {0} for platform {1}", biosFile.FileName, series.Title);
                return true;
            }

            try
            {
                lock (_biosFileWriteLock)
                {
                    Directory.CreateDirectory(biosDir);

                    if (File.Exists(destinationPath) && VerifyBios(destinationPath, biosFile.ExpectedMd5, biosFile.ExpectedSha1))
                    {
                        if (move && File.Exists(sourceFilePath))
                        {
                            try
                            {
                                File.Delete(sourceFilePath);
                            }
                            catch (Exception deleteEx)
                            {
                                _logger.Debug(deleteEx, "Unable to delete redundant source BIOS file {0}", sourceFilePath);
                            }
                        }

                        _logger.Debug("Verified BIOS file {0} already exists at {1}; skipping redundant {2}.", biosFile.FileName, destinationPath, move ? "move" : "copy");
                        return true;
                    }

                    if (move)
                    {
                        File.Move(sourceFilePath, destinationPath, true);
                    }
                    else
                    {
                        File.Copy(sourceFilePath, destinationPath, true);
                    }

                    var verified = VerifyBios(destinationPath, biosFile.ExpectedMd5, biosFile.ExpectedSha1);
                    if (verified)
                    {
                        _logger.Info("Successfully {0} and verified BIOS file {1} to {2}", move ? "imported" : "copied", biosFile.FileName, destinationPath);
                        var fileLength = new FileInfo(destinationPath).Length;
                        RecordBiosDownloadHistory(biosFile, series.TitleSlug, destinationPath, $"file://{historySourcePath}", fileLength);
                        return true;
                    }

                    File.Delete(destinationPath);
                    return false;
                }
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "Failed to {0} BIOS file {1} to {2}", move ? "move" : "copy", sourceFilePath, destinationPath);
                return false;
            }
        }

        private bool ProcessCandidateBiosArchiveByHash(string sourceFilePath, Platform series, List<BiosFile> platformEntries, bool move)
        {
            const long MaxBiosArchiveBytes = 64L * 1024 * 1024;
            try
            {
                if (new FileInfo(sourceFilePath).Length > MaxBiosArchiveBytes)
                {
                    return false;
                }
            }
            catch (Exception ex)
            {
                _logger.Debug(ex, "Unable to inspect candidate BIOS archive size for {0}", sourceFilePath);
                return false;
            }

            if (sourceFilePath.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                var nonDirectoryEntryCount = 0;
                var matchedCount = 0;
                var biosDir = Path.Combine(series.Path, "BIOS");

                try
                {
                    using (var archive = ZipFile.OpenRead(sourceFilePath))
                    {
                        foreach (var entry in archive.Entries)
                        {
                            if (entry.FullName.EndsWith("/", StringComparison.Ordinal) ||
                                entry.FullName.EndsWith("\\", StringComparison.Ordinal))
                            {
                                continue;
                            }

                            nonDirectoryEntryCount++;
                            if (entry.Length <= 0 || entry.Length > MaxBiosArchiveBytes)
                            {
                                continue;
                            }

                            byte[] entryBytes;
                            using (var entryStream = entry.Open())
                            using (var memStream = new MemoryStream())
                            {
                                entryStream.CopyTo(memStream);
                                entryBytes = memStream.ToArray();
                            }

                            var entryMd5 = Convert.ToHexString(MD5.HashData(entryBytes)).ToLowerInvariant();
                            var entrySha1 = Convert.ToHexString(SHA1.HashData(entryBytes)).ToLowerInvariant();
                            var matchedBios = TryMatchBiosCatalogByHash(platformEntries, entryMd5, entrySha1);

                            if (matchedBios == null || matchedBios.FileName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                            {
                                continue;
                            }

                            var destinationPath = Path.Combine(biosDir, matchedBios.FileName);
                            lock (_biosFileWriteLock)
                            {
                                Directory.CreateDirectory(biosDir);

                                if (File.Exists(destinationPath) && VerifyBios(destinationPath, matchedBios.ExpectedMd5, matchedBios.ExpectedSha1))
                                {
                                    _logger.Debug("Verified BIOS file {0} already exists at {1}; skipping archive entry {2}.", matchedBios.FileName, destinationPath, entry.FullName);
                                    matchedCount++;
                                    continue;
                                }

                                File.WriteAllBytes(destinationPath, entryBytes);
                                if (VerifyBios(destinationPath, matchedBios.ExpectedMd5, matchedBios.ExpectedSha1))
                                {
                                    _logger.Info("Successfully imported and verified BIOS file {0} from archive {1} to {2}", matchedBios.FileName, sourceFilePath, destinationPath);
                                    RecordBiosDownloadHistory(matchedBios, series.TitleSlug, destinationPath, $"file://{sourceFilePath}#{entry.FullName}", entryBytes.LongLength);
                                    matchedCount++;
                                }
                                else
                                {
                                    File.Delete(destinationPath);
                                }
                            }
                        }
                    }

                    if (matchedCount > 0 && move && matchedCount == nonDirectoryEntryCount && File.Exists(sourceFilePath))
                    {
                        try
                        {
                            File.Delete(sourceFilePath);
                        }
                        catch (Exception deleteEx)
                        {
                            _logger.Debug(deleteEx, "Unable to delete source BIOS archive {0} after import", sourceFilePath);
                        }
                    }

                    return matchedCount > 0;
                }
                catch (Exception ex)
                {
                    _logger.Debug(ex, "Unable to inspect candidate BIOS zip archive {0}", sourceFilePath);
                    return false;
                }
            }

            var tempExtractDir = Path.Combine(Path.GetTempPath(), $"bios_cand_{Guid.NewGuid():N}");
            var extractedCount = 0;
            var installedCount = 0;
            try
            {
                Directory.CreateDirectory(tempExtractDir);
                if (!ExtractArchive(sourceFilePath, tempExtractDir))
                {
                    return false;
                }

                var files = Directory.GetFiles(tempExtractDir, "*.*", SearchOption.AllDirectories);
                extractedCount = files.Length;
                foreach (var extractedFile in files)
                {
                    var (md5Hash, sha1Hash) = ComputeBiosHashes(extractedFile);
                    var matchedBios = TryMatchBiosCatalogByHash(platformEntries, md5Hash, sha1Hash);
                    if (matchedBios == null || matchedBios.FileName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    if (InstallVerifiedBiosFile(extractedFile, matchedBios, series, move: false, historySourcePath: sourceFilePath))
                    {
                        installedCount++;
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.Debug(ex, "Unable to extract candidate BIOS archive {0}", sourceFilePath);
                return false;
            }
            finally
            {
                if (Directory.Exists(tempExtractDir))
                {
                    try
                    {
                        Directory.Delete(tempExtractDir, true);
                    }
                    catch (Exception cleanupEx)
                    {
                        _logger.Trace(cleanupEx, "Unable to clean up candidate BIOS extract directory {0}", tempExtractDir);
                    }
                }
            }

            if (installedCount > 0 && move && installedCount == extractedCount && File.Exists(sourceFilePath))
            {
                try
                {
                    File.Delete(sourceFilePath);
                }
                catch (Exception deleteEx)
                {
                    _logger.Debug(deleteEx, "Unable to delete source BIOS archive {0} after import", sourceFilePath);
                }
            }

            return installedCount > 0;
        }

        private BiosFile TryMatchBiosCatalogByHash(List<BiosFile> platformEntries, string actualMd5, string actualSha1)
        {
            if (platformEntries == null || platformEntries.Count == 0 ||
                (string.IsNullOrWhiteSpace(actualMd5) && string.IsNullOrWhiteSpace(actualSha1)))
            {
                return null;
            }

            foreach (var entry in platformEntries)
            {
                var hasExpectedHash = !string.IsNullOrWhiteSpace(entry.ExpectedMd5) || !string.IsNullOrWhiteSpace(entry.ExpectedSha1);
                var md5Match = string.IsNullOrWhiteSpace(entry.ExpectedMd5) ||
                               string.Equals(actualMd5, entry.ExpectedMd5, StringComparison.OrdinalIgnoreCase);
                var sha1Match = string.IsNullOrWhiteSpace(entry.ExpectedSha1) ||
                                string.Equals(actualSha1, entry.ExpectedSha1, StringComparison.OrdinalIgnoreCase);

                if ((hasExpectedHash && md5Match && sha1Match) ||
                    IsMatchingAlternateBiosHash(entry.FileName, entry.ExpectedMd5, entry.ExpectedSha1, actualMd5, actualSha1))
                {
                    return entry;
                }
            }

            return null;
        }

        public void ScanAndVerifyPlatformBios(Platform series)
        {
            if (series == null || string.IsNullOrWhiteSpace(series.Path) || !Directory.Exists(series.Path))
            {
                return;
            }

            var biosDir = Path.Combine(series.Path, "BIOS");
            if (!Directory.Exists(biosDir))
            {
                Directory.CreateDirectory(biosDir);
            }

            try
            {
                var looseFiles = Directory.GetFiles(series.Path, "*.*", SearchOption.AllDirectories);
                foreach (var file in looseFiles)
                {
                    var fileName = Path.GetFileName(file);
                    if (IsKnownBiosFileName(fileName))
                    {
                        var dir = Path.GetDirectoryName(file);
                        if (!string.Equals(Path.GetFullPath(dir ?? string.Empty), Path.GetFullPath(biosDir), StringComparison.OrdinalIgnoreCase))
                        {
                            ProcessCandidateBiosFile(file, series, move: true);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.Debug(ex, "Error checking loose BIOS files in {0}", series.Path);
            }

            ScanAndVerifyBiosDirectory(biosDir, series.TitleSlug);
        }

        public void DeletePlatformBiosFiles(Platform series)
        {
            if (series == null)
            {
                return;
            }

            var candidateDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            if (!string.IsNullOrWhiteSpace(series.Path))
            {
                candidateDirs.Add(Path.Combine(series.Path, "BIOS"));
                candidateDirs.Add(Path.Combine(series.Path, "bios"));
            }

            var slug = series.TitleSlug ?? string.Empty;
            var biosGroupKey = ResolveBiosGroupKey(slug);
            var otherSeriesSharesGroup = false;

            if (!string.IsNullOrWhiteSpace(biosGroupKey) && _seriesService != null)
            {
                try
                {
                    var allSeries = _seriesService.GetAllSeries() ?? new List<Platform>();
                    otherSeriesSharesGroup = allSeries.Any(s =>
                        s.Id != series.Id &&
                        !string.IsNullOrWhiteSpace(s.TitleSlug) &&
                        string.Equals(ResolveBiosGroupKey(s.TitleSlug), biosGroupKey, StringComparison.OrdinalIgnoreCase));
                }
                catch (Exception ex)
                {
                    _logger?.Debug(ex, "Unable to check remaining platforms for shared BIOS group {0}", biosGroupKey);
                }
            }

            if (!otherSeriesSharesGroup && !string.IsNullOrWhiteSpace(biosGroupKey))
            {
                try
                {
                    var rootFolders = _rootFolderService?.All();
                    if (rootFolders != null)
                    {
                        var folderName = PlatformDisplayNames.TryGetValue(biosGroupKey, out var title)
                            ? title.Split('(')[0].Replace("/", "-").Trim()
                            : biosGroupKey;

                        foreach (var root in rootFolders)
                        {
                            if (!string.IsNullOrWhiteSpace(root?.Path))
                            {
                                candidateDirs.Add(Path.Combine(root.Path, folderName, "BIOS"));
                                candidateDirs.Add(Path.Combine(root.Path, folderName, "bios"));
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    _logger?.Debug(ex, "Unable to resolve root BIOS directories for platform {0}", series.Title);
                }

                if (_appFolderInfo != null && !string.IsNullOrWhiteSpace(_appFolderInfo.AppDataFolder))
                {
                    candidateDirs.Add(Path.Combine(_appFolderInfo.AppDataFolder, "bios", biosGroupKey));
                    if (!string.IsNullOrWhiteSpace(slug))
                    {
                        candidateDirs.Add(Path.Combine(_appFolderInfo.AppDataFolder, "bios", slug));
                    }
                }
            }

            foreach (var dir in candidateDirs)
            {
                if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir))
                {
                    continue;
                }

                try
                {
                    _logger?.Info("Deleting BIOS directory for platform {0}: {1}", series.Title, dir);
                    Directory.Delete(dir, true);
                }
                catch (Exception ex)
                {
                    _logger?.Warn(ex, "Unable to delete BIOS directory {0} for platform {1}", dir, series.Title);
                }
            }
        }
    }
}
