using System;
using System.Collections.Generic;
using System.Threading;
using Controllarr.Core.Datastore;
using Controllarr.Core.DecisionEngine;
using Controllarr.Core.Download;
using Controllarr.Core.IndexerSearch;
using Controllarr.Core.MediaFiles.Patching;
using Controllarr.Core.Messaging.Commands;
using Controllarr.Core.MetadataSource.Game;
using Controllarr.Core.Platforms;
using Controllarr.Core.ProgressMessaging;
using Controllarr.Core.Queue;
using Controllarr.Core.Test.Framework;
using FluentAssertions;
using Moq;
using NUnit.Framework;

namespace Controllarr.Core.Test.IndexerSearchTests
{
    [TestFixture]
    public class GameSearchServiceFixture : CoreTest<GameSearchService>
    {
        private const int PlatformId = 1;

        [SetUp]
        public void Setup()
        {
            Mocker.GetMock<ISearchForReleases>()
                  .Setup(s => s.EpisodeSearch(It.IsAny<Game>(), It.IsAny<bool>(), false, It.IsAny<Platform>()))
                  .ReturnsAsync(new List<DownloadDecision>());

            Mocker.GetMock<ISearchForReleases>()
                  .Setup(s => s.EpisodeSearch(It.IsAny<int>(), It.IsAny<bool>(), false))
                  .ReturnsAsync(new List<DownloadDecision>());

            Mocker.GetMock<IProcessDownloadDecisions>()
                  .Setup(s => s.ProcessDecisions(It.IsAny<List<DownloadDecision>>()))
                  .ReturnsAsync(new ProcessedDecisions(new List<DownloadDecision>(), new List<DownloadDecision>(), new List<DownloadDecision>()));

            Mocker.GetMock<IQueueService>()
                  .Setup(s => s.GetQueue())
                  .Returns(new List<Controllarr.Core.Queue.Queue>());
        }

        [Test]
        public void should_search_bulk_missing_games_item_by_item()
        {
            var game1 = new Game { Id = 101, PlatformId = PlatformId, RegionNumber = 1, GameNumber = 1, Monitored = true, RomFileId = 0 };
            var game2 = new Game { Id = 102, PlatformId = PlatformId, RegionNumber = 1, GameNumber = 2, Monitored = true, RomFileId = 0 };

            Mocker.GetMock<IGameService>()
                  .Setup(s => s.GetEpisodeBySeries(PlatformId))
                  .Returns(new List<Game> { game1, game2 });

            Subject.Execute(new MissingGameSearchCommand(PlatformId) { Trigger = CommandTrigger.Manual });

            Mocker.GetMock<ISearchForReleases>()
                  .Verify(v => v.EpisodeSearch(game1, true, false), Times.Once);

            Mocker.GetMock<ISearchForReleases>()
                  .Verify(v => v.EpisodeSearch(game2, true, false), Times.Once);

            Mocker.GetMock<ISearchForReleases>()
                  .Verify(v => v.SeasonSearch(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<List<Game>>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<bool>()), Times.Never);

            Mocker.GetMock<IRomHackAutomationService>()
                  .Verify(v => v.TryAcquirePatchForGame(It.IsAny<Platform>(), It.IsAny<Game>(), It.IsAny<bool>()), Times.Never);
        }

        [Test]
        public void should_search_game_by_ids()
        {
            var game1 = new Game { Id = 1, PlatformId = PlatformId, Title = "Game 1", RomFileId = 0 };
            var game2 = new Game { Id = 2, PlatformId = PlatformId, Title = "Game 2", RomFileId = 0 };

            Mocker.GetMock<IGameService>()
                  .Setup(e => e.GetEpisodes(It.IsAny<IEnumerable<int>>()))
                  .Returns(new List<Game> { game1, game2 });

            var command = new GameSearchCommand(new List<int> { 1, 2 }) { Trigger = CommandTrigger.Manual };

            Subject.Execute(command);

            Mocker.GetMock<ISearchForReleases>()
                  .Verify(v => v.EpisodeSearch(1, true, false), Times.Once);

            Mocker.GetMock<ISearchForReleases>()
                  .Verify(v => v.EpisodeSearch(2, true, false), Times.Once);
        }

