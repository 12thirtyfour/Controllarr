using Controllarr.Core.MediaFiles;
using Controllarr.Http;
using Controllarr.Http.REST;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace Controllarr.Api.V5.Games;

[V5ApiController("rename")]
public class RenameGameController : Controller
{
    private readonly IRenameRomFileService _renameRomFileService;

    public RenameGameController(IRenameRomFileService renameRomFileService)
    {
        _renameRomFileService = renameRomFileService;
    }

    [HttpGet]
    [Produces("application/json")]
    public Ok<List<RenameEpisodeResource>> GetEpisodes(int platformId, int? regionNumber)
    {
        if (regionNumber.HasValue)
        {
            return TypedResults.Ok(_renameRomFileService.GetRenamePreviews(platformId, regionNumber.Value).ToResource());
        }

        return TypedResults.Ok(_renameRomFileService.GetRenamePreviews(platformId).ToResource());
    }

    [HttpGet("bulk")]
    [Produces("application/json")]
    public Results<Ok<List<RenameEpisodeResource>>, BadRequest> GetEpisodes([FromQuery] List<int> platformIds)
    {
        if (platformIds is { Count: 0 })
        {
            throw new BadRequestException("platformIds must be provided");
        }

        if (platformIds.Any(platformId => platformId <= 0))
        {
            throw new BadRequestException("platformIds must be positive integers");
        }

        return TypedResults.Ok(_renameRomFileService.GetRenamePreviews(platformIds).ToResource());
    }
}
