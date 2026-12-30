using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Controllarr.Core.DecisionEngine;
using Controllarr.Core.DecisionEngine.Specifications;
using Controllarr.Core.IndexerSearch.Definitions;
using Controllarr.Core.Parser;
using Controllarr.Core.Parser.Model;
using Controllarr.Core.Platforms;
using Controllarr.Core.Test.Framework;
using Controllarr.Test.Common;
using FizzWare.NBuilder;
using FluentAssertions;
using Moq;
using NUnit.Framework;

namespace Controllarr.Core.Test.DecisionEngineTests
{
    [TestFixture]
    public class DownloadDecisionMakerFixture : CoreTest<DownloadDecisionMaker>
    {
        private List<ReleaseInfo> _reports;
        private RemoteGame _remoteEpisode;

        private Mock<IDownloadDecisionEngineSpecification> _pass1;
        private Mock<IDownloadDecisionEngineSpecification> _pass2;
        private Mock<IDownloadDecisionEngineSpecification> _pass3;

        private Mock<IDownloadDecisionEngineSpecification> _fail1;
        private Mock<IDownloadDecisionEngineSpecification> _fail2;
        private Mock<IDownloadDecisionEngineSpecification> _fail3;

        private Mock<IDownloadDecisionEngineSpecification> _failDelayed1;

        [SetUp]
        public void Setup()
        {
            _pass1 = new Mock<IDownloadDecisionEngineSpecification>();
            _pass2 = new Mock<IDownloadDecisionEngineSpecification>();
            _pass3 = new Mock<IDownloadDecisionEngineSpecification>();

            _fail1 = new Mock<IDownloadDecisionEngineSpecification>();
            _fail2 = new Mock<IDownloadDecisionEngineSpecification>();
            _fail3 = new Mock<IDownloadDecisionEngineSpecification>();

            _failDelayed1 = new Mock<IDownloadDecisionEngineSpecification>();

            _pass1.Setup(c => c.IsSatisfiedBy(It.IsAny<RemoteGame>(), It.IsAny<ReleaseDecisionInformation>())).Returns(DownloadSpecDecision.Accept);
            _pass2.Setup(c => c.IsSatisfiedBy(It.IsAny<RemoteGame>(), It.IsAny<ReleaseDecisionInformation>())).Returns(DownloadSpecDecision.Accept);
            _pass3.Setup(c => c.IsSatisfiedBy(It.IsAny<RemoteGame>(), It.IsAny<ReleaseDecisionInformation>())).Returns(DownloadSpecDecision.Accept);

            _fail1.Setup(c => c.IsSatisfiedBy(It.IsAny<RemoteGame>(), It.IsAny<ReleaseDecisionInformation>())).Returns(DownloadSpecDecision.Reject(DownloadRejectionReason.Unknown, "fail1"));
            _fail2.Setup(c => c.IsSatisfiedBy(It.IsAny<RemoteGame>(), It.IsAny<ReleaseDecisionInformation>())).Returns(DownloadSpecDecision.Reject(DownloadRejectionReason.Unknown, "fail2"));
            _fail3.Setup(c => c.IsSatisfiedBy(It.IsAny<RemoteGame>(), It.IsAny<ReleaseDecisionInformation>())).Returns(DownloadSpecDecision.Reject(DownloadRejectionReason.Unknown, "fail3"));

            _failDelayed1.Setup(c => c.IsSatisfiedBy(It.IsAny<RemoteGame>(), It.IsAny<ReleaseDecisionInformation>())).Returns(DownloadSpecDecision.Reject(DownloadRejectionReason.MinimumAgeDelay, "failDelayed1"));
            _failDelayed1.SetupGet(c => c.Priority).Returns(SpecificationPriority.Disk);

            _reports = new List<ReleaseInfo> { new ReleaseInfo { Title = "Super.Mario.64.USA.N64-DUMP" } };
            _remoteEpisode = new RemoteGame
            {
                Series = new Platform(),
                Episodes = new List<Game> { new Game() }
            };

            Mocker.GetMock<IParsingService>()
                  .Setup(c => c.Map(It.IsAny<ParsedGameInfo>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<SearchCriteriaBase>()))
                  .Returns(_remoteEpisode);
        }

        private void GivenSpecifications(params Mock<IDownloadDecisionEngineSpecification>[] mocks)
        {
            Mocker.SetConstant<IEnumerable<IDownloadDecisionEngineSpecification>>(mocks.Select(c => c.Object));
        }

        [Test]
        public void should_call_all_specifications()
        {
            GivenSpecifications(_pass1, _pass2, _pass3, _fail1, _fail2, _fail3);

            Subject.GetRssDecision(_reports).ToList();

            _fail1.Verify(c => c.IsSatisfiedBy(_remoteEpisode, It.IsAny<ReleaseDecisionInformation>()), Times.Once());
            _fail2.Verify(c => c.IsSatisfiedBy(_remoteEpisode, It.IsAny<ReleaseDecisionInformation>()), Times.Once());
            _fail3.Verify(c => c.IsSatisfiedBy(_remoteEpisode, It.IsAny<ReleaseDecisionInformation>()), Times.Once());
            _pass1.Verify(c => c.IsSatisfiedBy(_remoteEpisode, It.IsAny<ReleaseDecisionInformation>()), Times.Once());
            _pass2.Verify(c => c.IsSatisfiedBy(_remoteEpisode, It.IsAny<ReleaseDecisionInformation>()), Times.Once());
            _pass3.Verify(c => c.IsSatisfiedBy(_remoteEpisode, It.IsAny<ReleaseDecisionInformation>()), Times.Once());
        }

        [Test]
        public void should_call_delayed_specifications_if_non_delayed_passed()
        {
            GivenSpecifications(_pass1, _failDelayed1);

            Subject.GetRssDecision(_reports).ToList();
            _failDelayed1.Verify(c => c.IsSatisfiedBy(_remoteEpisode, It.IsAny<ReleaseDecisionInformation>()), Times.Once());
        }

        [Test]
        public void should_not_call_delayed_specifications_if_non_delayed_failed()
        {
            GivenSpecifications(_fail1, _failDelayed1);

            Subject.GetRssDecision(_reports).ToList();

            _failDelayed1.Verify(c => c.IsSatisfiedBy(_remoteEpisode, It.IsAny<ReleaseDecisionInformation>()), Times.Never());
        }

        [Test]
        public void should_return_rejected_if_single_specs_fail()
        {
            GivenSpecifications(_fail1);

            var result = Subject.GetRssDecision(_reports);

            result.Single().Approved.Should().BeFalse();
        }

        [Test]
        public void should_return_rejected_if_one_of_specs_fail()
        {
            GivenSpecifications(_pass1, _fail1, _pass2, _pass3);

            var result = Subject.GetRssDecision(_reports);

            result.Single().Approved.Should().BeFalse();
        }

