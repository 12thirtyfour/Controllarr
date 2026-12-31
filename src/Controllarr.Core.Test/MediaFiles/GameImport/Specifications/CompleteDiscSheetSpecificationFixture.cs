using System;
using System.IO;
using Controllarr.Core.MediaFiles.GameImport;
using Controllarr.Core.MediaFiles.GameImport.Specifications;
using Controllarr.Core.Parser.Model;
using Controllarr.Core.Test.Framework;
using FluentAssertions;
using NUnit.Framework;

namespace Controllarr.Core.Test.MediaFiles.GameImport.Specifications
{
    [TestFixture]
    public class CompleteDiscSheetSpecificationFixture : CoreTest<CompleteDiscSheetSpecification>
    {
        private string _tempDir;

        [SetUp]
        public void SetUp()
        {
            _tempDir = Path.Combine(Path.GetTempPath(), "cdss_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempDir);
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_tempDir))
            {
                Directory.Delete(_tempDir, true);
            }
        }

        [Test]
        public void should_reject_incomplete_gdi_with_missing_tracks()
        {
            var gdiPath = Path.Combine(_tempDir, "Hydro Thunder.gdi");
            File.WriteAllText(gdiPath, "1\n1 0 4 2352 \"Hydro Thunder (Track 01).bin\" 0\n");

            var decision = Subject.IsSatisfiedBy(new LocalGame { Path = gdiPath }, null);

            decision.Accepted.Should().BeFalse();
            decision.Reason.Should().Be(ImportRejectionReason.IncompleteDiscSheet);
            decision.Message.Should().Contain("missing 1 referenced track file(s)");
        }

        [Test]
        public void should_accept_repairable_cue_and_complete_gdi()
        {
            var cuePath = Path.Combine(_tempDir, "Sonic CD.cue");
            var binPath = Path.Combine(_tempDir, "Sonic CD.bin");
            File.WriteAllText(cuePath, "FILE \"OldSubDir/Sonic CD.bin\" BINARY\n  TRACK 01 MODE1/2352\n    INDEX 01 00:00:00\n");
            File.WriteAllBytes(binPath, new byte[1024]);

            var cueDecision = Subject.IsSatisfiedBy(new LocalGame { Path = cuePath }, null);
            cueDecision.Accepted.Should().BeTrue();
            File.ReadAllText(cuePath).Should().NotContain("OldSubDir/");

            var gdiPath = Path.Combine(_tempDir, "Shenmue.gdi");
            var track1 = Path.Combine(_tempDir, "track01.bin");
            File.WriteAllText(gdiPath, "1\n1 0 4 2352 \"track01.bin\" 0\n");
            File.WriteAllBytes(track1, new byte[1024]);

            var gdiDecision = Subject.IsSatisfiedBy(new LocalGame { Path = gdiPath }, null);
            gdiDecision.Accepted.Should().BeTrue();
        }
    }
}
