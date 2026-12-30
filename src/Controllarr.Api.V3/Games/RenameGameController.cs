using System.Collections.Generic;
using System.Linq;
using Controllarr.Core.MediaFiles;
using Controllarr.Http;
using Controllarr.Http.REST;
using Microsoft.AspNetCore.Mvc;

namespace Controllarr.Api.V3.Games
{
    [V3ApiController("rename")]
    public class RenameGameController : Controller
    {
        private readonly IRenameRomFileService _renameRomFileService;

        public RenameGameController(IRenameRomFileService renameRomFileService)
        {
            _renameRomFileService = renameRomFileService;
        }

        [HttpGet]
        [Produces("application/json")]
        public List<RenameEpisodeResource> GetEpisodes(int platformId, int? regionNumber)
        {
            if (regionNumber.HasValue)
            {
                return _renameRomFileService.GetRenamePreviews(platformId, regionNumber.Value).ToResource();
            }

            return _renameRomFileService.GetRenamePreviews(platformId).ToResource();
        }

        [HttpGet("bulk")]
        [Produces("application/json")]
        public List<RenameEpisodeResource> GetEpisodes([FromQuery] List<int> platformIds)
        {
            if (platformIds is { Count: 0 })
            {
                throw new BadRequestException("platformIds must be provided");
            }

            if (platformIds.Any(platformId => platformId <= 0))
            {
                throw new BadRequestException("platformIds must be positive integers");
            }

            return _renameRomFileService.GetRenamePreviews(platformIds).ToResource();
        }
    }
}
