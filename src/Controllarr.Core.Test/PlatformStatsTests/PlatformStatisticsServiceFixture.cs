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
            var regularSeason = new SeasonStatistics
            {
                PlatformId = 1,
                RegionNumber = 1,
                EpisodeFileCount = 10,
                EpisodeCount = 12,
                TotalEpisodeCount = 15,
                MonitoredEpisodeCount = 12,
                SizeOnDisk = 1024
            };

            var biosSeason = new SeasonStatistics
            {
                PlatformId = 1,
                RegionNumber = 99,
                EpisodeFileCount = 3,
                EpisodeCount = 3,
                TotalEpisodeCount = 3,
                MonitoredEpisodeCount = 3,
                SizeOnDisk = 512
            };

            Mocker.GetMock<IPlatformStatisticsRepository>()
                .Setup(r => r.SeriesStatistics(1))
                .Returns(new List<SeasonStatistics> { regularSeason, biosSeason });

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
