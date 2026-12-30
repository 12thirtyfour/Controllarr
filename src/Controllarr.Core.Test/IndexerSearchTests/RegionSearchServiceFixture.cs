using System.Collections.Generic;
using Controllarr.Core.DecisionEngine;
using Controllarr.Core.Download;
using Controllarr.Core.IndexerSearch;
using Controllarr.Core.MediaFiles.Patching;
using Controllarr.Core.Messaging.Commands;
using Controllarr.Core.MetadataSource.Game;
using Controllarr.Core.Platforms;
using Controllarr.Core.Test.Framework;
using Moq;
using NUnit.Framework;

namespace Controllarr.Core.Test.IndexerSearchTests
{
    [TestFixture]
    public class RegionSearchServiceFixture : CoreTest<RegionSearchService>
    {
        private const int PlatformId = 1;
        private const int RegionNumber = 1;

        [SetUp]
        public void Setup()
        {
            Mocker.GetMock<ISearchForReleases>()
                  .Setup(s => s.EpisodeSearch(It.IsAny<Game>(), It.IsAny<bool>(), false, It.IsAny<Platform>()))
                  .ReturnsAsync(new List<DownloadDecision>());

            Mocker.GetMock<IProcessDownloadDecisions>()
                  .Setup(s => s.ProcessDecisions(It.IsAny<List<DownloadDecision>>()))
                  .ReturnsAsync(new ProcessedDecisions(new List<DownloadDecision>(), new List<DownloadDecision>(), new List<DownloadDecision>()));
        }

        [Test]
        public void should_search_each_monitored_missing_game_item_by_item()
        {
            var missingGame1 = new Game { Id = 1, PlatformId = PlatformId, RegionNumber = RegionNumber, GameNumber = 1, Monitored = true, RomFileId = 0 };
            var missingGame2 = new Game { Id = 2, PlatformId = PlatformId, RegionNumber = RegionNumber, GameNumber = 2, Monitored = true, RomFileId = 0 };
            var existingGame = new Game { Id = 3, PlatformId = PlatformId, RegionNumber = RegionNumber, GameNumber = 3, Monitored = true, RomFileId = 10 };
            var unmonitoredGame = new Game { Id = 4, PlatformId = PlatformId, RegionNumber = RegionNumber, GameNumber = 4, Monitored = false, RomFileId = 0 };

            Mocker.GetMock<IGameService>()
                  .Setup(s => s.GetEpisodesBySeason(PlatformId, RegionNumber))
                  .Returns(new List<Game> { missingGame1, missingGame2, existingGame, unmonitoredGame });

            Subject.Execute(new RegionSearchCommand { PlatformId = PlatformId, RegionNumber = RegionNumber, Trigger = CommandTrigger.Manual });

            Mocker.GetMock<ISearchForReleases>()
                  .Verify(v => v.EpisodeSearch(missingGame1, true, false), Times.Once);

            Mocker.GetMock<ISearchForReleases>()
                  .Verify(v => v.EpisodeSearch(missingGame2, true, false), Times.Once);

            Mocker.GetMock<ISearchForReleases>()
                  .Verify(v => v.EpisodeSearch(existingGame, true, false), Times.Never);

            Mocker.GetMock<ISearchForReleases>()
                  .Verify(v => v.EpisodeSearch(unmonitoredGame, true, false), Times.Never);
        }

        [Test]
        public void should_try_patch_first_for_rom_hacks_region_and_fallback_when_unavailable()
        {
            var series = new Platform { Id = PlatformId, Title = "Super Nintendo", TitleSlug = "snes" };
            var patchedHack = new Game { Id = 11, PlatformId = PlatformId, RegionNumber = GameCatalogProxy.RegionRomHacks, GameNumber = 1, Monitored = true, RomFileId = 0, Title = "SMW Return (Hack)" };
            var fallbackHack = new Game { Id = 12, PlatformId = PlatformId, RegionNumber = GameCatalogProxy.RegionRomHacks, GameNumber = 2, Monitored = true, RomFileId = 0, Title = "Unknown Hack (Hack)" };

            Mocker.GetMock<IPlatformService>()
                  .Setup(s => s.GetSeries(PlatformId))
                  .Returns(series);

            Mocker.GetMock<IGameService>()
                  .Setup(s => s.GetEpisodesBySeason(PlatformId, GameCatalogProxy.RegionRomHacks))
                  .Returns(new List<Game> { patchedHack, fallbackHack });

            Mocker.GetMock<IRomHackAutomationService>()
                  .Setup(p => p.TryAcquirePatchForGame(series, patchedHack, true))
                  .Returns(new RomHackAcquireResult { Success = true, PatchFormat = "BPS" });

            Mocker.GetMock<IRomHackAutomationService>()
                  .Setup(p => p.TryAcquirePatchForGame(series, fallbackHack, true))
                  .Returns(new RomHackAcquireResult { Success = false });

            Subject.Execute(new RegionSearchCommand { PlatformId = PlatformId, RegionNumber = GameCatalogProxy.RegionRomHacks, Trigger = CommandTrigger.Manual });

            Mocker.GetMock<ISearchForReleases>()
                  .Verify(v => v.EpisodeSearch(patchedHack, true, false, series), Times.Never);

            Mocker.GetMock<ISearchForReleases>()
                  .Verify(v => v.EpisodeSearch(fallbackHack, true, false, series), Times.Once);
        }
    }
}