        [Test]
        public void should_use_patch_first_acquisition_for_rom_hack_and_skip_indexer_on_success()
        {
            var series = new Platform { Id = PlatformId, Title = "Game Boy Advance", TitleSlug = "gba" };
            var hackGame = new Game
            {
                Id = 601,
                PlatformId = PlatformId,
                RegionNumber = GameCatalogProxy.RegionRomHacks,
                Title = "Pokemon Orange Islands (Hack)"
            };

            Mocker.GetMock<IPlatformService>()
                  .Setup(s => s.GetSeries(PlatformId))
                  .Returns(series);

            Mocker.GetMock<IGameService>()
                  .Setup(e => e.GetEpisodes(It.IsAny<IEnumerable<int>>()))
                  .Returns(new List<Game> { hackGame });

            Mocker.GetMock<IRomHackAutomationService>()
                  .Setup(p => p.TryAcquirePatchForGame(series, hackGame, true))
                  .Returns(new RomHackAcquireResult
                  {
                      Success = true,
                      PatchFormat = "BPS",
                      Message = "Patched and imported."
                  });

            Subject.Execute(new GameSearchCommand(new List<int> { 601 }) { Trigger = CommandTrigger.Manual });

            Mocker.GetMock<IRomHackAutomationService>()
                  .Verify(p => p.TryAcquirePatchForGame(series, hackGame, true), Times.Once);

            Mocker.GetMock<ISearchForReleases>()
                  .Verify(v => v.EpisodeSearch(601, true, false), Times.Never);
        }

        [Test]
        public void should_fallback_to_indexer_search_when_rom_hack_patch_acquisition_fails()
        {
            var series = new Platform { Id = PlatformId, Title = "Game Boy Advance", TitleSlug = "gba" };
            var hackGame = new Game
            {
                Id = 602,
                PlatformId = PlatformId,
                RegionNumber = GameCatalogProxy.RegionRomHacks,
                Title = "Pokemon Glazed (Hack)"
            };

            Mocker.GetMock<IPlatformService>()
                  .Setup(s => s.GetSeries(PlatformId))
                  .Returns(series);

            Mocker.GetMock<IGameService>()
                  .Setup(e => e.GetEpisodes(It.IsAny<IEnumerable<int>>()))
                  .Returns(new List<Game> { hackGame });

            Mocker.GetMock<IRomHackAutomationService>()
                  .Setup(p => p.TryAcquirePatchForGame(series, hackGame, true))
                  .Returns(new RomHackAcquireResult
                  {
                      Success = false,
                      Message = "No matching patch found."
                  });

            Subject.Execute(new GameSearchCommand(new List<int> { 602 }) { Trigger = CommandTrigger.Manual });

            Mocker.GetMock<IRomHackAutomationService>()
                  .Verify(p => p.TryAcquirePatchForGame(series, hackGame, true), Times.Once);

            Mocker.GetMock<ISearchForReleases>()
                  .Verify(v => v.EpisodeSearch(602, true, false), Times.Once);
        }

        [Test]
        public void should_skip_missing_search_for_games_when_platform_collection_is_in_queue()
        {
            var series = new Platform { Id = PlatformId, Title = "Super Nintendo", TitleSlug = "snes", Monitored = true };
            var missingGame = new Game { Id = 701, PlatformId = PlatformId, RegionNumber = 1, Title = "Super Metroid", Monitored = true };

            Mocker.GetMock<IGameService>()
                  .Setup(e => e.GetEpisodeBySeries(PlatformId))
                  .Returns(new List<Game> { missingGame });

            Mocker.GetMock<IQueueService>()
                  .Setup(q => q.GetQueue())
                  .Returns(new List<Controllarr.Core.Queue.Queue>
                  {
                      new Controllarr.Core.Queue.Queue
                      {
                          Series = series,
                          Title = "SNES USA 1G1R Collection",
                          TrackedDownloadState = Controllarr.Core.Download.TrackedDownloads.TrackedDownloadState.Downloading,
                          RemoteGame = new Controllarr.Core.Parser.Model.RemoteGame
                          {
                              Series = series,
                              ParsedGameInfo = new Controllarr.Core.Parser.Model.ParsedGameInfo { FullSeason = true }
                          }
                      }
                  });

            Subject.Execute(new MissingGameSearchCommand(PlatformId));

            Mocker.GetMock<ISearchForReleases>()
                  .Verify(v => v.EpisodeSearch(It.IsAny<Game>(), It.IsAny<bool>(), It.IsAny<bool>()), Times.Never);
        }

