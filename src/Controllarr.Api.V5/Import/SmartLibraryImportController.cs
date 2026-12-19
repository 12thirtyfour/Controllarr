using Controllarr.Http;
using Microsoft.AspNetCore.Mvc;
using NzbDrone.Core.MediaFiles.LibraryImport;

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
    }

    public class SmartImportScanRequest
    {
        public string? FolderPath { get; set; }
    }
}
