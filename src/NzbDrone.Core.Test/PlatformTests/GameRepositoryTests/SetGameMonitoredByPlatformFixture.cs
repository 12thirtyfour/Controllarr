using System;
using System.Collections.Generic;
using System.Linq;
using FizzWare.NBuilder;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.Platforms;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.PlatformTests.GameRepositoryTests
{
    [TestFixture]
    public class SetGameMonitoredByPlatformFixture : DbTest<EpisodeRepository, Episode>
    {
        private Series _series;

        [SetUp]
        public void Setup()
        {
            _series = Builder<Series>.CreateNew()
                                     .With(s => s.Id = 0)
                                     .With(s => s.Runtime = 30)
                                     .With(s => s.Monitored = true)
                                     .Build();

            _series.Id = Db.Insert(_series).Id;
        }

        private Episode GivenEpisode(int seasonNumber, int episodeNumber, bool hasFile, DateTime? airDateUtc, bool monitored = false)
        {
            var episode = Builder<Episode>.CreateNew()
                                          .With(e => e.Id = 0)
                                          .With(e => e.SeriesId = _series.Id)
                                          .With(e => e.SeasonNumber = seasonNumber)
                                          .With(e => e.EpisodeNumber = episodeNumber)
                                          .With(e => e.EpisodeFileId = hasFile ? 1 : 0)
                                          .With(e => e.AirDateUtc = airDateUtc)
                                          .With(e => e.Monitored = monitored)
                                          .Build();

            return Db.Insert(episode);
        }

        private Dictionary<int, bool> MonitoredByEpisodeId()
        {
            return Subject.GetEpisodes(_series.Id).ToDictionary(e => e.Id, e => e.Monitored);
        }

        [Test]
        public void should_monitor_all_roms_including_unlicensed_for_all()
        {
            var special = GivenEpisode(0, 1, false, DateTime.UtcNow.AddDays(-1), monitored: false);
            var aired = GivenEpisode(1, 1, false, DateTime.UtcNow.AddDays(-1));
            var withFile = GivenEpisode(2, 1, true, DateTime.UtcNow.AddDays(-1));

            Subject.SetMonitored(_series.Id, MonitorTypes.All, 1, 2);

            var monitored = MonitoredByEpisodeId();
            monitored[special.Id].Should().BeTrue();
            monitored[aired.Id].Should().BeTrue();
            monitored[withFile.Id].Should().BeTrue();
        }

        [Test]
        public void should_unmonitor_everything_for_none()
        {
            var special = GivenEpisode(0, 1, false, DateTime.UtcNow.AddDays(-1), monitored: true);
            var regular = GivenEpisode(1, 1, true, DateTime.UtcNow.AddDays(-1), monitored: true);

            Subject.SetMonitored(_series.Id, MonitorTypes.None, 1, 2);

            var monitored = MonitoredByEpisodeId();
            monitored[special.Id].Should().BeFalse();
            monitored[regular.Id].Should().BeFalse();
        }

        [Test]
        public void should_monitor_only_episodes_without_files_for_missing()
        {
            var unlicensedMissing = GivenEpisode(0, 1, false, DateTime.UtcNow.AddDays(-1));
            var missing = GivenEpisode(1, 1, false, DateTime.UtcNow.AddDays(-1));
            var existing = GivenEpisode(1, 2, true, DateTime.UtcNow.AddDays(-1), monitored: true);
            var booksMissing = GivenEpisode(8, 1, false, DateTime.UtcNow.AddDays(-1));
            var biosMissing = GivenEpisode(99, 1, false, DateTime.UtcNow.AddDays(-1), monitored: true);

            Subject.SetMonitored(_series.Id, MonitorTypes.Missing, 1, 8);

            var monitored = MonitoredByEpisodeId();
            monitored[unlicensedMissing.Id].Should().BeTrue();
            monitored[missing.Id].Should().BeTrue();
            monitored[existing.Id].Should().BeFalse();
            monitored[booksMissing.Id].Should().BeTrue();
            monitored[biosMissing.Id].Should().BeFalse();
        }

        [Test]
        public void should_return_distinct_season_numbers_with_monitored_episodes()
        {
            GivenEpisode(1, 1, false, DateTime.UtcNow.AddDays(-1));
            GivenEpisode(1, 2, true, DateTime.UtcNow.AddDays(-1));
            GivenEpisode(2, 1, false, DateTime.UtcNow.AddDays(-1));
            GivenEpisode(3, 1, true, DateTime.UtcNow.AddDays(-1));

            var monitoredSeasons = Subject.SetMonitored(_series.Id, MonitorTypes.Missing, 1, 3);

            monitoredSeasons.Should().BeEquivalentTo(new[] { 1, 2 });
        }

        [Test]
        public void should_monitor_only_retail_regions_for_all_retail()
        {
            var unlicensed = GivenEpisode(0, 1, false, DateTime.UtcNow.AddDays(-1), monitored: true);
            var usa = GivenEpisode(1, 1, false, DateTime.UtcNow.AddDays(-1));
            var eur = GivenEpisode(2, 1, false, DateTime.UtcNow.AddDays(-1));
            var jpn = GivenEpisode(3, 1, false, DateTime.UtcNow.AddDays(-1));
            var world = GivenEpisode(4, 1, false, DateTime.UtcNow.AddDays(-1));
            var homebrew = GivenEpisode(5, 1, false, DateTime.UtcNow.AddDays(-1), monitored: true);
            var hacks = GivenEpisode(6, 1, false, DateTime.UtcNow.AddDays(-1), monitored: true);
            var testAndUtilities = GivenEpisode(7, 1, false, DateTime.UtcNow.AddDays(-1), monitored: true);
            var booksAndSamplers = GivenEpisode(8, 1, false, DateTime.UtcNow.AddDays(-1), monitored: true);
            var translations = GivenEpisode(9, 1, false, DateTime.UtcNow.AddDays(-1), monitored: true);

            Subject.SetMonitored(_series.Id, MonitorTypes.AllRetail, 1, 9);

            var monitored = MonitoredByEpisodeId();
            monitored[unlicensed.Id].Should().BeFalse();
            monitored[usa.Id].Should().BeTrue();
            monitored[eur.Id].Should().BeTrue();
            monitored[jpn.Id].Should().BeTrue();
            monitored[world.Id].Should().BeTrue();
            monitored[homebrew.Id].Should().BeFalse();
            monitored[hacks.Id].Should().BeFalse();
            monitored[testAndUtilities.Id].Should().BeFalse();
            monitored[booksAndSamplers.Id].Should().BeFalse();
            monitored[translations.Id].Should().BeFalse();
        }

        [Test]
        public void should_monitor_only_non_retail_regions_for_non_retail()
        {
            var unlicensed = GivenEpisode(0, 1, false, DateTime.UtcNow.AddDays(-1));
            var usa = GivenEpisode(1, 1, false, DateTime.UtcNow.AddDays(-1), monitored: true);
            var eur = GivenEpisode(2, 1, false, DateTime.UtcNow.AddDays(-1), monitored: true);
            var jpn = GivenEpisode(3, 1, false, DateTime.UtcNow.AddDays(-1), monitored: true);
            var world = GivenEpisode(4, 1, false, DateTime.UtcNow.AddDays(-1), monitored: true);
            var homebrew = GivenEpisode(5, 1, false, DateTime.UtcNow.AddDays(-1));
            var hacks = GivenEpisode(6, 1, false, DateTime.UtcNow.AddDays(-1));
            var testAndUtilities = GivenEpisode(7, 1, false, DateTime.UtcNow.AddDays(-1));
            var booksAndSamplers = GivenEpisode(8, 1, false, DateTime.UtcNow.AddDays(-1));
            var translations = GivenEpisode(9, 1, false, DateTime.UtcNow.AddDays(-1));

            Subject.SetMonitored(_series.Id, MonitorTypes.NonRetail, 1, 9);

            var monitored = MonitoredByEpisodeId();
            monitored[unlicensed.Id].Should().BeTrue();
            monitored[usa.Id].Should().BeFalse();
            monitored[eur.Id].Should().BeFalse();
            monitored[jpn.Id].Should().BeFalse();
            monitored[world.Id].Should().BeFalse();
            monitored[homebrew.Id].Should().BeTrue();
            monitored[hacks.Id].Should().BeTrue();
            monitored[testAndUtilities.Id].Should().BeTrue();
            monitored[booksAndSamplers.Id].Should().BeTrue();
            monitored[translations.Id].Should().BeTrue();
        }

        [Test]
        public void should_monitor_only_default_region_for_default_region()
        {
            var usa = GivenEpisode(1, 1, false, DateTime.UtcNow.AddDays(-1), monitored: true);
            var eur = GivenEpisode(2, 1, false, DateTime.UtcNow.AddDays(-1));
            var jpn = GivenEpisode(3, 1, false, DateTime.UtcNow.AddDays(-1), monitored: true);

            Subject.SetMonitored(_series.Id, MonitorTypes.DefaultRegion, 2, 3);

            var monitored = MonitoredByEpisodeId();
            monitored[usa.Id].Should().BeFalse();
            monitored[eur.Id].Should().BeTrue();
            monitored[jpn.Id].Should().BeFalse();
        }
    }
}