        [Test]
        public void should_skip_deleted_game_id_during_game_search_command()
        {
            var existingGame = new Game { Id = 562828, PlatformId = PlatformId, Title = "Existing Game" };

            Mocker.GetMock<IGameService>()
                  .Setup(e => e.GetEpisodes(It.IsAny<IEnumerable<int>>()))
                  .Returns(new List<Game> { existingGame });

            Subject.Execute(new GameSearchCommand(new List<int> { 562827, 562828 }));

            Mocker.GetMock<ISearchForReleases>()
                  .Verify(v => v.EpisodeSearch(562827, It.IsAny<bool>(), false), Times.Never);
            Mocker.GetMock<ISearchForReleases>()
                  .Verify(v => v.EpisodeSearch(562828, It.IsAny<bool>(), false), Times.Once);
        }

        [Test]
        public void should_prioritize_retail_regions_before_translations_homebrew_and_rom_hacks()
        {
            var searchOrder = new List<int>();
            var romHack = new Game { Id = 1, PlatformId = PlatformId, RegionNumber = GameCatalogProxy.RegionRomHacks, Monitored = true, RomFileId = 0 };
            var homebrew = new Game { Id = 2, PlatformId = PlatformId, RegionNumber = GameCatalogProxy.RegionAftermarketAndHomebrew, Monitored = true, RomFileId = 0 };
            var translation = new Game { Id = 3, PlatformId = PlatformId, RegionNumber = GameCatalogProxy.RegionTranslations, Monitored = true, RomFileId = 0 };
            var retailUsa = new Game { Id = 4, PlatformId = PlatformId, RegionNumber = GameCatalogProxy.RegionUsa, Monitored = true, RomFileId = 0 };

            Mocker.GetMock<IGameService>()
                  .Setup(s => s.GetEpisodeBySeries(PlatformId))
                  .Returns(new List<Game> { romHack, homebrew, translation, retailUsa });

            Mocker.GetMock<ISearchForReleases>()
                  .Setup(s => s.EpisodeSearch(It.IsAny<Game>(), It.IsAny<bool>(), false, It.IsAny<Platform>()))
                  .Callback<Game, bool, bool, Platform>((g, _, _, _) => searchOrder.Add(g.Id))
                  .ReturnsAsync(new List<DownloadDecision>());

            Subject.Execute(new MissingGameSearchCommand(PlatformId) { Trigger = CommandTrigger.Manual });

            searchOrder.Should().ContainInOrder(4, 3, 2, 1);
        }

        [Test]
        public void should_skip_already_imported_game_in_game_search_command()
        {
            var importedGame = new Game { Id = 701, PlatformId = PlatformId, Title = "Super Mario Bros.", RomFileId = 42 };
            var missingGame = new Game { Id = 702, PlatformId = PlatformId, Title = "The Legend of Zelda", RomFileId = 0 };

            Mocker.GetMock<IGameService>()
                  .Setup(s => s.GetEpisodes(It.IsAny<IEnumerable<int>>()))
                  .Returns(new List<Game> { importedGame, missingGame });

            Subject.Execute(new GameSearchCommand(new List<int> { 701, 702 }) { Trigger = CommandTrigger.Manual });

            Mocker.GetMock<ISearchForReleases>()
                  .Verify(v => v.EpisodeSearch(701, It.IsAny<bool>(), false), Times.Never);
            Mocker.GetMock<ISearchForReleases>()
                  .Verify(v => v.EpisodeSearch(702, It.IsAny<bool>(), false), Times.Once);
        }

