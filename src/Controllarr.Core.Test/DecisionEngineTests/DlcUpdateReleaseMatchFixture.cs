using System.Collections.Generic;
using System.Linq;
using Controllarr.Core.DecisionEngine;
using Controllarr.Core.Download.Aggregation;
using Controllarr.Core.IndexerSearch.Definitions;
using Controllarr.Core.Parser;
using Controllarr.Core.Parser.Model;
using Controllarr.Core.Platforms;
using Controllarr.Core.Profiles.Qualities;
using Controllarr.Core.Test.Framework;
using FluentAssertions;
using Moq;
using NUnit.Framework;

namespace Controllarr.Core.Test.DecisionEngineTests
{
    [TestFixture]
    public class DlcUpdateReleaseMatchFixture : CoreTest<DownloadDecisionMaker>
    {
        private Platform _psp;
        private Game _dlcEntry;

        [SetUp]
        public void Setup()
        {
            _psp = new Platform
            {
                Id = 243,
                Title = "Sony PlayStation Portable",
                TitleSlug = "psp",
                Monitored = true,
                QualityProfile = new QualityProfile { Id = 1, Cutoff = 1, Items = new List<QualityProfileQualityItem>() }
            };

            _dlcEntry = new Game
            {
                Id = 726695,
                PlatformId = 243,
                RegionNumber = 1,
                GameNumber = 1,
                Title = "Metal Gear Solid - Peace Walker",
                FinaleType = "DLC",
                Monitored = true
            };

            Mocker.GetMock<IParsingService>()
                .Setup(p => p.Map(It.IsAny<ParsedGameInfo>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<SearchCriteriaBase>()))
                .Returns<ParsedGameInfo, int, int, string, SearchCriteriaBase>((info, _, _, _, _) => new RemoteGame
                {
                    Series = _psp,
                    Episodes = new List<Game> { _dlcEntry },
                    ParsedEpisodeInfo = info
                });

            Mocker.GetMock<IRemoteGameAggregationService>()
                .Setup(a => a.Augment(It.IsAny<RemoteGame>()))
                .Returns<RemoteGame>(r => r);
        }

        [Test]
        public void should_not_match_base_retail_release_when_searching_for_dlc()
        {
            var criteria = new SingleEpisodeSearchCriteria
            {
                Series = _psp,
                Episodes = new List<Game> { _dlcEntry }
            };

            var baseRelease = new ReleaseInfo
            {
                Title = "Metal Gear Solid: Peace Walker PSP.",
                DownloadProtocol = Core.Indexers.DownloadProtocol.Http,
                Size = 1500000000
            };

            var decisions = Subject.GetSearchDecision(new List<ReleaseInfo> { baseRelease }, criteria);
            decisions.Where(d => d.Approved).Should().BeEmpty();
        }

        [Test]
        public void should_match_dlc_release_when_searching_for_dlc()
        {
            var criteria = new SingleEpisodeSearchCriteria
            {
                Series = _psp,
                Episodes = new List<Game> { _dlcEntry }
            };

            var dlcRelease = new ReleaseInfo
            {
                Title = "Metal Gear Solid - Peace Walker (USA) (DLC)",
                DownloadProtocol = Core.Indexers.DownloadProtocol.Http,
                Size = 50000000
            };

            var decisions = Subject.GetSearchDecision(new List<ReleaseInfo> { dlcRelease }, criteria);
            decisions.Should().ContainSingle();
            decisions[0].RemoteEpisode.Episodes.Should().Contain(e => e.Id == _dlcEntry.Id);
        }

        [Test]
        public void should_not_match_different_dlc_subtitle_for_same_base_game()
        {
            var anchorageDlc = new Game
            {
                Id = 726696,
                PlatformId = 243,
                RegionNumber = 1,
                GameNumber = 2,
                Title = "Fallout 3 - Operation: Anchorage",
                FinaleType = "DLC",
                Monitored = true
            };

            var criteria = new SingleEpisodeSearchCriteria
            {
                Series = _psp,
                Episodes = new List<Game> { anchorageDlc }
            };

            var brokenSteelRelease = new ReleaseInfo
            {
                Title = "Fallout 3 - Broken Steel (USA) (DLC)",
                DownloadProtocol = Core.Indexers.DownloadProtocol.Http,
                Size = 50000000
            };

            var decisions = Subject.GetSearchDecision(new List<ReleaseInfo> { brokenSteelRelease }, criteria);
            decisions.Where(d => d.Approved).Should().BeEmpty();
        }

        [Test]
        public void should_not_match_fan_translation_or_pirate_dump_when_searching_for_retail_game()
        {
            var retailGame = new Game
            {
                Id = 722655,
                PlatformId = 243,
                RegionNumber = 3,
                GameNumber = 10,
                Title = "Langrisser II",
                FinaleType = "Retail (v1.0)",
                Monitored = true
            };

            var criteria = new SingleEpisodeSearchCriteria
            {
                Series = _psp,
                Episodes = new List<Game> { retailGame }
            };

            var translationRelease = new ReleaseInfo
            {
                Title = "Langrisser II (J) (REV02) [T+Rus v1.0 Chief Net]",
                DownloadProtocol = Core.Indexers.DownloadProtocol.Http,
                Size = 2000000
            };

            var decisions = Subject.GetSearchDecision(new List<ReleaseInfo> { translationRelease }, criteria);
            decisions.Where(d => d.Approved).Should().BeEmpty();
        }
    }
}
