using System;
using System.Collections.Generic;
using System.Linq;
using Controllarr.Common.Cache;
using Controllarr.Common.Extensions;
using Controllarr.Core.Download.Aggregation;
using Controllarr.Core.Download.History;
using Controllarr.Core.History;
using Controllarr.Core.Messaging.Events;
using Controllarr.Core.Parser;
using Controllarr.Core.Parser.Model;
using Controllarr.Core.Platforms;
using Controllarr.Core.Platforms.Events;
using NLog;

namespace Controllarr.Core.Download.TrackedDownloads
{
    public interface ITrackedDownloadService
    {
        TrackedDownload Find(string downloadId);
        void StopTracking(string downloadId);
        void StopTracking(List<string> downloadIds);
        TrackedDownload TrackDownload(DownloadClientDefinition downloadClient, DownloadClientItem downloadItem);
        List<TrackedDownload> GetTrackedDownloads();
        void UpdateTrackable(List<TrackedDownload> trackedDownloads);
        void StopTrackingMissing(int downloadClientId, List<string> downloadIds);
    }

    public class TrackedDownloadService : ITrackedDownloadService,
                                          IHandle<GameGrabbedEvent>,
                                          IHandle<GameInfoRefreshedEvent>,
                                          IHandle<PlatformAddedEvent>,
                                          IHandle<PlatformEditedEvent>,
                                          IHandle<PlatformBulkEditedEvent>,
                                          IHandle<PlatformDeletedEvent>
    {
        private readonly IParsingService _parsingService;
        private readonly IHistoryService _historyService;
        private readonly IPlatformService _seriesService;
        private readonly IDownloadHistoryService _downloadHistoryService;
        private readonly IRemoteGameAggregationService _aggregationService;
        private readonly IEventAggregator _eventAggregator;
        private readonly Logger _logger;

        private readonly ICached<TrackedDownload> _cache;

        public TrackedDownloadService(IParsingService parsingService,
                                      IHistoryService historyService,
                                      IPlatformService seriesService,
                                      IDownloadHistoryService downloadHistoryService,
                                      IRemoteGameAggregationService aggregationService,
                                      IEventAggregator eventAggregator,
                                      ICacheManager cacheManager,
                                      Logger logger)
        {
            _parsingService = parsingService;
            _historyService = historyService;
            _seriesService = seriesService;
            _downloadHistoryService = downloadHistoryService;
            _aggregationService = aggregationService;
            _eventAggregator = eventAggregator;
            _logger = logger;

            _cache = cacheManager.GetCache<TrackedDownload>(GetType());
        }

        public TrackedDownload Find(string downloadId)
        {
            return _cache.Find(downloadId);
        }

        public void StopTracking(string downloadId)
        {
            var trackedDownload = _cache.Find(downloadId);

            _cache.Remove(downloadId);
            _eventAggregator.PublishEvent(new TrackedDownloadsRemovedEvent(new List<TrackedDownload> { trackedDownload }));
        }

        public void StopTracking(List<string> downloadIds)
        {
            var trackedDownloads = new List<TrackedDownload>();

            foreach (var downloadId in downloadIds)
            {
                var trackedDownload = _cache.Find(downloadId);
                _cache.Remove(downloadId);
                trackedDownloads.Add(trackedDownload);
            }

            _eventAggregator.PublishEvent(new TrackedDownloadsRemovedEvent(trackedDownloads));
        }

        public TrackedDownload TrackDownload(DownloadClientDefinition downloadClient, DownloadClientItem downloadItem)
        {
            var existingItem = Find(downloadItem.DownloadId);

            if (existingItem != null && existingItem.State != TrackedDownloadState.Downloading)
            {
                LogItemChange(existingItem, existingItem.DownloadItem, downloadItem);

                existingItem.DownloadItem = downloadItem;
                existingItem.IsTrackable = true;

                return existingItem;
            }

            if (existingItem != null &&
                existingItem.State == TrackedDownloadState.Downloading &&
                existingItem.RemoteGame?.Series != null &&
                existingItem.RemoteGame.Episodes != null &&
                existingItem.RemoteGame.Episodes.Any() &&
                string.Equals(existingItem.DownloadItem?.Title, downloadItem.Title, StringComparison.Ordinal))
            {
                var existingDownloadHistory = _downloadHistoryService.GetLatestDownloadHistoryItem(downloadItem.DownloadId);
                if (existingDownloadHistory == null || GetStateFromHistory(existingDownloadHistory.EventType) == TrackedDownloadState.Downloading)
                {
                    LogItemChange(existingItem, existingItem.DownloadItem, downloadItem);

                    existingItem.DownloadItem = downloadItem;
                    existingItem.IsTrackable = true;

                    return existingItem;
                }
            }

            var trackedDownload = new TrackedDownload
            {
                DownloadClient = downloadClient.Id,
                DownloadItem = downloadItem,
                Protocol = downloadClient.Protocol,
                IsTrackable = true,
                HasNotifiedManualInteractionRequired = existingItem?.HasNotifiedManualInteractionRequired ?? false
            };

            try
            {
                var downloadHistory = _downloadHistoryService.GetLatestDownloadHistoryItem(downloadItem.DownloadId);

                if (downloadHistory != null)
                {
                    var state = GetStateFromHistory(downloadHistory.EventType);
                    trackedDownload.State = state;
                }

                var parsedGameInfo = Parser.Parser.ParseTitle(trackedDownload.DownloadItem.Title);

                if (parsedGameInfo != null)
                {
                    trackedDownload.RemoteGame = downloadHistory is { EventType: DownloadHistoryEventType.DownloadImported }
                        ? _parsingService.Map(parsedGameInfo, _seriesService.GetSeries(downloadHistory.PlatformId))
                        : _parsingService.Map(parsedGameInfo, 0, 0, null);
                }

                var historyItems = _historyService.FindByDownloadId(downloadItem.DownloadId)
                    .OrderByDescending(h => h.Date)
                    .ToList();

                if (historyItems.Any())
                {
                    var firstHistoryItem = historyItems.First();
                    var grabbedEvent = historyItems.FirstOrDefault(v => v.EventType == GameHistoryEventType.Grabbed);

                    trackedDownload.Indexer = grabbedEvent?.Data?.GetValueOrDefault("indexer");
                    trackedDownload.Added = grabbedEvent?.Date;

                    if (parsedGameInfo == null ||
                        trackedDownload.RemoteGame?.Series == null ||
                        trackedDownload.RemoteGame.Episodes.Empty())
                    {
                        // Try parsing the original source title and if that fails, try parsing it as a special
                        // TODO: Pass the catalog ID in as well so we have a better chance for finding the item
                        parsedGameInfo = Parser.Parser.ParseTitle(firstHistoryItem.SourceTitle) ??
                                            _parsingService.ParseSpecialEpisodeTitle(parsedGameInfo, firstHistoryItem.SourceTitle, 0, 0, null) ??
                                            new ParsedGameInfo
                                            {
                                                ReleaseTitle = firstHistoryItem.SourceTitle,
                                                Quality = firstHistoryItem.Quality,
                                                Languages = firstHistoryItem.Languages
                                            };

                        if (parsedGameInfo != null)
                        {
                            trackedDownload.RemoteGame = _parsingService.Map(parsedGameInfo,
                                firstHistoryItem.PlatformId,
                                historyItems.Where(v => v.EventType == GameHistoryEventType.Grabbed)
                                    .Select(h => h.GameId).Distinct());

                            if (trackedDownload.RemoteGame?.Series != null &&
                                trackedDownload.RemoteGame.ParsedGameInfo != null &&
                                trackedDownload.RemoteGame.ParsedGameInfo.SeriesTitle.IsNullOrWhiteSpace())
                            {
                                trackedDownload.RemoteGame.ParsedGameInfo.SeriesTitle = trackedDownload.RemoteGame.Series.Title;
                            }
                        }
                    }

                    if (trackedDownload.RemoteGame != null)
                    {
                        trackedDownload.RemoteGame.Release ??= new ReleaseInfo();
                        trackedDownload.RemoteGame.Release.Indexer = trackedDownload.Indexer;
                        trackedDownload.RemoteGame.Release.Title = trackedDownload.RemoteGame.ParsedGameInfo?.ReleaseTitle;

                        if (Enum.TryParse(grabbedEvent?.Data?.GetValueOrDefault("indexerFlags"), true, out IndexerFlags flags))
                        {
                            trackedDownload.RemoteGame.Release.IndexerFlags = flags;
                        }

                        if (downloadHistory != null)
                        {
                            trackedDownload.RemoteGame.Release.IndexerId = downloadHistory.IndexerId;
                        }
                    }
                }

                if (trackedDownload.RemoteGame != null)
                {
                    _aggregationService.Augment(trackedDownload.RemoteGame);
                }

                // Track it so it can be displayed in the queue even though we can't determine which series it is for
                if (trackedDownload.RemoteGame == null)
                {
                    _logger.Trace("No Game found for download '{0}'", trackedDownload.DownloadItem.Title);
                }
            }
            catch (MultipleSeriesFoundException e)
            {
                _logger.Debug(e, "Found multiple platforms for " + downloadItem.Title);

                trackedDownload.Warn("Unable to import automatically, found multiple platforms: {0}", string.Join(", ", e.Series));
            }
            catch (Exception e)
            {
                _logger.Debug(e, "Failed to find game for " + downloadItem.Title);

                trackedDownload.Warn("Unable to parse games from title");
            }

            LogItemChange(trackedDownload, existingItem?.DownloadItem, trackedDownload.DownloadItem);

            _cache.Set(trackedDownload.DownloadItem.DownloadId, trackedDownload);
            return trackedDownload;
        }

        public List<TrackedDownload> GetTrackedDownloads()
        {
            return _cache.Values.ToList();
        }

        public void UpdateTrackable(List<TrackedDownload> trackedDownloads)
        {
            var untrackable = GetTrackedDownloads().ExceptBy(t => t.DownloadItem.DownloadId, trackedDownloads, t => t.DownloadItem.DownloadId, StringComparer.CurrentCulture).ToList();

            foreach (var trackedDownload in untrackable)
            {
                trackedDownload.IsTrackable = false;
            }
        }

        public void StopTrackingMissing(int downloadClientId, List<string> downloadIds)
        {
            var present = downloadIds.ToHashSet();
            var missing = GetTrackedDownloads().Where(t => t.DownloadClient == downloadClientId && !present.Contains(t.DownloadItem.DownloadId));

            foreach (var trackedDownload in missing)
            {
                _cache.Remove(trackedDownload.DownloadItem.DownloadId);
            }
        }

        private void LogItemChange(TrackedDownload trackedDownload, DownloadClientItem existingItem, DownloadClientItem downloadItem)
        {
            if (existingItem == null ||
                existingItem.Status != downloadItem.Status ||
                existingItem.CanBeRemoved != downloadItem.CanBeRemoved ||
                existingItem.CanMoveFiles != downloadItem.CanMoveFiles)
            {
                var gameDisplay = trackedDownload.RemoteGame?.Series != null &&
                                  trackedDownload.RemoteGame.Episodes != null &&
                                  trackedDownload.RemoteGame.Episodes.Any()
                    ? $"{trackedDownload.RemoteGame.Series.Title} - {string.Join(", ", trackedDownload.RemoteGame.Episodes.Select(e => e.Title))}"
                    : trackedDownload.RemoteGame?.ParsedGameInfo?.ToString();

                _logger.Debug("Tracking '{0}:{1}': ClientState={2}{3} ControllarrStage={4} Game='{5}' OutputPath={6}.",
                    downloadItem.DownloadClientInfo.Name,
                    downloadItem.Title,
                    downloadItem.Status,
                    downloadItem.CanBeRemoved ? "" : downloadItem.CanMoveFiles ? " (busy)" : " (readonly)",
                    trackedDownload.State,
                    gameDisplay,
                    downloadItem.OutputPath);
            }
        }

        private void UpdateCachedItem(TrackedDownload trackedDownload)
        {
            var parsedGameInfo = Parser.Parser.ParseTitle(trackedDownload.DownloadItem.Title);

            trackedDownload.RemoteGame = parsedGameInfo == null ? null : _parsingService.Map(parsedGameInfo, 0, 0, null);

            _aggregationService.Augment(trackedDownload.RemoteGame);
        }

        private static TrackedDownloadState GetStateFromHistory(DownloadHistoryEventType eventType)
        {
            switch (eventType)
            {
                case DownloadHistoryEventType.DownloadImported:
                    return TrackedDownloadState.Imported;
                case DownloadHistoryEventType.DownloadFailed:
                    return TrackedDownloadState.Failed;
                case DownloadHistoryEventType.DownloadIgnored:
                    return TrackedDownloadState.Ignored;
                default:
                    return TrackedDownloadState.Downloading;
            }
        }

        public void Handle(GameGrabbedEvent message)
        {
            if (message.DownloadId.IsNullOrWhiteSpace())
            {
                return;
            }

            var trackedDownload = _cache.Find(message.DownloadId);

            if (trackedDownload is { State: TrackedDownloadState.Imported or
                                            TrackedDownloadState.Failed or
                                            TrackedDownloadState.Ignored })
            {
                _cache.Remove(message.DownloadId);
            }
        }

        public void Handle(GameInfoRefreshedEvent message)
        {
            var needsToUpdate = false;

            foreach (var episode in message.Removed)
            {
                var cachedItems = _cache.Values.Where(t =>
                                            t.RemoteGame?.Episodes != null &&
                                            t.RemoteGame.Episodes.Any(e => e.Id == episode.Id))
                                        .ToList();

                if (cachedItems.Any())
                {
                    needsToUpdate = true;
                }

                cachedItems.ForEach(UpdateCachedItem);
            }

            if (needsToUpdate)
            {
                _eventAggregator.PublishEvent(new TrackedDownloadRefreshedEvent(GetTrackedDownloads()));
            }
        }

        public void Handle(PlatformAddedEvent message)
        {
            var cachedItems = _cache.Values
                .Where(t =>
                    t.RemoteGame?.Series == null ||
                    (message.Series != null && (t.RemoteGame.Series.Id == message.Series.Id || (!string.IsNullOrEmpty(message.Series.TitleSlug) && t.RemoteGame.Series.TitleSlug == message.Series.TitleSlug) || (message.Series.CatalogId > 0 && message.Series.CatalogId == t.RemoteGame.Series.CatalogId))))
                .ToList();

            if (cachedItems.Any())
            {
                cachedItems.ForEach(UpdateCachedItem);

                _eventAggregator.PublishEvent(new TrackedDownloadRefreshedEvent(GetTrackedDownloads()));
            }
        }

        public void Handle(PlatformEditedEvent message)
        {
            var cachedItems = _cache.Values
                .Where(t =>
                    t.RemoteGame?.Series != null &&
                    message.Series != null &&
                    (t.RemoteGame.Series.Id == message.Series.Id ||
                     (!string.IsNullOrEmpty(message.Series.TitleSlug) && t.RemoteGame.Series.TitleSlug == message.Series.TitleSlug) ||
                     (message.Series.CatalogId > 0 && message.Series.CatalogId == t.RemoteGame.Series.CatalogId)))
                .ToList();

            if (cachedItems.Any())
            {
                cachedItems.ForEach(UpdateCachedItem);

                _eventAggregator.PublishEvent(new TrackedDownloadRefreshedEvent(GetTrackedDownloads()));
            }
        }

        public void Handle(PlatformBulkEditedEvent message)
        {
            var cachedItems = _cache.Values
                .Where(t =>
                    t.RemoteGame?.Series != null &&
                    message.Series.Any(s => s.Id == t.RemoteGame.Series.Id ||
                                            (!string.IsNullOrEmpty(s.TitleSlug) && s.TitleSlug == t.RemoteGame.Series.TitleSlug) ||
                                            (s.CatalogId > 0 && s.CatalogId == t.RemoteGame.Series.CatalogId)))
                .ToList();

            if (cachedItems.Any())
            {
                cachedItems.ForEach(UpdateCachedItem);

                _eventAggregator.PublishEvent(new TrackedDownloadRefreshedEvent(GetTrackedDownloads()));
            }
        }

        public void Handle(PlatformDeletedEvent message)
        {
            var cachedItems = _cache.Values
                .Where(t =>
                    t.RemoteGame?.Series != null &&
                    message.Series.Any(s => s.Id == t.RemoteGame.Series.Id ||
                                            (!string.IsNullOrEmpty(s.TitleSlug) && s.TitleSlug == t.RemoteGame.Series.TitleSlug) ||
                                            (s.CatalogId > 0 && s.CatalogId == t.RemoteGame.Series.CatalogId)))
                .ToList();

            if (cachedItems.Any())
            {
                cachedItems.ForEach(UpdateCachedItem);

                _eventAggregator.PublishEvent(new TrackedDownloadRefreshedEvent(GetTrackedDownloads()));
            }
        }
    }
}
