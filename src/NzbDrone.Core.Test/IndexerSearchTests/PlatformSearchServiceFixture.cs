using System.Collections.Generic;
using System.Linq;
using FizzWare.NBuilder;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Core.Datastore;
using NzbDrone.Core.DecisionEngine;
using NzbDrone.Core.Download;
using NzbDrone.Core.Games;
using NzbDrone.Core.IndexerSearch;
using NzbDrone.Core.Lifecycle;
using NzbDrone.Core.Messaging.Commands;
using NzbDrone.Core.Platforms;
using NzbDrone.Core.Profiles.Qualities;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.IndexerSearchTests
{
    [TestFixture]
    public class PlatformSearchServiceFixture : CoreTest<PlatformSearchService>
    {
        private Series _series;
        private List<Episode> _episodes;

        [SetUp]
        public void Setup()
        {
            _series = new Series
                      {
                          Id = 1,
                          Title = "Title",
                          Seasons = new List<Season>(),
                          QualityProfile = new LazyLoaded<QualityProfile>(Builder<QualityProfile>.CreateNew().With(q => q.UpgradeAllowed = true).Build())
                      };

            _episodes = new List<Episode>();

            Mocker.GetMock<ISeriesService>()
                  .Setup(s => s.GetSeries(It.IsAny<int>()))
                  .Returns(_series);

            Mocker.GetMock<IEpisodeService>()
                  .Setup(s => s.GetEpisodeBySeries(It.IsAny<int>()))
                  .Returns(_episodes);

            Mocker.GetMock<ISearchForReleases>()
                  .Setup(s => s.EpisodeSearch(It.IsAny<Episode>(), It.IsAny<bool>(), false))
                  .ReturnsAsync(new List<DownloadDecision>());

            Mocker.GetMock<IProcessDownloadDecisions>()
                  .Setup(s => s.ProcessDecisions(It.IsAny<List<DownloadDecision>>()))
                  .ReturnsAsync(new ProcessedDecisions(new List<DownloadDecision>(), new List<DownloadDecision>(), new List<DownloadDecision>()));
        }

        [Test]
        public void should_only_include_monitored_seasons()
        {
            _series.Seasons = new List<Season>
                              {
                                  new Season { SeasonNumber = 0, Monitored = false },
                                  new Season { SeasonNumber = 1, Monitored = true }
                              };

            var gameSeason0 = new Episode { Id = 10, SeriesId = _series.Id, SeasonNumber = 0, EpisodeNumber = 1, Monitored = true, EpisodeFileId = 0 };
            var gameSeason1 = new Episode { Id = 20, SeriesId = _series.Id, SeasonNumber = 1, EpisodeNumber = 1, Monitored = true, EpisodeFileId = 0 };

            _episodes.AddRange(new[] { gameSeason0, gameSeason1 });

            Subject.Execute(new PlatformSearchCommand { SeriesId = _series.Id, Trigger = CommandTrigger.Manual });

            Mocker.GetMock<ISearchForReleases>()
                .Verify(v => v.EpisodeSearch(gameSeason0, true, false), Times.Never);

            Mocker.GetMock<ISearchForReleases>()
                .Verify(v => v.EpisodeSearch(gameSeason1, true, false), Times.Once);
        }

        [Test]
        public void should_only_search_missing_games()
        {
            _series.Seasons = new List<Season>
            {
                new Season { SeasonNumber = 1, Monitored = true }
            };

            var missingGame = new Episode { Id = 1, SeriesId = _series.Id, SeasonNumber = 1, EpisodeNumber = 1, Monitored = true, EpisodeFileId = 0 };
            var existingGame = new Episode { Id = 2, SeriesId = _series.Id, SeasonNumber = 1, EpisodeNumber = 2, Monitored = true, EpisodeFileId = 1 };

            _episodes.AddRange(new[] { missingGame, existingGame });

            Subject.Execute(new PlatformSearchCommand { SeriesId = _series.Id, Trigger = CommandTrigger.Manual });

            Mocker.GetMock<ISearchForReleases>()
                .Verify(v => v.EpisodeSearch(missingGame, true, false), Times.Once);

            Mocker.GetMock<ISearchForReleases>()
                .Verify(v => v.EpisodeSearch(existingGame, true, false), Times.Never);
        }

        [Test]
        public void should_start_with_lower_seasons_first()
        {
            var searchedGameIds = new List<int>();

            _series.Seasons = new List<Season>
                              {
                                  new Season { SeasonNumber = 3, Monitored = true },
                                  new Season { SeasonNumber = 1, Monitored = true },
                                  new Season { SeasonNumber = 2, Monitored = true }
                              };

            var gameSeason3 = new Episode { Id = 30, SeriesId = _series.Id, SeasonNumber = 3, EpisodeNumber = 1, Monitored = true, EpisodeFileId = 0 };
            var gameSeason1 = new Episode { Id = 10, SeriesId = _series.Id, SeasonNumber = 1, EpisodeNumber = 1, Monitored = true, EpisodeFileId = 0 };
            var gameSeason2 = new Episode { Id = 20, SeriesId = _series.Id, SeasonNumber = 2, EpisodeNumber = 1, Monitored = true, EpisodeFileId = 0 };

            _episodes.AddRange(new[] { gameSeason3, gameSeason1, gameSeason2 });

            Mocker.GetMock<ISearchForReleases>()
                  .Setup(s => s.EpisodeSearch(It.IsAny<Episode>(), true, false))
                  .ReturnsAsync(new List<DownloadDecision>())
                  .Callback<Episode, bool, bool>((episode, userInvokedSearch, interactiveSearch) => searchedGameIds.Add(episode.Id));

            Subject.Execute(new PlatformSearchCommand { SeriesId = _series.Id, Trigger = CommandTrigger.Manual });

            searchedGameIds.Should().ContainInOrder(10, 20, 30);
        }

        [Test]
        public void should_skip_single_rom_search_when_collection_first_grabs_release()
        {
            _series.Seasons = new List<Season> { new Season { SeasonNumber = 1, Monitored = true } };
            _episodes.Add(new Episode { Id = 10, SeriesId = _series.Id, SeasonNumber = 1, EpisodeNumber = 1, Monitored = true, EpisodeFileId = 0 });

            var collectionDecision = new DownloadDecision(null);

            Mocker.GetMock<ISearchForReleases>()
                  .Setup(s => s.PlatformCollectionSearch(_series.Id, false, false))
                  .ReturnsAsync(new List<DownloadDecision> { collectionDecision });

            Mocker.GetMock<IProcessDownloadDecisions>()
                  .Setup(s => s.ProcessDecisions(It.IsAny<List<DownloadDecision>>()))
                  .ReturnsAsync(new ProcessedDecisions(new List<DownloadDecision> { collectionDecision }, new List<DownloadDecision>(), new List<DownloadDecision>()));

            Subject.Execute(new PlatformSearchCommand { SeriesId = _series.Id, SearchCollectionFirst = true });

            Mocker.GetMock<ISearchForReleases>()
                  .Verify(s => s.PlatformCollectionSearch(_series.Id, false, false), Times.Once());

            Mocker.GetMock<ISearchForReleases>()
                  .Verify(s => s.EpisodeSearch(It.IsAny<Episode>(), It.IsAny<bool>(), It.IsAny<bool>()), Times.Never());
        }

        [Test]
        public void should_fall_back_to_single_rom_search_when_collection_first_grabs_nothing()
        {
            _series.Seasons = new List<Season> { new Season { SeasonNumber = 1, Monitored = true } };
            _episodes.Add(new Episode { Id = 10, SeriesId = _series.Id, SeasonNumber = 1, EpisodeNumber = 1, Monitored = true, EpisodeFileId = 0 });

            Mocker.GetMock<ISearchForReleases>()
                  .Setup(s => s.PlatformCollectionSearch(_series.Id, false, false))
                  .ReturnsAsync(new List<DownloadDecision>());

            Subject.Execute(new PlatformSearchCommand { SeriesId = _series.Id, SearchCollectionFirst = true });

            Mocker.GetMock<ISearchForReleases>()
                  .Verify(s => s.PlatformCollectionSearch(_series.Id, false, false), Times.Once());

            Mocker.GetMock<ISearchForReleases>()
                  .Verify(s => s.EpisodeSearch(It.Is<Episode>(e => e.Id == 10), false, false), Times.Once());
        }

        [Test]
        public void should_skip_collection_search_for_disc_based_platform()
        {
            _series.Title = "PlayStation 2";
            _series.TitleSlug = "ps2";
            _series.Seasons = new List<Season> { new Season { SeasonNumber = 1, Monitored = true } };
            _episodes.Add(new Episode { Id = 10, SeriesId = _series.Id, SeasonNumber = 1, EpisodeNumber = 1, Monitored = true, EpisodeFileId = 0 });

            Subject.Execute(new PlatformSearchCommand { SeriesId = _series.Id, SearchCollectionFirst = true });

            Mocker.GetMock<ISearchForReleases>()
                  .Verify(s => s.PlatformCollectionSearch(It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>()), Times.Never());

            Mocker.GetMock<ISearchForReleases>()
                  .Verify(s => s.EpisodeSearch(It.Is<Episode>(e => e.Id == 10), false, false), Times.Once());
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
            _series.Seasons = new List<Season> { new Season { SeasonNumber = 1, Monitored = true } };
            var ep1 = new Episode { Id = 1, SeriesId = _series.Id, SeasonNumber = 1, EpisodeNumber = 1, Monitored = true, EpisodeFileId = 0, Title = "Game 1" };
            var ep2 = new Episode { Id = 2, SeriesId = _series.Id, SeasonNumber = 1, EpisodeNumber = 2, Monitored = true, EpisodeFileId = 0, Title = "Game 2" };
            var ep3 = new Episode { Id = 3, SeriesId = _series.Id, SeasonNumber = 1, EpisodeNumber = 3, Monitored = true, EpisodeFileId = 0, Title = "Game 3" };
            _episodes.AddRange(new[] { ep1, ep2, ep3 });

            Mocker.GetMock<ISearchForReleases>()
                  .Setup(s => s.EpisodeSearch(It.IsAny<Episode>(), false, false))
                  .Callback<Episode, bool, bool>((ep, _, _) =>
                  {
                      if (ep.Id == 1)
                      {
                          Subject.Handle(new ApplicationShutdownRequested(true));
                      }
                  })
                  .ReturnsAsync(new List<DownloadDecision>());

            Subject.Execute(new PlatformSearchCommand { SeriesId = _series.Id });

            Mocker.GetMock<ISearchForReleases>().Verify(s => s.EpisodeSearch(ep1, false, false), Times.Once());
            Mocker.GetMock<ISearchForReleases>().Verify(s => s.EpisodeSearch(ep2, false, false), Times.Never());
            Mocker.GetMock<ISearchForReleases>().Verify(s => s.EpisodeSearch(ep3, false, false), Times.Never());
        }

        [Test]
        public void should_stop_searching_remaining_games_when_container_is_disposed()
        {
            _series.Seasons = new List<Season> { new Season { SeasonNumber = 1, Monitored = true } };
            var ep1 = new Episode { Id = 1, SeriesId = _series.Id, SeasonNumber = 1, EpisodeNumber = 1, Monitored = true, EpisodeFileId = 0, Title = "Game 1" };
            var ep2 = new Episode { Id = 2, SeriesId = _series.Id, SeasonNumber = 1, EpisodeNumber = 2, Monitored = true, EpisodeFileId = 0, Title = "Game 2" };
            _episodes.AddRange(new[] { ep1, ep2 });

            Mocker.GetMock<ISearchForReleases>()
                  .Setup(s => s.EpisodeSearch(ep1, false, false))
                  .ThrowsAsync(new System.ObjectDisposedException("Container"));

            Subject.Execute(new PlatformSearchCommand { SeriesId = _series.Id });

            Mocker.GetMock<ISearchForReleases>().Verify(s => s.EpisodeSearch(ep1, false, false), Times.Once());
            Mocker.GetMock<ISearchForReleases>().Verify(s => s.EpisodeSearch(ep2, false, false), Times.Never());
        }

        [Test]
        public void should_skip_platform_search_when_multi_game_collection_is_already_queued()
        {
            _series.Seasons = new List<Season> { new Season { SeasonNumber = 1, Monitored = true } };
            _episodes.Add(new Episode { Id = 1, SeriesId = _series.Id, SeasonNumber = 1, EpisodeNumber = 1, Monitored = true, EpisodeFileId = 0, Title = "Game 1" });

            Mocker.GetMock<NzbDrone.Core.Queue.IQueueService>()
                  .Setup(q => q.GetQueue())
                  .Returns(new List<NzbDrone.Core.Queue.Queue>
                  {
                      new NzbDrone.Core.Queue.Queue
                      {
                          Series = _series,
                          Title = "SNES Full Set",
                          TrackedDownloadState = NzbDrone.Core.Download.TrackedDownloads.TrackedDownloadState.Downloading,
                          RemoteEpisode = new NzbDrone.Core.Parser.Model.RemoteEpisode
                          {
                              Series = _series,
                              ParsedRomInfo = new NzbDrone.Core.Parser.Model.ParsedRomInfo { IsFullSetArchive = true }
                          }
                      }
                  });

            Subject.Execute(new PlatformSearchCommand { SeriesId = _series.Id });

            Mocker.GetMock<ISearchForReleases>().Verify(s => s.PlatformCollectionSearch(It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>()), Times.Never());
            Mocker.GetMock<ISearchForReleases>().Verify(s => s.EpisodeSearch(It.IsAny<Episode>(), It.IsAny<bool>(), It.IsAny<bool>()), Times.Never());
        }

        [Test]
        public void should_skip_subsequent_episode_when_earlier_grab_already_covers_it()
        {
            _series.Seasons = new List<Season> { new Season { SeasonNumber = 1, Monitored = true } };
            var ep1 = new Episode { Id = 1, SeriesId = _series.Id, SeasonNumber = 1, EpisodeNumber = 1, Monitored = true, EpisodeFileId = 0, Title = "Game 1" };
            var ep2 = new Episode { Id = 2, SeriesId = _series.Id, SeasonNumber = 1, EpisodeNumber = 2, Monitored = true, EpisodeFileId = 0, Title = "Game 2" };
            _episodes.AddRange(new[] { ep1, ep2 });

            var packDecision = new DownloadDecision(new NzbDrone.Core.Parser.Model.RemoteEpisode
            {
                Series = _series,
                Episodes = new List<Episode> { ep1, ep2 }
            });

            Mocker.GetMock<ISearchForReleases>()
                  .Setup(s => s.EpisodeSearch(ep1, false, false))
                  .ReturnsAsync(new List<DownloadDecision> { packDecision });

            Mocker.GetMock<NzbDrone.Core.Download.IProcessDownloadDecisions>()
                  .Setup(p => p.ProcessDecisions(It.IsAny<List<DownloadDecision>>()))
                  .ReturnsAsync(new NzbDrone.Core.Download.ProcessedDecisions(
                      new List<DownloadDecision> { packDecision },
                      new List<DownloadDecision>(),
                      new List<DownloadDecision>()));

            Subject.Execute(new PlatformSearchCommand { SeriesId = _series.Id });

            Mocker.GetMock<ISearchForReleases>().Verify(s => s.EpisodeSearch(ep1, false, false), Times.Once());
            Mocker.GetMock<ISearchForReleases>().Verify(s => s.EpisodeSearch(ep2, false, false), Times.Never());
        }

        [Test]
        public void should_skip_collection_first_when_missing_count_is_below_threshold()
        {
            _series.Seasons = new List<Season> { new Season { SeasonNumber = 1, Monitored = true } };
            for (var i = 1; i <= 18; i++)
            {
                _episodes.Add(new Episode { Id = i, SeriesId = _series.Id, SeasonNumber = 1, EpisodeNumber = i, Monitored = true, EpisodeFileId = i });
            }

            var missing1 = new Episode { Id = 19, SeriesId = _series.Id, SeasonNumber = 1, EpisodeNumber = 19, Monitored = true, EpisodeFileId = 0, Title = "Missing 1" };
            var missing2 = new Episode { Id = 20, SeriesId = _series.Id, SeasonNumber = 1, EpisodeNumber = 20, Monitored = true, EpisodeFileId = 0, Title = "Missing 2" };
            _episodes.AddRange(new[] { missing1, missing2 });

            Subject.Execute(new PlatformSearchCommand { SeriesId = _series.Id, SearchCollectionFirst = true });

            Mocker.GetMock<ISearchForReleases>()
                  .Verify(s => s.PlatformCollectionSearch(It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>()), Times.Never());
            Mocker.GetMock<ISearchForReleases>()
                  .Verify(s => s.EpisodeSearch(missing1, false, false), Times.Once());
            Mocker.GetMock<ISearchForReleases>()
                  .Verify(s => s.EpisodeSearch(missing2, false, false), Times.Once());
        }

        [Test]
        public void should_allow_collection_first_for_small_cd_platforms()
        {
            _series.Title = "Sega CD";
            _series.TitleSlug = "segacd";
            _series.Seasons = new List<Season> { new Season { SeasonNumber = 1, Monitored = true } };
            _episodes.Add(new Episode { Id = 10, SeriesId = _series.Id, SeasonNumber = 1, EpisodeNumber = 1, Monitored = true, EpisodeFileId = 0 });

            var collectionDecision = new DownloadDecision(null);

            Mocker.GetMock<ISearchForReleases>()
                  .Setup(s => s.PlatformCollectionSearch(_series.Id, false, false))
                  .ReturnsAsync(new List<DownloadDecision> { collectionDecision });

            Mocker.GetMock<IProcessDownloadDecisions>()
                  .Setup(p => p.ProcessDecisions(It.IsAny<List<DownloadDecision>>()))
                  .ReturnsAsync(new ProcessedDecisions(new List<DownloadDecision> { collectionDecision }, new List<DownloadDecision>(), new List<DownloadDecision>()));

            Subject.Execute(new PlatformSearchCommand { SeriesId = _series.Id, SearchCollectionFirst = true });

            Mocker.GetMock<ISearchForReleases>()
                  .Verify(s => s.PlatformCollectionSearch(_series.Id, false, false), Times.Once());
            Mocker.GetMock<ISearchForReleases>()
                  .Verify(s => s.EpisodeSearch(It.IsAny<Episode>(), It.IsAny<bool>(), It.IsAny<bool>()), Times.Never());
        }
    }
}
