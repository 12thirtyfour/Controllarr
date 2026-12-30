using System.Collections.Generic;
using System.Linq;
using Controllarr.Core.Download;
using Controllarr.Core.Download.TrackedDownloads;
using Controllarr.Core.Languages;
using Controllarr.Core.MediaFiles;
using Controllarr.Core.MediaFiles.GameImport;
using Controllarr.Core.MediaFiles.GameImport.Aggregation;
using Controllarr.Core.MediaFiles.Intake;
using Controllarr.Core.Parser.Model;
using Controllarr.Core.Platforms;
using Controllarr.Core.Profiles.Qualities;
using Controllarr.Core.Qualities;
using Controllarr.Core.Test.Framework;
using Controllarr.Test.Common;
using FizzWare.NBuilder;
using FluentAssertions;
using Moq;
using NUnit.Framework;

namespace Controllarr.Core.Test.MediaFiles.EpisodeImport
{
    [TestFixture]
    public class ImportDecisionMakerFixture : CoreTest<ImportDecisionMaker>
    {
        private List<string> _videoFiles;
        private LocalGame _localEpisode;
        private Platform _series;
        private QualityModel _quality;

        private Mock<IImportDecisionEngineSpecification> _pass1;
        private Mock<IImportDecisionEngineSpecification> _pass2;
        private Mock<IImportDecisionEngineSpecification> _pass3;

        private Mock<IImportDecisionEngineSpecification> _fail1;
        private Mock<IImportDecisionEngineSpecification> _fail2;
        private Mock<IImportDecisionEngineSpecification> _fail3;

        [SetUp]
        public void Setup()
        {
            _pass1 = new Mock<IImportDecisionEngineSpecification>();
            _pass2 = new Mock<IImportDecisionEngineSpecification>();
            _pass3 = new Mock<IImportDecisionEngineSpecification>();

            _fail1 = new Mock<IImportDecisionEngineSpecification>();
            _fail2 = new Mock<IImportDecisionEngineSpecification>();
            _fail3 = new Mock<IImportDecisionEngineSpecification>();

            _pass1.Setup(c => c.IsSatisfiedBy(It.IsAny<LocalGame>(), It.IsAny<DownloadClientItem>())).Returns(ImportSpecDecision.Accept());
            _pass2.Setup(c => c.IsSatisfiedBy(It.IsAny<LocalGame>(), It.IsAny<DownloadClientItem>())).Returns(ImportSpecDecision.Accept());
            _pass3.Setup(c => c.IsSatisfiedBy(It.IsAny<LocalGame>(), It.IsAny<DownloadClientItem>())).Returns(ImportSpecDecision.Accept());

            _fail1.Setup(c => c.IsSatisfiedBy(It.IsAny<LocalGame>(), It.IsAny<DownloadClientItem>())).Returns(ImportSpecDecision.Reject(ImportRejectionReason.Unknown, "_fail1"));
            _fail2.Setup(c => c.IsSatisfiedBy(It.IsAny<LocalGame>(), It.IsAny<DownloadClientItem>())).Returns(ImportSpecDecision.Reject(ImportRejectionReason.Unknown, "_fail2"));
            _fail3.Setup(c => c.IsSatisfiedBy(It.IsAny<LocalGame>(), It.IsAny<DownloadClientItem>())).Returns(ImportSpecDecision.Reject(ImportRejectionReason.Unknown, "_fail3"));

            _series = Builder<Platform>.CreateNew()
                                     .With(e => e.Path = @"C:\Test\Series".AsOsAgnostic())
                                     .With(e => e.QualityProfile = new QualityProfile { Items = Qualities.QualityFixture.GetDefaultQualities() })
                                     .Build();

            _quality = new QualityModel(Quality.TranslationPatch);

            _localEpisode = new LocalGame
            {
                Series = _series,
                Quality = _quality,
                Languages = new List<Language> { Language.Spanish },
                Episodes = new List<Game> { new Game() },
                Path = @"C:\Test\Unsorted\The.Office.S03E115.DVDRip.Spanish.XviD-OSiTV.avi"
            };

            GivenVideoFiles(new List<string> { @"C:\Test\Unsorted\The.Office.S03E115.DVDRip.Spanish.XviD-OSiTV.avi".AsOsAgnostic() });
        }

