using System.Collections.Generic;
using System.Linq;
using Controllarr.Core.Datastore;
using Controllarr.Core.DecisionEngine;
using Controllarr.Core.Download;
using Controllarr.Core.Games;
using Controllarr.Core.IndexerSearch;
using Controllarr.Core.Lifecycle;
using Controllarr.Core.Messaging.Commands;
using Controllarr.Core.Platforms;
using Controllarr.Core.Profiles.Qualities;
using Controllarr.Core.Test.Framework;
using FizzWare.NBuilder;
using FluentAssertions;
using Moq;
using NUnit.Framework;

namespace Controllarr.Core.Test.IndexerSearchTests
{
    [TestFixture]
    public class PlatformSearchServiceFixture : CoreTest<PlatformSearchService>
    {
        private Platform _series;
        private List<Game> _episodes;

        [SetUp]
        public void Setup()
        {
            _series = new Platform
                      {
                          Id = 1,
                          Title = "Title",
                          Seasons = new List<Region>(),
                          QualityProfile = new LazyLoaded<QualityProfile>(Builder<QualityProfile>.CreateNew().With(q => q.UpgradeAllowed = true).Build())
                      };

            _episodes = new List<Game>();

            Mocker.GetMock<IPlatformService>()
                  .Setup(s => s.GetSeries(It.IsAny<int>()))
                  .Returns(_series);

            Mocker.GetMock<IGameService>()
                  .Setup(s => s.GetEpisodeBySeries(It.IsAny<int>()))
                  .Returns(_episodes);

            Mocker.GetMock<ISearchForReleases>()
                  .Setup(s => s.EpisodeSearch(It.IsAny<Game>(), It.IsAny<bool>(), false, It.IsAny<Platform>()))
                  .ReturnsAsync(new List<DownloadDecision>());

            Mocker.GetMock<IProcessDownloadDecisions>()
                  .Setup(s => s.ProcessDecisions(It.IsAny<List<DownloadDecision>>()))
                  .ReturnsAsync(new ProcessedDecisions(new List<DownloadDecision>(), new List<DownloadDecision>(), new List<DownloadDecision>()));
        }

        [Test]
        public void should_only_include_monitored_seasons()
        {
            _series.Seasons = new List<Region>
                              {
                                  new Region { RegionNumber = 0, Monitored = false },
                                  new Region { RegionNumber = 1, Monitored = true }
                              };

            var gameSeason0 = new Game { Id = 10, PlatformId = _series.Id, RegionNumber = 0, GameNumber = 1, Monitored = true, RomFileId = 0 };
            var gameSeason1 = new Game { Id = 20, PlatformId = _series.Id, RegionNumber = 1, GameNumber = 1, Monitored = true, RomFileId = 0 };

            _episodes.AddRange(new[] { gameSeason0, gameSeason1 });

            Subject.Execute(new PlatformSearchCommand { PlatformId = _series.Id, Trigger = CommandTrigger.Manual });

            Mocker.GetMock<ISearchForReleases>()
                .Verify(v => v.EpisodeSearch(gameSeason0, true, false, _series), Times.Never);

            Mocker.GetMock<ISearchForReleases>()
                .Verify(v => v.EpisodeSearch(gameSeason1, true, false, _series), Times.Once);
        }

        [Test]
        public void should_only_search_missing_games()
        {
            _series.Seasons = new List<Region>
            {
                new Region { RegionNumber = 1, Monitored = true }
            };

            var missingGame = new Game { Id = 1, PlatformId = _series.Id, RegionNumber = 1, GameNumber = 1, Monitored = true, RomFileId = 0 };
            var existingGame = new Game { Id = 2, PlatformId = _series.Id, RegionNumber = 1, GameNumber = 2, Monitored = true, RomFileId = 1 };

            _episodes.AddRange(new[] { missingGame, existingGame });

            Subject.Execute(new PlatformSearchCommand { PlatformId = _series.Id, Trigger = CommandTrigger.Manual });

            Mocker.GetMock<ISearchForReleases>()
                .Verify(v => v.EpisodeSearch(missingGame, true, false, _series), Times.Once);

            Mocker.GetMock<ISearchForReleases>()
                .Verify(v => v.EpisodeSearch(existingGame, true, false, _series), Times.Never);
        }

