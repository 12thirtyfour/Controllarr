using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Controllarr.Common.Extensions;
using Controllarr.Common.Instrumentation.Extensions;
using Controllarr.Core.Configuration;
using Controllarr.Core.Dat;
using Controllarr.Core.Exceptions;
using Controllarr.Core.MediaFiles;
using Controllarr.Core.MediaFiles.Events;
using Controllarr.Core.Messaging.Commands;
using Controllarr.Core.Messaging.Events;
using Controllarr.Core.MetadataSource;
using Controllarr.Core.MetadataSource.Game;
using Controllarr.Core.Platforms.Commands;
using Controllarr.Core.Platforms.Events;
using NLog;

namespace Controllarr.Core.Platforms
{
    public class RefreshPlatformService : IExecute<RefreshPlatformCommand>
    {
        private readonly IProvidePlatformInfo _seriesInfo;
        private readonly Controllarr.Core.MetadataSource.Game.IGameMetadataProxy _gameMetadataProxy;
        private readonly IPlatformService _seriesService;
        private readonly IPlatformTranslationService _seriesTranslationService;
        private readonly IRefreshGameService _refreshEpisodeService;
        private readonly IEventAggregator _eventAggregator;
        private readonly IDiskScanService _diskScanService;
        private readonly ICheckIfSeriesShouldBeRefreshed _checkIfSeriesShouldBeRefreshed;
        private readonly IConfigService _configService;
        private readonly ICommandResultReporter _commandResultReporter;
        private readonly Logger _logger;

        public RefreshPlatformService(IProvidePlatformInfo seriesInfo,
                                    Controllarr.Core.MetadataSource.Game.IGameMetadataProxy gameMetadataProxy,
                                    IPlatformService seriesService,
                                    IPlatformTranslationService seriesTranslationService,
                                    IRefreshGameService refreshEpisodeService,
                                    IEventAggregator eventAggregator,
                                    IDiskScanService diskScanService,
                                    ICheckIfSeriesShouldBeRefreshed checkIfSeriesShouldBeRefreshed,
                                    IConfigService configService,
                                    ICommandResultReporter commandResultReporter,
                                    Logger logger)
        {
            _seriesInfo = seriesInfo;
            _gameMetadataProxy = gameMetadataProxy;
            _seriesService = seriesService;
            _seriesTranslationService = seriesTranslationService;
            _refreshEpisodeService = refreshEpisodeService;
            _eventAggregator = eventAggregator;
            _diskScanService = diskScanService;
            _checkIfSeriesShouldBeRefreshed = checkIfSeriesShouldBeRefreshed;
            _configService = configService;
            _commandResultReporter = commandResultReporter;
            _logger = logger;
        }

