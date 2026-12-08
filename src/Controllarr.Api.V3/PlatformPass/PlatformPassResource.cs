using System.Collections.Generic;
using NzbDrone.Core.Platforms;

namespace Controllarr.Api.V3.PlatformPass
{
    public class PlatformPassResource
    {
        public List<SeasonPassSeriesResource> Series { get; set; }
        public MonitoringOptions MonitoringOptions { get; set; }
    }

    public class SeasonPassResource : PlatformPassResource
    {
    }
}
