using System.Collections.Generic;
using System.Linq;
using Controllarr.Common.Cache;
using Controllarr.Core.Configuration;
using Controllarr.Core.Configuration.Events;
using Controllarr.Core.Games;
using Controllarr.Core.Messaging.Commands;
using Controllarr.Core.Messaging.Events;
using Controllarr.Core.MetadataSource.Game;
using Controllarr.Core.Platforms;
using FluentAssertions;
using Moq;
using NLog;
using NUnit.Framework;

namespace Controllarr.Core.Test.Platforms
{
    [TestFixture]
    public class HiddenRegionsMonitoringFixture
    {
        private static Logger TestLogger => LogManager.GetLogger(nameof(HiddenRegionsMonitoringFixture));

        [Test]
        public void enforcement_service_should_unmonitor_hidden_regions_and_games_only()
        {
            var config = new Mock<IConfigService>();
            config.Setup(c => c.HiddenRegions).Returns("3,6");

            var usSeason = new Region { SeasonNumber = GameCatalogProxy.RegionUsa, Monitored = true };
            var jpSeason = new Region { SeasonNumber = GameCatalogProxy.RegionJapan, Monitored = true };
            var hackSeason = new Region { SeasonNumber = GameCatalogProxy.RegionRomHacks, Monitored = true };
            var platform = new Platform
            {
                Id = 1,
                Title = "SNES",
                Monitored = true,
                Seasons = new List<Region> { usSeason, jpSeason, hackSeason }
            };

            var usGame = new Game { Id = 10, PlatformId = 1, RegionNumber = GameCatalogProxy.RegionUsa, Monitored = true };
            var jpGame = new Game { Id = 11, PlatformId = 1, RegionNumber = GameCatalogProxy.RegionJapan, Monitored = true };
            var hackGame = new Game { Id = 12, PlatformId = 1, RegionNumber = GameCatalogProxy.RegionRomHacks, Monitored = true };

            var platformService = new Mock<IPlatformService>();
            platformService.Setup(s => s.GetAllSeries()).Returns(new List<Platform> { platform });

            var gameService = new Mock<IGameService>();
            gameService.Setup(s => s.GetEpisodeBySeries(1)).Returns(new List<Game> { usGame, jpGame, hackGame });

            var service = new HiddenRegionsEnforcementService(config.Object, platformService.Object, gameService.Object, TestLogger);
            service.Handle(new ConfigSavedEvent());

            usSeason.Monitored.Should().BeTrue();
            jpSeason.Monitored.Should().BeFalse();
            hackSeason.Monitored.Should().BeFalse();

            usGame.Monitored.Should().BeTrue();
            jpGame.Monitored.Should().BeFalse();
            hackGame.Monitored.Should().BeFalse();

            gameService.Verify(s => s.UpdateEpisodes(It.Is<List<Game>>(list => list.Count == 2 && list.Contains(jpGame) && list.Contains(hackGame))), Times.Once);
            platformService.Verify(s => s.UpdateSeries(platform, false, true), Times.Once);
        }

