using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Core.MediaFiles.GameImport;
using NzbDrone.Core.MediaFiles.MediaInfo;
using NzbDrone.Core.Platforms;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.MediaFiles.GameImport
{
    [TestFixture]
    public class DetectSampleFixture : CoreTest<DetectSample>
    {
        [TestCase("/downloads/incomplete/thehousedead2/THOD2.mds")]
        [TestCase("/downloads/incomplete/game.gdi")]
        [TestCase("/downloads/incomplete/game.cue")]
        [TestCase("/downloads/incomplete/game.chd")]
        [TestCase("/downloads/incomplete/game.iso")]
        public void should_skip_ffprobe_sample_check_for_disc_and_sheet_files(string path)
        {
            var result = Subject.IsSample(new Platform(), path, false);

            result.Should().Be(DetectSampleResult.NotSample);
            Mocker.GetMock<IVideoFileInfoReader>().Verify(v => v.GetRunTime(It.IsAny<string>()), Times.Never);
        }
    }
}
