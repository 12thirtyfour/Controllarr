using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using FluentValidation;
using FluentValidation.Results;
using NLog;
using NzbDrone.Common.Disk;
using NzbDrone.Common.EnsureThat;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.Dat;
using NzbDrone.Core.Exceptions;
using NzbDrone.Core.Games;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.MediaFiles.Archive;
using NzbDrone.Core.MediaFiles.Disc;
using NzbDrone.Core.MediaFiles.LibraryImport;
using NzbDrone.Core.Messaging.Commands;
using NzbDrone.Core.MetadataSource;
using NzbDrone.Core.MetadataSource.Game;
using NzbDrone.Core.Organizer;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Platforms.Commands;
using NzbDrone.Core.RootFolders;

namespace NzbDrone.Core.Platforms
{
    public interface IAddPlatformService
    {
        Platform AddSeries(Platform newSeries);
        List<Platform> AddSeries(List<Platform> newSeries, bool ignoreErrors = false);
    }

    public class AddPlatformService : IAddPlatformService, IExecute<ImportPlatformFilesCommand>
    {
        private readonly IPlatformService _seriesService;
        private readonly IGameService _episodeService;
        private readonly IProvidePlatformInfo _seriesInfo;
        private readonly IGameMetadataProxy _gameMetadataProxy;
        private readonly IGameCatalogService _gameCatalogService;
        private readonly IBuildFileNames _fileNameBuilder;
        private readonly IAddPlatformValidator _addSeriesValidator;
        private readonly IDiskProvider _diskProvider;
        private readonly IRootFolderService _rootFolderService;
        private readonly IManageCommandQueue _commandQueueManager;
        private readonly IConfigService _configService;
        private readonly IRefreshGameService _refreshGameService;
        private readonly IMediaFileService _mediaFileService;
        private readonly IDatCacheService _datCacheService;
        private readonly Logger _logger;

        public AddPlatformService(IPlatformService seriesService,
                                IGameService episodeService,
                                IProvidePlatformInfo seriesInfo,
                                IGameMetadataProxy gameMetadataProxy,
                                IGameCatalogService gameCatalogService,
                                IBuildFileNames fileNameBuilder,
                                IAddPlatformValidator addSeriesValidator,
                                IDiskProvider diskProvider,
                                IRootFolderService rootFolderService,
                                IManageCommandQueue commandQueueManager,
                                Logger logger,
                                IConfigService configService = null,
                                IRefreshGameService refreshGameService = null,
                                IMediaFileService mediaFileService = null,
                                IDatCacheService datCacheService = null)
        {
            _seriesService = seriesService;
            _episodeService = episodeService;
            _seriesInfo = seriesInfo;
            _gameMetadataProxy = gameMetadataProxy;
            _gameCatalogService = gameCatalogService;
            _fileNameBuilder = fileNameBuilder;
            _addSeriesValidator = addSeriesValidator;
            _diskProvider = diskProvider;
            _rootFolderService = rootFolderService;
            _commandQueueManager = commandQueueManager;
            _configService = configService;
            _refreshGameService = refreshGameService;
            _mediaFileService = mediaFileService;
            _datCacheService = datCacheService;
            _logger = logger;
        }

        public void Execute(ImportPlatformFilesCommand message)
        {
            if (message == null || message.SeriesId <= 0)
            {
                return;
            }

            var platform = _seriesService.GetSeries(message.SeriesId);
            if (platform == null)
            {
                return;
            }

            var incomingList = (message.IncomingPaths ?? Enumerable.Empty<string>())
                .Where(p => !string.IsNullOrWhiteSpace(p))
                .ToList();

            _logger.Info("Starting library file import for {0} from {1} incoming path(s)", platform.Title, incomingList.Count);

            EnsurePlatformFoldersCreated(platform);

            if (message.PopulateLibraryInfo)
            {
                PopulatePlatformLibraryInfo(platform);
            }

            var routedPlatformIds = new HashSet<int>();
            foreach (var incomingPath in incomingList)
            {
                ImportIncomingFilesToPlatform(platform, incomingPath, routedPlatformIds);
            }

            _logger.Info("Completed library file import for {0}; queuing platform scan and metadata refresh", platform.Title);
            var refreshIds = new List<int> { platform.Id };
            foreach (var routedId in routedPlatformIds)
            {
                if (routedId > 0 && routedId != platform.Id)
                {
                    refreshIds.Add(routedId);
                }
            }

            _commandQueueManager?.Push(new RefreshPlatformCommand(refreshIds, true));
        }

        public Platform AddSeries(Platform newSeries)
        {
            Ensure.That(newSeries, () => newSeries).IsNotNull();

            if (_gameCatalogService != null &&
                _gameCatalogService.TryGetGameEntry(newSeries.CatalogId, out var gameEntry))
            {
                return AddGameOrParentPlatform(newSeries, gameEntry);
            }

            var existingPlatform = FindExistingPlatform(newSeries);

            if (existingPlatform != null)
            {
                _logger.Info("Platform {0} already exists in library (ID {1}); importing incoming content into library", existingPlatform.Title, existingPlatform.Id);
                ImportIncomingContentToExistingPlatform(newSeries, existingPlatform);
                return existingPlatform;
            }

            var incomingSourcePath = newSeries.Path;
            newSeries = AddSkyhookData(newSeries);
            newSeries = SetPropertiesAndValidate(newSeries, incomingSourcePath);

            _logger.Info("Adding Platform {0} Path: [{1}]", newSeries, newSeries.Path);
            EnsurePlatformFoldersCreated(newSeries);
            var addedSeries = _seriesService.AddSeries(newSeries) ?? newSeries;

            if (!string.IsNullOrWhiteSpace(incomingSourcePath))
            {
                if (_commandQueueManager != null)
                {
                    _commandQueueManager.Push(new ImportPlatformFilesCommand(
                        addedSeries.Id,
                        new List<string> { incomingSourcePath },
                        populateLibraryInfo: true));
                }
                else
                {
                    PopulatePlatformLibraryInfo(addedSeries);
                    ImportIncomingFilesToPlatform(addedSeries, incomingSourcePath);
                }
            }

            return addedSeries;
        }

