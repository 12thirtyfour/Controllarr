using System.Collections.Generic;
using Controllarr.Api.V3.Games;
using RestSharp;

namespace Controllarr.Integration.Test.Client
{
    public class GameClient : ClientBase<GameResource>
    {
        public GameClient(IRestClient restClient, string apiKey)
            : base(restClient, apiKey, "episode")
        {
        }

        public List<GameResource> GetEpisodesInSeries(int platformId)
        {
            var request = BuildRequest("?platformId=" + platformId.ToString());
            return Get<List<GameResource>>(request);
        }

        public GameResource SetMonitored(GameResource episode)
        {
            var request = BuildRequest(episode.Id.ToString());
            request.AddJsonBody(episode);
            return Put<GameResource>(request);
        }
    }
}
