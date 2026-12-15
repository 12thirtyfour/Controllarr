using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NLog;
using NzbDrone.Common;
using NzbDrone.Common.Disk;
using NzbDrone.Common.Extensions;
using NzbDrone.Common.Instrumentation.Extensions;
using NzbDrone.Core.Bios;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.Dat;
using NzbDrone.Core.Games;
using NzbDrone.Core.IndexerSearch;
using NzbDrone.Core.MediaFiles.Archive;
using NzbDrone.Core.MediaFiles.Commands;
using NzbDrone.Core.MediaFiles.Disc;
using NzbDrone.Core.MediaFiles.Events;
using NzbDrone.Core.MediaFiles.GameImport;
using NzbDrone.Core.MediaFiles.LibraryImport;
using NzbDrone.Core.Messaging.Commands;
using NzbDrone.Core.Messaging.Events;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Platforms;
using NzbDrone.Core.RootFolders;

namespace NzbDrone.Core.MediaFiles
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
            MigrateLegacySeasonFolders(series);

            HashSet<string> existingMappedFiles = null;
            if (_mediaFileService != null && series.Id > 0)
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

            ExtractCollectionArchives(series, existingMappedFiles);

            if (_biosService != null)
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

            var mediaFileList = FilterPaths(series.Path, GetVideoFilesInternal(series.Path, true, existingMappedFiles, series?.TitleSlug)).ToList();
            videoFilesStopwatch.Stop();
            _logger.Trace("Finished getting ROM files for: {0} [{1}]", series, videoFilesStopwatch.Elapsed);

            CleanMediaFiles(series, mediaFileList);

            var seriesFiles = _mediaFileService.GetFilesBySeries(series.Id);
            var unmappedFiles = MediaFileService.FilterExistingFiles(mediaFileList, seriesFiles, series);

            var decisionsStopwatch = Stopwatch.StartNew();
            var decisions = _importDecisionMaker.GetImportDecisions(unmappedFiles, series, false);
            decisionsStopwatch.Stop();
            _logger.Trace("Import decisions complete for: {0} [{1}]", series, decisionsStopwatch.Elapsed);
            HandleCorruptArchives(series, decisions);
            _importApprovedEpisodes.Import(decisions, false);
            NzbDrone.Core.MediaFiles.LibraryImport.UnmanagedDiskScanner.FlushFileHashCache();

            // Refresh existing files after import in case any files were moved or upgraded
            seriesFiles = _mediaFileService.GetFilesBySeries(series.Id);

            // Update existing files that have a different file size

            var fileInfoStopwatch = Stopwatch.StartNew();
            var filesToUpdate = new List<RomFile>();

            foreach (var file in seriesFiles)
            {
                var path = Path.Combine(series.Path, file.RelativePath);
                long fileSize;

                try
                {
                    fileSize = _diskProvider.GetFileSize(path);
                }
                catch (FileNotFoundException)
                {
                    continue;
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
            _logger.Trace("Reprocessing existing files complete for: {0} [{1}]", series, decisionsStopwatch.Elapsed);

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
                var extraFiles = GetNonVideoFiles(series.Path);
                possibleExtraFiles = FilterPaths(series.Path, extraFiles);
            }

            CompletedScanning(series, possibleExtraFiles);
        }

        private void HandleCorruptArchives(Platform series, List<ImportDecision> decisions)
        {
            if (series == null || decisions == null || decisions.Count == 0)
            {
                return;
            }

            var corruptDecisions = decisions
                .Where(d => d?.LocalEpisode?.IsCorruptArchive == true && !string.IsNullOrWhiteSpace(d.LocalEpisode.Path))
                .ToList();

            if (corruptDecisions.Count == 0)
            {
                return;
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

        private string[] GetVideoFilesInternal(string path, bool allDirectories, HashSet<string> knownExistingFiles, string platformSlug = null)
        {
            _logger.Debug("Scanning '{0}' for ROM files", path);

            var filesOnDisk = _diskProvider.GetFiles(path, allDirectories).ToList();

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
            _logger.Debug("Scanning '{0}' for non-ROM files", path);

            var filesOnDisk = _diskProvider.GetFiles(path, allDirectories).ToList();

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

        private void ExtractCollectionArchives(Platform series, HashSet<string> existingMappedFiles = null)
        {
            var archiveFiles = new List<string>();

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
                archiveFiles.AddRange(_diskProvider.GetFiles(series.Path, true)
                    .Where(f => ArchiveRepackService.IsArchiveExtension(Path.GetExtension(f))));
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

            const int maxNestedArchiveDepth = 5;
            var nestedArchiveQueue = new Queue<(string ArchivePath, int Depth)>();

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

                var archiveExt = Path.GetExtension(archiveFile);
                if (!ArchiveRepackService.IsArchiveExtension(archiveExt))
                {
                    continue;
                }

                if (ArchiveRepackService.IsSplitChipRomZip(archiveFile, series?.TitleSlug))
                {
                    _logger.Debug("Skipping collection extraction for split-chip ROMset archive '{0}' ({1})", archiveFileName, series?.Title);
                    continue;
                }

                var deleteArchiveAfterExtract = false;

                try
                {
                    var rawEntryPaths = ArchiveRepackService.ListArchiveEntryPaths(archiveFile);
                    if (rawEntryPaths.Count == 0)
                    {
                        continue;
                    }

                    var normalizedEntries = rawEntryPaths
                        .Select(raw => (Raw: raw, Normalized: ArchiveRepackService.NormalizeArchiveEntryPath(raw)))
                        .Where(x => !string.IsNullOrWhiteSpace(x.Normalized))
                        .ToList();

                    var biosEntryKeys = new HashSet<string>(
                        normalizedEntries
                            .Where(x =>
                            {
                                var name = Path.GetFileName(x.Normalized);
                                if (ArchiveRepackService.IsJunkEntry(x.Normalized, name))
                                {
                                    return false;
                                }

                                if (_biosService != null && _biosService.IsKnownBiosFileName(name))
                                {
                                    return true;
                                }

                                var segments = x.Normalized.Split('/', StringSplitOptions.RemoveEmptyEntries);
                                return segments.Any(s => string.Equals(s, "BIOS", StringComparison.OrdinalIgnoreCase));
                            })
                            .Select(x => x.Normalized),
                        StringComparer.OrdinalIgnoreCase);

                    var validExtensions = MediaFileExtensions.RomExtensions;
                    var gameEntryKeys = normalizedEntries
                        .Where(x =>
                        {
                            var name = Path.GetFileName(x.Normalized);
                            if (ArchiveRepackService.IsJunkEntry(x.Normalized, name) ||
                                ArchiveRepackService.IsNonRomArchiveJunkFile(x.Normalized))
                            {
                                return false;
                            }

                            var ext = Path.GetExtension(name);
                            return validExtensions.Contains(ext) ||
                                   DiscSheetHelper.IsCompanionTrackExtension(ext) ||
                                   ArchiveRepackService.IsArchiveExtension(ext);
                        })
                        .Select(x => x.Normalized)
                        .ToList();

                    var gameEntryKeySet = new HashSet<string>(gameEntryKeys, StringComparer.OrdinalIgnoreCase);

                    var cueEntries = gameEntryKeys.Where(p =>
                        DiscSheetHelper.IsDiscSheetExtension(Path.GetExtension(p))).ToList();

                    var hasNestedArchives = gameEntryKeys.Any(p =>
                        ArchiveRepackService.IsArchiveExtension(Path.GetExtension(p)));

                    var isSingleMultiTrack = cueEntries.Count == 1 && !hasNestedArchives &&
                        gameEntryKeys.Select(p => Path.GetDirectoryName(p.Replace('/', Path.DirectorySeparatorChar)) ?? string.Empty).Distinct().Count() <= 1;

                    var isMultiGame = gameEntryKeys.Count > 1 && !isSingleMultiTrack;
                    var isZipArchive = archiveExt.Equals(".zip", StringComparison.OrdinalIgnoreCase);

                    var targetDirectory = Path.GetFullPath(series.Path);
                    if (!targetDirectory.EndsWith(Path.DirectorySeparatorChar.ToString()))
                    {
                        targetDirectory += Path.DirectorySeparatorChar;
                    }

                    var isInsideSeriesPath = archiveFile.StartsWith(targetDirectory, StringComparison.OrdinalIgnoreCase) ||
                                             series.Path.IsParentPath(archiveFile);

                    var shouldExtract = isInsideSeriesPath
                        ? (isMultiGame || isSingleMultiTrack || hasNestedArchives || !isZipArchive || (biosEntryKeys.Count > 0 && gameEntryKeys.Count == 0))
                        : (isMultiGame || isSingleMultiTrack || hasNestedArchives || gameEntryKeys.Count > 0 || biosEntryKeys.Count > 0);

                    if (biosEntryKeys.Count == 0 && !shouldExtract)
                    {
                        continue;
                    }

                    if (shouldExtract)
                    {
                        _logger.ProgressInfo("Extracting {0} ROMs from collection archive: {1}", gameEntryKeys.Count, Path.GetFileName(archiveFile));
                        if (!_diskProvider.FolderExists(targetDirectory))
                        {
                            _diskProvider.CreateFolder(targetDirectory);
                        }
                    }

                    var shouldCompress = RomFileMovingService.IsPlatformCompressionEnabled(series);
                    var archiveBaseName = Path.GetFileNameWithoutExtension(archiveFile);
                    var savedThisRun = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                    ArchiveRepackService.ForEachArchiveEntry(archiveFile, (rawKey, openStream) =>
                    {
                        var normalizedKey = ArchiveRepackService.NormalizeArchiveEntryPath(rawKey);
                        var entryName = Path.GetFileName(normalizedKey);

                        if (biosEntryKeys.Contains(normalizedKey))
                        {
                            var targetBiosDirectory = Path.Combine(series.Path, "BIOS");
                            if (!_diskProvider.FolderExists(targetBiosDirectory))
                            {
                                _diskProvider.CreateFolder(targetBiosDirectory);
                            }

                            var destBiosPath = Path.Combine(targetBiosDirectory, entryName);
                            try
                            {
                                using (var biosStream = openStream())
                                {
                                    _diskProvider.SaveStream(biosStream, destBiosPath);
                                }

                                if (_biosService != null)
                                {
                                    _biosService.ProcessCandidateBiosFile(destBiosPath, series, move: false);
                                }

                                _logger.Info("Extracted and verified collection BIOS {0} for {1}", entryName, series.Title);
                            }
                            catch (Exception ex)
                            {
                                _logger.Debug(ex, "Failed to extract collection BIOS entry {0}", rawKey);
                            }
                        }

                        if (!shouldExtract || !gameEntryKeySet.Contains(normalizedKey))
                        {
                            return;
                        }

                        var relativeTarget = normalizedKey.Replace('/', Path.DirectorySeparatorChar).TrimStart(Path.DirectorySeparatorChar);
                        var segments = relativeTarget.Split(Path.DirectorySeparatorChar);
                        if (segments.Length > 1 &&
                            (string.Equals(segments[0], archiveBaseName, StringComparison.OrdinalIgnoreCase) ||
                             string.Equals(segments[0], series.Title, StringComparison.OrdinalIgnoreCase) ||
                             string.Equals(segments[0], series.CleanTitle, StringComparison.OrdinalIgnoreCase) ||
                             string.Equals(segments[0], series.TitleSlug, StringComparison.OrdinalIgnoreCase)))
                        {
                            relativeTarget = string.Join(Path.DirectorySeparatorChar, segments.Skip(1));
                        }

                        if (isSingleMultiTrack && !relativeTarget.Contains(Path.DirectorySeparatorChar))
                        {
                            relativeTarget = Path.Combine(archiveBaseName, relativeTarget);
                        }
                        else if (isMultiGame && cueEntries.Count == 0)
                        {
                            var entryFileName = Path.GetFileName(relativeTarget);
                            var regionFolder = MetadataSource.Game.GameCatalogProxy.ResolveCanonicalRegionFolderForRom(normalizedKey, entryFileName);
                            relativeTarget = Path.Combine(regionFolder, entryFileName);
                        }
                        else
                        {
                            var currentSegments = relativeTarget.Split(Path.DirectorySeparatorChar);
                            if (currentSegments.Length > 1 &&
                                RegionHelper.LegacyRegionFolderMappings.TryGetValue(currentSegments[0], out var canonicalRegionFolder))
                            {
                                currentSegments[0] = canonicalRegionFolder;
                                relativeTarget = string.Join(Path.DirectorySeparatorChar, currentSegments);
                            }
                        }

                        var destinationPath = Path.GetFullPath(Path.Combine(targetDirectory, relativeTarget));
                        if (!destinationPath.StartsWith(targetDirectory, StringComparison.OrdinalIgnoreCase))
                        {
                            _logger.Warn("Archive entry '{0}' attempts path traversal outside target directory. Skipping.", rawKey);
                            return;
                        }

                        var destDir = Path.GetDirectoryName(destinationPath);
                        if (!string.IsNullOrWhiteSpace(destDir) && !_diskProvider.FolderExists(destDir))
                        {
                            _diskProvider.CreateFolder(destDir);
                        }

                        var destExt = Path.GetExtension(destinationPath);
                        var isInnerArchive = ArchiveRepackService.IsArchiveExtension(destExt);
                        if (isInnerArchive && destinationPath.PathEquals(archiveFile))
                        {
                            destinationPath = Path.Combine(destDir ?? targetDirectory, Guid.NewGuid().ToString("N")[..8] + "_" + Path.GetFileName(destinationPath));
                        }

                        if (!_diskProvider.FileExists(destinationPath) || savedThisRun.Contains(destinationPath))
                        {
                            using (var entryStream = openStream())
                            {
                                _diskProvider.SaveStream(entryStream, destinationPath);
                            }

                            savedThisRun.Add(destinationPath);

                            if (isInnerArchive)
                            {
                                nestedArchiveQueue.Enqueue((destinationPath, 1));
                            }
                            else if (shouldCompress &&
                                     !isSingleMultiTrack &&
                                     RomFileMovingService.IsZipCompressibleRom(destExt, series, destinationPath))
                            {
                                ArchiveRepackService.TryCompressFileToZipInPlace(destinationPath, out _, _logger);
                            }
                        }
                    });

                    if (shouldExtract)
                    {
                        _logger.Info("Extracted {0} ROMs from collection archive '{1}'", gameEntryKeys.Count, Path.GetFileName(archiveFile));

                        if ((isInsideSeriesPath && (isSingleMultiTrack || hasNestedArchives || !isZipArchive)) ||
                            (_configService != null && _configService.DeleteOriginalAfterConversion))
                        {
                            deleteArchiveAfterExtract = true;
                        }
                    }

                    if (deleteArchiveAfterExtract && _diskProvider.FileExists(archiveFile))
                    {
                        _diskProvider.DeleteFile(archiveFile);
                    }
                }
                catch (Exception ex)
                {
                    _logger.Warn(ex, "Failed to extract collection archive '{0}' during disk scan for {1}", archiveFile, series.Title);
                }
            }

            while (nestedArchiveQueue.Count > 0)
            {
                var (innerArchivePath, depth) = nestedArchiveQueue.Dequeue();
                if (!_diskProvider.FileExists(innerArchivePath))
                {
                    continue;
                }

                if (ArchiveRepackService.IsSplitChipRomZip(innerArchivePath, series?.TitleSlug))
                {
                    _logger.Debug("Keeping extracted split-chip ROMset archive intact: {0}", innerArchivePath);
                    continue;
                }

                try
                {
                    var rawInnerPaths = ArchiveRepackService.ListArchiveEntryPaths(innerArchivePath);
                    var validInnerPaths = rawInnerPaths
                        .Select(ArchiveRepackService.NormalizeArchiveEntryPath)
                        .Where(p =>
                        {
                            var name = Path.GetFileName(p);
                            if (ArchiveRepackService.IsJunkEntry(p, name) ||
                                ArchiveRepackService.IsNonRomArchiveJunkFile(p))
                            {
                                return false;
                            }

                            var ext = Path.GetExtension(name);
                            return MediaFileExtensions.RomExtensions.Contains(ext) ||
                                   DiscSheetHelper.IsCompanionTrackExtension(ext) ||
                                   ArchiveRepackService.IsArchiveExtension(ext);
                        })
                        .ToList();

                    if (validInnerPaths.Count == 0)
                    {
                        continue;
                    }

                    var validInnerSet = new HashSet<string>(validInnerPaths, StringComparer.OrdinalIgnoreCase);
                    var cueEntries = validInnerPaths.Where(p => DiscSheetHelper.IsDiscSheetExtension(Path.GetExtension(p))).ToList();
                    var hasNestedArchives = validInnerPaths.Any(p => ArchiveRepackService.IsArchiveExtension(Path.GetExtension(p)));
                    var isInnerZip = Path.GetExtension(innerArchivePath).Equals(".zip", StringComparison.OrdinalIgnoreCase);
                    var shouldCompress = RomFileMovingService.IsPlatformCompressionEnabled(series);

                    var zipDir = Path.GetDirectoryName(innerArchivePath);
                    var zipBaseName = Path.GetFileNameWithoutExtension(innerArchivePath);

                    if (!hasNestedArchives &&
                        cueEntries.Count == 0 &&
                        validInnerPaths.Count == 1 &&
                        isInnerZip &&
                        shouldCompress &&
                        RomFileMovingService.IsZipCompressibleRom(Path.GetExtension(validInnerPaths[0]), series))
                    {
                        Archive.ArchiveRepackService.SanitizeSingleRomZip(innerArchivePath);
                        continue;
                    }

                    var extractIntoSubfolder = !hasNestedArchives && (cueEntries.Count > 0 || validInnerPaths.Count > 1);
                    var targetRoot = extractIntoSubfolder ? Path.Combine(zipDir, zipBaseName) : zipDir;
                    if (!_diskProvider.FolderExists(targetRoot))
                    {
                        _diskProvider.CreateFolder(targetRoot);
                    }

                    var savedNested = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    ArchiveRepackService.ForEachArchiveEntry(innerArchivePath, (rawKey, openStream) =>
                    {
                        var normalizedKey = ArchiveRepackService.NormalizeArchiveEntryPath(rawKey);
                        if (!validInnerSet.Contains(normalizedKey))
                        {
                            return;
                        }

                        var targetFileName = Path.GetFileName(normalizedKey);
                        var dest = Path.Combine(targetRoot, targetFileName);
                        var entryExt = Path.GetExtension(targetFileName);
                        var isInnerMostArchive = ArchiveRepackService.IsArchiveExtension(entryExt);

                        if (isInnerMostArchive && dest.PathEquals(innerArchivePath))
                        {
                            dest = Path.Combine(targetRoot, Guid.NewGuid().ToString("N")[..8] + "_" + targetFileName);
                        }

                        if (!_diskProvider.FileExists(dest) || savedNested.Contains(dest))
                        {
                            using var stream = openStream();
                            _diskProvider.SaveStream(stream, dest);
                            savedNested.Add(dest);

                            if (isInnerMostArchive)
                            {
                                if (depth < maxNestedArchiveDepth)
                                {
                                    nestedArchiveQueue.Enqueue((dest, depth + 1));
                                }
                            }
                            else if (!extractIntoSubfolder &&
                                     shouldCompress &&
                                     RomFileMovingService.IsZipCompressibleRom(entryExt, series, dest))
                            {
                                ArchiveRepackService.TryCompressFileToZipInPlace(dest, out _, _logger);
                            }
                        }
                    });

                    _logger.Info("Extracted {0} files from nested archive '{1}'", validInnerPaths.Count, Path.GetFileName(innerArchivePath));
                    if (_diskProvider.FileExists(innerArchivePath))
                    {
                        _diskProvider.DeleteFile(innerArchivePath);
                    }
                }
                catch (Exception ex)
                {
                    _logger.Debug(ex, "Failed to inspect nested archive '{0}'", innerArchivePath);
                }
            }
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

        private void MigrateLegacySeasonFolders(Platform series)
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
                    var mappedFiles = _mediaFileService.GetFilesBySeries(series.Id);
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
                foreach (var season in series.Seasons.Where(s => s.Monitored))
                {
                    var regionName = MetadataSource.Game.GameCatalogProxy.GetRegionFolderName(season.SeasonNumber);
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

            if (message.SeriesId.HasValue)
            {
                var series = _seriesService.GetSeries(message.SeriesId.Value);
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
