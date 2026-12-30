using System.Text.RegularExpressions;
using Controllarr.Core.Dat;
using Controllarr.Core.MediaFiles.Patching;
using Controllarr.Core.MetadataSource.Game;
using Controllarr.Http;
using Microsoft.AspNetCore.Mvc;

namespace Controllarr.Api.V5.Games
{
    [V3ApiController("gamemetadata")]
    [V5ApiController("gamemetadata")]
    public class GameMetadataSettingsController : Controller
    {
        private readonly IGameMediaAssetService _gameMediaAssetService;
        private readonly IDatCatalogUpdateService? _datCatalogUpdateService;
        private readonly IRomPatchingService? _romPatchingService;

        public GameMetadataSettingsController(
            IGameMediaAssetService gameMediaAssetService,
            IDatCatalogUpdateService? datCatalogUpdateService = null,
            IRomPatchingService? romPatchingService = null)
        {
            _gameMediaAssetService = gameMediaAssetService;
            _datCatalogUpdateService = datCatalogUpdateService;
            _romPatchingService = romPatchingService;
        }

        [HttpGet("settings")]
        [Produces("application/json")]
        public ActionResult<UnifiedMetadataSettingsModel> GetUnifiedSettings()
        {
            return Ok(_gameMediaAssetService.GetUnifiedSettings());
        }

        [HttpPost("settings")]
        [Consumes("application/json")]
        [Produces("application/json")]
        public ActionResult<UnifiedMetadataSettingsModel> SaveUnifiedSettings([FromBody] UnifiedMetadataSettingsModel? request)
        {
            return Ok(_gameMediaAssetService.SaveUnifiedSettings(request));
        }

        [HttpPost("scrapers/test")]
        [Consumes("application/json")]
        [Produces("application/json")]
        public ActionResult<MetadataScraperTestResultModel> TestScraper([FromBody] MetadataScraperConfigModel? request)
        {
            return Ok(_gameMediaAssetService.TestScraperConnection(request));
        }

        [HttpGet("sources")]
        [Produces("application/json")]
        public ActionResult<MetadataSourceConfigModel> GetSources()
        {
            return Ok(_gameMediaAssetService.GetMetadataSources());
        }

        [HttpPost("sources")]
        [Consumes("application/json")]
        [Produces("application/json")]
        public ActionResult<MetadataSourceConfigModel> SaveSources([FromBody] MetadataSourceConfigModel? request)
        {
            return Ok(_gameMediaAssetService.SaveMetadataSources(request));
        }

        [HttpGet("assets")]
        [Produces("application/json")]
        public ActionResult<GameMediaAssetSettingsModel> GetAssets()
        {
            return Ok(_gameMediaAssetService.GetMediaAssetSettings());
        }

        [HttpPost("assets")]
        [Consumes("application/json")]
        [Produces("application/json")]
        public ActionResult<GameMediaAssetSettingsModel> SaveAssets([FromBody] GameMediaAssetSettingsModel? request)
        {
            return Ok(_gameMediaAssetService.SaveMediaAssetSettings(request));
        }

        [HttpGet("dats")]
        [Produces("application/json")]
        public ActionResult<List<DatFile>> GetDats()
        {
            return Ok(_gameMediaAssetService.GetDatFiles());
        }

        [HttpGet("dats/matrix")]
        [Produces("application/json")]
        public ActionResult<DatVerificationMatrixModel> GetDatVerificationMatrix()
        {
            return Ok(_gameMediaAssetService.GetDatVerificationMatrix());
        }

        [HttpGet("dats/entries")]
        [Produces("application/json")]
        public ActionResult<List<DatVerificationEntrySampleModel>> GetDatVerificationEntries(
            [FromQuery] string? platformKey,
            [FromQuery] string? query = null,
            [FromQuery] int limit = 50)
        {
            return Ok(_gameMediaAssetService.GetDatVerificationEntries(platformKey ?? string.Empty, query, limit));
        }

        [HttpPost("dats/import")]
        [Consumes("application/json")]
        [Produces("application/json")]
        public ActionResult<DatImportResultModel> ImportDat([FromBody] DatImportRequestModel? request)
        {
            return Ok(_gameMediaAssetService.ImportDatOrSmdb(request));
        }

        [HttpPost("dats/sync")]
        [Produces("application/json")]
        public ActionResult<DatCatalogSyncResultModel> SyncOnlineDatCatalogs()
        {
            return Ok(_datCatalogUpdateService?.SyncLibraryDatCatalogs() ?? new DatCatalogSyncResultModel());
        }

        [HttpPost("patches/inspect")]
        [Consumes("application/json")]
        [Produces("application/json")]
        public ActionResult<RomPatchInspectResultModel> InspectRomPatch([FromBody] RomPatchRequestModel? request)
        {
            if (_romPatchingService == null)
            {
                return Ok(new RomPatchInspectResultModel
                {
                    Success = false,
                    Message = "ROM patching service is unavailable."
                });
            }

            return Ok(_romPatchingService.InspectPatch(request));
        }

        [HttpPost("patches/apply")]
        [Consumes("application/json")]
        [Produces("application/json")]
        public ActionResult<RomPatchResultModel> ApplyRomPatch([FromBody] RomPatchRequestModel? request)
        {
            if (_romPatchingService == null)
            {
                return Ok(new RomPatchResultModel
                {
                    Success = false,
                    Message = "ROM patching service is unavailable."
                });
            }

            return Ok(_romPatchingService.ApplyPatchToLibrary(request));
        }

        [HttpGet("patches/download/{token}")]
        public IActionResult DownloadPatchedRom([FromRoute] string token)
        {
            if (string.IsNullOrWhiteSpace(token) || !Regex.IsMatch(token, "^[0-9a-fA-F]{32}$"))
            {
                return BadRequest();
            }

            if (_romPatchingService == null)
            {
                return NotFound();
            }

            var stream = _romPatchingService.TryOpenPatchedDownload(token, out var fileName);
            if (stream == null)
            {
                return NotFound();
            }

            return File(stream, "application/octet-stream", fileName);
        }

        [HttpGet("game/{gameId:int}")]
        [Produces("application/json")]
        public ActionResult<GameMediaMetadataModel> GetGameMediaMetadata([FromRoute] int gameId)
        {
            return Ok(_gameMediaAssetService.GetGameMediaMetadata(gameId));
        }

        [HttpGet("game/{gameId:int}/asset/{assetType}")]
        public IActionResult GetGameMediaAsset([FromRoute] int gameId, [FromRoute] string assetType)
        {
            var stream = _gameMediaAssetService.OpenGameMediaAssetStream(gameId, assetType, out var contentType);
            if (stream == null)
            {
                return NotFound();
            }

            return File(stream, contentType, enableRangeProcessing: true);
        }
    }
}
