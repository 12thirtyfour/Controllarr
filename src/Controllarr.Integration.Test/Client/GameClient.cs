using System.Collections.Generic;
using Controllarr.Api.V3.Games;
using RestSharp;

namespace Controllarr.Integration.Test.Client
{
    public class GameClient : ClientBase<EpisodeResource>
    {
        public GameClient(IRestClient restClient, string apiKey)
            : base(restClient, apiKey, "episode")
        {
        }

        public List<EpisodeResource> GetEpisodesInSeries(int seriesId)
        {
            var request = BuildRequest("?seriesId=" + seriesId.ToString());
            return Get<List<EpisodeResource>>(request);
        }

        public EpisodeResource SetMonitored(EpisodeResource episode)
        {
            var request = BuildRequest(episode.Id.ToString());
            request.AddJsonBody(episode);
            return Put<EpisodeResource>(request);
        }
    }
}
