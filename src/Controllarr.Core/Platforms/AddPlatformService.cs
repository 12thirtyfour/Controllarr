using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Controllarr.Common.Disk;
using Controllarr.Common.EnsureThat;
using Controllarr.Common.Extensions;
using Controllarr.Core.Configuration;
using Controllarr.Core.Exceptions;
using Controllarr.Core.Games;
using Controllarr.Core.MetadataSource;
using Controllarr.Core.MetadataSource.Game;
using Controllarr.Core.Organizer;
using Controllarr.Core.Parser;
using Controllarr.Core.RootFolders;
using FluentValidation;
using FluentValidation.Results;
using NLog;

namespace Controllarr.Core.Platforms
{
    public interface IAddPlatformService
    {
        Platform AddSeries(Platform newSeries);
        List<Platform> AddSeries(List<Platform> newSeries, bool ignoreErrors = false);
    }

    public class AddPlatformService : IAddPlatformService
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
        private readonly IConfigService _configService;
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
                                Logger logger,
                                IConfigService configService = null)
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
            _configService = configService;
            _logger = logger;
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
                _logger.Info("Platform {0} already exists in library (ID {1}); returning existing platform", existingPlatform.Title, existingPlatform.Id);
                return existingPlatform;
            }

            newSeries = AddCatalogMetadata(newSeries);
            newSeries = SetPropertiesAndValidate(newSeries);

            _logger.Info("Adding Platform {0} Path: [{1}]", newSeries, newSeries.Path);
            EnsurePlatformFoldersCreated(newSeries);
            return _seriesService.AddSeries(newSeries) ?? newSeries;
        }

        public List<Platform> AddSeries(List<Platform> newSeries, bool ignoreErrors = false)
        {
            var added = DateTime.UtcNow;
            var seriesToAdd = new List<Platform>();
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
                    if (_gameCatalogService != null &&
                        _gameCatalogService.TryGetGameEntry(s.CatalogId, out var gameEntry))
                    {
                        _gameCatalogService.RegisterGameSelection(gameEntry.CatalogId);
                        s.CatalogId = gameEntry.PlatformCatalogId;
                        s.Title = gameEntry.PlatformName;
                        s.TitleSlug = gameEntry.PlatformSlug;
                        s.Path = null;
                        s.Seasons = null;
                    }

                    var existing = FindExistingPlatform(s);

                    if (existing != null)
                    {
                        _logger.Info("Platform ID {0} was already present: Platform {1} exists in database as {2} (ID {3}); returning existing platform", s.CatalogId, s.Title, existing.Title, existing.Id);
                        if (!existingSeriesToReturn.Any(e => e.Id == existing.Id))
                        {
                            existingSeriesToReturn.Add(existing);
                        }

                        continue;
                    }

                    var series = AddCatalogMetadata(s);
                    series = SetPropertiesAndValidate(series);
                    series.Added = added;

                    var queuedSeries = seriesToAdd.FirstOrDefault(f =>
                        f.CatalogId == series.CatalogId ||
                        string.Equals(f.Title, series.Title, StringComparison.OrdinalIgnoreCase) ||
                        (!string.IsNullOrWhiteSpace(f.TitleSlug) && string.Equals(f.TitleSlug, series.TitleSlug, StringComparison.OrdinalIgnoreCase)) ||
                        (!string.IsNullOrWhiteSpace(f.Path) && string.Equals(f.Path, series.Path, StringComparison.OrdinalIgnoreCase)));

                    if (queuedSeries != null)
                    {
                        _logger.Trace("Platform ID {0} ({1}) was already queued for addition; skipping duplicate entry", s.CatalogId, s.Title);
                        continue;
                    }

                    seriesToAdd.Add(series);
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

            var addedSeries = SaveAddedSeries(seriesToAdd);
            addedSeries.AddRange(existingSeriesToReturn);

            return addedSeries;
        }

        private List<Platform> SaveAddedSeries(List<Platform> seriesToAdd)
        {
            if (seriesToAdd.Empty())
            {
                return new List<Platform>();
            }

            foreach (var series in seriesToAdd)
            {
                EnsurePlatformFoldersCreated(series);
            }

            return _seriesService.AddSeries(seriesToAdd) ?? new List<Platform>();
        }

        private Platform FindExistingPlatform(Platform candidate)
        {
            var existing = _seriesService.FindByCatalogId(candidate.CatalogId);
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

        private Platform AddGameOrParentPlatform(Platform newSeries, GameCatalogEntry gameEntry)
        {
            _gameCatalogService.RegisterGameSelection(gameEntry.CatalogId);

            var existingPlatform = _seriesService.FindByCatalogId(gameEntry.PlatformCatalogId) ??
                                   _seriesService.FindByTitle(gameEntry.PlatformName);

            if (existingPlatform != null)
            {
                _logger.Info("Platform {0} already exists; monitoring game {1} under {2}", existingPlatform.Title, gameEntry.Title, gameEntry.RegionName);

                var existingEpisodes = _episodeService?.GetEpisodeBySeries(existingPlatform.Id) ?? new List<Game>();
                var matchingEpisode = existingEpisodes.FirstOrDefault(e =>
                    e.CatalogId == gameEntry.CatalogId ||
                    string.Equals(e.Title, gameEntry.Title, StringComparison.OrdinalIgnoreCase));

                var isRegionHidden = HiddenRegionsHelper.IsRegionHidden(_configService, gameEntry.RegionNumber);

                if (matchingEpisode != null)
                {
                    if (!isRegionHidden && !matchingEpisode.Monitored)
                    {
                        _episodeService.SetEpisodeMonitored(matchingEpisode.Id, true);
                    }
                    else if (isRegionHidden && matchingEpisode.Monitored)
                    {
                        _episodeService.SetEpisodeMonitored(matchingEpisode.Id, false);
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
                    var newEpisode = _gameCatalogService.CreateEpisodeForGame(gameEntry, existingPlatform.Id, !isRegionHidden);
                    _episodeService.InsertMany(new List<Game> { newEpisode });
                }

                var regionSeason = existingPlatform.Seasons?.FirstOrDefault(s => s.RegionNumber == gameEntry.RegionNumber);
                if (regionSeason != null)
                {
                    if (isRegionHidden)
                    {
                        regionSeason.Monitored = false;
                    }
                    else if (!regionSeason.Monitored)
                    {
                        regionSeason.Monitored = true;
                    }
                }

                if (!isRegionHidden && !existingPlatform.Monitored)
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

            newSeries = AddCatalogMetadata(newSeries);
            newSeries = SetPropertiesAndValidate(newSeries);

            _logger.Info("Auto-provisioning Platform {0} for Game {1} at Path: [{2}]", newSeries.Title, gameEntry.Title, newSeries.Path);
            EnsurePlatformFoldersCreated(newSeries);
            _seriesService.AddSeries(newSeries);

            return newSeries;
        }

        private void EnsurePlatformFoldersCreated(Platform series)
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

                if (!HiddenRegionsHelper.IsBiosHidden(_configService))
                {
                    var biosPath = Path.Combine(series.Path, "BIOS");
                    if (!_diskProvider.FolderExists(biosPath))
                    {
                        _diskProvider.CreateFolder(biosPath);
                    }
                }

                if (series.RegionFolder && series.Seasons != null)
                {
                    MigrateLegacyRegionFolders(series.Path);

                    foreach (var season in series.Seasons.Where(s => s.Monitored))
                    {
                        var regionFolder = _fileNameBuilder?.GetRegionFolder(series, season.RegionNumber);
                        if (string.IsNullOrWhiteSpace(regionFolder))
                        {
                            regionFolder = ResolveCanonicalRegionFolderName(season.RegionNumber, season.Title);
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
            }
            catch (Exception ex)
            {
                _logger.Warn(ex, "Unable to automatically create platform folder structure for {0} at {1}", series.Title, series.Path);
            }
        }

        private static string ResolveCanonicalRegionFolderName(int regionNumber, string seasonTitle)
        {
            if (regionNumber >= 0 && (regionNumber <= 10 || regionNumber == 99))
            {
                return GameCatalogProxy.GetRegionFolderName(regionNumber);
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

        private Platform AddCatalogMetadata(Platform newSeries)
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
                                                  new ValidationFailure("CatalogId", $"A platform or game with this ID was not found. Path: {newSeries.Path}", newSeries.CatalogId)
                                              });
            }

            var series = tuple.Item1;

            // If seasons were passed in on the new series use them, otherwise use the seasons from catalog
            newSeries.Seasons = newSeries.Seasons != null && newSeries.Seasons.Any() ? newSeries.Seasons : series.Seasons;

            series.ApplyChanges(newSeries);

            return series;
        }

        private Platform SetPropertiesAndValidate(Platform newSeries)
        {
            if (string.IsNullOrWhiteSpace(newSeries.Path))
            {
                if (string.IsNullOrWhiteSpace(newSeries.RootFolderPath))
                {
                    var targetRoot = ResolveDefaultRootFolder();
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

            if (newSeries.Seasons != null)
            {
                foreach (var season in newSeries.Seasons)
                {
                    if (HiddenRegionsHelper.IsRegionHidden(_configService, season.RegionNumber))
                    {
                        season.Monitored = false;
                    }
                }
            }

            var validationResult = _addSeriesValidator.Validate(newSeries);

            if (!validationResult.IsValid)
            {
                throw new ValidationException(validationResult.Errors);
            }

            return newSeries;
        }

        private string ResolveDefaultRootFolder()
        {
            if (_rootFolderService != null)
            {
                var rootFolders = _rootFolderService.All();
                var primaryRoot = rootFolders?.FirstOrDefault(r => !string.IsNullOrWhiteSpace(r.Path));
                if (primaryRoot != null)
                {
                    return primaryRoot.Path;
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

            return null;
        }
    }
}
