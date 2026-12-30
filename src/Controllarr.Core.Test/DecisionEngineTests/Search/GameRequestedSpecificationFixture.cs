using System.Collections.Generic;
using Controllarr.Core.DecisionEngine;
using Controllarr.Core.DecisionEngine.Specifications.Search;
using Controllarr.Core.IndexerSearch.Definitions;
using Controllarr.Core.Parser.Model;
using Controllarr.Core.Platforms;
using Controllarr.Core.Test.Framework;
using FluentAssertions;
using NUnit.Framework;

namespace Controllarr.Core.Test.DecisionEngineTests.Search
{
    [TestFixture]
    public class GameRequestedSpecificationFixture : CoreTest<GameRequestedSpecification>
    {
        [Test]
        public void should_reject_retail_release_when_searching_for_proto_variant()
        {
            var protoGame = new Game
            {
                Id = 533578,
                RegionNumber = 1,
                GameNumber = 1,
                Title = "F-Zero - GP Legend",
                FinaleType = "Proto 1"
            };

            var remoteGame = new RemoteGame
            {
                Episodes = new List<Game> { protoGame },
                Release = new ReleaseInfo { Title = "F-Zero: GP Legend - Game Boy Advance" }
            };

            var criteria = new SingleEpisodeSearchCriteria
            {
                Episodes = new List<Game> { protoGame }
            };

            var decision = Subject.IsSatisfiedBy(remoteGame, new ReleaseDecisionInformation(false, criteria));

            decision.Accepted.Should().BeFalse();
            decision.Reason.Should().Be(DownloadRejectionReason.WrongGame);
        }

        [Test]
        public void should_accept_matching_proto_release_when_searching_for_proto_variant()
        {
            var protoGame = new Game
            {
                Id = 533578,
                RegionNumber = 1,
                GameNumber = 1,
                Title = "F-Zero - GP Legend",
                FinaleType = "Proto 1"
            };

            var remoteGame = new RemoteGame
            {
                Episodes = new List<Game> { protoGame },
                Release = new ReleaseInfo { Title = "F-Zero - GP Legend (USA) (Proto 1)" }
            };

            var criteria = new SingleEpisodeSearchCriteria
            {
                Episodes = new List<Game> { protoGame }
            };

            Subject.IsSatisfiedBy(remoteGame, new ReleaseDecisionInformation(false, criteria)).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_reject_mismatched_numbered_proto_release()
        {
            var proto11 = new Game
            {
                Id = 533580,
                RegionNumber = 1,
                GameNumber = 1,
                Title = "F-Zero - GP Legend",
                FinaleType = "Proto 11"
            };

            var remoteGame = new RemoteGame
            {
                Episodes = new List<Game> { proto11 },
                Release = new ReleaseInfo { Title = "F-Zero - GP Legend (USA) (Proto 2)" }
            };

            var criteria = new SingleEpisodeSearchCriteria
            {
                Episodes = new List<Game> { proto11 }
            };

            var decision = Subject.IsSatisfiedBy(remoteGame, new ReleaseDecisionInformation(false, criteria));

            decision.Accepted.Should().BeFalse();
            decision.Reason.Should().Be(DownloadRejectionReason.WrongGame);
        }
    }
}
