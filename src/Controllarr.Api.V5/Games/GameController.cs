using Controllarr.Http;
using Controllarr.Http.REST;
using Controllarr.Http.REST.Attributes;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using NzbDrone.Core.CustomFormats;
using NzbDrone.Core.DecisionEngine.Specifications;
using NzbDrone.Core.Platforms;
using NzbDrone.SignalR;

namespace Controllarr.Api.V5.Games;

[V5ApiController]
public class GameController : GameControllerWithSignalR
{
    public GameController(IPlatformService seriesService,
                         IGameService episodeService,
                         IUpgradableSpecification upgradableSpecification,
                         ICustomFormatCalculationService formatCalculator,
                         IBroadcastSignalRMessage signalRBroadcaster)
        : base(episodeService, seriesService, upgradableSpecification, formatCalculator, signalRBroadcaster)
    {
    }

    [HttpGet]
    [Produces("application/json")]
    public Results<Ok<List<EpisodeResource>>, BadRequest> GetEpisodes(int? seriesId, int? seasonNumber, [FromQuery]List<int> gameIds, int? romFileId, [FromQuery] EpisodeSubresource[]? includeSubresources = null)
    {
        var includeSeries = includeSubresources.Contains(EpisodeSubresource.Series);
        var includeRomFile = includeSubresources.Contains(EpisodeSubresource.RomFile);
        var includeImages = includeSubresources.Contains(EpisodeSubresource.Images);

        if (seriesId.HasValue)
        {
            if (seasonNumber.HasValue)
            {
                return TypedResults.Ok(MapToResource(_episodeService.GetEpisodesBySeason(seriesId.Value, seasonNumber.Value), includeSeries, includeRomFile, includeImages));
            }

            return TypedResults.Ok(MapToResource(_episodeService.GetEpisodeBySeries(seriesId.Value), includeSeries, includeRomFile, includeImages));
        }
        else if (gameIds.Any())
        {
            return TypedResults.Ok(MapToResource(_episodeService.GetEpisodes(gameIds), includeSeries, includeRomFile, includeImages));
        }
        else if (romFileId.HasValue)
        {
            return TypedResults.Ok(MapToResource(_episodeService.GetEpisodesByFileId(romFileId.Value), includeSeries, includeRomFile, includeImages));
        }

        throw new BadRequestException("seriesId or gameIds must be provided");
    }

    [HttpGet("search")]
    [Produces("application/json")]
    public Ok<List<GameQuickSearchResource>> SearchGames([FromQuery] string? term, [FromQuery] int limit = 12)
    {
        if (string.IsNullOrWhiteSpace(term) || term.Trim().Length < 2)
        {
            return TypedResults.Ok(new List<GameQuickSearchResource>());
        }

        var matches = _episodeService.SearchByTitle(term.Trim(), Math.Clamp(limit, 1, 25));
        if (matches.Count == 0)
        {
            return TypedResults.Ok(new List<GameQuickSearchResource>());
        }

        var platformsById = _seriesService.GetAllSeries().ToDictionary(p => p.Id);
        var resources = matches.Select(g =>
        {
            platformsById.TryGetValue(g.PlatformId, out var platform);
            return new GameQuickSearchResource
            {
                Id = g.Id,
                PlatformId = g.PlatformId,
                PlatformTitle = platform?.Title ?? string.Empty,
                PlatformSlug = platform?.TitleSlug ?? string.Empty,
                Title = g.Title,
                RegionNumber = g.RegionNumber,
                HasFile = g.HasFile,
                RomFileId = g.RomFileId,
                Monitored = g.Monitored
            };
        }).ToList();

        return TypedResults.Ok(resources);
    }

    public class GameQuickSearchResource
    {
        public int Id { get; set; }
        public int PlatformId { get; set; }
        public string PlatformTitle { get; set; } = string.Empty;
        public string PlatformSlug { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public int RegionNumber { get; set; }
        public bool HasFile { get; set; }
        public int RomFileId { get; set; }
        public bool Monitored { get; set; }
    }

    [RestPutById]
    [Consumes("application/json")]
    public Ok<EpisodeResource> SetEpisodeMonitored([FromRoute] int id, [FromBody] EpisodeResource resource)
    {
        var monitored = resource.Monitored;
        _episodeService.SetEpisodeMonitored(id, monitored);

        var episode = _episodeService.GetEpisode(id);
        if (monitored)
        {
            _seriesService.EnsureMonitoredForGames(new[] { episode });
        }

        resource = MapToResource(episode, false, false, false);

        return TypedResults.Ok(resource);
    }

    [HttpPut("monitor")]
    [Consumes("application/json")]
    public Ok<List<EpisodeResource>> SetEpisodesMonitored([FromBody] EpisodesMonitoredResource resource, [FromQuery] EpisodeSubresource[]? includeSubresources = null)
    {
        var includeImages = includeSubresources.Contains(EpisodeSubresource.Images);

        if (resource.GameIds.Count == 1)
        {
            _episodeService.SetEpisodeMonitored(resource.GameIds.First(), resource.Monitored);
        }
        else
        {
            _episodeService.SetMonitored(resource.GameIds, resource.Monitored);
        }

        var episodes = _episodeService.GetEpisodes(resource.GameIds);
        if (resource.Monitored)
        {
            _seriesService.EnsureMonitoredForGames(episodes);
        }

        var resources = MapToResource(episodes, false, false, includeImages);

        return TypedResults.Ok(resources);
    }
}
