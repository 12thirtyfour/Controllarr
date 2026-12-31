using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using Controllarr.Common.Disk;
using Controllarr.Common.Processes;
using Controllarr.Core.Dat;
using Controllarr.Core.HealthCheck;
using Controllarr.Core.HealthCheck.Checks;
using Controllarr.Core.Localization;
using Controllarr.Core.MediaFiles;
using Controllarr.Core.MediaFiles.Intake;
using Controllarr.Core.MediaFiles.LibraryImport;
using Controllarr.Core.Platforms;
using Controllarr.Core.Test.Framework;
using FluentAssertions;
using Moq;
using NUnit.Framework;

namespace Controllarr.Core.Test.MediaFiles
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
            Mocker.SetConstant<IRomIntakePipeline>(Mocker.Resolve<RomIntakePipeline>());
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

        [Test]
        public void should_detect_and_repair_swap_chain_mislinked_roms_by_dat_hash()
        {
            var usDir = Path.Combine(_tempDir, "US");
            Directory.CreateDirectory(usDir);

            var gaiaresPath = Path.Combine(usDir, "Gaiares.zip");
            var goldenAxePath = Path.Combine(usDir, "Golden Axe.zip");

            var goldenAxeBytes = Encoding.ASCII.GetBytes("TRUE_GOLDEN_AXE_ROM");
            var gaiaresBytes = Encoding.ASCII.GetBytes("TRUE_GAIARES_ROM");

            WriteSingleEntryZip(gaiaresPath, "Golden Axe (USA).md", goldenAxeBytes);
            WriteSingleEntryZip(goldenAxePath, "Gaiares (USA).md", gaiaresBytes);

            var goldenAxeSha1 = Convert.ToHexString(SHA1.HashData(goldenAxeBytes)).ToLowerInvariant();
            var gaiaresSha1 = Convert.ToHexString(SHA1.HashData(gaiaresBytes)).ToLowerInvariant();

            var platform = new Platform { Id = 1, Title = "Sega Genesis", TitleSlug = "genesis", Path = _tempDir };

            var gaiaresGame = new Game { Id = 10, PlatformId = 1, RegionNumber = 1, Title = "Gaiares", RomFileId = 1 };
            var goldenAxeGame = new Game { Id = 20, PlatformId = 1, RegionNumber = 1, Title = "Golden Axe", RomFileId = 2 };

            var romFile1 = new RomFile { Id = 1, PlatformId = 1, RelativePath = Path.Combine("US", "Gaiares.zip"), ReleaseHash = goldenAxeSha1 };
            var romFile2 = new RomFile { Id = 2, PlatformId = 1, RelativePath = Path.Combine("US", "Golden Axe.zip"), ReleaseHash = gaiaresSha1 };

            Mocker.GetMock<IPlatformService>()
                .Setup(s => s.GetSeries(1))
                .Returns(platform);

            Mocker.GetMock<IMediaFileService>()
                .Setup(s => s.GetFilesBySeries(1))
                .Returns(new List<RomFile> { romFile1, romFile2 });

            Mocker.GetMock<IGameService>()
                .Setup(s => s.GetEpisodeBySeries(1))
                .Returns(new List<Game> { gaiaresGame, goldenAxeGame });

            Mocker.GetMock<IDiskProvider>().Setup(d => d.FileExists(gaiaresPath)).Returns(true);
            Mocker.GetMock<IDiskProvider>().Setup(d => d.FileExists(goldenAxePath)).Returns(true);

            Mocker.GetMock<IFileHashCacheService>()
                .Setup(c => c.TryGet(It.IsAny<string>(), It.IsAny<long>(), It.IsAny<long>(), false, out It.Ref<Dictionary<string, string>>.IsAny))
                .Returns(false);

            Mocker.GetMock<IDatCacheService>()
                .Setup(d => d.FindBestMatch(It.IsAny<string>(), It.IsAny<string>(), goldenAxeSha1, It.IsAny<string>(), "genesis", "Sega Genesis"))
                .Returns(new DatEntry { GameName = "Golden Axe (USA)", RomName = "Golden Axe (USA).md", Sha1 = goldenAxeSha1 });

            Mocker.GetMock<IDatCacheService>()
                .Setup(d => d.FindBestMatch(It.IsAny<string>(), It.IsAny<string>(), gaiaresSha1, It.IsAny<string>(), "genesis", "Sega Genesis"))
                .Returns(new DatEntry { GameName = "Gaiares (USA)", RomName = "Gaiares (USA).md", Sha1 = gaiaresSha1 });

            Mocker.GetMock<IMoveRomFiles>()
                .Setup(m => m.MoveEpisodeFile(It.IsAny<RomFile>(), platform))
                .Returns<RomFile, Platform>((rf, _) => rf);

            var report = Subject.VerifyLibrary(1);

            report.CorruptedCount.Should().Be(0);
            report.RepairedCount.Should().Be(2);
            report.Issues.Should().HaveCount(2);
            report.Issues.Should().OnlyContain(i => i.IssueType == LibraryIntegrityIssueType.MislinkedRepaired);

            goldenAxeGame.RomFileId.Should().Be(1);
            gaiaresGame.RomFileId.Should().Be(2);

            Mocker.GetMock<IGameService>().Verify(s => s.UpdateMany(It.Is<List<Game>>(l => l.Count == 2)), Times.Once());
            Mocker.GetMock<IMoveRomFiles>().Verify(m => m.MoveEpisodeFile(romFile1, platform), Times.Once());
            Mocker.GetMock<IMoveRomFiles>().Verify(m => m.MoveEpisodeFile(romFile2, platform), Times.Once());
        }

        [Test]
        public void should_detach_mislinked_rom_when_true_target_game_already_has_valid_file()
        {
            var usDir = Path.Combine(_tempDir, "US");
            Directory.CreateDirectory(usDir);

            var duplicatePath = Path.Combine(usDir, "WrongGame.zip");
            var validPath = Path.Combine(usDir, "Golden Axe.zip");

            var goldenAxeBytes = Encoding.ASCII.GetBytes("TRUE_GOLDEN_AXE_ROM");
            WriteSingleEntryZip(duplicatePath, "Golden Axe (USA).md", goldenAxeBytes);
            WriteSingleEntryZip(validPath, "Golden Axe (USA).md", goldenAxeBytes);

            var goldenAxeSha1 = Convert.ToHexString(SHA1.HashData(goldenAxeBytes)).ToLowerInvariant();

            var platform = new Platform { Id = 1, Title = "Sega Genesis", TitleSlug = "genesis", Path = _tempDir };

            var wrongGame = new Game { Id = 10, PlatformId = 1, RegionNumber = 1, Title = "Wrong Game", RomFileId = 1 };
            var goldenAxeGame = new Game { Id = 20, PlatformId = 1, RegionNumber = 1, Title = "Golden Axe", RomFileId = 2 };

            var romFile1 = new RomFile { Id = 1, PlatformId = 1, RelativePath = Path.Combine("US", "WrongGame.zip"), ReleaseHash = goldenAxeSha1 };
            var romFile2 = new RomFile { Id = 2, PlatformId = 1, RelativePath = Path.Combine("US", "Golden Axe.zip"), ReleaseHash = goldenAxeSha1 };

            Mocker.GetMock<IPlatformService>()
                .Setup(s => s.GetSeries(1))
                .Returns(platform);

            Mocker.GetMock<IMediaFileService>()
                .Setup(s => s.GetFilesBySeries(1))
                .Returns(new List<RomFile> { romFile1, romFile2 });

            Mocker.GetMock<IGameService>()
                .Setup(s => s.GetEpisodeBySeries(1))
                .Returns(new List<Game> { wrongGame, goldenAxeGame });

            Mocker.GetMock<IDiskProvider>().Setup(d => d.FileExists(duplicatePath)).Returns(true);
            Mocker.GetMock<IDiskProvider>().Setup(d => d.FileExists(validPath)).Returns(true);

            Mocker.GetMock<IFileHashCacheService>()
                .Setup(c => c.TryGet(It.IsAny<string>(), It.IsAny<long>(), It.IsAny<long>(), false, out It.Ref<Dictionary<string, string>>.IsAny))
                .Returns(false);

            Mocker.GetMock<IDatCacheService>()
                .Setup(d => d.FindBestMatch(It.IsAny<string>(), It.IsAny<string>(), goldenAxeSha1, It.IsAny<string>(), "genesis", "Sega Genesis"))
                .Returns(new DatEntry { GameName = "Golden Axe (USA)", RomName = "Golden Axe (USA).md", Sha1 = goldenAxeSha1 });

            var report = Subject.VerifyLibrary(1);

            report.RepairedCount.Should().Be(1);
            wrongGame.RomFileId.Should().Be(0);
            goldenAxeGame.RomFileId.Should().Be(2);

            Mocker.GetMock<IMediaFileService>().Verify(s => s.Delete(romFile1, DeleteMediaFileReason.ManualOverride), Times.Once());
            Mocker.GetMock<IMoveRomFiles>().Verify(m => m.MoveEpisodeFile(It.IsAny<RomFile>(), It.IsAny<Platform>()), Times.Never());
        }

        [Test]
        public void should_verify_disc_sheet_via_track_hash_without_false_hash_mismatch()
        {
            var cuePath = Path.Combine(_tempDir, "Game.cue");
            var binPath = Path.Combine(_tempDir, "Game.bin");
            var binBytes = Encoding.ASCII.GetBytes("DISC_TRACK_BINARY_PAYLOAD");
            File.WriteAllBytes(binPath, binBytes);
            File.WriteAllText(cuePath, "FILE \"Game.bin\" BINARY\n  TRACK 01 MODE2/2352\n    INDEX 01 00:00:00\n");
            var binSha1 = Convert.ToHexString(SHA1.HashData(binBytes)).ToLowerInvariant();

            var platform = new Platform { Id = 1, Title = "Sony PlayStation", TitleSlug = "ps1", Path = _tempDir };
            Mocker.GetMock<IPlatformService>().Setup(s => s.GetSeries(1)).Returns(platform);
            Mocker.GetMock<IMediaFileService>().Setup(s => s.GetFilesBySeries(1)).Returns(new List<RomFile>
            {
                new RomFile { Id = 1, PlatformId = 1, RelativePath = "Game.cue", ReleaseHash = binSha1 }
            });
            Mocker.GetMock<IDiskProvider>().Setup(d => d.FileExists(cuePath)).Returns(true);

            var report = Subject.VerifyLibrary(1);

            report.TotalFiles.Should().Be(1);
            report.VerifiedCount.Should().Be(1);
            report.CorruptedCount.Should().Be(0);
            report.Issues.Should().BeEmpty();
        }

        [Test]
        public void should_verify_rvz_via_dolphin_tool_and_skip_raw_hash_when_tool_unavailable()
        {
            var rvzPath = Path.Combine(_tempDir, "Game.rvz");
            File.WriteAllBytes(rvzPath, Encoding.ASCII.GetBytes("RVZ_CONTAINER_BYTES"));

            var platform = new Platform { Id = 2, Title = "Nintendo GameCube", TitleSlug = "gamecube", Path = _tempDir };
            Mocker.GetMock<IPlatformService>().Setup(s => s.GetSeries(2)).Returns(platform);
            Mocker.GetMock<IMediaFileService>().Setup(s => s.GetFilesBySeries(2)).Returns(new List<RomFile>
            {
                new RomFile { Id = 2, PlatformId = 2, RelativePath = "Game.rvz", ReleaseHash = "0123456789abcdef0123456789abcdef01234567" }
            });
            Mocker.GetMock<IDiskProvider>().Setup(d => d.FileExists(rvzPath)).Returns(true);

            // Tool unavailable -> should not false-flag HashMismatch
            Mocker.GetMock<IProcessProvider>()
                .Setup(p => p.StartAndCapture("dolphin-tool", It.IsAny<string>(), null))
                .Throws(new System.ComponentModel.Win32Exception("not found"));

            var skippedReport = Subject.VerifyLibrary(2);
            skippedReport.CorruptedCount.Should().Be(0);
            skippedReport.SkippedCount.Should().Be(1);
            skippedReport.Issues.Should().BeEmpty();

            // Tool succeeds -> VerifiedCount == 1
            Mocker.GetMock<IProcessProvider>()
                .Setup(p => p.StartAndCapture("dolphin-tool", $"verify -i \"{rvzPath}\"", null))
                .Returns(new ProcessOutput { ExitCode = 0 });

            var verifiedReport = Subject.VerifyLibrary(2);
            verifiedReport.VerifiedCount.Should().Be(1);
            verifiedReport.CorruptedCount.Should().Be(0);
        }

        private static void WriteSingleEntryZip(string zipPath, string entryName, byte[] content)
        {
            using var fs = File.Create(zipPath);
            using var archive = new ZipArchive(fs, ZipArchiveMode.Create);
            var entry = archive.CreateEntry(entryName);
            using var es = entry.Open();
            es.Write(content, 0, content.Length);
        }
    }
}