        [Test]
        public void should_return_pass_if_all_specs_pass()
        {
            GivenSpecifications(_pass1, _pass2, _pass3);

            var result = Subject.GetRssDecision(_reports);

            result.Single().Approved.Should().BeTrue();
        }

        [Test]
        public void should_have_same_number_of_rejections_as_specs_that_failed()
        {
            GivenSpecifications(_pass1, _pass2, _pass3, _fail1, _fail2, _fail3);

            var result = Subject.GetRssDecision(_reports);
            result.Single().Rejections.Should().HaveCount(3);
        }

        [Test]
        public void should_not_attempt_to_map_episode_if_not_parsable()
        {
            GivenSpecifications(_pass1, _pass2, _pass3);

            // Stripping the metadata leaves brackets rather than a title, so neither parser
            // recovers anything to map.
            _reports[0].Title = "[Not][parsable][1080p][x265(10bit)]";

            Subject.GetRssDecision(_reports).ToList();

            Mocker.GetMock<IParsingService>().Verify(c => c.Map(It.IsAny<ParsedGameInfo>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<SearchCriteriaBase>()), Times.Never());

            _pass1.Verify(c => c.IsSatisfiedBy(It.IsAny<RemoteGame>(), It.IsAny<ReleaseDecisionInformation>()), Times.Never());
            _pass2.Verify(c => c.IsSatisfiedBy(It.IsAny<RemoteGame>(), It.IsAny<ReleaseDecisionInformation>()), Times.Never());
            _pass3.Verify(c => c.IsSatisfiedBy(It.IsAny<RemoteGame>(), It.IsAny<ReleaseDecisionInformation>()), Times.Never());
        }

        [Test]
        public void should_map_a_title_the_regexes_cannot_parse()
        {
            GivenSpecifications(_pass1, _pass2, _pass3);
            _reports[0].Title = "Not parsable";

            Subject.GetRssDecision(_reports).ToList();

            Mocker.GetMock<IParsingService>().Verify(c => c.Map(It.IsAny<ParsedGameInfo>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<SearchCriteriaBase>()), Times.Once());
        }

        [Test]
        public void should_not_attempt_to_map_episode_if_series_title_is_blank()
        {
            GivenSpecifications(_pass1, _pass2, _pass3);
            _reports[0].Title = "S19E37 - Snow White and the Seven Dwarves";

            var results = Subject.GetRssDecision(_reports).ToList();

            Mocker.GetMock<IParsingService>().Verify(c => c.Map(It.IsAny<ParsedGameInfo>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<SearchCriteriaBase>()), Times.Never());

            _pass1.Verify(c => c.IsSatisfiedBy(It.IsAny<RemoteGame>(), It.IsAny<ReleaseDecisionInformation>()), Times.Never());
            _pass2.Verify(c => c.IsSatisfiedBy(It.IsAny<RemoteGame>(), It.IsAny<ReleaseDecisionInformation>()), Times.Never());
            _pass3.Verify(c => c.IsSatisfiedBy(It.IsAny<RemoteGame>(), It.IsAny<ReleaseDecisionInformation>()), Times.Never());

            results.Should().BeEmpty();
        }

        [Test]
        public void should_return_rejected_result_for_unparsable_search()
        {
            GivenSpecifications(_pass1, _pass2, _pass3);
            _reports[0].Title = "S19E37 - Snow White and the Seven Dwarves";

            Subject.GetSearchDecision(_reports, new SingleEpisodeSearchCriteria()).ToList();

            Mocker.GetMock<IParsingService>().Verify(c => c.Map(It.IsAny<ParsedGameInfo>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<SearchCriteriaBase>()), Times.Never());

            _pass1.Verify(c => c.IsSatisfiedBy(It.IsAny<RemoteGame>(), It.IsAny<ReleaseDecisionInformation>()), Times.Never());
            _pass2.Verify(c => c.IsSatisfiedBy(It.IsAny<RemoteGame>(), It.IsAny<ReleaseDecisionInformation>()), Times.Never());
            _pass3.Verify(c => c.IsSatisfiedBy(It.IsAny<RemoteGame>(), It.IsAny<ReleaseDecisionInformation>()), Times.Never());
        }

        [Test]
        public void should_not_attempt_to_make_decision_if_series_is_unknown()
        {
            GivenSpecifications(_pass1, _pass2, _pass3);

            _remoteEpisode.Series = null;

            Subject.GetRssDecision(_reports);

            _pass1.Verify(c => c.IsSatisfiedBy(It.IsAny<RemoteGame>(), It.IsAny<ReleaseDecisionInformation>()), Times.Never());
            _pass2.Verify(c => c.IsSatisfiedBy(It.IsAny<RemoteGame>(), It.IsAny<ReleaseDecisionInformation>()), Times.Never());
            _pass3.Verify(c => c.IsSatisfiedBy(It.IsAny<RemoteGame>(), It.IsAny<ReleaseDecisionInformation>()), Times.Never());
        }

        [Test]
        public void broken_report_shouldnt_blowup_the_process()
        {
            GivenSpecifications(_pass1);

            Mocker.GetMock<IParsingService>().Reset();

            Mocker.GetMock<IParsingService>().Setup(c => c.Map(It.IsAny<ParsedGameInfo>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<SearchCriteriaBase>()))
                     .Throws<TestException>();

            _reports = new List<ReleaseInfo>
                {
                    new ReleaseInfo { Title = "Super.Mario.64.USA.N64-DUMP" },
                    new ReleaseInfo { Title = "Super.Mario.64.USA.N64-DUMP" },
                    new ReleaseInfo { Title = "Super.Mario.64.USA.N64-DUMP" }
                };

            Subject.GetRssDecision(_reports);

            Mocker.GetMock<IParsingService>().Verify(c => c.Map(It.IsAny<ParsedGameInfo>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<SearchCriteriaBase>()), Times.Exactly(_reports.Count));

            ExceptionVerification.ExpectedErrors(3);
        }

        [Test]
        public void should_return_unknown_series_rejection_if_series_is_unknown()
        {
            GivenSpecifications(_pass1, _pass2, _pass3);

            _remoteEpisode.Series = null;

            var result = Subject.GetRssDecision(_reports);

            result.Should().HaveCount(1);
        }

