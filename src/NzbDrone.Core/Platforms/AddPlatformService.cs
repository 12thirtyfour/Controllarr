using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FluentValidation;
using FluentValidation.Results;
using NLog;
using NzbDrone.Common.Disk;
using NzbDrone.Common.EnsureThat;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Bios;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.Dat;
using NzbDrone.Core.Exceptions;
using NzbDrone.Core.Games;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.MediaFiles.Disc;
using NzbDrone.Core.MediaFiles.GameImport;
using NzbDrone.Core.MediaFiles.Intake;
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
        private readonly IRomIntakePipeline _romIntakePipeline;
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
                                IDatCacheService datCacheService = null,
                                IBiosService biosService = null,
                                IDiscCompressionService discCompressionService = null,
                                IImportApprovedGames importApprovedGames = null,
                                IRomIntakePipeline romIntakePipeline = null)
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
            _logger = logger;
            _romIntakePipeline = romIntakePipeline ?? new RomIntakePipeline(
                diskProvider,
                seriesService,
                episodeService,
                mediaFileService,
                datCacheService,
                logger,
                importApprovedGames,
                biosService,
                discCompressionService,
                configService);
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
            _romIntakePipeline.ImportIncomingToPlatform(series, incomingSourcePath, routedPlatformIds);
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
                     !string.IsNullOrWhiteSpace(ArchiveIntakeExtractor.ResolveCandidateArchivePath(_diskProvider, incomingSourcePath ?? newSeries.Path)))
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
