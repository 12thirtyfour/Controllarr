using System;
using System.Collections.Generic;
using System.Linq;
using Controllarr.Common.Extensions;
using Controllarr.Core.Games;
using Controllarr.Core.Languages;
using Controllarr.Core.Platforms;
using Controllarr.Core.Test.Framework;
using Controllarr.Test.Common;
using FizzWare.NBuilder;
using FluentAssertions;
using Moq;
using NUnit.Framework;

namespace Controllarr.Core.Test.PlatformTests
{
    [TestFixture]
    public class RefreshGameServiceFixture : CoreTest<RefreshGameService>
    {
        private List<Game> _insertedEpisodes;
        private List<Game> _updatedEpisodes;
        private List<Game> _deletedEpisodes;
        private Tuple<Platform, List<Game>> _gameOfThrones;

        [OneTimeSetUp]
        public void TestFixture()
        {
            var series = Builder<Platform>.CreateNew()
                .With(s => s.Id = 121361)
                .With(s => s.Title = "Super Mario World")
                .With(s => s.CleanTitle = "supermarioworld")
                .With(s => s.Status = SeriesStatusType.Continuing)
                .With(s => s.Seasons = new List<Region>
                {
                    new Region { RegionNumber = 1, Monitored = true },
                    new Region { RegionNumber = 2, Monitored = true }
                })
                .Build();

            var episodes = new List<Game>();
            for (var season = 1; season <= 2; season++)
            {
                for (var ep = 1; ep <= 10; ep++)
                {
                    episodes.Add(new Game
                    {
                        Id = ((season - 1) * 10) + ep,
                        PlatformId = series.Id,
                        RegionNumber = season,
                        GameNumber = ep,
                        Title = $"Episode {season}x{ep}",
                        ReleaseDateUtc = DateTime.UtcNow.AddDays(-100 + (((season - 1) * 10) + ep)),
                        Monitored = true
                    });
                }
            }

            _gameOfThrones = new Tuple<Platform, List<Game>>(series, episodes);
        }

        private List<Game> GetEpisodes()
        {
            return _gameOfThrones.Item2.JsonClone();
        }

        private Platform GetSeries()
        {
            var series = _gameOfThrones.Item1.JsonClone();

            return series;
        }

        [SetUp]
        public void Setup()
        {
            _insertedEpisodes = new List<Game>();
            _updatedEpisodes = new List<Game>();
            _deletedEpisodes = new List<Game>();

            Mocker.GetMock<IGameService>().Setup(c => c.InsertMany(It.IsAny<List<Game>>()))
                .Callback<List<Game>>(e => _insertedEpisodes = e);

            Mocker.GetMock<IGameService>().Setup(c => c.UpdateMany(It.IsAny<List<Game>>()))
                .Callback<List<Game>>(e => _updatedEpisodes = e);

            Mocker.GetMock<IGameService>().Setup(c => c.DeleteMany(It.IsAny<List<Game>>()))
                .Callback<List<Game>>(e => _deletedEpisodes = e);
        }

        [Test]
        public void should_create_all_when_no_existing_episodes()
        {
            Mocker.GetMock<IGameService>().Setup(c => c.GetEpisodeBySeries(It.IsAny<int>()))
                .Returns(new List<Game>());

            Subject.RefreshGameInfo(GetSeries(), GetEpisodes());

            _insertedEpisodes.Should().HaveSameCount(GetEpisodes());
            _updatedEpisodes.Should().BeEmpty();
            _deletedEpisodes.Should().BeEmpty();

            ExceptionVerification.ExpectedWarns(1);
        }

        [Test]
        public void should_skip_update_when_all_existing_episodes_are_unchanged()
        {
            Mocker.GetMock<IGameService>().Setup(c => c.GetEpisodeBySeries(It.IsAny<int>()))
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

            Mocker.GetMock<IGameService>().Setup(c => c.GetEpisodeBySeries(It.IsAny<int>()))
                .Returns(existing);

            Subject.RefreshGameInfo(GetSeries(), remote);

            _insertedEpisodes.Should().BeEmpty();
            _updatedEpisodes.Should().ContainSingle(e => e.Id == remote[0].Id && e.Title == "Super Mario World (Updated)");
            _deletedEpisodes.Should().BeEmpty();
        }

