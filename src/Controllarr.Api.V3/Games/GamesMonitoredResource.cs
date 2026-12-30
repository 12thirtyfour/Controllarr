using System.Collections.Generic;

namespace Controllarr.Api.V3.Games
{
    public class GamesMonitoredResource
    {
        public List<int> GameIds { get; set; }
        public bool Monitored { get; set; }
    }

    public class EpisodesMonitoredResource : GamesMonitoredResource
    {
    }
}
