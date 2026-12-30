using System;
using System.Linq;
using Controllarr.Core.DecisionEngine.Specifications;
using Controllarr.Core.Parser.Model;
using Controllarr.Core.Platforms;
using Controllarr.Core.Test.Framework;
using FizzWare.NBuilder;
using FluentAssertions;
using NUnit.Framework;

namespace Controllarr.Core.Test.DecisionEngineTests
{
    [TestFixture]
    public class FullRegionSpecificationFixture : CoreTest<FullRegionSpecification>
    {
        private RemoteGame _remoteEpisode;

        [SetUp]
        public void Setup()
        {
            var show = Builder<Platform>.CreateNew().With(s => s.Id = 1234).Build();
            _remoteEpisode = new RemoteGame
            {
                ParsedEpisodeInfo = new ParsedGameInfo
                {
                    FullSeason = true
                },
                Episodes = Builder<Game>.CreateListOfSize(3)
                                           .All()
                                           .With(e => e.ReleaseDateUtc = DateTime.UtcNow.AddDays(-8))
                                           .With(s => s.PlatformId = show.Id)
                                           .BuildList(),
                Series = show,
                Release = new ReleaseInfo
                {
                    Title = "Series.Title.S01.720p.BluRay.X264-RlsGrp"
                }
            };
        }

        [Test]
        public void should_return_true_if_is_not_a_full_season()
        {
            _remoteEpisode.ParsedEpisodeInfo.FullSeason = false;
            _remoteEpisode.Episodes.Last().ReleaseDateUtc = DateTime.UtcNow.AddDays(+2);
            Subject.IsSatisfiedBy(_remoteEpisode, new()).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_return_true_if_all_episodes_have_aired()
        {
            Subject.IsSatisfiedBy(_remoteEpisode, new()).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_return_true_if_all_episodes_will_have_aired_in_the_next_24_hours()
        {
            _remoteEpisode.Episodes.Last().ReleaseDateUtc = DateTime.UtcNow.AddHours(23);

            Subject.IsSatisfiedBy(_remoteEpisode, new()).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_return_false_if_one_episode_has_not_aired()
        {
            _remoteEpisode.Episodes.Last().ReleaseDateUtc = DateTime.UtcNow.AddDays(+2);
            Subject.IsSatisfiedBy(_remoteEpisode, new()).Accepted.Should().BeFalse();
        }

        [Test]
        public void should_return_true_if_an_episode_does_not_have_an_air_date()
        {
            _remoteEpisode.Episodes.Last().ReleaseDateUtc = null;
            Subject.IsSatisfiedBy(_remoteEpisode, new()).Accepted.Should().BeTrue();
        }
    }
}