        private void GivenSpecifications(params Mock<IImportDecisionEngineSpecification>[] mocks)
        {
            Mocker.SetConstant(mocks.Select(c => c.Object));
        }

        private void GivenVideoFiles(IEnumerable<string> videoFiles)
        {
            _videoFiles = videoFiles.ToList();

            Mocker.GetMock<IMediaFileService>()
                  .Setup(c => c.FilterExistingFiles(_videoFiles, It.IsAny<Platform>()))
                  .Returns(_videoFiles);
        }

        private void GivenAugmentationSuccess()
        {
            Mocker.GetMock<IAggregationService>()
                  .Setup(s => s.Augment(It.IsAny<LocalGame>(), It.IsAny<DownloadClientItem>()))
                  .Callback<LocalGame, DownloadClientItem>((localEpisode, downloadClientItem) =>
                  {
                      localEpisode.Episodes = _localEpisode.Episodes;
                  });
        }

        [Test]
        public void should_call_all_specifications()
        {
            var downloadClientItem = Builder<DownloadClientItem>.CreateNew().Build();
            GivenAugmentationSuccess();
            GivenSpecifications(_pass1, _pass2, _pass3, _fail1, _fail2, _fail3);

            Subject.GetImportDecisions(_videoFiles, _series, downloadClientItem, null, null, false, true);

            _fail1.Verify(c => c.IsSatisfiedBy(It.IsAny<LocalGame>(), downloadClientItem), Times.Once());
            _fail2.Verify(c => c.IsSatisfiedBy(It.IsAny<LocalGame>(), downloadClientItem), Times.Once());
            _fail3.Verify(c => c.IsSatisfiedBy(It.IsAny<LocalGame>(), downloadClientItem), Times.Once());
            _pass1.Verify(c => c.IsSatisfiedBy(It.IsAny<LocalGame>(), downloadClientItem), Times.Once());
            _pass2.Verify(c => c.IsSatisfiedBy(It.IsAny<LocalGame>(), downloadClientItem), Times.Once());
            _pass3.Verify(c => c.IsSatisfiedBy(It.IsAny<LocalGame>(), downloadClientItem), Times.Once());
        }

        [Test]
        public void should_return_rejected_if_single_specs_fail()
        {
            GivenSpecifications(_fail1);

            var result = Subject.GetImportDecisions(_videoFiles, _series);

            result.Single().Approved.Should().BeFalse();
        }

        [Test]
        public void should_return_rejected_if_one_of_specs_fail()
        {
            GivenSpecifications(_pass1, _fail1, _pass2, _pass3);

            var result = Subject.GetImportDecisions(_videoFiles, _series);

            result.Single().Approved.Should().BeFalse();
        }

        [Test]
        public void should_return_approved_if_all_specs_pass()
        {
            GivenAugmentationSuccess();
            GivenSpecifications(_pass1, _pass2, _pass3);

            var result = Subject.GetImportDecisions(_videoFiles, _series);

            result.Single().Approved.Should().BeTrue();
        }

        [Test]
        public void should_have_same_number_of_rejections_as_specs_that_failed()
        {
            GivenAugmentationSuccess();
            GivenSpecifications(_pass1, _pass2, _pass3, _fail1, _fail2, _fail3);

            var result = Subject.GetImportDecisions(_videoFiles, _series);
            result.Single().Rejections.Should().HaveCount(3);
        }

