using Controllarr.Core.Platforms;
using Controllarr.Http;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace Controllarr.Api.V5.Platforms
{
    [V5ApiController("platform/import")]
    public class PlatformImportController : Controller
    {
        private readonly IAddPlatformService _addSeriesService;

        public PlatformImportController(IAddPlatformService addSeriesService)
        {
            _addSeriesService = addSeriesService;
        }

        [HttpPost]
        [Consumes("application/json")]
        [Produces("application/json")]
        public Ok<List<PlatformResource>> Import([FromBody] List<PlatformResource> resource)
        {
            var newSeries = resource.ToModel();

            return TypedResults.Ok(_addSeriesService.AddSeries(newSeries).ToResource());
        }
    }
}
