using Controllarr.Core.Games;
using Controllarr.Core.Platforms;

namespace Controllarr.Core.Notifications.Webhook
{
    public class WebhookGame
    {
        public WebhookGame()
        {
        }

        public WebhookGame(Game game)
        {
            Id = game.Id;
            PlatformId = game.PlatformId;
            RegionNumber = game.RegionNumber;
            Region = RegionHelper.GetRegionName(game.RegionNumber);
            GameNumber = game.GameNumber;
            Title = game.Title;
            Overview = game.Overview;
        }

        public int Id { get; set; }
        public int PlatformId { get; set; }
        public int RegionNumber { get; set; }
        public string Region { get; set; }
        public int GameNumber { get; set; }
        public string Title { get; set; }
        public string Overview { get; set; }
    }
}
