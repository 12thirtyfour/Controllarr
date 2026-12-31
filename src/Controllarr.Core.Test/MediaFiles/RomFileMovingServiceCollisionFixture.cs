using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using Controllarr.Common.Disk;
using Controllarr.Core.Games;
using Controllarr.Core.MediaFiles;
using Controllarr.Core.MediaFiles.GameImport;
using Controllarr.Core.Organizer;
using Controllarr.Core.Parser.Model;
using Controllarr.Core.Platforms;
using Controllarr.Core.RootFolders;
using Controllarr.Core.Test.Framework;
using Controllarr.Test.Common;
using FluentAssertions;
using Moq;
using NUnit.Framework;

namespace Controllarr.Core.Test.MediaFiles
{
    [TestFixture]
    public class RomFileMovingServiceCollisionFixture : CoreTest<RomFileMovingService>
    {
        [Test]
        public void should_disambiguate_destination_when_another_rom_variant_already_occupies_target_path()
        {
            var platformDir = @"C:\Roms\GCE\Vectrex".AsOsAgnostic();
            var regionDir = Path.Combine(platformDir, "World");
            var sourcePath = Path.Combine(regionDir, "Blitz! - Action Football (USA, Europe) (881B27C5).zip");
            var collidingDest = Path.Combine(regionDir, "Blitz! - Action Football.zip");
            var expectedDisambiguatedDest = Path.Combine(regionDir, "Blitz! - Action Football (881B27C5).zip");

            var platform = new Platform
            {
                Id = 137,
                Title = "GCE Vectrex",
                TitleSlug = "vectrex",
                Path = platformDir,
                RegionFolder = true,
                PreferredArchiveFormat = "zip"
            };

            var gameVariant = new Game
            {
                Id = 422521,
                PlatformId = 137,
                RegionNumber = 4,
                Title = "Blitz! - Action Football",
                FinaleType = "Retail (v1.0)"
            };

            var romFile = new RomFile
            {
                Id = 0,
                PlatformId = 137,
                RelativePath = Path.Combine("World", "Blitz! - Action Football (USA, Europe) (881B27C5).zip"),
                Path = sourcePath
            };

            var localGame = new LocalGame
            {
                Path = sourcePath,
                Series = platform,
                Episodes = new List<Game> { gameVariant },
                RomHashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["CRC32"] = "881b27c5"
                }
            };

            Mocker.GetMock<IBuildFileNames>()
                .Setup(b => b.BuildFilePath(It.IsAny<List<Game>>(), platform, romFile, ".zip"))
                .Returns(collidingDest);

            Mocker.GetMock<IBuildFileNames>()
                .Setup(b => b.BuildSeasonPath(platform, 4))
                .Returns(regionDir);

            Mocker.GetMock<IRootFolderService>()
                .Setup(r => r.GetBestRootFolderPath(platformDir))
                .Returns(@"C:\Roms".AsOsAgnostic());

            Mocker.GetMock<IDiskProvider>()
                .Setup(d => d.FolderExists(It.IsAny<string>()))
                .Returns(true);

            Mocker.GetMock<IDiskProvider>()
                .Setup(d => d.FileExists(sourcePath))
                .Returns(true);
            Mocker.GetMock<IDiskProvider>()
                .Setup(d => d.FileExists(collidingDest))
                .Returns(true);
            Mocker.GetMock<IDiskProvider>()
                .Setup(d => d.FileExists(expectedDisambiguatedDest))
                .Returns(false);

            Mocker.GetMock<IImportScript>()
                .Setup(s => s.TryImport(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<LocalGame>(), It.IsAny<RomFile>(), It.IsAny<TransferMode>()))
                .Returns(ScriptImportDecision.DeferMove);

            var result = Subject.MoveEpisodeFile(romFile, localGame);

            result.RelativePath.Should().Be(Path.Combine("World", "Blitz! - Action Football (881B27C5).zip"));

            Mocker.GetMock<IDiskTransferService>()
                .Verify(t => t.TransferFile(sourcePath, expectedDisambiguatedDest, TransferMode.Move, false), Times.Once());
            Mocker.GetMock<IDiskTransferService>()
                .Verify(t => t.TransferFile(sourcePath, collidingDest, It.IsAny<TransferMode>(), true), Times.Never());
        }

