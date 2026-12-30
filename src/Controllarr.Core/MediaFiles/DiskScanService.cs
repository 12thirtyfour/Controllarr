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
using Controllarr.Core.Games;
using Controllarr.Core.IndexerSearch;
using Controllarr.Core.MediaFiles.Archive;
using Controllarr.Core.MediaFiles.Commands;
using Controllarr.Core.MediaFiles.Disc;
using Controllarr.Core.MediaFiles.Events;
using Controllarr.Core.MediaFiles.GameImport;
using Controllarr.Core.MediaFiles.Intake;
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

    public class DiskScanService :
        IDiskScanService,
        IExecute<RescanPlatformCommand>
    {
        private readonly IDiskProvider _diskProvider;
        private readonly IMakeImportDecision _importDecisionMaker;
        private readonly IImportApprovedGames _importApprovedEpisodes;
        private readonly IConfigService _configService;
        private readonly IPlatformService _seriesService;
        private readonly IMediaFileService _mediaFileService;
        private readonly IMediaFileTableCleanupService _mediaFileTableCleanupService;
        private readonly IRootFolderService _rootFolderService;
        private readonly IEventAggregator _eventAggregator;
        private readonly Logger _logger;
        private readonly IBiosService _biosService;
        private readonly IGameService _episodeService;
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
            _importApprovedEpisodes = importApprovedEpisodes;
            _configService = configService;
            _seriesService = seriesService;
            _mediaFileService = mediaFileService;
            _mediaFileTableCleanupService = mediaFileTableCleanupService;
            _rootFolderService = rootFolderService;
            _eventAggregator = eventAggregator;
            _logger = logger;
            _biosService = biosService;
            _episodeService = episodeService;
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

        private void ScanInternal(Platform series)
        {
            if (series != null && series.Id > 0 && _seriesService.IsSeriesDeletedWithFiles(series.Id))
            {
                if (!string.IsNullOrWhiteSpace(series.Path) && _diskProvider.FolderExists(series.Path))
                {
                    _diskProvider.DeleteFolder(series.Path, true);
                }

                return;
            }

            var rootFolder = _rootFolderService.GetBestRootFolderPath(series.Path);

            var seriesFolderExists = _diskProvider.FolderExists(series.Path);

            if (!seriesFolderExists)
            {
                var trimmedPath = series.Path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                var candidateZips = new List<string>
                {
                    trimmedPath + ".zip",
                    trimmedPath + ".7z"
                };

                if (!string.IsNullOrWhiteSpace(rootFolder) && _diskProvider.FolderExists(rootFolder))
                {
                    candidateZips.Add(Path.Combine(rootFolder, series.CleanTitle + ".zip"));
                    candidateZips.Add(Path.Combine(rootFolder, series.CleanTitle + ".7z"));
                    candidateZips.Add(Path.Combine(rootFolder, series.Title + ".zip"));
                    candidateZips.Add(Path.Combine(rootFolder, series.Title + ".7z"));
                    if (!string.IsNullOrWhiteSpace(series.TitleSlug))
                    {
                        candidateZips.Add(Path.Combine(rootFolder, series.TitleSlug + ".zip"));
                        candidateZips.Add(Path.Combine(rootFolder, series.TitleSlug + ".7z"));
                    }

                    var platformAliases = PlatformCompatibilityValidator.GetAliasesForPlatform(series.TitleSlug ?? series.CleanTitle);
                    foreach (var alias in platformAliases)
                    {
                        candidateZips.Add(Path.Combine(rootFolder, alias + ".zip"));
                        candidateZips.Add(Path.Combine(rootFolder, alias + ".7z"));
                    }
                }

                if (candidateZips.Any(z => _diskProvider.FileExists(z)))
                {
                    _diskProvider.CreateFolder(series.Path);
                    SetPermissions(series.Path);
                    seriesFolderExists = true;
                }
            }

            if (!seriesFolderExists)
            {
                if (!_diskProvider.FolderExists(rootFolder))
                {
                    _logger.Warn("Platform's root folder ({0}) doesn't exist.", rootFolder);
                    _eventAggregator.PublishEvent(new PlatformScanSkippedEvent(series, SeriesScanSkippedReason.RootFolderDoesNotExist));
                    return;
                }

                if (_diskProvider.FolderEmpty(rootFolder))
                {
                    _logger.Warn("Platform's root folder ({0}) is empty.", rootFolder);
                    _eventAggregator.PublishEvent(new PlatformScanSkippedEvent(series, SeriesScanSkippedReason.RootFolderIsEmpty));
                    return;
                }
            }

            _logger.ProgressInfo("Scanning {0}", series.Title);

            if (!seriesFolderExists)
            {
                if (_configService.CreateEmptySeriesFolders)
                {
                    if (_configService.DeleteEmptyFolders)
                    {
                        _logger.Debug("Not creating missing platform folder: {0} because delete empty platform folders is enabled", series.Path);
                    }
                    else
                    {
                        _logger.Debug("Creating missing platform folder: {0}", series.Path);

                        _diskProvider.CreateFolder(series.Path);
                        SetPermissions(series.Path);
                    }
                }
                else
                {
                    _logger.Debug("Platform folder doesn't exist: {0}", series.Path);
                }

                CleanMediaFiles(series, new List<string>());
                CompletedScanning(series, new List<string>());

                return;
            }

            var videoFilesStopwatch = Stopwatch.StartNew();

            List<RomFile> seriesFiles = null;
            HashSet<string> existingMappedFiles = null;
            if (_mediaFileService != null && series.Id > 0)
            {
                try
                {
                    seriesFiles = _mediaFileService.GetFilesBySeries(series.Id);
                }
                catch (Exception ex)
                {
                    _logger.Debug(ex, "Unable to load existing mapped files for {0}", series);
                }
            }

            MigrateLegacyRegionFolders(series, seriesFiles);

            if (seriesFiles != null && seriesFiles.Count > 0)
            {
                existingMappedFiles = new HashSet<string>(
                    seriesFiles.Select(f => Path.Combine(series.Path, f.RelativePath)),
                    PathEqualityComparer.Instance);
            }

            var (extractedArchiveCount, discoveredFiles) = ExtractCollectionArchives(series, existingMappedFiles);

            if (_biosService != null && !HiddenRegionsHelper.IsBiosHidden(_configService))
            {
                try
                {
                    _biosService.ScanAndVerifyPlatformBios(series);
                }
                catch (Exception ex)
                {
                    _logger.Debug(ex, "Failed to scan and verify platform BIOS for {0}", series);
                }
            }

            var preloadedSeriesFiles = extractedArchiveCount == 0 ? discoveredFiles : null;
            var mediaFileList = FilterPaths(series.Path, GetVideoFilesInternal(series.Path, true, existingMappedFiles, series?.TitleSlug, preloadedSeriesFiles)).ToList();
            videoFilesStopwatch.Stop();
            _logger.Trace("Finished getting ROM files for: {0} [{1}]", series, videoFilesStopwatch.Elapsed);

            CleanMediaFiles(series, mediaFileList);

            seriesFiles ??= new List<RomFile>();
            var unmappedFiles = MediaFileService.FilterExistingFiles(mediaFileList, seriesFiles, series);

            var decisionsStopwatch = Stopwatch.StartNew();
            var decisions = _importDecisionMaker.GetImportDecisions(unmappedFiles, series, false);
            decisionsStopwatch.Stop();
            _logger.Trace("Import decisions complete for: {0} [{1}]", series, decisionsStopwatch.Elapsed);
            var deletedCorruptArchives = HandleCorruptArchives(series, decisions);
            var importResults = _importApprovedEpisodes.Import(decisions, false);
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
                seriesFiles = _mediaFileService.GetFilesBySeries(series.Id) ?? seriesFiles;
                refreshedAfterImport = true;
            }

            // Update existing files that have a different file size

            var fileInfoStopwatch = Stopwatch.StartNew();
            var filesToUpdate = new List<RomFile>();
            var mediaFileSet = new HashSet<string>(mediaFileList, PathEqualityComparer.Instance);
            var fileSizeCache = new Dictionary<string, long>(PathEqualityComparer.Instance);

            foreach (var file in seriesFiles)
            {
                if (string.IsNullOrWhiteSpace(file.RelativePath))
                {
                    continue;
                }

                var path = Path.Combine(series.Path, file.RelativePath);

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
            _logger.Trace("Reprocessing existing files complete for: {0} [{1}]", series, fileInfoStopwatch.Elapsed);

            if (series.Id > 0 && _seriesService.IsSeriesDeletedWithFiles(series.Id))
            {
                if (!string.IsNullOrWhiteSpace(series.Path) && _diskProvider.FolderExists(series.Path))
                {
                    _diskProvider.DeleteFolder(series.Path, true);
                }

                return;
            }

            RemoveEmptySeriesFolder(series);

            var possibleExtraFiles = new List<string>();

            if (_diskProvider.FolderExists(series.Path))
            {
                var extraFiles = extractedArchiveCount == 0 && !importedAny && !deletedCorruptArchives && discoveredFiles != null
                    ? GetNonVideoFilesInternal(series.Path, true, discoveredFiles)
                    : GetNonVideoFiles(series.Path);
                possibleExtraFiles = FilterPaths(series.Path, extraFiles);
            }

            CompletedScanning(series, possibleExtraFiles);
        }

        private bool HandleCorruptArchives(Platform series, List<ImportDecision> decisions)
        {
            if (series == null || decisions == null || decisions.Count == 0)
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
                if (string.IsNullOrWhiteSpace(series.Path) || !series.Path.IsParentPath(corruptPath))
                {
                    continue;
                }

                if (_diskProvider.FileExists(corruptPath))
                {
                    try
                    {
                        _diskProvider.DeleteFile(corruptPath);
                        deletedPaths.Add(corruptPath);
                        _logger.Warn("Deleted corrupt ROM archive '{0}' from {1}.", corruptPath, series.Title);
                    }
                    catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                    {
                        _logger.Warn(ex, "Unable to delete corrupt ROM archive '{0}' from {1}.", corruptPath, series.Title);
                        continue;
                    }
                }

                decisions.Remove(decision);

                var matchedGames = decision.LocalEpisode.Episodes?
                    .Where(g => g != null && g.Monitored && g.RomFileId == 0 && g.Id > 0)
                    .ToList();

                if ((matchedGames == null || matchedGames.Count == 0) && _episodeService != null && series.Id > 0)
                {
                    platformGames ??= _episodeService.GetEpisodeBySeries(series.Id) ?? new List<Game>();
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
                _logger.Info("Queued replacement download search for {0} game(s) after removing corrupt archive(s) in {1}.", ids.Count, series.Title);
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

        private void CleanMediaFiles(Platform series, List<string> mediaFileList)
        {
            _logger.Debug("{0} Cleaning up media files in DB", series);
            _mediaFileTableCleanupService.Clean(series, mediaFileList);
        }

        private void CompletedScanning(Platform series, List<string> possibleExtraFiles)
        {
            _logger.Info("Completed scanning disk for {0}", series.Title);
            _eventAggregator.PublishEvent(new PlatformScannedEvent(series, possibleExtraFiles));
        }

        public string[] GetVideoFiles(string path, bool allDirectories = true)
        {
            return GetVideoFilesInternal(path, allDirectories, null);
        }

        private string[] GetVideoFilesInternal(string path, bool allDirectories, HashSet<string> knownExistingFiles, string platformSlug = null, List<string> preloadedFiles = null)
        {
            _logger.Debug("Scanning '{0}' for ROM files", path);

            var filesOnDisk = preloadedFiles ?? _diskProvider.GetFiles(path, allDirectories).ToList();

            var mediaFileList = filesOnDisk.Where(file =>
            {
                var ext = Path.GetExtension(file);
                if (!MediaFileExtensions.Extensions.Contains(ext) && !DiscSheetHelper.IsDiscSheetExtension(ext))
                {
                    return false;
                }

                if (ext.Equals(".zip", StringComparison.OrdinalIgnoreCase) ||
                    ext.Equals(".7z", StringComparison.OrdinalIgnoreCase))
                {
                    if (knownExistingFiles != null && knownExistingFiles.Contains(file))
                    {
                        return true;
                    }

                    return !IsMultiGameCollectionArchive(file, platformSlug);
                }

                return true;
            }).ToList();

            var companionTracks = DiscSheetHelper.FindCompanionTrackFiles(mediaFileList);
            if (companionTracks.Count > 0)
            {
                mediaFileList = mediaFileList
                    .Where(f => !companionTracks.Contains(f))
                    .ToList();
            }

            _logger.Trace("{0} files were found in {1}", filesOnDisk.Count, path);
            _logger.Debug("{0} ROM files were found in {1}", mediaFileList.Count, path);

            return mediaFileList.ToArray();
        }

        private bool IsMultiGameCollectionArchive(string zipPath, string platformSlug = null)
        {
            return Archive.ArchiveRepackService.IsMultiGameArchive(zipPath, _biosService, platformSlug);
        }

        public string[] GetNonVideoFiles(string path, bool allDirectories = true)
        {
            return GetNonVideoFilesInternal(path, allDirectories, null);
        }

        private string[] GetNonVideoFilesInternal(string path, bool allDirectories, List<string> preloadedFiles)
        {
            _logger.Debug("Scanning '{0}' for non-ROM files", path);

            var filesOnDisk = preloadedFiles ?? _diskProvider.GetFiles(path, allDirectories).ToList();

            var mediaFileList = filesOnDisk.Where(file => !MediaFileExtensions.Extensions.Contains(Path.GetExtension(file)))
                                           .ToList();

            _logger.Trace("{0} files were found in {1}", filesOnDisk.Count, path);
            _logger.Debug("{0} non-ROM files were found in {1}", mediaFileList.Count, path);

            return mediaFileList.ToArray();
        }

        public List<string> FilterPaths(string basePath, IEnumerable<string> paths, bool filterExtras = true)
        {
            var filteredPaths = paths.Where(path => !ExcludedSubFoldersRegex.IsMatch(basePath.GetRelativePath(path)))
                        .Where(path => !ExcludedFilesRegex.IsMatch(Path.GetFileName(path)))
                        .Where(path => !IsBiosPathOrFile(basePath, path))
                        .ToList();

            if (filterExtras)
            {
                filteredPaths = filteredPaths.Where(path => !ExcludedExtrasSubFolderRegex.IsMatch(basePath.GetRelativePath(path)))
                                             .Where(path => !ExcludedExtraFilesRegex.IsMatch(Path.GetFileName(path)))
                                             .ToList();
            }

            return filteredPaths;
        }

        private bool IsBiosPathOrFile(string basePath, string path)
        {
            var fileName = Path.GetFileName(path);
            if (_biosService != null && _biosService.IsKnownBiosFileName(fileName))
            {
                return true;
            }

            if (RegionHelper.IsBios(fileName, null, null, path))
            {
                return true;
            }

            var relativePath = basePath.GetRelativePath(path);
            var segments = relativePath.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
            return segments.Any(s => s.Equals("bios", StringComparison.OrdinalIgnoreCase));
        }

        private (int ExtractedCount, List<string> DiscoveredFiles) ExtractCollectionArchives(Platform series, HashSet<string> existingMappedFiles = null)
        {
            var archiveFiles = new List<string>();
            List<string> discoveredFiles = null;

            if (existingMappedFiles == null && _mediaFileService != null && series.Id > 0)
            {
                try
                {
                    var mapped = _mediaFileService.GetFilesBySeries(series.Id);
                    if (mapped != null && mapped.Count > 0)
                    {
                        existingMappedFiles = new HashSet<string>(
                            mapped.Select(f => Path.Combine(series.Path, f.RelativePath)),
                            PathEqualityComparer.Instance);
                    }
                }
                catch (Exception ex)
                {
                    _logger.Debug(ex, "Unable to load existing mapped files for {0}", series);
                }
            }

            if (_diskProvider.FolderExists(series.Path))
            {
                discoveredFiles = _diskProvider.GetFiles(series.Path, true).ToList();
                archiveFiles.AddRange(discoveredFiles
                    .Where(ArchiveIntakeExtractor.IsExtractableArchiveFile));
            }

            var trimmedPath = series.Path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var folderName = Path.GetFileName(trimmedPath);
            var candidateArchives = new List<string>
            {
                trimmedPath + ".zip",
                trimmedPath + ".7z",
                trimmedPath + ".rar"
            };

            var rootFolder = _rootFolderService.GetBestRootFolderPath(series.Path);
            if (!string.IsNullOrWhiteSpace(rootFolder) && _diskProvider.FolderExists(rootFolder))
            {
                candidateArchives.Add(Path.Combine(rootFolder, folderName + ".zip"));
                candidateArchives.Add(Path.Combine(rootFolder, folderName + ".7z"));
                candidateArchives.Add(Path.Combine(rootFolder, series.CleanTitle + ".zip"));
                candidateArchives.Add(Path.Combine(rootFolder, series.CleanTitle + ".7z"));
                candidateArchives.Add(Path.Combine(rootFolder, series.Title + ".zip"));
                candidateArchives.Add(Path.Combine(rootFolder, series.Title + ".7z"));

                if (!string.IsNullOrWhiteSpace(series.TitleSlug))
                {
                    candidateArchives.Add(Path.Combine(rootFolder, series.TitleSlug + ".zip"));
                    candidateArchives.Add(Path.Combine(rootFolder, series.TitleSlug + ".7z"));
                }

                var platformAliases = PlatformCompatibilityValidator.GetAliasesForPlatform(series.TitleSlug ?? series.CleanTitle);
                foreach (var alias in platformAliases)
                {
                    candidateArchives.Add(Path.Combine(rootFolder, alias + ".zip"));
                    candidateArchives.Add(Path.Combine(rootFolder, alias + ".7z"));
                }
            }

            foreach (var cand in candidateArchives)
            {
                if (_diskProvider.FileExists(cand) && !archiveFiles.Contains(cand, PathEqualityComparer.Instance))
                {
                    archiveFiles.Add(cand);
                }
            }

            var archiveFileSet = new HashSet<string>(archiveFiles, PathEqualityComparer.Instance);
            var deleteOriginalAfterConversion = _configService != null && _configService.DeleteOriginalAfterConversion;
            var extractedCount = 0;

            foreach (var archiveFile in archiveFiles)
            {
                ProgressMessaging.ProgressMessageContext.CancellationToken.ThrowIfCancellationRequested();

                if (existingMappedFiles != null && existingMappedFiles.Contains(archiveFile))
                {
                    continue;
                }

                var archiveFileName = Path.GetFileName(archiveFile);
                if (string.IsNullOrWhiteSpace(archiveFileName) ||
                    ExcludedFilesRegex.IsMatch(archiveFileName) ||
                    ExcludedSubFoldersRegex.IsMatch(archiveFile) ||
                    ArchiveRepackService.IsJunkEntry(archiveFile, archiveFileName))
                {
                    continue;
                }

                if (!ArchiveIntakeExtractor.IsExtractableArchiveFile(archiveFile) ||
                    ArchiveIntakeExtractor.IsSecondaryMultiPartRar(archiveFile, archiveFileSet))
                {
                    continue;
                }

                try
                {
                    extractedCount += ArchiveIntakeExtractor.ExtractCollectionArchive(
                        _diskProvider,
                        archiveFile,
                        series,
                        _biosService,
                        deleteOriginalAfterConversion,
                        logger: _logger);
                }
                catch (Exception ex)
                {
                    _logger.Warn(ex, "Failed to extract collection archive '{0}' during disk scan for {1}", archiveFile, series.Title);
                }
            }

            return (extractedCount, discoveredFiles);
        }

        public static List<string> FilteredSubFolderMatches(string subfolder)
        {
            var matches = new List<string>();

            foreach (var match in ExcludedSubFoldersRegex.Matches(subfolder))
            {
                matches.Add(match.ToString());
            }

            foreach (var match in ExcludedExtrasSubFolderRegex.Matches(subfolder))
            {
                matches.Add(match.ToString());
            }

            foreach (var match in ExcludedExtraFilesRegex.Matches(subfolder))
            {
                matches.Add(match.ToString());
            }

            return matches;
        }

        private void SetPermissions(string path)
        {
            if (!_configService.SetPermissionsLinux)
            {
                return;
            }

            try
            {
                _diskProvider.SetPermissions(path, _configService.ChmodFolder, _configService.ChownGroup);
            }
            catch (Exception ex)
            {
                _logger.Warn(ex, "Unable to apply permissions to: " + path);
                _logger.Debug(ex, ex.Message);
            }
        }

        private void RemoveEmptySeriesFolder(Platform series)
        {
            if (series == null || string.IsNullOrWhiteSpace(series.Path))
            {
                return;
            }

            // Preserve freshly provisioned platform/BIOS/region folders during the initial post-add scan.
            if (series.Added > DateTime.UtcNow.AddMinutes(-5))
            {
                return;
            }

            if (_configService.DeleteEmptyFolders)
            {
                _diskProvider.RemoveEmptySubfolders(series.Path);

                if (_diskProvider.FolderEmpty(series.Path))
                {
                    _diskProvider.DeleteFolder(series.Path, true);
                }
            }
        }

        private void MigrateLegacyRegionFolders(Platform series, List<RomFile> preloadedMappedFiles = null)
        {
            if (series == null || string.IsNullOrWhiteSpace(series.Path) || !_diskProvider.FolderExists(series.Path))
            {
                return;
            }

            var hadLegacyFolder = false;
            var migratedPrefixes = new List<(string OldPrefix, string NewPrefix)>();

            foreach (var pair in RegionHelper.LegacyRegionFolderMappings)
            {
                var legacyPath = Path.Combine(series.Path, pair.Key);
                if (!_diskProvider.FolderExists(legacyPath))
                {
                    continue;
                }

                hadLegacyFolder = true;
                var targetPath = Path.Combine(series.Path, pair.Value);

                try
                {
                    if (_diskProvider.FolderEmpty(legacyPath))
                    {
                        _diskProvider.DeleteFolder(legacyPath, true);
                    }
                    else if (!_diskProvider.FolderExists(targetPath))
                    {
                        _diskProvider.MoveFolder(legacyPath, targetPath);
                        migratedPrefixes.Add((pair.Key, pair.Value));
                    }
                    else
                    {
                        foreach (var srcFile in _diskProvider.GetFiles(legacyPath, true))
                        {
                            var rel = Path.GetRelativePath(legacyPath, srcFile);
                            var destFile = Path.Combine(targetPath, rel);
                            var destDir = Path.GetDirectoryName(destFile);
                            if (!string.IsNullOrWhiteSpace(destDir) && !_diskProvider.FolderExists(destDir))
                            {
                                _diskProvider.CreateFolder(destDir);
                            }

                            if (!_diskProvider.FileExists(destFile))
                            {
                                _diskProvider.MoveFile(srcFile, destFile);
                            }
                        }

                        if (_diskProvider.GetFiles(legacyPath, true).Empty())
                        {
                            _diskProvider.DeleteFolder(legacyPath, true);
                        }

                        migratedPrefixes.Add((pair.Key, pair.Value));
                    }
                }
                catch (Exception ex)
                {
                    _logger.Debug(ex, "Unable to migrate legacy region folder {0} to {1}", legacyPath, targetPath);
                }
            }

            if (_mediaFileService != null && series.Id > 0)
            {
                try
                {
                    var migratedPairSet = migratedPrefixes.ToHashSet();
                    var mappedFiles = preloadedMappedFiles ?? _mediaFileService.GetFilesBySeries(series.Id);
                    var updatedFiles = new List<RomFile>();
                    foreach (var file in mappedFiles)
                    {
                        if (string.IsNullOrWhiteSpace(file.RelativePath))
                        {
                            continue;
                        }

                        foreach (var pair in RegionHelper.LegacyRegionFolderMappings)
                        {
                            if (file.RelativePath.StartsWith(pair.Key + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
                                file.RelativePath.StartsWith(pair.Key + "/", StringComparison.OrdinalIgnoreCase) ||
                                file.RelativePath.StartsWith(pair.Key + "\\", StringComparison.OrdinalIgnoreCase))
                            {
                                var suffix = file.RelativePath.Substring(pair.Key.Length)
                                    .TrimStart('/', '\\')
                                    .Replace('/', Path.DirectorySeparatorChar)
                                    .Replace('\\', Path.DirectorySeparatorChar);
                                var candidateRelativePath = Path.Combine(pair.Value, suffix);
                                var candidateFullPath = Path.Combine(series.Path, candidateRelativePath);
                                if (migratedPairSet.Contains((pair.Key, pair.Value)) ||
                                    _diskProvider.FileExists(candidateFullPath))
                                {
                                    file.RelativePath = candidateRelativePath;
                                    updatedFiles.Add(file);
                                    break;
                                }
                            }
                        }
                    }

                    if (updatedFiles.Count > 0)
                    {
                        try
                        {
                            _mediaFileService.Update(updatedFiles);
                        }
                        catch (Exception batchEx)
                        {
                            _logger.Warn(batchEx, "Batch relative path update failed for {0}; retrying per-file updates", series.Title);
                            foreach (var file in updatedFiles)
                            {
                                try
                                {
                                    _mediaFileService.Update(file);
                                }
                                catch (Exception itemEx)
                                {
                                    _logger.Debug(itemEx, "Unable to update migrated relative path for file {0}", file.Id);
                                }
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    _logger.Debug(ex, "Unable to update migrated relative paths for {0}", series.Title);
                }
            }

            if (hadLegacyFolder && series.RegionFolder && series.Seasons != null)
            {
                foreach (var season in series.Seasons.Where(s => s.Monitored && !HiddenRegionsHelper.IsRegionHidden(_configService, s.RegionNumber)))
                {
                    var regionName = MetadataSource.Game.GameCatalogProxy.GetRegionFolderName(season.RegionNumber);
                    if (!string.IsNullOrWhiteSpace(regionName))
                    {
                        var regionPath = Path.Combine(series.Path, regionName);
                        if (!_diskProvider.FolderExists(regionPath))
                        {
                            _diskProvider.CreateFolder(regionPath);
                        }
                    }
                }
            }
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
                var series = _seriesService.GetSeries(message.PlatformId.Value);
                Scan(series);
            }
            else
            {
                var allSeries = _seriesService.GetAllSeries();

                foreach (var series in allSeries)
                {
                    ProgressMessaging.ProgressMessageContext.CancellationToken.ThrowIfCancellationRequested();
                    Scan(series);
                }
            }
        }
    }
}
