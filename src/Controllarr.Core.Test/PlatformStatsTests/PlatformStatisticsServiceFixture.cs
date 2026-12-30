using System.Collections.Generic;
using Controllarr.Core.Platforms;
using Controllarr.Core.PlatformStats;
using Controllarr.Core.Profiles.Qualities;
using Controllarr.Core.Test.Framework;
using FluentAssertions;
using Moq;
using NUnit.Framework;

namespace Controllarr.Core.Test.SeriesStatsTests
{
    [TestFixture]
    public class PlatformStatisticsServiceFixture : CoreTest<PlatformStatisticsService>
    {
        [Test]
        public void should_exclude_bios_season_from_rom_counts()
        {
            var regularSeason = new RegionStatistics
            {
                PlatformId = 1,
                RegionNumber = 1,
                RomFileCount = 10,
                GameCount = 12,
                TotalGameCount = 15,
                MonitoredGameCount = 12,
                SizeOnDisk = 1024
            };

            var biosSeason = new RegionStatistics
            {
                PlatformId = 1,
                RegionNumber = 99,
                RomFileCount = 3,
                GameCount = 3,
                TotalGameCount = 3,
                MonitoredGameCount = 3,
                SizeOnDisk = 512
            };

            Mocker.GetMock<IPlatformStatisticsRepository>()
                .Setup(r => r.SeriesStatistics(1))
                .Returns(new List<RegionStatistics> { regularSeason, biosSeason });

            Mocker.GetMock<IQualityProfileService>()
                .Setup(p => p.Get(1))
                .Returns(new QualityProfile { Items = new List<QualityProfileQualityItem>() });

            var stats = Subject.SeriesStatistics(1, 1);

            stats.Should().NotBeNull();
            stats.EpisodeFileCount.Should().Be(10, "BIOS season 99 files must be excluded from EpisodeFileCount / RomFileCount");
            stats.EpisodeCount.Should().Be(12);
            stats.TotalEpisodeCount.Should().Be(15);
            stats.MonitoredEpisodeCount.Should().Be(12);
            stats.SizeOnDisk.Should().Be(1536, "SizeOnDisk should still include all files on disk");
        }
    }
}