        [Test]
        public void should_only_include_reports_for_requested_episodes()
        {
            var series = Builder<Platform>.CreateNew()
                                        .With(s => s.Title = "Nintendo Entertainment System")
                                        .With(s => s.TitleSlug = "nes")
                                        .Build();

            var episodes = new List<Game>
            {
                new Game { Id = 1, PlatformId = series.Id, Platform = series, Title = "Super Mario Bros", RegionNumber = 1, GameNumber = 1 },
                new Game { Id = 2, PlatformId = series.Id, Platform = series, Title = "The Legend of Zelda", RegionNumber = 1, GameNumber = 2 }
            };

            var criteria = new SeasonSearchCriteria { Series = series, Episodes = episodes.Take(1).ToList(), SeasonNumber = 1 };

            var reports = new List<ReleaseInfo>
            {
                new ReleaseInfo { Title = "Super.Mario.Bros.NES-DUMP" },
                new ReleaseInfo { Title = "The.Legend.of.Zelda.NES-DUMP" }
            };

            Mocker.GetMock<IParsingService>()
                .Setup(v => v.Map(It.IsAny<ParsedGameInfo>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<SearchCriteriaBase>()))
                .Returns<ParsedGameInfo, int, int, string, SearchCriteriaBase>((p, _, _, _, _) =>
                    new RemoteGame
                    {
                        DownloadAllowed = true,
                        ParsedEpisodeInfo = p,
                        Series = series,
                        Episodes = p.EpisodeNumbers?.Any() == true ? episodes.Where(v => v.GameNumber == p.EpisodeNumbers.First()).ToList() : new List<Game>()
                    });

            Mocker.SetConstant<IEnumerable<IDownloadDecisionEngineSpecification>>(new List<IDownloadDecisionEngineSpecification>
            {
                Mocker.Resolve<Controllarr.Core.DecisionEngine.Specifications.Search.GameRequestedSpecification>()
            });

            var decisions = Subject.GetSearchDecision(reports, criteria);

            var approvedDecisions = decisions.Where(v => v.Approved).ToList();

            approvedDecisions.Count.Should().Be(1);
        }

        [Test]
        public void should_not_allow_download_if_series_is_unknown()
        {
            GivenSpecifications(_pass1, _pass2, _pass3);

            _remoteEpisode.Series = null;

            var result = Subject.GetRssDecision(_reports);

            result.Should().HaveCount(1);

            result.First().RemoteEpisode.DownloadAllowed.Should().BeFalse();
        }

        [Test]
        public void should_not_allow_download_if_no_episodes_found()
        {
            GivenSpecifications(_pass1, _pass2, _pass3);

            _remoteEpisode.Episodes = new List<Game>();

            var result = Subject.GetRssDecision(_reports);

            result.Should().HaveCount(1);

            result.First().RemoteEpisode.DownloadAllowed.Should().BeFalse();
        }

        [Test]
        public void should_return_a_decision_when_exception_is_caught()
        {
            GivenSpecifications(_pass1);

            Mocker.GetMock<IParsingService>().Reset();

            Mocker.GetMock<IParsingService>().Setup(c => c.Map(It.IsAny<ParsedGameInfo>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<SearchCriteriaBase>()))
                     .Throws<TestException>();

            _reports = new List<ReleaseInfo>
                {
                    new ReleaseInfo { Title = "Super.Mario.64.USA.N64-DUMP" },
                };

            Subject.GetRssDecision(_reports).Should().HaveCount(1);

            ExceptionVerification.ExpectedErrors(1);
        }

        [Test]
        public void should_return_unknown_series_rejection_if_series_title_is_an_alias_for_another_series()
        {
            GivenSpecifications(_pass1, _pass2, _pass3);

            _remoteEpisode.Series = null;

            var result = Subject.GetRssDecision(_reports);

            result.Should().HaveCount(1);
            result.First().Rejections.First().Reason.Should().Be(DownloadRejectionReason.UnknownPlatform);
        }

        [Test]
        public void should_skip_tv_and_video_releases()
        {
            var tvReports = new List<ReleaseInfo>
            {
                new ReleaseInfo { Title = "The.Office.S03E115.DVDRip.XviD-OSiTV" },
                new ReleaseInfo { Title = "Breaking.Bad.S05E16.720p.HDTV.x264-ASAP.mkv" },
                new ReleaseInfo { Title = "[HorribleSubs] One Piece - 950 [1080p].mkv" },
                new ReleaseInfo { Title = "The.Office.Season.3.Complete.1080p" },
                new ReleaseInfo { Title = "Show.Title.S02.Complete.720p.HDTV" }
            };

            var decisions = Subject.GetRssDecision(tvReports).ToList();

            decisions.Should().BeEmpty();
        }

        [Test]
        public void should_match_rom_releases_quickly_against_large_episode_catalog()
        {
            var series = Builder<Platform>.CreateNew()
                                        .With(s => s.Id = 10)
                                        .With(s => s.Title = "Nintendo 64")
                                        .With(s => s.CleanTitle = "nintendo64")
                                        .With(s => s.TitleSlug = "nintendo-64")
                                        .Build();

            var episodes = new List<Game>(5000);
            for (var i = 1; i <= 5000; i++)
            {
                episodes.Add(new Game
                {
                    Id = i,
                    PlatformId = series.Id,
                    Platform = series,
                    RegionNumber = 1,
                    GameNumber = i,
                    Title = i == 2500 ? "Super Mario 64" : i == 4200 ? "Ys" : $"Retro Adventure Title {i}"
                });
            }

            var criteria = new SeasonSearchCriteria
            {
                Series = series,
                Episodes = episodes,
                SeasonNumber = 1
            };

            var reports = new List<ReleaseInfo>(200);
            for (var i = 0; i < 197; i++)
            {
                reports.Add(new ReleaseInfo { Title = $"Retro.Adventure.Title.{(i % 200) + 1}.(USA).N64.z64" });
            }

            reports.Add(new ReleaseInfo { Title = "Super.Mario.64.(USA).N64.z64" });
            reports.Add(new ReleaseInfo { Title = "Ys.(Japan).N64.z64" });
            reports.Add(new ReleaseInfo { Title = "Super.Mario.64.(USA).PS2.iso" });

            var episodeByNumber = episodes.ToDictionary(e => e.GameNumber);

            Mocker.GetMock<IParsingService>()
                .Setup(v => v.Map(It.IsAny<ParsedGameInfo>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<SearchCriteriaBase>()))
                .Returns<ParsedGameInfo, int, int, string, SearchCriteriaBase>((p, _, _, _, _) =>
                    new RemoteGame
                    {
                        DownloadAllowed = true,
                        ParsedEpisodeInfo = p,
                        Series = series,
                        Episodes = p.EpisodeNumbers?.Select(n => episodeByNumber[n]).ToList() ?? new List<Game>()
                    });

            GivenSpecifications(_pass1);

            var sw = Stopwatch.StartNew();
            var decisions = Subject.GetSearchDecision(reports, criteria).ToList();
            sw.Stop();

            decisions.Should().HaveCount(199);
            decisions.Count(d => d.Approved).Should().Be(199);
            decisions.Should().ContainSingle(d => d.Approved && d.RemoteEpisode.Episodes.Any(e => e.Id == 2500) && d.RemoteEpisode.Release.Title == "Super.Mario.64.(USA).N64.z64");
            decisions.Should().ContainSingle(d => d.Approved && d.RemoteEpisode.Episodes.Any(e => e.Id == 4200) && d.RemoteEpisode.Release.Title == "Ys.(Japan).N64.z64");
            decisions.Should().NotContain(d => d.RemoteEpisode.Release.Title == "Super.Mario.64.(USA).PS2.iso");
            sw.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(5));
        }