        [Test]
        public void should_not_append_disambiguator_when_destination_does_not_exist()
        {
            var platformDir = @"C:\Roms\GCE\Vectrex".AsOsAgnostic();
            var regionDir = Path.Combine(platformDir, "World");
            var sourcePath = Path.Combine(regionDir, "Clean Sweep (World).zip");
            var expectedDest = Path.Combine(regionDir, "Clean Sweep.zip");

            var platform = new Platform
            {
                Id = 137,
                Title = "GCE Vectrex",
                TitleSlug = "vectrex",
                Path = platformDir,
                RegionFolder = true,
                PreferredArchiveFormat = "zip"
            };

            var game = new Game
            {
                Id = 422522,
                PlatformId = 137,
                RegionNumber = 4,
                Title = "Clean Sweep",
                FinaleType = "Retail (v1.0)"
            };

            var romFile = new RomFile
            {
                Id = 0,
                PlatformId = 137,
                RelativePath = Path.Combine("World", "Clean Sweep (World).zip"),
                Path = sourcePath
            };

            var localGame = new LocalGame
            {
                Path = sourcePath,
                Series = platform,
                Episodes = new List<Game> { game },
                RomHashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["CRC32"] = "12345678"
                }
            };

            Mocker.GetMock<IBuildFileNames>()
                .Setup(b => b.BuildFilePath(It.IsAny<List<Game>>(), platform, romFile, ".zip"))
                .Returns(expectedDest);

            Mocker.GetMock<IBuildFileNames>()
                .Setup(b => b.BuildSeasonPath(platform, 4))
                .Returns(regionDir);

            Mocker.GetMock<IRootFolderService>()
                .Setup(r => r.GetBestRootFolderPath(platformDir))
                .Returns(@"C:\Roms".AsOsAgnostic());

            Mocker.GetMock<IDiskProvider>()
                .Setup(d => d.FolderExists(It.IsAny<string>()))
                .Returns(true);

            Mocker.GetMock<IDiskProvider>()
                .Setup(d => d.FileExists(sourcePath))
                .Returns(true);
            Mocker.GetMock<IDiskProvider>()
                .Setup(d => d.FileExists(expectedDest))
                .Returns(false);

            Mocker.GetMock<IImportScript>()
                .Setup(s => s.TryImport(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<LocalGame>(), It.IsAny<RomFile>(), It.IsAny<TransferMode>()))
                .Returns(ScriptImportDecision.DeferMove);

            var result = Subject.MoveEpisodeFile(romFile, localGame);

            result.RelativePath.Should().Be(Path.Combine("World", "Clean Sweep.zip"));

