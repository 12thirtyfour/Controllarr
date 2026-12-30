using System;
using System.Linq;
using Controllarr.Core.DecisionEngine;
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
    public class MultiRegionSpecificationFixture : CoreTest<MultiRegionSpecification>
    {
        private RemoteGame _remoteEpisode;

        [SetUp]
        public void Setup()
        {
            var series = Builder<Platform>.CreateNew().With(s => s.Id = 1234).Build();
            _remoteEpisode = new RemoteGame
            {
                ParsedEpisodeInfo = new ParsedGameInfo
                {
                    FullSeason = true,
                    SeasonNumbers = [1, 2, 3, 4, 5]
                },
                Episodes = Builder<Game>.CreateListOfSize(3)
                                           .All()
                                           .With(s => s.PlatformId = series.Id)
                                           .BuildList(),
                Series = series,
                Release = new ReleaseInfo
                {
                    Title = "Series.Title.S01-05.720p.BluRay.X264-RlsGrp"
                }
            };
        }

        [Test]
        public void should_return_true_if_is_not_a_multi_season_release()
        {
            _remoteEpisode.ParsedEpisodeInfo.SeasonNumbers = [1];
            _remoteEpisode.Episodes.Last().ReleaseDateUtc = DateTime.UtcNow.AddDays(+2);
            Subject.IsSatisfiedBy(_remoteEpisode, new()).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_return_false_if_is_a_multi_season_release()
        {
            Subject.IsSatisfiedBy(_remoteEpisode, new()).Accepted.Should().BeFalse();
        }

        [Test]
        public void should_return_true_if_is_a_platform_collection_search()
        {
            var info = new ReleaseDecisionInformation(false, new IndexerSearch.Definitions.SeasonSearchCriteria
            {
                IsPlatformCollectionSearch = true
            });

            Subject.IsSatisfiedBy(_remoteEpisode, info).Accepted.Should().BeTrue();
        }
    }
}
