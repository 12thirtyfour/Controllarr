using Controllarr.Api.V5.Games;
using Controllarr.Api.V5.Platforms;
using Controllarr.Common.Extensions;
using Controllarr.Core.Datastore;
using Controllarr.Core.DecisionEngine.Specifications;
using Controllarr.Core.Download;
using Controllarr.Core.History;
using Controllarr.Core.Platforms;
using Controllarr.Http;
using Controllarr.Http.Extensions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace Controllarr.Api.V5.History;

[V5ApiController]
public class HistoryController : Controller
{
    private readonly IHistoryService _historyService;
    private readonly IUpgradableSpecification _upgradableSpecification;
    private readonly IFailedDownloadService _failedDownloadService;
    private readonly IPlatformService _seriesService;
    private readonly IGameService _episodeService;

    public HistoryController(IHistoryService historyService,
                         IUpgradableSpecification upgradableSpecification,
                         IFailedDownloadService failedDownloadService,
                         IPlatformService seriesService,
                         IGameService episodeService)
    {
        _historyService = historyService;
        _upgradableSpecification = upgradableSpecification;
        _failedDownloadService = failedDownloadService;
        _seriesService = seriesService;
        _episodeService = episodeService;
    }

    protected HistoryResource MapToResource(GameHistory model, bool includeSeries, bool includeEpisode)
    {
        var resource = model.ToResource();

        if (includeSeries)
        {
            resource.Series = model.Platform.ToResource();
        }

        if (includeEpisode)
        {
            resource.Game = model.Game.ToResource();
        }

        if (model.Platform != null)
        {
            resource.QualityCutoffNotMet = _upgradableSpecification.QualityCutoffNotMet(model.Platform.QualityProfile.Value, model.Quality);
        }

        return resource;
    }

    [HttpGet]
    [Produces("application/json")]
    public Ok<PagingResource<HistoryResource>> GetHistory([FromQuery] PagingRequestResource paging, [FromQuery(Name = "eventType")] int[]? eventTypes, int? gameId, string? downloadId, [FromQuery] int[]? platformIds = null, [FromQuery] int[]? languages = null, [FromQuery] int[]? quality = null, [FromQuery] HistorySubresource[]? includeSubresources = null)
    {
        var pagingResource = new PagingResource<HistoryResource>(paging);
        var pagingSpec = pagingResource.MapToPagingSpec<HistoryResource, GameHistory>(
            new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "date",
                "platforms.sortTitle",
                "quality"
            },
            "date",
            SortDirection.Descending);

        if (eventTypes != null && eventTypes.Any())
        {
            pagingSpec.FilterExpressions.Add(v => eventTypes.Contains((int)v.EventType));
        }

        if (gameId.HasValue)
        {
            pagingSpec.FilterExpressions.Add(h => h.GameId == gameId);
        }

        if (downloadId.IsNotNullOrWhiteSpace())
        {
            pagingSpec.FilterExpressions.Add(h => h.DownloadId == downloadId);
        }

        if (platformIds != null && platformIds.Any())
        {
            pagingSpec.FilterExpressions.Add(h => platformIds.Contains(h.PlatformId));
        }

        var includeSeries = includeSubresources.Contains(HistorySubresource.Series);
        var includeEpisode = includeSubresources.Contains(HistorySubresource.Game);

        return TypedResults.Ok(pagingSpec.ApplyToPage(h => _historyService.Paged(pagingSpec, languages, quality), h => MapToResource(h, includeSeries, includeEpisode)));
    }

    [HttpGet("since")]
    [Produces("application/json")]
    public Ok<List<HistoryResource>> GetHistorySince(DateTime date, GameHistoryEventType? eventType = null, [FromQuery] HistorySubresource[]? includeSubresources = null)
    {
        var includeSeries = includeSubresources.Contains(HistorySubresource.Series);
        var includeEpisode = includeSubresources.Contains(HistorySubresource.Game);

        return TypedResults.Ok(_historyService.Since(date, eventType).Select(h => MapToResource(h, includeSeries, includeEpisode)).ToList());
    }

    [HttpGet("series")]
    [Produces("application/json")]
    public Ok<List<HistoryResource>> GetSeriesHistory(int platformId, GameHistoryEventType? eventType = null, [FromQuery] HistorySubresource[]? includeSubresources = null)
    {
        var series = _seriesService.GetSeries(platformId);
        var includeSeries = includeSubresources.Contains(HistorySubresource.Series);
        var includeEpisode = includeSubresources.Contains(HistorySubresource.Game);

        return TypedResults.Ok(_historyService.GetBySeries(platformId, eventType).Select(h =>
        {
            h.Platform = series;

            return MapToResource(h, includeSeries, includeEpisode);
        }).ToList());
    }

    [HttpGet("season")]
    [Produces("application/json")]
    public Ok<List<HistoryResource>> GetSeasonHistory(int platformId, int regionNumber, GameHistoryEventType? eventType = null, [FromQuery] HistorySubresource[]? includeSubresources = null)
    {
        var series = _seriesService.GetSeries(platformId);
        var includeSeries = includeSubresources.Contains(HistorySubresource.Series);
        var includeEpisode = includeSubresources.Contains(HistorySubresource.Game);

        return TypedResults.Ok(_historyService.GetBySeason(platformId, regionNumber, eventType).Select(h =>
        {
            h.Platform = series;

            return MapToResource(h, includeSeries, includeEpisode);
        }).ToList());
    }

    [HttpGet("game")]
    [Produces("application/json")]
    public Ok<List<HistoryResource>> GetGameHistory(int gameId, GameHistoryEventType? eventType = null, [FromQuery] HistorySubresource[]? includeSubresources = null)
    {
        var episode = _episodeService.GetEpisode(gameId);
        var series = _seriesService.GetSeries(episode.PlatformId);
        var includeSeries = includeSubresources.Contains(HistorySubresource.Series);
        var includeEpisode = includeSubresources.Contains(HistorySubresource.Game);

        return TypedResults.Ok(_historyService.GetByEpisode(gameId, eventType)
            .Select(h =>
            {
                h.Platform = series;
                h.Game = episode;

                return MapToResource(h, includeSeries, includeEpisode);
            }).ToList());
    }

    [HttpPost("failed/{id:int}")]
    public NoContent MarkAsFailed([FromRoute] int id)
    {
        _failedDownloadService.MarkAsFailed(id);
        return TypedResults.NoContent();
    }
}
