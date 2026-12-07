using System.Collections.Generic;
using System.Linq;
using FizzWare.NBuilder;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Core.Games;
using NzbDrone.Core.Platforms;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.PlatformTests.GameMonitoredServiceTests
{
    [TestFixture]
    public class SetGameMonitoredFixture : CoreTest<GameMonitoredService>
    {
        private Platform _series;

        [SetUp]
        public void Setup()
        {
            _series = Builder<Platform>.CreateNew()
                                     .With(s => s.Status = SeriesStatusType.Continuing)
                                     .With(s => s.Seasons = new List<Region>
                                                            {
                                                                new Region { SeasonNumber = 0, Monitored = true },
                                                                new Region { SeasonNumber = 1, Monitored = true },
                                                                new Region { SeasonNumber = 2, Monitored = true }
                                                            })
                                     .Build();

            GivenMonitoredSeasons(_series.Seasons.Where(s => s.SeasonNumber > 0 && s.Monitored)
                                                 .Select(s => s.SeasonNumber)
                                                 .ToArray());
        }

        private void GivenMonitoredSeasons(params int[] seasonNumbers)
        {
            Mocker.GetMock<IEpisodeService>()
                  .Setup(s => s.SetEpisodeMonitoredBySeries(It.IsAny<int>(), It.IsAny<MonitorTypes>(), It.IsAny<int>(), It.IsAny<int>()))
                  .Returns(seasonNumbers.ToList());
        }

        [Test]
        public void should_update_series_without_changing_episodes_when_options_are_null()
        {
            Subject.SetGameMonitoredStatus(_series, null);

            Mocker.GetMock<ISeriesService>()
                  .Verify(v => v.UpdateSeries(It.IsAny<Platform>(), It.IsAny<bool>(), It.IsAny<bool>()), Times.Once());

            Mocker.GetMock<IEpisodeService>()
                  .Verify(v => v.SetEpisodeMonitoredBySeries(It.IsAny<int>(), It.IsAny<MonitorTypes>(), It.IsAny<int>(), It.IsAny<int>()), Times.Never());
        }

        [Test]
        public void should_do_nothing_when_skip()
        {
            Subject.SetGameMonitoredStatus(_series, new MonitoringOptions { Monitor = MonitorTypes.Skip });

            Mocker.GetMock<IEpisodeService>()
                  .Verify(v => v.SetEpisodeMonitoredBySeries(It.IsAny<int>(), It.IsAny<MonitorTypes>(), It.IsAny<int>(), It.IsAny<int>()), Times.Never());

            Mocker.GetMock<ISeriesService>()
                  .Verify(v => v.UpdateSeries(It.IsAny<Platform>(), It.IsAny<bool>(), It.IsAny<bool>()), Times.Never());
        }

        [Test]
        public void should_apply_monitored_status_with_first_and_last_season()
        {
            Subject.SetGameMonitoredStatus(_series, new MonitoringOptions { Monitor = MonitorTypes.Missing });

            Mocker.GetMock<IEpisodeService>()
                  .Verify(v => v.SetEpisodeMonitoredBySeries(_series.Id, MonitorTypes.Missing, 1, 2), Times.Once());
        }

        [Test]
        public void should_monitor_region_when_monitoring_all()
        {
            Subject.SetGameMonitoredStatus(_series, new MonitoringOptions { Monitor = MonitorTypes.All });

            VerifySeasonMonitored(2);
        }

        [Test]
        public void should_monitor_season_with_monitored_episodes()
        {
            GivenMonitoredSeasons(1);

            Subject.SetGameMonitoredStatus(_series, new MonitoringOptions { Monitor = MonitorTypes.Missing });

            VerifySeasonMonitored(1);
            VerifySeasonNotMonitored(2);
        }

        [Test]
        public void should_unmonitor_seasons_without_monitored_episodes()
        {
            GivenMonitoredSeasons();

            Subject.SetGameMonitoredStatus(_series, new MonitoringOptions { Monitor = MonitorTypes.None });

            VerifySeasonNotMonitored(0);
            VerifySeasonNotMonitored(1);
            VerifySeasonNotMonitored(2);
        }

        [Test]
        public void should_monitor_only_latest_revision_for_catalog_platform_when_1g1r_and_latest_revision_preference()
        {
            var catalogSeries = Builder<Platform>.CreateNew()
                .With(s => s.CatalogId = 90001)
                .With(s => s.CollectionStrategy = CollectionStrategy.OneGameOneRom)
                .With(s => s.RevisionPreference = RevisionPreference.LatestRevision)
                .With(s => s.Seasons = new List<Region>
                {
                    new Region { SeasonNumber = 0, Monitored = false },
                    new Region { SeasonNumber = 1, Monitored = true },
                    new Region { SeasonNumber = 5, Monitored = false },
                    new Region { SeasonNumber = 6, Monitored = false }
                })
                .Build();

            var ep1 = new Game { Id = 101, PlatformId = catalogSeries.Id, RegionNumber = 1, Title = "Super Mario Bros. (USA) (v1.0)", Monitored = true };
            var ep2 = new Game { Id = 102, PlatformId = catalogSeries.Id, RegionNumber = 1, Title = "Super Mario Bros. (USA) (v1.1)", Monitored = true };
            var ep3 = new Game { Id = 103, PlatformId = catalogSeries.Id, RegionNumber = 1, Title = "The Legend of Zelda (USA)", Monitored = true };

            Mocker.GetMock<IEpisodeService>()
                  .Setup(s => s.GetEpisodeBySeries(catalogSeries.Id))
                  .Returns(new List<Game> { ep1, ep2, ep3 });

            Mocker.GetMock<IEpisodeService>()
                  .Setup(s => s.SetEpisodeMonitoredBySeries(It.IsAny<int>(), It.IsAny<MonitorTypes>(), It.IsAny<int>(), It.IsAny<int>()))
                  .Returns(new List<int> { 1 });

            Subject.SetGameMonitoredStatus(catalogSeries, new MonitoringOptions { Monitor = MonitorTypes.All });

            ep1.Monitored.Should().BeFalse();
            ep2.Monitored.Should().BeTrue();
            ep3.Monitored.Should().BeTrue();
        }

        [Test]
        public void should_monitor_only_initial_release_for_catalog_platform_when_1g1r_and_initial_release_preference()
        {
            var catalogSeries = Builder<Platform>.CreateNew()
                .With(s => s.CatalogId = 90001)
                .With(s => s.CollectionStrategy = CollectionStrategy.OneGameOneRom)
                .With(s => s.RevisionPreference = RevisionPreference.InitialRelease)
                .With(s => s.Seasons = new List<Region>
                {
                    new Region { SeasonNumber = 0, Monitored = false },
                    new Region { SeasonNumber = 1, Monitored = true },
                    new Region { SeasonNumber = 5, Monitored = false },
                    new Region { SeasonNumber = 6, Monitored = false }
                })
                .Build();

            var ep1 = new Game { Id = 101, PlatformId = catalogSeries.Id, RegionNumber = 1, Title = "Super Mario Bros. (USA) (v1.0)", Monitored = true };
            var ep2 = new Game { Id = 102, PlatformId = catalogSeries.Id, RegionNumber = 1, Title = "Super Mario Bros. (USA) (v1.1)", Monitored = true };
            var ep3 = new Game { Id = 103, PlatformId = catalogSeries.Id, RegionNumber = 1, Title = "The Legend of Zelda (USA)", Monitored = true };

            Mocker.GetMock<IEpisodeService>()
                  .Setup(s => s.GetEpisodeBySeries(catalogSeries.Id))
                  .Returns(new List<Game> { ep1, ep2, ep3 });

            Mocker.GetMock<IEpisodeService>()
                  .Setup(s => s.SetEpisodeMonitoredBySeries(It.IsAny<int>(), It.IsAny<MonitorTypes>(), It.IsAny<int>(), It.IsAny<int>()))
                  .Returns(new List<int> { 1 });

            Subject.SetGameMonitoredStatus(catalogSeries, new MonitoringOptions { Monitor = MonitorTypes.All });

            ep1.Monitored.Should().BeTrue();
            ep2.Monitored.Should().BeFalse();
            ep3.Monitored.Should().BeTrue();
        }

        [Test]
        public void should_monitor_all_revisions_for_catalog_platform_when_preservationist_strategy()
        {
            var catalogSeries = Builder<Platform>.CreateNew()
                .With(s => s.CatalogId = 90001)
                .With(s => s.CollectionStrategy = CollectionStrategy.Preservationist)
                .With(s => s.Seasons = new List<Region>
                {
                    new Region { SeasonNumber = 0, Monitored = false },
                    new Region { SeasonNumber = 1, Monitored = true },
                    new Region { SeasonNumber = 5, Monitored = false },
                    new Region { SeasonNumber = 6, Monitored = false }
                })
                .Build();

            var ep1 = new Game { Id = 101, PlatformId = catalogSeries.Id, RegionNumber = 1, Title = "Super Mario Bros. (USA) (v1.0)", Monitored = true };
            var ep2 = new Game { Id = 102, PlatformId = catalogSeries.Id, RegionNumber = 1, Title = "Super Mario Bros. (USA) (v1.1)", Monitored = true };

            Mocker.GetMock<IEpisodeService>()
                  .Setup(s => s.GetEpisodeBySeries(catalogSeries.Id))
                  .Returns(new List<Game> { ep1, ep2 });

            Mocker.GetMock<IEpisodeService>()
                  .Setup(s => s.SetEpisodeMonitoredBySeries(It.IsAny<int>(), It.IsAny<MonitorTypes>(), It.IsAny<int>(), It.IsAny<int>()))
                  .Returns(new List<int> { 1 });

            Subject.SetGameMonitoredStatus(catalogSeries, new MonitoringOptions { Monitor = MonitorTypes.All });

            ep1.Monitored.Should().BeTrue();
            ep2.Monitored.Should().BeTrue();
        }

        [Test]
        public void should_mark_catalog_special_seasons_monitored_when_monitoring_all()
        {
            var catalogSeries = Builder<Platform>.CreateNew()
                .With(s => s.CatalogId = 90001)
                .With(s => s.CollectionStrategy = CollectionStrategy.OneGameOneRom)
                .With(s => s.RevisionPreference = RevisionPreference.LatestRevision)
                .With(s => s.Seasons = new List<Region>
                {
                    new Region { SeasonNumber = 0, Monitored = false },
                    new Region { SeasonNumber = 1, Monitored = true },
                    new Region { SeasonNumber = 5, Monitored = false },
                    new Region { SeasonNumber = 6, Monitored = false }
                })
                .Build();

            var epPrototypes = new Game { Id = 200, PlatformId = catalogSeries.Id, RegionNumber = 0, Title = "Proto Game (USA)", Monitored = true };
            var epHomebrew = new Game { Id = 205, PlatformId = catalogSeries.Id, RegionNumber = 5, Title = "Homebrew Game (World)", Monitored = true };
            var epRomHacks = new Game { Id = 206, PlatformId = catalogSeries.Id, RegionNumber = 6, Title = "Rom Hack (World)", Monitored = true };

            Mocker.GetMock<IEpisodeService>()
                  .Setup(s => s.GetEpisodeBySeries(catalogSeries.Id))
                  .Returns(new List<Game> { epPrototypes, epHomebrew, epRomHacks });

            Mocker.GetMock<IEpisodeService>()
                  .Setup(s => s.SetEpisodeMonitoredBySeries(It.IsAny<int>(), It.IsAny<MonitorTypes>(), It.IsAny<int>(), It.IsAny<int>()))
                  .Returns(new List<int> { 1 });

            Subject.SetGameMonitoredStatus(catalogSeries, new MonitoringOptions { Monitor = MonitorTypes.All });

            catalogSeries.Seasons.Single(s => s.SeasonNumber == 0).Monitored.Should().BeTrue();
            catalogSeries.Seasons.Single(s => s.SeasonNumber == 5).Monitored.Should().BeTrue();
            catalogSeries.Seasons.Single(s => s.SeasonNumber == 6).Monitored.Should().BeTrue();
        }

        [Test]
        public void should_monitor_all_discs_for_selected_version_when_adding_multi_disc_game_with_1g1r()
        {
            var catalogSeries = Builder<Platform>.CreateNew()
                .With(s => s.CatalogId = 90001)
                .With(s => s.CollectionStrategy = CollectionStrategy.OneGamePerRegionPerConsole)
                .With(s => s.RevisionPreference = RevisionPreference.LatestRevision)
                .With(s => s.Seasons = new List<Region>
                {
                    new Region { SeasonNumber = 0, Monitored = false },
                    new Region { SeasonNumber = 1, Monitored = true },
                    new Region { SeasonNumber = 5, Monitored = false },
                    new Region { SeasonNumber = 6, Monitored = false }
                })
                .Build();

            var epDisc1 = new Game { Id = 301, PlatformId = catalogSeries.Id, RegionNumber = 1, Title = "Sewer Shark", FinaleType = "Disc 1", Monitored = false };
            var epDisc2 = new Game { Id = 302, PlatformId = catalogSeries.Id, RegionNumber = 1, Title = "Sewer Shark", FinaleType = "Disc 2", Monitored = false };

            Mocker.GetMock<IEpisodeService>()
                  .Setup(s => s.GetEpisodeBySeries(catalogSeries.Id))
                  .Returns(new List<Game> { epDisc1, epDisc2 });

            Mocker.GetMock<IEpisodeService>()
                  .Setup(s => s.SetEpisodeMonitoredBySeries(It.IsAny<int>(), It.IsAny<MonitorTypes>(), It.IsAny<int>(), It.IsAny<int>()))
                  .Returns(new List<int> { 1 });

            Subject.SetGameMonitoredStatus(catalogSeries, new MonitoringOptions { Monitor = MonitorTypes.All });

            epDisc1.Monitored.Should().BeTrue();
            epDisc2.Monitored.Should().BeTrue();
        }

        [Test]
        public void should_monitor_all_discs_of_preferred_version_and_unmonitor_older_version_discs_for_multi_disc_game()
        {
            var catalogSeries = Builder<Platform>.CreateNew()
                .With(s => s.CatalogId = 90001)
                .With(s => s.CollectionStrategy = CollectionStrategy.OneGamePerRegionPerConsole)
                .With(s => s.RevisionPreference = RevisionPreference.LatestRevision)
                .With(s => s.Seasons = new List<Region>
                {
                    new Region { SeasonNumber = 0, Monitored = false },
                    new Region { SeasonNumber = 1, Monitored = true },
                    new Region { SeasonNumber = 5, Monitored = false },
                    new Region { SeasonNumber = 6, Monitored = false }
                })
                .Build();

            var v1Disc1 = new Game { Id = 401, PlatformId = catalogSeries.Id, RegionNumber = 1, Title = "Night Trap", FinaleType = "Disc 1", Monitored = true };
            var v1Disc2 = new Game { Id = 402, PlatformId = catalogSeries.Id, RegionNumber = 1, Title = "Night Trap", FinaleType = "Disc 2", Monitored = true };
            var v2Disc1 = new Game { Id = 403, PlatformId = catalogSeries.Id, RegionNumber = 1, Title = "Night Trap", FinaleType = "Disc 1 • v1.1", Monitored = false };
            var v2Disc2 = new Game { Id = 404, PlatformId = catalogSeries.Id, RegionNumber = 1, Title = "Night Trap", FinaleType = "Disc 2 • v1.1", Monitored = false };

            Mocker.GetMock<IEpisodeService>()
                  .Setup(s => s.GetEpisodeBySeries(catalogSeries.Id))
                  .Returns(new List<Game> { v1Disc1, v1Disc2, v2Disc1, v2Disc2 });

            Mocker.GetMock<IEpisodeService>()
                  .Setup(s => s.SetEpisodeMonitoredBySeries(It.IsAny<int>(), It.IsAny<MonitorTypes>(), It.IsAny<int>(), It.IsAny<int>()))
                  .Returns(new List<int> { 1 });

            Subject.SetGameMonitoredStatus(catalogSeries, new MonitoringOptions { Monitor = MonitorTypes.All });

            v1Disc1.Monitored.Should().BeFalse();
            v1Disc2.Monitored.Should().BeFalse();
            v2Disc1.Monitored.Should().BeTrue();
            v2Disc2.Monitored.Should().BeTrue();
        }

        [Test]
        public void should_apply_1g1r_monitoring_for_retail_only_platforms_on_add()
        {
            var retailSeries = Builder<Platform>.CreateNew()
                .With(s => s.CatalogId = 90002)
                .With(s => s.CollectionStrategy = CollectionStrategy.OneGameOneRom)
                .With(s => s.RevisionPreference = RevisionPreference.LatestRevision)
                .With(s => s.Seasons = new List<Region>
                {
                    new Region { SeasonNumber = 1, Monitored = true },
                    new Region { SeasonNumber = 2, Monitored = true }
                })
                .Build();

            var usaV1 = new Game { Id = 501, PlatformId = retailSeries.Id, RegionNumber = 1, Title = "Sonic The Hedgehog (USA)", FinaleType = "Retail (v1.0)", Monitored = true };
            var usaV2 = new Game { Id = 502, PlatformId = retailSeries.Id, RegionNumber = 1, Title = "Sonic The Hedgehog (USA) (Rev 1)", FinaleType = "Rev 1", Monitored = false };
            var eurV1 = new Game { Id = 503, PlatformId = retailSeries.Id, RegionNumber = 2, Title = "Sonic The Hedgehog (Europe)", FinaleType = "Retail (v1.0)", Monitored = true };

            var episodes = new List<Game> { usaV1, usaV2, eurV1 };

            Mocker.GetMock<IEpisodeService>()
                  .Setup(s => s.GetEpisodeBySeries(retailSeries.Id))
                  .Returns(episodes);

            Mocker.GetMock<IEpisodeService>()
                  .Setup(s => s.SetEpisodeMonitoredBySeries(It.IsAny<int>(), It.IsAny<MonitorTypes>(), It.IsAny<int>(), It.IsAny<int>()))
                  .Returns(new List<int> { 1, 2 });

            Subject.SetGameMonitoredStatus(retailSeries, new MonitoringOptions { Monitor = MonitorTypes.All });

            usaV1.Monitored.Should().BeFalse();
            usaV2.Monitored.Should().BeTrue();
            eurV1.Monitored.Should().BeFalse();
            Mocker.GetMock<IEpisodeService>()
                  .Verify(v => v.UpdateEpisodes(episodes), Times.Once());
        }

        [Test]
        public void should_monitor_both_preferred_base_game_and_preferred_update_in_1g1r()
        {
            var retailSeries = Builder<Platform>.CreateNew()
                .With(s => s.Id = 77)
                .With(s => s.CollectionStrategy = CollectionStrategy.OneGameOneRom)
                .With(s => s.RevisionPreference = RevisionPreference.LatestRevision)
                .With(s => s.EncryptionPreference = EncryptionPreference.NotEncrypted)
                .With(s => s.Seasons = new List<Region>
                {
                    new Region { SeasonNumber = 1, Monitored = true }
                })
                .Build();

            var baseV1 = new Game { Id = 601, PlatformId = retailSeries.Id, RegionNumber = 1, Title = "Pokemon Moon (USA)", FinaleType = "Retail (v1.0)", Monitored = true };
            var baseV2 = new Game { Id = 602, PlatformId = retailSeries.Id, RegionNumber = 1, Title = "Pokemon Moon (USA) (Rev 1)", FinaleType = "Rev 1", Monitored = false };
            var updV1 = new Game { Id = 603, PlatformId = retailSeries.Id, RegionNumber = 1, Title = "Pokemon Moon (USA) (Update v1.1)", FinaleType = "Update v1.1", Monitored = false };
            var updV2 = new Game { Id = 604, PlatformId = retailSeries.Id, RegionNumber = 1, Title = "Pokemon Moon (USA) (Update v1.2)", FinaleType = "Update v1.2", Monitored = false };
            var dlc = new Game { Id = 605, PlatformId = retailSeries.Id, RegionNumber = 1, Title = "Pokemon Moon (USA) (DLC)", FinaleType = "DLC • Expansion", Monitored = false };

            var episodes = new List<Game> { baseV1, baseV2, updV1, updV2, dlc };

            Mocker.GetMock<IEpisodeService>()
                  .Setup(s => s.GetEpisodeBySeries(retailSeries.Id))
                  .Returns(episodes);

            Mocker.GetMock<IEpisodeService>()
                  .Setup(s => s.SetEpisodeMonitoredBySeries(It.IsAny<int>(), It.IsAny<MonitorTypes>(), It.IsAny<int>(), It.IsAny<int>()))
                  .Returns(new List<int> { 1 });

            Subject.SetGameMonitoredStatus(retailSeries, new MonitoringOptions { Monitor = MonitorTypes.All });

            baseV1.Monitored.Should().BeFalse();
            baseV2.Monitored.Should().BeTrue();
            updV1.Monitored.Should().BeFalse();
            updV2.Monitored.Should().BeTrue();
            dlc.Monitored.Should().BeTrue();

            Mocker.GetMock<IEpisodeService>()
                  .Verify(v => v.UpdateEpisodes(It.Is<List<Game>>(l => l.SequenceEqual(new[] { baseV1, baseV2, updV2, dlc }))), Times.Once());
        }

        [Test]
        public void should_monitor_only_default_region_from_ui_settings()
        {
            var platform = Builder<Platform>.CreateNew()
                .With(s => s.CollectionStrategy = CollectionStrategy.Preservationist)
                .With(s => s.Seasons = new List<Region>
                {
                    new Region { SeasonNumber = 0, Monitored = false },
                    new Region { SeasonNumber = 1, Monitored = false },
                    new Region { SeasonNumber = 2, Monitored = false },
                    new Region { SeasonNumber = 3, Monitored = false },
                    new Region { SeasonNumber = 5, Monitored = false },
                    new Region { SeasonNumber = 6, Monitored = false }
                })
                .Build();

            Mocker.GetMock<NzbDrone.Core.Configuration.IConfigService>()
                  .SetupGet(c => c.ConsoleRegion)
                  .Returns("EU");

            Mocker.GetMock<IEpisodeService>()
                  .Setup(s => s.SetEpisodeMonitoredBySeries(platform.Id, MonitorTypes.DefaultRegion, 2, It.IsAny<int>()))
                  .Returns(new List<int> { 2 });

            Subject.SetGameMonitoredStatus(platform, new MonitoringOptions { Monitor = MonitorTypes.DefaultRegion });

            VerifySeasonNotMonitored(0);
            VerifySeasonNotMonitored(1);
            VerifySeasonMonitored(2);
            VerifySeasonNotMonitored(3);
            VerifySeasonNotMonitored(5);
            VerifySeasonNotMonitored(6);
        }

        [Test]
        public void should_monitor_only_retail_regions_for_all_retail()
        {
            var platform = Builder<Platform>.CreateNew()
                .With(s => s.CollectionStrategy = CollectionStrategy.Preservationist)
                .With(s => s.Seasons = new List<Region>
                {
                    new Region { SeasonNumber = 0, Monitored = true },
                    new Region { SeasonNumber = 1, Monitored = false },
                    new Region { SeasonNumber = 2, Monitored = false },
                    new Region { SeasonNumber = 3, Monitored = false },
                    new Region { SeasonNumber = 4, Monitored = false },
                    new Region { SeasonNumber = 5, Monitored = true },
                    new Region { SeasonNumber = 6, Monitored = true },
                    new Region { SeasonNumber = 7, Monitored = true }
                })
                .Build();

            Mocker.GetMock<IEpisodeService>()
                  .Setup(s => s.SetEpisodeMonitoredBySeries(platform.Id, MonitorTypes.AllRetail, It.IsAny<int>(), It.IsAny<int>()))
                  .Returns(new List<int> { 1, 2, 3, 4 });

            Subject.SetGameMonitoredStatus(platform, new MonitoringOptions { Monitor = MonitorTypes.AllRetail });

            VerifySeasonNotMonitored(0);
            VerifySeasonMonitored(1);
            VerifySeasonMonitored(2);
            VerifySeasonMonitored(3);
            VerifySeasonMonitored(4);
            VerifySeasonNotMonitored(5);
            VerifySeasonNotMonitored(6);
            VerifySeasonNotMonitored(7);
        }

        [Test]
        public void should_monitor_only_non_retail_regions_for_non_retail()
        {
            var platform = Builder<Platform>.CreateNew()
                .With(s => s.CollectionStrategy = CollectionStrategy.Preservationist)
                .With(s => s.Seasons = new List<Region>
                {
                    new Region { SeasonNumber = 0, Monitored = false },
                    new Region { SeasonNumber = 1, Monitored = true },
                    new Region { SeasonNumber = 2, Monitored = true },
                    new Region { SeasonNumber = 3, Monitored = true },
                    new Region { SeasonNumber = 4, Monitored = true },
                    new Region { SeasonNumber = 5, Monitored = false },
                    new Region { SeasonNumber = 6, Monitored = false },
                    new Region { SeasonNumber = 7, Monitored = false },
                    new Region { SeasonNumber = 8, Monitored = false },
                    new Region { SeasonNumber = 9, Monitored = false }
                })
                .Build();

            Mocker.GetMock<IEpisodeService>()
                  .Setup(s => s.SetEpisodeMonitoredBySeries(platform.Id, MonitorTypes.NonRetail, It.IsAny<int>(), It.IsAny<int>()))
                  .Returns(new List<int> { 0, 5, 6, 7, 8, 9 });

            Subject.SetGameMonitoredStatus(platform, new MonitoringOptions { Monitor = MonitorTypes.NonRetail });

            VerifySeasonMonitored(0);
            VerifySeasonNotMonitored(1);
            VerifySeasonNotMonitored(2);
            VerifySeasonNotMonitored(3);
            VerifySeasonNotMonitored(4);
            VerifySeasonMonitored(5);
            VerifySeasonMonitored(6);
            VerifySeasonMonitored(7);
            VerifySeasonMonitored(8);
            VerifySeasonMonitored(9);
        }

        [Test]
        public void should_monitor_only_missing_entries_and_regions_when_missing()
        {
            var platform = Builder<Platform>.CreateNew()
                .With(s => s.CollectionStrategy = CollectionStrategy.Preservationist)
                .With(s => s.Seasons = new List<Region>
                {
                    new Region { SeasonNumber = 0, Monitored = false },
                    new Region { SeasonNumber = 1, Monitored = true },
                    new Region { SeasonNumber = 2, Monitored = true },
                    new Region { SeasonNumber = 8, Monitored = false }
                })
                .Build();

            var epUnlicensedMissing = new Game { Id = 100, PlatformId = platform.Id, RegionNumber = 0, RomFileId = 0, Title = "Unlicensed Game", Monitored = false };
            var epUsaMissing = new Game { Id = 101, PlatformId = platform.Id, RegionNumber = 1, RomFileId = 0, Title = "Missing Game (USA)", Monitored = false };
            var epUsaDownloaded = new Game { Id = 102, PlatformId = platform.Id, RegionNumber = 1, RomFileId = 42, Title = "Downloaded Game (USA)", Monitored = true };
            var epEurDownloaded = new Game { Id = 103, PlatformId = platform.Id, RegionNumber = 2, RomFileId = 43, Title = "Downloaded Game (EUR)", Monitored = true };
            var epBooksMissing = new Game { Id = 104, PlatformId = platform.Id, RegionNumber = 8, RomFileId = 0, Title = "Manual (USA)", Monitored = false };

            Mocker.GetMock<IEpisodeService>()
                  .Setup(s => s.GetEpisodeBySeries(platform.Id))
                  .Returns(new List<Game> { epUnlicensedMissing, epUsaMissing, epUsaDownloaded, epEurDownloaded, epBooksMissing });

            Mocker.GetMock<IEpisodeService>()
                  .Setup(s => s.SetEpisodeMonitoredBySeries(platform.Id, MonitorTypes.Missing, It.IsAny<int>(), It.IsAny<int>()))
                  .Returns(new List<int> { 0, 1, 8 });

            Subject.SetGameMonitoredStatus(platform, new MonitoringOptions { Monitor = MonitorTypes.Missing });

            VerifySeasonMonitored(0);
            VerifySeasonMonitored(1);
            VerifySeasonNotMonitored(2);
            VerifySeasonMonitored(8);

            epUnlicensedMissing.Monitored.Should().BeTrue();
            epUsaMissing.Monitored.Should().BeTrue();
            epUsaDownloaded.Monitored.Should().BeFalse();
            epEurDownloaded.Monitored.Should().BeFalse();
            epBooksMissing.Monitored.Should().BeTrue();
        }

        [Test]
        public void should_skip_update_episodes_when_no_episode_monitored_status_changed()
        {
            var platform = Builder<Platform>.CreateNew()
                .With(s => s.CollectionStrategy = CollectionStrategy.Preservationist)
                .With(s => s.Seasons = new List<Region>
                {
                    new Region { SeasonNumber = 1, Monitored = true }
                })
                .Build();

            var ep = new Game { Id = 200, PlatformId = platform.Id, RegionNumber = 1, RomFileId = 0, Title = "Already Monitored (USA)", Monitored = true };

            Mocker.GetMock<IEpisodeService>()
                  .Setup(s => s.GetEpisodeBySeries(platform.Id))
                  .Returns(new List<Game> { ep });

            Mocker.GetMock<IEpisodeService>()
                  .Setup(s => s.SetEpisodeMonitoredBySeries(platform.Id, MonitorTypes.All, It.IsAny<int>(), It.IsAny<int>()))
                  .Returns(new List<int> { 1 });

            Subject.SetGameMonitoredStatus(platform, new MonitoringOptions { Monitor = MonitorTypes.All });

            Mocker.GetMock<IEpisodeService>()
                  .Verify(v => v.UpdateEpisodes(It.IsAny<List<Game>>()), Times.Never());
        }

        private void VerifySeasonMonitored(int seasonNumber)
        {
            Mocker.GetMock<ISeriesService>()
                  .Verify(v => v.UpdateSeries(It.Is<Platform>(s => s.Seasons.Single(n => n.SeasonNumber == seasonNumber).Monitored), It.IsAny<bool>(), It.IsAny<bool>()));
        }

        private void VerifySeasonNotMonitored(int seasonNumber)
        {
            Mocker.GetMock<ISeriesService>()
                  .Verify(v => v.UpdateSeries(It.Is<Platform>(s => !s.Seasons.Single(n => n.SeasonNumber == seasonNumber).Monitored), It.IsAny<bool>(), It.IsAny<bool>()));
        }
    }
}