        [Test]
        public void platform_service_should_not_monitor_hidden_regions_on_platform_enable_or_ensure()
        {
            var config = new Mock<IConfigService>();
            config.Setup(c => c.HiddenRegions).Returns("3");

            var stored = new Platform
            {
                Id = 5,
                Title = "NES",
                Monitored = false,
                Seasons = new List<Region>
                {
                    new Region { SeasonNumber = GameCatalogProxy.RegionUsa, Monitored = false },
                    new Region { SeasonNumber = GameCatalogProxy.RegionJapan, Monitored = false }
                }
            };

            var updated = new Platform
            {
                Id = 5,
                Title = "NES",
                Monitored = true,
                CollectionStrategy = CollectionStrategy.Preservationist,
                Seasons = new List<Region>
                {
                    new Region { SeasonNumber = GameCatalogProxy.RegionUsa, Monitored = true },
                    new Region { SeasonNumber = GameCatalogProxy.RegionJapan, Monitored = true }
                }
            };

            var repo = new Mock<ISeriesRepository>();
            repo.Setup(r => r.Get(5)).Returns(stored);
            repo.Setup(r => r.Update(It.IsAny<Platform>())).Returns<Platform>(p => p);

            var gameService = new Mock<IGameService>();
            gameService.Setup(g => g.GetEpisodeBySeries(5)).Returns(new List<Game>());

            var service = new PlatformService(
                repo.Object,
                new Mock<IEventAggregator>().Object,
                gameService.Object,
                new Mock<IBuildSeriesPaths>().Object,
                new Mock<IManageCommandQueue>().Object,
                TestLogger,
                config.Object);

            service.UpdateSeries(updated);

            updated.Seasons.Single(s => s.SeasonNumber == GameCatalogProxy.RegionUsa).Monitored.Should().BeTrue();
            updated.Seasons.Single(s => s.SeasonNumber == GameCatalogProxy.RegionJapan).Monitored.Should().BeFalse();
            gameService.Verify(g => g.SetEpisodeMonitoredBySeason(5, GameCatalogProxy.RegionJapan, true), Times.Never);
            gameService.Verify(g => g.SetEpisodeMonitoredBySeason(5, GameCatalogProxy.RegionJapan, false), Times.Once);

            stored.Monitored = false;
            stored.Seasons.Single(s => s.SeasonNumber == GameCatalogProxy.RegionJapan).Monitored = false;
            service.EnsureMonitoredForGames(new[] { new Game { PlatformId = 5, RegionNumber = GameCatalogProxy.RegionJapan } });
            stored.Monitored.Should().BeFalse();
            stored.Seasons.Single(s => s.SeasonNumber == GameCatalogProxy.RegionJapan).Monitored.Should().BeFalse();
        }

        [Test]
        public void game_monitored_service_should_keep_hidden_regions_unmonitored_for_monitor_all()
        {
            var config = new Mock<IConfigService>();
            config.Setup(c => c.HiddenRegions).Returns("3,6");

            var platform = new Platform
            {
                Id = 2,
                CatalogId = 1005,
                Title = "SNES",
                CollectionStrategy = CollectionStrategy.Preservationist,
                Seasons = new List<Region>
                {
                    new Region { SeasonNumber = GameCatalogProxy.RegionUsa, Monitored = false },
                    new Region { SeasonNumber = GameCatalogProxy.RegionJapan, Monitored = true },
                    new Region { SeasonNumber = GameCatalogProxy.RegionRomHacks, Monitored = true }
                }
            };

            var games = new List<Game>
            {
                new Game { Id = 1, PlatformId = 2, RegionNumber = GameCatalogProxy.RegionUsa, Title = "Game A" },
                new Game { Id = 2, PlatformId = 2, RegionNumber = GameCatalogProxy.RegionJapan, Title = "Game B" },
                new Game { Id = 3, PlatformId = 2, RegionNumber = GameCatalogProxy.RegionRomHacks, Title = "Hack C" }
            };

            var gameService = new Mock<IGameService>();
            gameService.Setup(g => g.SetEpisodeMonitoredBySeries(2, MonitorTypes.All, It.IsAny<int>(), It.IsAny<int>()))
                .Returns(new List<int> { 1, 3, 6 });
            gameService.Setup(g => g.GetEpisodeBySeries(2)).Returns(games);

            var service = new GameMonitoredService(
                new Mock<IPlatformService>().Object,
                gameService.Object,
                new Mock<IGameCatalogService>().Object,
                TestLogger,
                config.Object);

            service.SetGameMonitoredStatus(platform, new MonitoringOptions { Monitor = MonitorTypes.All });

            platform.Seasons.Single(s => s.SeasonNumber == GameCatalogProxy.RegionUsa).Monitored.Should().BeTrue();
            platform.Seasons.Single(s => s.SeasonNumber == GameCatalogProxy.RegionJapan).Monitored.Should().BeFalse();
            platform.Seasons.Single(s => s.SeasonNumber == GameCatalogProxy.RegionRomHacks).Monitored.Should().BeFalse();

            games.Single(g => g.Id == 1).Monitored.Should().BeTrue();
            games.Single(g => g.Id == 2).Monitored.Should().BeFalse();
            games.Single(g => g.Id == 3).Monitored.Should().BeFalse();
        }

