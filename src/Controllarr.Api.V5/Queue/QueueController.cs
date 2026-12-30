using System.Diagnostics.CodeAnalysis;
using Controllarr.Common.Extensions;
using Controllarr.Core.Blocklisting;
using Controllarr.Core.Datastore;
using Controllarr.Core.Datastore.Events;
using Controllarr.Core.Download;
using Controllarr.Core.Download.Pending;
using Controllarr.Core.Download.TrackedDownloads;
using Controllarr.Core.Indexers;
using Controllarr.Core.Languages;
using Controllarr.Core.Messaging.Events;
using Controllarr.Core.Profiles.Qualities;
using Controllarr.Core.Queue;
using Controllarr.Http;
using Controllarr.Http.Extensions;
using Controllarr.Http.REST;
using Controllarr.Http.REST.Attributes;
using Controllarr.SignalR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace Controllarr.Api.V5.Queue
{
    [V5ApiController]
    public class QueueController : RestControllerWithSignalR<QueueResource, Controllarr.Core.Queue.Queue>,
                               IHandle<QueueUpdatedEvent>, IHandle<PendingReleasesUpdatedEvent>
    {
        private readonly IQueueService _queueService;
        private readonly IPendingReleaseService _pendingReleaseService;
        private readonly IQualityProfileRankService _rankService;
        private readonly ITrackedDownloadService _trackedDownloadService;
        private readonly IFailedDownloadService _failedDownloadService;
        private readonly IIgnoredDownloadService _ignoredDownloadService;
        private readonly IProvideDownloadClient _downloadClientProvider;
        private readonly IBlocklistService _blocklistService;

        public QueueController(IBroadcastSignalRMessage broadcastSignalRMessage,
                           IQueueService queueService,
                           IPendingReleaseService pendingReleaseService,
                           IQualityProfileRankService rankService,
                           ITrackedDownloadService trackedDownloadService,
                           IFailedDownloadService failedDownloadService,
                           IIgnoredDownloadService ignoredDownloadService,
                           IProvideDownloadClient downloadClientProvider,
                           IBlocklistService blocklistService)
            : base(broadcastSignalRMessage)
        {
            _queueService = queueService;
            _pendingReleaseService = pendingReleaseService;
            _rankService = rankService;
            _trackedDownloadService = trackedDownloadService;
            _failedDownloadService = failedDownloadService;
            _ignoredDownloadService = ignoredDownloadService;
            _downloadClientProvider = downloadClientProvider;
            _blocklistService = blocklistService;
        }

        [NonAction]
        public override Results<Ok<QueueResource>, NotFound> GetResourceByIdWithErrorHandler(int id)
        {
            return base.GetResourceByIdWithErrorHandler(id);
        }

        protected override QueueResource GetResourceById(int id)
        {
            throw new NotImplementedException();
        }

        [RestDeleteById]
        public Results<NoContent, NotFound> RemoveAction(int id, [FromQuery] QueueRemovalMethod? removalMethod, [FromQuery] QueueBlocklistMethod? blocklistMethod, [FromQuery] string? message = null)
        {
            ValidateRemovalOptions(removalMethod, blocklistMethod);

            var pendingRelease = _pendingReleaseService.FindPendingQueueItem(id);

            if (pendingRelease != null)
            {
                Remove(pendingRelease, message, blocklistMethod.Value);

                return TypedResults.NoContent();
            }

            var trackedDownload = GetTrackedDownload(id);

            if (trackedDownload == null)
            {
                throw new NotFoundException();
            }

            Remove(trackedDownload, message, removalMethod.Value, blocklistMethod.Value);
            _trackedDownloadService.StopTracking(trackedDownload.DownloadItem.DownloadId);

            return TypedResults.NoContent();
        }

        [HttpDelete("bulk")]
        [Consumes("application/json")]
        public NoContent RemoveMany([FromBody] QueueBulkResource resource, [FromQuery] QueueRemovalMethod? removalMethod, [FromQuery] QueueBlocklistMethod? blocklistMethod, [FromQuery] string? message = null)
        {
            ValidateRemovalOptions(removalMethod, blocklistMethod);

            var trackedDownloadIds = new List<string>();
            var pendingToRemove = new List<Controllarr.Core.Queue.Queue>();
            var trackedToRemove = new List<TrackedDownload>();

            foreach (var id in resource.Ids)
            {
                var pendingRelease = _pendingReleaseService.FindPendingQueueItem(id);

                if (pendingRelease != null)
                {
                    pendingToRemove.Add(pendingRelease);
                    continue;
                }

                var trackedDownload = GetTrackedDownload(id);

                if (trackedDownload != null)
                {
                    trackedToRemove.Add(trackedDownload);
                }
            }

            foreach (var pendingRelease in pendingToRemove.DistinctBy(p => p.Id))
            {
                Remove(pendingRelease, message, blocklistMethod.Value);
            }

            foreach (var trackedDownload in trackedToRemove.DistinctBy(t => t.DownloadItem.DownloadId))
            {
                Remove(trackedDownload, message, removalMethod.Value, blocklistMethod.Value);
                trackedDownloadIds.Add(trackedDownload.DownloadItem.DownloadId);
            }

            _trackedDownloadService.StopTracking(trackedDownloadIds);

            return TypedResults.NoContent();
        }

        [HttpGet]
        [Produces("application/json")]
        public Ok<PagingResource<QueueResource>> GetQueue([FromQuery] PagingRequestResource paging, bool includeUnknownSeriesItems = true, [FromQuery] int[]? platformIds = null, DownloadProtocol? protocol = null, [FromQuery] int[]? languages = null, [FromQuery] int[]? quality = null, [FromQuery] QueueStatus[]? status = null, [FromQuery] QueueSubresource[]? includeSubresources = null, [FromQuery] bool? isInternetArchive = null)
        {
            var pagingResource = new PagingResource<QueueResource>(paging);
            var pagingSpec = pagingResource.MapToPagingSpec<QueueResource, Controllarr.Core.Queue.Queue>(
                new HashSet<string>(StringComparer.OrdinalIgnoreCase)
                {
                    "added",
                    "downloadClient",
                    "episode",
                    "episode.releaseDateUtc",
                    "episode.title",
                    "episodes.releaseDateUtc",
                    "episodes.title",
                    "game",
                    "game.releaseDateUtc",
                    "game.title",
                    "games.releaseDateUtc",
                    "games.title",
                    "estimatedCompletionTime",
                    "indexer",
                    "language",
                    "languages",
                    "progress",
                    "protocol",
                    "quality",
                    "queuePosition",
                    "platforms.sortTitle",
                    "size",
                    "status",
                    "timeleft",
                    "title"
                },
                "timeleft",
                SortDirection.Ascending);

            var includeSeries = includeSubresources.Contains(QueueSubresource.Series);
            var includeEpisodes = includeSubresources.Contains(QueueSubresource.Games);

            return TypedResults.Ok(pagingSpec.ApplyToPage((spec) => GetQueue(spec, platformIds?.ToHashSet() ?? [], protocol, languages?.ToHashSet() ?? [], quality?.ToHashSet() ?? [], status?.ToHashSet() ?? [], includeUnknownSeriesItems, isInternetArchive), (q) => MapToResource(q, includeSeries, includeEpisodes)));
        }

        private PagingSpec<Controllarr.Core.Queue.Queue> GetQueue(PagingSpec<Controllarr.Core.Queue.Queue> pagingSpec, HashSet<int> platformIds, DownloadProtocol? protocol, HashSet<int> languages, HashSet<int> quality, HashSet<QueueStatus> status, bool includeUnknownSeriesItems, bool? isInternetArchive)
        {
            var ascending = pagingSpec.SortDirection == SortDirection.Ascending;
            var orderByFunc = GetOrderByFunc(pagingSpec);
            var queue = _queueService.GetQueue();
            var filteredQueue = includeUnknownSeriesItems ? queue : queue.Where(q => q.Series != null);
            var pending = _pendingReleaseService.GetPendingQueue();
            var hasSeriesIdFilter = platformIds is { Count: > 0 };
            var hasLanguageFilter = languages is { Count: > 0 };
            var hasQualityFilter = quality is { Count: > 0 };
            var hasStatusFilter = status is { Count: > 0 };

            var fullQueue = filteredQueue.Concat(pending).Where(q =>
            {
                var include = true;

                if (hasSeriesIdFilter)
                {
                    include &= q.Series != null && platformIds.Contains(q.Series.Id);
                }

                if (include && protocol.HasValue)
                {
                    include &= q.Protocol == protocol.Value;
                }

                if (include && hasLanguageFilter)
                {
                    include &= q.Languages?.Any(l => languages.Contains(l.Id)) ?? false;
                }

                if (include && hasQualityFilter)
                {
                    include &= q.Quality?.Quality != null && quality.Contains(q.Quality.Quality.Id);
                }

                if (include && hasStatusFilter)
                {
                    include &= status.Contains(q.Status);
                }

                if (include && isInternetArchive.HasValue)
                {
                    var isIaItem = string.Equals(q.DownloadClientType, "InternetArchive", StringComparison.OrdinalIgnoreCase);
                    include &= isInternetArchive.Value ? isIaItem : !isIaItem;
                }

                return include;
            }).ToList();

            IOrderedEnumerable<Controllarr.Core.Queue.Queue> ordered;

            if (pagingSpec.SortKey == "timeleft")
            {
                ordered = ascending
                    ? fullQueue.OrderBy(q => q.TimeLeft, new TimeleftComparer())
                    : fullQueue.OrderByDescending(q => q.TimeLeft, new TimeleftComparer());
            }
            else if (pagingSpec.SortKey == "estimatedCompletionTime")
            {
                ordered = ascending
                    ? fullQueue.OrderBy(q => q.EstimatedCompletionTime, new DatetimeComparer())
                    : fullQueue.OrderByDescending(q => q.EstimatedCompletionTime,
                        new DatetimeComparer());
            }
            else if (pagingSpec.SortKey == "added" || pagingSpec.SortKey == "time")
            {
                ordered = pagingSpec.SortKey == "time" || ascending
                    ? fullQueue.OrderBy(q => q.Added ?? DateTime.MaxValue)
                    : fullQueue.OrderByDescending(q => q.Added ?? DateTime.MinValue);
            }
            else if (pagingSpec.SortKey == "protocol")
            {
                ordered = ascending
                    ? fullQueue.OrderBy(q => q.Protocol)
                    : fullQueue.OrderByDescending(q => q.Protocol);
            }
            else if (pagingSpec.SortKey == "indexer")
            {
                ordered = ascending
                    ? fullQueue.OrderBy(q => q.Indexer, StringComparer.InvariantCultureIgnoreCase)
                    : fullQueue.OrderByDescending(q => q.Indexer, StringComparer.InvariantCultureIgnoreCase);
            }
            else if (pagingSpec.SortKey == "downloadClient")
            {
                ordered = ascending
                    ? fullQueue.OrderBy(q => q.DownloadClient, StringComparer.InvariantCultureIgnoreCase)
                    : fullQueue.OrderByDescending(q => q.DownloadClient, StringComparer.InvariantCultureIgnoreCase);
            }
            else if (pagingSpec.SortKey == "quality")
            {
                double rankOf(Controllarr.Core.Queue.Queue q) =>
                    _rankService.GetRank(q.Series?.QualityProfileId, q.Quality?.Quality?.Id);

                ordered = ascending
                    ? fullQueue.OrderBy(rankOf)
                    : fullQueue.OrderByDescending(rankOf);
            }
            else if (pagingSpec.SortKey == "languages")
            {
                ordered = ascending
                    ? fullQueue.OrderBy(q => q.Languages, new LanguagesComparer())
                    : fullQueue.OrderByDescending(q => q.Languages, new LanguagesComparer());
            }
            else if (pagingSpec.SortKey == "queuePosition")
            {
                static int GetQueueOrderRank(Controllarr.Core.Queue.Queue q) =>
                    q.Status == QueueStatus.Downloading
                        ? 0
                        : (q.QueuePosition ?? int.MaxValue);

                ordered = ascending
                    ? fullQueue.OrderBy(GetQueueOrderRank)
                    : fullQueue.OrderByDescending(GetQueueOrderRank);
            }
            else
            {
                ordered = ascending ? fullQueue.OrderBy(orderByFunc) : fullQueue.OrderByDescending(orderByFunc);
            }

            ordered = ordered.ThenBy(q => q.Added ?? DateTime.MaxValue).ThenBy(q => q.Id);
            pagingSpec.Records = ordered.Skip((pagingSpec.Page - 1) * pagingSpec.PageSize).Take(pagingSpec.PageSize).ToList();
            pagingSpec.TotalRecords = fullQueue.Count;

            if (pagingSpec.Records.Empty() && pagingSpec.Page > 1)
            {
                pagingSpec.Page = (int)Math.Max(Math.Ceiling((decimal)(pagingSpec.TotalRecords / pagingSpec.PageSize)), 1);
                pagingSpec.Records = ordered.Skip((pagingSpec.Page - 1) * pagingSpec.PageSize).Take(pagingSpec.PageSize).ToList();
            }

            return pagingSpec;
        }

        private Func<Controllarr.Core.Queue.Queue, object?> GetOrderByFunc(PagingSpec<Controllarr.Core.Queue.Queue> pagingSpec)
        {
            switch (pagingSpec.SortKey)
            {
                case "status":
                    return q => q.Status.ToString();
                case "platforms.sortTitle":
                    return q => q.Series?.SortTitle ?? q.Title;
                case "title":
                    return q => q.Title;
                case "episode":
                case "game":
                    return q => q.Episodes?.FirstOrDefault();
                case "episode.releaseDateUtc":
                case "episodes.releaseDateUtc":
                case "game.releaseDateUtc":
                case "games.releaseDateUtc":
                    return q => q.Episodes?.FirstOrDefault()?.ReleaseDateUtc ?? DateTime.MinValue;
                case "episode.title":
                case "episodes.title":
                case "game.title":
                case "games.title":
                    return q => q.Episodes?.FirstOrDefault()?.Title ?? string.Empty;
                case "language":
                case "languages":
                    return q => q.Languages;
                case "quality":
                    return q => q.Quality;
                case "size":
                    return q => q.Size;
                case "progress":
                    // Avoid exploding if a download's size is 0
                    return q => 100 - (q.SizeLeft / Math.Max(q.Size * 100, 1));
                default:
                    return q => q.TimeLeft;
            }
        }

        private static void ValidateRemovalOptions([NotNull] QueueRemovalMethod? removalMethod, [NotNull] QueueBlocklistMethod? blocklistMethod)
        {
            if (!removalMethod.HasValue)
            {
                throw new BadRequestException("removalMethod must be provided");
            }

            if (!blocklistMethod.HasValue)
            {
                throw new BadRequestException("blocklistMethod must be provided");
            }
        }

        private void Remove(Controllarr.Core.Queue.Queue pendingRelease, string? message, QueueBlocklistMethod blocklistMethod)
        {
            if (blocklistMethod != QueueBlocklistMethod.DoNotBlocklist)
            {
                _blocklistService.Block(pendingRelease.RemoteGame, message ?? "Pending release manually blocklisted", Request.GetSource());
            }

            _pendingReleaseService.RemovePendingQueueItems(pendingRelease.Id);
        }

        private TrackedDownload? Remove(TrackedDownload trackedDownload, string? message, QueueRemovalMethod removalMethod, QueueBlocklistMethod blocklistMethod)
        {
            var blocklist = blocklistMethod != QueueBlocklistMethod.DoNotBlocklist;

            if (removalMethod == QueueRemovalMethod.RemoveFromClient)
            {
                var downloadClient = _downloadClientProvider.Get(trackedDownload.DownloadClient);

                if (downloadClient == null)
                {
                    throw new BadRequestException();
                }

                downloadClient.RemoveItem(trackedDownload.DownloadItem, true);
            }
            else if (removalMethod == QueueRemovalMethod.ChangeCategory)
            {
                var downloadClient = _downloadClientProvider.Get(trackedDownload.DownloadClient);

                if (downloadClient == null)
                {
                    throw new BadRequestException();
                }

                downloadClient.MarkItemAsImported(trackedDownload.DownloadItem);
            }

            if (blocklist)
            {
                _failedDownloadService.MarkAsFailed(trackedDownload, message, Request.GetSource(), blocklistMethod == QueueBlocklistMethod.BlocklistOnly);
            }
            else if (trackedDownload.DownloadItem.Status == DownloadItemStatus.Failed || trackedDownload.State == TrackedDownloadState.FailedPending)
            {
                try
                {
                    _failedDownloadService.MarkAsFailed(trackedDownload, message ?? trackedDownload.DownloadItem.Message ?? "Failed download removed from queue", Request.GetSource(), skipRedownload: true);
                }
                catch (Exception)
                {
                    // Ignored if history item cannot be found
                }
            }

            if (removalMethod == QueueRemovalMethod.Ignore && !blocklist)
            {
                if (!_ignoredDownloadService.IgnoreDownload(trackedDownload))
                {
                    return null;
                }
            }

            return trackedDownload;
        }

        private TrackedDownload GetTrackedDownload(int queueId)
        {
            var queueItem = _queueService.Find(queueId);

            if (queueItem == null)
            {
                throw new NotFoundException();
            }

            var trackedDownload = _trackedDownloadService.Find(queueItem.DownloadId);

            if (trackedDownload == null)
            {
                throw new NotFoundException();
            }

            return trackedDownload;
        }

        private QueueResource MapToResource(Controllarr.Core.Queue.Queue queueItem, bool includeSeries, bool includeEpisodes)
        {
            return queueItem.ToResource(includeSeries, includeEpisodes);
        }

        [NonAction]
        public void Handle(QueueUpdatedEvent message)
        {
            BroadcastResourceChange(ModelAction.Sync);
        }

        [NonAction]
        public void Handle(PendingReleasesUpdatedEvent message)
        {
            BroadcastResourceChange(ModelAction.Sync);
        }
    }
}