        public List<Platform> AddSeries(List<Platform> newSeries, bool ignoreErrors = false)
        {
            var added = DateTime.UtcNow;
            var seriesToAdd = new List<Platform>();
            var incomingSourcePaths = new List<(Platform Platform, string IncomingPath)>();
            var existingSeriesToReturn = new List<Platform>();

            foreach (var s in newSeries)
            {
                if (s.Path.IsNullOrWhiteSpace())
                {
                    _logger.Info("Adding Platform {0} Root Folder Path: [{1}]", s, s.RootFolderPath);
                }
                else
                {
                    _logger.Info("Adding Platform {0} Path: [{1}]", s, s.Path);
                }

                try
                {
                    var incomingSourcePath = s.Path;

                    if (_gameCatalogService != null &&
                        _gameCatalogService.TryGetGameEntry(s.CatalogId, out var gameEntry))
                    {
                        _gameCatalogService.RegisterGameSelection(gameEntry.CatalogId);
                        s.CatalogId = gameEntry.PlatformCatalogId;
                        s.Title = gameEntry.PlatformName;
                        s.TitleSlug = gameEntry.PlatformSlug;
                        s.Path = null;
                        s.Seasons = null;
                        incomingSourcePath = null;
                    }

                    var existing = FindExistingPlatform(s);

                    if (existing != null)
                    {
                        _logger.Info("Platform ID {0} was already present: Platform {1} exists in database as {2} (ID {3}); importing incoming files into existing library", s.CatalogId, s.Title, existing.Title, existing.Id);
                        ImportIncomingContentToExistingPlatform(s, existing);
                        if (!existingSeriesToReturn.Any(e => e.Id == existing.Id))
                        {
                            existingSeriesToReturn.Add(existing);
                        }

                        continue;
                    }

                    var series = AddSkyhookData(s);
                    series = SetPropertiesAndValidate(series, incomingSourcePath);
                    series.Added = added;

                    var queuedSeries = seriesToAdd.FirstOrDefault(f =>
                        f.CatalogId == series.CatalogId ||
                        string.Equals(f.Title, series.Title, StringComparison.OrdinalIgnoreCase) ||
                        (!string.IsNullOrWhiteSpace(f.TitleSlug) && string.Equals(f.TitleSlug, series.TitleSlug, StringComparison.OrdinalIgnoreCase)) ||
                        (!string.IsNullOrWhiteSpace(f.Path) && string.Equals(f.Path, series.Path, StringComparison.OrdinalIgnoreCase)));

                    if (queuedSeries != null)
                    {
                        _logger.Trace("Platform ID {0} ({1}) was already queued for addition; queueing incoming source path [{2}]", s.CatalogId, s.Title, incomingSourcePath);
                        if (!string.IsNullOrWhiteSpace(incomingSourcePath))
                        {
                            incomingSourcePaths.Add((queuedSeries, incomingSourcePath));
                        }

                        continue;
                    }

                    if (string.IsNullOrWhiteSpace(incomingSourcePath))
                    {
                        EnsurePlatformFoldersCreated(series);
                    }

                    seriesToAdd.Add(series);
                    incomingSourcePaths.Add((series, incomingSourcePath));
                }
                catch (ValidationException ex)
                {
                    if (!ignoreErrors)
                    {
                        throw;
                    }

                    _logger.Debug("Platform {0} with ID {1} was not added due to validation failures. {2}", s, s.CatalogId, ex.Message);
                }
            }

            var addedSeries = SaveAddedSeries(seriesToAdd, incomingSourcePaths);
            addedSeries.AddRange(existingSeriesToReturn);

            return addedSeries;
        }

        private List<Platform> SaveAddedSeries(List<Platform> seriesToAdd, List<(Platform Platform, string IncomingPath)> incomingSourcePaths)
        {
            if (seriesToAdd.Empty())
            {
                return new List<Platform>();
            }

            foreach (var series in seriesToAdd)
            {
                EnsurePlatformFoldersCreated(series);
            }

            var addedSeries = _seriesService.AddSeries(seriesToAdd) ?? new List<Platform>();

            foreach (var added in addedSeries)
            {
                var matchingIncoming = incomingSourcePaths
                    .Where(p => p.Platform.CatalogId == added.CatalogId ||
                                string.Equals(p.Platform.Path, added.Path, StringComparison.OrdinalIgnoreCase))
                    .Select(p => p.IncomingPath)
                    .Where(p => !string.IsNullOrWhiteSpace(p))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();

                if (!matchingIncoming.Any())
                {
                    continue;
                }

                if (_commandQueueManager != null)
                {
                    _commandQueueManager.Push(new ImportPlatformFilesCommand(
                        added.Id,
                        matchingIncoming,
                        populateLibraryInfo: true));
                }
                else
                {
                    PopulatePlatformLibraryInfo(added);

                    foreach (var incomingPath in matchingIncoming)
                    {
                        ImportIncomingFilesToPlatform(added, incomingPath);
                    }
                }
            }

            return addedSeries;
        }

