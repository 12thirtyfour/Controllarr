using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Controllarr.Common.Extensions;
using Controllarr.Common.Instrumentation.Extensions;
using Controllarr.Core.Datastore;
using Controllarr.Core.Download;
using Controllarr.Core.Download.TrackedDownloads;
using Controllarr.Core.Lifecycle;
using Controllarr.Core.MediaFiles.Patching;
using Controllarr.Core.Messaging.Commands;
using Controllarr.Core.Messaging.Events;
using Controllarr.Core.MetadataSource.Game;
using Controllarr.Core.Platforms;
using Controllarr.Core.ProgressMessaging;
using Controllarr.Core.Queue;
using NLog;

namespace Controllarr.Core.IndexerSearch
{
    public class GameSearchService : IExecute<GameSearchCommand>,
                                        IExecute<MissingGameSearchCommand>,
                                        IHandle<ApplicationShutdownRequested>
    {
        private readonly ISearchForReleases _releaseSearchService;
        private readonly IProcessDownloadDecisions _processDownloadDecisions;
        private readonly IGameService _episodeService;
        private readonly IQueueService _queueService;
        private readonly IPlatformService _seriesService;
        private readonly IRomHackAutomationService _romHackAutomationService;
        private readonly Logger _logger;
        private volatile bool _shutdownRequested;

        public GameSearchService(ISearchForReleases releaseSearchService,
                                    IProcessDownloadDecisions processDownloadDecisions,
                                    IGameService episodeService,
                                    IQueueService queueService,
                                    Logger logger,
                                    IPlatformService seriesService = null,
                                    IRomHackAutomationService romHackAutomationService = null)
        {
            _releaseSearchService = releaseSearchService;
            _processDownloadDecisions = processDownloadDecisions;
            _episodeService = episodeService;
            _queueService = queueService;
            _seriesService = seriesService;
            _romHackAutomationService = romHackAutomationService;
            _logger = logger;
        }

        internal static int GetSearchRegionPriority(int regionNumber)
        {
            if (regionNumber >= GameCatalogProxy.RegionUsa && regionNumber <= GameCatalogProxy.RegionOtherRegions)
            {
                return 0;
            }

            if (regionNumber == GameCatalogProxy.RegionTranslations)
            {
                return 1;
            }

            if (regionNumber == GameCatalogProxy.RegionUnlicensed ||
                regionNumber == GameCatalogProxy.RegionAftermarketAndHomebrew)
            {
                return 2;
            }

            return 3;
        }

        private static string NormalizeBulkSearchTitleKey(string title)
        {
            return Regex.Replace(title, @"[^\p{L}\p{N}]+", " ").Trim();
        }

        private async Task SearchForBulkEpisodes(List<Game> episodes, bool monitoredOnly, bool userInvokedSearch, Platform targetSeries = null, CancellationToken cancellationToken = default)
        {
            if (cancellationToken == default)
            {
                cancellationToken = ProgressMessageContext.CancellationToken;
            }

            var missingEpisodes = episodes.Where(e => !e.HasFile).ToList();
            if (missingEpisodes.Count == 0)
            {
                _logger.ProgressInfo("All {0} requested games are already imported on disk; skipping search.", episodes.Count);
                return;
            }

            _logger.ProgressInfo("Performing search for {0} games", missingEpisodes.Count);
            var downloadedCount = 0;
            var searchedTitleKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var grabDeduper = new BulkGrabDeduper();
            var seriesCache = new Dictionary<int, Platform>();
            if (targetSeries != null)
            {
                seriesCache[targetSeries.Id] = targetSeries;
            }

            var orderedEpisodes = missingEpisodes
                .OrderBy(e => GetSearchRegionPriority(e.RegionNumber))
                .ThenBy(e => e.LastSearchTime ?? DateTime.MinValue)
                .ThenBy(e => e.RegionNumber);

            foreach (var episode in orderedEpisodes)
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (_shutdownRequested)
                {
                    _logger.Info("Stopping bulk game search due to application shutdown.");
                    break;
                }

                try
                {
                    if (!seriesCache.TryGetValue(episode.PlatformId, out var series))
                    {
                        series = _seriesService?.GetSeries(episode.PlatformId);
                        seriesCache[episode.PlatformId] = series;
                    }

                    if (TryAcquireRomHackPatch(episode, series))
                    {
                        downloadedCount++;
                        continue;
                    }

                    if (!string.IsNullOrWhiteSpace(episode.Title))
                    {
                        var titleKey = $"{episode.PlatformId}|{episode.RegionNumber}|{NormalizeBulkSearchTitleKey(episode.Title)}";
                        if (!searchedTitleKeys.Add(titleKey))
                        {
                            _logger.Debug("Skipping duplicate bulk indexer search for '{0}' (Platform {1}, Region {2}); identical title already searched in this batch.", episode.Title, episode.PlatformId, episode.RegionNumber);
                            continue;
                        }
                    }

                    var decisions = grabDeduper.FilterDuplicates(
                        await _releaseSearchService.EpisodeSearch(episode, userInvokedSearch, false, series));
                    var processed = await _processDownloadDecisions.ProcessDecisions(decisions);
                    grabDeduper.RecordGrabbed(processed.Grabbed);

                    downloadedCount += processed.Grabbed.Count;
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    if (_shutdownRequested || SearchShutdownHelper.IsContainerDisposedException(ex))
                    {
                        _logger.Info("Stopping bulk game search because the application container is shutting down.");
                        break;
                    }

                    _logger.Error(ex, "Unable to search for game: [{0}]", episode);
                }
            }

            _logger.ProgressInfo("Completed search for {0} games. {1} releases downloaded.", missingEpisodes.Count, downloadedCount);
        }

