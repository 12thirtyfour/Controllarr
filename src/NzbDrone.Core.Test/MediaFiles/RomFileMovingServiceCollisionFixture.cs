using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Disk;
using NzbDrone.Core.Games;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.MediaFiles.GameImport;
using NzbDrone.Core.Organizer;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Platforms;
using NzbDrone.Core.RootFolders;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.MediaFiles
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

            var platform = new Series
            {
                Id = 137,
                Title = "GCE Vectrex",
                TitleSlug = "vectrex",
                Path = platformDir,
                SeasonFolder = true,
                PreferredArchiveFormat = "zip"
            };

            var gameVariant = new Episode
            {
                Id = 422521,
                SeriesId = 137,
                SeasonNumber = 4,
                Title = "Blitz! - Action Football",
                FinaleType = "Retail (v1.0)"
            };

            var romFile = new EpisodeFile
            {
                Id = 0,
                SeriesId = 137,
                RelativePath = Path.Combine("World", "Blitz! - Action Football (USA, Europe) (881B27C5).zip"),
                Path = sourcePath
            };

            var localGame = new LocalEpisode
            {
                Path = sourcePath,
                Series = platform,
                Episodes = new List<Episode> { gameVariant },
                RomHashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["CRC32"] = "881b27c5"
                }
            };

            Mocker.GetMock<IBuildFileNames>()
                .Setup(b => b.BuildFilePath(It.IsAny<List<Episode>>(), platform, romFile, ".zip", null, It.IsAny<List<NzbDrone.Core.CustomFormats.CustomFormat>>()))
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
                .Setup(s => s.TryImport(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<LocalEpisode>(), It.IsAny<EpisodeFile>(), It.IsAny<TransferMode>()))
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

            var platform = new Series
            {
                Id = 137,
                Title = "GCE Vectrex",
                TitleSlug = "vectrex",
                Path = platformDir,
                SeasonFolder = true,
                PreferredArchiveFormat = "zip"
            };

            var game = new Episode
            {
                Id = 422522,
                SeriesId = 137,
                SeasonNumber = 4,
                Title = "Clean Sweep",
                FinaleType = "Retail (v1.0)"
            };

            var romFile = new EpisodeFile
            {
                Id = 0,
                SeriesId = 137,
                RelativePath = Path.Combine("World", "Clean Sweep (World).zip"),
                Path = sourcePath
            };

            var localGame = new LocalEpisode
            {
                Path = sourcePath,
                Series = platform,
                Episodes = new List<Episode> { game },
                RomHashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["CRC32"] = "12345678"
                }
            };

            Mocker.GetMock<IBuildFileNames>()
                .Setup(b => b.BuildFilePath(It.IsAny<List<Episode>>(), platform, romFile, ".zip", null, It.IsAny<List<NzbDrone.Core.CustomFormats.CustomFormat>>()))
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
                .Setup(s => s.TryImport(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<LocalEpisode>(), It.IsAny<EpisodeFile>(), It.IsAny<TransferMode>()))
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

                var platform = new Series
                {
                    Id = 1,
                    Title = "Sega CD",
                    TitleSlug = "segacd",
                    Path = platformDir,
                    SeasonFolder = true,
                    PreferredArchiveFormat = "chd"
                };

                var game = new Episode
                {
                    Id = 10,
                    SeriesId = 1,
                    SeasonNumber = 1,
                    Title = "Slam City with Scottie Pippen",
                    FinaleType = "Retail (v1.0)"
                };

                var romFile = new EpisodeFile
                {
                    Id = 0,
                    SeriesId = 1,
                    RelativePath = Path.Combine("US", "Slam City with Scottie Pippen", "Slam City with Scottie Pippen (Disc 1).chd"),
                    Path = sourcePath
                };

                var localGame = new LocalEpisode
                {
                    Path = sourcePath,
                    Series = platform,
                    Episodes = new List<Episode> { game },
                    RomHashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                    {
                        ["CRC32"] = "BECD1484"
                    }
                };

                Mocker.GetMock<IBuildFileNames>()
                    .Setup(b => b.BuildFilePath(It.IsAny<List<Episode>>(), platform, romFile, ".chd", null, It.IsAny<List<NzbDrone.Core.CustomFormats.CustomFormat>>()))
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
                    .Setup(s => s.TryImport(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<LocalEpisode>(), It.IsAny<EpisodeFile>(), It.IsAny<TransferMode>()))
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

                var platform = new Series
                {
                    Id = 1,
                    Title = "Sega CD",
                    TitleSlug = "segacd",
                    Path = platformDir,
                    SeasonFolder = true,
                    PreferredArchiveFormat = "chd"
                };

                var game = new Episode
                {
                    Id = 10,
                    SeriesId = 1,
                    SeasonNumber = 1,
                    Title = "Slam City with Scottie Pippen",
                    FinaleType = "Retail (v1.0)"
                };

                var romFile = new EpisodeFile
                {
                    Id = 0,
                    SeriesId = 1,
                    RelativePath = Path.Combine("US", "Slam City with Scottie Pippen", "Slam City with Scottie Pippen (Disc 1) (BECD1484).chd"),
                    Path = sourcePath
                };

                var localGame = new LocalEpisode
                {
                    Path = sourcePath,
                    Series = platform,
                    Episodes = new List<Episode> { game },
                    RomHashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                    {
                        ["CRC32"] = "BECD1484"
                    }
                };

                Mocker.GetMock<IBuildFileNames>()
                    .Setup(b => b.BuildFilePath(It.IsAny<List<Episode>>(), platform, romFile, ".chd", null, It.IsAny<List<NzbDrone.Core.CustomFormats.CustomFormat>>()))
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
                    .Setup(s => s.TryImport(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<LocalEpisode>(), It.IsAny<EpisodeFile>(), It.IsAny<TransferMode>()))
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

                var platform = new Series
                {
                    Id = 1,
                    Title = "Nintendo Famicom Disk System",
                    TitleSlug = "fds",
                    Path = platformDir,
                    SeasonFolder = true,
                    PreferredArchiveFormat = "none"
                };

                var game = new Episode
                {
                    Id = 10,
                    SeriesId = 1,
                    SeasonNumber = 1,
                    Title = "Akumajou Dracula",
                    FinaleType = "Retail (v1.0)"
                };

                var romFile = new EpisodeFile
                {
                    Id = 0,
                    SeriesId = 1,
                    RelativePath = Path.Combine("JPN", "Akumajou Dracula (90E99457).zip"),
                    Path = sourcePath
                };

                var localGame = new LocalEpisode
                {
                    Path = sourcePath,
                    Series = platform,
                    Episodes = new List<Episode> { game },
                    RomHashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                    {
                        ["CRC32"] = "90E99457"
                    }
                };

                Mocker.GetMock<IBuildFileNames>()
                    .Setup(b => b.BuildFilePath(It.IsAny<List<Episode>>(), platform, romFile, ".zip", null, It.IsAny<List<NzbDrone.Core.CustomFormats.CustomFormat>>()))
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
                    .Setup(s => s.TryImport(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<LocalEpisode>(), It.IsAny<EpisodeFile>(), It.IsAny<TransferMode>()))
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

                var platform = new Series
                {
                    Id = 1,
                    Title = "Nintendo Entertainment System",
                    TitleSlug = "nes",
                    Path = platformDir,
                    SeasonFolder = true,
                    PreferredArchiveFormat = "none"
                };

                var game = new Episode
                {
                    Id = 10,
                    SeriesId = 1,
                    SeasonNumber = 1,
                    Title = "1996 Super HiK 4-in-1",
                    FinaleType = "Unlicensed \u2022 JY-055"
                };

                var romFile = new EpisodeFile
                {
                    Id = 0,
                    SeriesId = 1,
                    RelativePath = Path.Combine("Unlicensed", "1996 Super HiK 4-in-1.zip"),
                    Path = sourcePath
                };

                var localGame = new LocalEpisode
                {
                    Path = sourcePath,
                    Series = platform,
                    Episodes = new List<Episode> { game }
                };

                Mocker.GetMock<IBuildFileNames>()
                    .Setup(b => b.BuildFilePath(It.IsAny<List<Episode>>(), platform, romFile, ".zip", null, It.IsAny<List<NzbDrone.Core.CustomFormats.CustomFormat>>()))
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
                    .Setup(s => s.TryImport(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<LocalEpisode>(), It.IsAny<EpisodeFile>(), It.IsAny<TransferMode>()))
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

                var neoGeo = new Series { Id = 1, Title = "SNK Neo Geo", TitleSlug = "neogeo" };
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

        private static void WriteMinimalChdV5File(string path, byte[] dataSha1)
        {
            var header = new byte[124];
            Encoding.ASCII.GetBytes("MComprHD").CopyTo(header, 0);
            BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(8, 4), 124);
            BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(12, 4), 5);
            dataSha1.AsSpan(0, 20).CopyTo(header.AsSpan(84, 20));
            File.WriteAllBytes(path, header);
        }
    }
}
