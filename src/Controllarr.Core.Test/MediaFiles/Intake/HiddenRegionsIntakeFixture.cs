using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using Controllarr.Common.Disk;
using Controllarr.Core.Configuration;
using Controllarr.Core.Dat;
using Controllarr.Core.MediaFiles.GameImport;
using Controllarr.Core.MediaFiles.Intake;
using Controllarr.Core.MetadataSource.Game;
using Controllarr.Core.Platforms;
using Controllarr.Core.Test.Framework;
using FluentAssertions;
using Moq;
using NUnit.Framework;

namespace Controllarr.Core.Test.MediaFiles.Intake
{
    [TestFixture]
    public class HiddenRegionsIntakeFixture : CoreTest<RomIntakePipeline>
    {
        private string _tempDir;

        [SetUp]
        public void Setup()
        {
            _tempDir = Path.Combine(Path.GetTempPath(), "hidden_region_intake_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempDir);

            Mocker.GetMock<IDiskProvider>().Setup(d => d.FolderExists(It.IsAny<string>())).Returns<string>(Directory.Exists);
            Mocker.GetMock<IDiskProvider>().Setup(d => d.FileExists(It.IsAny<string>())).Returns<string>(File.Exists);
            Mocker.GetMock<IDiskProvider>().Setup(d => d.GetFileSize(It.IsAny<string>())).Returns<string>(p => File.Exists(p) ? new FileInfo(p).Length : 0);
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
        public void identify_file_should_mark_hidden_region_match_as_hidden_region()
        {
            Mocker.GetMock<IConfigService>().Setup(c => c.HiddenRegions).Returns("3");

            var romBytes = new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 };
            var sha1 = Convert.ToHexString(SHA1.HashData(romBytes)).ToLowerInvariant();
            var romPath = Path.Combine(_tempDir, "Mother 2 (Japan).sfc");
            File.WriteAllBytes(romPath, romBytes);

            var snesPlatform = new Platform
            {
                Id = 7,
                CatalogId = 1005,
                Title = "Super Nintendo Entertainment System",
                TitleSlug = "snes",
                Path = Path.Combine(_tempDir, "Library", "SNES")
            };

            Mocker.GetMock<IPlatformService>().Setup(s => s.GetAllSeries()).Returns(new List<Platform> { snesPlatform });
            Mocker.GetMock<IDatCacheService>()
                .Setup(d => d.FindPlatformByHash(It.IsAny<string>(), sha1, It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
                .Returns(new DatEntryWithPlatform
                {
                    PlatformSlug = "snes",
                    DatEntry = new DatEntry
                    {
                        GameName = "Mother 2 (Japan)",
                        RomName = "Mother 2 (Japan).sfc",
                        Region = "Japan",
                        Sha1 = sha1
                    }
                });

            var candidate = Subject.IdentifyFile(romPath);

            candidate.Status.Should().Be(RomIntakeStatus.HiddenRegion);
            candidate.RegionNumber.Should().Be(GameCatalogProxy.RegionJapan);
            candidate.RegionFolder.Should().Be("JPN");
        }

        [Test]
        public void commit_library_candidate_should_skip_hidden_region_and_hidden_bios()
        {
            Mocker.GetMock<IConfigService>().Setup(c => c.HiddenRegions).Returns("-1,6");

            var targetPlatform = new Platform
            {
                Id = 7,
                Title = "SNES",
                TitleSlug = "snes",
                Path = Path.Combine(_tempDir, "Library", "SNES")
            };

            var hackCandidate = new RomIntakeCandidate
            {
                FilePath = Path.Combine(_tempDir, "hack.sfc"),
                FileName = "hack.sfc",
                Status = RomIntakeStatus.Verified,
                RegionNumber = GameCatalogProxy.RegionRomHacks
            };

            var biosCandidate = new RomIntakeCandidate
            {
                FilePath = Path.Combine(_tempDir, "scph5501.bin"),
                FileName = "scph5501.bin",
                Status = RomIntakeStatus.Bios
            };

            var hackResult = Subject.CommitLibraryCandidate(hackCandidate, targetPlatform, RomIntakeCommitMode.Move);
            var biosResult = Subject.CommitLibraryCandidate(biosCandidate, targetPlatform, RomIntakeCommitMode.Move);

            hackResult.SkippedHiddenRegion.Should().BeTrue();
            hackResult.Imported.Should().BeFalse();
            biosResult.SkippedHiddenRegion.Should().BeTrue();
            biosResult.Imported.Should().BeFalse();

            Mocker.GetMock<IImportApprovedGames>().Verify(
                i => i.Import(It.IsAny<List<ImportDecision>>(), It.IsAny<bool>(), It.IsAny<Controllarr.Core.Download.DownloadClientItem>(), It.IsAny<ImportMode>()),
                Times.Never);
        }
    }
}
