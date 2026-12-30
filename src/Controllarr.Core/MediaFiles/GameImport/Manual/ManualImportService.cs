using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using Controllarr.Common.Disk;
using Controllarr.Common.EnsureThat;
using Controllarr.Common.Extensions;
using Controllarr.Common.Instrumentation.Extensions;
using Controllarr.Core.Bios;
using Controllarr.Core.Configuration;
using Controllarr.Core.Download;
using Controllarr.Core.Download.TrackedDownloads;
using Controllarr.Core.Games;
using Controllarr.Core.Languages;
using Controllarr.Core.MediaFiles.Archive;
using Controllarr.Core.MediaFiles.Disc;
using Controllarr.Core.MediaFiles.GameImport.Aggregation;
using Controllarr.Core.MediaFiles.Intake;
using Controllarr.Core.MediaFiles.LibraryImport;
using Controllarr.Core.Messaging.Commands;
using Controllarr.Core.Messaging.Events;
using Controllarr.Core.Parser;
using Controllarr.Core.Parser.Model;
using Controllarr.Core.Platforms;
using Controllarr.Core.ProgressMessaging;
using Controllarr.Core.Qualities;
using NLog;

namespace Controllarr.Core.MediaFiles.GameImport.Manual
{
    public interface IManualImportService
    {
        List<ManualImportItem> GetMediaFiles(int platformId, int? regionNumber);
        List<ManualImportItem> GetMediaFiles(string path, string downloadId, int? platformId, bool filterExistingFiles);
        ManualImportItem ReprocessItem(string path, string downloadId, int platformId, int? regionNumber, List<int> gameIds, string releaseGroup, QualityModel quality, List<Language> languages, int indexerFlags, ReleaseType releaseType);
    }

    public class ManualImportService : IExecute<ManualImportCommand>, IManualImportService
    {
        private readonly IDiskProvider _diskProvider;
        private readonly IParsingService _parsingService;
        private readonly IDiskScanService _diskScanService;
        private readonly IMakeImportDecision _importDecisionMaker;
        private readonly IPlatformService _seriesService;
        private readonly IGameService _episodeService;
        private readonly IImportApprovedGames _importApprovedGames;
        private readonly IAggregationService _aggregationService;
        private readonly ITrackedDownloadService _trackedDownloadService;
        private readonly IDownloadedGamesImportService _downloadedGamesImportService;
        private readonly IMediaFileService _mediaFileService;
        private readonly IEventAggregator _eventAggregator;
        private readonly IUnmanagedDiskScanner _unmanagedDiskScanner;
        private readonly IRomIntakePipeline _romIntakePipeline;
        private readonly IBiosService _biosService;
        private readonly IConfigService _configService;
        private readonly Logger _logger;

        public ManualImportService(IDiskProvider diskProvider,
                                   IParsingService parsingService,
                                   IDiskScanService diskScanService,
                                   IMakeImportDecision importDecisionMaker,
                                   IPlatformService seriesService,
                                   IGameService episodeService,
                                   IAggregationService aggregationService,
                                   IImportApprovedGames importApprovedGames,
                                   ITrackedDownloadService trackedDownloadService,
                                   IDownloadedGamesImportService downloadedGamesImportService,
                                   IMediaFileService mediaFileService,
                                   IEventAggregator eventAggregator,
                                   Logger logger,
                                   IUnmanagedDiskScanner unmanagedDiskScanner,
                                   IRomIntakePipeline romIntakePipeline,
                                   IBiosService biosService = null,
                                   IConfigService configService = null)
        {
            Ensure.That(romIntakePipeline, () => romIntakePipeline).IsNotNull();

            _diskProvider = diskProvider;
            _parsingService = parsingService;
            _diskScanService = diskScanService;
            _importDecisionMaker = importDecisionMaker;
            _seriesService = seriesService;
            _episodeService = episodeService;
            _aggregationService = aggregationService;
            _importApprovedGames = importApprovedGames;
            _trackedDownloadService = trackedDownloadService;
            _downloadedGamesImportService = downloadedGamesImportService;
            _mediaFileService = mediaFileService;
            _eventAggregator = eventAggregator;
            _logger = logger;
            _unmanagedDiskScanner = unmanagedDiskScanner;
            _romIntakePipeline = romIntakePipeline;
            _biosService = biosService;
            _configService = configService;
        }

        public List<ManualImportItem> GetMediaFiles(int platformId, int? regionNumber)
        {
            var platform = _seriesService.GetSeries(platformId);
            var directoryInfo = new DirectoryInfo(platform.Path);
            var platformFiles = regionNumber.HasValue ? _mediaFileService.GetFilesBySeason(platformId, regionNumber.Value) : _mediaFileService.GetFilesBySeries(platformId);
            var games = _episodeService.GetEpisodeBySeries(platform.Id);

            var items = platformFiles.Select(romFile => MapItem(romFile, platform, directoryInfo.Name, games)).ToList();

            if (!regionNumber.HasValue && directoryInfo.Exists)
            {
                var mediaFiles = _diskScanService.FilterPaths(platform.Path, _diskScanService.GetVideoFiles(platform.Path)).ToList();
                var unmappedFiles = MediaFileService.FilterExistingFiles(mediaFiles, platformFiles, platform);

                items.AddRange(unmappedFiles.Select(file =>
                {
                    var item = new ManualImportItem
                    {
                        Path = Path.Combine(platform.Path, file),
                        FolderName = directoryInfo.Name,
                        RelativePath = platform.Path.GetRelativePath(file),
                        Name = Path.GetFileNameWithoutExtension(file),
                        Series = platform,
                        RegionNumber = null,
                        Episodes = new List<Game>(),
                        ReleaseGroup = string.Empty,
                        Quality = new QualityModel(Quality.Unknown),
                        Languages = new List<Language> { Language.Unknown },
                        Size = _diskProvider.GetFileSize(file),
                        Rejections = Enumerable.Empty<ImportRejection>()
                    };
                    EnrichManualImportItem(item);
                    return item;
                }));
            }

            return items;
        }