        private Platform RefreshSeriesInfo(int platformId)
        {
            // Get the series before updating, that way any changes made to the series after the refresh started,
            // but before this series was refreshed won't be lost.
            var series = _seriesService.GetSeries(platformId);

            _logger.ProgressInfo("Updating {0}", series.Title);

            Platform seriesInfo;
            List<Game> episodes;

            try
            {
                var hasEncryptedCatalog = series.CatalogId == 1012 ||
                                          series.CatalogId == 1013 ||
                                          string.Equals(series.TitleSlug, "nds", StringComparison.OrdinalIgnoreCase) ||
                                          string.Equals(series.TitleSlug, "3ds", StringComparison.OrdinalIgnoreCase);
                var effectiveSeasonType = hasEncryptedCatalog
                    ? series.EncryptionPreference switch
                    {
                        Games.EncryptionPreference.Encrypted => "encrypted",
                        Games.EncryptionPreference.Both => "both",
                        _ => series.SeasonType
                    }
                    : series.SeasonType;
                (_seriesInfo as Controllarr.Core.MetadataSource.Game.IGameCatalogService)?.InvalidatePlatformCache(series.CatalogId);
                var tuple = _seriesInfo.GetSeriesInfo(series.CatalogId, series.Language, effectiveSeasonType);
                seriesInfo = tuple.Item1;
                episodes = tuple.Item2;
            }
            catch (SeriesNotFoundException)
            {
                if (series.Status != SeriesStatusType.Deleted)
                {
                    series.Status = SeriesStatusType.Deleted;
                    _seriesService.UpdateSeries(series, publishUpdatedEvent: false);
                    _logger.Debug("Platform marked as deleted in game database for {0}", series.Title);
                    _eventAggregator.PublishEvent(new PlatformUpdatedEvent(series));
                }

                throw;
            }

            if (series.CatalogId != seriesInfo.CatalogId)
            {
                _logger.Warn("Platform '{0}' (id {1}) was replaced with '{2}' (id {3}), because the original was a duplicate.", series.Title, series.CatalogId, seriesInfo.Title, seriesInfo.CatalogId);
                series.CatalogId = seriesInfo.CatalogId;
            }

            series.Title = seriesInfo.Title;
            series.Year = seriesInfo.Year;
            series.TitleSlug = seriesInfo.TitleSlug;
            series.Overview = seriesInfo.Overview;
            series.OriginalLanguage = seriesInfo.OriginalLanguage;
            series.Status = seriesInfo.Status;
            series.CleanTitle = seriesInfo.CleanTitle;
            series.SortTitle = seriesInfo.SortTitle;
            series.LastInfoSync = DateTime.UtcNow;
            series.Images = seriesInfo.Images;
            series.FirstReleased = seriesInfo.FirstReleased;
            series.LastReleased = seriesInfo.LastReleased;
            series.Ratings = seriesInfo.Ratings;
            series.Genres = seriesInfo.Genres;
            if (seriesInfo.Certification.IsNotNullOrWhiteSpace())
            {
                series.Certification = seriesInfo.Certification;
            }

            series.OriginalCountry = seriesInfo.OriginalCountry;
            series.OriginalTitle = seriesInfo.OriginalTitle;
            series.CleanOriginalTitle = seriesInfo.CleanOriginalTitle;
            series.SeasonTypes = seriesInfo.SeasonTypes;
            series.RegionFolder = true;
            if (string.IsNullOrWhiteSpace(series.PreferredArchiveFormat))
            {
                series.PreferredArchiveFormat = "auto";
            }

            try
            {
                series.Path = new DirectoryInfo(series.Path).FullName;
                series.Path = series.Path.GetActualCasing();
            }
            catch (Exception e)
            {
                _logger.Warn(e, "Couldn't update platform path for " + series.Path);
            }

            series.Seasons = UpdateSeasons(series, seriesInfo);

            _seriesService.UpdateSeries(series, publishUpdatedEvent: false);
            _seriesTranslationService.UpdateTranslations(series.Id, seriesInfo.Translations);
            _refreshEpisodeService.RefreshGameInfo(series, episodes);

            _logger.Debug("Finished platform refresh for {0}", series.Title);
            _eventAggregator.PublishEvent(new PlatformUpdatedEvent(series));

            return series;
        }

        private List<Region> UpdateSeasons(Platform series, Platform seriesInfo)
        {
            var seasons = seriesInfo.Seasons.DistinctBy(s => s.RegionNumber).ToList();

            foreach (var season in seasons)
            {
                season.Title = GameCatalogProxy.GetRegionDisplayName(season.RegionNumber);
                if (HiddenRegionsHelper.IsRegionHidden(_configService, season.RegionNumber))
                {
                    season.Monitored = false;
                    continue;
                }

                var existingSeason = series.Seasons?.FirstOrDefault(s => s.RegionNumber == season.RegionNumber);

                if (existingSeason == null)
                {
                    if (season.RegionNumber == GameCatalogProxy.RegionAftermarketAndHomebrew)
                    {
                        var legacyAftermarket = series.Seasons?.FirstOrDefault(s => s.RegionNumber == 10);
                        if (legacyAftermarket != null)
                        {
                            season.Monitored = legacyAftermarket.Monitored;
                            continue;
                        }
                    }

                    if (season.RegionNumber is GameCatalogProxy.RegionUnlicensed
                        or GameCatalogProxy.RegionAftermarketAndHomebrew
                        or GameCatalogProxy.RegionRomHacks
                        or GameCatalogProxy.RegionUtilities
                        or GameCatalogProxy.RegionBooksMagazinesAndSamplers
                        or GameCatalogProxy.RegionTranslations)
                    {
                        _logger.Debug("Ignoring non-retail region ({0}) for platform [{1}] {2} by default", season.RegionNumber, series.CatalogId, series.Title);
                        season.Monitored = false;
                        continue;
                    }

                    var monitorNewSeasons = series.MonitorNewItems == NewItemMonitorTypes.All;

                    _logger.Debug("New region ({0}) for platform: [{1}] {2}, setting monitored to {3}", season.RegionNumber, series.CatalogId, series.Title, monitorNewSeasons.ToString().ToLowerInvariant());
                    season.Monitored = monitorNewSeasons;
                }
                else
                {
                    season.Monitored = existingSeason.Monitored;
                }
            }

            return seasons;
        }