        [Test]
        public void should_start_with_lower_seasons_first()
        {
            var searchedGameIds = new List<int>();

            _series.Seasons = new List<Region>
                              {
                                  new Region { RegionNumber = 3, Monitored = true },
                                  new Region { RegionNumber = 1, Monitored = true },
                                  new Region { RegionNumber = 2, Monitored = true }
                              };

            var gameSeason3 = new Game { Id = 30, PlatformId = _series.Id, RegionNumber = 3, GameNumber = 1, Monitored = true, RomFileId = 0 };
            var gameSeason1 = new Game { Id = 10, PlatformId = _series.Id, RegionNumber = 1, GameNumber = 1, Monitored = true, RomFileId = 0 };
            var gameSeason2 = new Game { Id = 20, PlatformId = _series.Id, RegionNumber = 2, GameNumber = 1, Monitored = true, RomFileId = 0 };

            _episodes.AddRange(new[] { gameSeason3, gameSeason1, gameSeason2 });

            Mocker.GetMock<ISearchForReleases>()
                  .Setup(s => s.EpisodeSearch(It.IsAny<Game>(), true, false, It.IsAny<Platform>()))
                  .ReturnsAsync(new List<DownloadDecision>())
                  .Callback<Game, bool, bool, Platform>((episode, userInvokedSearch, interactiveSearch, series) => searchedGameIds.Add(episode.Id));

            Subject.Execute(new PlatformSearchCommand { PlatformId = _series.Id, Trigger = CommandTrigger.Manual });

            searchedGameIds.Should().ContainInOrder(10, 20, 30);
        }

        [Test]
        public void should_skip_single_rom_search_when_collection_first_grabs_release()
        {
            _series.Seasons = new List<Region> { new Region { RegionNumber = 1, Monitored = true } };
            _episodes.Add(new Game { Id = 10, PlatformId = _series.Id, RegionNumber = 1, GameNumber = 1, Monitored = true, RomFileId = 0 });

            var collectionDecision = new DownloadDecision(null);

            Mocker.GetMock<ISearchForReleases>()
                  .Setup(s => s.PlatformCollectionSearch(_series.Id, false, false))
                  .ReturnsAsync(new List<DownloadDecision> { collectionDecision });

            Mocker.GetMock<IProcessDownloadDecisions>()
                  .Setup(s => s.ProcessDecisions(It.IsAny<List<DownloadDecision>>()))
                  .ReturnsAsync(new ProcessedDecisions(new List<DownloadDecision> { collectionDecision }, new List<DownloadDecision>(), new List<DownloadDecision>()));

            Subject.Execute(new PlatformSearchCommand { PlatformId = _series.Id, SearchCollectionFirst = true });

            Mocker.GetMock<ISearchForReleases>()
                  .Verify(s => s.PlatformCollectionSearch(_series.Id, false, false), Times.Once());

            Mocker.GetMock<ISearchForReleases>()
                  .Verify(s => s.EpisodeSearch(It.IsAny<Game>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<Platform>()), Times.Never());
        }

        [Test]
        public void should_fall_back_to_single_rom_search_when_collection_first_grabs_nothing()
        {
            _series.Seasons = new List<Region> { new Region { RegionNumber = 1, Monitored = true } };
            _episodes.Add(new Game { Id = 10, PlatformId = _series.Id, RegionNumber = 1, GameNumber = 1, Monitored = true, RomFileId = 0 });

            Mocker.GetMock<ISearchForReleases>()
                  .Setup(s => s.PlatformCollectionSearch(_series.Id, false, false))
                  .ReturnsAsync(new List<DownloadDecision>());

            Subject.Execute(new PlatformSearchCommand { PlatformId = _series.Id, SearchCollectionFirst = true });

            Mocker.GetMock<ISearchForReleases>()
                  .Verify(s => s.PlatformCollectionSearch(_series.Id, false, false), Times.Once());

            Mocker.GetMock<ISearchForReleases>()
                  .Verify(s => s.EpisodeSearch(It.Is<Game>(e => e.Id == 10), false, false, _series), Times.Once());
        }

        [Test]
        public void should_skip_collection_search_for_disc_based_platform()
        {
            _series.Title = "PlayStation 2";
            _series.TitleSlug = "ps2";
            _series.Seasons = new List<Region> { new Region { RegionNumber = 1, Monitored = true } };
            _episodes.Add(new Game { Id = 10, PlatformId = _series.Id, RegionNumber = 1, GameNumber = 1, Monitored = true, RomFileId = 0 });

            Subject.Execute(new PlatformSearchCommand { PlatformId = _series.Id, SearchCollectionFirst = true });

            Mocker.GetMock<ISearchForReleases>()
                  .Verify(s => s.PlatformCollectionSearch(It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>()), Times.Never());

            Mocker.GetMock<ISearchForReleases>()
                  .Verify(s => s.EpisodeSearch(It.Is<Game>(e => e.Id == 10), false, false, _series), Times.Once());
        }

