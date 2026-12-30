using System.Collections.Generic;
using System.Linq;
using Controllarr.Core.DecisionEngine.Specifications;
using Controllarr.Core.Platforms;
using Controllarr.Http;
using Controllarr.Http.REST;
using Controllarr.Http.REST.Attributes;
using Controllarr.SignalR;
using Microsoft.AspNetCore.Mvc;

namespace Controllarr.Api.V3.Games
{
    [V3ApiController]
    [Route("api/v3/game")]
    [Route("api/v3/episode")]
    public class GameController : GameControllerWithSignalR
    {
        public GameController(IPlatformService seriesService,
                             IGameService episodeService,
                             IUpgradableSpecification upgradableSpecification,
                             IBroadcastSignalRMessage signalRBroadcaster)
            : base(episodeService, seriesService, upgradableSpecification, signalRBroadcaster)
        {
        }

        [HttpGet]
        [Produces("application/json")]
        public List<GameResource> GetEpisodes(int? platformId, int? regionNumber, [FromQuery]List<int> gameIds, int? romFileId, bool includeSeries = false, bool includeEpisodeFile = false, bool includeImages = false)
        {
            if (platformId.HasValue)
            {
                if (regionNumber.HasValue)
                {
                    return MapToResource(_episodeService.GetEpisodesBySeason(platformId.Value, regionNumber.Value), includeSeries, includeEpisodeFile, includeImages);
                }

                return MapToResource(_episodeService.GetEpisodeBySeries(platformId.Value), includeSeries, includeEpisodeFile, includeImages);
            }
            else if (gameIds.Any())
            {
                return MapToResource(_episodeService.GetEpisodes(gameIds), includeSeries, includeEpisodeFile, includeImages);
            }
            else if (romFileId.HasValue)
            {
                return MapToResource(_episodeService.GetEpisodesByFileId(romFileId.Value), includeSeries, includeEpisodeFile, includeImages);
            }

            throw new BadRequestException("platformId or gameIds must be provided");
        }

        [RestPutById]
        [Consumes("application/json")]
        public ActionResult<GameResource> SetEpisodeMonitored([FromRoute] int id, [FromBody] GameResource resource)
        {
            var monitored = resource.Monitored;
            _episodeService.SetEpisodeMonitored(id, monitored);

            var episode = _episodeService.GetEpisode(id);
            if (monitored && episode != null)
            {
                _seriesService.EnsureMonitoredForGames(new[] { episode });
            }

            resource = MapToResource(episode, false, false, false);

            return Accepted(resource);
        }

        [HttpPut("monitor")]
        [Consumes("application/json")]
        public IActionResult SetEpisodesMonitored([FromBody] EpisodesMonitoredResource resource, [FromQuery] bool includeImages = false)
        {
            if (resource.GameIds.Count == 1)
            {
                _episodeService.SetEpisodeMonitored(resource.GameIds.First(), resource.Monitored);
            }
            else
            {
                _episodeService.SetMonitored(resource.GameIds, resource.Monitored);
            }

            var episodes = _episodeService.GetEpisodes(resource.GameIds);
            if (resource.Monitored && episodes != null)
            {
                _seriesService.EnsureMonitoredForGames(episodes);
            }

            var resources = MapToResource(episodes, false, false, includeImages);

            return Accepted(resources);
        }
    }
}
