using System;
using Controllarr.Core.DecisionEngine;
using Controllarr.Core.DecisionEngine.Specifications.Search;
using Controllarr.Core.IndexerSearch.Definitions;
using Controllarr.Core.Parser.Model;
using Controllarr.Test.Common;
using FluentAssertions;
using NUnit.Framework;

namespace Controllarr.Core.Test.DecisionEngineTests.Search.SingleGameSearchMatchSpecificationTests
{
    [TestFixture]
    public class StandardGameSearch : TestBase<SingleGameSearchMatchSpecification>
    {
        private readonly RemoteGame _remoteGame = new();
        private readonly SingleEpisodeSearchCriteria _searchCriteria = new();
        private ReleaseDecisionInformation _information;

        [SetUp]
        public void Setup()
        {
            _remoteGame.ParsedGameInfo = new ParsedGameInfo
            {
                SeasonNumbers = [5],
                EpisodeNumbers = [1]
            };
            _remoteGame.MappedSeasonNumber = 5;

            _searchCriteria.SeasonNumber = 5;
            _searchCriteria.EpisodeNumber = 1;
            _information = new ReleaseDecisionInformation(false, _searchCriteria);
        }

        [Test]
        public void should_return_false_if_season_does_not_match()
        {
            _remoteGame.ParsedGameInfo.SeasonNumbers = [10];
            _remoteGame.MappedSeasonNumber = 10;

            Subject.IsSatisfiedBy(_remoteGame, _information).Accepted.Should().BeFalse();
        }

        [Test]
        public void should_return_true_if_season_matches_after_scenemapping()
        {
            _remoteGame.ParsedGameInfo.SeasonNumbers = [10];
            _remoteGame.MappedSeasonNumber = 5; // 10 -> 5 mapping
            _searchCriteria.SeasonNumber = 10; // searching by tvdb 5 = 10 scene

            Subject.IsSatisfiedBy(_remoteGame, _information).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_return_false_if_season_does_not_match_after_scenemapping()
        {
            _remoteGame.ParsedGameInfo.SeasonNumbers = [10];
            _remoteGame.MappedSeasonNumber = 6; // 9 -> 5 mapping
            _searchCriteria.SeasonNumber = 9; // searching by tvdb 5 = 9 scene

            Subject.IsSatisfiedBy(_remoteGame, _information).Accepted.Should().BeFalse();
        }

        [Test]
        public void should_return_false_if_full_season_result_for_single_episode_search()
        {
            _remoteGame.ParsedGameInfo.EpisodeNumbers = Array.Empty<int>();

            Subject.IsSatisfiedBy(_remoteGame, _information).Accepted.Should().BeFalse();
        }

        [Test]
        public void should_return_false_if_episode_number_does_not_match_search_criteria()
        {
            _remoteGame.ParsedGameInfo.EpisodeNumbers = [2];

            Subject.IsSatisfiedBy(_remoteGame, _information).Accepted.Should().BeFalse();
        }

        [Test]
        public void should_return_true_if_full_season_result_for_full_season_search()
        {
            Subject.IsSatisfiedBy(_remoteGame, _information).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_reject_as_full_season_if_searched_season_is_within_multi_season_pack_range()
        {
            _remoteGame.ParsedGameInfo.SeasonNumbers = [1, 2, 3, 4, 5];
            _remoteGame.ParsedGameInfo.EpisodeNumbers = [];
            _remoteGame.ParsedGameInfo.FullSeason = true;
            _searchCriteria.SeasonNumber = 3;

            var decision = Subject.IsSatisfiedBy(_remoteGame, _information);

            decision.Accepted.Should().BeFalse();
            decision.Reason.Should().Be(DownloadRejectionReason.FullRegion);
        }

        [Test]
        public void should_reject_as_wrong_season_if_searched_season_is_outside_multi_season_pack_range()
        {
            _remoteGame.ParsedGameInfo.SeasonNumbers = [1, 2, 3, 4, 5];
            _remoteGame.ParsedGameInfo.EpisodeNumbers = [];
            _remoteGame.ParsedGameInfo.FullSeason = true;
            _searchCriteria.SeasonNumber = 7;

            var decision = Subject.IsSatisfiedBy(_remoteGame, _information);

            decision.Accepted.Should().BeFalse();
            decision.Reason.Should().Be(DownloadRejectionReason.WrongRegion);
        }
    }
}
