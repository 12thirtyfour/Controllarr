using Controllarr.Api.V5.Platforms;

namespace Controllarr.Api.V5.PlatformPass;

public class PlatformPassPlatformResource
{
    public int Id { get; set; }
    public bool? Monitored { get; set; }
    public List<SeasonResource> Seasons { get; set; } = [];
}

public class SeasonPassSeriesResource : PlatformPassPlatformResource
{
}
