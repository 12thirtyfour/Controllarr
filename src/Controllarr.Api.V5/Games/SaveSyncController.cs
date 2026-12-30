using Controllarr.Core.MediaFiles.Saves;
using Controllarr.Http;
using Microsoft.AspNetCore.Mvc;

namespace Controllarr.Api.V5.Games
{
    public class SaveSyncScanRequestResource
    {
        public string SourceMountPath { get; set; } = string.Empty;
        public string BackupPath { get; set; } = string.Empty;
        public string Preset { get; set; } = "generic";
    }

    [V3ApiController("savesync")]
    [V5ApiController("savesync")]
    public class SaveSyncController : Controller
    {
        private readonly ISaveSyncService _saveSyncService;

        public SaveSyncController(ISaveSyncService saveSyncService)
        {
            _saveSyncService = saveSyncService;
        }

        [HttpGet("presets")]
        [Produces("application/json")]
        public ActionResult<IReadOnlyList<SaveSyncPresetInfo>> GetPresets()
        {
            return Ok(_saveSyncService.GetPresets());
        }

        [HttpPost("scan")]
        [Consumes("application/json")]
        [Produces("application/json")]
        public ActionResult<SaveSyncScanResult> Scan([FromBody] SaveSyncScanRequestResource? request)
        {
            if (request == null ||
                string.IsNullOrWhiteSpace(request.SourceMountPath) ||
                string.IsNullOrWhiteSpace(request.BackupPath))
            {
                return BadRequest("SourceMountPath and BackupPath are required.");
            }

            return Ok(_saveSyncService.ScanSaves(request.SourceMountPath, request.BackupPath, request.Preset));
        }

        [HttpPost("sync")]
        [Consumes("application/json")]
        [Produces("application/json")]
        public ActionResult<SaveSyncResult> Sync([FromBody] SaveSyncRequest? request)
        {
            if (request == null ||
                string.IsNullOrWhiteSpace(request.SourceMountPath) ||
                string.IsNullOrWhiteSpace(request.BackupPath))
            {
                return BadRequest("SourceMountPath and BackupPath are required.");
            }

            return Ok(_saveSyncService.SyncSaves(request));
        }
    }
}