        public List<ManualImportItem> GetMediaFiles(string path, string downloadId, int? platformId, bool filterExistingFiles)
        {
            if (downloadId.IsNotNullOrWhiteSpace())
            {
                var trackedDownload = _trackedDownloadService.Find(downloadId);

                if (trackedDownload?.ImportItem == null)
                {
                    return new List<ManualImportItem>();
                }

                path = trackedDownload.ImportItem.OutputPath.FullPath;
            }

            if (!_diskProvider.FolderExists(path))
            {
                if (!_diskProvider.FileExists(path))
                {
                    return new List<ManualImportItem>();
                }

                var ext = Path.GetExtension(path);
                var isArchiveFile = ArchiveIntakeExtractor.IsExtractableArchiveFile(path);

                if (isArchiveFile &&
                    !ArchiveRepackService.HasNestedArchiveEntries(path) &&
                    (ext.Equals(".zip", StringComparison.OrdinalIgnoreCase) || ext.Equals(".7z", StringComparison.OrdinalIgnoreCase)) &&
                    _unmanagedDiskScanner != null)
                {
                    var scanned = _unmanagedDiskScanner.Scan(path);
                    if (scanned != null && scanned.Count > 0)
                    {
                        return EnrichAndFilterScannedItems(scanned, platformId, downloadId, false);
                    }
                }

                if (isArchiveFile)
                {
                    var extractedDir = TryExtractNestedArchiveForManualImport(path);
                    if (!string.IsNullOrWhiteSpace(extractedDir))
                    {
                        if (_unmanagedDiskScanner != null)
                        {
                            var scannedExtracted = _unmanagedDiskScanner.Scan(extractedDir);
                            if (scannedExtracted != null && scannedExtracted.Count > 0)
                            {
                                return EnrichAndFilterScannedItems(scannedExtracted, platformId, downloadId, filterExistingFiles);
                            }
                        }

                        return ProcessFolder(extractedDir, extractedDir, downloadId, platformId, filterExistingFiles);
                    }
                }

                var rootFolder = Path.GetDirectoryName(path);
                return new List<ManualImportItem> { ProcessFile(rootFolder, rootFolder, path, downloadId) };
            }

            if (Directory.Exists(path))
            {
                var allSeries = _seriesService.GetAllSeries() ?? new List<Platform>();
                var isManagedLibraryPath = allSeries.Any(s =>
                    !string.IsNullOrWhiteSpace(s.Path) &&
                    (s.Path.PathEquals(path) || s.Path.IsParentPath(path)));

                if (!isManagedLibraryPath)
                {
                    try
                    {
                        var topArchives = Directory.GetFiles(path, "*", SearchOption.TopDirectoryOnly)
                            .Where(f => ArchiveIntakeExtractor.IsExtractableArchiveFile(f) && !ArchiveRepackService.IsNonRomArchiveJunkFile(f))
                            .ToList();

                        foreach (var topArchive in topArchives)
                        {
                            var topExt = Path.GetExtension(topArchive);
                            if (ArchiveRepackService.HasNestedArchiveEntries(topArchive) ||
                                !topExt.Equals(".zip", StringComparison.OrdinalIgnoreCase))
                            {
                                TryExtractNestedArchiveForManualImport(topArchive);
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        _logger.Debug(ex, "Unable to inspect archives inside manual import folder '{0}'", path);
                    }
                }
            }

            if (_unmanagedDiskScanner != null)
            {
                var scannedItems = _unmanagedDiskScanner.Scan(path);
                if (scannedItems != null && scannedItems.Count > 0)
                {
                    return EnrichAndFilterScannedItems(scannedItems, platformId, downloadId, filterExistingFiles);
                }
            }

            return ProcessFolder(path, path, downloadId, platformId, filterExistingFiles);
        }

        public ManualImportItem ReprocessItem(string path, string downloadId, int platformId, int? regionNumber, List<int> gameIds, string releaseGroup, QualityModel quality, List<Language> languages, int indexerFlags, ReleaseType releaseType)
        {
            var rootFolder = Path.GetDirectoryName(path);
            var platform = _seriesService.GetSeries(platformId);

            var languageParse = LanguageParser.ParseLanguages(path);

            if (languageParse.Count <= 1 && languageParse.First() == Language.Unknown && platform != null)
            {
                languageParse = new List<Language> { platform.OriginalLanguage };
                _logger.Debug("Language couldn't be parsed from release, falling back to platform original language: {0}", platform.OriginalLanguage.Name);
            }

            if (gameIds.Any())
            {
                var downloadClientItem = GetTrackedDownload(downloadId)?.DownloadItem;
                var games = _episodeService.GetEpisodes(gameIds);
                var finalReleaseGroup = releaseGroup.IsNullOrWhiteSpace()
                    ? Parser.ReleaseGroupParser.ParseReleaseGroup(path)
                    : releaseGroup;
                var finalQuality = quality.Quality == Quality.Unknown ? QualityParser.ParseQuality(path) : quality;
                var finalLanguages =
                    languages?.Count <= 1 && (languages?.SingleOrDefault() ?? Language.Unknown) == Language.Unknown
                        ? languageParse
                        : languages;

                var localGame = new LocalGame();
                localGame.Series = platform;
                localGame.Episodes = games;
                localGame.FileEpisodeInfo = Parser.Parser.ParsePath(path);
                localGame.DownloadClientEpisodeInfo = downloadClientItem == null ? null : Parser.Parser.ParseTitle(downloadClientItem.Title);
                localGame.DownloadItem = downloadClientItem;
                localGame.Path = path;
                localGame.SceneSource = SceneSource(platform, rootFolder);
                localGame.ExistingFile = platform.Path.IsParentPath(path);
                localGame.Size = GetItemFileSize(path);
                localGame.ReleaseGroup = finalReleaseGroup;
                localGame.Languages = finalLanguages;
                localGame.Quality = finalQuality;
                localGame.IndexerFlags = (IndexerFlags)indexerFlags;
                localGame.ReleaseType = releaseType;

                // Augment game file so imported files have all additional information an automatic import would
                localGame = _aggregationService.Augment(localGame, downloadClientItem);

                // Reapply the user-chosen values.
                localGame.Series = platform;
                localGame.Episodes = games;
                localGame.ReleaseGroup = finalReleaseGroup;
                localGame.Quality = finalQuality;
                localGame.Languages = finalLanguages;
                localGame.IndexerFlags = (IndexerFlags)indexerFlags;
                localGame.ReleaseType = releaseType;

                return MapItem(_importDecisionMaker.GetDecision(localGame, downloadClientItem), rootFolder, downloadId, null);
            }

            if (regionNumber.HasValue)
            {
                var downloadClientItem = GetTrackedDownload(downloadId)?.DownloadItem;

                var localGame = new LocalGame
                {
                    Series = platform,
                    Episodes = new List<Game>(),
                    FileEpisodeInfo = Parser.Parser.ParsePath(path),
                    DownloadClientEpisodeInfo = downloadClientItem == null
                        ? null
                        : Parser.Parser.ParseTitle(downloadClientItem.Title),
                    DownloadItem = downloadClientItem,
                    Path = path,
                    SceneSource = SceneSource(platform, rootFolder),
                    ExistingFile = platform.Path.IsParentPath(path),
                    Size = GetItemFileSize(path),
                    ReleaseGroup = releaseGroup.IsNullOrWhiteSpace() ? Parser.ReleaseGroupParser.ParseReleaseGroup(path) : releaseGroup,
                    Languages = languages?.Count <= 1 && (languages?.SingleOrDefault() ?? Language.Unknown) == Language.Unknown ? LanguageParser.ParseLanguages(path) : languages,
                    Quality = quality.Quality == Quality.Unknown ? QualityParser.ParseQuality(path) : quality,
                    IndexerFlags = (IndexerFlags)indexerFlags,
                    ReleaseType = releaseType
                };

                return MapItem(new ImportDecision(localGame, new ImportRejection(ImportRejectionReason.NoGames, "Games not selected")), rootFolder, downloadId, null);
            }

            return ProcessFile(rootFolder, rootFolder, path, downloadId, platform);
        }

        private List<ManualImportItem> ProcessFolder(string rootFolder, string baseFolder, string downloadId, int? platformId, bool filterExistingFiles)
        {
            DownloadClientItem downloadClientItem = null;
            Platform platform = null;

            var directoryInfo = new DirectoryInfo(baseFolder);

            if (platformId.HasValue)
            {
                platform = _seriesService.GetSeries(platformId.Value);
            }
            else
            {
                try
                {
                    platform = _parsingService.GetSeries(directoryInfo.Name);
                }
                catch (MultipleSeriesFoundException e)
                {
                    _logger.Warn(e, "Unable to find platform from title");
                }
            }

            if (downloadId.IsNotNullOrWhiteSpace())
            {
                var trackedDownload = _trackedDownloadService.Find(downloadId);
                downloadClientItem = trackedDownload.DownloadItem;

                if (platform == null)
                {
                    platform = trackedDownload.RemoteGame?.Series;
                }
            }

            if (platform == null)
            {
                var files = _diskScanService.FilterPaths(rootFolder, _diskScanService.GetVideoFiles(baseFolder, false));

                if (files.Count > 100)
                {
                    _logger.Warn("Unable to determine platform from folder name and found more than 100 files. Skipping parsing");
                    return ProcessDownloadDirectory(rootFolder, files);
                }

                var subfolders = _diskScanService.FilterPaths(rootFolder, _diskProvider.GetDirectories(baseFolder));

                var processedFiles = files.Select(file => ProcessFile(rootFolder, baseFolder, file, downloadId));
                var processedFolders = subfolders.SelectMany(subfolder => ProcessFolder(rootFolder, subfolder, downloadId, null, filterExistingFiles));

                return processedFiles.Concat(processedFolders).Where(i => i != null).ToList();
            }

            var downloadClientItemInfo = downloadClientItem == null ? null : Parser.Parser.ParseTitle(downloadClientItem.Title);
            var folderInfo = Parser.Parser.ParseTitle(directoryInfo.Name);
            var platformFiles = _diskScanService.FilterPaths(rootFolder, _diskScanService.GetVideoFiles(baseFolder).ToList());
            var decisions = _importDecisionMaker.GetImportDecisions(platformFiles, platform, downloadClientItem, downloadClientItemInfo, folderInfo, SceneSource(platform, baseFolder), filterExistingFiles);

            return decisions.Select(decision => MapItem(decision, rootFolder, downloadId, directoryInfo.Name)).ToList();
        }

        private ManualImportItem ProcessFile(string rootFolder, string baseFolder, string file, string downloadId, Platform platform = null)
        {
            try
            {
                var trackedDownload = GetTrackedDownload(downloadId);
                var relativeFile = baseFolder.GetRelativePath(file);

                if (platform == null)
                {
                    platform = _parsingService.GetSeries(relativeFile.Split('\\', '/')[0]);
                }

                if (platform == null)
                {
                    platform = _parsingService.GetSeries(relativeFile);
                }

                if (trackedDownload != null && platform == null)
                {
                    platform = trackedDownload?.RemoteGame?.Series;
                }

                if (platform == null)
                {
                    var relativeParseInfo = Parser.Parser.ParsePath(relativeFile);

                    if (relativeParseInfo != null)
                    {
                        platform = _seriesService.FindByTitle(relativeParseInfo.SeriesTitle);
                    }
                }

                if (platform == null)
                {
                    var ext = Path.GetExtension(file);
                    var platformSlug = PlatformCompatibilityValidator.GetPlatformByExtension(ext);
                    if (!string.IsNullOrWhiteSpace(platformSlug))
                    {
                        platform = _seriesService.GetAllSeries().FirstOrDefault(s =>
                            string.Equals(PlatformCompatibilityValidator.NormalizePlatformSlug(s.CleanTitle, s.Title), platformSlug, StringComparison.OrdinalIgnoreCase));
                    }
                }

                if (platform == null)
                {
                    var localGame = new LocalGame();
                    localGame.Path = file;
                    localGame.ReleaseGroup = Parser.ReleaseGroupParser.ParseReleaseGroup(file);
                    localGame.Quality = QualityParser.ParseQuality(file);
                    localGame.Languages = LanguageParser.ParseLanguages(file);
                    localGame.Size = _diskProvider.GetFileSize(file);

                    return MapItem(new ImportDecision(localGame,
                        new ImportRejection(ImportRejectionReason.UnknownPlatform, "Unknown Platform")),
                        rootFolder,
                        downloadId,
                        null);
                }

                var downloadClientItemInfo = trackedDownload?.DownloadItem == null ? null : Parser.Parser.ParseTitle(trackedDownload.DownloadItem.Title);

                var importDecisions = _importDecisionMaker.GetImportDecisions(new List<string> { file },
                    platform,
                    trackedDownload?.DownloadItem,
                    downloadClientItemInfo,
                    null,
                    SceneSource(platform, baseFolder));

                if (importDecisions.Any())
                {
                    return MapItem(importDecisions.First(), rootFolder, downloadId, null);
                }
            }
            catch (Exception ex)
            {
                _logger.Warn(ex, "Failed to process file: {0}", file);
            }

            var fallbackItem = new ManualImportItem
            {
                DownloadId = downloadId,
                Path = file,
                RelativePath = rootFolder.GetRelativePath(file),
                Name = Path.GetFileNameWithoutExtension(file),
                Size = _diskProvider.GetFileSize(file),
                Rejections = new List<ImportRejection>()
            };
            EnrichManualImportItem(fallbackItem);
            return fallbackItem;
        }

        private List<ManualImportItem> ProcessDownloadDirectory(string rootFolder, List<string> romFiles)
        {
            var items = new List<ManualImportItem>();

            foreach (var file in romFiles)
            {
                var localGame = new LocalGame();
                localGame.Path = file;
                localGame.Quality = new QualityModel(Quality.Unknown);
                localGame.Languages = new List<Language> { Language.Unknown };
                localGame.Size = _diskProvider.GetFileSize(file);

                items.Add(MapItem(new ImportDecision(localGame), rootFolder, null, null));
            }

            return items;
        }

        private bool SceneSource(Platform platform, string folder)
        {
            return !(platform.Path.PathEquals(folder) || platform.Path.IsParentPath(folder));
        }

        private TrackedDownload GetTrackedDownload(string downloadId)
        {
            if (downloadId.IsNotNullOrWhiteSpace())
            {
                var trackedDownload = _trackedDownloadService.Find(downloadId);

                return trackedDownload;
            }

            return null;
        }

        private List<ManualImportItem> EnrichAndFilterScannedItems(List<ManualImportItem> scannedItems, int? platformId, string downloadId, bool filterExistingFiles)
        {
            if (platformId.HasValue)
            {
                var targetPlatform = _seriesService.GetSeries(platformId.Value);
                foreach (var item in scannedItems)
                {
                    if (item.Series == null &&
                        PlatformCompatibilityValidator.IsLocalFileCompatible(item.Path, targetPlatform.TitleSlug, targetPlatform.Title))
                    {
                        item.Series = targetPlatform;
                        _unmanagedDiskScanner.EnrichItem(item);
                    }
                }

                scannedItems = scannedItems.Where(i => i.Series?.Id == platformId.Value).ToList();
            }

            if (downloadId.IsNotNullOrWhiteSpace())
            {
                scannedItems.ForEach(i => i.DownloadId = downloadId);
            }

            var existingBySeries = new Dictionary<int, List<RomFile>>();
            var seenHashesByPlatform = new Dictionary<int, HashSet<string>>();
            var filteredItems = new List<ManualImportItem>();

            foreach (var item in scannedItems)
            {
                if (item == null)
                {
                    continue;
                }

                var isBios = item.RegionNumber == 99 ||
                             (!string.IsNullOrWhiteSpace(item.Path) && RegionHelper.IsBios(Path.GetFileName(item.Path), null, null, item.Path));
                if (isBios)
                {
                    filteredItems.Add(item);
                    continue;
                }

                if (filterExistingFiles &&
                    item.Series != null &&
                    !string.IsNullOrWhiteSpace(item.Series.Path) &&
                    !string.IsNullOrWhiteSpace(item.Path))
                {
                    var existingFiles = GetExistingFilesForSeries(item.Series.Id, existingBySeries);
                    if (existingFiles.Any(f => !string.IsNullOrWhiteSpace(f.RelativePath) &&
                                               Path.Combine(item.Series.Path, f.RelativePath).PathEquals(item.Path)))
                    {
                        continue;
                    }
                }

                var itemHashes = RomHashHelper.ExtractCryptographicHashes(item.Hashes);
                if (itemHashes.Count == 0)
                {
                    item.Rejections = AppendRejection(
                        item.Rejections,
                        new ImportRejection(ImportRejectionReason.UnverifiedRomHash, "File has no verifiable ROM hash"));
                    filteredItems.Add(item);
                    continue;
                }

                var itemPlatformId = item.Series?.Id ?? 0;
                if (itemPlatformId > 0)
                {
                    var existingFiles = GetExistingFilesForSeries(itemPlatformId, existingBySeries);
                    var excludeRelativePath = item.Series != null && !string.IsNullOrWhiteSpace(item.Series.Path) && item.Series.Path.IsParentPath(item.Path)
                        ? item.Series.Path.GetRelativePath(item.Path)
                        : null;

                    var existingHashes = RomHashHelper.BuildPlatformHashSet(existingFiles, excludeRelativePath);
                    if (itemHashes.Any(h => existingHashes.Contains(h)))
                    {
                        if (filterExistingFiles)
                        {
                            continue;
                        }

                        item.Rejections = AppendRejection(
                            item.Rejections,
                            new ImportRejection(ImportRejectionReason.DuplicateLibraryHash, "ROM hash already exists in library"));
                        filteredItems.Add(item);
                        continue;
                    }
                }

                if (!seenHashesByPlatform.TryGetValue(itemPlatformId, out var seenHashes))
                {
                    seenHashes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    seenHashesByPlatform[itemPlatformId] = seenHashes;
                }

                if (itemHashes.Any(h => seenHashes.Contains(h)))
                {
                    if (filterExistingFiles)
                    {
                        continue;
                    }

                    item.Rejections = AppendRejection(
                        item.Rejections,
                        new ImportRejection(ImportRejectionReason.DuplicateLibraryHash, "Duplicate ROM hash in import batch"));
                    filteredItems.Add(item);
                    continue;
                }

                foreach (var h in itemHashes)
                {
                    seenHashes.Add(h);
                }

                filteredItems.Add(item);
            }

            return filteredItems;
        }

        private ManualImportItem MapItem(ImportDecision decision, string rootFolder, string downloadId, string folderName)
        {
            var item = new ManualImportItem();

            item.Path = decision.LocalEpisode.Path;
            item.FolderName = folderName;
            item.RelativePath = rootFolder.GetRelativePath(decision.LocalEpisode.Path);
            item.Name = Path.GetFileNameWithoutExtension(decision.LocalEpisode.Path);
            item.DownloadId = downloadId;

            if (decision.LocalEpisode.Episodes.Any() && decision.LocalEpisode.Episodes.Select(c => c.RegionNumber).Distinct().Count() == 1)
            {
                item.RegionNumber = decision.LocalEpisode.RegionNumber;
                item.Episodes = decision.LocalEpisode.Episodes;
            }

            item.ReleaseGroup = decision.LocalEpisode.ReleaseGroup;
            item.Quality = decision.LocalEpisode.Quality;
            item.Languages = decision.LocalEpisode.Languages;
            item.Size = GetItemFileSize(decision.LocalEpisode.Path);
            item.Rejections = decision.Rejections;
            item.IndexerFlags = (int)decision.LocalEpisode.IndexerFlags;
            item.ReleaseType = decision.LocalEpisode.ReleaseType;

            if (decision.LocalEpisode.Series != null)
            {
                item.Series = decision.LocalEpisode.Series;
            }

            _unmanagedDiskScanner?.EnrichItem(item);

            return item;
        }

        private ManualImportItem MapItem(RomFile romFile, Platform platform, string folderName, List<Game> games)
        {
            var item = new ManualImportItem();

            item.Path = Path.Combine(platform.Path, romFile.RelativePath);
            item.FolderName = folderName;
            item.RelativePath = romFile.RelativePath;
            item.Name = Path.GetFileNameWithoutExtension(romFile.Path);
            item.Series = platform;
            item.RegionNumber = romFile.RegionNumber;
            item.Episodes = games.Where(e => e.RomFileId == romFile.Id).ToList();
            item.ReleaseGroup = romFile.ReleaseGroup;
            item.Quality = romFile.Quality;
            item.Languages = romFile.Languages;
            item.IndexerFlags = (int)romFile.IndexerFlags;
            item.ReleaseType = romFile.ReleaseType;
            item.Size = GetItemFileSize(item.Path);
            item.Rejections = Enumerable.Empty<ImportRejection>();
            item.RomFileId = romFile.Id;

            _unmanagedDiskScanner?.EnrichItem(item);

            return item;
        }

        public void Execute(ManualImportCommand message)
        {
            var cancellationToken = ProgressMessageContext.CancellationToken;
            cancellationToken.ThrowIfCancellationRequested();

            _logger.ProgressTrace("Manually importing {0} files using mode {1}", message.Files.Count, message.ImportMode);

            var imported = new List<ImportResult>();
            var importedTrackedDownload = new List<ManuallyImportedFile>();
            var importedUntrackedDownload = new List<ImportResult>();
            var importedZipEntriesByArchive = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
            var importedSourceDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var manualExtractedDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var companionPathsToSkip = DiscSheetHelper.FindCompanionTrackFiles(message.Files.Select(f => f.Path));
            var importedGameIds = new HashSet<int>();
            var importedHashesByPlatform = new Dictionary<int, HashSet<string>>();
            var existingFilesBySeries = new Dictionary<int, List<RomFile>>();
            var intakeBatchContext = new RomIntakeContext
            {
                CheckLibraryDuplicates = false,
                AllowDiscConversionVerification = false
            };

            for (var i = 0; i < message.Files.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                _logger.ProgressTrace("Processing file {0} of {1}", i + 1, message.Files.Count);

                var file = message.Files[i];
                if (companionPathsToSkip.Contains(file.Path))
                {
                    _logger.Debug("Skipping companion disc track '{0}' because its primary disc sheet is also queued for import.", file.Path);
                    continue;
                }

                if (!file.Path.Contains(".zip#") && !_diskProvider.FileExists(file.Path) && !File.Exists(file.Path))
                {
                    _logger.Warn("Skipping manual import for '{0}' because the file no longer exists on disk.", file.Path);
                    continue;
                }

                var platform = _seriesService.GetSeries(file.PlatformId);
                if (platform != null)
                {
                    platform.RegionFolder = true;
                }

                var games = _episodeService.GetEpisodes(file.GameIds);
                var fileGameInfo = Parser.Parser.ParsePath(file.Path) ?? new ParsedGameInfo();
                var existingFile = platform != null && platform.Path.IsParentPath(file.Path);
                var isInLibraryPath = existingFile;
                if (existingFile && platform != null)
                {
                    var relativePath = platform.Path.GetRelativePath(file.Path);
                    var relativeDir = Path.GetDirectoryName(relativePath);
                    var needsRegionFolder = string.IsNullOrWhiteSpace(relativeDir);
                    var needsPostProcess = RomFileMovingService.ShouldPostProcessInPlace(file.Path, platform);

                    if (needsRegionFolder || needsPostProcess || message.ImportMode == ImportMode.Move || message.ImportMode == ImportMode.Auto)
                    {
                        existingFile = false;
                    }
                }

                var actualPath = file.Path;
                string tempExtractDir = null;
                string currentZipPath = null;
                string currentZipEntryName = null;
                List<string> extractedCompanionZipEntries = null;

                if (file.Path.Contains(".zip#"))
                {
                    var parts = file.Path.Split(new[] { ".zip#" }, StringSplitOptions.None);
                    var zipPath = parts[0] + ".zip";
                    var entryName = parts[1];

                    if (File.Exists(zipPath))
                    {
                        currentZipPath = zipPath;
                        currentZipEntryName = entryName;
                        var zipDir = Path.GetDirectoryName(zipPath);
                        if (!string.IsNullOrWhiteSpace(zipDir))
                        {
                            importedSourceDirs.Add(zipDir);
                        }

                        tempExtractDir = Path.Combine(Path.GetTempPath(), "ControllarrImport", Guid.NewGuid().ToString("N"));
                        Directory.CreateDirectory(tempExtractDir);
                        actualPath = Path.Combine(tempExtractDir, Path.GetFileName(entryName));

                        actualPath = ArchiveIntakeExtractor.ExtractSingleArchiveEntry(zipPath, entryName, tempExtractDir, out extractedCompanionZipEntries) ?? actualPath;
                        if (File.Exists(actualPath))
                        {
                            var actualExt = Path.GetExtension(actualPath);
                            if (ArchiveRepackService.IsArchiveExtension(actualExt) &&
                                RomFileMovingService.ShouldUnwrapArchiveBeforeMove(actualPath, actualExt, RomFileMovingService.IsPlatformCompressionEnabled(platform), platform))
                            {
                                try
                                {
                                    var unwrapDir = Path.Combine(tempExtractDir, "nested");
                                    if (ArchiveRepackService.TryUnwrapGameFromArchive(actualPath, unwrapDir, out var unwrappedPath, out _))
                                    {
                                        actualPath = unwrappedPath;
                                    }
                                }
                                catch (Exception ex)
                                {
                                    _logger.Debug(ex, "Failed to extract nested inner ROM archive '{0}'", actualPath);
                                }
                            }
                        }
                    }

                    existingFile = false;
                }
                else
                {
                    var sourceDir = Path.GetDirectoryName(file.Path);
                    if (!string.IsNullOrWhiteSpace(sourceDir) && (platform == null || !platform.Path.IsParentPath(sourceDir)))
                    {
                        importedSourceDirs.Add(sourceDir);
                        for (var cursor = new DirectoryInfo(sourceDir); cursor != null; cursor = cursor.Parent)
                        {
                            if (cursor.Name.EndsWith("_extracted", StringComparison.OrdinalIgnoreCase))
                            {
                                manualExtractedDirs.Add(cursor.FullName);
                                break;
                            }
                        }
                    }
                }

                var isBiosCandidate = (platform != null && _biosService != null && _biosService.IsKnownBiosFileName(Path.GetFileName(actualPath))) ||
                                      RegionHelper.IsBios(Path.GetFileName(actualPath), file.Path, null, actualPath);

                if (isBiosCandidate)
                {
                    var isBios = false;
                    if (_biosService != null && platform != null)
                    {
                        isBios = _biosService.ProcessCandidateBiosFile(actualPath, platform, move: message.ImportMode == ImportMode.Move);
                    }

                    if (!isBios && platform != null && !string.IsNullOrWhiteSpace(platform.Path))
                    {
                        var biosDestDir = Path.Combine(platform.Path, "BIOS");
                        if (!Directory.Exists(biosDestDir))
                        {
                            Directory.CreateDirectory(biosDestDir);
                        }

                        var destFile = Path.Combine(biosDestDir, Path.GetFileName(actualPath));
                        if (message.ImportMode == ImportMode.Move)
                        {
                            File.Move(actualPath, destFile, true);
                        }
                        else
                        {
                            File.Copy(actualPath, destFile, true);
                        }

                        isBios = true;
                    }

                    if (isBios)
                    {
                        var biosDest = platform != null ? Path.Combine(platform.Path, "BIOS", Path.GetFileName(actualPath)) : actualPath;
                        var biosResult = new ImportResult(new ImportDecision(new LocalGame
                        {
                            Path = biosDest,
                            Series = platform
                        }));
                        imported.Add(biosResult);
                        importedUntrackedDownload.Add(biosResult);

                        if (tempExtractDir != null && Directory.Exists(tempExtractDir))
                        {
                            try
                            {
                                Directory.Delete(tempExtractDir, true);
                            }
                            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException)
                            {
                                _logger.Trace(ex, "Unable to clean up manual import temp directory {0}", tempExtractDir);
                            }
                        }

                        continue;
                    }
                }

                TrackedDownload trackedDownload = null;

                var localGame = new LocalGame
                {
                    ExistingFile = existingFile,
                    Episodes = games,
                    FileEpisodeInfo = fileGameInfo,
                    Path = actualPath,
                    ReleaseGroup = file.ReleaseGroup,
                    Quality = file.Quality,
                    Languages = file.Languages,
                    IndexerFlags = (IndexerFlags)file.IndexerFlags,
                    ReleaseType = file.ReleaseType,
                    Series = platform,
                    Size = 0
                };

                if (file.DownloadId.IsNotNullOrWhiteSpace())
                {
                    trackedDownload = _trackedDownloadService.Find(file.DownloadId);
                    localGame.DownloadClientEpisodeInfo = trackedDownload?.RemoteGame?.ParsedGameInfo;
                    localGame.DownloadItem = trackedDownload?.DownloadItem;
                }

                if (file.FolderName.IsNotNullOrWhiteSpace())
                {
                    localGame.FolderEpisodeInfo = Parser.Parser.ParseTitle(file.FolderName);
                    localGame.SceneSource = !existingFile;
                }

                // Augment game file so imported files have all additional information an automatic import would
                localGame = _aggregationService.Augment(localGame, trackedDownload?.DownloadItem);

                // Apply the user-chosen values.
                localGame.Series = platform;
                localGame.Episodes = games;
                localGame.ReleaseGroup = file.ReleaseGroup;
                localGame.Quality = file.Quality;
                localGame.IndexerFlags = (IndexerFlags)file.IndexerFlags;
                localGame.ReleaseType = file.ReleaseType;

                if (file.Languages is { Count: > 0 } && file.Languages.All(l => l is not null && l.IsValid()))
                {
                    localGame.Languages = file.Languages;
                }

                _romIntakePipeline.EnrichLocalGame(localGame, intakeBatchContext);

                // Reapply user-chosen values after verification so manual overrides are preserved.
                localGame.Series = platform;
                localGame.Episodes = games;
                localGame.ReleaseGroup = file.ReleaseGroup;
                localGame.Quality = file.Quality;
                localGame.IndexerFlags = (IndexerFlags)file.IndexerFlags;
                localGame.ReleaseType = file.ReleaseType;

                if (file.Languages is { Count: > 0 } && file.Languages.All(l => l is not null && l.IsValid()))
                {
                    localGame.Languages = file.Languages;
                }

                if (File.Exists(actualPath) &&
                    (localGame.IsCorruptArchive ||
                     (!RomHashHelper.HasAnyComputedHash(localGame.RomHashes) &&
                      string.IsNullOrWhiteSpace(localGame.ReleaseHash) &&
                      string.IsNullOrWhiteSpace(localGame.ChdHash))))
                {
                    _logger.Warn("Skipping manual import for '{0}' because it is corrupt or has no verifiable ROM hash.", file.Path);
                    CleanupTempExtractDir(tempExtractDir);
                    continue;
                }

                if (localGame.Episodes != null && localGame.Episodes.Any(e => importedGameIds.Contains(e.Id)))
                {
                    _logger.Debug("Skipping duplicate manual import for '{0}' because the game was already imported in this batch.", file.Path);
                    CleanupTempExtractDir(tempExtractDir);
                    continue;
                }

                var localHashes = RomHashHelper.ExtractCryptographicHashes(localGame?.RomHashes, localGame?.ReleaseHash, localGame?.ChdHash);
                var platformKey = platform?.Id ?? 0;
                if (localHashes.Count > 0)
                {
                    if (!importedHashesByPlatform.TryGetValue(platformKey, out var batchHashes))
                    {
                        batchHashes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        importedHashesByPlatform[platformKey] = batchHashes;
                    }

                    var excludeRelPath = isInLibraryPath && platform != null && !string.IsNullOrWhiteSpace(platform.Path)
                        ? platform.Path.GetRelativePath(file.Path)
                        : null;
                    var existingPlatformHashes = platform != null && platform.Id > 0
                        ? RomHashHelper.BuildPlatformHashSet(GetExistingFilesForSeries(platform.Id, existingFilesBySeries), excludeRelPath)
                        : new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                    if (localHashes.Any(h => batchHashes.Contains(h) || existingPlatformHashes.Contains(h)))
                    {
                        _logger.Debug("Skipping duplicate manual import for '{0}' because a ROM with a matching hash already exists.", file.Path);
                        CleanupTempExtractDir(tempExtractDir);
                        continue;
                    }
                }

                // TODO: Cleanup non-tracked downloads

                var importDecision = new ImportDecision(localGame);

                bool entryImported;
                if (trackedDownload == null)
                {
                    var effectiveImportMode = isInLibraryPath && !existingFile
                        ? ImportMode.Move
                        : message.ImportMode;

                    var importResult = _importApprovedGames.Import(new List<ImportDecision> { importDecision }, !existingFile, null, effectiveImportMode);

                    imported.AddRange(importResult);
                    importedUntrackedDownload.AddRange(importResult);
                    entryImported = importResult.Any(r => r.Result == ImportResultType.Imported);
                }
                else
                {
                    var importResult = _importApprovedGames.Import(new List<ImportDecision> { importDecision }, true, trackedDownload.DownloadItem, message.ImportMode).First();

                    imported.Add(importResult);

                    importedTrackedDownload.Add(new ManuallyImportedFile
                    {
                        TrackedDownload = trackedDownload,
                        ImportResult = importResult
                    });
                    entryImported = importResult.Result == ImportResultType.Imported;
                }

                if (entryImported)
                {
                    if (localGame.Episodes != null)
                    {
                        foreach (var ep in localGame.Episodes)
                        {
                            importedGameIds.Add(ep.Id);
                        }
                    }

                    if (localHashes.Count > 0)
                    {
                        if (!importedHashesByPlatform.TryGetValue(platformKey, out var batchHashes))
                        {
                            batchHashes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                            importedHashesByPlatform[platformKey] = batchHashes;
                        }

                        foreach (var h in localHashes)
                        {
                            batchHashes.Add(h);
                        }
                    }
                }

                if (entryImported && !string.IsNullOrWhiteSpace(currentZipPath) && !string.IsNullOrWhiteSpace(currentZipEntryName))
                {
                    if (!importedZipEntriesByArchive.TryGetValue(currentZipPath, out var entrySet))
                    {
                        entrySet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        importedZipEntriesByArchive[currentZipPath] = entrySet;
                    }

                    entrySet.Add(currentZipEntryName);
                    if (extractedCompanionZipEntries != null)
                    {
                        foreach (var companionEntry in extractedCompanionZipEntries)
                        {
                            entrySet.Add(companionEntry);
                        }
                    }
                }

                if (tempExtractDir != null && Directory.Exists(tempExtractDir))
                {
                    try
                    {
                        Directory.Delete(tempExtractDir, true);
                    }
                    catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException)
                    {
                        _logger.Trace(ex, "Unable to clean up manual import temp directory {0}", tempExtractDir);
                    }
                }
            }

            if (imported.Any())
            {
                _logger.ProgressTrace("Manually imported {0} files", imported.Count);

                if (message.ImportMode != ImportMode.Copy &&
                    (_configService == null || _configService.DeleteOriginalAfterConversion))
                {
                    foreach (var pair in importedZipEntriesByArchive)
                    {
                        var zipArchive = pair.Key;
                        if (_diskProvider.FileExists(zipArchive) &&
                            ShouldDeleteSourceZipArchive(zipArchive, pair.Value))
                        {
                            try
                            {
                                _diskProvider.DeleteFile(zipArchive);
                            }
                            catch (Exception ex)
                            {
                                _logger.Debug(ex, "Unable to delete imported source archive '{0}'", zipArchive);
                            }
                        }
                    }
                }

                if (message.ImportMode != ImportMode.Copy &&
                    _configService != null &&
                    _configService.DeleteEmptyFolders)
                {
                    foreach (var sourceDir in importedSourceDirs)
                    {
                        if (_diskProvider.FolderExists(sourceDir) && _diskProvider.GetFiles(sourceDir, true).Empty())
                        {
                            try
                            {
                                _diskProvider.DeleteFolder(sourceDir, true);
                            }
                            catch (Exception ex)
                            {
                                _logger.Debug(ex, "Unable to delete empty source folder '{0}'", sourceDir);
                            }
                        }
                    }
                }
            }

            var untrackedImports = importedUntrackedDownload.Where(i => i.Result == ImportResultType.Imported).ToList();

            if (untrackedImports.Any())
            {
                foreach (var groupedUntrackedImport in untrackedImports.GroupBy(i => new { i.RomFile.PlatformId, i.RomFile.RegionNumber }))
                {
                    var localGames = groupedUntrackedImport.Select(u => u.ImportDecision.LocalEpisode).ToList();
                    var romFiles = groupedUntrackedImport.Select(u => u.RomFile).ToList();
                    var localGame = localGames.First();
                    var platform = localGame.Series;
                    var sourcePath = localGames.Select(l => l.Path).ToList().GetLongestCommonPath();
                    var games = localGames.SelectMany(l => l.Episodes).ToList();
                    var parsedGameInfo = localGame.FolderEpisodeInfo ?? localGame.FileEpisodeInfo;

                    _eventAggregator.PublishEvent(new UntrackedDownloadCompletedEvent(platform, games, romFiles, parsedGameInfo, sourcePath));
                }
            }

            foreach (var groupedTrackedDownload in importedTrackedDownload.GroupBy(i => i.TrackedDownload.DownloadItem.DownloadId).ToList())
            {
                var trackedDownload = groupedTrackedDownload.First().TrackedDownload;
                var importedPlatform = groupedTrackedDownload.FirstOrDefault(g => g.ImportResult?.ImportDecision?.LocalEpisode?.Series != null)?.ImportResult.ImportDecision.LocalEpisode.Series
                    ?? imported.FirstOrDefault(r => r.ImportDecision?.LocalEpisode?.Series != null)?.ImportDecision.LocalEpisode.Series;
                var outputPath = trackedDownload.ImportItem?.OutputPath.FullPath;

                if (!string.IsNullOrWhiteSpace(outputPath) && _diskProvider.FolderExists(outputPath))
                {
                    if (_downloadedGamesImportService.ShouldDeleteFolder(
                            new DirectoryInfo(outputPath), importedPlatform) &&
                        trackedDownload.DownloadItem.CanMoveFiles)
                    {
                        _diskProvider.DeleteFolder(outputPath, true);
                    }
                }
                else if (message.ImportMode != ImportMode.Copy &&
                         trackedDownload.DownloadItem.CanMoveFiles &&
                         !string.IsNullOrWhiteSpace(outputPath))
                {
                    var outputParent = Path.GetDirectoryName(outputPath);
                    var outputStem = Path.GetFileNameWithoutExtension(outputPath);
                    if (!string.IsNullOrWhiteSpace(outputParent) && !string.IsNullOrWhiteSpace(outputStem))
                    {
                        var extractedSibling = Path.Combine(outputParent, outputStem + "_extracted");
                        if (_diskProvider.FolderExists(extractedSibling))
                        {
                            manualExtractedDirs.Add(extractedSibling);
                        }
                    }
                }

                var importedResults = groupedTrackedDownload.Select(c => c.ImportResult)
                    .Where(c => c.Result == ImportResultType.Imported)
                    .ToList();

                if (importedResults.Any())
                {
                    var romFiles = importedResults.Where(i => i.RomFile != null).Select(i => i.RomFile).ToList();
                    var platformId = importedPlatform?.Id ?? trackedDownload.RemoteGame?.Series?.Id ?? 0;

                    trackedDownload.State = TrackedDownloadState.Imported;
                    _eventAggregator.PublishEvent(new DownloadCompletedEvent(
                        trackedDownload,
                        platformId,
                        romFiles,
                        importedResults.First().ImportDecision?.LocalEpisode?.Release));

                    if (trackedDownload.DownloadItem != null &&
                        trackedDownload.DownloadItem.CanBeRemoved &&
                        trackedDownload.DownloadItem.Status != DownloadItemStatus.Downloading)
                    {
                        _trackedDownloadService.StopTracking(trackedDownload.DownloadItem.DownloadId);
                    }
                }
            }

            if (imported.Any(i => i.Result == ImportResultType.Imported) && message.ImportMode != ImportMode.Copy)
            {
                foreach (var extractedDir in manualExtractedDirs)
                {
                    if (_diskProvider.FolderExists(extractedDir))
                    {
                        try
                        {
                            _diskProvider.DeleteFolder(extractedDir, true);
                        }
                        catch (Exception ex)
                        {
                            _logger.Debug(ex, "Unable to delete extracted import folder '{0}'", extractedDir);
                        }
                    }
                }
            }
        }