        private bool IsMonitored(bool episodeMonitored, bool seriesMonitored)
        {
            return episodeMonitored && seriesMonitored;
        }

        public void Execute(GameSearchCommand message)
        {
            if (message?.GameIds == null || message.GameIds.Count == 0)
            {
                return;
            }

            var cancellationToken = ProgressMessageContext.CancellationToken;
            var episodesById = _episodeService.GetEpisodes(message.GameIds)?
                .Where(e => e != null)
                .ToDictionary(e => e.Id) ?? new Dictionary<int, Game>();

            foreach (var gameId in message.GameIds)
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (_shutdownRequested)
                {
                    _logger.Info("Stopping game search due to application shutdown.");
                    break;
                }

                if (!episodesById.TryGetValue(gameId, out var episode))
                {
                    _logger.Info("Skipping game search for ID {0} because it no longer exists in the library.", gameId);
                    continue;
                }

                try
                {
                    if (episode.HasFile)
                    {
                        _logger.ProgressInfo("Skipping search for '{0}' because it is already imported on disk.", episode.Title);
                        continue;
                    }

                    if (TryAcquireRomHackPatch(episode))
                    {
                        _logger.ProgressInfo("Game search completed via patch-first ROM hack acquisition.");
                        continue;
                    }

                    var decisions = _releaseSearchService.EpisodeSearch(gameId, message.Trigger == CommandTrigger.Manual, false).GetAwaiter().GetResult();
                    var processed = _processDownloadDecisions.ProcessDecisions(decisions).GetAwaiter().GetResult();

                    _logger.ProgressInfo("Game search completed. {0} releases downloaded.", processed.Grabbed.Count);
                }
                catch (ModelNotFoundException)
                {
                    _logger.Info("Skipping game search for ID {0} because it no longer exists in the library.", gameId);
                }
                catch (Exception ex) when (_shutdownRequested || SearchShutdownHelper.IsContainerDisposedException(ex))
                {
                    _logger.Info("Stopping game search because the application container is shutting down.");
                    break;
                }
            }
        }

        private bool TryAcquireRomHackPatch(Game episode, Platform series = null)
        {
            if (_romHackAutomationService == null ||
                _seriesService == null ||
                episode == null ||
                (episode.RegionNumber != GameCatalogProxy.RegionRomHacks &&
                 episode.RegionNumber != GameCatalogProxy.RegionTranslations))
            {
                return false;
            }

            series ??= _seriesService.GetSeries(episode.PlatformId);
            if (series == null)
            {
                return false;
            }

            var patchOutcome = _romHackAutomationService.TryAcquirePatchForGame(series, episode);
            if (patchOutcome != null && patchOutcome.Success)
            {
                if (!string.IsNullOrWhiteSpace(patchOutcome.PatchSource) || !string.IsNullOrWhiteSpace(patchOutcome.PatchDownloadUrl))
                {
                    _logger.ProgressInfo(
                        "Acquired and applied {0} patch for '{1}' from {2} ({3}): {4}",
                        patchOutcome.PatchFormat ?? "ROM",
                        episode.Title,
                        patchOutcome.PatchSource ?? "Community Patch",
                        patchOutcome.PatchDownloadUrl ?? string.Empty,
                        patchOutcome.Message);
                }
                else
                {
                    _logger.ProgressInfo("Acquired and applied {0} patch for '{1}': {2}", patchOutcome.PatchFormat ?? "ROM", episode.Title, patchOutcome.Message);
                }

                return true;
            }

            return false;
        }

        public void Execute(MissingGameSearchCommand message)
        {
            var cancellationToken = ProgressMessageContext.CancellationToken;
            cancellationToken.ThrowIfCancellationRequested();

            var userInvokedSearch = message.Trigger == CommandTrigger.Manual;

            var targetSeries = message.PlatformId.HasValue ? _seriesService?.GetSeries(message.PlatformId.Value) : null;
            var isDiscBasedPlatform = targetSeries != null && Games.PlatformCatalogService.IsDiscBasedPlatform(targetSeries.TitleSlug, targetSeries.Title);

            if (message.SearchCollectionFirst &&
                message.PlatformId.HasValue &&
                !isDiscBasedPlatform &&
                CollectionSearchHelper.TryGrabCollection(_releaseSearchService, _processDownloadDecisions, _logger, message.PlatformId.Value, userInvokedSearch))
            {
                return;
            }

            var monitored = message.Monitored;
            List<Game> episodes;

            if (message.PlatformId.HasValue)
            {
                var hasSeasons = targetSeries?.Seasons != null && targetSeries.Seasons.Any();
                var monitoredSeasons = hasSeasons
                    ? targetSeries.Seasons.Where(s => s.Monitored).Select(s => s.RegionNumber).ToHashSet()
                    : null;

                episodes = _episodeService.GetEpisodeBySeries(message.PlatformId.Value)
                                          .Where(e =>
                                          {
                                              var isGameMonitored = e.Monitored &&
                                                                    (!hasSeasons || monitoredSeasons.Contains(e.RegionNumber));
                                              return isGameMonitored == monitored &&
                                                     !e.HasFile &&
                                                     (!e.ReleaseDateUtc.HasValue || e.ReleaseDateUtc.Value.Before(DateTime.UtcNow));
                                          })
                                          .ToList();
            }
            else
            {
                var pagingSpec = new PagingSpec<Game>
                                 {
                                     Page = 1,
                                     PageSize = 1000000,
                                     SortDirection = SortDirection.Ascending,
                                     SortKey = "Id"
                                 };

                if (monitored)
                {
                    pagingSpec.FilterExpressions.Add(v => v.Monitored == true && v.Platform.Monitored == true);
                }
                else
                {
                    pagingSpec.FilterExpressions.Add(v => v.Monitored == false || v.Platform.Monitored == false);
                }

                if (message.PlatformIds?.Any() == true)
                {
                    pagingSpec.FilterExpressions.Add(e => message.PlatformIds.Contains(e.PlatformId));
                }

                if (message.QualityProfileIds?.Any() == true)
                {
                    pagingSpec.FilterExpressions.Add(e => message.QualityProfileIds.Contains(e.Platform.QualityProfileId));
                }

                if (message.SeriesType?.Any() == true)
                {
                    pagingSpec.FilterExpressions.Add(e => message.SeriesType.Contains(e.Platform.SeriesType));
                }

                episodes = _episodeService.EpisodesWithoutFiles(pagingSpec, true, message.SeriesTags).Records.ToList();

                if (monitored)
                {
                    var seriesSeasonsCache = new Dictionary<int, HashSet<int>>();
                    episodes = episodes.Where(e =>
                    {
                        if (!seriesSeasonsCache.TryGetValue(e.PlatformId, out var monitoredSeasons))
                        {
                            var series = e.Platform?.Seasons != null && e.Platform.Seasons.Any()
                                ? e.Platform
                                : _seriesService?.GetSeries(e.PlatformId);

                            monitoredSeasons = series?.Seasons != null && series.Seasons.Any()
                                ? series.Seasons.Where(s => s.Monitored).Select(s => s.RegionNumber).ToHashSet()
                                : null;

                            seriesSeasonsCache[e.PlatformId] = monitoredSeasons;
                        }

                        return monitoredSeasons == null || monitoredSeasons.Contains(e.RegionNumber);
                    }).ToList();
                }
            }

            var queue = GetQueuedEpisodeIds();
            var queuedCollectionSeriesIds = GetQueuedCollectionSeriesIds();
            var missing = episodes.Where(e => !queue.Contains(e.Id) && !queuedCollectionSeriesIds.Contains(e.PlatformId)).ToList();

            cancellationToken.ThrowIfCancellationRequested();
            SearchForBulkEpisodes(missing, monitored, message.Trigger == CommandTrigger.Manual, targetSeries, cancellationToken).GetAwaiter().GetResult();
        }

        public void Handle(ApplicationShutdownRequested message)
        {
            _shutdownRequested = true;
        }

        private List<int> GetQueuedEpisodeIds()
        {
            return _queueService.GetQueue()
                .Where(q => q.Episodes != null && q.Episodes.Any())
                .SelectMany(q => q.Episodes.Select(e => e.Id))
                .ToList();
        }

        private HashSet<int> GetQueuedCollectionSeriesIds()
        {
            return _queueService.GetQueue()
                .Where(q =>
                    q.TrackedDownloadState != TrackedDownloadState.FailedPending &&
                    ((q.RemoteGame?.ParsedGameInfo?.FullSeason ?? false) ||
                     (q.RemoteGame?.ParsedRomInfo?.IsFullSetArchive ?? false) ||
                     (q.RemoteGame?.Release?.ParsedRomInfo?.IsFullSetArchive ?? false) ||
                     (q.Episodes?.Count ?? 0) > 50))
                .Select(q => q.RemoteGame?.Series?.Id ?? q.Series?.Id ?? 0)
                .Where(id => id > 0)
                .ToHashSet();
        }
    }
}
