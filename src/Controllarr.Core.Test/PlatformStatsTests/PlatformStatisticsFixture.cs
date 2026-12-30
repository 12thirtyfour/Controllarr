using System;
using System.Collections.Generic;
using System.Linq;
using Controllarr.Common.Extensions;
using Controllarr.Core.Languages;
using Controllarr.Core.MediaFiles;
using Controllarr.Core.Platforms;
using Controllarr.Core.PlatformStats;
using Controllarr.Core.Qualities;
using Controllarr.Core.Test.Framework;
using FizzWare.NBuilder;
using FluentAssertions;
using NUnit.Framework;

namespace Controllarr.Core.Test.SeriesStatsTests
{
    [TestFixture]
    public class PlatformStatisticsFixture : DbTest<PlatformStatisticsRepository, Platform>
    {
        private Platform _series;
        private Game _episode;
        private RomFile _episodeFile;

        [SetUp]
        public void Setup()
        {
            _series = Builder<Platform>.CreateNew()
                                        .BuildNew();

            _series.Id = Db.Insert(_series).Id;

            _episode = Builder<Game>.CreateNew()
                                          .With(e => e.RomFileId = 0)
                                          .With(e => e.Monitored = false)
                                          .With(e => e.PlatformId = _series.Id)
                                          .With(e => e.ReleaseDateUtc = DateTime.Today.AddDays(5))
                                          .BuildNew();

            _episodeFile = Builder<RomFile>.CreateNew()
                                           .With(e => e.PlatformId = _series.Id)
                                           .With(e => e.Quality = new QualityModel(Quality.UnverifiedRaw))
                                           .With(e => e.Languages = new List<Language> { Language.English })
                                           .BuildNew();
        }

        private void GivenEpisodeWithFile()
        {
            _episode.RomFileId = 1;
        }

        private void GivenOldEpisode()
        {
            _episode.ReleaseDateUtc = DateTime.Now.AddSeconds(-10);
        }

        private void GivenMonitoredEpisode()
        {
            _episode.Monitored = true;
        }

        private void GivenEpisode()
        {
            Db.Insert(_episode);
        }

        private void GivenEpisodeFile()
        {
            Db.Insert(_episodeFile);
        }

        [Test]
        public void should_get_stats_for_series()
        {
            GivenMonitoredEpisode();
            GivenEpisode();

            var stats = Subject.SeriesStatistics();

            stats.Should().HaveCount(1);
            stats.First().NextRelease.Should().BeCloseTo(_episode.ReleaseDateUtc.Value, TimeSpan.FromMilliseconds(1000));
            stats.First().PreviousRelease.Should().NotHaveValue();
        }

        [Test]
        public void should_not_have_next_release_for_episode_with_file()
        {
            GivenEpisodeWithFile();
            GivenEpisode();

            var stats = Subject.SeriesStatistics();

            stats.Should().HaveCount(1);
            stats.First().NextRelease.Should().NotHaveValue();
        }

        [Test]
        public void should_have_previous_release_for_old_episode_without_file_monitored()
        {
            GivenMonitoredEpisode();
            GivenOldEpisode();
            GivenEpisode();

            var stats = Subject.SeriesStatistics();

            stats.Should().HaveCount(1);
            stats.First().NextRelease.Should().NotHaveValue();
            stats.First().PreviousRelease.Should().BeCloseTo(_episode.ReleaseDateUtc.Value, TimeSpan.FromMilliseconds(1000));
        }

        [Test]
        public void should_not_have_previous_release_for_old_episode_without_file_unmonitored()
        {
            GivenOldEpisode();
            GivenEpisode();

            var stats = Subject.SeriesStatistics();

            stats.Should().HaveCount(1);
            stats.First().NextRelease.Should().NotHaveValue();
            stats.First().PreviousRelease.Should().NotHaveValue();
        }

        [Test]
        public void should_not_include_unmonitored_episode_in_episode_count()
        {
            GivenEpisode();

            var stats = Subject.SeriesStatistics();

            stats.Should().HaveCount(1);
            stats.First().EpisodeCount.Should().Be(0);
        }

        [Test]
        public void should_include_unmonitored_episode_with_file_in_episode_count()
        {
            GivenEpisodeWithFile();
            GivenEpisode();

            var stats = Subject.SeriesStatistics();

            stats.Should().HaveCount(1);
            stats.First().EpisodeCount.Should().Be(1);
        }

        [Test]
        public void should_include_monitored_game_with_null_release_date_in_game_count()
        {
            GivenMonitoredEpisode();
            _episode.ReleaseDateUtc = null;
            GivenEpisode();

            var stats = Subject.SeriesStatistics();

            stats.Should().HaveCount(1);
            stats.First().EpisodeCount.Should().Be(1);
            stats.First().EpisodeFileCount.Should().Be(0);
        }

        [Test]
        public void should_have_size_on_disk_of_zero_when_no_episode_file()
        {
            GivenEpisode();

            var stats = Subject.SeriesStatistics();

            stats.Should().HaveCount(1);
            stats.First().SizeOnDisk.Should().Be(0);
        }

        [Test]
        public void should_have_size_on_disk_when_episode_file_exists()
        {
            GivenEpisodeWithFile();
            GivenEpisode();
            GivenEpisodeFile();

            var stats = Subject.SeriesStatistics();

            stats.Should().HaveCount(1);
            stats.First().SizeOnDisk.Should().Be(_episodeFile.Size);
        }

        [Test]
        public void should_not_duplicate_size_for_multi_episode_files()
        {
            GivenEpisodeWithFile();
            GivenEpisode();
            GivenEpisodeFile();

            var episode2 = _episode.JsonClone();

            episode2.Id = 0;
            episode2.GameNumber += 1;

            Db.Insert(episode2);

            var stats = Subject.SeriesStatistics();

            stats.Should().HaveCount(1);
            stats.First().SizeOnDisk.Should().Be(_episodeFile.Size);
        }
    }
}