        private string TryExtractNestedArchiveForManualImport(string archivePath)
        {
            if (string.IsNullOrWhiteSpace(archivePath) ||
                !File.Exists(archivePath) ||
                ArchiveRepackService.IsNonRomArchiveJunkFile(archivePath))
            {
                return null;
            }

            var parentDir = Path.GetDirectoryName(archivePath);
            var baseName = Path.GetFileNameWithoutExtension(archivePath);
            if (string.IsNullOrWhiteSpace(parentDir) || string.IsNullOrWhiteSpace(baseName))
            {
                return null;
            }

            var extractDir = Path.Combine(parentDir, baseName + "_extracted");

            try
            {
                if (Directory.Exists(extractDir) && Directory.EnumerateFiles(extractDir, "*", SearchOption.AllDirectories).Any())
                {
                    var existingArchives = Directory.GetFiles(extractDir, "*", SearchOption.AllDirectories)
                        .Where(f => ArchiveIntakeExtractor.IsExtractableArchiveFile(f) && !ArchiveRepackService.IsNonRomArchiveJunkFile(f))
                        .ToList();

                    if (existingArchives.Count == 0)
                    {
                        return extractDir;
                    }
                }

                Directory.CreateDirectory(extractDir);
                var rejectedExtensions = FileExtensions.ParseUserRejectedExtensions(_configService?.UserRejectedExtensions ?? string.Empty);
                var extractedFiles = new List<string>();
                ArchiveIntakeExtractor.ExtractArchiveToDirectory(
                    archivePath,
                    extractDir,
                    volumeFiles: null,
                    rejectedExtensions,
                    recursive: true,
                    maxDepth: 5,
                    deleteNestedSourceArchives: true,
                    collectedFiles: extractedFiles,
                    logger: _logger);

                if (extractedFiles.Count == 0)
                {
                    if (Directory.Exists(extractDir) && !Directory.EnumerateFileSystemEntries(extractDir).Any())
                    {
                        Directory.Delete(extractDir, true);
                    }

                    return null;
                }

                foreach (var extractedFile in extractedFiles)
                {
                    if (DiscSheetHelper.IsDiscSheetExtension(Path.GetExtension(extractedFile)))
                    {
                        DiscSheetHelper.RepairSheetInPlaceIfNeeded(extractedFile);
                    }
                }

                return extractDir;
            }
            catch (Exception ex)
            {
                _logger.Debug(ex, "Unable to extract archive '{0}' for manual import", archivePath);
                return null;
            }
        }

