using Controllarr.Core.Download;
using Controllarr.Core.Download.History;
using Controllarr.Core.MediaFiles.GameImport.Aggregation.Aggregators.Augmenters.Quality;
using Controllarr.Core.Parser.Model;
using Controllarr.Core.Qualities;
using Controllarr.Core.Test.Framework;
using FizzWare.NBuilder;
using FluentAssertions;
using Moq;
using NUnit.Framework;

namespace Controllarr.Core.Test.MediaFiles.EpisodeImport.Aggregation.Aggregators.Augmenters.Quality
{
    [TestFixture]
    public class AugmentQualityFromReleaseNameFixture : CoreTest<AugmentQualityFromReleaseName>
    {
        private LocalGame _localEpisode;
        private DownloadClientItem _downloadClientItem;

        [SetUp]
        public void Setup()
        {
            _localEpisode = Builder<LocalGame>.CreateNew()
                                                 .Build();

            _downloadClientItem = Builder<DownloadClientItem>.CreateNew()
                                                             .Build();
        }

        [Test]
        public void should_return_null_if_download_client_item_is_null()
        {
            Subject.AugmentQuality(_localEpisode, null).Should().BeNull();
        }

        [Test]
        public void should_return_null_if_no_grabbed_history()
        {
            Mocker.GetMock<IDownloadHistoryService>()
                  .Setup(s => s.GetLatestGrab(It.IsAny<string>()))
                  .Returns((DownloadHistory)null);

            Subject.AugmentQuality(_localEpisode, _downloadClientItem).Should().BeNull();
        }

        [TestCase("Super Mario World (USA) [!].sfc", "VerifiedGoodDump")]
        [TestCase("Castlevania (USA) (Rev 1).nes", "Unknown")]
        [TestCase("Bad Game [b].nes", "UnverifiedRaw")]
        public void should_return_augmented_quality_for_game_rom(string title, string expectedQualityName)
        {
            Mocker.GetMock<IDownloadHistoryService>()
                  .Setup(s => s.GetLatestGrab(It.IsAny<string>()))
                  .Returns(Builder<DownloadHistory>.CreateNew()
                                                   .With(h => h.SourceTitle = title)
                                                   .Build());

            var result = Subject.AugmentQuality(_localEpisode, _downloadClientItem);

            result.Should().NotBeNull();
            result.Quality.Name.Should().Be(expectedQualityName);
        }
    }
}
