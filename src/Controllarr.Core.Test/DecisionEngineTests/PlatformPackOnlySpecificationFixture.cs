using System.Collections.Generic;
using Controllarr.Core.DecisionEngine;
using Controllarr.Core.DecisionEngine.Specifications;
using Controllarr.Core.IndexerSearch.Definitions;
using Controllarr.Core.Parser.Model;
using Controllarr.Core.Platforms;
using Controllarr.Core.Test.Framework;
using FizzWare.NBuilder;
using FluentAssertions;
using NUnit.Framework;

namespace Controllarr.Core.Test.DecisionEngineTests
{
    [TestFixture]
    public class PlatformPackOnlySpecificationFixture : CoreTest<PlatformPackOnlySpecification>
    {
        private RemoteGame _remoteEpisode;

        [SetUp]
        public void Setup()
        {
            var series = Builder<Platform>.CreateNew()
                .With(s => s.SeriesType = SeriesTypes.Standard)
                .Build();

            var episode = Builder<Game>.CreateNew().Build();

            _remoteEpisode = new RemoteGame
            {
                Series = series,
                Episodes = new List<Game> { episode },
                ParsedEpisodeInfo = new ParsedGameInfo { FullSeason = false },
                Release = new ReleaseInfo { Title = "Super Mario 64 (USA).zip" }
            };
        }

        [Test]
        public void should_reject_single_rom_during_platform_collection_search()
        {
            var criteria = new SeasonSearchCriteria
            {
                IsPlatformCollectionSearch = true
            };

            var decision = Subject.IsSatisfiedBy(_remoteEpisode, new ReleaseDecisionInformation(false, criteria));

            decision.Accepted.Should().BeFalse();
            decision.Reason.Should().Be(DownloadRejectionReason.NotRegionPack);
        }

        [Test]
        public void should_accept_full_set_collection_during_platform_collection_search()
        {
            _remoteEpisode.ParsedEpisodeInfo.FullSeason = true;
            var criteria = new SeasonSearchCriteria
            {
                IsPlatformCollectionSearch = true
            };

            var decision = Subject.IsSatisfiedBy(_remoteEpisode, new ReleaseDecisionInformation(false, criteria));

            decision.Accepted.Should().BeTrue();
        }

        [Test]
        public void should_reject_collection_package_during_single_game_search()
        {
            _remoteEpisode.ParsedEpisodeInfo.FullSeason = true;
            var criteria = new SingleEpisodeSearchCriteria
            {
                Episodes = _remoteEpisode.Episodes
            };

            var decision = Subject.IsSatisfiedBy(_remoteEpisode, new ReleaseDecisionInformation(false, criteria));

            decision.Accepted.Should().BeFalse();
            decision.Reason.Should().Be(DownloadRejectionReason.FullRegion);
        }

        [Test]
        public void should_accept_single_rom_during_single_game_search()
        {
            var criteria = new SingleEpisodeSearchCriteria
            {
                Episodes = _remoteEpisode.Episodes
            };

            var decision = Subject.IsSatisfiedBy(_remoteEpisode, new ReleaseDecisionInformation(false, criteria));

            decision.Accepted.Should().BeTrue();
        }
    }
}