        private void PopulatePlatformLibraryInfo(Platform series)
        {
            if (series == null || series.Id <= 0 || _seriesInfo == null || _refreshGameService == null)
            {
                return;
            }

            try
            {
                _logger.Info("Populating library information for newly added platform {0} before importing files", series.Title);
                var tuple = _seriesInfo.GetSeriesInfo(series.CatalogId, series.Language, series.SeasonType);
                var seriesInfo = tuple?.Item1;
                var episodes = tuple?.Item2;

                if (seriesInfo != null)
                {
                    series.LastInfoSync = DateTime.UtcNow;
                    if (seriesInfo.Seasons != null && seriesInfo.Seasons.Any() && (series.Seasons == null || !series.Seasons.Any()))
                    {
                        series.Seasons = seriesInfo.Seasons;
                    }

                    _seriesService.UpdateSeries(series, publishUpdatedEvent: false);
                }

                if (episodes != null)
                {
                    _refreshGameService.RefreshGameInfo(series, episodes);
                }
            }
            catch (Exception ex)
            {
                _logger.Warn(ex, "Unable to populate library information for {0} before importing files", series.Title);
            }
        }

        private Platform FindExistingPlatform(Platform candidate)
        {
            var existing = _seriesService.FindByTvdbId(candidate.CatalogId);
            if (existing == null && !string.IsNullOrWhiteSpace(candidate.Title))
            {
                existing = _seriesService.FindByTitle(candidate.Title);
            }

            if (existing == null && !string.IsNullOrWhiteSpace(candidate.Path))
            {
                existing = _seriesService.FindByPath(candidate.Path);
            }

            if (existing == null && !string.IsNullOrWhiteSpace(candidate.TitleSlug))
            {
                existing = _seriesService.GetAllSeries()
                    .FirstOrDefault(s => string.Equals(s.TitleSlug, candidate.TitleSlug, StringComparison.OrdinalIgnoreCase));
            }

            return existing;
        }

        private void ImportIncomingFilesToPlatform(Platform series, string incomingSourcePath, HashSet<int> routedPlatformIds = null)
        {
            if (_diskProvider == null || string.IsNullOrWhiteSpace(series?.Path))
            {
                return;
            }

            try
            {
                var platformHashesCache = new Dictionary<int, HashSet<string>>();
                var candidateArchive = ResolveCandidateArchive(incomingSourcePath);
                if (string.IsNullOrWhiteSpace(candidateArchive))
                {
                    candidateArchive = ResolveCandidateArchive(series.Path);
                }

                if (!string.IsNullOrWhiteSpace(candidateArchive) && _diskProvider.FileExists(candidateArchive))
                {
                    ExtractArchiveToDirectory(candidateArchive, series.Path, series, platformHashesCache);
                }
                else if (!string.IsNullOrWhiteSpace(incomingSourcePath) &&
                         _diskProvider.FolderExists(incomingSourcePath) &&
                         !incomingSourcePath.PathEquals(series.Path))
                {
                    CopyFolderContent(incomingSourcePath, series.Path, series, routedPlatformIds, platformHashesCache);
                }

                if (_diskProvider.FolderExists(series.Path))
                {
                    OrganizeLooseFilesInPlatformDirectory(series.Path, series, routedPlatformIds, platformHashesCache);
                }
            }
            catch (Exception ex)
            {
                _logger.Warn(ex, "Unable to import incoming files for {0} from {1}", series.Title, incomingSourcePath);
            }
        }

