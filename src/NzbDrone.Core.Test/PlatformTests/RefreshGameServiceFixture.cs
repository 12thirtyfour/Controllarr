using System;
using System.Collections.Generic;
using System.Linq;
using FizzWare.NBuilder;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Games;
using NzbDrone.Core.Languages;
using NzbDrone.Core.Platforms;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.PlatformTests
{
    [TestFixture]
    public class RefreshGameServiceFixture : CoreTest<RefreshGameService>
    {
        private List<Episode> _insertedEpisodes;
        private List<Episode> _updatedEpisodes;
        private List<Episode> _deletedEpisodes;
        private Tuple<Series, List<Episode>> _gameOfThrones;

        [OneTimeSetUp]
        public void TestFixture()
        {
            var series = Builder<Series>.CreateNew()
                .With(s => s.Id = 121361)
                .With(s => s.Title = "Super Mario World")
                .With(s => s.CleanTitle = "supermarioworld")
                .With(s => s.Runtime = 30)
                .With(s => s.Status = SeriesStatusType.Continuing)
                .With(s => s.Seasons = new List<Season>
                {
                    new Season { SeasonNumber = 1, Monitored = true },
                    new Season { SeasonNumber = 2, Monitored = true }
                })
                .Build();

            var episodes = new List<Episode>();
            for (var season = 1; season <= 2; season++)
            {
                for (var ep = 1; ep <= 10; ep++)
                {
                    episodes.Add(new Episode
                    {
                        Id = ((season - 1) * 10) + ep,
                        SeriesId = series.Id,
                        SeasonNumber = season,
                        EpisodeNumber = ep,
                        Title = $"Episode {season}x{ep}",
                        AirDateUtc = DateTime.UtcNow.AddDays(-100 + (((season - 1) * 10) + ep)),
                        Monitored = true
                    });
                }
            }

            _gameOfThrones = new Tuple<Series, List<Episode>>(series, episodes);
        }

        private List<Episode> GetEpisodes()
        {
            return _gameOfThrones.Item2.JsonClone();
        }

        private Series GetSeries()
        {
            var series = _gameOfThrones.Item1.JsonClone();

            return series;
        }

        [SetUp]
        public void Setup()
        {
            _insertedEpisodes = new List<Episode>();
            _updatedEpisodes = new List<Episode>();
            _deletedEpisodes = new List<Episode>();

            Mocker.GetMock<IEpisodeService>().Setup(c => c.InsertMany(It.IsAny<List<Episode>>()))
                .Callback<List<Episode>>(e => _insertedEpisodes = e);

            Mocker.GetMock<IEpisodeService>().Setup(c => c.UpdateMany(It.IsAny<List<Episode>>()))
                .Callback<List<Episode>>(e => _updatedEpisodes = e);

            Mocker.GetMock<IEpisodeService>().Setup(c => c.DeleteMany(It.IsAny<List<Episode>>()))
                .Callback<List<Episode>>(e => _deletedEpisodes = e);
        }

        [Test]
        public void should_create_all_when_no_existing_episodes()
        {
            Mocker.GetMock<IEpisodeService>().Setup(c => c.GetEpisodeBySeries(It.IsAny<int>()))
                .Returns(new List<Episode>());

            Subject.RefreshGameInfo(GetSeries(), GetEpisodes());

            _insertedEpisodes.Should().HaveSameCount(GetEpisodes());
            _updatedEpisodes.Should().BeEmpty();
            _deletedEpisodes.Should().BeEmpty();

            ExceptionVerification.ExpectedWarns(1);
        }

        [Test]
        public void should_skip_update_when_all_existing_episodes_are_unchanged()
        {
            Mocker.GetMock<IEpisodeService>().Setup(c => c.GetEpisodeBySeries(It.IsAny<int>()))
                .Returns(GetEpisodes());

            Subject.RefreshGameInfo(GetSeries(), GetEpisodes());

            _insertedEpisodes.Should().BeEmpty();
            _updatedEpisodes.Should().BeEmpty();
            _deletedEpisodes.Should().BeEmpty();
        }

        [Test]
        public void should_update_only_changed_episodes_when_refreshing()
        {
            var existing = GetEpisodes();
            var remote = GetEpisodes();
            remote[0].Title = "Super Mario World (Updated)";

            Mocker.GetMock<IEpisodeService>().Setup(c => c.GetEpisodeBySeries(It.IsAny<int>()))
                .Returns(existing);

            Subject.RefreshGameInfo(GetSeries(), remote);

            _insertedEpisodes.Should().BeEmpty();
            _updatedEpisodes.Should().ContainSingle(e => e.Id == remote[0].Id && e.Title == "Super Mario World (Updated)");
            _deletedEpisodes.Should().BeEmpty();
        }

        [Test]
        public void should_delete_all_when_all_existing_episodes_are_gone_from_datasource()
        {
            Mocker.GetMock<IEpisodeService>().Setup(c => c.GetEpisodeBySeries(It.IsAny<int>()))
                .Returns(GetEpisodes());

            Subject.RefreshGameInfo(GetSeries(), new List<Episode>());

            _insertedEpisodes.Should().BeEmpty();
            _updatedEpisodes.Should().BeEmpty();
            _deletedEpisodes.Should().HaveSameCount(GetEpisodes());
        }

        [Test]
        public void should_delete_duplicated_episodes_based_on_season_episode_number()
        {
            var duplicateEpisodes = GetEpisodes().Skip(5).Take(2).ToList();

            Mocker.GetMock<IEpisodeService>().Setup(c => c.GetEpisodeBySeries(It.IsAny<int>()))
                .Returns(GetEpisodes().Union(duplicateEpisodes).ToList());

            Subject.RefreshGameInfo(GetSeries(), GetEpisodes());

            _insertedEpisodes.Should().BeEmpty();
            _updatedEpisodes.Should().BeEmpty();
            _deletedEpisodes.Should().HaveSameCount(duplicateEpisodes);
        }

        [Test]
        public void should_not_change_monitored_status_for_existing_episodes()
        {
            var series = GetSeries();
            series.Seasons = new List<Season>();
            series.Seasons.Add(new Season { SeasonNumber = 1, Monitored = false });

            var episodes = GetEpisodes();

            episodes.ForEach(e => e.Monitored = true);

            Mocker.GetMock<IEpisodeService>().Setup(c => c.GetEpisodeBySeries(It.IsAny<int>()))
                .Returns(episodes);

            Subject.RefreshGameInfo(series, GetEpisodes());

            episodes.Should().OnlyContain(e => e.Monitored == true);
            _updatedEpisodes.Should().BeEmpty();
        }

        [Test]
        public void should_not_set_monitored_status_for_old_episodes_to_false_if_episodes_existed()
        {
            var series = GetSeries();
            series.Seasons = new List<Season>();
            series.Seasons.Add(new Season { SeasonNumber = 1, Monitored = true });

            var episodes = GetEpisodes().OrderBy(v => v.SeasonNumber).ThenBy(v => v.EpisodeNumber).Take(5).ToList();

            episodes[1].AirDateUtc = DateTime.UtcNow.AddDays(-15);
            episodes[2].AirDateUtc = DateTime.UtcNow.AddDays(-10);
            episodes[3].AirDateUtc = DateTime.UtcNow.AddDays(1);

            var existingEpisodes = episodes.Skip(4).ToList();

            Mocker.GetMock<IEpisodeService>().Setup(c => c.GetEpisodeBySeries(It.IsAny<int>()))
                .Returns(existingEpisodes);

            Subject.RefreshGameInfo(series, episodes);

            _insertedEpisodes = _insertedEpisodes.OrderBy(v => v.EpisodeNumber).ToList();

            _insertedEpisodes.Should().HaveCount(4);
            _insertedEpisodes[0].Monitored.Should().Be(true);
            _insertedEpisodes[1].Monitored.Should().Be(true);
            _insertedEpisodes[2].Monitored.Should().Be(true);
            _insertedEpisodes[3].Monitored.Should().Be(true);

            ExceptionVerification.ExpectedWarns(1);
        }

        [Test]
        public void should_remove_duplicate_remote_episodes_before_processing()
        {
            Mocker.GetMock<IEpisodeService>().Setup(c => c.GetEpisodeBySeries(It.IsAny<int>()))
                .Returns(new List<Episode>());

            var episodes = Builder<Episode>.CreateListOfSize(5)
                                           .TheFirst(2)
                                           .With(e => e.SeasonNumber = 1)
                                           .With(e => e.EpisodeNumber = 1)
                                           .Build()
                                           .ToList();

            Subject.RefreshGameInfo(GetSeries(), episodes);

            _insertedEpisodes.Should().HaveCount(episodes.Count - 1);
            _updatedEpisodes.Should().BeEmpty();
            _deletedEpisodes.Should().BeEmpty();
        }

        [Test]
        public void should_use_tba_for_episode_title_when_null()
        {
            Mocker.GetMock<IEpisodeService>().Setup(c => c.GetEpisodeBySeries(It.IsAny<int>()))
                .Returns(new List<Episode>());

            var episodes = Builder<Episode>.CreateListOfSize(1)
                                           .All()
                                           .With(e => e.Title = null)
                                           .Build()
                                           .ToList();

            Subject.RefreshGameInfo(GetSeries(), episodes);

            _insertedEpisodes.First().Title.Should().Be("TBA");
        }

        [Test]
        public void should_monitor_new_episode_if_season_is_monitored()
        {
            var series = GetSeries();
            series.Seasons = new List<Season>();
            series.Seasons.Add(new Season { SeasonNumber = 1, Monitored = true });

            var episodes = Builder<Episode>.CreateListOfSize(2)
                .All()
                .With(e => e.SeasonNumber = 1)
                .Build()
                .ToList();

            var existingEpisode = new Episode
            {
                SeasonNumber = episodes[0].SeasonNumber,
                EpisodeNumber = episodes[0].EpisodeNumber,
                Monitored = true
            };

            Mocker.GetMock<IEpisodeService>().Setup(c => c.GetEpisodeBySeries(It.IsAny<int>()))
                .Returns(new List<Episode> { existingEpisode });

            Subject.RefreshGameInfo(series, episodes);

            _updatedEpisodes.Should().HaveCount(1);
            _insertedEpisodes.Should().HaveCount(1);
            _insertedEpisodes.Should().OnlyContain(e => e.Monitored == true);
        }

        [Test]
        public void should_not_monitor_new_episode_if_season_is_not_monitored()
        {
            var series = GetSeries();
            series.Seasons = new List<Season>();
            series.Seasons.Add(new Season { SeasonNumber = 1, Monitored = false });

            var episodes = Builder<Episode>.CreateListOfSize(2)
                .All()
                .With(e => e.SeasonNumber = 1)
                .Build()
                .ToList();

            var existingEpisode = new Episode
            {
                SeasonNumber = episodes[0].SeasonNumber,
                EpisodeNumber = episodes[0].EpisodeNumber,
                Monitored = true
            };

            Mocker.GetMock<IEpisodeService>().Setup(c => c.GetEpisodeBySeries(It.IsAny<int>()))
                .Returns(new List<Episode> { existingEpisode });

            Subject.RefreshGameInfo(series, episodes);

            _updatedEpisodes.Should().HaveCount(1);
            _insertedEpisodes.Should().HaveCount(1);
            _insertedEpisodes.Should().OnlyContain(e => e.Monitored == false);
        }
        [Test]
        public void should_only_insert_preferred_newest_version_and_keep_all_discs_in_1g1r_mode()
        {
            var series = GetSeries();
            series.CollectionStrategy = CollectionStrategy.OneGameOneRom;

            var episodes = new List<Episode>
            {
                new Episode { SeasonNumber = 1, EpisodeNumber = 1, Title = "Final Fantasy VII (USA) (Disc 1)" },
                new Episode { SeasonNumber = 1, EpisodeNumber = 2, Title = "Final Fantasy VII (USA) (Disc 2)" },
                new Episode { SeasonNumber = 1, EpisodeNumber = 3, Title = "Final Fantasy VII (USA) (Disc 3)" },
                new Episode { SeasonNumber = 1, EpisodeNumber = 4, Title = "Final Fantasy VII (USA) (v1.1) (Disc 1)" },
                new Episode { SeasonNumber = 1, EpisodeNumber = 5, Title = "Final Fantasy VII (USA) (v1.1) (Disc 2)" },
                new Episode { SeasonNumber = 1, EpisodeNumber = 6, Title = "Final Fantasy VII (USA) (v1.1) (Disc 3)" },
                new Episode { SeasonNumber = 1, EpisodeNumber = 7, Title = "Final Fantasy VII (USA) (Update v1.2)" }
            };

            Mocker.GetMock<IEpisodeService>().Setup(c => c.GetEpisodeBySeries(It.IsAny<int>()))
                .Returns(new List<Episode>());

            Subject.RefreshGameInfo(series, episodes);

            _insertedEpisodes.Should().HaveCount(4);
            _insertedEpisodes.Select(e => e.Title).Should().BeEquivalentTo(new[]
            {
                "Final Fantasy VII (USA) (v1.1) (Disc 1)",
                "Final Fantasy VII (USA) (v1.1) (Disc 2)",
                "Final Fantasy VII (USA) (v1.1) (Disc 3)",
                "Final Fantasy VII (USA) (Update v1.2)"
            });
        }

        [Test]
        public void should_insert_all_versions_when_in_completionist_mode()
        {
            var series = GetSeries();
            series.CollectionStrategy = CollectionStrategy.Preservationist;

            var episodes = new List<Episode>
            {
                new Episode { SeasonNumber = 1, EpisodeNumber = 1, Title = "Final Fantasy VII (USA) (Disc 1)" },
                new Episode { SeasonNumber = 1, EpisodeNumber = 2, Title = "Final Fantasy VII (USA) (Disc 2)" },
                new Episode { SeasonNumber = 1, EpisodeNumber = 3, Title = "Final Fantasy VII (USA) (Disc 3)" },
                new Episode { SeasonNumber = 1, EpisodeNumber = 4, Title = "Final Fantasy VII (USA) (v1.1) (Disc 1)" },
                new Episode { SeasonNumber = 1, EpisodeNumber = 5, Title = "Final Fantasy VII (USA) (v1.1) (Disc 2)" },
                new Episode { SeasonNumber = 1, EpisodeNumber = 6, Title = "Final Fantasy VII (USA) (v1.1) (Disc 3)" },
                new Episode { SeasonNumber = 1, EpisodeNumber = 7, Title = "Final Fantasy VII (USA) (Update v1.2)" }
            };

            Mocker.GetMock<IEpisodeService>().Setup(c => c.GetEpisodeBySeries(It.IsAny<int>()))
                .Returns(new List<Episode>());

            Subject.RefreshGameInfo(series, episodes);

            _insertedEpisodes.Should().HaveCount(7);
        }

        [Test]
        public void should_delete_older_versions_when_switching_to_1g1r_mode_unless_file_on_disk()
        {
            var series = GetSeries();
            series.CollectionStrategy = CollectionStrategy.OneGameOneRom;

            var oldVersionWithoutFile = new Episode
            {
                Id = 1,
                SeriesId = series.Id,
                SeasonNumber = 1,
                EpisodeNumber = 1,
                Title = "Crash Bandicoot (USA) (v1.0)",
                EpisodeFileId = 0
            };

            var oldVersionWithFile = new Episode
            {
                Id = 2,
                SeriesId = series.Id,
                SeasonNumber = 1,
                EpisodeNumber = 2,
                Title = "Crash Bandicoot (USA) (v1.1)",
                EpisodeFileId = 99
            };

            var newestVersion = new Episode
            {
                Id = 3,
                SeriesId = series.Id,
                SeasonNumber = 1,
                EpisodeNumber = 3,
                Title = "Crash Bandicoot (USA) (v1.2)",
                EpisodeFileId = 0
            };

            var existingEpisodes = new List<Episode> { oldVersionWithoutFile, oldVersionWithFile, newestVersion };
            var remoteEpisodes = new List<Episode>
            {
                new Episode { SeasonNumber = 1, EpisodeNumber = 1, Title = "Crash Bandicoot (USA) (v1.0)" },
                new Episode { SeasonNumber = 1, EpisodeNumber = 2, Title = "Crash Bandicoot (USA) (v1.1)" },
                new Episode { SeasonNumber = 1, EpisodeNumber = 3, Title = "Crash Bandicoot (USA) (v1.2)" }
            };

            Mocker.GetMock<IEpisodeService>().Setup(c => c.GetEpisodeBySeries(It.IsAny<int>()))
                .Returns(existingEpisodes);

            Subject.RefreshGameInfo(series, remoteEpisodes);

            _deletedEpisodes.Should().ContainSingle(e => e.Id == 1 && e.Title == "Crash Bandicoot (USA) (v1.0)");
            _deletedEpisodes.Select(e => e.Id).Should().NotContain(new[] { 2, 3 });
            _updatedEpisodes.Should().BeEmpty();
        }

        [Test]
        public void should_prune_invalid_game_titles_like_en_world_during_refresh()
        {
            var series = GetSeries();
            var invalidGame = new Episode
            {
                Id = 999,
                SeriesId = series.Id,
                SeasonNumber = 4,
                EpisodeNumber = 1,
                Title = "(EN) (WORLD)",
                EpisodeFileId = 0
            };

            var validGame = new Episode
            {
                Id = 1000,
                SeriesId = series.Id,
                SeasonNumber = 1,
                EpisodeNumber = 1,
                Title = "Super Mario World",
                EpisodeFileId = 0
            };

            Mocker.GetMock<IEpisodeService>().Setup(c => c.GetEpisodeBySeries(It.IsAny<int>()))
                .Returns(new List<Episode> { invalidGame, validGame });

            var remoteEpisodes = new List<Episode>
            {
                new Episode { SeasonNumber = 1, EpisodeNumber = 1, Title = "Super Mario World" }
            };

            Subject.RefreshGameInfo(series, remoteEpisodes);

            _deletedEpisodes.Should().Contain(e => e.Id == 999 && e.Title == "(EN) (WORLD)");
            _deletedEpisodes.Should().NotContain(e => e.Id == 1000);
            _updatedEpisodes.Should().BeEmpty();
        }
    }
}