        [Test]
        public void should_not_blowup_the_process_due_to_failed_parse()
        {
            GivenSpecifications(_pass1);

            Mocker.GetMock<IAggregationService>()
                  .Setup(c => c.Augment(It.IsAny<LocalGame>(), It.IsAny<DownloadClientItem>()))
                  .Throws<TestException>();

            _videoFiles = new List<string>
                {
                    "The.Office.S03E115.DVDRip.XviD-OSiTV",
                    "The.Office.S03E115.DVDRip.XviD-OSiTV",
                    "The.Office.S03E115.DVDRip.XviD-OSiTV"
                };

            GivenVideoFiles(_videoFiles);

            Subject.GetImportDecisions(_videoFiles, _series);

            Mocker.GetMock<IAggregationService>()
                  .Verify(c => c.Augment(It.IsAny<LocalGame>(), It.IsAny<DownloadClientItem>()), Times.Exactly(_videoFiles.Count));

            ExceptionVerification.ExpectedErrors(3);
        }

        public void should_not_throw_if_episodes_are_not_found()
        {
            GivenSpecifications(_pass1);

            _videoFiles = new List<string>
                {
                    "The.Office.S03E115.DVDRip.XviD-OSiTV",
                    "The.Office.S03E115.DVDRip.XviD-OSiTV",
                    "The.Office.S03E115.DVDRip.XviD-OSiTV"
                };

            GivenVideoFiles(_videoFiles);

            var decisions = Subject.GetImportDecisions(_videoFiles, _series);

            Mocker.GetMock<IAggregationService>()
                  .Verify(c => c.Augment(It.IsAny<LocalGame>(), It.IsAny<DownloadClientItem>()), Times.Exactly(_videoFiles.Count));

            decisions.Should().HaveCount(3);
            decisions.First().Rejections.Should().NotBeEmpty();
        }

        [Test]
        public void should_return_a_decision_when_exception_is_caught()
        {
            Mocker.GetMock<IAggregationService>()
                  .Setup(c => c.Augment(It.IsAny<LocalGame>(), It.IsAny<DownloadClientItem>()))
                  .Throws<TestException>();

            _videoFiles = new List<string>
                {
                    "The.Office.S03E115.DVDRip.XviD-OSiTV"
                };

            GivenVideoFiles(_videoFiles);

            Subject.GetImportDecisions(_videoFiles, _series).Should().HaveCount(1);

            ExceptionVerification.ExpectedErrors(1);
        }

        [Test]
        public void should_not_fallback_to_tracked_download_episodes_when_multiple_rom_files_exist()
        {
            GivenSpecifications(_pass1);

            var grabbedEpisode = new Game { Id = 42, Title = "Grabbed Game", Monitored = true };
            var downloadClientItem = new Controllarr.Core.Download.DownloadClientItem { DownloadId = "dl-1" };

            Mocker.GetMock<Controllarr.Core.Download.TrackedDownloads.ITrackedDownloadService>()
                  .Setup(s => s.Find("dl-1"))
                  .Returns(new Controllarr.Core.Download.TrackedDownloads.TrackedDownload
                  {
                      RemoteEpisode = new Controllarr.Core.Parser.Model.RemoteGame
                      {
                          Series = _series,
                          Episodes = new List<Game> { grabbedEpisode },
                          ParsedEpisodeInfo = new Controllarr.Core.Parser.Model.ParsedGameInfo { SeriesTitle = _series.Title }
                      }
                  });

            _videoFiles = new List<string>
                {
                    @"C:\downloads\collection\Game1.sfc",
                    @"C:\downloads\collection\Game2.sfc"
                };

            GivenVideoFiles(_videoFiles);

            var decisions = Subject.GetImportDecisions(_videoFiles, _series, downloadClientItem, null, null, false);

            decisions.Should().HaveCount(2);
            decisions.Should().OnlyContain(d => d.Rejections.Any(r => r.Reason == Controllarr.Core.MediaFiles.GameImport.ImportRejectionReason.InvalidRegionOrGame));
        }

