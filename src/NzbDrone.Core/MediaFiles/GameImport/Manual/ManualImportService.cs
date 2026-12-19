using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using NLog;
using NzbDrone.Common.Disk;
using NzbDrone.Common.Extensions;
using NzbDrone.Common.Instrumentation.Extensions;
using NzbDrone.Core.Bios;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.Download;
using NzbDrone.Core.Download.TrackedDownloads;
using NzbDrone.Core.Games;
using NzbDrone.Core.Languages;
using NzbDrone.Core.MediaFiles.Archive;
using NzbDrone.Core.MediaFiles.Disc;
using NzbDrone.Core.MediaFiles.GameImport.Aggregation;
using NzbDrone.Core.MediaFiles.LibraryImport;
using NzbDrone.Core.Messaging.Commands;
using NzbDrone.Core.Messaging.Events;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Platforms;
using NzbDrone.Core.Qualities;
using SharpCompress.Common;
using SharpCompress.Readers;

namespace NzbDrone.Core.MediaFiles.GameImport.Manual
{
    public interface IManualImportService
    {
        List<ManualImportItem> GetMediaFiles(int seriesId, int? seasonNumber);
        List<ManualImportItem> GetMediaFiles(string path, string downloadId, int? seriesId, bool filterExistingFiles);
        ManualImportItem ReprocessItem(string path, string downloadId, int seriesId, int? seasonNumber, List<int> episodeIds, string releaseGroup, QualityModel quality, List<Language> languages, int indexerFlags, ReleaseType releaseType);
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
        private readonly IBiosService _biosService;
        private readonly IConfigService _configService;
        private static readonly Logger StaticLogger = LogManager.GetCurrentClassLogger();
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
                                   IBiosService biosService = null,
                                   IConfigService configService = null)
        {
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
            _biosService = biosService;
            _configService = configService;
        }

