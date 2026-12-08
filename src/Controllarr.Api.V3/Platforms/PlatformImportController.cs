using System.Collections.Generic;
using Controllarr.Http;
using Microsoft.AspNetCore.Mvc;
using NzbDrone.Core.Platforms;

namespace Controllarr.Api.V3.Platforms
{
    [V3ApiController("series/import")]
    [Route("api/v3/platform/import")]
    [Route("api/v3/series/import")]
    public class PlatformImportController : Controller
    {
        private readonly IAddPlatformService _addSeriesService;

        public PlatformImportController(IAddPlatformService addSeriesService)
        {
            _addSeriesService = addSeriesService;
        }

        [HttpPost]
        public object Import([FromBody] List<SeriesResource> resource)
        {
            var newSeries = resource.ToModel();

            return _addSeriesService.AddSeries(newSeries).ToResource();
        }
    }
}
