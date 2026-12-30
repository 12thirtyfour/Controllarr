using System.Linq;
using Controllarr.Core.Platforms;
using Controllarr.Http;
using Microsoft.AspNetCore.Mvc;

namespace Controllarr.Api.V3.PlatformPass
{
    [V3ApiController]
    [Route("api/v3/platformpass")]
    [Route("api/v3/seasonpass")]
    public class PlatformPassController : Controller
    {
        private readonly IPlatformService _seriesService;
        private readonly IGameMonitoredService _episodeMonitoredService;

        public PlatformPassController(IPlatformService seriesService, IGameMonitoredService episodeMonitoredService)
        {
            _seriesService = seriesService;
            _episodeMonitoredService = episodeMonitoredService;
        }

        [HttpPost]
        [Consumes("application/json")]
        public IActionResult UpdateAll([FromBody] SeasonPassResource resource)
        {
            var seriesToUpdate = _seriesService.GetSeries(resource.Series.Select(s => s.Id));

            foreach (var s in resource.Series)
            {
                var series = seriesToUpdate.Single(c => c.Id == s.Id);

                if (s.Monitored.HasValue)
                {
                    series.Monitored = s.Monitored.Value;
                }

                if (s.Seasons != null && s.Seasons.Any())
                {
                    foreach (var seriesSeason in series.Seasons)
                    {
                        var season = s.Seasons.FirstOrDefault(c => c.SeasonNumber == seriesSeason.SeasonNumber);

                        if (season != null)
                        {
                            seriesSeason.Monitored = season.Monitored;
                        }
                    }
                }

                if (resource.MonitoringOptions != null && resource.MonitoringOptions.Monitor == MonitorTypes.None)
                {
                    series.Monitored = false;
                }

                _episodeMonitoredService.SetGameMonitoredStatus(series, resource.MonitoringOptions);
            }

            return Accepted(new object());
        }
    }
}