        [Test]
        public void should_delete_all_when_all_existing_episodes_are_gone_from_datasource()
        {
            Mocker.GetMock<IGameService>().Setup(c => c.GetEpisodeBySeries(It.IsAny<int>()))
                .Returns(GetEpisodes());

            Subject.RefreshGameInfo(GetSeries(), new List<Game>());

            _insertedEpisodes.Should().BeEmpty();
            _updatedEpisodes.Should().BeEmpty();
            _deletedEpisodes.Should().HaveSameCount(GetEpisodes());
        }

        [Test]
        public void should_delete_duplicated_episodes_based_on_season_episode_number()
        {
            var duplicateEpisodes = GetEpisodes().Skip(5).Take(2).ToList();

            Mocker.GetMock<IGameService>().Setup(c => c.GetEpisodeBySeries(It.IsAny<int>()))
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
            series.Seasons = new List<Region>();
            series.Seasons.Add(new Region { RegionNumber = 1, Monitored = false });

            var episodes = GetEpisodes();

            episodes.ForEach(e => e.Monitored = true);

            Mocker.GetMock<IGameService>().Setup(c => c.GetEpisodeBySeries(It.IsAny<int>()))
                .Returns(episodes);

            Subject.RefreshGameInfo(series, GetEpisodes());

            episodes.Should().OnlyContain(e => e.Monitored == true);
            _updatedEpisodes.Should().BeEmpty();
        }

        [Test]
        public void should_not_set_monitored_status_for_old_episodes_to_false_if_episodes_existed()
        {
            var series = GetSeries();
            series.Seasons = new List<Region>();
            series.Seasons.Add(new Region { RegionNumber = 1, Monitored = true });

            var episodes = GetEpisodes().OrderBy(v => v.RegionNumber).ThenBy(v => v.GameNumber).Take(5).ToList();

            episodes[1].ReleaseDateUtc = DateTime.UtcNow.AddDays(-15);
            episodes[2].ReleaseDateUtc = DateTime.UtcNow.AddDays(-10);
            episodes[3].ReleaseDateUtc = DateTime.UtcNow.AddDays(1);

            var existingEpisodes = episodes.Skip(4).ToList();

            Mocker.GetMock<IGameService>().Setup(c => c.GetEpisodeBySeries(It.IsAny<int>()))
                .Returns(existingEpisodes);

            Subject.RefreshGameInfo(series, episodes);

            _insertedEpisodes = _insertedEpisodes.OrderBy(v => v.GameNumber).ToList();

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
            Mocker.GetMock<IGameService>().Setup(c => c.GetEpisodeBySeries(It.IsAny<int>()))
                .Returns(new List<Game>());

            var episodes = Builder<Game>.CreateListOfSize(5)
                                           .TheFirst(2)
                                           .With(e => e.RegionNumber = 1)
                                           .With(e => e.GameNumber = 1)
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
            Mocker.GetMock<IGameService>().Setup(c => c.GetEpisodeBySeries(It.IsAny<int>()))
                .Returns(new List<Game>());

            var episodes = Builder<Game>.CreateListOfSize(1)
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
            series.Seasons = new List<Region>();
            series.Seasons.Add(new Region { RegionNumber = 1, Monitored = true });

            var episodes = Builder<Game>.CreateListOfSize(2)
                .All()
                .With(e => e.RegionNumber = 1)
                .Build()
                .ToList();

            var existingEpisode = new Game
            {
                RegionNumber = episodes[0].RegionNumber,
                GameNumber = episodes[0].GameNumber,
                Monitored = true
            };

            Mocker.GetMock<IGameService>().Setup(c => c.GetEpisodeBySeries(It.IsAny<int>()))
                .Returns(new List<Game> { existingEpisode });

            Subject.RefreshGameInfo(series, episodes);

            _updatedEpisodes.Should().HaveCount(1);
            _insertedEpisodes.Should().HaveCount(1);
            _insertedEpisodes.Should().OnlyContain(e => e.Monitored == true);
        }

