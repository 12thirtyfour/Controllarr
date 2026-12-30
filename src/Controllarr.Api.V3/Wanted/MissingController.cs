using System;
using System.Collections.Generic;
using Controllarr.Api.V3.Games;
using Controllarr.Core.Datastore;
using Controllarr.Core.DecisionEngine.Specifications;
using Controllarr.Core.Platforms;
using Controllarr.Http;
using Controllarr.Http.Extensions;
using Controllarr.SignalR;
using Microsoft.AspNetCore.Mvc;

namespace Controllarr.Api.V3.Wanted
{
    [V3ApiController("wanted/missing")]
    public class MissingController : GameControllerWithSignalR
    {
        public MissingController(IGameService episodeService,
                             IPlatformService seriesService,
                             IUpgradableSpecification upgradableSpecification,
                             IBroadcastSignalRMessage signalRBroadcaster)
            : base(episodeService, seriesService, upgradableSpecification, signalRBroadcaster)
        {
        }

        [HttpGet]
        [Produces("application/json")]
        public PagingResource<EpisodeResource> GetMissingEpisodes([FromQuery] PagingRequestResource paging, bool includeSeries = false, bool includeImages = false, bool monitored = true)
        {
            var pagingResource = new PagingResource<EpisodeResource>(paging);
            var pagingSpec = pagingResource.MapToPagingSpec<EpisodeResource, Game>(
                new HashSet<string>(StringComparer.OrdinalIgnoreCase)
                {
                    "games.releaseDateUtc",
                    "games.lastSearchTime",
                    "series.sortTitle"
                },
                "games.releaseDateUtc",
                SortDirection.Ascending);

            if (monitored)
            {
                pagingSpec.FilterExpressions.Add(v => v.Monitored == true && v.Platform.Monitored == true);
            }
            else
            {
                pagingSpec.FilterExpressions.Add(v => v.Monitored == false || v.Platform.Monitored == false);
            }

            var resource = pagingSpec.ApplyToPage(spec => _episodeService.EpisodesWithoutFiles(spec, true), v => MapToResource(v, includeSeries, false, includeImages));

            return resource;
        }
    }
}
