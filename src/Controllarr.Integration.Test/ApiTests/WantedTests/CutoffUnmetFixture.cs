using System.Linq;
using Controllarr.Core.Qualities;
using FluentAssertions;
using NUnit.Framework;

namespace Controllarr.Integration.Test.ApiTests.WantedTests
{
    [TestFixture]
    public class CutoffUnmetFixture : IntegrationTest
    {
        [Test]
        [Order(1)]
        public void cutoff_should_have_monitored_items()
        {
            EnsureQualityProfileCutoff(1, Quality.VerifiedRedump, true);
            var series = EnsureSeries(266189, "The Blacklist", true);
            EnsureEpisodeFile(series, 1, 1, Quality.UnverifiedRaw);

            var result = WantedCutoffUnmet.GetPaged(0, 15, "games.releaseDateUtc", "desc");

            result.Records.Should().NotBeEmpty();
        }

        [Test]
        [Order(1)]
        public void cutoff_should_not_have_unmonitored_items()
        {
            EnsureQualityProfileCutoff(1, Quality.VerifiedRedump, true);
            var series = EnsureSeries(266189, "The Blacklist", false);
            EnsureEpisodeFile(series, 1, 1, Quality.UnverifiedRaw);

            var result = WantedCutoffUnmet.GetPaged(0, 15, "games.releaseDateUtc", "desc");

            result.Records.Should().BeEmpty();
        }

        [Test]
        [Order(1)]
        public void cutoff_should_have_series()
        {
            EnsureQualityProfileCutoff(1, Quality.VerifiedRedump, true);
            var series = EnsureSeries(266189, "The Blacklist", true);
            EnsureEpisodeFile(series, 1, 1, Quality.UnverifiedRaw);

            var result = WantedCutoffUnmet.GetPaged(0, 15, "games.releaseDateUtc", "desc");

            result.Records.First().Series.Should().NotBeNull();
            result.Records.First().Series.Title.Should().Be("The Blacklist");
        }

        [Test]
        [Order(2)]
        public void cutoff_should_have_unmonitored_items()
        {
            EnsureQualityProfileCutoff(1, Quality.VerifiedRedump, true);
            var series = EnsureSeries(266189, "The Blacklist", false);
            EnsureEpisodeFile(series, 1, 1, Quality.UnverifiedRaw);

            var result = WantedCutoffUnmet.GetPaged(0, 15, "games.releaseDateUtc", "desc", "monitored", false);

            result.Records.Should().NotBeEmpty();
        }
    }
}
