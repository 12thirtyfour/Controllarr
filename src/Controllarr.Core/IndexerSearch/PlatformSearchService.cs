using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Controllarr.Common.Extensions;
using Controllarr.Common.Instrumentation.Extensions;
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
    public class PlatformSearchService : IExecute<PlatformSearchCommand>,
                                         IHandle<ApplicationShutdownRequested>
    {
        private static readonly HashSet<string> PackOnlyPlatformSlugs = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "loopy",
            "cassettevision",
            "sufamiturbo",
            "studio2",
            "gamemaster",
            "picno",
            "gp32",
            "scv",
            "gx4000",
            "pocketchallengev2",
            "ereader"
        };

        private readonly IPlatformService _seriesService;
        private readonly IGameService _episodeService;
        private readonly ISearchForReleases _releaseSearchService;
        private readonly IProcessDownloadDecisions _processDownloadDecisions;
        private readonly IRomHackAutomationService _romHackAutomationService;
        private readonly IQueueService _queueService;
        private readonly Logger _logger;
        private volatile bool _shutdownRequested;

        public PlatformSearchService(IPlatformService seriesService,
                                   IGameService episodeService,
                                   ISearchForReleases releaseSearchService,
                                   IProcessDownloadDecisions processDownloadDecisions,
                                   Logger logger,
                                   IRomHackAutomationService romHackAutomationService = null,
                                   IQueueService queueService = null)
        {
            _seriesService = seriesService;
            _episodeService = episodeService;
            _releaseSearchService = releaseSearchService;
            _processDownloadDecisions = processDownloadDecisions;
            _romHackAutomationService = romHackAutomationService;
            _queueService = queueService;
            _logger = logger;
        }

        public void Execute(PlatformSearchCommand message)
        {
            ExecuteAsync(message).GetAwaiter().GetResult();
        }

        private async Task ExecuteAsync(PlatformSearchCommand message)
        {
            var cancellationToken = ProgressMessageContext.CancellationToken;
            cancellationToken.ThrowIfCancellationRequested();

            var series = _seriesService.GetSeries(message.PlatformId);
            var downloadedCount = 0;
            var userInvokedSearch = message.Trigger == CommandTrigger.Manual;

            var queueItems = _queueService?.GetQueue() ?? new List<Queue.Queue>();
            var activeCollection = queueItems.FirstOrDefault(q =>
                q.TrackedDownloadState != TrackedDownloadState.FailedPending &&
                (q.RemoteGame?.Series?.Id ?? q.Series?.Id) == series.Id &&
                ((q.RemoteGame?.ParsedGameInfo?.FullSeason ?? false) ||
                 (q.RemoteGame?.ParsedRomInfo?.IsFullSetArchive ?? false) ||
                 (q.RemoteGame?.Release?.ParsedRomInfo?.IsFullSetArchive ?? false) ||
                 (q.Episodes?.Count ?? 0) > 50));

            if (activeCollection != null)
            {
                _logger.ProgressInfo("Skipping platform search for {0} because multi-game collection '{1}' is already queued or downloading.", series.Title, activeCollection.Title);
                return;
            }

            var queuedEpisodeIds = queueItems
                .Where(q => q.TrackedDownloadState != TrackedDownloadState.FailedPending && q.Episodes != null)
                .SelectMany(q => q.Episodes.Select(e => e.Id))
                .ToHashSet();

            var allEpisodes = _episodeService.GetEpisodeBySeries(series.Id);
            var hasSeasons = series.Seasons != null && series.Seasons.Any();
            var monitoredSeasons = hasSeasons
                ? series.Seasons.Where(s => s.Monitored).Select(s => s.RegionNumber).ToHashSet()
                : new HashSet<int>();

            var episodes = allEpisodes.Where(e =>
            {
                if (!e.Monitored || e.HasFile || queuedEpisodeIds.Contains(e.Id))
                {
                    return false;
                }

                if (hasSeasons && !monitoredSeasons.Contains(e.RegionNumber))
                {
                    return false;
                }

                if (e.ReleaseDateUtc.HasValue && e.ReleaseDateUtc.Value.After(DateTime.UtcNow))
                {
                    return false;
                }

                return true;
            })
            .OrderBy(e => e.RegionNumber)
            .ThenBy(e => e.GameNumber)
            .ToList();

            if (episodes.Count == 0)
            {
                _logger.ProgressInfo("No missing monitored games to search for {0}.", series.Title);
                return;
            }

            var hadZeroFilesOnDisk = allEpisodes.All(e => !e.HasFile);
            var triedCollectionSearch = false;

            if (message.SearchCollectionFirst &&
                (!Games.PlatformCatalogService.IsDiscBasedPlatform(series.TitleSlug, series.Title) ||
                 Games.PlatformCatalogService.IsSmallCdCollectionPlatform(series.TitleSlug, series.Title)))
            {
                var monitoredCount = allEpisodes.Count(e =>
                    e.Monitored &&
                    (!hasSeasons || monitoredSeasons.Contains(e.RegionNumber)));

                var meetsCollectionThreshold = episodes.Count >= 15 ||
                                               (monitoredCount > 0 && (double)episodes.Count / monitoredCount >= 0.25);

                if (meetsCollectionThreshold)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    triedCollectionSearch = true;
                    if (CollectionSearchHelper.TryGrabCollection(_releaseSearchService, _processDownloadDecisions, _logger, series.Id, userInvokedSearch))
                    {
                        return;
                    }
                }
                else
                {
                    _logger.Info("Skipping collection search for {0}: only {1}/{2} monitored games missing; searching individual ROMs instead.", series.Title, episodes.Count, monitoredCount);
                }
            }

            _logger.ProgressInfo("Searching for {0} monitored games on {1}...", episodes.Count, series.Title);

            var grabbedEpisodeIds = new HashSet<int>();
            var grabDeduper = new BulkGrabDeduper();

            foreach (var episode in episodes)
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (_shutdownRequested)
                {
                    _logger.Info("Stopping platform search for {0} due to application shutdown.", series.Title);
                    break;
                }

                if (grabbedEpisodeIds.Contains(episode.Id))
                {
                    continue;
                }

                try
                {
                    if (_romHackAutomationService != null &&
                        (episode.RegionNumber == GameCatalogProxy.RegionRomHacks ||
                         episode.RegionNumber == GameCatalogProxy.RegionTranslations))
                    {
                        var patchOutcome = _romHackAutomationService.TryAcquirePatchForGame(series, episode);
                        if (patchOutcome != null && patchOutcome.Success)
                        {
                            downloadedCount++;
                            grabbedEpisodeIds.Add(episode.Id);
                            continue;
                        }
                    }

                    var decisions = grabDeduper.FilterDuplicates(
                        await _releaseSearchService.EpisodeSearch(episode, userInvokedSearch, false, series));
                    var processDecisions = await _processDownloadDecisions.ProcessDecisions(decisions);
                    grabDeduper.RecordGrabbed(processDecisions.Grabbed);
                    downloadedCount += processDecisions.Grabbed.Count;

                    foreach (var grabbedDecision in processDecisions.Grabbed)
                    {
                        if (grabbedDecision?.RemoteGame?.Episodes == null)
                        {
                            continue;
                        }

                        foreach (var grabbedEpisode in grabbedDecision.RemoteGame.Episodes)
                        {
                            grabbedEpisodeIds.Add(grabbedEpisode.Id);
                        }
                    }
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    if (_shutdownRequested || SearchShutdownHelper.IsContainerDisposedException(ex))
                    {
                        _logger.Info("Stopping platform search for {0} because the application container is shutting down.", series.Title);
                        break;
                    }

                    _logger.Error(ex, "Unable to search for game: [{0}]", episode.Title);
                }
            }

            if (downloadedCount == 0 &&
                hadZeroFilesOnDisk &&
                !triedCollectionSearch &&
                !_shutdownRequested &&
                !cancellationToken.IsCancellationRequested &&
                series.Monitored &&
                PackOnlyPlatformSlugs.Contains(series.TitleSlug ?? string.Empty))
            {
                _logger.Info("No individual ROM hits for pack-only platform '{0}' ({1}) with 0 files on disk; falling back to Platform Collection Search.", series.Title, series.TitleSlug);
                if (CollectionSearchHelper.TryGrabCollection(_releaseSearchService, _processDownloadDecisions, _logger, series.Id, userInvokedSearch))
                {
                    downloadedCount++;
                }
            }

            _logger.ProgressInfo("Platform search completed. {0} reports downloaded.", downloadedCount);
        }

        public void Handle(ApplicationShutdownRequested message)
        {
            _shutdownRequested = true;
        }
    }
}