        public List<ManualImportItem> GetMediaFiles(int seriesId, int? seasonNumber)
        {
            var platform = _seriesService.GetSeries(seriesId);
            var directoryInfo = new DirectoryInfo(platform.Path);
            var platformFiles = seasonNumber.HasValue ? _mediaFileService.GetFilesBySeason(seriesId, seasonNumber.Value) : _mediaFileService.GetFilesBySeries(seriesId);
            var games = _episodeService.GetEpisodeBySeries(platform.Id);

            var items = platformFiles.Select(romFile => MapItem(romFile, platform, directoryInfo.Name, games)).ToList();

            if (!seasonNumber.HasValue && directoryInfo.Exists)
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
                        SeasonNumber = null,
                        Episodes = new List<Game>(),
                        ReleaseGroup = string.Empty,
                        Quality = new QualityModel(Quality.Unknown),
                        Languages = new List<Language> { Language.Unknown },
                        Size = _diskProvider.GetFileSize(file),
                        Rejections = Enumerable.Empty<ImportRejection>()
                    };
                    _unmanagedDiskScanner?.EnrichItem(item);
                    return item;
                }));
            }

            return items;
        }

        public List<ManualImportItem> GetMediaFiles(string path, string downloadId, int? seriesId, bool filterExistingFiles)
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
                var isArchiveFile = IsExtractableArchiveFile(path);

                if (isArchiveFile &&
                    !ArchiveRepackService.HasNestedArchiveEntries(path) &&
                    (ext.Equals(".zip", StringComparison.OrdinalIgnoreCase) || ext.Equals(".7z", StringComparison.OrdinalIgnoreCase)) &&
                    _unmanagedDiskScanner != null)
                {
                    var scanned = _unmanagedDiskScanner.Scan(path);
                    if (scanned != null && scanned.Count > 0)
                    {
                        return EnrichAndFilterScannedItems(scanned, seriesId, downloadId, false);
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
                                return EnrichAndFilterScannedItems(scannedExtracted, seriesId, downloadId, filterExistingFiles);
                            }
                        }

                        return ProcessFolder(extractedDir, extractedDir, downloadId, seriesId, filterExistingFiles);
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
                            .Where(f => IsExtractableArchiveFile(f) && !ArchiveRepackService.IsNonRomArchiveJunkFile(f))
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
                    return EnrichAndFilterScannedItems(scannedItems, seriesId, downloadId, filterExistingFiles);
                }
            }

            return ProcessFolder(path, path, downloadId, seriesId, filterExistingFiles);
        }

        public ManualImportItem ReprocessItem(string path, string downloadId, int seriesId, int? seasonNumber, List<int> episodeIds, string releaseGroup, QualityModel quality, List<Language> languages, int indexerFlags, ReleaseType releaseType)
        {
            var rootFolder = Path.GetDirectoryName(path);
            var platform = _seriesService.GetSeries(seriesId);

            var languageParse = LanguageParser.ParseLanguages(path);

            if (languageParse.Count <= 1 && languageParse.First() == Language.Unknown && platform != null)
            {
                languageParse = new List<Language> { platform.OriginalLanguage };
                _logger.Debug("Language couldn't be parsed from release, falling back to platform original language: {0}", platform.OriginalLanguage.Name);
            }

            if (episodeIds.Any())
            {
                var downloadClientItem = GetTrackedDownload(downloadId)?.DownloadItem;
                var games = _episodeService.GetEpisodes(episodeIds);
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

            if (seasonNumber.HasValue)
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

        private List<ManualImportItem> ProcessFolder(string rootFolder, string baseFolder, string downloadId, int? seriesId, bool filterExistingFiles)
        {
            DownloadClientItem downloadClientItem = null;
            Platform platform = null;

            var directoryInfo = new DirectoryInfo(baseFolder);

            if (seriesId.HasValue)
            {
                platform = _seriesService.GetSeries(seriesId.Value);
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
                    platform = trackedDownload.RemoteEpisode?.Series;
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
                    platform = trackedDownload?.RemoteEpisode?.Series;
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
            _unmanagedDiskScanner?.EnrichItem(fallbackItem);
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

        private List<ManualImportItem> EnrichAndFilterScannedItems(List<ManualImportItem> scannedItems, int? seriesId, string downloadId, bool filterExistingFiles)
        {
            if (seriesId.HasValue)
            {
                var targetPlatform = _seriesService.GetSeries(seriesId.Value);
                foreach (var item in scannedItems)
                {
                    if (item.Series == null &&
                        PlatformCompatibilityValidator.IsLocalFileCompatible(item.Path, targetPlatform.TitleSlug, targetPlatform.Title))
                    {
                        item.Series = targetPlatform;
                        _unmanagedDiskScanner.EnrichItem(item);
                    }
                }

                scannedItems = scannedItems.Where(i => i.Series?.Id == seriesId.Value).ToList();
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

                var isBios = item.SeasonNumber == 99 ||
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

                var itemHashes = ExtractItemHashes(item.Hashes);
                if (itemHashes.Count == 0)
                {
                    item.Rejections = AppendRejection(
                        item.Rejections,
                        new ImportRejection(ImportRejectionReason.UnverifiedRomHash, "File has no verifiable ROM hash"));
                    filteredItems.Add(item);
                    continue;
                }

                var platformId = item.Series?.Id ?? 0;
                if (platformId > 0)
                {
                    var existingFiles = GetExistingFilesForSeries(platformId, existingBySeries);
                    var excludeRelativePath = item.Series != null && !string.IsNullOrWhiteSpace(item.Series.Path) && item.Series.Path.IsParentPath(item.Path)
                        ? item.Series.Path.GetRelativePath(item.Path)
                        : null;

                    var existingHashes = BuildPlatformHashSet(existingFiles, excludeRelativePath);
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

                if (!seenHashesByPlatform.TryGetValue(platformId, out var seenHashes))
                {
                    seenHashes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    seenHashesByPlatform[platformId] = seenHashes;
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
                item.SeasonNumber = decision.LocalEpisode.SeasonNumber;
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
            item.SeasonNumber = romFile.RegionNumber;
            item.Episodes = games.Where(e => e.RomFileId == romFile.Id).ToList();
            item.ReleaseGroup = romFile.ReleaseGroup;
            item.Quality = romFile.Quality;
            item.Languages = romFile.Languages;
            item.IndexerFlags = (int)romFile.IndexerFlags;
            item.ReleaseType = romFile.ReleaseType;
            item.Size = GetItemFileSize(item.Path);
            item.Rejections = Enumerable.Empty<ImportRejection>();
            item.EpisodeFileId = romFile.Id;

            _unmanagedDiskScanner?.EnrichItem(item);

            return item;
        }

        public void Execute(ManualImportCommand message)
        {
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

            for (var i = 0; i < message.Files.Count; i++)
            {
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

                var platform = _seriesService.GetSeries(file.SeriesId);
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

                        using var archive = ZipFile.OpenRead(zipPath);
                        var entry = archive.GetEntry(entryName) ?? archive.Entries.FirstOrDefault(e => e.FullName == entryName || e.Name == Path.GetFileName(entryName));
                        if (entry != null)
                        {
                            entry.ExtractToFile(actualPath, true);

                            if (DiscSheetHelper.IsDiscSheetExtension(Path.GetExtension(entryName)))
                            {
                                extractedCompanionZipEntries = ExtractCompanionDiscEntriesFromZip(archive, entry, tempExtractDir, actualPath);
                            }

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
                    localGame.DownloadClientEpisodeInfo = trackedDownload?.RemoteEpisode?.ParsedEpisodeInfo;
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

                _unmanagedDiskScanner?.VerifyAndEnrichLocalEpisode(localGame);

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
                    !localGame.IsCorruptArchive &&
                    !HasAnyComputedHash(localGame.RomHashes) &&
                    string.IsNullOrWhiteSpace(localGame.ReleaseHash) &&
                    string.IsNullOrWhiteSpace(localGame.ChdHash))
                {
                    var computedHashes = UnmanagedDiskScanner.ComputeFileOrArchiveHashes(actualPath);
                    if (computedHashes.ContainsKey("CORRUPT_ARCHIVE"))
                    {
                        localGame.IsCorruptArchive = true;
                    }
                    else if (HasAnyComputedHash(computedHashes))
                    {
                        localGame.RomHashes = computedHashes;
                        if (computedHashes.TryGetValue("SHA-1", out var sha1) && !string.IsNullOrWhiteSpace(sha1))
                        {
                            localGame.ReleaseHash = sha1;
                        }
                        else if (computedHashes.TryGetValue("CRC32", out var crc32) && !string.IsNullOrWhiteSpace(crc32))
                        {
                            localGame.ReleaseHash = crc32;
                        }

                        if (computedHashes.TryGetValue("CHD-SHA1", out var chdSha1) && !string.IsNullOrWhiteSpace(chdSha1))
                        {
                            localGame.ChdHash = chdSha1;
                        }
                        else if (computedHashes.TryGetValue("CHD-RAW-SHA1", out var chdRawSha1) && !string.IsNullOrWhiteSpace(chdRawSha1))
                        {
                            localGame.ChdHash = chdRawSha1;
                        }
                    }
                }

                if (File.Exists(actualPath) &&
                    (localGame.IsCorruptArchive ||
                     (!HasAnyComputedHash(localGame.RomHashes) &&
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

                var localHashes = ExtractRomHashes(localGame);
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
                        ? BuildPlatformHashSet(GetExistingFilesForSeries(platform.Id, existingFilesBySeries), excludeRelPath)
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
                foreach (var groupedUntrackedImport in untrackedImports.GroupBy(i => new { i.EpisodeFile.PlatformId, i.EpisodeFile.RegionNumber }))
                {
                    var localGames = groupedUntrackedImport.Select(u => u.ImportDecision.LocalEpisode).ToList();
                    var romFiles = groupedUntrackedImport.Select(u => u.EpisodeFile).ToList();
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
                    var romFiles = importedResults.Where(i => i.EpisodeFile != null).Select(i => i.EpisodeFile).ToList();
                    var platformId = importedPlatform?.Id ?? trackedDownload.RemoteEpisode?.Series?.Id ?? 0;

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
                        .Where(f => IsExtractableArchiveFile(f) && !ArchiveRepackService.IsNonRomArchiveJunkFile(f))
                        .ToList();

                    if (existingArchives.Count == 0)
                    {
                        return extractDir;
                    }
                }

                Directory.CreateDirectory(extractDir);
                var rejectedExtensions = FileExtensions.ParseUserRejectedExtensions(_configService?.UserRejectedExtensions ?? string.Empty);
                var extractedFiles = new List<string>();
                ExtractArchiveRecursiveForManualImport(archivePath, extractDir, 0, 5, rejectedExtensions, extractedFiles, deleteSourceArchive: false);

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

        private static void ExtractArchiveRecursiveForManualImport(
            string archivePath,
            string targetDir,
            int depth,
            int maxDepth,
            HashSet<string> rejectedExtensions,
            List<string> collectedFiles,
            bool deleteSourceArchive)
        {
            if (depth > maxDepth || string.IsNullOrWhiteSpace(archivePath) || !File.Exists(archivePath))
            {
                return;
            }

            Directory.CreateDirectory(targetDir);
            var targetDirFull = Path.GetFullPath(targetDir);
            if (!targetDirFull.EndsWith(Path.DirectorySeparatorChar.ToString()))
            {
                targetDirFull += Path.DirectorySeparatorChar;
            }

            var fileName = Path.GetFileName(archivePath);
            var ext = Path.GetExtension(archivePath)?.ToLowerInvariant() ?? string.Empty;
            var newlyExtracted = new List<string>();
            var newlyExtractedSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            var isStreamReaderFormat = fileName.EndsWith(".tar.gz", StringComparison.OrdinalIgnoreCase) ||
                                       fileName.EndsWith(".tar.bz2", StringComparison.OrdinalIgnoreCase) ||
                                       ext is ".tgz" or ".tbz2" or ".tb2" or ".gz" or ".bz2" or ".tar";

            if (isStreamReaderFormat)
            {
                using var fs = File.OpenRead(archivePath);
                using var reader = ReaderFactory.OpenReader(fs);
                while (reader.MoveToNextEntry())
                {
                    if (reader.Entry.IsDirectory)
                    {
                        continue;
                    }

                    var rawKey = ArchiveRepackService.NormalizeArchiveEntryPath(reader.Entry.Key);
                    var entryName = Path.GetFileName(rawKey);
                    if (string.IsNullOrWhiteSpace(rawKey) || (string.Equals(entryName, "data", StringComparison.OrdinalIgnoreCase) && ext is ".gz" or ".bz2"))
                    {
                        var fallbackName = Path.GetFileNameWithoutExtension(archivePath);
                        if (string.IsNullOrWhiteSpace(fallbackName))
                        {
                            continue;
                        }

                        rawKey = fallbackName;
                        entryName = fallbackName;
                    }

                    if (ArchiveRepackService.IsJunkEntry(rawKey, entryName) ||
                        ArchiveRepackService.IsNonRomArchiveJunkFile(rawKey))
                    {
                        continue;
                    }

                    var entryExt = Path.GetExtension(entryName);
                    if (ShouldSkipExtractedExtensionForManualImport(entryExt, rejectedExtensions))
                    {
                        continue;
                    }

                    var destPath = ArchiveRepackService.ToSafeExtractPath(targetDirFull, rawKey, preserveRelativePaths: true);
                    if (string.IsNullOrWhiteSpace(destPath))
                    {
                        continue;
                    }

                    var destParent = Path.GetDirectoryName(destPath);
                    if (!string.IsNullOrWhiteSpace(destParent) && !Directory.Exists(destParent))
                    {
                        Directory.CreateDirectory(destParent);
                    }

                    reader.WriteEntryToFile(destPath, new ExtractionOptions { ExtractFullPath = false, Overwrite = true });
                    if (newlyExtractedSet.Add(destPath))
                    {
                        newlyExtracted.Add(destPath);
                    }
                }
            }
            else if (ArchiveRepackService.IsArchiveExtension(ext))
            {
                ArchiveRepackService.ForEachArchiveEntry(archivePath, (rawKey, openStream) =>
                {
                    var entryKey = ArchiveRepackService.NormalizeArchiveEntryPath(rawKey);
                    var entryName = Path.GetFileName(entryKey);
                    if (ArchiveRepackService.IsJunkEntry(entryKey, entryName) ||
                        ArchiveRepackService.IsNonRomArchiveJunkFile(entryKey))
                    {
                        return;
                    }

                    var entryExt = Path.GetExtension(entryName);
                    if (ShouldSkipExtractedExtensionForManualImport(entryExt, rejectedExtensions))
                    {
                        return;
                    }

                    var destPath = ArchiveRepackService.ToSafeExtractPath(targetDirFull, entryKey, preserveRelativePaths: true);
                    if (string.IsNullOrWhiteSpace(destPath))
                    {
                        return;
                    }

                    var destParent = Path.GetDirectoryName(destPath);
                    if (!string.IsNullOrWhiteSpace(destParent) && !Directory.Exists(destParent))
                    {
                        Directory.CreateDirectory(destParent);
                    }

                    using (var entryStream = openStream())
                    using (var outputStream = File.Create(destPath))
                    {
                        entryStream.CopyTo(outputStream);
                    }

                    if (newlyExtractedSet.Add(destPath))
                    {
                        newlyExtracted.Add(destPath);
                    }
                });
            }

            if (deleteSourceArchive && File.Exists(archivePath))
            {
                try
                {
                    File.Delete(archivePath);
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException)
                {
                    StaticLogger.Trace(ex, "Unable to delete nested archive {0} after extraction", archivePath);
                }
            }

            foreach (var extractedPath in newlyExtracted)
            {
                if (IsExtractableArchiveFile(extractedPath) && depth < maxDepth)
                {
                    var extractedDir = Path.GetDirectoryName(extractedPath) ?? targetDir;
                    var nestedTargetDir = Path.Combine(
                        extractedDir,
                        Path.GetFileNameWithoutExtension(extractedPath) + "_extracted");
                    if (File.Exists(nestedTargetDir))
                    {
                        nestedTargetDir = Path.Combine(extractedDir, Path.GetFileNameWithoutExtension(extractedPath) + "_extracted_" + Guid.NewGuid().ToString("N")[..6]);
                    }

                    ExtractArchiveRecursiveForManualImport(extractedPath, nestedTargetDir, depth + 1, maxDepth, rejectedExtensions, collectedFiles, deleteSourceArchive: true);
                }
                else
                {
                    collectedFiles.Add(extractedPath);
                }
            }
        }

        private static bool IsExtractableArchiveFile(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath))
            {
                return false;
            }

            if (filePath.EndsWith(".tar.gz", StringComparison.OrdinalIgnoreCase) ||
                filePath.EndsWith(".tar.bz2", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            var ext = Path.GetExtension(filePath);
            return !string.IsNullOrWhiteSpace(ext) && FileExtensions.ArchiveExtensions.Contains(ext);
        }

        private static bool ShouldSkipExtractedExtensionForManualImport(string ext, HashSet<string> rejectedExtensions)
        {
            if (string.IsNullOrWhiteSpace(ext))
            {
                return false;
            }

            return FileExtensions.DangerousExtensions.Contains(ext) ||
                   FileExtensions.ExecutableExtensions.Contains(ext) ||
                   (rejectedExtensions != null && rejectedExtensions.Contains(ext));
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

        private static List<string> ExtractCompanionDiscEntriesFromZip(
            ZipArchive archive,
            ZipArchiveEntry sheetEntry,
            string tempExtractDir,
            string extractedSheetPath)
        {
            var extracted = new List<string>();
            if (archive == null || sheetEntry == null || string.IsNullOrWhiteSpace(tempExtractDir))
            {
                return extracted;
            }

            var sheetFullKey = sheetEntry.FullName.Replace('\\', '/');
            var sheetDir = Path.GetDirectoryName(sheetFullKey)?.Replace('\\', '/') ?? string.Empty;
            var trackReferenceNames = new HashSet<string>(
                DiscSheetHelper.ParseTrackReferences(extractedSheetPath)
                    .Select(Path.GetFileName)
                    .Where(n => !string.IsNullOrWhiteSpace(n)),
                StringComparer.OrdinalIgnoreCase);

            var tempExtractRoot = Path.GetFullPath(tempExtractDir);
            if (!tempExtractRoot.EndsWith(Path.DirectorySeparatorChar.ToString()))
            {
                tempExtractRoot += Path.DirectorySeparatorChar;
            }

            foreach (var sibling in archive.Entries)
            {
                if (sibling == sheetEntry ||
                    ArchiveRepackService.IsJunkEntry(sibling.FullName, sibling.Name) ||
                    ArchiveRepackService.IsNonRomArchiveJunkFile(sibling.FullName))
                {
                    continue;
                }

                var siblingExt = Path.GetExtension(sibling.Name);
                if (!DiscSheetHelper.IsCompanionTrackExtension(siblingExt) &&
                    !trackReferenceNames.Contains(sibling.Name))
                {
                    continue;
                }

                var siblingFullKey = sibling.FullName.Replace('\\', '/');
                var siblingDir = Path.GetDirectoryName(siblingFullKey)?.Replace('\\', '/') ?? string.Empty;
                var isSameSubtree = string.Equals(siblingDir, sheetDir, StringComparison.OrdinalIgnoreCase) ||
                                    (!string.IsNullOrEmpty(sheetDir) &&
                                     siblingDir.StartsWith(sheetDir + "/", StringComparison.OrdinalIgnoreCase));

                if (!isSameSubtree && !trackReferenceNames.Contains(sibling.Name))
                {
                    continue;
                }

                var relativeSibling = !string.IsNullOrEmpty(sheetDir) &&
                                      siblingFullKey.StartsWith(sheetDir + "/", StringComparison.OrdinalIgnoreCase)
                    ? siblingFullKey.Substring(sheetDir.Length + 1)
                    : sibling.Name;

                var destPath = Path.GetFullPath(Path.Combine(tempExtractRoot, relativeSibling.Replace('/', Path.DirectorySeparatorChar)));
                if (!destPath.StartsWith(tempExtractRoot, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var destParent = Path.GetDirectoryName(destPath);
                if (!string.IsNullOrWhiteSpace(destParent) && !Directory.Exists(destParent))
                {
                    Directory.CreateDirectory(destParent);
                }

                sibling.ExtractToFile(destPath, true);
                extracted.Add(sibling.FullName);
            }

            DiscSheetHelper.RepairSheetInPlaceIfNeeded(extractedSheetPath);
            return extracted;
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

        private static readonly string[] CryptographicHashKeys =
        {
            "CRC32",
            "SHA-1",
            "MD5",
            "SHA-256",
            "CHD-SHA1",
            "CHD-RAW-SHA1"
        };

        private static bool HasAnyComputedHash(Dictionary<string, string> hashes)
        {
            if (hashes == null || hashes.Count == 0 || hashes.ContainsKey("CORRUPT_ARCHIVE"))
            {
                return false;
            }

            foreach (var key in CryptographicHashKeys)
            {
                if (hashes.TryGetValue(key, out var val) && !string.IsNullOrWhiteSpace(val))
                {
                    return true;
                }
            }

            return false;
        }

        private static HashSet<string> ExtractItemHashes(Dictionary<string, string> hashes)
        {
            var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (hashes == null || hashes.Count == 0 || hashes.ContainsKey("CORRUPT_ARCHIVE"))
            {
                return result;
            }

            foreach (var key in CryptographicHashKeys)
            {
                if (hashes.TryGetValue(key, out var val) && !string.IsNullOrWhiteSpace(val))
                {
                    result.Add(val.Trim());
                }
            }

            return result;
        }

        private static HashSet<string> ExtractRomHashes(LocalGame localGame)
        {
            var result = ExtractItemHashes(localGame?.RomHashes);
            if (!string.IsNullOrWhiteSpace(localGame?.ReleaseHash))
            {
                result.Add(localGame.ReleaseHash.Trim());
            }

            if (!string.IsNullOrWhiteSpace(localGame?.ChdHash))
            {
                result.Add(localGame.ChdHash.Trim());
            }

            return result;
        }

        private List<RomFile> GetExistingFilesForSeries(int seriesId, Dictionary<int, List<RomFile>> cache)
        {
            if (_mediaFileService == null || seriesId <= 0)
            {
                return new List<RomFile>();
            }

            if (!cache.TryGetValue(seriesId, out var existingFiles))
            {
                existingFiles = _mediaFileService.GetFilesBySeries(seriesId) ?? new List<RomFile>();
                cache[seriesId] = existingFiles;
            }

            return existingFiles;
        }

        private static HashSet<string> BuildPlatformHashSet(List<RomFile> existingFiles, string excludeRelativePath)
        {
            var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (existingFiles == null)
            {
                return result;
            }

            foreach (var f in existingFiles)
            {
                if (f == null)
                {
                    continue;
                }

                if (!string.IsNullOrWhiteSpace(excludeRelativePath) &&
                    !string.IsNullOrWhiteSpace(f.RelativePath) &&
                    f.RelativePath.PathEquals(excludeRelativePath))
                {
                    continue;
                }

                if (!string.IsNullOrWhiteSpace(f.ReleaseHash))
                {
                    result.Add(f.ReleaseHash.Trim());
                }

                if (!string.IsNullOrWhiteSpace(f.ChdHash))
                {
                    result.Add(f.ChdHash.Trim());
                }
            }

            return result;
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
