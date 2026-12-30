using System;
using System.IO;
using Controllarr.Core.MediaFiles;
using FluentAssertions;
using NUnit.Framework;

namespace Controllarr.Core.Test.MediaFiles
{
    [TestFixture]
    public class M3uPlaylistHelperFixture
    {
        private string _tempDir;

        [SetUp]
        public void Setup()
        {
            _tempDir = Path.Combine(Path.GetTempPath(), "m3u_helper_" + Guid.NewGuid().ToString("N"));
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
        public void should_generate_m3u_for_same_directory_multi_disc_files()
        {
            File.WriteAllBytes(Path.Combine(_tempDir, "Final Fantasy VII (USA) (Disc 2).chd"), new byte[] { 1 });
            File.WriteAllBytes(Path.Combine(_tempDir, "Final Fantasy VII (USA) (Disc 1).chd"), new byte[] { 1 });
            File.WriteAllBytes(Path.Combine(_tempDir, "Final Fantasy VII (USA) (Disc 3).chd"), new byte[] { 1 });
            File.WriteAllBytes(Path.Combine(_tempDir, "Crash Bandicoot (USA).chd"), new byte[] { 1 });

            var created = M3uPlaylistHelper.EnsureM3uPlaylistsForDirectory(_tempDir);

            var expectedM3u = Path.Combine(_tempDir, "Final Fantasy VII (USA).m3u");
            created.Should().ContainSingle().Which.Should().Be(expectedM3u);

            var lines = File.ReadAllLines(expectedM3u);
            lines.Should().Equal(
                "Final Fantasy VII (USA) (Disc 1).chd",
                "Final Fantasy VII (USA) (Disc 2).chd",
                "Final Fantasy VII (USA) (Disc 3).chd");

            File.Exists(Path.Combine(_tempDir, "Crash Bandicoot (USA).m3u")).Should().BeFalse();
        }

        [Test]
        public void should_generate_m3u_for_sibling_per_disc_folders()
        {
            var d1 = Path.Combine(_tempDir, "Panzer Dragoon Saga (USA) (Disc 1)");
            var d2 = Path.Combine(_tempDir, "Panzer Dragoon Saga (USA) (Disc 2)");
            Directory.CreateDirectory(d1);
            Directory.CreateDirectory(d2);
            File.WriteAllBytes(Path.Combine(d1, "Panzer Dragoon Saga (USA) (Disc 1).chd"), new byte[] { 1 });
            File.WriteAllBytes(Path.Combine(d2, "Panzer Dragoon Saga (USA) (Disc 2).chd"), new byte[] { 1 });

            var created = M3uPlaylistHelper.EnsureM3uPlaylistsForDirectory(_tempDir);

            var expectedM3u = Path.Combine(_tempDir, "Panzer Dragoon Saga (USA).m3u");
            created.Should().ContainSingle().Which.Should().Be(expectedM3u);

            var lines = File.ReadAllLines(expectedM3u);
            lines.Should().Equal(
                "Panzer Dragoon Saga (USA) (Disc 1)/Panzer Dragoon Saga (USA) (Disc 1).chd",
                "Panzer Dragoon Saga (USA) (Disc 2)/Panzer Dragoon Saga (USA) (Disc 2).chd");
        }
    }
}