        [Test]
        public void should_not_monitor_new_episode_if_season_is_not_monitored()
        {
            var series = GetSeries();
            series.Seasons = new List<Region>();
            series.Seasons.Add(new Region { RegionNumber = 1, Monitored = false });

            var episodes = Builder<Game>.CreateListOfSize(2)
                .All()
                .With(e => e.RegionNumber = 1)
                .Build()
                .ToList();

            var existingEpisode = new Game
            {
                RegionNumber = episodes[0].RegionNumber,
                GameNumber = episodes[0].GameNumber,
                Monitored = true
            };

            Mocker.GetMock<IGameService>().Setup(c => c.GetEpisodeBySeries(It.IsAny<int>()))
                .Returns(new List<Game> { existingEpisode });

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

            var episodes = new List<Game>
            {
                new Game { RegionNumber = 1, GameNumber = 1, Title = "Final Fantasy VII (USA) (Disc 1)" },
                new Game { RegionNumber = 1, GameNumber = 2, Title = "Final Fantasy VII (USA) (Disc 2)" },
                new Game { RegionNumber = 1, GameNumber = 3, Title = "Final Fantasy VII (USA) (Disc 3)" },
                new Game { RegionNumber = 1, GameNumber = 4, Title = "Final Fantasy VII (USA) (v1.1) (Disc 1)" },
                new Game { RegionNumber = 1, GameNumber = 5, Title = "Final Fantasy VII (USA) (v1.1) (Disc 2)" },
                new Game { RegionNumber = 1, GameNumber = 6, Title = "Final Fantasy VII (USA) (v1.1) (Disc 3)" },
                new Game { RegionNumber = 1, GameNumber = 7, Title = "Final Fantasy VII (USA) (Update v1.2)" }
            };

            Mocker.GetMock<IGameService>().Setup(c => c.GetEpisodeBySeries(It.IsAny<int>()))
                .Returns(new List<Game>());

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

            var episodes = new List<Game>
            {
                new Game { RegionNumber = 1, GameNumber = 1, Title = "Final Fantasy VII (USA) (Disc 1)" },
                new Game { RegionNumber = 1, GameNumber = 2, Title = "Final Fantasy VII (USA) (Disc 2)" },
                new Game { RegionNumber = 1, GameNumber = 3, Title = "Final Fantasy VII (USA) (Disc 3)" },
                new Game { RegionNumber = 1, GameNumber = 4, Title = "Final Fantasy VII (USA) (v1.1) (Disc 1)" },
                new Game { RegionNumber = 1, GameNumber = 5, Title = "Final Fantasy VII (USA) (v1.1) (Disc 2)" },
                new Game { RegionNumber = 1, GameNumber = 6, Title = "Final Fantasy VII (USA) (v1.1) (Disc 3)" },
                new Game { RegionNumber = 1, GameNumber = 7, Title = "Final Fantasy VII (USA) (Update v1.2)" }
            };

            Mocker.GetMock<IGameService>().Setup(c => c.GetEpisodeBySeries(It.IsAny<int>()))
                .Returns(new List<Game>());

            Subject.RefreshGameInfo(series, episodes);

            _insertedEpisodes.Should().HaveCount(7);
        }

        [Test]
        public void should_delete_older_versions_when_switching_to_1g1r_mode_unless_file_on_disk()
        {
            var series = GetSeries();
            series.CollectionStrategy = CollectionStrategy.OneGameOneRom;

            var oldVersionWithoutFile = new Game
            {
                Id = 1,
                PlatformId = series.Id,
                RegionNumber = 1,
                GameNumber = 1,
                Title = "Crash Bandicoot (USA) (v1.0)",
                RomFileId = 0
            };

            var oldVersionWithFile = new Game
            {
                Id = 2,
                PlatformId = series.Id,
                RegionNumber = 1,
                GameNumber = 2,
                Title = "Crash Bandicoot (USA) (v1.1)",
                RomFileId = 99
            };

            var newestVersion = new Game
            {
                Id = 3,
                PlatformId = series.Id,
                RegionNumber = 1,
                GameNumber = 3,
                Title = "Crash Bandicoot (USA) (v1.2)",
                RomFileId = 0
            };

            var existingEpisodes = new List<Game> { oldVersionWithoutFile, oldVersionWithFile, newestVersion };
            var remoteEpisodes = new List<Game>
            {
                new Game { RegionNumber = 1, GameNumber = 1, Title = "Crash Bandicoot (USA) (v1.0)" },
                new Game { RegionNumber = 1, GameNumber = 2, Title = "Crash Bandicoot (USA) (v1.1)" },
                new Game { RegionNumber = 1, GameNumber = 3, Title = "Crash Bandicoot (USA) (v1.2)" }
            };

            Mocker.GetMock<IGameService>().Setup(c => c.GetEpisodeBySeries(It.IsAny<int>()))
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
            var invalidGame = new Game
            {
                Id = 999,
                PlatformId = series.Id,
                RegionNumber = 4,
                GameNumber = 1,
                Title = "(EN) (WORLD)",
                RomFileId = 0
            };

            var validGame = new Game
            {
                Id = 1000,
                PlatformId = series.Id,
                RegionNumber = 1,
                GameNumber = 1,
                Title = "Super Mario World",
                RomFileId = 0
            };

            Mocker.GetMock<IGameService>().Setup(c => c.GetEpisodeBySeries(It.IsAny<int>()))
                .Returns(new List<Game> { invalidGame, validGame });

            var remoteEpisodes = new List<Game>
            {
                new Game { RegionNumber = 1, GameNumber = 1, Title = "Super Mario World" }
            };

            Subject.RefreshGameInfo(series, remoteEpisodes);

            _deletedEpisodes.Should().Contain(e => e.Id == 999 && e.Title == "(EN) (WORLD)");
            _deletedEpisodes.Should().NotContain(e => e.Id == 1000);
            _updatedEpisodes.Should().BeEmpty();
        }