        [Test]
        public void should_reject_sequels_wrong_regions_tv_rips_saves_betas_and_hacks_on_retail_single_game_search()
        {
            var series = Builder<Platform>.CreateNew()
                                        .With(s => s.Id = 44)
                                        .With(s => s.Title = "Nintendo DS")
                                        .With(s => s.CleanTitle = "nintendods")
                                        .With(s => s.TitleSlug = "nds")
                                        .Build();

            var pokemonWhite = new Game
            {
                Id = 101,
                PlatformId = series.Id,
                Platform = series,
                RegionNumber = 1,
                GameNumber = 101,
                Title = "Pokemon - White Version"
            };

            var criteria = new SingleEpisodeSearchCriteria
            {
                Series = series,
                Episodes = new List<Game> { pokemonWhite },
                SeasonNumber = 1,
                EpisodeNumber = 101
            };

            var reports = new List<ReleaseInfo>
            {
                new ReleaseInfo { Title = "Pokemon.White.Version.(USA).NDS-DUMP" },
                new ReleaseInfo { Title = "Pokemon.White.Version.2.(USA).NDS-DUMP" },
                new ReleaseInfo { Title = "Pokemon.White.Version.EUR.NDS-SweeTnDs" },
                new ReleaseInfo { Title = "POKEMON White eu-nl (dsi bins dumped)" },
                new ReleaseInfo { Title = "Pokemon White (PT-BR)" },
                new ReleaseInfo { Title = "Pokemon White Version Fan Translated" },
                new ReleaseInfo { Title = "Pokemon White 2 Kaizo Full Release V 1d 5" },
                new ReleaseInfo { Title = "Pokemon Diamond And Pearl Cartoon Network TVRips 2007-2008" },
                new ReleaseInfo { Title = "Pokemon White Save. 7z" },
                new ReleaseInfo { Title = "Pokemon White Version (USA) (Beta)" },
                new ReleaseInfo { Title = "Pokemon White Version Demo (Shareware)" }
            };

            Mocker.GetMock<IParsingService>()
                .Setup(v => v.Map(It.IsAny<ParsedGameInfo>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<SearchCriteriaBase>()))
                .Returns<ParsedGameInfo, int, int, string, SearchCriteriaBase>((p, _, _, _, _) =>
                    new RemoteGame
                    {
                        DownloadAllowed = true,
                        ParsedEpisodeInfo = p,
                        Series = series,
                        Episodes = p.SeasonNumber == 1 ? new List<Game> { pokemonWhite } : new List<Game>()
                    });

            Mocker.SetConstant<IEnumerable<IDownloadDecisionEngineSpecification>>(new List<IDownloadDecisionEngineSpecification>
            {
                Mocker.Resolve<Controllarr.Core.DecisionEngine.Specifications.PlatformPackOnlySpecification>(),
                Mocker.Resolve<Controllarr.Core.DecisionEngine.Specifications.Search.SingleGameSearchMatchSpecification>(),
                Mocker.Resolve<Controllarr.Core.DecisionEngine.Specifications.Search.GameRequestedSpecification>()
            });

            var decisions = Subject.GetSearchDecision(reports, criteria).ToList();

            decisions.Where(d => d.Approved).Select(d => d.RemoteEpisode.Release.Title)
                .Should().BeEquivalentTo(new[] { "Pokemon.White.Version.(USA).NDS-DUMP" });
            decisions.Should().NotContain(d => d.RemoteEpisode.Release.Title.Contains("Cartoon Network TVRips"));
            decisions.Should().NotContain(d => d.RemoteEpisode.Release.Title.Contains("Save."));
        }

        [Test]
        public void should_short_circuit_database_upgrade_specs_when_parsing_tier_rejects_collection_pack()
        {
            var series = Builder<Platform>.CreateNew()
                                        .With(s => s.Id = 55)
                                        .With(s => s.Title = "Nintendo DS")
                                        .With(s => s.CleanTitle = "nintendods")
                                        .With(s => s.TitleSlug = "nds")
                                        .Build();

            var targetEp = new Game { Id = 1, PlatformId = series.Id, Platform = series, RegionNumber = 1, GameNumber = 1, Title = "Pokemon Diamond Version" };
            var criteria = new SingleEpisodeSearchCriteria
            {
                Series = series,
                Episodes = new List<Game> { targetEp },
                SeasonNumber = 1,
                EpisodeNumber = 1
            };

            var parsingRejectSpec = new Mock<IDownloadDecisionEngineSpecification>();
            parsingRejectSpec.SetupGet(s => s.Priority).Returns(SpecificationPriority.Parsing);
            parsingRejectSpec.SetupGet(s => s.Type).Returns(RejectionType.Permanent);
            parsingRejectSpec.Setup(s => s.IsSatisfiedBy(It.IsAny<RemoteGame>(), It.IsAny<ReleaseDecisionInformation>()))
                .Returns(DownloadSpecDecision.Reject(DownloadRejectionReason.FullRegion, "Collection package rejected"));

            var databaseUpgradeSpec = new Mock<IDownloadDecisionEngineSpecification>();
            databaseUpgradeSpec.SetupGet(s => s.Priority).Returns(SpecificationPriority.Database);
            databaseUpgradeSpec.SetupGet(s => s.Type).Returns(RejectionType.Permanent);

            Mocker.GetMock<IParsingService>()
                .Setup(v => v.Map(It.IsAny<ParsedGameInfo>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<SearchCriteriaBase>()))
                .Returns(_remoteEpisode);

            GivenSpecifications(parsingRejectSpec, databaseUpgradeSpec);

            var decisions = Subject.GetSearchDecision(new List<ReleaseInfo> { new ReleaseInfo { Title = "Nintendo DS Full Set (No-Intro)" } }, criteria).ToList();

            decisions.Should().ContainSingle().Which.Approved.Should().BeFalse();
            databaseUpgradeSpec.Verify(s => s.IsSatisfiedBy(It.IsAny<RemoteGame>(), It.IsAny<ReleaseDecisionInformation>()), Times.Never());
        }

