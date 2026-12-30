using Controllarr.Core.Platforms;

namespace Controllarr.Api.V5.PlatformPass;

public class PlatformPassResource
{
    public List<SeasonPassSeriesResource> Series { get; set; } = [];
    public MonitoringOptionsResource? MonitoringOptions { get; set; }
}

public class SeasonPassResource : PlatformPassResource
{
}

public class MonitoringOptionsResource
{
    public MonitorTypes Monitor { get; set; }
}

public static class MonitoringOptionsResourceMapper
{
    public static MonitoringOptions ToModel(this MonitoringOptionsResource? resource)
    {
        if (resource == null)
        {
            return new MonitoringOptions();
        }

        return new MonitoringOptions
        {
            Monitor = resource.Monitor
        };
    }
}