        [Test]
        public void game_service_should_refuse_to_monitor_hidden_region_games()
        {
            var config = new Mock<IConfigService>();
            config.Setup(c => c.HiddenRegions).Returns("3");

            var hiddenGame = new Game { Id = 20, PlatformId = 1, RegionNumber = GameCatalogProxy.RegionJapan, Monitored = false };
            var visibleGame = new Game { Id = 21, PlatformId = 1, RegionNumber = GameCatalogProxy.RegionUsa, Monitored = false };

            var repo = new Mock<IEpisodeRepository>();
            repo.Setup(r => r.Get(20)).Returns(hiddenGame);
            repo.Setup(r => r.Get(It.IsAny<IEnumerable<int>>())).Returns(new List<Game> { hiddenGame, visibleGame });

            var service = new GameService(repo.Object, config.Object, new CacheManager(), TestLogger);

            service.SetEpisodeMonitored(20, true);
            repo.Verify(r => r.SetMonitoredFlat(hiddenGame, false), Times.Once);

            service.SetMonitored(new[] { 20, 21 }, true);
            repo.Verify(r => r.SetMonitored(It.Is<IEnumerable<int>>(ids => ids.SequenceEqual(new[] { 21 })), true), Times.Once);

            service.SetEpisodeMonitoredBySeason(1, GameCatalogProxy.RegionJapan, true);
            repo.Verify(r => r.SetMonitoredBySeason(1, GameCatalogProxy.RegionJapan, false), Times.Once);
        }

        [Test]
        public void refresh_game_service_should_keep_new_and_existing_hidden_region_games_unmonitored()
        {
            var config = new Mock<IConfigService>();
            config.Setup(c => c.HiddenRegions).Returns("3");

            var platform = new Platform
            {
                Id = 7,
                Title = "SNES",
                CollectionStrategy = CollectionStrategy.Preservationist,
                AddOptions = new AddPlatformOptions { Monitor = MonitorTypes.All },
                Seasons = new List<Region>
                {
                    new Region { SeasonNumber = GameCatalogProxy.RegionUsa, Monitored = true },
                    new Region { SeasonNumber = GameCatalogProxy.RegionJapan, Monitored = true }
                }
            };

            var existingHidden = new Game
            {
                Id = 100,
                CatalogId = 9001,
                PlatformId = 7,
                RegionNumber = GameCatalogProxy.RegionJapan,
                GameNumber = 1,
                Title = "Existing JP Game",
                Monitored = true
            };

            var remoteGames = new List<Game>
            {
                new Game { CatalogId = 9001, RegionNumber = GameCatalogProxy.RegionJapan, GameNumber = 1, Title = "Existing JP Game" },
                new Game { CatalogId = 9002, RegionNumber = GameCatalogProxy.RegionJapan, GameNumber = 2, Title = "New JP Game" },
                new Game { CatalogId = 9003, RegionNumber = GameCatalogProxy.RegionUsa, GameNumber = 1, Title = "New US Game" }
            };

            List<Game> updated = null;
            List<Game> inserted = null;
            var gameService = new Mock<IGameService>();
            gameService.Setup(g => g.GetEpisodeBySeries(7)).Returns(new List<Game> { existingHidden });
            gameService.Setup(g => g.UpdateMany(It.IsAny<List<Game>>())).Callback<List<Game>>(l => updated = l);
            gameService.Setup(g => g.InsertMany(It.IsAny<List<Game>>())).Callback<List<Game>>(l => inserted = l);

            var service = new RefreshGameService(
                gameService.Object,
                new Mock<IEventAggregator>().Object,
                TestLogger,
                config.Object);

            service.RefreshGameInfo(platform, remoteGames);

            updated.Should().NotBeNull();
            updated.Single(g => g.CatalogId == 9001).Monitored.Should().BeFalse();

            inserted.Should().NotBeNull();
            inserted.Single(g => g.CatalogId == 9002).Monitored.Should().BeFalse();
            inserted.Single(g => g.CatalogId == 9003).Monitored.Should().BeTrue();
        }
    }
}
