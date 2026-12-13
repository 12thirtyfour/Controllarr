using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Disk;
using NzbDrone.Core.HealthCheck;
using NzbDrone.Core.HealthCheck.Checks;
using NzbDrone.Core.Localization;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.Platforms;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.MediaFiles
{
    [TestFixture]
    public class LibraryIntegrityServiceFixture : CoreTest<LibraryIntegrityService>
    {
        private string _tempDir;

        [SetUp]
        public void Setup()
        {
            _tempDir = Path.Combine(Path.GetTempPath(), "lib_integrity_" + Guid.NewGuid().ToString("N"));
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
        public void should_verify_intact_rom_and_flag_bit_rot_and_missing_files()
        {
            var intactPath = Path.Combine(_tempDir, "Intact.nes");
            var intactBytes = Encoding.ASCII.GetBytes("INTACT_NES_ROM_BYTES");
            File.WriteAllBytes(intactPath, intactBytes);
            var intactSha1 = Convert.ToHexString(SHA1.HashData(intactBytes)).ToLowerInvariant();

            var rottedPath = Path.Combine(_tempDir, "Rotted.nes");
            var originalBytes = Encoding.ASCII.GetBytes("ORIGINAL_NES_ROM_BYTES");
            var expectedSha1 = Convert.ToHexString(SHA1.HashData(originalBytes)).ToLowerInvariant();
            File.WriteAllBytes(rottedPath, Encoding.ASCII.GetBytes("CORRUPTED_BITROT_BYTES"));

            var missingPath = Path.Combine(_tempDir, "Missing.nes");

            var platform = new Platform { Id = 1, Title = "Nintendo Entertainment System", Path = _tempDir };

            Mocker.GetMock<IPlatformService>()
                .Setup(s => s.GetAllSeries())
                .Returns(new List<Platform> { platform });

            Mocker.GetMock<IMediaFileService>()
                .Setup(s => s.GetFilesBySeries(1))
                .Returns(new List<RomFile>
                {
                    new RomFile { Id = 1, PlatformId = 1, RelativePath = "Intact.nes", ReleaseHash = intactSha1 },
                    new RomFile { Id = 2, PlatformId = 1, RelativePath = "Rotted.nes", ReleaseHash = expectedSha1 },
                    new RomFile { Id = 3, PlatformId = 1, RelativePath = "Missing.nes", ReleaseHash = expectedSha1 }
                });

            Mocker.GetMock<IDiskProvider>().Setup(d => d.FileExists(intactPath)).Returns(true);
            Mocker.GetMock<IDiskProvider>().Setup(d => d.FileExists(rottedPath)).Returns(true);
            Mocker.GetMock<IDiskProvider>().Setup(d => d.FileExists(missingPath)).Returns(false);

            var report = Subject.VerifyLibrary();

            report.TotalFiles.Should().Be(3);
            report.VerifiedCount.Should().Be(1);
            report.CorruptedCount.Should().Be(1);
            report.MissingCount.Should().Be(1);
            report.Issues.Should().Contain(i => i.FullPath == rottedPath && i.IssueType == LibraryIntegrityIssueType.HashMismatch);
            report.Issues.Should().Contain(i => i.FullPath == missingPath && i.IssueType == LibraryIntegrityIssueType.Missing);

            var healthCheck = new LibraryIntegrityCheck(Subject, new Mock<ILocalizationService>().Object);
            var healthResult = healthCheck.Check();
            healthResult.Type.Should().Be(HealthCheckResult.Warning);
            healthResult.Reason.Should().Be(HealthCheckReason.LibraryIntegrityIssues);
        }
    }
}