        [TestCase("ps1", "PlayStation", true)]
        [TestCase("ps2", "PlayStation 2", true)]
        [TestCase("gamecube", "GameCube", true)]
        [TestCase("xbox360", "Xbox 360", true)]
        [TestCase("dreamcast", "Dreamcast", true)]
        [TestCase("snes", "Super Nintendo", false)]
        [TestCase("n64", "Nintendo 64", false)]
        [TestCase("gba", "Game Boy Advance", false)]
        [TestCase("neogeo", "Neo Geo", false)]
        public void should_identify_disc_based_platforms(string slug, string title, bool expected)
        {
            PlatformCatalogService.IsDiscBasedPlatform(slug, title).Should().Be(expected);
        }

        [Test]
        public void should_stop_searching_remaining_games_when_shutdown_is_requested()
        {
            _series.Seasons = new List<Region> { new Region { RegionNumber = 1, Monitored = true } };
            var ep1 = new Game { Id = 1, PlatformId = _series.Id, RegionNumber = 1, GameNumber = 1, Monitored = true, RomFileId = 0, Title = "Game 1" };
            var ep2 = new Game { Id = 2, PlatformId = _series.Id, RegionNumber = 1, GameNumber = 2, Monitored = true, RomFileId = 0, Title = "Game 2" };
            var ep3 = new Game { Id = 3, PlatformId = _series.Id, RegionNumber = 1, GameNumber = 3, Monitored = true, RomFileId = 0, Title = "Game 3" };
            _episodes.AddRange(new[] { ep1, ep2, ep3 });

            Mocker.GetMock<ISearchForReleases>()
                  .Setup(s => s.EpisodeSearch(It.IsAny<Game>(), false, false, It.IsAny<Platform>()))
                  .Callback<Game, bool, bool, Platform>((ep, _, _, _) =>
                  {
                      if (ep.Id == 1)
                      {
                          Subject.Handle(new ApplicationShutdownRequested(true));
                      }
                  })
                  .ReturnsAsync(new List<DownloadDecision>());

            Subject.Execute(new PlatformSearchCommand { PlatformId = _series.Id });

            Mocker.GetMock<ISearchForReleases>().Verify(s => s.EpisodeSearch(ep1, false, false, _series), Times.Once());
            Mocker.GetMock<ISearchForReleases>().Verify(s => s.EpisodeSearch(ep2, false, false, _series), Times.Never());
            Mocker.GetMock<ISearchForReleases>().Verify(s => s.EpisodeSearch(ep3, false, false, _series), Times.Never());
        }

        [Test]
        public void should_stop_searching_remaining_games_when_container_is_disposed()
        {
            _series.Seasons = new List<Region> { new Region { RegionNumber = 1, Monitored = true } };
            var ep1 = new Game { Id = 1, PlatformId = _series.Id, RegionNumber = 1, GameNumber = 1, Monitored = true, RomFileId = 0, Title = "Game 1" };
            var ep2 = new Game { Id = 2, PlatformId = _series.Id, RegionNumber = 1, GameNumber = 2, Monitored = true, RomFileId = 0, Title = "Game 2" };
            _episodes.AddRange(new[] { ep1, ep2 });

            Mocker.GetMock<ISearchForReleases>()
                  .Setup(s => s.EpisodeSearch(ep1, false, false, _series))
                  .ThrowsAsync(new System.ObjectDisposedException("Container"));

            Subject.Execute(new PlatformSearchCommand { PlatformId = _series.Id });

            Mocker.GetMock<ISearchForReleases>().Verify(s => s.EpisodeSearch(ep1, false, false, _series), Times.Once());
            Mocker.GetMock<ISearchForReleases>().Verify(s => s.EpisodeSearch(ep2, false, false, _series), Times.Never());
        }

