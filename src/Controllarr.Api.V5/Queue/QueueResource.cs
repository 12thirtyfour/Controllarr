using Controllarr.Api.V5.Games;
using Controllarr.Api.V5.Platforms;
using Controllarr.Core.Download.TrackedDownloads;
using Controllarr.Core.Indexers;
using Controllarr.Core.Languages;
using Controllarr.Core.Qualities;
using Controllarr.Core.Queue;
using Controllarr.Http.REST;

namespace Controllarr.Api.V5.Queue
{
    public class QueueResource : RestResource
    {
        public int? SeriesId { get; set; }
        public IEnumerable<int> GameIds { get; set; } = [];
        public List<int> SeasonNumbers { get; set; } = [];
        public SeriesResource? Series { get; set; }
        public List<EpisodeResource>? Games { get; set; }
        public List<Language> Languages { get; set; } = [];
        public QualityModel Quality { get; set; } = new(Controllarr.Core.Qualities.Quality.Unknown);
        public decimal Size { get; set; }
        public string? Title { get; set; }
        public decimal SizeLeft { get; set; }
        public TimeSpan? TimeLeft { get; set; }
        public DateTime? EstimatedCompletionTime { get; set; }
        public DateTime? Added { get; set; }
        public QueueStatus Status { get; set; }
        public TrackedDownloadStatus? TrackedDownloadStatus { get; set; }
        public TrackedDownloadState? TrackedDownloadState { get; set; }
        public string? ImportingActivity { get; set; }
        public List<TrackedDownloadStatusMessage>? StatusMessages { get; set; }
        public string? ErrorMessage { get; set; }
        public string? DownloadId { get; set; }
        public DownloadProtocol Protocol { get; set; }
        public string? DownloadClient { get; set; }
        public string? DownloadClientType { get; set; }
        public bool DownloadClientHasPostImportCategory { get; set; }
        public string? Indexer { get; set; }
        public string? OutputPath { get; set; }
        public int GamesWithFilesCount { get; set; }
        public bool IsFullSeason { get; set; }
        public int? QueuePosition { get; set; }
        public bool CanReorder { get; set; }
    }

    public static class QueueResourceMapper
    {
        public static QueueResource ToResource(this Controllarr.Core.Queue.Queue model, bool includeSeries, bool includeEpisodes)
        {
            var isFullSet = (model.RemoteEpisode?.ParsedEpisodeInfo?.FullSeason ?? false) || (model.Episodes?.Count ?? 0) > 50;

            return new QueueResource
            {
                Id = model.Id,
                SeriesId = model.Series?.Id,
                GameIds = isFullSet ? [] : (model.Episodes?.Select(e => e.Id).ToList() ?? []),
                SeasonNumbers = model.SeasonNumber.HasValue ? [model.SeasonNumber.Value] : [],
                Series = includeSeries && model.Series != null ? model.Series.ToResource() : null,
                Games = includeEpisodes ? model.Episodes?.ToResource() : null,
                Languages = model.Languages,
                Quality = model.Quality,
                Size = model.Size,
                Title = model.Title,
                SizeLeft = model.SizeLeft,
                TimeLeft = model.TimeLeft,
                EstimatedCompletionTime = model.EstimatedCompletionTime,
                Added = model.Added,
                Status = model.Status,
                TrackedDownloadStatus = model.TrackedDownloadStatus,
                TrackedDownloadState = model.TrackedDownloadState,
                ImportingActivity = model.ImportingActivity,
                StatusMessages = model.StatusMessages,
                ErrorMessage = model.ErrorMessage,
                DownloadId = model.DownloadId,
                Protocol = model.Protocol,
                DownloadClient = model.DownloadClient,
                DownloadClientType = model.DownloadClientType,
                DownloadClientHasPostImportCategory = model.DownloadClientHasPostImportCategory,
                Indexer = model.Indexer,
                OutputPath = model.OutputPath,
                GamesWithFilesCount = model.Episodes?.Count(e => e.HasFile) ?? 0,
                IsFullSeason = isFullSet,
                QueuePosition = model.QueuePosition,
                CanReorder = model.CanReorder
            };
        }

        public static List<QueueResource> ToResource(this IEnumerable<Controllarr.Core.Queue.Queue> models, bool includeSeries, bool includeEpisode)
        {
            return models.Select((m) => ToResource(m, includeSeries, includeEpisode)).ToList();
        }
    }
}
