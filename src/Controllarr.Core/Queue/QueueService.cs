using System;
using System.Collections.Generic;
using System.Linq;
using Controllarr.Common.Crypto;
using Controllarr.Core.Download;
using Controllarr.Core.Download.TrackedDownloads;
using Controllarr.Core.Languages;
using Controllarr.Core.MediaFiles;
using Controllarr.Core.Messaging.Events;
using Controllarr.Core.Platforms;
using Controllarr.Core.Qualities;

namespace Controllarr.Core.Queue
{
    public interface IQueueService
    {
        List<Queue> GetQueue();
        Queue Find(int id);
        void Remove(int id);
        void UpdateQueuePositions(IReadOnlyDictionary<string, int?> positions);
    }

    public class QueueService : IQueueService,
                                IHandle<TrackedDownloadRefreshedEvent>,
                                IHandle<ImportActivityUpdatedEvent>,
                                IHandle<DownloadCompletedEvent>,
                                IHandle<TrackedDownloadsRemovedEvent>
    {
        private readonly IEventAggregator _eventAggregator;
        private readonly IImportActivityService _importActivityService;
        private static readonly object _queueLock = new();
        private static List<Queue> _queue = new();

        public QueueService(IEventAggregator eventAggregator, IImportActivityService importActivityService = null)
        {
            _eventAggregator = eventAggregator;
            _importActivityService = importActivityService;
        }

        public List<Queue> GetQueue()
        {
            lock (_queueLock)
            {
                return _queue.ToList();
            }
        }

        public Queue Find(int id)
        {
            lock (_queueLock)
            {
                return _queue.SingleOrDefault(q => q.Id == id);
            }
        }

        public void Remove(int id)
        {
            lock (_queueLock)
            {
                _queue.Remove(_queue.SingleOrDefault(q => q.Id == id));
            }
        }

        public void UpdateQueuePositions(IReadOnlyDictionary<string, int?> positions)
        {
            if (positions == null || positions.Count == 0)
            {
                return;
            }

            var updated = false;
            lock (_queueLock)
            {
                foreach (var item in _queue)
                {
                    if (!string.IsNullOrWhiteSpace(item.DownloadId) &&
                        positions.TryGetValue(item.DownloadId, out var newPosition))
                    {
                        item.QueuePosition = newPosition;
                        item.CanReorder = newPosition.HasValue && item.Status == QueueStatus.Queued;
                        updated = true;
                    }
                }
            }

            if (updated)
            {
                _eventAggregator.PublishEvent(new QueueUpdatedEvent());
            }
        }

        private IEnumerable<Queue> MapQueue(TrackedDownload trackedDownload)
        {
            if (trackedDownload.RemoteGame?.Episodes != null && trackedDownload.RemoteGame.Episodes.Any())
            {
                yield return MapQueueItem(trackedDownload, trackedDownload.RemoteGame.Episodes);
            }
            else
            {
                yield return MapQueueItem(trackedDownload, []);
            }
        }

        private Queue MapQueueItem(TrackedDownload trackedDownload, List<Game> episodes)
        {
            var queue = new Queue
            {
                Series = trackedDownload.RemoteGame?.Series,
                RegionNumber = trackedDownload.RemoteGame?.MappedSeasonNumber,
                Episodes = episodes,
                Languages = trackedDownload.RemoteGame?.Languages ?? new List<Language> { Language.Unknown },
                Quality = trackedDownload.RemoteGame?.ParsedGameInfo.Quality ?? new QualityModel(Quality.Unknown),
                Title = FileExtensions.RemoveFileExtension(trackedDownload.DownloadItem.Title),
                Size = trackedDownload.DownloadItem.TotalSize,
                SizeLeft = trackedDownload.DownloadItem.RemainingSize,
                TimeLeft = trackedDownload.DownloadItem.RemainingTime,
                Status = Enum.TryParse(trackedDownload.DownloadItem.Status.ToString(), out QueueStatus outValue) ? outValue : QueueStatus.Unknown,
                TrackedDownloadStatus = trackedDownload.Status,
                TrackedDownloadState = trackedDownload.State,
                ImportingActivity = _importActivityService?.GetActivity(trackedDownload.DownloadItem.DownloadId),
                StatusMessages = trackedDownload.StatusMessages.ToList(),
                ErrorMessage = trackedDownload.DownloadItem.Message,
                RemoteGame = trackedDownload.RemoteGame,
                DownloadId = trackedDownload.DownloadItem.DownloadId,
                Protocol = trackedDownload.Protocol,
                DownloadClient = trackedDownload.DownloadItem.DownloadClientInfo?.Name ?? string.Empty,
                DownloadClientType = trackedDownload.DownloadItem.DownloadClientInfo?.Type ?? string.Empty,
                Indexer = trackedDownload.Indexer,
                OutputPath = trackedDownload.DownloadItem.OutputPath.ToString(),
                Added = trackedDownload.Added,
                DownloadClientHasPostImportCategory = trackedDownload.DownloadItem.DownloadClientInfo?.HasPostImportCategory ?? false,
                QueuePosition = trackedDownload.DownloadItem.QueuePosition,
                CanReorder = trackedDownload.DownloadItem.CanReorder
            };

            queue.Id = HashConverter.GetHashInt31($"trackedDownload-{trackedDownload.DownloadClient}-{trackedDownload.DownloadItem.DownloadId}");

            if (queue.TimeLeft.HasValue)
            {
                queue.EstimatedCompletionTime = DateTime.UtcNow.Add(queue.TimeLeft.Value);
            }

            return queue;
        }

        public void Handle(TrackedDownloadRefreshedEvent message)
        {
            var newQueue = message.TrackedDownloads
                .Where(t => t.IsTrackable)
                .OrderBy(c => c.DownloadItem.RemainingTime)
                .SelectMany(MapQueue)
                .ToList();

            lock (_queueLock)
            {
                _queue = newQueue;
            }

            _eventAggregator.PublishEvent(new QueueUpdatedEvent());
        }

        public void Handle(ImportActivityUpdatedEvent message)
        {
            if (string.IsNullOrWhiteSpace(message.DownloadId))
            {
                return;
            }

            var updated = false;
            lock (_queueLock)
            {
                foreach (var item in _queue.Where(q => string.Equals(q.DownloadId, message.DownloadId, StringComparison.OrdinalIgnoreCase)))
                {
                    item.ImportingActivity = message.Activity;
                    if (!string.IsNullOrWhiteSpace(message.Activity))
                    {
                        item.TrackedDownloadState = TrackedDownloadState.Importing;
                    }

                    updated = true;
                }
            }

            if (updated)
            {
                _eventAggregator.PublishEvent(new QueueUpdatedEvent());
            }
        }

        public void Handle(DownloadCompletedEvent message)
        {
            var downloadId = message?.TrackedDownload?.DownloadItem?.DownloadId;
            if (string.IsNullOrWhiteSpace(downloadId))
            {
                return;
            }

            int removed;
            lock (_queueLock)
            {
                removed = _queue.RemoveAll(q => string.Equals(q.DownloadId, downloadId, StringComparison.OrdinalIgnoreCase));
            }

            if (removed > 0)
            {
                _eventAggregator.PublishEvent(new QueueUpdatedEvent());
            }
        }

        public void Handle(TrackedDownloadsRemovedEvent message)
        {
            if (message?.TrackedDownloads == null || message.TrackedDownloads.Count == 0)
            {
                return;
            }

            var removedIds = message.TrackedDownloads
                .Select(t => t?.DownloadItem?.DownloadId)
                .Where(id => !string.IsNullOrWhiteSpace(id))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            if (removedIds.Count == 0)
            {
                return;
            }

            int removed;
            lock (_queueLock)
            {
                removed = _queue.RemoveAll(q => !string.IsNullOrWhiteSpace(q.DownloadId) && removedIds.Contains(q.DownloadId));
            }

            if (removed > 0)
            {
                _eventAggregator.PublishEvent(new QueueUpdatedEvent());
            }
        }
    }
}
