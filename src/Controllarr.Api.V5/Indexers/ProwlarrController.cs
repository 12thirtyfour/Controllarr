using Controllarr.Core.Indexers.Prowlarr;
using Controllarr.Http;
using Microsoft.AspNetCore.Mvc;

namespace Controllarr.Api.V5.Indexers
{
    [V3ApiController("prowlarr")]
    [V5ApiController("prowlarr")]
    public class ProwlarrController : Controller
    {
        private readonly IProwlarrSyncService _prowlarrSyncService;

        public ProwlarrController(IProwlarrSyncService prowlarrSyncService)
        {
            _prowlarrSyncService = prowlarrSyncService;
        }

        [HttpGet("settings")]
        [Produces("application/json")]
        public ActionResult<ProwlarrSettingsModel> GetSettings()
        {
            return Ok(_prowlarrSyncService.GetSettings());
        }

        [HttpPost("settings")]
        [Consumes("application/json")]
        [Produces("application/json")]
        public ActionResult<ProwlarrSettingsModel> SaveSettings([FromBody] ProwlarrSettingsModel? request)
        {
            return Ok(_prowlarrSyncService.SaveSettings(request ?? new ProwlarrSettingsModel()));
        }

        [HttpPost("test")]
        [Consumes("application/json")]
        [Produces("application/json")]
        public ActionResult<ProwlarrTestResultModel> TestConnection([FromBody] ProwlarrConnectionRequestModel? request)
        {
            var payload = request ?? new ProwlarrConnectionRequestModel();
            return Ok(_prowlarrSyncService.TestConnection(payload.Url, payload.ApiKey));
        }

        [HttpPost("indexers")]
        [Consumes("application/json")]
        [Produces("application/json")]
        public ActionResult<List<ProwlarrRemoteIndexerModel>> GetRemoteIndexers([FromBody] ProwlarrConnectionRequestModel? request)
        {
            var payload = request ?? new ProwlarrConnectionRequestModel();
            return Ok(_prowlarrSyncService.GetRemoteIndexers(payload.Url, payload.ApiKey));
        }

        [HttpPost("sync")]
        [Consumes("application/json")]
        [Produces("application/json")]
        public ActionResult<ProwlarrSyncResultModel> SyncIndexers([FromBody] ProwlarrSyncRequestModel? request)
        {
            return Ok(_prowlarrSyncService.SyncIndexers(request ?? new ProwlarrSyncRequestModel()));
        }
    }
}
