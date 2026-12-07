using System.Collections.Generic;
using System.Linq;
using FizzWare.NBuilder;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Core.AutoTagging;
using NzbDrone.Core.Games;
using NzbDrone.Core.Platforms;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.PlatformTests.PlatformServiceTests
{
    [TestFixture]
    public class UpdatePlatformFixture : CoreTest<SeriesService>
    {
        private Series _fakeSeries;
        private Series _existingSeries;

        [SetUp]
        public void Setup()
        {
            _fakeSeries = Builder<Series>.CreateNew().Build();
            _existingSeries = Builder<Series>.CreateNew().Build();

            _fakeSeries.Seasons = new List<Season>
            {
                new Season { SeasonNumber = 1, Monitored = true },
                new Season { SeasonNumber = 2, Monitored = true }
            };

            _existingSeries.Seasons = new List<Season>
            {
                new Season { SeasonNumber = 1, Monitored = true },
                new Season { SeasonNumber = 2, Monitored = true }
            };

            Mocker.GetMock<IAutoTaggingService>()
                .Setup(s => s.GetTagChanges(It.IsAny<Series>()))
                .Returns(new AutoTaggingChanges());

            Mocker.GetMock<ISeriesRepository>()
                .Setup(s => s.Update(It.IsAny<Series>()))
                .Returns<Series>(r => r);
        }

        private void GivenExistingSeries()
        {
            Mocker.GetMock<ISeriesRepository>()
                  .Setup(s => s.Get(It.IsAny<int>()))
                  .Returns(_existingSeries);
        }

        [Test]
        public void should_not_update_episodes_if_season_hasnt_changed()
        {
            GivenExistingSeries();

            Subject.UpdateSeries(_fakeSeries);

            Mocker.GetMock<IEpisodeService>()
                  .Verify(v => v.SetEpisodeMonitoredBySeason(_fakeSeries.Id, It.IsAny<int>(), It.IsAny<bool>()), Times.Never());
        }

        [Test]
        public void should_update_series_when_it_changes()
        {
            GivenExistingSeries();
            var seasonNumber = 1;
            var monitored = false;

            _fakeSeries.Seasons.Single(s => s.SeasonNumber == seasonNumber).Monitored = monitored;

            Subject.UpdateSeries(_fakeSeries);

            Mocker.GetMock<IEpisodeService>()
                  .Verify(v => v.SetEpisodeMonitoredBySeason(_fakeSeries.Id, seasonNumber, monitored), Times.Once());

            Mocker.GetMock<IEpisodeService>()
                  .Verify(v => v.SetEpisodeMonitoredBySeason(_fakeSeries.Id, It.IsAny<int>(), It.IsAny<bool>()), Times.Once());
        }

        [Test]
        public void should_add_and_remove_tags()
        {
            GivenExistingSeries();
            var seasonNumber = 1;
            var monitored = false;

            _fakeSeries.Tags = new HashSet<int> { 1, 2 };
            _fakeSeries.Seasons.Single(s => s.SeasonNumber == seasonNumber).Monitored = monitored;

            Mocker.GetMock<IAutoTaggingService>()
                .Setup(s => s.GetTagChanges(_fakeSeries))
                .Returns(new AutoTaggingChanges
                {
                    TagsToAdd = new HashSet<int> { 3 },
                    TagsToRemove = new HashSet<int> { 1 }
                });

            var result = Subject.UpdateSeries(_fakeSeries);

            result.Tags.Should().BeEquivalentTo(new[] { 2, 3 });
        }

        [Test]
        public void should_monitor_all_retail_seasons_and_episodes_when_series_monitored_becomes_true()
        {
            _fakeSeries.Seasons.Add(new Season { SeasonNumber = 0, Monitored = false });
            _fakeSeries.Seasons.Add(new Season { SeasonNumber = 5, Monitored = false });
            _fakeSeries.Seasons.Add(new Season { SeasonNumber = 6, Monitored = false });

            _existingSeries.Monitored = false;
            _fakeSeries.Monitored = true;
            _fakeSeries.Seasons.ForEach(s => s.Monitored = false);

            GivenExistingSeries();

            Subject.UpdateSeries(_fakeSeries);

            _fakeSeries.Seasons.All(s => s.Monitored).Should().BeTrue();
            Mocker.GetMock<IEpisodeService>()
                  .Verify(v => v.SetEpisodeMonitoredBySeason(_fakeSeries.Id, 0, true), Times.Once());
            Mocker.GetMock<IEpisodeService>()
                  .Verify(v => v.SetEpisodeMonitoredBySeason(_fakeSeries.Id, 1, true), Times.Once());
            Mocker.GetMock<IEpisodeService>()
                  .Verify(v => v.SetEpisodeMonitoredBySeason(_fakeSeries.Id, 2, true), Times.Once());
            Mocker.GetMock<IEpisodeService>()
                  .Verify(v => v.SetEpisodeMonitoredBySeason(_fakeSeries.Id, 5, true), Times.Once());
            Mocker.GetMock<IEpisodeService>()
                  .Verify(v => v.SetEpisodeMonitoredBySeason(_fakeSeries.Id, 6, true), Times.Once());
        }

        [Test]
        public void should_unmonitor_all_seasons_and_episodes_when_series_monitored_becomes_false()
        {
            _existingSeries.Monitored = true;
            _fakeSeries.Monitored = false;

            var fakeEpisodes = new List<Episode>
            {
                new Episode { Id = 10, SeriesId = _fakeSeries.Id, Monitored = true },
                new Episode { Id = 20, SeriesId = _fakeSeries.Id, Monitored = true }
            };

            Mocker.GetMock<IEpisodeService>()
                  .Setup(s => s.GetEpisodeBySeries(_fakeSeries.Id))
                  .Returns(fakeEpisodes);

            GivenExistingSeries();

            Subject.UpdateSeries(_fakeSeries);

            _fakeSeries.Seasons.All(s => !s.Monitored).Should().BeTrue();
            fakeEpisodes.All(e => !e.Monitored).Should().BeTrue();
            Mocker.GetMock<IEpisodeService>()
                  .Verify(v => v.UpdateEpisodes(fakeEpisodes), Times.Once());
        }

        [Test]
        public void should_apply_1g1r_when_collection_strategy_changes_from_preservationist_to_1g1r()
        {
            _existingSeries.CollectionStrategy = CollectionStrategy.Preservationist;
            _fakeSeries.CollectionStrategy = CollectionStrategy.OneGameOneRom;

            var usaEpV1 = new Episode { Id = 1, SeriesId = _fakeSeries.Id, SeasonNumber = 1, Title = "Super Mario World (USA)", FinaleType = "Retail (v1.0)", Monitored = true };
            var usaEpV2 = new Episode { Id = 2, SeriesId = _fakeSeries.Id, SeasonNumber = 1, Title = "Super Mario World (USA) (Rev 1)", FinaleType = "Rev 1", Monitored = true };
            var eurEp = new Episode { Id = 3, SeriesId = _fakeSeries.Id, SeasonNumber = 2, Title = "Super Mario World (Europe)", FinaleType = "Retail (v1.0)", Monitored = true };

            var fakeEpisodes = new List<Episode> { usaEpV1, usaEpV2, eurEp };

            Mocker.GetMock<IEpisodeService>()
                  .Setup(s => s.GetEpisodeBySeries(_fakeSeries.Id))
                  .Returns(fakeEpisodes);

            GivenExistingSeries();

            Subject.UpdateSeries(_fakeSeries);

            usaEpV1.Monitored.Should().BeFalse();
            usaEpV2.Monitored.Should().BeTrue();
            eurEp.Monitored.Should().BeFalse();
            Mocker.GetMock<IEpisodeService>()
                  .Verify(v => v.UpdateEpisodes(fakeEpisodes), Times.Once());
        }

        [Test]
        public void should_monitor_all_games_in_monitored_regions_when_collection_strategy_changes_from_1g1r_to_preservationist()
        {
            _existingSeries.CollectionStrategy = CollectionStrategy.OneGameOneRom;
            _fakeSeries.CollectionStrategy = CollectionStrategy.Preservationist;

            var usaEpV1 = new Episode { Id = 1, SeriesId = _fakeSeries.Id, SeasonNumber = 1, Title = "Super Mario World (USA)", FinaleType = "Retail (v1.0)", Monitored = false };
            var usaEpV2 = new Episode { Id = 2, SeriesId = _fakeSeries.Id, SeasonNumber = 1, Title = "Super Mario World (USA) (Rev 1)", FinaleType = "Rev 1", Monitored = true };
            var eurEp = new Episode { Id = 3, SeriesId = _fakeSeries.Id, SeasonNumber = 2, Title = "Super Mario World (Europe)", FinaleType = "Retail (v1.0)", Monitored = false };

            var fakeEpisodes = new List<Episode> { usaEpV1, usaEpV2, eurEp };

            Mocker.GetMock<IEpisodeService>()
                  .Setup(s => s.GetEpisodeBySeries(_fakeSeries.Id))
                  .Returns(fakeEpisodes);

            GivenExistingSeries();

            Subject.UpdateSeries(_fakeSeries);

            usaEpV1.Monitored.Should().BeTrue();
            usaEpV2.Monitored.Should().BeTrue();
            eurEp.Monitored.Should().BeTrue();
            Mocker.GetMock<IEpisodeService>()
                  .Verify(v => v.UpdateEpisodes(fakeEpisodes), Times.Once());
        }
    }
}
