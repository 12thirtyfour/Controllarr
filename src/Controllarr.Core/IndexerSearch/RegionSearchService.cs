using System;
using System.Linq;
using Controllarr.Common.Extensions;
using Controllarr.Common.Instrumentation.Extensions;
using Controllarr.Core.Download;
using Controllarr.Core.Lifecycle;
using Controllarr.Core.MediaFiles.Patching;
using Controllarr.Core.Messaging.Commands;
using Controllarr.Core.Messaging.Events;
using Controllarr.Core.MetadataSource.Game;
using Controllarr.Core.Platforms;
using Controllarr.Core.ProgressMessaging;
using NLog;

namespace Controllarr.Core.IndexerSearch
{
    public class RegionSearchService : IExecute<RegionSearchCommand>,
                                       IHandle<ApplicationShutdownRequested>
    {
        private readonly IGameService _episodeService;
        private readonly ISearchForReleases _releaseSearchService;
        private readonly IProcessDownloadDecisions _processDownloadDecisions;
        private readonly IPlatformService _seriesService;
        private readonly IRomHackAutomationService _romHackAutomationService;
        private readonly Logger _logger;
        private volatile bool _shutdownRequested;

        public RegionSearchService(IGameService episodeService,
                                   ISearchForReleases releaseSearchService,
                                   IProcessDownloadDecisions processDownloadDecisions,
                                   Logger logger,
                                   IPlatformService seriesService = null,
                                   IRomHackAutomationService romHackAutomationService = null)
        {
            _episodeService = episodeService;
            _releaseSearchService = releaseSearchService;
            _processDownloadDecisions = processDownloadDecisions;
            _seriesService = seriesService;
            _romHackAutomationService = romHackAutomationService;
            _logger = logger;
        }

        public void Execute(RegionSearchCommand message)
        {
            var cancellationToken = ProgressMessageContext.CancellationToken;
            cancellationToken.ThrowIfCancellationRequested();

            var downloadedCount = 0;
            var userInvokedSearch = message.Trigger == CommandTrigger.Manual;
            var episodes = _episodeService.GetEpisodesBySeason(message.PlatformId, message.RegionNumber)
                .Where(e => e.Monitored &&
                            !e.HasFile &&
                            (!e.ReleaseDateUtc.HasValue || e.ReleaseDateUtc.Value.Before(DateTime.UtcNow)))
                .OrderBy(e => e.GameNumber)
                .ToList();

            var series = episodes.Count > 0 ? _seriesService?.GetSeries(message.PlatformId) : null;

            _logger.ProgressInfo("Starting search for {0} monitored games in region {1}...", episodes.Count, message.RegionNumber);

            var grabDeduper = new BulkGrabDeduper();

            foreach (var episode in episodes)
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (_shutdownRequested)
                {
                    _logger.Info("Stopping region search due to application shutdown.");
                    break;
                }

                try
                {
                    if (_romHackAutomationService != null &&
                        series != null &&
                        (episode.RegionNumber == GameCatalogProxy.RegionRomHacks ||
                         episode.RegionNumber == GameCatalogProxy.RegionTranslations))
                    {
                        var patchOutcome = _romHackAutomationService.TryAcquirePatchForGame(series, episode);
                        if (patchOutcome != null && patchOutcome.Success)
                        {
                            downloadedCount++;
                            continue;
                        }
                    }

                    var decisions = grabDeduper.FilterDuplicates(
                        _releaseSearchService.EpisodeSearch(episode, userInvokedSearch, false, series).GetAwaiter().GetResult());
                    var processed = _processDownloadDecisions.ProcessDecisions(decisions).GetAwaiter().GetResult();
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
                        _logger.Info("Stopping region search because the application container is shutting down.");
                        break;
                    }

                    _logger.Error(ex, "Unable to search for game: [{0}]", episode.Title);
                }
            }

            _logger.ProgressInfo("Region search completed. {0} releases downloaded.", downloadedCount);
        }

        public void Handle(ApplicationShutdownRequested message)
        {
            _shutdownRequested = true;
        }
    }
}
