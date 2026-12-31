using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using Controllarr.Common.Disk;
using Controllarr.Core.MediaFiles;
using Controllarr.Core.MediaFiles.Commands;
using Controllarr.Core.MediaFiles.Disc;
using Controllarr.Core.Platforms;
using Controllarr.Core.Test.Framework;
using FluentAssertions;
using Moq;
using NLog;
using NUnit.Framework;

namespace Controllarr.Core.Test.MediaFiles
{
    [TestFixture]
    public class LibraryCompressionServiceFixture : CoreTest<LibraryCompressionService>
    {
        private string _tempDir;

        [SetUp]
        public void SetUp()
        {
            _tempDir = Path.Combine(Path.GetTempPath(), "controllarr_libcomp_" + Guid.NewGuid().ToString("N")[..8]);
            Directory.CreateDirectory(_tempDir);
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_tempDir))
            {
                try
                {
                    Directory.Delete(_tempDir, true);
                }
                catch
                {
                }
            }
        }

        [Test]
        public void should_detect_compression_mismatches_for_cartridge_and_disc_platforms()
        {
            var nesEnabled = new Platform { Id = 1, Title = "Nintendo Entertainment System", TitleSlug = "nes", Path = _tempDir, PreferredArchiveFormat = "auto" };
            var nesDisabled = new Platform { Id = 1, Title = "Nintendo Entertainment System", TitleSlug = "nes", Path = _tempDir, PreferredArchiveFormat = "none" };
            var ps1Enabled = new Platform { Id = 2, Title = "PlayStation", TitleSlug = "ps1", Path = _tempDir, PreferredArchiveFormat = "auto" };
            var ps1Disabled = new Platform { Id = 2, Title = "PlayStation", TitleSlug = "ps1", Path = _tempDir, PreferredArchiveFormat = "none" };
            var ps3Enabled = new Platform { Id = 3, Title = "PlayStation 3", TitleSlug = "ps3", Path = _tempDir, PreferredArchiveFormat = "auto" };

            LibraryCompressionService.IsFileCompressionMismatched(new RomFile { RelativePath = "US/Mario.nes" }, nesEnabled, out _).Should().BeTrue();
            LibraryCompressionService.IsFileCompressionMismatched(new RomFile { RelativePath = "US/Mario.zip" }, nesEnabled, out _).Should().BeFalse();

            LibraryCompressionService.IsFileCompressionMismatched(new RomFile { RelativePath = "US/Mario.zip" }, nesDisabled, out _).Should().BeTrue();
            LibraryCompressionService.IsFileCompressionMismatched(new RomFile { RelativePath = "US/Mario.nes" }, nesDisabled, out _).Should().BeFalse();

            LibraryCompressionService.IsFileCompressionMismatched(new RomFile { RelativePath = "US/Crash.cue" }, ps1Enabled, out _).Should().BeTrue();
            LibraryCompressionService.IsFileCompressionMismatched(new RomFile { RelativePath = "US/Crash.chd" }, ps1Enabled, out _).Should().BeFalse();

            LibraryCompressionService.IsFileCompressionMismatched(new RomFile { RelativePath = "US/Crash.chd" }, ps1Disabled, out _).Should().BeTrue();
            LibraryCompressionService.IsFileCompressionMismatched(new RomFile { RelativePath = "US/Crash.cue" }, ps1Disabled, out _).Should().BeFalse();

            LibraryCompressionService.IsFileCompressionMismatched(new RomFile { RelativePath = "US/Game.iso" }, ps3Enabled, out _).Should().BeFalse();
        }

        [Test]
        public void should_compress_loose_cartridge_rom_to_zip_and_update_rom_file()
        {
            var usDir = Path.Combine(_tempDir, "US");
            Directory.CreateDirectory(usDir);
            var nesPath = Path.Combine(usDir, "Contra.nes");
            File.WriteAllBytes(nesPath, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });

            var platform = new Platform
            {
                Id = 10,
                Title = "Nintendo Entertainment System",
                TitleSlug = "nes",
                Path = _tempDir,
                PreferredArchiveFormat = "auto"
            };
            var romFile = new RomFile
            {
                Id = 101,
                PlatformId = 10,
                RelativePath = Path.Combine("US", "Contra.nes"),
                Size = 8
            };

            Mocker.GetMock<IPlatformService>().Setup(s => s.GetSeries(10)).Returns(platform);
            Mocker.GetMock<IDiskProvider>().Setup(d => d.FolderExists(_tempDir)).Returns(true);
            Mocker.GetMock<IMediaFileService>().Setup(m => m.GetFilesBySeries(10)).Returns(new List<RomFile> { romFile });

            Subject.Execute(new ConvertPlatformCompressionCommand { PlatformId = 10 });

            var expectedZip = Path.Combine(usDir, "Contra.zip");
            File.Exists(expectedZip).Should().BeTrue();
            File.Exists(nesPath).Should().BeFalse();
            romFile.RelativePath.Should().Be(Path.Combine("US", "Contra.zip"));
            Mocker.GetMock<IMediaFileService>().Verify(m => m.Update(romFile), Times.Once);
        }

        [Test]
        public void should_decompress_zip_cartridge_rom_when_compression_is_disabled()
        {
            var usDir = Path.Combine(_tempDir, "US");
            Directory.CreateDirectory(usDir);
            var zipPath = Path.Combine(usDir, "Contra.zip");
            using (var archive = ZipFile.Open(zipPath, ZipArchiveMode.Create))
            {
                var entry = archive.CreateEntry("Contra.nes");
                using var stream = entry.Open();
                stream.Write(new byte[] { 9, 8, 7, 6, 5, 4 }, 0, 6);
            }

            var platform = new Platform
            {
                Id = 11,
                Title = "Nintendo Entertainment System",
                TitleSlug = "nes",
                Path = _tempDir,
                PreferredArchiveFormat = "none"
            };
            var romFile = new RomFile
            {
                Id = 102,
                PlatformId = 11,
                RelativePath = Path.Combine("US", "Contra.zip"),
                Size = new FileInfo(zipPath).Length
            };

            Mocker.GetMock<IPlatformService>().Setup(s => s.GetSeries(11)).Returns(platform);
            Mocker.GetMock<IDiskProvider>().Setup(d => d.FolderExists(_tempDir)).Returns(true);
            Mocker.GetMock<IDiskProvider>().Setup(d => d.DeleteFile(It.IsAny<string>())).Callback<string>(p =>
            {
                if (File.Exists(p))
                {
                    File.Delete(p);
                }
            });
            Mocker.GetMock<IMediaFileService>().Setup(m => m.GetFilesBySeries(11)).Returns(new List<RomFile> { romFile });

            Subject.Execute(new ConvertPlatformCompressionCommand { PlatformId = 11 });

            var expectedNes = Path.Combine(usDir, "Contra.nes");
            File.Exists(expectedNes).Should().BeTrue();
            File.Exists(zipPath).Should().BeFalse();
            romFile.RelativePath.Should().Be(Path.Combine("US", "Contra.nes"));
            romFile.Size.Should().Be(6);
            Mocker.GetMock<IMediaFileService>().Verify(m => m.Update(romFile), Times.Once);
        }

        [Test]
        public void should_use_extractdvd_for_ps2_chd_decompression()
        {
            var discService = new DiscCompressionService(Mocker.GetMock<Controllarr.Common.Processes.IProcessProvider>().Object, LogManager.GetCurrentClassLogger());

            var dvdCmd = discService.BuildDecompressionCommand(@"C:\roms\ps2\Game.chd", @"C:\roms\ps2", "Game", "ps2");
            dvdCmd.Executable.Should().Be("chdman");
            dvdCmd.Arguments.Should().Contain("extractdvd");
            dvdCmd.PrimaryOutputPath.Should().Be(@"C:\roms\ps2\Game.iso");

            var cdCmd = discService.BuildDecompressionCommand(@"C:\roms\ps1\Game.chd", @"C:\roms\ps1", "Game", "ps1");
            cdCmd.Executable.Should().Be("chdman");
            cdCmd.Arguments.Should().Contain("extractcd");
            cdCmd.PrimaryOutputPath.Should().Be(@"C:\roms\ps1\Game.cue");
        }

        [Test]
        public void should_record_effective_disc_sheet_size_when_decompressing_chd_to_cue_bin()
        {
            var usDir = Path.Combine(_tempDir, "US");
            Directory.CreateDirectory(usDir);
            var chdPath = Path.Combine(usDir, "Crash.chd");
            File.WriteAllBytes(chdPath, new byte[128]);

            var cuePath = Path.Combine(usDir, "Crash.cue");
            var binPath = Path.Combine(usDir, "Crash.bin");
            var cueContent = "FILE \"Crash.bin\" BINARY\n  TRACK 01 MODE2/2352\n    INDEX 01 00:00:00\n";
            var binBytes = new byte[4096];

            var platform = new Platform
            {
                Id = 20,
                Title = "Sony PlayStation",
                TitleSlug = "ps1",
                Path = _tempDir,
                PreferredArchiveFormat = "none"
            };
            var romFile = new RomFile
            {
                Id = 201,
                PlatformId = 20,
                RelativePath = Path.Combine("US", "Crash.chd"),
                Size = 128
            };

            Mocker.GetMock<IPlatformService>().Setup(s => s.GetSeries(20)).Returns(platform);
            Mocker.GetMock<IDiskProvider>().Setup(d => d.FolderExists(_tempDir)).Returns(true);
            Mocker.GetMock<IMediaFileService>().Setup(m => m.GetFilesBySeries(20)).Returns(new List<RomFile> { romFile });
            Mocker.GetMock<IDiscCompressionService>()
                .Setup(d => d.DecompressDisc(chdPath, usDir, out It.Ref<string>.IsAny, "Crash", "ps1"))
                .Callback((string src, string dir, out string outPath, string baseName, string slug) =>
                {
                    File.WriteAllText(cuePath, cueContent);
                    File.WriteAllBytes(binPath, binBytes);
                    outPath = cuePath;
                })
                .Returns(true);

            Subject.Execute(new ConvertPlatformCompressionCommand { PlatformId = 20 });

            var expectedSize = new FileInfo(cuePath).Length + binBytes.Length;
            romFile.RelativePath.Should().Be(Path.Combine("US", "Crash.cue"));
            romFile.Size.Should().Be(expectedSize);
            Mocker.GetMock<IMediaFileService>().Verify(m => m.Update(romFile), Times.Once);
        }
    }
}
