using Controllarr.Core.Games.RetroAchievements;
using Controllarr.Http;
using Microsoft.AspNetCore.Mvc;

namespace Controllarr.Api.V5.Games
{
    public class RetroAchievementsCredentialsResource
    {
        public string Username { get; set; } = string.Empty;
        public string WebApiKey { get; set; } = string.Empty;
    }

    public class RetroAchievementsProgressRequestResource
    {
        public string Username { get; set; } = string.Empty;
        public string GameTitle { get; set; } = string.Empty;
        public string ConsoleName { get; set; } = string.Empty;
        public string RomMd5Hash { get; set; } = string.Empty;
        public List<RetroAchievementBadge> Badges { get; set; } = new List<RetroAchievementBadge>();
    }

    [V3ApiController("retroachievements")]
    [V5ApiController("retroachievements")]
    public class RetroAchievementsController : Controller
    {
        private readonly IRetroAchievementsService _retroAchievementsService;

        public RetroAchievementsController(IRetroAchievementsService retroAchievementsService)
        {
            _retroAchievementsService = retroAchievementsService;
        }

        [HttpGet("credentials")]
        [Produces("application/json")]
        public ActionResult<RetroAchievementsCredentialsResource> GetSavedCredentials()
        {
            var saved = _retroAchievementsService.GetSavedCredentials();
            return Ok(new RetroAchievementsCredentialsResource
            {
                Username = saved?.Username ?? string.Empty,
                WebApiKey = saved?.WebApiKey ?? string.Empty
            });
        }

        [HttpPost("credentials")]
        [Consumes("application/json")]
        [Produces("application/json")]
        public ActionResult<bool> ValidateCredentials([FromBody] RetroAchievementsCredentialsResource? resource)
        {
            if (resource == null)
            {
                return BadRequest();
            }

            var isValid = _retroAchievementsService.ValidateCredentials(resource.Username, resource.WebApiKey);
            return Ok(isValid);
        }

        [HttpGet("library")]
        [Produces("application/json")]
        public ActionResult<List<RetroAchievementsGameProgress>> GetLibraryProgress(
            [FromQuery] string? username = null,
            [FromQuery] string? webApiKey = null,
            [FromQuery] string? console = null)
        {
            var results = _retroAchievementsService.GetUserLibraryProgress(username, webApiKey, console);
            return Ok(results);
        }

        [HttpPost("progress")]
        [Consumes("application/json")]
        [Produces("application/json")]
        public ActionResult<RetroAchievementsGameProgress> GetMasteryProgress([FromBody] RetroAchievementsProgressRequestResource? request)
        {
            if (request == null)
            {
                return BadRequest();
            }

            var progress = _retroAchievementsService.CalculateMasteryProgress(
                request.Username,
                request.GameTitle,
                request.RomMd5Hash,
                request.Badges,
                request.ConsoleName);

            return Ok(progress);
        }
    }
}
