using System.Collections.Generic;
using System.Linq;
using Controllarr.Common.Instrumentation.Extensions;
using Controllarr.Core.Download;
using Controllarr.Core.Download.TrackedDownloads;
using Controllarr.Core.Messaging.Commands;
using Controllarr.Core.Platforms;
using Controllarr.Core.Queue;
using NLog;

namespace Controllarr.Core.IndexerSearch
{
    public class PlatformCollectionSearchService : IExecute<PlatformCollectionSearchCommand>
    {
        private readonly IPlatformService _seriesService;
        private readonly ISearchForReleases _releaseSearchService;
        private readonly IProcessDownloadDecisions _processDownloadDecisions;
        private readonly IGameService _episodeService;
        private readonly IQueueService _queueService;
        private readonly Logger _logger;

        public PlatformCollectionSearchService(
            IPlatformService seriesService,
            ISearchForReleases releaseSearchService,
            IProcessDownloadDecisions processDownloadDecisions,
            Logger logger,
            IGameService episodeService = null,
            IQueueService queueService = null)
        {
            _seriesService = seriesService;
            _releaseSearchService = releaseSearchService;
            _processDownloadDecisions = processDownloadDecisions;
            _episodeService = episodeService;
            _queueService = queueService;
            _logger = logger;
        }

        public void Execute(PlatformCollectionSearchCommand message)
        {
            var series = _seriesService.GetSeries(message.SeriesId);
            var isManual = message.Trigger == CommandTrigger.Manual;
            if (series == null ||
                (!isManual &&
                 Games.PlatformCatalogService.IsDiscBasedPlatform(series.TitleSlug, series.Title) &&
                 !Games.PlatformCatalogService.IsSmallCdCollectionPlatform(series.TitleSlug, series.Title)))
            {
                _logger.Info("Skipping collection search for disc-based platform {0}.", series?.Title ?? message.SeriesId.ToString());
                return;
            }

            var queueItems = _queueService?.GetQueue() ?? new List<Queue.Queue>();
            var activeCollection = queueItems.FirstOrDefault(q =>
                q.TrackedDownloadState != TrackedDownloadState.FailedPending &&
                (q.RemoteEpisode?.Series?.Id ?? q.Series?.Id) == series.Id &&
                ((q.RemoteEpisode?.ParsedEpisodeInfo?.FullSeason ?? false) ||
                 (q.RemoteEpisode?.ParsedRomInfo?.IsFullSetArchive ?? false) ||
                 (q.RemoteEpisode?.Release?.ParsedRomInfo?.IsFullSetArchive ?? false) ||
                 (q.Episodes?.Count ?? 0) > 50));

            if (activeCollection != null)
            {
                _logger.ProgressInfo("Skipping collection search for {0} because multi-game collection '{1}' is already queued or downloading.", series.Title, activeCollection.Title);
                return;
            }

            if (_episodeService != null)
            {
                var hasMissingMonitored = (_episodeService.GetEpisodeBySeries(series.Id) ?? new List<Game>())
                    .Any(e => e.Monitored && !e.HasFile);

                if (!hasMissingMonitored)
                {
                    _logger.ProgressInfo("Skipping collection search for {0}: no missing monitored games.", series.Title);
                    return;
                }
            }

            _logger.ProgressInfo("Starting collection search for {0}...", series.Title);

            var userInvokedSearch = message.Trigger == CommandTrigger.Manual;

            var decisions = _releaseSearchService.PlatformCollectionSearch(
                series.Id,
                userInvokedSearch,
                false).GetAwaiter().GetResult();

            var processed = _processDownloadDecisions.ProcessDecisions(decisions).GetAwaiter().GetResult();
            var downloadedCount = processed.Grabbed.Count;

            _logger.ProgressInfo("Collection search for {0} completed. {1} reports downloaded.", series.Title, downloadedCount);
        }
    }
}
