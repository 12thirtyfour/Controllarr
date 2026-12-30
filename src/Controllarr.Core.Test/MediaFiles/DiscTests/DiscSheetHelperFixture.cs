using System;
using System.IO;
using System.Linq;
using System.Text;
using Controllarr.Core.MediaFiles.Disc;
using FluentAssertions;
using NUnit.Framework;

namespace Controllarr.Core.Test.MediaFiles.DiscTests
{
    [TestFixture]
    public class DiscSheetHelperFixture
    {
        private string _tempDir;

        [SetUp]
        public void Setup()
        {
            _tempDir = Path.Combine(Path.GetTempPath(), "dsh_" + Guid.NewGuid().ToString("N"));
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
        public void should_resolve_mds_and_mdf_tracks_and_effective_size()
        {
            var mdsPath = Path.Combine(_tempDir, "Game (USA).mds");
            var mdfPath = Path.Combine(_tempDir, "Game (USA).mdf");
            File.WriteAllBytes(mdsPath, new byte[256]);
            File.WriteAllBytes(mdfPath, new byte[4096]);

            var tracks = DiscSheetHelper.ResolveTrackFiles(mdsPath);
            tracks.Should().ContainSingle().Which.Should().Be(Path.GetFullPath(mdfPath));
            DiscSheetHelper.GetEffectiveFileSize(mdsPath).Should().Be(256 + 4096);
        }

        [Test]
        public void should_find_companion_tracks_for_cue_bin_and_prefer_cue_over_secondary_ccd()
        {
            var cuePath = Path.Combine(_tempDir, "Apprentice (USA).cue");
            var ccdPath = Path.Combine(_tempDir, "Apprentice (USA).ccd");
            var imgPath = Path.Combine(_tempDir, "Apprentice (USA).img");
            var subPath = Path.Combine(_tempDir, "Apprentice (USA).sub");

            File.WriteAllText(cuePath, "FILE \"Apprentice (USA).img\" BINARY\r\n  TRACK 01 MODE1/2352\r\n");
            File.WriteAllText(ccdPath, "[CloneCD]\r\n");
            File.WriteAllBytes(imgPath, new byte[2048]);
            File.WriteAllBytes(subPath, new byte[512]);

            var companions = DiscSheetHelper.FindCompanionTrackFiles(new[] { cuePath, ccdPath, imgPath, subPath });

            companions.Should().Contain(Path.GetFullPath(imgPath));
            companions.Should().Contain(Path.GetFullPath(subPath));
            companions.Should().Contain(ccdPath);
            companions.Should().NotContain(cuePath);
        }

        [Test]
        public void should_ignore_binary_file_misnamed_as_cue_when_parsing_track_references()
        {
            var misnamedCue = Path.Combine(_tempDir, "MisnamedTrack (USA).cue");
            var headerBytes = new byte[] { 0x00, 0xFF, 0x00, 0x01 };
            var fakeCueText = Encoding.ASCII.GetBytes("\r\nFILE \"fake.bin\" BINARY\r\n  TRACK 01 MODE1/2352\r\n");
            File.WriteAllBytes(misnamedCue, headerBytes.Concat(fakeCueText).ToArray());
            File.WriteAllBytes(Path.Combine(_tempDir, "fake.bin"), new byte[1024]);

            DiscSheetHelper.ParseTrackReferences(misnamedCue).Should().BeEmpty();
            DiscSheetHelper.ResolveTrackFilesPrioritizingData(misnamedCue).Should().BeEmpty();
        }

        [Test]
        public void should_find_and_resolve_msu1_and_md_plus_companion_sidecars()
        {
            var msuDir = Path.Combine(_tempDir, "Mega Man IV (MSU-1)");
            Directory.CreateDirectory(msuDir);
            var sfcPath = Path.Combine(msuDir, "mmiv_msu1.sfc");
            var msuPath = Path.Combine(msuDir, "mmiv_msu1.msu");
            var pcmPath = Path.Combine(msuDir, "mmiv_msu1-1.pcm");
            var bmlPath = Path.Combine(msuDir, "manifest.bml");
            File.WriteAllBytes(sfcPath, new byte[2048]);
            File.WriteAllBytes(msuPath, new byte[1024]);
            File.WriteAllBytes(pcmPath, new byte[4096]);
            File.WriteAllText(bmlPath, "board\n");

            var msuCompanions = DiscSheetHelper.FindCompanionTrackFiles(new[] { sfcPath, msuPath, pcmPath, bmlPath });
            msuCompanions.Should().Contain(msuPath).And.Contain(pcmPath).And.Contain(bmlPath).And.NotContain(sfcPath);
            DiscSheetHelper.ResolveRomCompanionFiles(sfcPath)
                .Should().Contain(Path.GetFullPath(msuPath))
                .And.Contain(Path.GetFullPath(pcmPath))
                .And.Contain(Path.GetFullPath(bmlPath));

            var mdDir = Path.Combine(_tempDir, "Golden Axe Symphony MD+");
            Directory.CreateDirectory(mdDir);
            var mdPath = Path.Combine(mdDir, "Golden Axe MD+.md");
            var cuePath = Path.Combine(mdDir, "Golden Axe MD+.cue");
            var wavPath = Path.Combine(mdDir, "01Wilderness.wav");
            File.WriteAllBytes(mdPath, new byte[2048]);
            File.WriteAllText(cuePath, "FILE \"01Wilderness.wav\" WAVE\r\n  TRACK 01 AUDIO\r\n    INDEX 01 00:00:00\r\n");
            File.WriteAllBytes(wavPath, new byte[4096]);

            DiscSheetHelper.IsAudioOnlyCueSheet(cuePath).Should().BeTrue();
            var mdCompanions = DiscSheetHelper.FindCompanionTrackFiles(new[] { mdPath, cuePath, wavPath });
            mdCompanions.Should().Contain(cuePath).And.Contain(Path.GetFullPath(wavPath)).And.NotContain(mdPath);
            DiscSheetHelper.ResolveRomCompanionFiles(mdPath)
                .Should().Contain(Path.GetFullPath(cuePath))
                .And.Contain(Path.GetFullPath(wavPath));
        }
    }
}