        [Test]
        public void should_not_steal_rom_file_bindings_when_new_game_shifts_game_numbers()
        {
            var series = GetSeries();
            var existingGames = new List<Game>
            {
                new Game { Id = 1, PlatformId = series.Id, CatalogId = 1001, RegionNumber = 6, GameNumber = 1, Title = "Trick Shot Edit", FinaleType = "Trick Shot Hack", RomFileId = 101 },
                new Game { Id = 2, PlatformId = series.Id, CatalogId = 1002, RegionNumber = 6, GameNumber = 2, Title = "Trolls Adventure", FinaleType = "Adventure Hack", RomFileId = 102 },
                new Game { Id = 3, PlatformId = series.Id, CatalogId = 1003, RegionNumber = 6, GameNumber = 3, Title = "Tron", FinaleType = "Surround Hack", RomFileId = 103 }
            };

            Mocker.GetMock<IGameService>().Setup(c => c.GetEpisodeBySeries(It.IsAny<int>()))
                .Returns(existingGames);

            var remoteGames = new List<Game>
            {
                new Game { CatalogId = 9999, RegionNumber = 6, GameNumber = 1, Title = "Treasure Island", FinaleType = "ROM Hack" },
                new Game { CatalogId = 1001, RegionNumber = 6, GameNumber = 2, Title = "Trick Shot Edit", FinaleType = "Trick Shot Hack" },
                new Game { CatalogId = 1002, RegionNumber = 6, GameNumber = 3, Title = "Trolls Adventure", FinaleType = "Adventure Hack" },
                new Game { CatalogId = 1003, RegionNumber = 6, GameNumber = 4, Title = "Tron", FinaleType = "Surround Hack" }
            };

            Subject.RefreshGameInfo(series, remoteGames);

            _deletedEpisodes.Should().BeEmpty();
            _insertedEpisodes.Should().ContainSingle(g => g.Title == "Treasure Island" && g.RomFileId == 0 && g.GameNumber == 1);
            _updatedEpisodes.Should().HaveCount(3);
            _updatedEpisodes.Should().ContainSingle(g => g.Id == 1 && g.Title == "Trick Shot Edit" && g.RomFileId == 101 && g.GameNumber == 2);
            _updatedEpisodes.Should().ContainSingle(g => g.Id == 2 && g.Title == "Trolls Adventure" && g.RomFileId == 102 && g.GameNumber == 3);
            _updatedEpisodes.Should().ContainSingle(g => g.Id == 3 && g.Title == "Tron" && g.RomFileId == 103 && g.GameNumber == 4);
        }

        [Test]
        public void should_never_steal_row_with_rom_file_by_game_number_when_game_removed_and_replaced()
        {
            var series = GetSeries();
            var existingGames = new List<Game>
            {
                new Game { Id = 10, PlatformId = series.Id, CatalogId = 500, RegionNumber = 6, GameNumber = 1, Title = "Old Hack", FinaleType = "ROM Hack", RomFileId = 200 }
            };

            Mocker.GetMock<IGameService>().Setup(c => c.GetEpisodeBySeries(It.IsAny<int>()))
                .Returns(existingGames);

            var remoteGames = new List<Game>
            {
                new Game { CatalogId = 600, RegionNumber = 6, GameNumber = 1, Title = "Completely Different Hack", FinaleType = "ROM Hack" }
            };

            Subject.RefreshGameInfo(series, remoteGames);

            _deletedEpisodes.Should().ContainSingle(g => g.Id == 10 && g.Title == "Old Hack");
            _insertedEpisodes.Should().ContainSingle(g => g.Title == "Completely Different Hack" && g.RomFileId == 0);
            _updatedEpisodes.Should().BeEmpty();
        }
    }
}