        [Test]
        public void should_deduplicate_identical_normalized_titles_within_same_bulk_search_batch()
        {
            var game1 = new Game { Id = 801, PlatformId = PlatformId, RegionNumber = GameCatalogProxy.RegionUsa, Title = "Bart Simpson's - Escape From Camp Deadly", Monitored = true, RomFileId = 0 };
            var game2 = new Game { Id = 802, PlatformId = PlatformId, RegionNumber = GameCatalogProxy.RegionUsa, Title = "Bart Simpson's Escape from Camp Deadly", Monitored = true, RomFileId = 0 };
            var gameEur = new Game { Id = 803, PlatformId = PlatformId, RegionNumber = GameCatalogProxy.RegionEurope, Title = "Bart Simpson's Escape from Camp Deadly", Monitored = true, RomFileId = 0 };

            Mocker.GetMock<IGameService>()
                  .Setup(s => s.GetEpisodeBySeries(PlatformId))
                  .Returns(new List<Game> { game1, game2, gameEur });

            Subject.Execute(new MissingGameSearchCommand(PlatformId) { Trigger = CommandTrigger.Manual });

            Mocker.GetMock<ISearchForReleases>()
                  .Verify(v => v.EpisodeSearch(game1, true, false), Times.Once);
            Mocker.GetMock<ISearchForReleases>()
                  .Verify(v => v.EpisodeSearch(game2, true, false), Times.Never);
            Mocker.GetMock<ISearchForReleases>()
                  .Verify(v => v.EpisodeSearch(gameEur, true, false), Times.Once);
        }

        [Test]
        public void should_reuse_loaded_platform_across_bulk_episode_searches()
        {
            var series = new Platform { Id = PlatformId, Title = "Super Nintendo", TitleSlug = "snes" };
            var game1 = new Game { Id = 901, PlatformId = PlatformId, RegionNumber = GameCatalogProxy.RegionUsa, Title = "Chrono Trigger", Monitored = true, RomFileId = 0 };
            var game2 = new Game { Id = 902, PlatformId = PlatformId, RegionNumber = GameCatalogProxy.RegionUsa, Title = "EarthBound", Monitored = true, RomFileId = 0 };

            Mocker.GetMock<IPlatformService>()
                  .Setup(s => s.GetSeries(PlatformId))
                  .Returns(series);

            Mocker.GetMock<IGameService>()
                  .Setup(s => s.GetEpisodeBySeries(PlatformId))
                  .Returns(new List<Game> { game1, game2 });

            Subject.Execute(new MissingGameSearchCommand(PlatformId) { Trigger = CommandTrigger.Manual });

            Mocker.GetMock<IPlatformService>()
                  .Verify(s => s.GetSeries(PlatformId), Times.Once);
            Mocker.GetMock<ISearchForReleases>()
                  .Verify(v => v.EpisodeSearch(game1, true, false, series), Times.Once);
            Mocker.GetMock<ISearchForReleases>()
                  .Verify(v => v.EpisodeSearch(game2, true, false, series), Times.Once);
        }

        [Test]
        public void should_stop_missing_game_search_when_cancellation_is_requested()
        {
            var game1 = new Game { Id = 1001, PlatformId = PlatformId, RegionNumber = 1, GameNumber = 1, Title = "First Game", Monitored = true, RomFileId = 0 };
            var game2 = new Game { Id = 1002, PlatformId = PlatformId, RegionNumber = 1, GameNumber = 2, Title = "Second Game", Monitored = true, RomFileId = 0 };

            Mocker.GetMock<IGameService>()
                  .Setup(s => s.GetEpisodeBySeries(PlatformId))
                  .Returns(new List<Game> { game1, game2 });

            using var cts = new CancellationTokenSource();
            Mocker.GetMock<ISearchForReleases>()
                  .Setup(s => s.EpisodeSearch(game1, true, false, It.IsAny<Platform>()))
                  .Callback(() => cts.Cancel())
                  .ReturnsAsync(new List<DownloadDecision>());

            ProgressMessageContext.CancellationToken = cts.Token;

            try
            {
                Assert.Throws<OperationCanceledException>(() =>
                    Subject.Execute(new MissingGameSearchCommand(PlatformId) { Trigger = CommandTrigger.Manual }));
            }
            finally
            {
                ProgressMessageContext.CancellationToken = CancellationToken.None;
            }

            Mocker.GetMock<ISearchForReleases>()
                  .Verify(v => v.EpisodeSearch(game1, true, false, It.IsAny<Platform>()), Times.Once);
            Mocker.GetMock<ISearchForReleases>()
                  .Verify(v => v.EpisodeSearch(game2, true, false, It.IsAny<Platform>()), Times.Never);
        }

