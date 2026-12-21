using System.Collections.Generic;
using System.IO;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Disk;
using NzbDrone.Core.MediaFiles.GameImport;
using NzbDrone.Core.MediaFiles.Intake;
using NzbDrone.Core.Platforms;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.MediaFiles.GameImport
{
    [TestFixture]
    public class ImportDecisionMakerMissingFileFixture : CoreTest<ImportDecisionMaker>
    {
        [Test]
        public void should_reject_missing_file_without_throwing_file_not_found()
        {
            var missingPath = @"C:\does_not_exist\smwcrowntale_extract\missing_patch.bps";

            Mocker.GetMock<IDiskProvider>()
                .Setup(d => d.GetFileSize(missingPath))
                .Throws(new FileNotFoundException($"File doesn't exist: {missingPath}"));
            Mocker.GetMock<IRomIntakePipeline>();

            var series = new Platform { Id = 1, Title = "SNES", TitleSlug = "snes", Path = @"C:\roms\SNES" };

            var decisions = Subject.GetImportDecisions(new List<string> { missingPath }, series, false);

            decisions.Should().ContainSingle();
            decisions[0].Approved.Should().BeFalse();
            decisions[0].Rejections.Should().Contain(r => r.Reason == ImportRejectionReason.InvalidFilePath);
        }
    }
}