        private void RescanSeries(Platform series, bool isNew, CommandTrigger trigger)
        {
            var rescanAfterRefresh = _configService.RescanAfterRefresh;

            if (isNew)
            {
                _logger.Trace("Forcing rescan of {0}. Reason: New platform", series);
            }
            else if (rescanAfterRefresh == RescanAfterRefreshType.Never)
            {
                _logger.Trace("Skipping rescan of {0}. Reason: never rescan after refresh", series);
                _eventAggregator.PublishEvent(new PlatformScanSkippedEvent(series, SeriesScanSkippedReason.NeverRescanAfterRefresh));

                return;
            }
            else if (rescanAfterRefresh == RescanAfterRefreshType.AfterManual && trigger != CommandTrigger.Manual)
            {
                _logger.Trace("Skipping rescan of {0}. Reason: not after automatic scans", series);
                _eventAggregator.PublishEvent(new PlatformScanSkippedEvent(series, SeriesScanSkippedReason.RescanAfterManualRefreshOnly));

                return;
            }

            try
            {
                _diskScanService.Scan(series);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception e)
            {
                _logger.Error(e, "Couldn't rescan platform {0}", series);
            }
        }

        public void Execute(RefreshPlatformCommand message)
        {
            if (DatCatalogUpdateService.IsUpdating)
            {
                _logger.Info("Skipping library refresh and scan because DAT catalogs are currently updating. The library will update automatically once DAT updates complete.");
                return;
            }

            var trigger = message.Trigger;
            var isNew = message.IsNewSeries;
            _eventAggregator.PublishEvent(new PlatformRefreshStartingEvent(trigger == CommandTrigger.Manual));

            if (message.PlatformIds.Any())
            {
                foreach (var platformId in message.PlatformIds)
                {
                    Platform series = null;

                    try
                    {
                        series = _seriesService.GetSeries(platformId);
                        series = RefreshSeriesInfo(platformId);
                        if (_seriesService.IsSeriesDeletedWithFiles(platformId))
                        {
                            _logger.Debug("Platform {0} was deleted during refresh; skipping tag update and rescan.", series.Title);
                            continue;
                        }

                        RescanSeries(series, isNew, trigger);
                    }
                    catch (SeriesNotFoundException)
                    {
                        _logger.Error("Platform '{0}' (id {1}) was not found, it may have been removed from the game database.", series?.Title ?? platformId.ToString(), series?.CatalogId ?? platformId);

                        // Mark the result as indeterminate so it's not marked as a full success,
                        // but we can still process other series if needed.
                        _commandResultReporter.Report(CommandResult.Indeterminate);
                    }
                    catch (Exception e)
                    {
                        if (_seriesService.IsSeriesDeletedWithFiles(platformId))
                        {
                            _logger.Debug("Platform {0} was deleted during refresh; aborting rescan.", series?.Title ?? platformId.ToString());
                            continue;
                        }

                        _logger.Error(e, "Couldn't refresh info for {0}", series?.ToString() ?? platformId.ToString());
                        if (series != null)
                        {
                            RescanSeries(series, isNew, trigger);
                        }

                        // Mark the result as indeterminate so it's not marked as a full success,
                        // but we can still process other series if needed.
                        _commandResultReporter.Report(CommandResult.Indeterminate);
                    }
                }
            }
            else
            {
                var allSeries = _seriesService.GetAllSeries().OrderBy(c => c.SortTitle).ToList();

                foreach (var series in allSeries)
                {
                    ProgressMessaging.ProgressMessageContext.CancellationToken.ThrowIfCancellationRequested();

                    var seriesLocal = series;
                    if (trigger == CommandTrigger.Manual || _checkIfSeriesShouldBeRefreshed.ShouldRefresh(seriesLocal))
                    {
                        try
                        {
                            seriesLocal = RefreshSeriesInfo(seriesLocal.Id);
                        }
                        catch (SeriesNotFoundException)
                        {
                            _logger.Error("Platform '{0}' (id {1}) was not found, it may have been removed from the game database.", seriesLocal.Title, seriesLocal.CatalogId);
                            continue;
                        }
                        catch (Exception e)
                        {
                            _logger.Error(e, "Couldn't refresh info for {0}", seriesLocal);
                        }

                        RescanSeries(seriesLocal, false, trigger);
                    }
                    else
                    {
                        _logger.Info("Skipping refresh of platform: {0}", seriesLocal.Title);
                        RescanSeries(seriesLocal, false, trigger);
                    }
                }
            }

            _eventAggregator.PublishEvent(new PlatformRefreshCompleteEvent());
        }
    }
}