        [Test]
        public void should_not_flag_single_game_from_internet_archive_redump_collection_as_multi_region()
        {
            var series = Builder<Platform>.CreateNew()
                                        .With(s => s.Id = 77)
                                        .With(s => s.Title = "Sega CD")
                                        .With(s => s.CleanTitle = "segacd")
                                        .With(s => s.TitleSlug = "segacd")
                                        .Build();

            var episodes = new List<Game>
            {
                new Game { Id = 1, PlatformId = series.Id, Platform = series, RegionNumber = 1, GameNumber = 1, Title = "After Burner III" },
                new Game { Id = 2, PlatformId = series.Id, Platform = series, RegionNumber = 2, GameNumber = 1, Title = "After Armageddon Gaiden" }
            };

            var reports = new List<ReleaseInfo>
            {
                new ReleaseInfo
                {
                    Title = "After Burner III (USA).7z",
                    InfoUrl = "https://archive.org/details/sega-cd-redump"
                },
                new ReleaseInfo
                {
                    Title = "Sonic Mega Collection (USA).7z",
                    InfoUrl = "https://archive.org/details/sega-cd-redump"
                },
                new ReleaseInfo
                {
                    Title = "Sega CD Redump Complete Set.7z",
                    InfoUrl = "https://archive.org/details/sega-cd-redump"
                }
            };

            Mocker.GetMock<IParsingService>()
                .Setup(v => v.Map(It.IsAny<ParsedGameInfo>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<SearchCriteriaBase>()))
                .Returns<ParsedGameInfo, int, int, string, SearchCriteriaBase>((p, _, _, _, _) =>
                    new RemoteGame
                    {
                        DownloadAllowed = true,
                        ParsedEpisodeInfo = p,
                        Series = series,
                        Episodes = episodes
                    });

            Mocker.SetConstant<IEnumerable<IDownloadDecisionEngineSpecification>>(new List<IDownloadDecisionEngineSpecification>
            {
                Mocker.Resolve<MultiRegionSpecification>()
            });

            var decisions = Subject.GetRssDecision(reports).ToList();

            decisions.Should().HaveCount(3);
            decisions[0].Approved.Should().BeTrue();
            decisions[0].RemoteEpisode.ParsedEpisodeInfo.IsMultiSeason.Should().BeFalse();
            decisions[1].Approved.Should().BeTrue();
            decisions[1].RemoteEpisode.ParsedEpisodeInfo.IsMultiSeason.Should().BeFalse();
            decisions[2].Approved.Should().BeFalse();
            decisions[2].RemoteEpisode.ParsedEpisodeInfo.IsMultiSeason.Should().BeTrue();
        }

        [Test]
        public void should_match_philips_cdi_dash_formatted_releases_and_reject_atari_st_and_tv_bleed()
        {
            var platform = new Platform
            {
                Id = 55,
                Title = "Philips CD-i",
                CleanTitle = "cdi",
                TitleSlug = "cdi",
                Seasons = new List<Region> { new Region { SeasonNumber = 1 }, new Region { SeasonNumber = 2 } }
            };

            var game1 = new Game { Id = 501, PlatformId = 55, RegionNumber = 1, GameNumber = 1, Title = "Escape From Cyber City" };
            var game2 = new Game { Id = 502, PlatformId = 55, RegionNumber = 1, GameNumber = 2, Title = "How The Rhinoceros Got His Skin" };
            var game3 = new Game { Id = 503, PlatformId = 55, RegionNumber = 1, GameNumber = 3, Title = "The Addams Family" };

            var searchCriteria = new SeasonSearchCriteria
            {
                Series = platform,
                SeasonNumber = 1,
                Episodes = new List<Game> { game1, game2, game3 }
            };

            var reports = new List<ReleaseInfo>
            {
                new ReleaseInfo { Title = "Escape From Cyber City - Philips CD-i - USA", Indexer = "Internet Archive" },
                new ReleaseInfo { Title = "How The Rhinoceros Got His Skin - Philips CDi - USA Release", Indexer = "Internet Archive" },
                new ReleaseInfo { Title = "The Addams Family (Atari ST)", Indexer = "Internet Archive" },
                new ReleaseInfo { Title = "The Addams Family (tv series)", Indexer = "Internet Archive" },
                new ReleaseInfo { Title = "The Addams Family (tv show)", Indexer = "Internet Archive" }
            };

            Mocker.GetMock<IParsingService>()
                .Setup(c => c.Map(It.IsAny<ParsedGameInfo>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), searchCriteria))
                .Returns<ParsedGameInfo, int, int, string, SearchCriteriaBase>((p, tvdb, rage, imdb, sc) => new RemoteGame
                {
                    Series = sc.Series,
                    ParsedEpisodeInfo = p,
                    Episodes = p.EpisodeNumbers?.Contains(1) == true
                        ? new List<Game> { game1 }
                        : new List<Game> { game2 }
                });

            GivenSpecifications(_pass1);

            var decisions = Subject.GetSearchDecision(reports, searchCriteria);

