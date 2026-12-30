using Controllarr.Core.IndexerSearch;
using Controllarr.Core.MediaFiles.Events;
using Controllarr.Core.Messaging.Commands;
using Controllarr.Core.Messaging.Events;
using Controllarr.Core.Platforms.Events;
using NLog;

namespace Controllarr.Core.Platforms
{
    public class PlatformScannedHandler : IHandle<PlatformScannedEvent>,
                                        IHandle<PlatformScanSkippedEvent>
    {
        private readonly IGameMonitoredService _episodeMonitoredService;
        private readonly IPlatformService _seriesService;
        private readonly IManageCommandQueue _commandQueueManager;
        private readonly IGameRefreshedService _episodeRefreshedService;
        private readonly IEventAggregator _eventAggregator;

        private readonly Logger _logger;

        public PlatformScannedHandler(IGameMonitoredService episodeMonitoredService,
                                    IPlatformService seriesService,
                                    IManageCommandQueue commandQueueManager,
                                    IGameRefreshedService episodeRefreshedService,
                                    IEventAggregator eventAggregator,
                                    Logger logger)
        {
            _episodeMonitoredService = episodeMonitoredService;
            _seriesService = seriesService;
            _commandQueueManager = commandQueueManager;
            _episodeRefreshedService = episodeRefreshedService;
            _eventAggregator = eventAggregator;
            _logger = logger;
        }

        private void HandleScanEvents(Platform series)
        {
            var addOptions = series.AddOptions;

            if (addOptions == null)
            {
                _episodeRefreshedService.Search(series);
                return;
            }

            _logger.Info("[{0}] was recently added, performing post-add actions", series.Title);
            _episodeMonitoredService.SetGameMonitoredStatus(series, addOptions);

            // If both options are enabled search for the whole series, which will only include monitored episodes.
            // This way multiple searches for the same season are skipped, though a season that can't be upgraded may be
            // searched, but the logs will be more explicit.

            if (addOptions.Monitor == MonitorTypes.None)
            {
                _logger.Info("[{0}] was added with monitoring set to None; skipping automatic search", series.Title);
            }
            else if (addOptions.SearchForMissingEpisodes)
            {
                _commandQueueManager.Push(new MissingGameSearchCommand(series.Id) { SearchCollectionFirst = true });
            }

            series.AddOptions = null;
            _seriesService.RemoveAddOptions(series);

            _eventAggregator.PublishEvent(new PlatformAddCompletedEvent(series));
        }

        public void Handle(PlatformScannedEvent message)
        {
            HandleScanEvents(message.Series);
        }

        public void Handle(PlatformScanSkippedEvent message)
        {
            HandleScanEvents(message.Series);
        }
    }
}