        [Test]
        public void should_skip_platform_search_when_multi_game_collection_is_already_queued()
        {
            _series.Seasons = new List<Region> { new Region { RegionNumber = 1, Monitored = true } };
            _episodes.Add(new Game { Id = 1, PlatformId = _series.Id, RegionNumber = 1, GameNumber = 1, Monitored = true, RomFileId = 0, Title = "Game 1" });

            Mocker.GetMock<Controllarr.Core.Queue.IQueueService>()
                  .Setup(q => q.GetQueue())
                  .Returns(new List<Controllarr.Core.Queue.Queue>
                  {
                      new Controllarr.Core.Queue.Queue
                      {
                          Series = _series,
                          Title = "SNES Full Set",
                          TrackedDownloadState = Controllarr.Core.Download.TrackedDownloads.TrackedDownloadState.Downloading,
                          RemoteGame = new Controllarr.Core.Parser.Model.RemoteGame
                          {
                              Series = _series,
                              ParsedRomInfo = new Controllarr.Core.Parser.Model.ParsedRomInfo { IsFullSetArchive = true }
                          }
                      }
                  });

            Subject.Execute(new PlatformSearchCommand { PlatformId = _series.Id });

            Mocker.GetMock<ISearchForReleases>().Verify(s => s.PlatformCollectionSearch(It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>()), Times.Never());
            Mocker.GetMock<ISearchForReleases>().Verify(s => s.EpisodeSearch(It.IsAny<Game>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<Platform>()), Times.Never());
        }

        [Test]
        public void should_skip_subsequent_episode_when_earlier_grab_already_covers_it()
        {
            _series.Seasons = new List<Region> { new Region { RegionNumber = 1, Monitored = true } };
            var ep1 = new Game { Id = 1, PlatformId = _series.Id, RegionNumber = 1, GameNumber = 1, Monitored = true, RomFileId = 0, Title = "Game 1" };
            var ep2 = new Game { Id = 2, PlatformId = _series.Id, RegionNumber = 1, GameNumber = 2, Monitored = true, RomFileId = 0, Title = "Game 2" };
            _episodes.AddRange(new[] { ep1, ep2 });

            var packDecision = new DownloadDecision(new Controllarr.Core.Parser.Model.RemoteGame
            {
                Series = _series,
                Episodes = new List<Game> { ep1, ep2 }
            });

            Mocker.GetMock<ISearchForReleases>()
                  .Setup(s => s.EpisodeSearch(ep1, false, false, _series))
                  .ReturnsAsync(new List<DownloadDecision> { packDecision });

            Mocker.GetMock<Controllarr.Core.Download.IProcessDownloadDecisions>()
                  .Setup(p => p.ProcessDecisions(It.IsAny<List<DownloadDecision>>()))
                  .ReturnsAsync(new Controllarr.Core.Download.ProcessedDecisions(
                      new List<DownloadDecision> { packDecision },
                      new List<DownloadDecision>(),
                      new List<DownloadDecision>()));

            Subject.Execute(new PlatformSearchCommand { PlatformId = _series.Id });

            Mocker.GetMock<ISearchForReleases>().Verify(s => s.EpisodeSearch(ep1, false, false, _series), Times.Once());
            Mocker.GetMock<ISearchForReleases>().Verify(s => s.EpisodeSearch(ep2, false, false, _series), Times.Never());
        }

        [Test]
        public void should_skip_collection_first_when_missing_count_is_below_threshold()
        {
            _series.Seasons = new List<Region> { new Region { RegionNumber = 1, Monitored = true } };
            for (var i = 1; i <= 18; i++)
            {
                _episodes.Add(new Game { Id = i, PlatformId = _series.Id, RegionNumber = 1, GameNumber = i, Monitored = true, RomFileId = i });
            }

            var missing1 = new Game { Id = 19, PlatformId = _series.Id, RegionNumber = 1, GameNumber = 19, Monitored = true, RomFileId = 0, Title = "Missing 1" };
            var missing2 = new Game { Id = 20, PlatformId = _series.Id, RegionNumber = 1, GameNumber = 20, Monitored = true, RomFileId = 0, Title = "Missing 2" };
            _episodes.AddRange(new[] { missing1, missing2 });

            Subject.Execute(new PlatformSearchCommand { PlatformId = _series.Id, SearchCollectionFirst = true });

            Mocker.GetMock<ISearchForReleases>()
                  .Verify(s => s.PlatformCollectionSearch(It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>()), Times.Never());
            Mocker.GetMock<ISearchForReleases>()
                  .Verify(s => s.EpisodeSearch(missing1, false, false, _series), Times.Once());
            Mocker.GetMock<ISearchForReleases>()
                  .Verify(s => s.EpisodeSearch(missing2, false, false, _series), Times.Once());
        }

