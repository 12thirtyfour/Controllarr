using System.Collections.Generic;
using System.Linq;
using Controllarr.Core.Configuration;
using Controllarr.Core.Configuration.Events;
using Controllarr.Core.Messaging.Events;
using NLog;

namespace Controllarr.Core.Platforms
{
    public class HiddenRegionsEnforcementService : IHandle<ConfigSavedEvent>
    {
        private readonly IConfigService _configService;
        private readonly IPlatformService _platformService;
        private readonly IGameService _gameService;
        private readonly Logger _logger;

        public HiddenRegionsEnforcementService(
            IConfigService configService,
            IPlatformService platformService,
            IGameService gameService,
            Logger logger)
        {
            _configService = configService;
            _platformService = platformService;
            _gameService = gameService;
            _logger = logger;
        }

        public void Handle(ConfigSavedEvent message)
        {
            var hiddenRegions = HiddenRegionsHelper.ParseHiddenRegions(_configService?.HiddenRegions);
            if (hiddenRegions.Count == 0)
            {
                return;
            }

            var platforms = _platformService.GetAllSeries() ?? new List<Platform>();
            var unmonitoredRegionsCount = 0;
            var unmonitoredGamesCount = 0;

            foreach (var platform in platforms)
            {
                var seasonChanged = false;
                if (platform.Seasons != null)
                {
                    foreach (var season in platform.Seasons)
                    {
                        if (season.Monitored && hiddenRegions.Contains(season.RegionNumber))
                        {
                            season.Monitored = false;
                            seasonChanged = true;
                            unmonitoredRegionsCount++;
                        }
                    }
                }

                var games = _gameService.GetEpisodeBySeries(platform.Id) ?? new List<Game>();
                var gamesToUnmonitor = games
                    .Where(g => g.Monitored && hiddenRegions.Contains(g.RegionNumber))
                    .ToList();

                if (gamesToUnmonitor.Count > 0)
                {
                    foreach (var game in gamesToUnmonitor)
                    {
                        game.Monitored = false;
                    }

                    _gameService.UpdateEpisodes(gamesToUnmonitor);
                    unmonitoredGamesCount += gamesToUnmonitor.Count;
                }

                if (seasonChanged)
                {
                    _platformService.UpdateSeries(platform, updateEpisodesToMatchSeason: false, publishUpdatedEvent: true);
                }
            }

            if (unmonitoredRegionsCount > 0 || unmonitoredGamesCount > 0)
            {
                _logger.Info(
                    "Enforced hidden regions: unmonitored {0} region(s) and {1} game(s).",
                    unmonitoredRegionsCount,
                    unmonitoredGamesCount);
            }
        }
    }
}