        private Platform AddGameOrParentPlatform(Platform newSeries, GameCatalogEntry gameEntry)
        {
            _gameCatalogService.RegisterGameSelection(gameEntry.CatalogId);

            var existingPlatform = _seriesService.FindByTvdbId(gameEntry.PlatformCatalogId) ??
                                   _seriesService.FindByTitle(gameEntry.PlatformName);

            if (existingPlatform != null)
            {
                _logger.Info("Platform {0} already exists; monitoring game {1} under {2}", existingPlatform.Title, gameEntry.Title, gameEntry.RegionName);

                var existingEpisodes = _episodeService?.GetEpisodeBySeries(existingPlatform.Id) ?? new List<Game>();
                var matchingEpisode = existingEpisodes.FirstOrDefault(e =>
                    e.CatalogId == gameEntry.CatalogId ||
                    string.Equals(e.Title, gameEntry.Title, StringComparison.OrdinalIgnoreCase));

                if (matchingEpisode != null)
                {
                    if (!matchingEpisode.Monitored)
                    {
                        _episodeService.SetEpisodeMonitored(matchingEpisode.Id, true);
                    }
                }
                else if (_episodeService != null)
                {
                    var nextEpisodeNum = existingEpisodes
                        .Where(e => e.RegionNumber == gameEntry.RegionNumber)
                        .Select(e => e.GameNumber)
                        .DefaultIfEmpty(0)
                        .Max() + 1;

                    gameEntry.GameNumber = nextEpisodeNum;
                    var newEpisode = _gameCatalogService.CreateEpisodeForGame(gameEntry, existingPlatform.Id, true);
                    _episodeService.InsertMany(new List<Game> { newEpisode });
                }

                var regionSeason = existingPlatform.Seasons?.FirstOrDefault(s => s.SeasonNumber == gameEntry.RegionNumber);
                if (regionSeason != null && !regionSeason.Monitored)
                {
                    regionSeason.Monitored = true;
                }

                if (!existingPlatform.Monitored)
                {
                    existingPlatform.Monitored = true;
                }

                _seriesService.UpdateSeries(existingPlatform, false);
                _gameCatalogService.ClearPendingPlatformSelections(gameEntry.PlatformCatalogId);

                return existingPlatform;
            }

            if (string.IsNullOrWhiteSpace(newSeries.RootFolderPath))
            {
                var defaultRoot = _rootFolderService?.All()?.FirstOrDefault(r => !string.IsNullOrWhiteSpace(r.Path))?.Path;

                if (string.IsNullOrWhiteSpace(defaultRoot))
                {
                    var anySeries = _seriesService.GetAllSeries()?.FirstOrDefault(s => !string.IsNullOrWhiteSpace(s.Path));
                    if (anySeries != null)
                    {
                        defaultRoot = !string.IsNullOrWhiteSpace(anySeries.RootFolderPath)
                            ? anySeries.RootFolderPath
                            : Path.GetDirectoryName(anySeries.Path);
                    }
                }

                if (!string.IsNullOrWhiteSpace(defaultRoot))
                {
                    newSeries.RootFolderPath = defaultRoot;
                }
            }

            newSeries.CatalogId = gameEntry.PlatformCatalogId;
            newSeries.Title = gameEntry.PlatformName;
            newSeries.TitleSlug = gameEntry.PlatformSlug;
            newSeries.Path = null;
            newSeries.Seasons = null;
            newSeries.Monitored = true;

            if (newSeries.AddOptions != null)
            {
                newSeries.AddOptions.Monitor = MonitorTypes.Skip;
            }

            newSeries = AddSkyhookData(newSeries);
            newSeries = SetPropertiesAndValidate(newSeries);

            _logger.Info("Auto-provisioning Platform {0} for Game {1} at Path: [{2}]", newSeries.Title, gameEntry.Title, newSeries.Path);
            EnsurePlatformFoldersCreated(newSeries);
            _seriesService.AddSeries(newSeries);

            return newSeries;
        }

        private void EnsurePlatformFoldersCreated(Platform series, string incomingSourcePath = null)
        {
            if (_diskProvider == null || string.IsNullOrWhiteSpace(series?.Path))
            {
                return;
            }

            try
            {
                if (!_diskProvider.FolderExists(series.Path))
                {
                    _diskProvider.CreateFolder(series.Path);
                }

                var biosPath = Path.Combine(series.Path, "BIOS");
                if (!_diskProvider.FolderExists(biosPath))
                {
                    _diskProvider.CreateFolder(biosPath);
                }

                if (series.RegionFolder && series.Seasons != null)
                {
                    MigrateLegacyRegionFolders(series.Path);

                    foreach (var season in series.Seasons.Where(s => s.Monitored))
                    {
                        var regionFolder = _fileNameBuilder?.GetSeasonFolder(series, season.SeasonNumber);
                        if (string.IsNullOrWhiteSpace(regionFolder))
                        {
                            regionFolder = ResolveCanonicalRegionFolderName(season.SeasonNumber, season.Title);
                        }

                        if (!string.IsNullOrWhiteSpace(regionFolder))
                        {
                            var fullRegionPath = Path.Combine(series.Path, regionFolder);
                            if (!_diskProvider.FolderExists(fullRegionPath))
                            {
                                _diskProvider.CreateFolder(fullRegionPath);
                            }
                        }
                    }
                }

                ImportIncomingFilesToPlatform(series, incomingSourcePath);
            }
            catch (Exception ex)
            {
                _logger.Warn(ex, "Unable to automatically create platform folder structure for {0} at {1}", series.Title, series.Path);
            }
        }

        private string ResolveCandidateArchive(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || _diskProvider == null)
            {
                return string.Empty;
            }

            if (_diskProvider.FileExists(path) &&
                ArchiveRepackService.IsArchiveExtension(Path.GetExtension(path)))
            {
                return path;
            }

            if (_diskProvider.FolderExists(path))
            {
                return string.Empty;
            }

            if (_diskProvider.FileExists(path + ".zip"))
            {
                return path + ".zip";
            }

            if (_diskProvider.FileExists(path + ".7z"))
            {
                return path + ".7z";
            }

            if (_diskProvider.FileExists(path + ".rar"))
            {
                return path + ".rar";
            }

            return string.Empty;
        }