        [Test]
        public void should_allow_collection_first_for_small_cd_platforms()
        {
            _series.Title = "Sega CD";
            _series.TitleSlug = "segacd";
            _series.Seasons = new List<Region> { new Region { RegionNumber = 1, Monitored = true } };
            _episodes.Add(new Game { Id = 10, PlatformId = _series.Id, RegionNumber = 1, GameNumber = 1, Monitored = true, RomFileId = 0 });

            var collectionDecision = new DownloadDecision(null);

            Mocker.GetMock<ISearchForReleases>()
                  .Setup(s => s.PlatformCollectionSearch(_series.Id, false, false))
                  .ReturnsAsync(new List<DownloadDecision> { collectionDecision });

            Mocker.GetMock<IProcessDownloadDecisions>()
                  .Setup(p => p.ProcessDecisions(It.IsAny<List<DownloadDecision>>()))
                  .ReturnsAsync(new ProcessedDecisions(new List<DownloadDecision> { collectionDecision }, new List<DownloadDecision>(), new List<DownloadDecision>()));

            Subject.Execute(new PlatformSearchCommand { PlatformId = _series.Id, SearchCollectionFirst = true });

            Mocker.GetMock<ISearchForReleases>()
                  .Verify(s => s.PlatformCollectionSearch(_series.Id, false, false), Times.Once());
            Mocker.GetMock<ISearchForReleases>()
                  .Verify(s => s.EpisodeSearch(It.IsAny<Game>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<Platform>()), Times.Never());
        }

        [Test]
        public void should_fallback_to_collection_search_for_empty_pack_only_platform_when_single_games_miss()
        {
            _series.Title = "Casio Loopy";
            _series.TitleSlug = "loopy";
            _series.Monitored = true;
            _series.Seasons = new List<Region> { new Region { RegionNumber = 1, Monitored = true } };
            _episodes.Add(new Game { Id = 10, PlatformId = _series.Id, RegionNumber = 1, GameNumber = 1, Monitored = true, RomFileId = 0 });

            Subject.Execute(new PlatformSearchCommand { PlatformId = _series.Id, SearchCollectionFirst = false });

            Mocker.GetMock<ISearchForReleases>()
                  .Verify(s => s.EpisodeSearch(It.Is<Game>(g => g.Id == 10), false, false, _series), Times.Once());
            Mocker.GetMock<ISearchForReleases>()
                  .Verify(s => s.PlatformCollectionSearch(_series.Id, false, false), Times.Once());
        }

        [Test]
        public void should_not_fallback_to_collection_search_when_pack_only_platform_already_has_files()
        {
            _series.Title = "Casio Loopy";
            _series.TitleSlug = "loopy";
            _series.Monitored = true;
            _series.Seasons = new List<Region> { new Region { RegionNumber = 1, Monitored = true } };
            _episodes.Add(new Game { Id = 10, PlatformId = _series.Id, RegionNumber = 1, GameNumber = 1, Monitored = true, RomFileId = 99 });
            _episodes.Add(new Game { Id = 11, PlatformId = _series.Id, RegionNumber = 1, GameNumber = 2, Monitored = true, RomFileId = 0 });

            Subject.Execute(new PlatformSearchCommand { PlatformId = _series.Id, SearchCollectionFirst = false });

            Mocker.GetMock<ISearchForReleases>()
                  .Verify(s => s.EpisodeSearch(It.Is<Game>(g => g.Id == 11), false, false, _series), Times.Once());
            Mocker.GetMock<ISearchForReleases>()
                  .Verify(s => s.PlatformCollectionSearch(It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>()), Times.Never());
        }

        [Test]
        public void should_not_search_when_all_seasons_are_unmonitored()
        {
            _series.Seasons = new List<Region>
            {
                new Region { RegionNumber = 1, Monitored = false },
                new Region { RegionNumber = 2, Monitored = false }
            };

            _episodes.Add(new Game { Id = 10, PlatformId = _series.Id, RegionNumber = 1, GameNumber = 1, Monitored = true, RomFileId = 0 });
            _episodes.Add(new Game { Id = 20, PlatformId = _series.Id, RegionNumber = 2, GameNumber = 1, Monitored = true, RomFileId = 0 });

            Subject.Execute(new PlatformSearchCommand { PlatformId = _series.Id, Trigger = CommandTrigger.Manual });

            Mocker.GetMock<ISearchForReleases>()
                  .Verify(v => v.EpisodeSearch(It.IsAny<Game>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<Platform>()), Times.Never());
        }
    }
}
