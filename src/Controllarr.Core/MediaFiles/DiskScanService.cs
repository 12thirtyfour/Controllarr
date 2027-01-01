using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Controllarr.Common;
using Controllarr.Common.Disk;
using Controllarr.Common.Extensions;
using Controllarr.Common.Instrumentation.Extensions;
using Controllarr.Core.Bios;
using Controllarr.Core.Configuration;
using Controllarr.Core.Dat;
using Controllarr.Core.IndexerSearch;
using Controllarr.Core.MediaFiles.Commands;
using Controllarr.Core.MediaFiles.Events;
using Controllarr.Core.MediaFiles.GameImport;
using Controllarr.Core.MediaFiles.LibraryImport;
using Controllarr.Core.Messaging.Commands;
using Controllarr.Core.Messaging.Events;
using Controllarr.Core.Parser;
using Controllarr.Core.Platforms;
using Controllarr.Core.RootFolders;
using NLog;

namespace Controllarr.Core.MediaFiles
{
    public interface IDiskScanService
    {
        void Scan(Platform series);
        string[] GetVideoFiles(string path, bool allDirectories = true);
        string[] GetNonVideoFiles(string path, bool allDirectories = true);
        List<string> FilterPaths(string basePath, IEnumerable<string> files, bool filterExtras = true);
    }