        [Test]
        public void should_skip_unmonitored_season_in_missing_game_search_for_platform()
        {
            var series = new Platform
            {
                Id = PlatformId,
                Title = "SNES",
                Monitored = true,
                Seasons = new List<Region>
                {
                    new Region { RegionNumber = 1, Monitored = true },
                    new Region { RegionNumber = 2, Monitored = false }
                }
            };

            var gameMonitoredSeason = new Game { Id = 1101, PlatformId = PlatformId, RegionNumber = 1, Monitored = true, RomFileId = 0 };
            var gameUnmonitoredSeason = new Game { Id = 1102, PlatformId = PlatformId, RegionNumber = 2, Monitored = true, RomFileId = 0 };

            Mocker.GetMock<IPlatformService>()
                  .Setup(s => s.GetSeries(PlatformId))
                  .Returns(series);

            Mocker.GetMock<IGameService>()
                  .Setup(s => s.GetEpisodeBySeries(PlatformId))
                  .Returns(new List<Game> { gameMonitoredSeason, gameUnmonitoredSeason });

            Subject.Execute(new MissingGameSearchCommand(PlatformId) { Trigger = CommandTrigger.Manual });

            Mocker.GetMock<ISearchForReleases>()
                  .Verify(v => v.EpisodeSearch(gameMonitoredSeason, true, false, series), Times.Once);
            Mocker.GetMock<ISearchForReleases>()
                  .Verify(v => v.EpisodeSearch(gameUnmonitoredSeason, true, false, series), Times.Never);
        }

        [Test]
        public void should_skip_unmonitored_season_in_global_missing_game_search()
        {
            var series = new Platform
            {
                Id = PlatformId,
                Title = "SNES",
                Monitored = true,
                Seasons = new List<Region>
                {
                    new Region { RegionNumber = 1, Monitored = true },
                    new Region { RegionNumber = 2, Monitored = false }
                }
            };

            var gameMonitoredSeason = new Game { Id = 1201, PlatformId = PlatformId, Platform = series, RegionNumber = 1, Monitored = true, RomFileId = 0 };
            var gameUnmonitoredSeason = new Game { Id = 1202, PlatformId = PlatformId, Platform = series, RegionNumber = 2, Monitored = true, RomFileId = 0 };

            Mocker.GetMock<IPlatformService>()
                  .Setup(s => s.GetSeries(PlatformId))
                  .Returns(series);

            Mocker.GetMock<IGameService>()
                  .Setup(s => s.EpisodesWithoutFiles(It.IsAny<PagingSpec<Game>>(), true, It.IsAny<HashSet<int>>()))
                  .Returns(new PagingSpec<Game> { Records = new List<Game> { gameMonitoredSeason, gameUnmonitoredSeason } });

            Subject.Execute(new MissingGameSearchCommand { Trigger = CommandTrigger.Manual });

            Mocker.GetMock<ISearchForReleases>()
                  .Verify(v => v.EpisodeSearch(gameMonitoredSeason, true, false, series), Times.Once);
            Mocker.GetMock<ISearchForReleases>()
                  .Verify(v => v.EpisodeSearch(gameUnmonitoredSeason, true, false, series), Times.Never);
        }
    }
}