        private long GetItemFileSize(string path)
        {
            if (!string.IsNullOrWhiteSpace(path) &&
                DiscSheetHelper.IsDiscSheetExtension(Path.GetExtension(path)) &&
                File.Exists(path))
            {
                return DiscSheetHelper.GetEffectiveFileSize(path);
            }

            if (!_diskProvider.FileExists(path) && !File.Exists(path))
            {
                return 0;
            }

            return _diskProvider.GetFileSize(path);
        }

        private void EnrichManualImportItem(ManualImportItem item)
        {
            if (item == null || string.IsNullOrWhiteSpace(item.Path))
            {
                return;
            }

            try
            {
                RomIntakeCandidate candidate;
                if (item.Path.Contains(".zip#"))
                {
                    var parts = item.Path.Split(new[] { ".zip#" }, StringSplitOptions.None);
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
                    candidate = _romIntakePipeline.IdentifyFile(
                        Path.GetFileName(entry.Name),
                        new RomIntakeContext
                        {
                            PreferredPlatform = item.Series,
                            PrecomputedHashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["CRC32"] = crc32 },
                            CheckLibraryDuplicates = false,
                            AllowDiscConversionVerification = false
                        });
                }
                else
                {
                    if (!File.Exists(item.Path))
                    {
                        return;
                    }

                    candidate = _romIntakePipeline.IdentifyFile(
                        item.Path,
                        new RomIntakeContext
                        {
                            PreferredPlatform = item.Series,
                            CheckLibraryDuplicates = false,
                            AllowDiscConversionVerification = false
                        });
                }

                if (candidate == null)
                {
                    return;
                }

                item.Hashes = candidate.Hashes ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                item.Series ??= candidate.ExistingPlatform;
                var isDatVerified = candidate.DatEntry != null;
                item.IsDatHashVerified = isDatVerified;
                item.IsHighConfidenceMatch = isDatVerified || candidate.Status == RomIntakeStatus.Bios;

                if (candidate.MatchedGame != null)
                {
                    if (item.IsHighConfidenceMatch || string.IsNullOrWhiteSpace(item.Name))
                    {
                        item.Name = candidate.MatchedGame.Title;
                    }

                    if (item.IsHighConfidenceMatch)
                    {
                        item.RegionNumber = candidate.MatchedGame.RegionNumber;
                        item.Episodes = new List<Game> { candidate.MatchedGame };
                    }
                    else
                    {
                        item.RegionNumber ??= candidate.MatchedGame.RegionNumber;
                        if (item.Episodes == null || item.Episodes.Count == 0)
                        {
                            item.Episodes = new List<Game> { candidate.MatchedGame };
                        }
                    }
                }
                else if (item.IsHighConfidenceMatch && !string.IsNullOrWhiteSpace(candidate.GameName))
                {
                    item.Name = candidate.GameName;
                }
            }
            catch (Exception ex)
            {
                _logger.Debug(ex, "Unable to enrich manual import item via intake pipeline for {0}", item.Path);
            }
        }