    public partial class DiskScanService :
        IDiskScanService,
        IExecute<RescanPlatformCommand>
    {
        private readonly IDiskProvider _diskProvider;
        private readonly IMakeImportDecision _importDecisionMaker;
        private readonly IImportApprovedGames _importApprovedGames;
        private readonly IConfigService _configService;
        private readonly IPlatformService _platformService;
        private readonly IMediaFileService _mediaFileService;
        private readonly IMediaFileTableCleanupService _mediaFileTableCleanupService;
        private readonly IRootFolderService _rootFolderService;
        private readonly IEventAggregator _eventAggregator;
        private readonly Logger _logger;
        private readonly IBiosService _biosService;
        private readonly IGameService _gameService;
        private readonly IManageCommandQueue _commandQueueManager;

        public DiskScanService(IDiskProvider diskProvider,
                               IMakeImportDecision importDecisionMaker,
                               IImportApprovedGames importApprovedEpisodes,
                               IConfigService configService,
                               IPlatformService seriesService,
                               IMediaFileService mediaFileService,
                               IMediaFileTableCleanupService mediaFileTableCleanupService,
                               IRootFolderService rootFolderService,
                               IEventAggregator eventAggregator,
                               Logger logger,
                               IBiosService biosService = null,
                               IGameService episodeService = null,
                               IManageCommandQueue commandQueueManager = null)
        {
            _diskProvider = diskProvider;
            _importDecisionMaker = importDecisionMaker;
            _importApprovedGames = importApprovedEpisodes;
            _configService = configService;
            _platformService = seriesService;
            _mediaFileService = mediaFileService;
            _mediaFileTableCleanupService = mediaFileTableCleanupService;
            _rootFolderService = rootFolderService;
            _eventAggregator = eventAggregator;
            _logger = logger;
            _biosService = biosService;
            _gameService = episodeService;
            _commandQueueManager = commandQueueManager;
        }

        private static readonly ConcurrentDictionary<int, byte> ActiveScans = new();
        private static readonly Regex ExcludedExtrasSubFolderRegex = new Regex(@"(?:\\|\/|^)(?:extras|other|samples)(?:\\|\/)", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex ExcludedSubFoldersRegex = new Regex(@"(?:\\|\/|^)(?:@eadir|\.@__thumb|bios|media|\.[^\\/]+)(?:\\|\/)", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex ExcludedExtraFilesRegex = new Regex(@"(-other\.[^.]+$)", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex ExcludedFilesRegex = new Regex(@"^\.(_|unmanic|DS_Store$)|^Thumbs\.db$", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        public void Scan(Platform series)
        {
            if (DatCatalogUpdateService.IsUpdating)
            {
                _logger.Info("Skipping library disk scan because DAT catalogs are currently updating. The library will update automatically once DAT updates complete.");
                return;
            }

            if (SmartLibraryImportService.IsImporting)
            {
                _logger.Info("Skipping library disk scan for {0} while Smart Library Import is active.", series?.Title ?? "platform");
                return;
            }

            var scanLockAcquired = false;
            if (series != null && series.Id > 0)
            {
                if (!ActiveScans.TryAdd(series.Id, 0))
                {
                    _logger.Info("Disk scan already in progress for {0}, skipping duplicate scan.", series.Title);
                    return;
                }

                scanLockAcquired = true;
            }

            try
            {
                ScanInternal(series);
            }
            finally
            {
                if (scanLockAcquired)
                {
                    ActiveScans.TryRemove(series.Id, out _);
                }
            }
        }

        private void ScanInternal(Platform platform)
        {
            if (platform != null && platform.Id > 0 && _platformService.IsSeriesDeletedWithFiles(platform.Id))
            {
                if (!string.IsNullOrWhiteSpace(platform.Path) && _diskProvider.FolderExists(platform.Path))
                {
                    _diskProvider.DeleteFolder(platform.Path, true);
                }

                return;
            }

            var rootFolder = _rootFolderService.GetBestRootFolderPath(platform.Path);

            var platformFolderExists = _diskProvider.FolderExists(platform.Path);

            if (!platformFolderExists)
            {
                var trimmedPath = platform.Path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                var candidateZips = new List<string>
                {
                    trimmedPath + ".zip",
                    trimmedPath + ".7z"
                };

                if (!string.IsNullOrWhiteSpace(rootFolder) && _diskProvider.FolderExists(rootFolder))
                {
                    candidateZips.Add(Path.Combine(rootFolder, platform.CleanTitle + ".zip"));
                    candidateZips.Add(Path.Combine(rootFolder, platform.CleanTitle + ".7z"));
                    candidateZips.Add(Path.Combine(rootFolder, platform.Title + ".zip"));
                    candidateZips.Add(Path.Combine(rootFolder, platform.Title + ".7z"));
                    if (!string.IsNullOrWhiteSpace(platform.TitleSlug))
                    {
                        candidateZips.Add(Path.Combine(rootFolder, platform.TitleSlug + ".zip"));
                        candidateZips.Add(Path.Combine(rootFolder, platform.TitleSlug + ".7z"));
                    }

                    var platformAliases = PlatformCompatibilityValidator.GetAliasesForPlatform(platform.TitleSlug ?? platform.CleanTitle);
                    foreach (var alias in platformAliases)
                    {
                        candidateZips.Add(Path.Combine(rootFolder, alias + ".zip"));
                        candidateZips.Add(Path.Combine(rootFolder, alias + ".7z"));
                    }
                }

                if (candidateZips.Any(z => _diskProvider.FileExists(z)))
                {
                    _diskProvider.CreateFolder(platform.Path);
                    SetPermissions(platform.Path);
                    platformFolderExists = true;
                }
            }

            if (!platformFolderExists)
            {
                if (!_diskProvider.FolderExists(rootFolder))
                {
                    _logger.Warn("Platform's root folder ({0}) doesn't exist.", rootFolder);
                    _eventAggregator.PublishEvent(new PlatformScanSkippedEvent(platform, SeriesScanSkippedReason.RootFolderDoesNotExist));
                    return;
                }

                if (_diskProvider.FolderEmpty(rootFolder))
                {
                    _logger.Warn("Platform's root folder ({0}) is empty.", rootFolder);
                    _eventAggregator.PublishEvent(new PlatformScanSkippedEvent(platform, SeriesScanSkippedReason.RootFolderIsEmpty));
                    return;
                }
            }

            _logger.ProgressInfo("Scanning {0}", platform.Title);

            if (!platformFolderExists)
            {
                if (_configService.CreateEmptySeriesFolders)
                {
                    if (_configService.DeleteEmptyFolders)
                    {
                        _logger.Debug("Not creating missing platform folder: {0} because delete empty platform folders is enabled", platform.Path);
                    }
                    else
                    {
                        _logger.Debug("Creating missing platform folder: {0}", platform.Path);

                        _diskProvider.CreateFolder(platform.Path);
                        SetPermissions(platform.Path);
                    }
                }
                else
                {
                    _logger.Debug("Platform folder doesn't exist: {0}", platform.Path);
                }

                CleanMediaFiles(platform, new List<string>());
                CompletedScanning(platform, new List<string>());

                return;
            }

            var romFilesStopwatch = Stopwatch.StartNew();

            List<RomFile> platformFiles = null;
            HashSet<string> existingMappedFiles = null;
            if (_mediaFileService != null && platform.Id > 0)
            {
                try
                {
                    platformFiles = _mediaFileService.GetFilesBySeries(platform.Id);
                }
                catch (Exception ex)
                {
                    _logger.Debug(ex, "Unable to load existing mapped files for {0}", platform);
                }
            }

            MigrateLegacyRegionFolders(platform, platformFiles);

            if (platformFiles != null && platformFiles.Count > 0)
            {
                existingMappedFiles = new HashSet<string>(
                    platformFiles.Select(f => Path.Combine(platform.Path, f.RelativePath)),
                    PathEqualityComparer.Instance);
            }

            var (extractedArchiveCount, discoveredFiles) = ExtractCollectionArchives(platform, existingMappedFiles);

            if (_biosService != null && !HiddenRegionsHelper.IsBiosHidden(_configService))
            {
                try
                {
                    _biosService.ScanAndVerifyPlatformBios(platform);
                }
                catch (Exception ex)
                {
                    _logger.Debug(ex, "Failed to scan and verify platform BIOS for {0}", platform);
                }
            }

            var preloadedPlatformFiles = extractedArchiveCount == 0 ? discoveredFiles : null;
            var mediaFileList = FilterPaths(platform.Path, GetVideoFilesInternal(platform.Path, true, existingMappedFiles, platform?.TitleSlug, preloadedPlatformFiles)).ToList();
            romFilesStopwatch.Stop();
            _logger.Trace("Finished getting ROM files for: {0} [{1}]", platform, romFilesStopwatch.Elapsed);

            CleanMediaFiles(platform, mediaFileList);

            platformFiles ??= new List<RomFile>();
            var unmappedFiles = MediaFileService.FilterExistingFiles(mediaFileList, platformFiles, platform);

            var decisionsStopwatch = Stopwatch.StartNew();
            var decisions = _importDecisionMaker.GetImportDecisions(unmappedFiles, platform, false);
            decisionsStopwatch.Stop();
            _logger.Trace("Import decisions complete for: {0} [{1}]", platform, decisionsStopwatch.Elapsed);
            var deletedCorruptArchives = HandleCorruptArchives(platform, decisions);
            var importResults = _importApprovedGames.Import(decisions, false);
            Controllarr.Core.MediaFiles.LibraryImport.UnmanagedDiskScanner.FlushFileHashCache();

            var importedAny = decisions != null && decisions.Count > 0 && (importResults == null || importResults.Any(r => r.Result == ImportResultType.Imported));
            var importedPaths = new HashSet<string>(PathEqualityComparer.Instance);
            if (importResults != null)
            {
                foreach (var result in importResults)
                {
                    if (result?.Result == ImportResultType.Imported &&
                        !string.IsNullOrWhiteSpace(result.ImportDecision?.LocalEpisode?.Path))
                    {
                        importedPaths.Add(result.ImportDecision.LocalEpisode.Path);
                    }
                }
            }

            // Refresh existing files after import only if decisions were processed and any files may have been moved or upgraded
            var refreshedAfterImport = false;
            if (importedAny)
            {
                platformFiles = _mediaFileService.GetFilesBySeries(platform.Id) ?? platformFiles;
                refreshedAfterImport = true;
            }

            // Update existing files that have a different file size
            var fileInfoStopwatch = Stopwatch.StartNew();
            var filesToUpdate = new List<RomFile>();
            var mediaFileSet = new HashSet<string>(mediaFileList, PathEqualityComparer.Instance);
            var fileSizeCache = new Dictionary<string, long>(PathEqualityComparer.Instance);

            foreach (var file in platformFiles)
            {
                if (string.IsNullOrWhiteSpace(file.RelativePath))
                {
                    continue;
                }

                var path = Path.Combine(platform.Path, file.RelativePath);

                if (!refreshedAfterImport && !mediaFileSet.Contains(path))
                {
                    continue;
                }

                if (file.Size > 0 && importedPaths.Contains(path))
                {
                    continue;
                }

                if (!fileSizeCache.TryGetValue(path, out var fileSize))
                {
                    try
                    {
                        fileSize = _diskProvider.GetFileSize(path);
                        fileSizeCache[path] = fileSize;
                    }
                    catch (FileNotFoundException)
                    {
                        continue;
                    }
                }

                if (file.Size == fileSize)
                {
                    continue;
                }

                file.Size = fileSize;
                filesToUpdate.Add(file);
            }

            // Update any files that had a file size change.
            if (filesToUpdate.Any())
            {
                _mediaFileService.Update(filesToUpdate);
            }

            fileInfoStopwatch.Stop();
            _logger.Trace("Reprocessing existing files complete for: {0} [{1}]", platform, fileInfoStopwatch.Elapsed);

            if (platform.Id > 0 && _platformService.IsSeriesDeletedWithFiles(platform.Id))
            {
                if (!string.IsNullOrWhiteSpace(platform.Path) && _diskProvider.FolderExists(platform.Path))
                {
                    _diskProvider.DeleteFolder(platform.Path, true);
                }

                return;
            }

            RemoveEmptyPlatformFolder(platform);

            var possibleExtraFiles = new List<string>();

            if (_diskProvider.FolderExists(platform.Path))
            {
                var extraFiles = extractedArchiveCount == 0 && !importedAny && !deletedCorruptArchives && discoveredFiles != null
                    ? GetNonVideoFilesInternal(platform.Path, true, discoveredFiles)
                    : GetNonVideoFiles(platform.Path);
                possibleExtraFiles = FilterPaths(platform.Path, extraFiles);
            }

            CompletedScanning(platform, possibleExtraFiles);
        }

        private bool HandleCorruptArchives(Platform platform, List<ImportDecision> decisions)
        {
            if (platform == null || decisions == null || decisions.Count == 0)
            {
                return false;
            }

            var corruptDecisions = decisions
                .Where(d => d?.LocalEpisode?.IsCorruptArchive == true && !string.IsNullOrWhiteSpace(d.LocalEpisode.Path))
                .ToList();

            if (corruptDecisions.Count == 0)
            {
                return false;
            }

            List<Game> platformGames = null;
            var gameIdsToRedownload = new HashSet<int>();
            var deletedPaths = new List<string>();

            foreach (var decision in corruptDecisions)
            {
                var corruptPath = decision.LocalEpisode.Path;
                if (string.IsNullOrWhiteSpace(platform.Path) || !platform.Path.IsParentPath(corruptPath))
                {
                    continue;
                }

                if (_diskProvider.FileExists(corruptPath))
                {
                    try
                    {
                        _diskProvider.DeleteFile(corruptPath);
                        deletedPaths.Add(corruptPath);
                        _logger.Warn("Deleted corrupt ROM archive '{0}' from {1}.", corruptPath, platform.Title);
                    }
                    catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                    {
                        _logger.Warn(ex, "Unable to delete corrupt ROM archive '{0}' from {1}.", corruptPath, platform.Title);
                        continue;
                    }
                }

                decisions.Remove(decision);

                var matchedGames = decision.LocalEpisode.Episodes?
                    .Where(g => g != null && g.Monitored && g.RomFileId == 0 && g.Id > 0)
                    .ToList();

                if ((matchedGames == null || matchedGames.Count == 0) && _gameService != null && platform.Id > 0)
                {
                    platformGames ??= _gameService.GetEpisodeBySeries(platform.Id) ?? new List<Game>();
                    var fileStem = Path.GetFileNameWithoutExtension(corruptPath);
                    var baseStem = StripTrailingParentheticals(fileStem);

                    matchedGames = platformGames
                        .Where(g => g.Monitored && g.RomFileId == 0 && g.Id > 0 &&
                                    (string.Equals(g.Title, fileStem, StringComparison.OrdinalIgnoreCase) ||
                                     (!string.IsNullOrWhiteSpace(baseStem) &&
                                      (string.Equals(g.Title, baseStem, StringComparison.OrdinalIgnoreCase) ||
                                       string.Equals(StripTrailingParentheticals(g.Title), baseStem, StringComparison.OrdinalIgnoreCase)))))
                        .ToList();
                }

                if (matchedGames != null)
                {
                    foreach (var game in matchedGames)
                    {
                        gameIdsToRedownload.Add(game.Id);
                    }
                }
            }

            if (deletedPaths.Count > 0)
            {
                FileHashCacheStore.Remove(deletedPaths);
            }

            if (gameIdsToRedownload.Count > 0 && _commandQueueManager != null)
            {
                var ids = gameIdsToRedownload.ToList();
                _commandQueueManager.Push(new GameSearchCommand(ids));
                _logger.Info("Queued replacement download search for {0} game(s) after removing corrupt archive(s) in {1}.", ids.Count, platform.Title);
            }

            return deletedPaths.Count > 0;
        }

        private static string StripTrailingParentheticals(string title)
        {
            if (string.IsNullOrWhiteSpace(title))
            {
                return string.Empty;
            }

            return Regex.Replace(title, @"\s*(?:\([^)]*\)|\[[^\]]*\])+\s*$", string.Empty).Trim();
        }

        private void CleanMediaFiles(Platform platform, List<string> mediaFileList)
        {
            _logger.Debug("{0} Cleaning up media files in DB", platform);
            _mediaFileTableCleanupService.Clean(platform, mediaFileList);
        }

        private void CompletedScanning(Platform platform, List<string> possibleExtraFiles)
        {
            _logger.Info("Completed scanning disk for {0}", platform.Title);
            _eventAggregator.PublishEvent(new PlatformScannedEvent(platform, possibleExtraFiles));
        }

        public void Execute(RescanPlatformCommand message)
        {
            if (DatCatalogUpdateService.IsUpdating)
            {
                _logger.Info("Skipping library disk scan because DAT catalogs are currently updating. The library will update automatically once DAT updates complete.");
                return;
            }

            if (message.PlatformId.HasValue)
            {
                var platform = _platformService.GetSeries(message.PlatformId.Value);
                Scan(platform);
            }
            else
            {
                var allPlatforms = _platformService.GetAllSeries();

                foreach (var platform in allPlatforms)
                {
                    ProgressMessaging.ProgressMessageContext.CancellationToken.ThrowIfCancellationRequested();
                    Scan(platform);
                }
            }
        }
    }
}
