using Controllarr.Core.MediaFiles.LibraryImport;
using Controllarr.Http;
using Microsoft.AspNetCore.Mvc;

namespace Controllarr.Api.V5.Import
{
    [V3ApiController("import/smart")]
    [V5ApiController("import/smart")]
    public class SmartLibraryImportController : Controller
    {
        private readonly ISmartLibraryImportService _smartLibraryImportService;

        public SmartLibraryImportController(ISmartLibraryImportService smartLibraryImportService)
        {
            _smartLibraryImportService = smartLibraryImportService;
        }

        [HttpPost("scan")]
        [Consumes("application/json")]
        [Produces("application/json")]
        public ActionResult<SmartImportScanResult> ScanFolder([FromBody] SmartImportScanRequest? request)
        {
            if (request == null || string.IsNullOrWhiteSpace(request.FolderPath))
            {
                return BadRequest("FolderPath is required.");
            }

            return Ok(_smartLibraryImportService.ScanFolder(request.FolderPath));
        }

        [HttpPost("execute")]
        [Consumes("application/json")]
        [Produces("application/json")]
        public ActionResult<SmartImportExecuteResult> ExecuteImport([FromBody] SmartImportExecuteRequest? request)
        {
            if (request == null || string.IsNullOrWhiteSpace(request.FolderPath))
            {
                return BadRequest("FolderPath is required.");
            }

            return Ok(_smartLibraryImportService.ExecuteImport(request));
        }

        [HttpPost("jobs")]
        [Consumes("application/json")]
        [Produces("application/json")]
        public ActionResult<SmartImportJobStatus> StartJob([FromBody] SmartImportStartJobRequest? request)
        {
            if (request == null || string.IsNullOrWhiteSpace(request.FolderPath))
            {
                return BadRequest("FolderPath is required.");
            }

            return Ok(_smartLibraryImportService.StartJob(request));
        }

        [HttpGet("jobs")]
        [Produces("application/json")]
        public ActionResult<List<SmartImportJobStatus>> GetJobs()
        {
            return Ok(_smartLibraryImportService.GetJobs());
        }

        [HttpGet("jobs/{jobId}")]
        [Produces("application/json")]
        public ActionResult<SmartImportJobStatus> GetJob(string jobId)
        {
            var job = _smartLibraryImportService.GetJob(jobId);
            if (job == null)
            {
                return NotFound();
            }

            return Ok(job);
        }

        [HttpPost("jobs/{jobId}/cancel")]
        [Produces("application/json")]
        public ActionResult<SmartImportJobStatus> CancelJob(string jobId)
        {
            var job = _smartLibraryImportService.CancelJob(jobId);
            if (job == null)
            {
                return NotFound();
            }

            return Ok(job);
        }

        [HttpDelete("jobs/{jobId}")]
        public IActionResult DismissJob(string jobId)
        {
            var existing = _smartLibraryImportService.GetJob(jobId);
            if (existing == null)
            {
                return NotFound();
            }

            if (!_smartLibraryImportService.DismissJob(jobId))
            {
                return Conflict("Cannot dismiss an active import job.");
            }

            return NoContent();
        }
    }

    public class SmartImportScanRequest
    {
        public string? FolderPath { get; set; }
    }
}
