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
    public Ok<List<RenameEpisodeResource>> GetEpisodes(int seriesId, int? seasonNumber)
    {
        if (seasonNumber.HasValue)
        {
            return TypedResults.Ok(_renameRomFileService.GetRenamePreviews(seriesId, seasonNumber.Value).ToResource());
        }

        return TypedResults.Ok(_renameRomFileService.GetRenamePreviews(seriesId).ToResource());
    }

    [HttpGet("bulk")]
    [Produces("application/json")]
    public Results<Ok<List<RenameEpisodeResource>>, BadRequest> GetEpisodes([FromQuery] List<int> seriesIds)
    {
        if (seriesIds is { Count: 0 })
        {
            throw new BadRequestException("seriesIds must be provided");
        }

        if (seriesIds.Any(seriesId => seriesId <= 0))
        {
            throw new BadRequestException("seriesIds must be positive integers");
        }

        return TypedResults.Ok(_renameRomFileService.GetRenamePreviews(seriesIds).ToResource());
    }
}