        private bool ShouldDeleteSourceZipArchive(string zipArchive, HashSet<string> importedEntries)
        {
            if (importedEntries == null || importedEntries.Count == 0)
            {
                return false;
            }

            if (!ArchiveRepackService.IsMultiGameArchive(zipArchive))
            {
                return true;
            }

            try
            {
                using var archive = ZipFile.OpenRead(zipArchive);
                foreach (var entry in archive.Entries)
                {
                    if (ArchiveRepackService.IsJunkEntry(entry.FullName, entry.Name))
                    {
                        continue;
                    }

                    var ext = Path.GetExtension(entry.Name);
                    if (string.IsNullOrWhiteSpace(ext) || !MediaFileExtensions.RomExtensions.Contains(ext))
                    {
                        continue;
                    }

                    if (!importedEntries.Contains(entry.FullName) && !importedEntries.Contains(entry.Name))
                    {
                        _logger.Debug("Preserving multi-game archive '{0}' because entry '{1}' was not imported.", zipArchive, entry.FullName);
                        return false;
                    }
                }

                return true;
            }
            catch (Exception ex)
            {
                _logger.Debug(ex, "Unable to verify imported entries in '{0}'; preserving archive.", zipArchive);
                return false;
            }
        }

        private List<RomFile> GetExistingFilesForSeries(int platformId, Dictionary<int, List<RomFile>> cache)
        {
            if (_mediaFileService == null || platformId <= 0)
            {
                return new List<RomFile>();
            }

            if (!cache.TryGetValue(platformId, out var existingFiles))
            {
                existingFiles = _mediaFileService.GetFilesBySeries(platformId) ?? new List<RomFile>();
                cache[platformId] = existingFiles;
            }

            return existingFiles;
        }

        private static List<ImportRejection> AppendRejection(IEnumerable<ImportRejection> existing, ImportRejection rejection)
        {
            var list = existing?.ToList() ?? new List<ImportRejection>();
            if (!list.Any(r => r != null && r.Reason == rejection.Reason))
            {
                list.Add(rejection);
            }

            return list;
        }

        private void CleanupTempExtractDir(string tempExtractDir)
        {
            if (tempExtractDir != null && Directory.Exists(tempExtractDir))
            {
                try
                {
                    Directory.Delete(tempExtractDir, true);
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException)
                {
                    _logger.Trace(ex, "Unable to clean up manual import temp directory {0}", tempExtractDir);
                }
            }
        }
    }
}
