using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Controllarr.Common.Disk;
using Controllarr.Common.EnsureThat;
using Controllarr.Common.Extensions;
using Controllarr.Core.Bios;
using Controllarr.Core.Configuration;
using Controllarr.Core.Download.TrackedDownloads;
using Controllarr.Core.Languages;
using Controllarr.Core.MediaFiles.Archive;
using Controllarr.Core.MediaFiles.GameImport.Aggregation;
using Controllarr.Core.MediaFiles.Intake;
using Controllarr.Core.MediaFiles.LibraryImport;
using Controllarr.Core.Messaging.Commands;
using Controllarr.Core.Messaging.Events;
using Controllarr.Core.Parser;
using Controllarr.Core.Parser.Model;
using Controllarr.Core.Platforms;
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

    public partial class ManualImportService : IExecute<ManualImportCommand>, IManualImportService
    {
        private readonly IDiskProvider _diskProvider;
        private readonly IParsingService _parsingService;
        private readonly IDiskScanService _diskScanService;
        private readonly IMakeImportDecision _importDecisionMaker;
        private readonly IPlatformService _platformService;
        private readonly IGameService _gameService;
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
            _platformService = seriesService;
            _gameService = episodeService;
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
            var platform = _platformService.GetSeries(platformId);
            var directoryInfo = new DirectoryInfo(platform.Path);
            var platformFiles = regionNumber.HasValue ? _mediaFileService.GetFilesBySeason(platformId, regionNumber.Value) : _mediaFileService.GetFilesBySeries(platformId);
            var games = _gameService.GetEpisodeBySeries(platform.Id);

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
                var allPlatforms = _platformService.GetAllSeries() ?? new List<Platform>();
                var isManagedLibraryPath = allPlatforms.Any(p =>
                    !string.IsNullOrWhiteSpace(p.Path) &&
                    (p.Path.PathEquals(path) || p.Path.IsParentPath(path)));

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
            var platform = _platformService.GetSeries(platformId);

            var languageParse = LanguageParser.ParseLanguages(path);

            if (languageParse.Count <= 1 && languageParse.First() == Language.Unknown && platform != null)
            {
                languageParse = new List<Language> { platform.OriginalLanguage };
                _logger.Debug("Language couldn't be parsed from release, falling back to platform original language: {0}", platform.OriginalLanguage.Name);
            }

            if (gameIds.Any())
            {
                var downloadClientItem = GetTrackedDownload(downloadId)?.DownloadItem;
                var games = _gameService.GetEpisodes(gameIds);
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
    }
}