        private void ImportIncomingContentToExistingPlatform(Platform incoming, Platform existing)
        {
            try
            {
                existing.RegionFolder = true;
                if (!string.IsNullOrWhiteSpace(incoming?.PreferredArchiveFormat))
                {
                    existing.PreferredArchiveFormat = incoming.PreferredArchiveFormat;
                }
                else if (string.IsNullOrWhiteSpace(existing.PreferredArchiveFormat))
                {
                    existing.PreferredArchiveFormat = "auto";
                }

                if (!_diskProvider.FolderExists(existing.Path))
                {
                    _diskProvider.CreateFolder(existing.Path);
                }

                EnsurePlatformFoldersCreated(existing);
                if (!string.IsNullOrWhiteSpace(incoming?.Path) && _commandQueueManager != null)
                {
                    _commandQueueManager.Push(new ImportPlatformFilesCommand(
                        existing.Id,
                        new List<string> { incoming.Path },
                        populateLibraryInfo: false));
                }
                else
                {
                    ImportIncomingFilesToPlatform(existing, incoming?.Path);
                    _commandQueueManager?.Push(new RefreshPlatformCommand(new List<int> { existing.Id }, true));
                }
            }
            catch (Exception ex)
            {
                _logger.Warn(ex, "Failed to import incoming content for existing platform {0}", existing.Title);
            }
        }

        private void ExtractArchiveToDirectory(string archivePath, string destinationDirectory, Platform platform, Dictionary<int, HashSet<string>> platformHashesCache = null)
        {
            if (!_diskProvider.FolderExists(destinationDirectory))
            {
                _diskProvider.CreateFolder(destinationDirectory);
            }

            platformHashesCache ??= new Dictionary<int, HashSet<string>>();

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
                const int maxNestedArchiveDepth = 5;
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
                        if (currentDepth < maxNestedArchiveDepth)
                        {
                            nestedArchiveQueue.Enqueue((destFile, virtualPath, currentDepth + 1));
                        }

                        return;
                    }

