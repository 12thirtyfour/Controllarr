using System.Collections.Generic;
using System.Linq;
using Controllarr.Api.V5.Platforms;
using Controllarr.Core.Configuration;
using Controllarr.Core.MetadataSource.Game;
using Controllarr.Core.Platforms;
using Controllarr.Core.PlatformStats;
using Controllarr.Test.Common;
using FluentAssertions;
using Microsoft.AspNetCore.Http.HttpResults;
using Moq;
using NUnit.Framework;

namespace Controllarr.Api.Test.v5.Platforms
{
    [TestFixture]
    public class PlatformControllerSeasonMonitorFixture : TestBase<PlatformController>
    {
        [SetUp]
        public void Setup()
        {
            Mocker.GetMock<ISeriesStatisticsService>()
                .Setup(s => s.SeriesStatistics(It.IsAny<int>(), It.IsAny<int>()))
                .Returns(new SeriesStatistics());
            Mocker.GetMock<IPlatformTranslationService>()
                .Setup(t => t.GetTranslations(It.IsAny<int>()))
                .Returns(new List<PlatformTranslation>());
        }

        [Test]
        public void should_toggle_region_monitored_and_enable_platform_without_monitoring_other_regions()
        {
            Mocker.GetMock<IConfigService>().Setup(c => c.HiddenRegions).Returns(string.Empty);

            var usSeason = new Region { SeasonNumber = GameCatalogProxy.RegionUsa, Monitored = false };
            var euSeason = new Region { SeasonNumber = GameCatalogProxy.RegionEurope, Monitored = false };
            var platform = new Platform
            {
                Id = 42,
                Title = "SNES",
                TitleSlug = "snes",
                Monitored = false,
                Seasons = new List<Region> { usSeason, euSeason }
            };

            Mocker.GetMock<IPlatformService>().Setup(s => s.GetSeries(42)).Returns(platform);

            var result = Subject.UpdateSeasonMonitored(42, new SeasonResource
            {
                SeasonNumber = GameCatalogProxy.RegionUsa,
                Monitored = true
            });

            var ok = result.Result.Should().BeOfType<Ok<SeasonResource>>().Subject;
            ok.Value.SeasonNumber.Should().Be(GameCatalogProxy.RegionUsa);
            ok.Value.Monitored.Should().BeTrue();
            usSeason.Monitored.Should().BeTrue();
            euSeason.Monitored.Should().BeFalse();
            platform.Monitored.Should().BeTrue();

            Mocker.GetMock<IPlatformService>().Verify(s => s.UpdateSeries(platform, true, true), Times.Once);
            Mocker.GetMock<IPlatformService>().Verify(s => s.UpdateSeries(platform, false, true), Times.Once);
        }

        [Test]
        public void should_force_hidden_region_unmonitored_when_toggled()
        {
            Mocker.GetMock<IConfigService>().Setup(c => c.HiddenRegions).Returns("3");

            var jpSeason = new Region { SeasonNumber = GameCatalogProxy.RegionJapan, Monitored = false };
            var platform = new Platform
            {
                Id = 43,
                Title = "SNES",
                TitleSlug = "snes",
                Monitored = false,
                Seasons = new List<Region> { jpSeason }
            };

            Mocker.GetMock<IPlatformService>().Setup(s => s.GetSeries(43)).Returns(platform);

            var result = Subject.UpdateSeasonMonitored(43, new SeasonResource
            {
                SeasonNumber = GameCatalogProxy.RegionJapan,
                Monitored = true
            });

            var ok = result.Result.Should().BeOfType<Ok<SeasonResource>>().Subject;
            ok.Value.Monitored.Should().BeFalse();
            platform.Seasons.Single().Monitored.Should().BeFalse();
            platform.Monitored.Should().BeFalse();
        }
    }
}