            decisions.Should().HaveCount(2);
            decisions.Should().OnlyContain(d => d.Approved);
            decisions.Select(d => d.RemoteEpisode.Episodes.Single().Title)
                .Should().BeEquivalentTo(new[] { "Escape From Cyber City", "How The Rhinoceros Got His Skin" });
        }

        [Test]
        public void should_resolve_single_game_scene_and_collection_title_releases_in_rss_sync()
        {
            var ps2Platform = new Platform
            {
                Id = 60,
                Title = "Sony PlayStation 2",
                CleanTitle = "playstation2",
                TitleSlug = "ps2",
                Seasons = new List<Region> { new Region { SeasonNumber = 1 }, new Region { SeasonNumber = 2 } }
            };

            var wiiPlatform = new Platform
            {
                Id = 61,
                Title = "Nintendo Wii",
                CleanTitle = "wii",
                TitleSlug = "wii",
                Seasons = new List<Region> { new Region { SeasonNumber = 1 }, new Region { SeasonNumber = 2 } }
            };

            var nightfire = new Game { Id = 601, PlatformId = 60, RegionNumber = 1, GameNumber = 1, Title = "007 - Nightfire" };
            var monopolyCollection = new Game { Id = 602, PlatformId = 61, RegionNumber = 2, GameNumber = 1, Title = "Monopoly Collection" };

            Mocker.GetMock<IGameService>()
                .Setup(e => e.GetEpisodeBySeries(60))
                .Returns(new List<Game> { nightfire });
            Mocker.GetMock<IGameService>()
                .Setup(e => e.GetEpisodeBySeries(61))
                .Returns(new List<Game> { monopolyCollection });

            Mocker.GetMock<IParsingService>()
                .Setup(c => c.Map(It.IsAny<ParsedGameInfo>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), null))
                .Returns<ParsedGameInfo, int, int, string, SearchCriteriaBase>((p, _, _, _, _) => new RemoteGame
                {
                    Series = p.SeriesTitle?.Contains("Wii", StringComparison.OrdinalIgnoreCase) == true ? wiiPlatform : ps2Platform,
                    ParsedEpisodeInfo = p,
                    Episodes = new List<Game>()
                });

            Mocker.SetConstant<IEnumerable<IDownloadDecisionEngineSpecification>>(new List<IDownloadDecisionEngineSpecification>
            {
                Mocker.Resolve<MultiRegionSpecification>()
            });

            var reports = new List<ReleaseInfo>
            {
                new ReleaseInfo { Title = "Sony.PS2.007.Nightfire.USA", Indexer = "NZBgeek" },
                new ReleaseInfo { Title = "Monopoly Collection PAL WII-ZER0", Indexer = "NZBgeek" }
            };

            var decisions = Subject.GetRssDecision(reports).ToList();

            decisions.Should().HaveCount(2);
            decisions.Should().OnlyContain(d => d.Approved);
            decisions[0].RemoteEpisode.Episodes.Should().ContainSingle(e => e.Id == 601);
            decisions[1].RemoteEpisode.Episodes.Should().ContainSingle(e => e.Id == 602);
            decisions[1].RemoteEpisode.ParsedEpisodeInfo.IsMultiSeason.Should().BeFalse();
        }

        [Test]
        public void should_not_flag_redump_source_hack_as_multi_region_full_set_and_should_match_xboxdvd_and_scene_language_tags()
        {
            var xboxPlatform = new Platform
            {
                Id = 70,
                Title = "Microsoft Xbox",
                CleanTitle = "xbox",
                TitleSlug = "xbox",
                Seasons = new List<Region> { new Region { SeasonNumber = 1 } }
            };

            var ps2Platform = new Platform
            {
                Id = 71,
                Title = "Sony PlayStation 2",
                CleanTitle = "playstation2",
                TitleSlug = "ps2",
                Seasons = new List<Region> { new Region { SeasonNumber = 1 } }
            };

            var saturnPlatform = new Platform
            {
                Id = 72,
                Title = "Sega Saturn",
                CleanTitle = "saturn",
                TitleSlug = "saturn",
                Seasons = new List<Region> { new Region { SeasonNumber = 1 } }
            };

            var wiiPlatform = new Platform
            {
                Id = 73,
                Title = "Nintendo Wii",
                CleanTitle = "wii",
                TitleSlug = "wii",
                Seasons = new List<Region> { new Region { SeasonNumber = 1 }, new Region { SeasonNumber = 2 } }
            };

            var area51 = new Game { Id = 701, PlatformId = 70, RegionNumber = 1, GameNumber = 1, Title = "Area 51" };
            var game24 = new Game { Id = 702, PlatformId = 71, RegionNumber = 1, GameNumber = 1, Title = "24 - The Game" };
            var legendOfOasis = new Game { Id = 703, PlatformId = 72, RegionNumber = 1, GameNumber = 1, Title = "Legend of Oasis 4-in-1 Hack" };
            var captainAmerica = new Game { Id = 704, PlatformId = 73, RegionNumber = 2, GameNumber = 1, Title = "Captain America: Super Soldier" };

            Mocker.GetMock<IGameService>().Setup(e => e.GetEpisodeBySeries(70)).Returns(new List<Game> { area51 });
            Mocker.GetMock<IGameService>().Setup(e => e.GetEpisodeBySeries(71)).Returns(new List<Game> { game24 });
            Mocker.GetMock<IGameService>().Setup(e => e.GetEpisodeBySeries(72)).Returns(new List<Game> { legendOfOasis });
            Mocker.GetMock<IGameService>().Setup(e => e.GetEpisodeBySeries(73)).Returns(new List<Game> { captainAmerica });

            Mocker.GetMock<IParsingService>()
                .Setup(c => c.Map(It.IsAny<ParsedGameInfo>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), null))
                .Returns<ParsedGameInfo, int, int, string, SearchCriteriaBase>((p, _, _, _, _) =>
                {
                    var matchedSeries = p.SeriesTitle switch
                    {
                        var t when t != null && t.Contains("Xbox", StringComparison.OrdinalIgnoreCase) => xboxPlatform,
                        var t when t != null && t.Contains("PlayStation 2", StringComparison.OrdinalIgnoreCase) => ps2Platform,
                        var t when t != null && t.Contains("Saturn", StringComparison.OrdinalIgnoreCase) => saturnPlatform,
                        _ => wiiPlatform
                    };

                    return new RemoteGame
                    {
                        Series = matchedSeries,
                        ParsedEpisodeInfo = p,
                        Episodes = new List<Game>()
                    };
                });

            Mocker.SetConstant<IEnumerable<IDownloadDecisionEngineSpecification>>(new List<IDownloadDecisionEngineSpecification>
            {
                Mocker.Resolve<MultiRegionSpecification>()
            });

            var reports = new List<ReleaseInfo>
            {
                new ReleaseInfo { Title = "Area 51-USA-XBOXDVD-DAGGER", Indexer = "NZBgeek" },
                new ReleaseInfo { Title = "Sony.PS2.24.The.Game.USA.En.Fr.Es", Indexer = "NZBgeek" },
                new ReleaseInfo
                {
                    Title = "Legend of Oasis 4-in-1 Hack (U) Redump Source v1.1 paul_met.7z",
                    Indexer = "Internet Archive",
                    InfoUrl = "https://archive.org/details/sega-saturn-hacks"
                },
                new ReleaseInfo { Title = "Captain.America.Super.Soldier.PAL.iNT.WII-GXC", Indexer = "NZBgeek" }
            };

            var decisions = Subject.GetRssDecision(reports).ToList();

            decisions.Should().HaveCount(4);
            decisions.Should().OnlyContain(d => d.Approved);
            decisions[0].RemoteEpisode.Episodes.Should().ContainSingle(e => e.Id == 701);
            decisions[1].RemoteEpisode.Episodes.Should().ContainSingle(e => e.Id == 702);
            decisions[2].RemoteEpisode.Episodes.Should().ContainSingle(e => e.Id == 703);
            decisions[2].RemoteEpisode.ParsedEpisodeInfo.IsMultiSeason.Should().BeFalse();
            decisions[3].RemoteEpisode.Episodes.Should().ContainSingle(e => e.Id == 704);
        }

        [Test]
        public void should_not_match_retail_dump_to_rom_hack_search()
        {
            var segaCdSeries = Builder<Platform>.CreateNew()
                .With(s => s.Id = 90)
                .With(s => s.Title = "Sega CD")
                .With(s => s.TitleSlug = "segacd")
                .Build();

            var hackGame = Builder<Game>.CreateNew()
                .With(e => e.Id = 901)
                .With(e => e.PlatformId = 90)
                .With(e => e.RegionNumber = 6)
                .With(e => e.GameNumber = 1)
                .With(e => e.Title = "Sonic The Hedgehog CD")
                .Build();

            var searchCriteria = new SingleEpisodeSearchCriteria
            {
                Series = segaCdSeries,
                Episodes = new List<Game> { hackGame }
            };

            var reports = new List<ReleaseInfo>
            {
                new ReleaseInfo { Title = "Sonic The Hedgehog CD (Japan).7z", Indexer = "Internet Archive" }
            };

            Mocker.GetMock<IParsingService>()
                .Setup(c => c.Map(It.IsAny<ParsedGameInfo>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<SearchCriteriaBase>()))
                .Returns<ParsedGameInfo, int, int, string, SearchCriteriaBase>((p, _, _, _, _) => new RemoteGame
                {
                    Series = segaCdSeries,
                    Episodes = new List<Game> { hackGame },
                    ParsedEpisodeInfo = p
                });

            Mocker.SetConstant<IEnumerable<IDownloadDecisionEngineSpecification>>(new List<IDownloadDecisionEngineSpecification>());

            var decisions = Subject.GetSearchDecision(reports, searchCriteria).ToList();

            decisions.Should().ContainSingle();
            decisions[0].Approved.Should().BeFalse();
        }

        [Test]
        public void should_not_match_retail_dump_to_translation_slot_during_rss_sync()
        {
            var segaCdSeries = Builder<Platform>.CreateNew()
                .With(s => s.Id = 91)
                .With(s => s.Title = "Sega CD")
                .With(s => s.TitleSlug = "segacd")
                .Build();

            var translationGame = Builder<Game>.CreateNew()
                .With(e => e.Id = 902)
                .With(e => e.PlatformId = 91)
                .With(e => e.RegionNumber = 9)
                .With(e => e.GameNumber = 1)
                .With(e => e.Title = "Game no Kandume Vol. 1")
                .Build();

            var reports = new List<ReleaseInfo>
            {
                new ReleaseInfo { Title = "Game no Kandume Vol. 1 (Japan).chd", Indexer = "Internet Archive" }
            };

            Mocker.GetMock<IParsingService>()
                .Setup(c => c.Map(It.IsAny<ParsedGameInfo>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<SearchCriteriaBase>()))
                .Returns<ParsedGameInfo, int, int, string, SearchCriteriaBase>((p, _, _, _, _) => new RemoteGame
                {
                    Series = segaCdSeries,
                    Episodes = new List<Game> { translationGame },
                    ParsedEpisodeInfo = p
                });

            Mocker.SetConstant<IEnumerable<IDownloadDecisionEngineSpecification>>(new List<IDownloadDecisionEngineSpecification>());

            var decisions = Subject.GetRssDecision(reports).ToList();

            decisions.Should().ContainSingle();
            decisions[0].Approved.Should().BeFalse();
        }

        [TestCase("Wing Commander III - Heart of the Tiger (3DO) (German)", 1, false)]
        [TestCase("Total Eclipse (Japanese) (Panasonic 3DO)", 2, false)]
        [TestCase("Total Eclipse (Panasonic 3DO)", 1, true)]
        [TestCase("Total Eclipse (USA, Europe) (3DO)", 2, true)]
        [TestCase("Total Eclipse (World) (3DO)", 3, true)]
        [TestCase("Fallout 3 [BCAS-20061]", 1, false)]
        [TestCase("Fallout 3 [BCAS-20061]", 4, true)]
        [TestCase("Fallout New Vegas Ultimate Edition [BLES01478]", 1, false)]
        [TestCase("Fallout New Vegas Ultimate Edition [BLES01478]", 2, true)]
        [TestCase("Fallout 3 [BLUS-30185]", 1, true)]
        public void should_reject_explicit_region_mismatch_on_game_search(string releaseTitle, int targetSeasonNumber, bool expectedApproved)
        {
            var isPs3 = releaseTitle.Contains("Fallout", StringComparison.OrdinalIgnoreCase);
            var series = Builder<Platform>.CreateNew()
                .With(s => s.Id = 92)
                .With(s => s.Title = isPs3 ? "Sony PlayStation 3" : "3DO Interactive Multiplayer")
                .With(s => s.TitleSlug = isPs3 ? "ps3" : "3do")
                .Build();

            var targetGame = Builder<Game>.CreateNew()
                .With(e => e.Id = 903)
                .With(e => e.PlatformId = 92)
                .With(e => e.RegionNumber = targetSeasonNumber)
                .With(e => e.GameNumber = 1)
                .With(e => e.Title = isPs3 ? "Fallout 3" : "Total Eclipse")
                .Build();

            var searchCriteria = new SingleEpisodeSearchCriteria
            {
                Series = series,
                Episodes = new List<Game> { targetGame }
            };

            var reports = new List<ReleaseInfo>
            {
                new ReleaseInfo { Title = releaseTitle, Indexer = "Internet Archive" }
            };

            Mocker.GetMock<IParsingService>()
                .Setup(c => c.Map(It.IsAny<ParsedGameInfo>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<SearchCriteriaBase>()))
                .Returns<ParsedGameInfo, int, int, string, SearchCriteriaBase>((p, _, _, _, _) => new RemoteGame
                {
                    Series = series,
                    Episodes = new List<Game> { targetGame },
                    ParsedEpisodeInfo = p
                });

            Mocker.SetConstant<IEnumerable<IDownloadDecisionEngineSpecification>>(new List<IDownloadDecisionEngineSpecification>());

            var decisions = Subject.GetSearchDecision(reports, searchCriteria).ToList();

            decisions.Should().ContainSingle();
            decisions[0].Approved.Should().Be(expectedApproved);
        }

        [Test]
        public void should_reject_pc_gog_installer_and_frontend_asset_pack_releases()
        {
            var ps3Series = Builder<Platform>.CreateNew()
                .With(s => s.Id = 93)
                .With(s => s.Title = "Sony PlayStation 3")
                .With(s => s.TitleSlug = "ps3")
                .Build();

            var falloutNv = Builder<Game>.CreateNew()
                .With(e => e.Id = 904)
                .With(e => e.PlatformId = 93)
                .With(e => e.RegionNumber = 1)
                .With(e => e.GameNumber = 1)
                .With(e => e.Title = "Fallout: New Vegas")
                .Build();

            var searchCriteria = new SingleEpisodeSearchCriteria
            {
                Series = ps3Series,
                Episodes = new List<Game> { falloutNv }
            };

            var reports = new List<ReleaseInfo>
            {
                new ReleaseInfo
                {
                    Title = "Fallout New Vegas: Ultimate Edition",
                    DownloadUrl = "https://archive.org/compress/setup_fallout_new_vegas_1.4.0.525_12010-1_202602",
                    Indexer = "Internet Archive"
                },
                new ReleaseInfo
                {
                    Title = "EmulationStation Assets",
                    DownloadUrl = "https://archive.org/compress/emulationstation-assets",
                    Indexer = "Internet Archive"
                }
            };

            Mocker.GetMock<IParsingService>()
                .Setup(c => c.Map(It.IsAny<ParsedGameInfo>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<SearchCriteriaBase>()))
                .Returns<ParsedGameInfo, int, int, string, SearchCriteriaBase>((p, _, _, _, _) => new RemoteGame
                {
                    Series = ps3Series,
                    Episodes = new List<Game> { falloutNv },
                    ParsedEpisodeInfo = p
                });

            Mocker.SetConstant<IEnumerable<IDownloadDecisionEngineSpecification>>(new List<IDownloadDecisionEngineSpecification>());

            var decisions = Subject.GetSearchDecision(reports, searchCriteria).ToList();

            decisions.Should().HaveCount(2);
            decisions.Should().OnlyContain(d => !d.Approved);
        }

        [Test]
        public void should_reject_frontend_os_and_sd_card_images_on_collection_and_game_searches()
        {
            var n64ddSeries = Builder<Platform>.CreateNew()
                .With(s => s.Id = 94)
                .With(s => s.Title = "Nintendo 64DD")
                .With(s => s.TitleSlug = "nintendo-64dd")
                .Build();

            var game = Builder<Game>.CreateNew()
                .With(e => e.Id = 9401)
                .With(e => e.PlatformId = 94)
                .With(e => e.RegionNumber = 3)
                .With(e => e.GameNumber = 1)
                .With(e => e.Title = "Dezaemon DD")
                .Build();

            var reports = new List<ReleaseInfo>
            {
                new ReleaseInfo
                {
                    Title = "RECALBOX 10.0.5 - PI4 - 128Go - ARCADE + NO INTRO",
                    DownloadUrl = "https://archive.org/compress/recalbox-10.0.5-pi4-128go",
                    Indexer = "Internet Archive"
                },
                new ReleaseInfo
                {
                    Title = "Batocera v39 Raspberry Pi 4 256GB Image",
                    DownloadUrl = "https://archive.org/compress/batocera-v39-pi4",
                    Indexer = "Internet Archive"
                },
                new ReleaseInfo
                {
                    Title = "Nintendo 64DD No-Intro Collection",
                    DownloadUrl = "https://archive.org/compress/nintendo-64dd-no-intro",
                    Indexer = "Internet Archive"
                }
            };

            Mocker.GetMock<IParsingService>()
                .Setup(c => c.Map(It.IsAny<ParsedGameInfo>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<SearchCriteriaBase>()))
                .Returns<ParsedGameInfo, int, int, string, SearchCriteriaBase>((p, _, _, _, _) => new RemoteGame
                {
                    Series = n64ddSeries,
                    Episodes = new List<Game> { game },
                    ParsedEpisodeInfo = p
                });

            Mocker.SetConstant<IEnumerable<IDownloadDecisionEngineSpecification>>(new List<IDownloadDecisionEngineSpecification>());

            var collectionCriteria = new SeasonSearchCriteria
            {
                Series = n64ddSeries,
                Episodes = new List<Game> { game },
                SeasonNumber = 3
            };

            var collectionDecisions = Subject.GetSearchDecision(reports, collectionCriteria).ToList();
            collectionDecisions.Should().HaveCount(3);
            collectionDecisions[0].Approved.Should().BeFalse();
            collectionDecisions[1].Approved.Should().BeFalse();
            collectionDecisions[2].Approved.Should().BeTrue();

            var singleCriteria = new SingleEpisodeSearchCriteria
            {
                Series = n64ddSeries,
                Episodes = new List<Game> { game }
            };

            var singleDecisions = Subject.GetSearchDecision(reports, singleCriteria).ToList();
            singleDecisions.Should().HaveCount(3);
            singleDecisions[0].Approved.Should().BeFalse();
            singleDecisions[1].Approved.Should().BeFalse();
            singleDecisions[2].Approved.Should().BeTrue();
        }

        [TestCase("Fallout New Vegas Ultimate Edition XBOX360-SPARE", "Fallout - New Vegas", true)]
        [TestCase("Fallout New Vegas Game of the Year Edition XBOX360-STRANGE", "Fallout - New Vegas", true)]
        [TestCase("Red Dead Redemption GOTY XBOX360-COMPLEX", "Red Dead Redemption", true)]
        [TestCase("Halo 3 Platinum Hits XBOX360", "Halo 3", true)]
        [TestCase("Unrelated Game Ultimate Edition XBOX360-SPARE", "Fallout - New Vegas", false)]
        public void should_match_edition_suffixed_xbox360_releases_to_base_game_title(string releaseTitle, string gameTitle, bool expectedApproved)
        {
            var xbox360 = Builder<Platform>.CreateNew()
                .With(s => s.Id = 207)
                .With(s => s.Title = "Microsoft Xbox 360")
                .With(s => s.TitleSlug = "xbox360")
                .Build();

            var game = Builder<Game>.CreateNew()
                .With(e => e.Id = 484983)
                .With(e => e.PlatformId = 207)
                .With(e => e.RegionNumber = 1)
                .With(e => e.GameNumber = 1)
                .With(e => e.Title = gameTitle)
                .Build();

            var searchCriteria = new SingleEpisodeSearchCriteria
            {
                Series = xbox360,
                Episodes = new List<Game> { game }
            };

            var reports = new List<ReleaseInfo>
            {
                new ReleaseInfo
                {
                    Title = releaseTitle,
                    DownloadUrl = "https://example.com/nzb/123",
                    Indexer = "NZBgeek"
                }
            };

            Mocker.GetMock<IParsingService>()
                .Setup(c => c.Map(It.IsAny<ParsedGameInfo>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<SearchCriteriaBase>()))
                .Returns<ParsedGameInfo, int, int, string, SearchCriteriaBase>((p, _, _, _, _) => new RemoteGame
                {
                    Series = xbox360,
                    Episodes = p?.EpisodeNumbers != null && p.EpisodeNumbers.Length > 0
                        ? new List<Game> { game }
                        : new List<Game>(),
                    ParsedEpisodeInfo = p
                });

            Mocker.SetConstant<IEnumerable<IDownloadDecisionEngineSpecification>>(new List<IDownloadDecisionEngineSpecification>());

            var decisions = Subject.GetSearchDecision(reports, searchCriteria).ToList();

            decisions.Should().ContainSingle();
            decisions[0].Approved.Should().Be(expectedApproved);
        }
    }
}
