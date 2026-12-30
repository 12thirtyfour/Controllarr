using Controllarr.Core.Configuration;
using Controllarr.Core.Platforms;
using Controllarr.Http;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace Controllarr.Api.V5.PlatformPass;

[V5ApiController]
[Route("api/v5/regionpass")]
public class PlatformPassController : Controller
{
    private readonly IPlatformService _seriesService;
    private readonly IGameMonitoredService _episodeMonitoredService;
    private readonly IConfigService? _configService;

    public PlatformPassController(
        IPlatformService seriesService,
        IGameMonitoredService episodeMonitoredService,
        IConfigService? configService = null)
    {
        _seriesService = seriesService;
        _episodeMonitoredService = episodeMonitoredService;
        _configService = configService;
    }

    [HttpPost]
    [Consumes("application/json")]
    public NoContent UpdateAll([FromBody] SeasonPassResource resource)
    {
        var seriesToUpdate = _seriesService.GetSeries(resource.Series.Select(s => s.Id));

        foreach (var s in resource.Series)
        {
            var series = seriesToUpdate.Single(c => c.Id == s.Id);

            if (s.Monitored.HasValue)
            {
                series.Monitored = s.Monitored.Value;
            }

            if (s.Seasons.Any())
            {
                foreach (var seriesSeason in series.Seasons)
                {
                    var season = s.Seasons.FirstOrDefault(c => c.RegionNumber == seriesSeason.RegionNumber);

                    if (season != null)
                    {
                        seriesSeason.Monitored = !HiddenRegionsHelper.IsRegionHidden(_configService, seriesSeason.RegionNumber) && season.Monitored;
                    }
                }
            }

            if (resource.MonitoringOptions != null && resource.MonitoringOptions.Monitor == MonitorTypes.None)
            {
                series.Monitored = false;
            }

            _episodeMonitoredService.SetGameMonitoredStatus(series, resource.MonitoringOptions.ToModel());
        }

        return TypedResults.NoContent();
    }
}
