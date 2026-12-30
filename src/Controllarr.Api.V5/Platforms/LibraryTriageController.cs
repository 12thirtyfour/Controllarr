using Controllarr.Core.MediaFiles.Triage;
using Controllarr.Http;
using Microsoft.AspNetCore.Mvc;

namespace Controllarr.Api.V5.Platforms
{
    [V3ApiController("platforms/{platformId:int}/triage")]
    [V5ApiController("platforms/{platformId:int}/triage")]
    public class LibraryTriageController : Controller
    {
        private readonly ILibraryTriageService _libraryTriageService;

        public LibraryTriageController(ILibraryTriageService libraryTriageService)
        {
            _libraryTriageService = libraryTriageService;
        }

        [HttpGet]
        [Produces("application/json")]
        public ActionResult<LibraryTriageScanResult> ScanPlatform(int platformId, [FromQuery] bool includeIgnored = false)
        {
            return Ok(_libraryTriageService.ScanPlatform(platformId, includeIgnored));
        }

        [HttpGet("/api/v3/platforms/triage/summary")]
        [HttpGet("/api/v5/platforms/triage/summary")]
        [Produces("application/json")]
        public ActionResult<LibraryTriageGlobalSummary> GetGlobalSummary([FromQuery] bool refresh = false)
        {
            return Ok(_libraryTriageService.GetGlobalSummary(refresh));
        }

        [HttpPost("move")]
        [Consumes("application/json")]
        [Produces("application/json")]
        public ActionResult<LibraryTriageActionResult> MoveFiles(int platformId, [FromBody] LibraryTriageMoveRequest? request)
        {
            if (request == null || request.TargetPlatformId <= 0)
            {
                return BadRequest("TargetPlatformId is required.");
            }

            return Ok(_libraryTriageService.MoveFilesToPlatform(platformId, request.TargetPlatformId, request.FilePaths ?? new List<string>()));
        }

        [HttpPost("move-misfiled")]
        [Consumes("application/json")]
        [Produces("application/json")]
        public ActionResult<LibraryTriageActionResult> AutoMoveMisfiled(int platformId, [FromBody] LibraryTriageFilesRequest? request)
        {
            return Ok(_libraryTriageService.AutoMoveMisfiled(platformId, request?.FilePaths));
        }

        [HttpPost("add-and-move")]
        [Consumes("application/json")]
        [Produces("application/json")]
        public ActionResult<LibraryTriageActionResult> AddPlatformAndMoveFiles(int platformId, [FromBody] LibraryTriageAddAndMoveRequest? request)
        {
            if (request == null || string.IsNullOrWhiteSpace(request.TargetPlatformSlug))
            {
                return BadRequest("TargetPlatformSlug is required.");
            }

            return Ok(_libraryTriageService.AddPlatformAndMoveFiles(platformId, request.TargetPlatformSlug, request.FilePaths ?? new List<string>()));
        }

        [HttpPost("delete")]
        [Consumes("application/json")]
        [Produces("application/json")]
        public ActionResult<LibraryTriageActionResult> DeleteFiles(int platformId, [FromBody] LibraryTriageFilesRequest? request)
        {
            return Ok(_libraryTriageService.DeleteFiles(platformId, request?.FilePaths ?? new List<string>()));
        }

        [HttpPost("ignore")]
        [Consumes("application/json")]
        [Produces("application/json")]
        public ActionResult<LibraryTriageActionResult> SetIgnored(int platformId, [FromBody] LibraryTriageIgnoreRequest? request)
        {
            return Ok(_libraryTriageService.SetIgnored(platformId, request?.FilePaths ?? new List<string>(), request?.Ignored ?? true));
        }
    }

    public class LibraryTriageFilesRequest
    {
        public List<string>? FilePaths { get; set; }
    }

    public class LibraryTriageMoveRequest : LibraryTriageFilesRequest
    {
        public int TargetPlatformId { get; set; }
    }

    public class LibraryTriageAddAndMoveRequest : LibraryTriageFilesRequest
    {
        public string? TargetPlatformSlug { get; set; }
    }

    public class LibraryTriageIgnoreRequest : LibraryTriageFilesRequest
    {
        public bool Ignored { get; set; } = true;
    }
}
