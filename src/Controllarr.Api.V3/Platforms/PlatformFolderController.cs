using Controllarr.Core.Organizer;
using Controllarr.Core.Platforms;
using Controllarr.Http;
using Microsoft.AspNetCore.Mvc;

namespace Controllarr.Api.V3.Platforms;

[V3ApiController("series")]
[Route("api/v3/platform")]
[Route("api/v3/series")]
public class PlatformFolderController : Controller
{
    private readonly IPlatformService _seriesService;
    private readonly IBuildFileNames _fileNameBuilder;

    public PlatformFolderController(IPlatformService seriesService, IBuildFileNames fileNameBuilder)
    {
        _seriesService = seriesService;
        _fileNameBuilder = fileNameBuilder;
    }

    [HttpGet("{id}/folder")]
    public object GetFolder([FromRoute] int id)
    {
        var series = _seriesService.GetSeries(id);
        var folder = _fileNameBuilder.GetSeriesFolder(series);

        return new
        {
            folder
        };
    }
}