            Mocker.GetMock<IDiskTransferService>()
                .Verify(t => t.TransferFile(sourcePath, expectedDest, TransferMode.Move, false), Times.Once());
        }

        [Test]
        public void should_overwrite_destination_in_place_when_identical_chd_already_exists_on_disk()
        {
            var tempRoot = Path.Combine(Path.GetTempPath(), "Controllarr_ChdIdentical_" + Guid.NewGuid().ToString("N"));
            var platformDir = Path.Combine(tempRoot, "Sega", "Sega CD");
            var regionDir = Path.Combine(platformDir, "US");
            var gameDir = Path.Combine(regionDir, "Slam City with Scottie Pippen");
            var downloadDir = Path.Combine(tempRoot, "downloads");
            Directory.CreateDirectory(gameDir);
            Directory.CreateDirectory(downloadDir);

            try
            {
                var sourcePath = Path.Combine(downloadDir, "Slam City with Scottie Pippen (USA) (Disc 1).chd");
                var destPath = Path.Combine(gameDir, "Slam City with Scottie Pippen (Disc 1).chd");

                var identicalDataSha1 = new byte[20];
                for (var i = 0; i < identicalDataSha1.Length; i++)
                {
                    identicalDataSha1[i] = (byte)(i + 1);
                }

                WriteMinimalChdV5File(sourcePath, identicalDataSha1);
                WriteMinimalChdV5File(destPath, identicalDataSha1);

                var platform = new Platform
                {
                    Id = 1,
                    Title = "Sega CD",
                    TitleSlug = "segacd",
                    Path = platformDir,
                    RegionFolder = true,
                    PreferredArchiveFormat = "chd"
                };

                var game = new Game
                {
                    Id = 10,
                    PlatformId = 1,
                    RegionNumber = 1,
                    Title = "Slam City with Scottie Pippen",
                    FinaleType = "Retail (v1.0)"
                };

                var romFile = new RomFile
                {
                    Id = 0,
                    PlatformId = 1,
                    RelativePath = Path.Combine("US", "Slam City with Scottie Pippen", "Slam City with Scottie Pippen (Disc 1).chd"),
                    Path = sourcePath
                };

                var localGame = new LocalGame
                {
                    Path = sourcePath,
                    Series = platform,
                    Episodes = new List<Game> { game },
                    RomHashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                    {
                        ["CRC32"] = "BECD1484"
                    }
                };

                Mocker.GetMock<IBuildFileNames>()
                    .Setup(b => b.BuildFilePath(It.IsAny<List<Game>>(), platform, romFile, ".chd"))
                    .Returns(destPath);

                Mocker.GetMock<IBuildFileNames>()
                    .Setup(b => b.BuildSeasonPath(platform, 1))
                    .Returns(regionDir);

                Mocker.GetMock<IRootFolderService>()
                    .Setup(r => r.GetBestRootFolderPath(platformDir))
                    .Returns(tempRoot);

                Mocker.GetMock<IDiskProvider>()
                    .Setup(d => d.FolderExists(It.IsAny<string>()))
                    .Returns(true);

                Mocker.GetMock<IDiskProvider>()
                    .Setup(d => d.FileExists(It.IsAny<string>()))
                    .Returns((string p) => File.Exists(p));

                Mocker.GetMock<IImportScript>()
                    .Setup(s => s.TryImport(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<LocalGame>(), It.IsAny<RomFile>(), It.IsAny<TransferMode>()))
                    .Returns(ScriptImportDecision.DeferMove);

                var result = Subject.MoveEpisodeFile(romFile, localGame);

                result.RelativePath.Should().Be(Path.Combine("US", "Slam City with Scottie Pippen", "Slam City with Scottie Pippen (Disc 1).chd"));

                Mocker.GetMock<IDiskTransferService>()
                    .Verify(t => t.TransferFile(sourcePath, destPath, TransferMode.Move, true), Times.Once());
            }
            finally
            {
                if (Directory.Exists(tempRoot))
                {
                    Directory.Delete(tempRoot, true);
                }
            }
        }

        [Test]
        public void should_disambiguate_destination_when_different_chd_already_exists_on_disk()
        {
            var tempRoot = Path.Combine(Path.GetTempPath(), "Controllarr_ChdDifferent_" + Guid.NewGuid().ToString("N"));
            var platformDir = Path.Combine(tempRoot, "Sega", "Sega CD");
            var regionDir = Path.Combine(platformDir, "US");
            var gameDir = Path.Combine(regionDir, "Slam City with Scottie Pippen");
            var downloadDir = Path.Combine(tempRoot, "downloads");
            Directory.CreateDirectory(gameDir);
            Directory.CreateDirectory(downloadDir);

            try
            {
                var sourcePath = Path.Combine(downloadDir, "Slam City with Scottie Pippen (USA) (Disc 1) (BECD1484).chd");
                var collidingDest = Path.Combine(gameDir, "Slam City with Scottie Pippen (Disc 1).chd");
                var expectedDisambiguatedDest = Path.Combine(gameDir, "Slam City with Scottie Pippen (Disc 1) (BECD1484).chd");

                var srcSha1 = new byte[20];
                var dstSha1 = new byte[20];
                for (var i = 0; i < 20; i++)
                {
                    srcSha1[i] = (byte)(i + 1);
                    dstSha1[i] = (byte)(i + 50);
                }

                WriteMinimalChdV5File(sourcePath, srcSha1);
                WriteMinimalChdV5File(collidingDest, dstSha1);

                var platform = new Platform
                {
                    Id = 1,
                    Title = "Sega CD",
                    TitleSlug = "segacd",
                    Path = platformDir,
                    RegionFolder = true,
                    PreferredArchiveFormat = "chd"
                };

                var game = new Game
                {
                    Id = 10,
                    PlatformId = 1,
                    RegionNumber = 1,
                    Title = "Slam City with Scottie Pippen",
                    FinaleType = "Retail (v1.0)"
                };

                var romFile = new RomFile
                {
                    Id = 0,
                    PlatformId = 1,
                    RelativePath = Path.Combine("US", "Slam City with Scottie Pippen", "Slam City with Scottie Pippen (Disc 1) (BECD1484).chd"),
                    Path = sourcePath
                };

                var localGame = new LocalGame
                {
                    Path = sourcePath,
                    Series = platform,
                    Episodes = new List<Game> { game },
                    RomHashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                    {
                        ["CRC32"] = "BECD1484"
                    }
                };

                Mocker.GetMock<IBuildFileNames>()
                    .Setup(b => b.BuildFilePath(It.IsAny<List<Game>>(), platform, romFile, ".chd"))
                    .Returns(collidingDest);

                Mocker.GetMock<IBuildFileNames>()
                    .Setup(b => b.BuildSeasonPath(platform, 1))
                    .Returns(regionDir);

                Mocker.GetMock<IRootFolderService>()
                    .Setup(r => r.GetBestRootFolderPath(platformDir))
                    .Returns(tempRoot);

                Mocker.GetMock<IDiskProvider>()
                    .Setup(d => d.FolderExists(It.IsAny<string>()))
                    .Returns(true);

                Mocker.GetMock<IDiskProvider>()
                    .Setup(d => d.FileExists(It.IsAny<string>()))
                    .Returns((string p) => File.Exists(p));

                Mocker.GetMock<IImportScript>()
                    .Setup(s => s.TryImport(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<LocalGame>(), It.IsAny<RomFile>(), It.IsAny<TransferMode>()))
                    .Returns(ScriptImportDecision.DeferMove);

                var result = Subject.MoveEpisodeFile(romFile, localGame);

                result.RelativePath.Should().Be(Path.Combine("US", "Slam City with Scottie Pippen", "Slam City with Scottie Pippen (Disc 1) (BECD1484).chd"));

                Mocker.GetMock<IDiskTransferService>()
                    .Verify(t => t.TransferFile(sourcePath, expectedDisambiguatedDest, TransferMode.Move, false), Times.Once());
            }
            finally
            {
                if (Directory.Exists(tempRoot))
                {
                    Directory.Delete(tempRoot, true);
                }
            }
        }

        [Test]
        public void should_skip_transfer_when_disambiguation_resolves_to_existing_source_path()
        {
            var tempRoot = Path.Combine(Path.GetTempPath(), "Controllarr_SameDisambig_" + Guid.NewGuid().ToString("N"));
            var platformDir = Path.Combine(tempRoot, "Nintendo", "Famicom Disk System");
            var regionDir = Path.Combine(platformDir, "JPN");
            Directory.CreateDirectory(regionDir);

            try
            {
                var sourcePath = Path.Combine(regionDir, "Akumajou Dracula (90E99457).zip");
                var collidingDest = Path.Combine(regionDir, "Akumajou Dracula.zip");

                File.WriteAllBytes(sourcePath, new byte[] { 1, 2, 3, 4 });
                File.WriteAllBytes(collidingDest, new byte[] { 5, 6, 7, 8, 9 });

                var platform = new Platform
                {
                    Id = 1,
                    Title = "Nintendo Famicom Disk System",
                    TitleSlug = "fds",
                    Path = platformDir,
                    RegionFolder = true,
                    PreferredArchiveFormat = "none"
                };

                var game = new Game
                {
                    Id = 10,
                    PlatformId = 1,
                    RegionNumber = 1,
                    Title = "Akumajou Dracula",
                    FinaleType = "Retail (v1.0)"
                };

                var romFile = new RomFile
                {
                    Id = 0,
                    PlatformId = 1,
                    RelativePath = Path.Combine("JPN", "Akumajou Dracula (90E99457).zip"),
                    Path = sourcePath
                };

                var localGame = new LocalGame
                {
                    Path = sourcePath,
                    Series = platform,
                    Episodes = new List<Game> { game },
                    RomHashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                    {
                        ["CRC32"] = "90E99457"
                    }
                };

                Mocker.GetMock<IBuildFileNames>()
                    .Setup(b => b.BuildFilePath(It.IsAny<List<Game>>(), platform, romFile, ".zip"))
                    .Returns(collidingDest);

                Mocker.GetMock<IBuildFileNames>()
                    .Setup(b => b.BuildSeasonPath(platform, 1))
                    .Returns(regionDir);

                Mocker.GetMock<IRootFolderService>()
                    .Setup(r => r.GetBestRootFolderPath(platformDir))
                    .Returns(tempRoot);

                Mocker.GetMock<IDiskProvider>()
                    .Setup(d => d.FolderExists(It.IsAny<string>()))
                    .Returns(true);

                Mocker.GetMock<IDiskProvider>()
                    .Setup(d => d.FileExists(It.IsAny<string>()))
                    .Returns((string p) => File.Exists(p));

                Mocker.GetMock<IImportScript>()
                    .Setup(s => s.TryImport(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<LocalGame>(), It.IsAny<RomFile>(), It.IsAny<TransferMode>()))
                    .Returns(ScriptImportDecision.DeferMove);

                var result = Subject.MoveEpisodeFile(romFile, localGame);

                result.RelativePath.Should().Be(Path.Combine("JPN", "Akumajou Dracula (90E99457).zip"));

                Mocker.GetMock<IDiskTransferService>()
                    .Verify(t => t.TransferFile(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<TransferMode>(), It.IsAny<bool>()), Times.Never());
            }
            finally
            {
                if (Directory.Exists(tempRoot))
                {
                    Directory.Delete(tempRoot, true);
                }
            }
        }

        [Test]
        public void should_replace_unicode_bullet_with_ascii_hyphen_in_disambiguated_filename()
        {
            var tempRoot = Path.Combine(Path.GetTempPath(), "Controllarr_AsciiTag_" + Guid.NewGuid().ToString("N"));
            var platformDir = Path.Combine(tempRoot, "Nintendo", "NES");
            var regionDir = Path.Combine(platformDir, "Unlicensed");
            var downloadDir = Path.Combine(tempRoot, "downloads");
            Directory.CreateDirectory(regionDir);
            Directory.CreateDirectory(downloadDir);

            try
            {
                var sourcePath = Path.Combine(downloadDir, "1996 Super HiK 4-in-1 (Unl).zip");
                var collidingDest = Path.Combine(regionDir, "1996 Super HiK 4-in-1.zip");
                var expectedAsciiDest = Path.Combine(regionDir, "1996 Super HiK 4-in-1 (Unlicensed - JY-055).zip");

                File.WriteAllBytes(sourcePath, new byte[] { 1, 2, 3, 4 });
                File.WriteAllBytes(collidingDest, new byte[] { 5, 6, 7, 8, 9 });

                var platform = new Platform
                {
                    Id = 1,
                    Title = "Nintendo Entertainment System",
                    TitleSlug = "nes",
                    Path = platformDir,
                    RegionFolder = true,
                    PreferredArchiveFormat = "none"
                };

                var game = new Game
                {
                    Id = 10,
                    PlatformId = 1,
                    RegionNumber = 1,
                    Title = "1996 Super HiK 4-in-1",
                    FinaleType = "Unlicensed \u2022 JY-055"
                };

                var romFile = new RomFile
                {
                    Id = 0,
                    PlatformId = 1,
                    RelativePath = Path.Combine("Unlicensed", "1996 Super HiK 4-in-1.zip"),
                    Path = sourcePath
                };

                var localGame = new LocalGame
                {
                    Path = sourcePath,
                    Series = platform,
                    Episodes = new List<Game> { game }
                };

                Mocker.GetMock<IBuildFileNames>()
                    .Setup(b => b.BuildFilePath(It.IsAny<List<Game>>(), platform, romFile, ".zip"))
                    .Returns(collidingDest);

                Mocker.GetMock<IBuildFileNames>()
                    .Setup(b => b.BuildSeasonPath(platform, 1))
                    .Returns(regionDir);

                Mocker.GetMock<IRootFolderService>()
                    .Setup(r => r.GetBestRootFolderPath(platformDir))
                    .Returns(tempRoot);

                Mocker.GetMock<IDiskProvider>()
                    .Setup(d => d.FolderExists(It.IsAny<string>()))
                    .Returns(true);

                Mocker.GetMock<IDiskProvider>()
                    .Setup(d => d.FileExists(It.IsAny<string>()))
                    .Returns((string p) => File.Exists(p));

                Mocker.GetMock<IImportScript>()
                    .Setup(s => s.TryImport(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<LocalGame>(), It.IsAny<RomFile>(), It.IsAny<TransferMode>()))
                    .Returns(ScriptImportDecision.DeferMove);

                var result = Subject.MoveEpisodeFile(romFile, localGame);

                result.RelativePath.Should().Be(Path.Combine("Unlicensed", "1996 Super HiK 4-in-1 (Unlicensed - JY-055).zip"));
                Mocker.GetMock<IDiskTransferService>()
                    .Verify(t => t.TransferFile(sourcePath, expectedAsciiDest, TransferMode.Move, false), Times.Once());
            }
            finally
            {
                if (Directory.Exists(tempRoot))
                {
                    Directory.Delete(tempRoot, true);
                }
            }
        }

        [Test]
        public void should_not_unwrap_neo_geo_split_chip_zip_before_move()
        {
            var tempRoot = Path.Combine(Path.GetTempPath(), "Controllarr_NeoGeoZip_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempRoot);
            var zipPath = Path.Combine(tempRoot, "breakers.zip");

            try
            {
                using (var zip = ZipFile.Open(zipPath, ZipArchiveMode.Create))
                {
                    foreach (var chipName in new[] { "230-p1.p1", "230-m1.m1", "230-v1.v1", "230-c1.c1" })
                    {
                        var entry = zip.CreateEntry(chipName);
                        using var s = entry.Open();
                        s.Write(new byte[] { 1, 2, 3, 4 });
                    }
                }

                var neoGeo = new Platform { Id = 1, Title = "SNK Neo Geo", TitleSlug = "neogeo" };
                RomFileMovingService.ShouldUnwrapArchiveBeforeMove(zipPath, ".zip", shouldCompress: false, neoGeo).Should().BeFalse();
                RomFileMovingService.ShouldUnwrapArchiveBeforeMove(zipPath, ".zip", shouldCompress: true, neoGeo).Should().BeFalse();
            }
            finally
            {
                if (Directory.Exists(tempRoot))
                {
                    Directory.Delete(tempRoot, true);
                }
            }
        }

        [Test]
        public void should_strip_default_and_already_present_tags_from_collision_suffix()
        {
            var rockmanDest = Path.Combine(@"C:\Roms\Genesis\JPN".AsOsAgnostic(), "Rockman - Mega World.zip");
            var rockmanGame = new Game { Id = 1, Title = "Rockman - Mega World", FinaleType = "Retail (v1.0) • Mega Drive Mini, Genesis Mini" };
            var rockmanResult = RomFileMovingService.ResolveCollisionFreePath(
                rockmanDest,
                Path.Combine(@"C:\Downloads".AsOsAgnostic(), "Rockman.zip"),
                new RomFile { Id = 10 },
                new List<Game> { rockmanGame },
                null,
                p => p == rockmanDest);

            rockmanResult.Should().Be(Path.Combine(@"C:\Roms\Genesis\JPN".AsOsAgnostic(), "Rockman - Mega World (Mega Drive Mini, Genesis Mini).zip"));

            var ghoulsDest = Path.Combine(@"C:\Roms\Genesis\US".AsOsAgnostic(), "Ghouls'n Ghosts (Rev A).zip");
            var ghoulsGame = new Game { Id = 2, Title = "Ghouls'n Ghosts", FinaleType = "Rev A • Sega Channel" };
            var ghoulsResult = RomFileMovingService.ResolveCollisionFreePath(
                ghoulsDest,
                Path.Combine(@"C:\Downloads".AsOsAgnostic(), "Ghouls.zip"),
                new RomFile { Id = 11 },
                new List<Game> { ghoulsGame },
                null,
                p => p == ghoulsDest);

            ghoulsResult.Should().Be(Path.Combine(@"C:\Roms\Genesis\US".AsOsAgnostic(), "Ghouls'n Ghosts (Rev A) (Sega Channel).zip"));
        }

        [Test]
        public void should_throw_same_filename_exception_when_disambiguated_path_matches_source_path()
        {
            var tempRoot = Path.Combine(Path.GetTempPath(), "Controllarr_SameDisambig_" + Guid.NewGuid().ToString("N"));
            var regionDir = Path.Combine(tempRoot, "EUR");
            Directory.CreateDirectory(regionDir);

            try
            {
                var baseDest = Path.Combine(regionDir, "Disney Princess - Cinderella - Lernen im Maerchenland.bin");
                var currentPath = Path.Combine(regionDir, "Disney Princess - Cinderella - Lernen im Maerchenland (2010).bin");

                File.WriteAllBytes(baseDest, new byte[] { 1, 2, 3, 4 });
                File.WriteAllBytes(currentPath, new byte[] { 5, 6, 7, 8 });

                var platform = new Platform
                {
                    Id = 200,
                    Title = "VTech V.Smile",
                    TitleSlug = "vsmile",
                    Path = tempRoot,
                    RegionFolder = true,
                    PreferredArchiveFormat = "none"
                };

                var gameVariant = new Game
                {
                    Id = 5001,
                    PlatformId = 200,
                    RegionNumber = 2,
                    Title = "Disney Princess - Cinderella - Lernen im Maerchenland",
                    FinaleType = "2010"
                };

                var romFile = new RomFile
                {
                    Id = 9001,
                    PlatformId = 200,
                    RelativePath = Path.Combine("EUR", "Disney Princess - Cinderella - Lernen im Maerchenland (2010).bin"),
                    Path = currentPath
                };

                Mocker.GetMock<IGameService>()
                    .Setup(g => g.GetEpisodesByFileId(romFile.Id))
                    .Returns(new List<Game> { gameVariant });

                Mocker.GetMock<IBuildFileNames>()
                    .Setup(b => b.BuildFilePath(It.IsAny<List<Game>>(), platform, romFile, ".bin"))
                    .Returns(baseDest);

                Mocker.GetMock<IBuildFileNames>()
                    .Setup(b => b.BuildSeasonPath(platform, 2))
                    .Returns(regionDir);

                Mocker.GetMock<IRootFolderService>()
                    .Setup(r => r.GetBestRootFolderPath(tempRoot))
                    .Returns(tempRoot);

                Mocker.GetMock<IDiskProvider>()
                    .Setup(d => d.FolderExists(It.IsAny<string>()))
                    .Returns(true);

                Mocker.GetMock<IDiskProvider>()
                    .Setup(d => d.FileExists(It.IsAny<string>()))
                    .Returns<string>(File.Exists);

                Action act = () => Subject.MoveEpisodeFile(romFile, platform);

                act.Should().Throw<SameFilenameException>();
                Mocker.GetMock<IDiskTransferService>()
                    .Verify(t => t.TransferFile(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<TransferMode>(), It.IsAny<bool>()), Times.Never());
            }
            finally
            {
                if (Directory.Exists(tempRoot))
                {
                    Directory.Delete(tempRoot, true);
                }
            }
        }

        private static void WriteMinimalChdV5File(string path, byte[] dataSha1)
        {
            var header = new byte[124];
            Encoding.ASCII.GetBytes("MComprHD").CopyTo(header, 0);
            BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(8, 4), 124);
            BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(12, 4), 5);
            dataSha1.AsSpan(0, 20).CopyTo(header.AsSpan(84, 20));
            File.WriteAllBytes(path, header);
        }

        [Test]
        public void should_roll_back_moved_tracks_when_later_disc_sheet_track_transfer_fails()
        {
            var tempRoot = Path.Combine(Path.GetTempPath(), "controllarr_cue_rollback_" + Guid.NewGuid().ToString("N"));
            try
            {
                var sourceDir = Path.Combine(tempRoot, "incoming");
                var destRegionDir = Path.Combine(tempRoot, "USA");
                Directory.CreateDirectory(sourceDir);
                Directory.CreateDirectory(destRegionDir);

                var cuePath = Path.Combine(sourceDir, "Game.cue");
                var track1Path = Path.Combine(sourceDir, "Game (Track 1).bin");
                var track2Path = Path.Combine(sourceDir, "Game (Track 2).bin");
                File.WriteAllBytes(track1Path, new byte[64]);
                File.WriteAllBytes(track2Path, new byte[64]);
                File.WriteAllText(cuePath, "FILE \"Game (Track 1).bin\" BINARY\n  TRACK 01 MODE2/2352\n    INDEX 01 00:00:00\nFILE \"Game (Track 2).bin\" BINARY\n  TRACK 02 AUDIO\n    INDEX 01 00:00:00\n");

                var destCue = Path.Combine(destRegionDir, "Game.cue");
                var destTrack1 = Path.Combine(destRegionDir, "Game (Track 1).bin");
                var destTrack2 = Path.Combine(destRegionDir, "Game (Track 2).bin");

                var platform = new Platform { Id = 300, Title = "Sony PlayStation", TitleSlug = "ps1", Path = tempRoot, RegionFolder = true };
                var game = new Game { Id = 301, PlatformId = 300, RegionNumber = 1, Title = "Game" };
                var romFile = new RomFile { Id = 0, PlatformId = 300, Path = cuePath, RelativePath = Path.Combine("incoming", "Game.cue") };
                var localGame = new LocalGame { Path = cuePath, Series = platform, Episodes = new List<Game> { game } };

                Mocker.GetMock<IBuildFileNames>().Setup(b => b.BuildFilePath(It.IsAny<List<Game>>(), platform, romFile, ".cue")).Returns(destCue);
                Mocker.GetMock<IBuildFileNames>().Setup(b => b.BuildSeasonPath(platform, 1)).Returns(destRegionDir);
                Mocker.GetMock<IRootFolderService>().Setup(r => r.GetBestRootFolderPath(tempRoot)).Returns(tempRoot);
                Mocker.GetMock<IDiskProvider>().Setup(d => d.FolderExists(It.IsAny<string>())).Returns(true);
                Mocker.GetMock<IDiskProvider>().Setup(d => d.FileExists(It.IsAny<string>())).Returns<string>(File.Exists);
                Mocker.GetMock<IImportScript>().Setup(s => s.TryImport(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<LocalGame>(), It.IsAny<RomFile>(), It.IsAny<TransferMode>())).Returns(ScriptImportDecision.DeferMove);

                Mocker.GetMock<IDiskTransferService>()
                    .Setup(t => t.TransferFile(track1Path, destTrack1, TransferMode.Move, false))
                    .Callback<string, string, TransferMode, bool>((s, d, m, o) => File.Move(s, d));
                Mocker.GetMock<IDiskTransferService>()
                    .Setup(t => t.TransferFile(track2Path, destTrack2, TransferMode.Move, false))
                    .Throws(new IOException("Simulated disk failure on track 2"));
                Mocker.GetMock<IDiskTransferService>()
                    .Setup(t => t.TransferFile(destTrack1, track1Path, TransferMode.Move, false))
                    .Callback<string, string, TransferMode, bool>((s, d, m, o) => File.Move(s, d));

                Action act = () => Subject.MoveEpisodeFile(romFile, localGame);
                act.Should().Throw<IOException>();

                File.Exists(track1Path).Should().BeTrue();
                File.Exists(destTrack1).Should().BeFalse();
                File.Exists(cuePath).Should().BeTrue();
            }
            finally
            {
                if (Directory.Exists(tempRoot))
                {
                    Directory.Delete(tempRoot, true);
                }
            }
        }

        [Test]
        public void should_reject_disc_sheet_transfer_when_destination_track_collides_without_overwrite()
        {
            var tempRoot = Path.Combine(Path.GetTempPath(), "controllarr_cue_collision_" + Guid.NewGuid().ToString("N"));
            try
            {
                var sourceDir = Path.Combine(tempRoot, "incoming");
                var destRegionDir = Path.Combine(tempRoot, "USA");
                Directory.CreateDirectory(sourceDir);
                Directory.CreateDirectory(destRegionDir);

                var cuePath = Path.Combine(sourceDir, "Game.cue");
                var track1Path = Path.Combine(sourceDir, "Game (Track 1).bin");
                File.WriteAllBytes(track1Path, new byte[64]);
                File.WriteAllText(cuePath, "FILE \"Game (Track 1).bin\" BINARY\n  TRACK 01 MODE2/2352\n    INDEX 01 00:00:00\n");

                var destCue = Path.Combine(destRegionDir, "Game.cue");
                var destTrack1 = Path.Combine(destRegionDir, "Game (Track 1).bin");
                File.WriteAllBytes(destTrack1, new byte[32]);

                var platform = new Platform { Id = 300, Title = "Sony PlayStation", TitleSlug = "ps1", Path = tempRoot, RegionFolder = true };
                var game = new Game { Id = 301, PlatformId = 300, RegionNumber = 1, Title = "Game" };
                var romFile = new RomFile { Id = 0, PlatformId = 300, Path = cuePath, RelativePath = Path.Combine("incoming", "Game.cue") };
                var localGame = new LocalGame { Path = cuePath, Series = platform, Episodes = new List<Game> { game } };

                Mocker.GetMock<IBuildFileNames>().Setup(b => b.BuildFilePath(It.IsAny<List<Game>>(), platform, romFile, ".cue")).Returns(destCue);
                Mocker.GetMock<IBuildFileNames>().Setup(b => b.BuildSeasonPath(platform, 1)).Returns(destRegionDir);
                Mocker.GetMock<IRootFolderService>().Setup(r => r.GetBestRootFolderPath(tempRoot)).Returns(tempRoot);
                Mocker.GetMock<IDiskProvider>().Setup(d => d.FolderExists(It.IsAny<string>())).Returns(true);
                Mocker.GetMock<IDiskProvider>().Setup(d => d.FileExists(It.IsAny<string>())).Returns<string>(File.Exists);
                Mocker.GetMock<IImportScript>().Setup(s => s.TryImport(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<LocalGame>(), It.IsAny<RomFile>(), It.IsAny<TransferMode>())).Returns(ScriptImportDecision.DeferMove);

                Action act = () => Subject.MoveEpisodeFile(romFile, localGame);
                act.Should().Throw<IOException>();

                Mocker.GetMock<IDiskTransferService>()
                    .Verify(t => t.TransferFile(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<TransferMode>(), It.IsAny<bool>()), Times.Never());
            }
            finally
            {
                if (Directory.Exists(tempRoot))
                {
                    Directory.Delete(tempRoot, true);
                }
            }
        }
    }
}