                    if (string.IsNullOrWhiteSpace(multiTrackGameDir) &&
                        !regionFolder.Equals("BIOS", StringComparison.OrdinalIgnoreCase) &&
                        File.Exists(destFile))
                    {
                        var hashes = UnmanagedDiskScanner.ComputeFileOrArchiveHashes(destFile, validExtensions, _datCacheService, _logger);
                        if (!IsVerifiedInDatCache(hashes, platform))
                        {
                            _logger.Warn("Skipping extracted ROM '{0}' with no verified DAT hash", entryFileName);
                            if (wroteFile && _diskProvider.FileExists(destFile))
                            {
                                _diskProvider.DeleteFile(destFile);
                            }

                            return;
                        }

                        var targetHashes = GetExistingHashesForPlatform(platform?.Id ?? 0, platformHashesCache);
                        if (HasAnyMatchingHash(hashes, targetHashes))
                        {
                            _logger.Debug("Skipping extracted duplicate ROM '{0}'; hash already exists in {1}", entryFileName, platform?.Title ?? "library");
                            if (wroteFile && _diskProvider.FileExists(destFile))
                            {
                                _diskProvider.DeleteFile(destFile);
                            }

                            return;
                        }

                        AddHashesToSet(hashes, targetHashes);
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
                                        var zipHashes = UnmanagedDiskScanner.ComputeFileOrArchiveHashes(innerArchivePath, validExtensions, _datCacheService, _logger);
                                        var targetHashes = GetExistingHashesForPlatform(platform?.Id ?? 0, platformHashesCache);
                                        if (!IsVerifiedInDatCache(zipHashes, platform) || HasAnyMatchingHash(zipHashes, targetHashes))
                                        {
                                            _logger.Debug("Skipping nested ROM archive '{0}' (missing hash or duplicate)", Path.GetFileName(innerArchivePath));
                                            if (_diskProvider.FileExists(innerArchivePath))
                                            {
                                                _diskProvider.DeleteFile(innerArchivePath);
                                            }

                                            keptAsCleanSingleZip = true;
                                            continue;
                                        }

                                        AddHashesToSet(zipHashes, targetHashes);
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

        private void CopyFolderContent(string sourceDirectory, string destinationDirectory, Platform platform, HashSet<int> routedPlatformIds = null, Dictionary<int, HashSet<string>> platformHashesCache = null)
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

        private void OrganizeLooseFilesInPlatformDirectory(string platformDirectory, Platform platform, HashSet<int> routedPlatformIds = null, Dictionary<int, HashSet<string>> platformHashesCache = null)
        {
            try
            {
                var directFiles = _diskProvider.GetFiles(platformDirectory, false);
                OrganizeRomFilesIntoRegions(directFiles, platformDirectory, platform, routedPlatformIds, platformHashesCache);
            }
            catch (Exception ex)
            {
                _logger.Debug(ex, "Unable to organize loose files in platform directory '{0}'", platformDirectory);
            }
        }

        private void OrganizeRomFilesIntoRegions(IEnumerable<string> files, string destinationDirectory, Platform platform, HashSet<int> routedPlatformIds = null, Dictionary<int, HashSet<string>> platformHashesCache = null)
        {
            var validExtensions = MediaFileExtensions.RomExtensions;
            platformHashesCache ??= new Dictionary<int, HashSet<string>>();
            Dictionary<string, Platform> libraryPlatformsBySlug = null;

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
                    (ArchiveRepackService.IsMultiGameArchive(file, null, platform?.TitleSlug) ||
                     ArchiveRepackService.HasNestedArchiveEntries(file) ||
                     !ext.Equals(".zip", StringComparison.OrdinalIgnoreCase) ||
                     !RomFileMovingService.IsPlatformCompressionEnabled(platform)))
                {
                    ExtractArchiveToDirectory(file, destinationDirectory, platform, platformHashesCache);
                    continue;
                }

                var effectivePlatform = platform;
                var effectiveDestinationDir = destinationDirectory;
                var regionFolder = GameCatalogProxy.ResolveCanonicalRegionFolderForRom(file, fileName);
                var isBios = regionFolder.Equals("BIOS", StringComparison.OrdinalIgnoreCase) ||
                             RegionHelper.IsBios(fileName, null, null, file);

                if (!isBios && File.Exists(file))
                {
                    var hashes = UnmanagedDiskScanner.ComputeFileOrArchiveHashes(file, validExtensions, _datCacheService, _logger);
                    if (!IsVerifiedInDatCache(hashes, platform))
                    {
                        _logger.Warn("Skipping incoming ROM '{0}' with no verified DAT hash", fileName);
                        continue;
                    }

                    var targetHashes = GetExistingHashesForPlatform(platform?.Id ?? 0, platformHashesCache);
                    if (HasAnyMatchingHash(hashes, targetHashes))
                    {
                        _logger.Debug("Skipping incoming duplicate ROM '{0}'; hash already exists in {1}", fileName, platform?.Title ?? "library");
                        continue;
                    }

                    var routedPlatform = TryResolveCrossPlatformLibraryTarget(hashes, platform, ref libraryPlatformsBySlug);
                    if (routedPlatform != null)
                    {
                        var routedHashes = GetExistingHashesForPlatform(routedPlatform.Id, platformHashesCache);
                        if (HasAnyMatchingHash(hashes, routedHashes))
                        {
                            _logger.Debug("Skipping incoming cross-platform duplicate ROM '{0}'; hash already exists in {1}", fileName, routedPlatform.Title);
                            continue;
                        }

                        _logger.Info("Routing cross-platform ROM '{0}' to '{1}' based on verified DAT hash", fileName, routedPlatform.Title);
                        effectivePlatform = routedPlatform;
                        effectiveDestinationDir = routedPlatform.Path;
                        routedPlatformIds?.Add(routedPlatform.Id);
                    }

                    var effectiveHashes = GetExistingHashesForPlatform(effectivePlatform?.Id ?? 0, platformHashesCache);
                    AddHashesToSet(hashes, effectiveHashes);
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

        private HashSet<string> GetExistingHashesForPlatform(int seriesId, Dictionary<int, HashSet<string>> cache)
        {
            if (cache.TryGetValue(seriesId, out var existing))
            {
                return existing;
            }

            existing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (_mediaFileService != null && seriesId > 0)
            {
                var files = _mediaFileService.GetFilesBySeries(seriesId);
                if (files != null)
                {
                    foreach (var f in files)
                    {
                        if (!string.IsNullOrWhiteSpace(f?.ReleaseHash))
                        {
                            existing.Add(f.ReleaseHash.Trim());
                        }

                        if (!string.IsNullOrWhiteSpace(f?.ChdHash))
                        {
                            existing.Add(f.ChdHash.Trim());
                        }
                    }
                }
            }

            cache[seriesId] = existing;
            return existing;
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

        private bool IsVerifiedInDatCache(Dictionary<string, string> hashes, Platform platform)
        {
            if (!HasAnyComputedHash(hashes))
            {
                return false;
            }

            if (_datCacheService == null)
            {
                return true;
            }

            hashes.TryGetValue("CRC32", out var crc32);
            hashes.TryGetValue("SHA-1", out var sha1);
            hashes.TryGetValue("MD5", out var md5);
            hashes.TryGetValue("SHA-256", out var sha256);
            hashes.TryGetValue("CHD-SHA1", out var chdSha1);

            var match = !string.IsNullOrWhiteSpace(chdSha1)
                ? _datCacheService.FindPlatformByChdSha1(chdSha1, platform?.TitleSlug)
                : _datCacheService.FindPlatformByHash(crc32, sha1, md5, sha256, platform?.TitleSlug);

            return match?.DatEntry != null;
        }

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

        private static void AddHashesToSet(Dictionary<string, string> hashes, HashSet<string> targetHashes)
        {
            if (hashes == null || targetHashes == null)
            {
                return;
            }

            foreach (var key in CryptographicHashKeys)
            {
                if (hashes.TryGetValue(key, out var val) && !string.IsNullOrWhiteSpace(val))
                {
                    targetHashes.Add(val.Trim());
                }
            }
        }

        private static bool HasAnyMatchingHash(Dictionary<string, string> hashes, HashSet<string> existingHashes)
        {
            if (hashes == null || hashes.Count == 0 || existingHashes == null || existingHashes.Count == 0)
            {
                return false;
            }

            foreach (var key in CryptographicHashKeys)
            {
                if (hashes.TryGetValue(key, out var val) &&
                    !string.IsNullOrWhiteSpace(val) &&
                    existingHashes.Contains(val.Trim()))
                {
                    return true;
                }
            }

            return false;
        }

        private Platform TryResolveCrossPlatformLibraryTarget(
            Dictionary<string, string> hashes,
            Platform currentPlatform,
            ref Dictionary<string, Platform> libraryPlatformsBySlug)
        {
            if (_datCacheService == null || hashes == null || hashes.Count == 0)
            {
                return null;
            }

            hashes.TryGetValue("CRC32", out var crc32);
            hashes.TryGetValue("MD5", out var md5);
            hashes.TryGetValue("SHA-1", out var sha1);
            hashes.TryGetValue("SHA-256", out var sha256);
            hashes.TryGetValue("CHD-SHA1", out var chdSha1);

            var currentSlug = currentPlatform != null
                ? PlatformCompatibilityValidator.NormalizePlatformSlug(currentPlatform.TitleSlug, currentPlatform.Title)
                : null;

            if (!string.IsNullOrWhiteSpace(currentSlug))
            {
                var currentMatch = _datCacheService.FindBestMatch(crc32, md5, sha1, sha256, currentSlug, currentPlatform.Title);
                if (currentMatch != null)
                {
                    return null;
                }
            }

            var matched = _datCacheService.FindPlatformByHash(crc32, sha1, md5, sha256) ??
                          (!string.IsNullOrWhiteSpace(chdSha1) ? _datCacheService.FindPlatformByChdSha1(chdSha1) : null);
            if (matched == null)
            {
                return null;
            }

            var matchedSlug = PlatformCompatibilityValidator.NormalizePlatformSlug(
                matched.PlatformSlug ?? matched.DatFile?.Name,
                matched.DatFile?.Name);
            if (string.IsNullOrWhiteSpace(matchedSlug) ||
                string.Equals(matchedSlug, currentSlug, StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            if (libraryPlatformsBySlug == null)
            {
                libraryPlatformsBySlug = new Dictionary<string, Platform>(StringComparer.OrdinalIgnoreCase);
                var allPlatforms = _seriesService?.GetAllSeries();
                if (allPlatforms != null)
                {
                    foreach (var p in allPlatforms)
                    {
                        var slug = PlatformCompatibilityValidator.NormalizePlatformSlug(p.TitleSlug, p.Title);
                        if (!string.IsNullOrWhiteSpace(slug))
                        {
                            libraryPlatformsBySlug.TryAdd(slug, p);
                        }
                    }
                }
            }

            if (libraryPlatformsBySlug.TryGetValue(matchedSlug, out var targetPlatform) &&
                targetPlatform != null &&
                (currentPlatform == null || targetPlatform.Id != currentPlatform.Id) &&
                !string.IsNullOrWhiteSpace(targetPlatform.Path))
            {
                return targetPlatform;
            }

            return null;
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

        private static string ResolveCanonicalRegionFolderName(int seasonNumber, string seasonTitle)
        {
            if (seasonNumber >= 0 && (seasonNumber <= 10 || seasonNumber == 99))
            {
                return GameCatalogProxy.GetRegionFolderName(seasonNumber);
            }

            if (!string.IsNullOrWhiteSpace(seasonTitle))
            {
                return seasonTitle;
            }

            return "US";
        }

        private void MigrateLegacyRegionFolders(string platformPath)
        {
            if (string.IsNullOrWhiteSpace(platformPath) || !_diskProvider.FolderExists(platformPath))
            {
                return;
            }

            foreach (var pair in RegionHelper.LegacyRegionFolderMappings)
            {
                var legacyPath = Path.Combine(platformPath, pair.Key);
                if (!_diskProvider.FolderExists(legacyPath))
                {
                    continue;
                }

                var targetPath = Path.Combine(platformPath, pair.Value);
                try
                {
                    if (_diskProvider.FolderEmpty(legacyPath))
                    {
                        _diskProvider.DeleteFolder(legacyPath, true);
                    }
                    else if (!_diskProvider.FolderExists(targetPath))
                    {
                        _diskProvider.MoveFolder(legacyPath, targetPath);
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
                    }
                }
                catch (Exception ex)
                {
                    _logger.Debug(ex, "Unable to migrate legacy region folder {0} to {1}", legacyPath, targetPath);
                }
            }
        }

        private Platform AddSkyhookData(Platform newSeries)
        {
            Tuple<Platform, List<Game>> tuple;

            try
            {
                tuple = _seriesInfo.GetSeriesInfo(newSeries.CatalogId, newSeries.Language, newSeries.SeasonType);
            }
            catch (SeriesNotFoundException)
            {
                _logger.Error("Platform {0} with ID {1} was not found in the metadata catalog. Path: {2}", newSeries, newSeries.CatalogId, newSeries.Path);

                throw new ValidationException(new List<ValidationFailure>
                                              {
                                                  new ValidationFailure("TvdbId", $"A platform or game with this ID was not found. Path: {newSeries.Path}", newSeries.CatalogId)
                                              });
            }

            var series = tuple.Item1;

            // If seasons were passed in on the new series use them, otherwise use the seasons from catalog
            newSeries.Seasons = newSeries.Seasons != null && newSeries.Seasons.Any() ? newSeries.Seasons : series.Seasons;

            series.ApplyChanges(newSeries);

            return series;
        }

        private void AssignLibraryDestination(Platform platform, string rootSourcePath, string fallbackFolderName)
        {
            var targetRoot = ResolveTargetLibraryRootFolder(platform, rootSourcePath);
            if (string.IsNullOrWhiteSpace(targetRoot))
            {
                return;
            }

            var folderName = _fileNameBuilder?.GetSeriesFolder(platform);
            if (string.IsNullOrWhiteSpace(folderName))
            {
                folderName = fallbackFolderName;
            }

            platform.RootFolderPath = targetRoot;
            if (!string.IsNullOrWhiteSpace(folderName))
            {
                platform.Path = Path.Combine(targetRoot, folderName);
            }
        }

        private Platform SetPropertiesAndValidate(Platform newSeries, string incomingSourcePath = null)
        {
            if (string.IsNullOrWhiteSpace(newSeries.Path))
            {
                if (string.IsNullOrWhiteSpace(newSeries.RootFolderPath))
                {
                    var targetRoot = ResolveTargetLibraryRootFolder(newSeries, incomingSourcePath);
                    if (!string.IsNullOrWhiteSpace(targetRoot))
                    {
                        newSeries.RootFolderPath = targetRoot;
                    }
                }

                var folderName = _fileNameBuilder.GetSeriesFolder(newSeries);
                if (string.IsNullOrWhiteSpace(folderName))
                {
                    folderName = newSeries.Title;
                }

                folderName = folderName?.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar);
                newSeries.Path = Path.Combine(newSeries.RootFolderPath, folderName);
            }
            else if (newSeries.Path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) ||
                     newSeries.Path.EndsWith(".7z", StringComparison.OrdinalIgnoreCase) ||
                     !string.IsNullOrWhiteSpace(ResolveCandidateArchive(incomingSourcePath ?? newSeries.Path)))
            {
                AssignLibraryDestination(newSeries, incomingSourcePath ?? newSeries.Path, Path.GetFileNameWithoutExtension(newSeries.Path));
            }
            else if (_diskProvider != null &&
                     !string.IsNullOrWhiteSpace(incomingSourcePath) &&
                     _diskProvider.FolderExists(incomingSourcePath))
            {
                if (newSeries.AddOptions?.ImportMode?.Equals("leave", StringComparison.OrdinalIgnoreCase) == true)
                {
                    newSeries.Path = incomingSourcePath;
                    var parentDir = Path.GetDirectoryName(incomingSourcePath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
                    if (!string.IsNullOrWhiteSpace(parentDir))
                    {
                        newSeries.RootFolderPath = parentDir;
                    }
                }
                else
                {
                    AssignLibraryDestination(newSeries, incomingSourcePath, newSeries.Title);
                }
            }

            newSeries.RegionFolder = true;
            if (string.IsNullOrWhiteSpace(newSeries.PreferredArchiveFormat))
            {
                newSeries.PreferredArchiveFormat = "auto";
            }

            newSeries.CleanTitle = newSeries.Title.CleanSeriesTitle();
            newSeries.SortTitle = SeriesTitleNormalizer.Normalize(newSeries.Title, newSeries.CatalogId);
            newSeries.Added = DateTime.UtcNow;

            if (newSeries.QualityProfileId <= 0)
            {
                newSeries.QualityProfileId = 1;
            }

            if (newSeries.AddOptions != null)
            {
                if (newSeries.AddOptions.Monitor == MonitorTypes.None)
                {
                    newSeries.Monitored = false;

                    if (newSeries.Seasons != null)
                    {
                        foreach (var season in newSeries.Seasons)
                        {
                            season.Monitored = false;
                        }
                    }
                }
                else if (newSeries.AddOptions.Monitor != MonitorTypes.Unknown &&
                         newSeries.AddOptions.Monitor != MonitorTypes.Skip)
                {
                    newSeries.Monitored = true;
                }
            }

            var validationResult = _addSeriesValidator.Validate(newSeries);

            if (!validationResult.IsValid)
            {
                throw new ValidationException(validationResult.Errors);
            }

            return newSeries;
        }

        private string ResolveTargetLibraryRootFolder(Platform newSeries, string incomingSourcePath)
        {
            if (!string.IsNullOrWhiteSpace(newSeries?.RootFolderPath))
            {
                return newSeries.RootFolderPath;
            }

            if (newSeries?.AddOptions?.ImportMode?.Equals("leave", StringComparison.OrdinalIgnoreCase) == true &&
                !string.IsNullOrWhiteSpace(incomingSourcePath))
            {
                var trimmed = incomingSourcePath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                return Path.GetDirectoryName(trimmed);
            }

            if (_rootFolderService != null)
            {
                var rootFolders = _rootFolderService.All();
                if (rootFolders != null && rootFolders.Any())
                {
                    var sourceParent = !string.IsNullOrWhiteSpace(incomingSourcePath)
                        ? Path.GetDirectoryName(incomingSourcePath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar))
                        : null;

                    var primaryRoot = rootFolders.FirstOrDefault(r =>
                        !string.IsNullOrWhiteSpace(r.Path) &&
                        (string.IsNullOrWhiteSpace(sourceParent) || !r.Path.PathEquals(sourceParent)));

                    if (primaryRoot == null)
                    {
                        primaryRoot = rootFolders.FirstOrDefault(r => !string.IsNullOrWhiteSpace(r.Path));
                    }

                    if (primaryRoot != null)
                    {
                        return primaryRoot.Path;
                    }
                }
            }

            if (_diskProvider != null && _seriesService != null)
            {
                var existingPlatforms = _seriesService.GetAllSeries();
                if (existingPlatforms != null)
                {
                    foreach (var existing in existingPlatforms)
                    {
                        var candidateRoot = !string.IsNullOrWhiteSpace(existing.RootFolderPath)
                            ? existing.RootFolderPath
                            : (!string.IsNullOrWhiteSpace(existing.Path) ? Path.GetDirectoryName(existing.Path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)) : null);

                        if (!string.IsNullOrWhiteSpace(candidateRoot) && _diskProvider.FolderExists(candidateRoot))
                        {
                            return candidateRoot;
                        }
                    }
                }
            }

            if (!string.IsNullOrWhiteSpace(incomingSourcePath))
            {
                var trimmed = incomingSourcePath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                return Path.GetDirectoryName(trimmed);
            }

            return null;
        }
    }
}