        [Test]
        public void should_narrow_multi_region_matches_to_explicit_filename_region()
        {
            GivenSpecifications(_pass1);

            var eurGame = new Game { Id = 10, RegionNumber = 2, GameNumber = 1, Title = "Arcade Pool", Monitored = true };
            var otherGame = new Game { Id = 11, RegionNumber = 4, GameNumber = 1, Title = "Arcade Pool", Monitored = true };

            Mocker.GetMock<IAggregationService>()
                  .Setup(c => c.Augment(It.IsAny<LocalGame>(), It.IsAny<DownloadClientItem>()))
                  .Callback<LocalGame, DownloadClientItem>((le, _) => le.Episodes = new List<Game> { otherGame, eurGame })
                  .Returns<LocalGame, DownloadClientItem>((le, _) => le);

            _videoFiles = new List<string>
                {
                    @"C:\downloads\Arcade Pool (Europe).chd"
                };

            GivenVideoFiles(_videoFiles);

            var decisions = Subject.GetImportDecisions(_videoFiles, _series);

            decisions.Should().ContainSingle();
            decisions[0].Approved.Should().BeTrue();
            decisions[0].LocalEpisode.SeasonNumber.Should().Be(2);
            decisions[0].LocalEpisode.Episodes.Should().ContainSingle().Which.Id.Should().Be(10);
        }

        [Test]
        public void should_narrow_multi_region_matches_to_monitored_preferred_region_when_filename_has_no_region()
        {
            GivenSpecifications(_pass1);

            var eurGame = new Game { Id = 20, RegionNumber = 2, GameNumber = 1, Title = "Arcade Pool", Monitored = true };
            var otherGame = new Game { Id = 21, RegionNumber = 4, GameNumber = 1, Title = "Arcade Pool", Monitored = false };

            Mocker.GetMock<IAggregationService>()
                  .Setup(c => c.Augment(It.IsAny<LocalGame>(), It.IsAny<DownloadClientItem>()))
                  .Callback<LocalGame, DownloadClientItem>((le, _) => le.Episodes = new List<Game> { otherGame, eurGame })
                  .Returns<LocalGame, DownloadClientItem>((le, _) => le);

            _videoFiles = new List<string>
                {
                    @"C:\downloads\Arcade Pool (1994)(Team 17)[!][CDD4978].cue"
                };

            GivenVideoFiles(_videoFiles);

            var decisions = Subject.GetImportDecisions(_videoFiles, _series);

            decisions.Should().ContainSingle();
            decisions[0].Approved.Should().BeTrue();
            decisions[0].LocalEpisode.SeasonNumber.Should().Be(2);
            decisions[0].LocalEpisode.Episodes.Should().ContainSingle().Which.Id.Should().Be(20);
        }

        [Test]
        public void should_pass_single_shared_batch_context_and_resolve_tracked_download_once_for_multi_file_batch()
        {
            GivenSpecifications(_pass1);
            GivenAugmentationSuccess();

            var files = new List<string>
            {
                @"C:\downloads\Game1 (USA).a26".AsOsAgnostic(),
                @"C:\downloads\Game2 (USA).a26".AsOsAgnostic(),
                @"C:\downloads\Game3 (USA).a26".AsOsAgnostic()
            };
            GivenVideoFiles(files);

            var downloadItem = new DownloadClientItem { DownloadId = "pack-1", Title = "Atari 2600 Pack" };
            var capturedContexts = new List<RomIntakeContext>();
            Mocker.GetMock<IRomIntakePipeline>()
                  .Setup(p => p.EnrichLocalGame(It.IsAny<LocalGame>(), It.IsAny<RomIntakeContext>()))
                  .Callback<LocalGame, RomIntakeContext>((_, ctx) => capturedContexts.Add(ctx));

            Subject.GetImportDecisions(files, _series, downloadItem, null, null, false);

            capturedContexts.Should().HaveCount(3);
            capturedContexts[0].Should().NotBeNull();
            ReferenceEquals(capturedContexts[0], capturedContexts[1]).Should().BeTrue();
            ReferenceEquals(capturedContexts[1], capturedContexts[2]).Should().BeTrue();

            Mocker.GetMock<ITrackedDownloadService>().Verify(s => s.Find("pack-1"), Times.Once());
        }
    }
}
