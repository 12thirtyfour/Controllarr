using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using Controllarr.Core.Bios;
using Controllarr.Core.Dat;
using Controllarr.Core.Games;
using Controllarr.Core.MediaFiles.Disc;
using Controllarr.Core.MediaFiles.LibraryImport;
using Controllarr.Core.MetadataSource.Game;
using Controllarr.Core.Parser.Model;
using Controllarr.Core.Platforms;
using Controllarr.Core.Test.Framework;
using FluentAssertions;
using Moq;
using NUnit.Framework;

namespace Controllarr.Core.Test.MediaFiles.LibraryImport
{
    [TestFixture]
    public class UnmanagedDiskScannerFixture : CoreTest<UnmanagedDiskScanner>
    {
        private string _tempRoot;

        [SetUp]
        public void Setup()
        {
            _tempRoot = Path.Combine(Path.GetTempPath(), "controllarr_uds_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempRoot);

            Mocker.GetMock<IPlatformCatalogService>()
                .Setup(s => s.GetAll())
                .Returns(new List<PlatformDefinition>());

            Mocker.GetMock<IGameService>()
                .Setup(s => s.GetEpisodeBySeries(It.IsAny<int>()))
                .Returns(new List<Game>());

            Mocker.GetMock<IDatCacheService>()
                .Setup(s => s.FindBestMatch(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
                .Returns((DatEntry)null);
        }

        [TearDown]
        public void TearDown()
        {
            if (!string.IsNullOrWhiteSpace(_tempRoot) && Directory.Exists(_tempRoot))
            {
                Directory.Delete(_tempRoot, true);
            }
        }

        [Test]
        public void should_not_bleed_parent_path_prefix_from_atari_jaguar_onto_jaguar_cd()
        {
            var jaguarPath = Path.Combine(_tempRoot, "Atari", "Atari Jaguar");
            var jaguarCdPath = Path.Combine(_tempRoot, "Atari", "Atari Jaguar CD");
            var jaguarFile = Path.Combine(jaguarPath, "USA", "Tempest 2000 (USA).j64");
            var jaguarCdFile = Path.Combine(jaguarCdPath, "USA", "Battlemorph (USA).chd");

            Directory.CreateDirectory(Path.GetDirectoryName(jaguarFile));
            Directory.CreateDirectory(Path.GetDirectoryName(jaguarCdFile));
            File.WriteAllBytes(jaguarFile, new byte[2048]);
            File.WriteAllBytes(jaguarCdFile, new byte[2048]);

            var jaguarSeries = new Platform
            {
                Id = 1,
                Title = "Atari Jaguar",
                CleanTitle = "atarijaguar",
                TitleSlug = "jaguar",
                Path = jaguarPath
            };

            var jaguarCdSeries = new Platform
            {
                Id = 2,
                Title = "Atari Jaguar CD",
                CleanTitle = "atarijaguarcd",
                TitleSlug = "jaguarcd",
                Path = jaguarCdPath
            };

            Mocker.GetMock<IPlatformService>()
                .Setup(s => s.GetAllSeries())
                .Returns(new List<Platform> { jaguarSeries, jaguarCdSeries });

            var scanned = Subject.Scan(jaguarCdPath);

            scanned.Should().ContainSingle();
            scanned[0].Series.Should().NotBeNull();
            scanned[0].Series.Id.Should().Be(2);
            scanned[0].Series.TitleSlug.Should().Be("jaguarcd");

            var parentScanned = Subject.Scan(jaguarPath);

            parentScanned.Should().ContainSingle();
            parentScanned[0].Series.Should().NotBeNull();
            parentScanned[0].Series.Id.Should().Be(1);
            parentScanned[0].Series.TitleSlug.Should().Be("jaguar");
            scanned[0].IsDatHashVerified.Should().BeFalse();
            scanned[0].IsHighConfidenceMatch.Should().BeFalse();
            scanned[0].Episodes.Should().BeEmpty();
        }

        [Test]
        public void should_not_bleed_parent_path_prefix_from_n64_onto_64dd()
        {
            var n64Path = Path.Combine(_tempRoot, "Nintendo", "Nintendo 64");
            var ddPath = Path.Combine(_tempRoot, "Nintendo", "Nintendo 64DD");
            var ddFile = Path.Combine(ddPath, "Japan", "F-Zero X Expansion Kit (Japan).ndd");

            Directory.CreateDirectory(Path.GetDirectoryName(ddFile));
            File.WriteAllBytes(ddFile, new byte[2048]);

            var n64Series = new Platform
            {
                Id = 10,
                Title = "Nintendo 64",
                CleanTitle = "nintendo64",
                TitleSlug = "n64",
                Path = n64Path
            };

            var ddSeries = new Platform
            {
                Id = 11,
                Title = "Nintendo 64DD",
                CleanTitle = "nintendo64dd",
                TitleSlug = "64dd",
                Path = ddPath
            };

            Mocker.GetMock<IPlatformService>()
                .Setup(s => s.GetAllSeries())
                .Returns(new List<Platform> { n64Series, ddSeries });

            var scanned = Subject.Scan(ddPath);

            scanned.Should().ContainSingle();
            scanned[0].Series.Should().NotBeNull();
            scanned[0].Series.Id.Should().Be(11);
            scanned[0].Series.TitleSlug.Should().Be("64dd");
        }

        [Test]
        public void should_not_substring_match_bios_platform_onto_addon_when_parent_only_matches()
        {
            var jaguarCdPath = Path.Combine(_tempRoot, "Atari Jaguar CD");
            var biosDir = Path.Combine(_tempRoot, "Unknown");
            var biosFilePath = Path.Combine(biosDir, "jaguar_boot.rom");

            Directory.CreateDirectory(biosDir);
            File.WriteAllBytes(biosFilePath, new byte[2048]);

            var biosEntry = new BiosFile
            {
                FileName = "jaguar_boot.rom",
                GamePlatform = "jaguar",
                Description = "Atari Jaguar Boot ROM"
            };

            Mocker.GetMock<IBiosService>()
                .Setup(b => b.IsKnownBiosFileName("jaguar_boot.rom"))
                .Returns(true);

            Mocker.GetMock<IBiosService>()
                .Setup(b => b.TryGetBiosFile("jaguar_boot.rom", out biosEntry))
                .Returns(true);

            var jaguarCdSeries = new Platform
            {
                Id = 20,
                Title = "Atari Jaguar CD",
                CleanTitle = "atarijaguarcd",
                TitleSlug = "jaguarcd",
                Path = jaguarCdPath
            };

            Mocker.GetMock<IPlatformService>()
                .Setup(s => s.GetAllSeries())
                .Returns(new List<Platform> { jaguarCdSeries });

            var scanned = Subject.Scan(biosDir);

            scanned.Should().ContainSingle();
            scanned[0].Series.Should().BeNull();
        }

        private delegate bool ExtractChdTracksDelegate(string chdPath, string targetDirectory, out string cuePath);

        [Test]
        public void should_verify_tgcd_chd_by_extracting_and_matching_redump_data_track()
        {
            var tgcdDir = Path.Combine(_tempRoot, "NEC TurboGrafx-CD");
            var chdPath = Path.Combine(tgcdDir, "Lords of Thunder (USA).chd");
            Directory.CreateDirectory(tgcdDir);
            File.WriteAllBytes(chdPath, new byte[] { 0x4D, 0x43, 0x6F, 0x6D, 0x70, 0x48, 0x44, 0x00 });

            var track1Bytes = new byte[] { 0x10, 0x20, 0x30, 0x40 };
            var track2Bytes = new byte[] { 0x55, 0x66, 0x77, 0x88, 0x99, 0xAA, 0xBB, 0xCC };

            var tempSeedFile = Path.Combine(_tempRoot, "seed_track2.bin");
            File.WriteAllBytes(tempSeedFile, track2Bytes);
            var expectedTrack2Hashes = UnmanagedDiskScanner.ComputeFileOrArchiveHashes(tempSeedFile);
            var expectedCrc32 = expectedTrack2Hashes["CRC32"];
            var expectedSha1 = expectedTrack2Hashes["SHA-1"];
            var expectedMd5 = expectedTrack2Hashes["MD5"];

            var datEntry = new DatEntry
            {
                GameName = "Lords of Thunder (USA)",
                RomName = "Lords of Thunder (USA) (Track 2).bin",
                Crc32 = expectedCrc32,
                Sha1 = expectedSha1,
                Md5 = expectedMd5
            };

            Mocker.GetMock<IDatCacheService>()
                .Setup(d => d.FindBestMatch(expectedCrc32, expectedMd5, expectedSha1, It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
                .Returns(datEntry);

            Mocker.GetMock<IDatCacheService>()
                .Setup(d => d.FindPlatformByHash(expectedCrc32, expectedSha1, expectedMd5, It.IsAny<string>()))
                .Returns(new DatEntryWithPlatform
                {
                    DatEntry = datEntry,
                    PlatformSlug = "tgcd"
                });

            string capturedExtractDir = null;
            Mocker.GetMock<IDiscCompressionService>()
                .Setup(c => c.ExtractChdTracksForVerification(chdPath, It.IsAny<string>(), out It.Ref<string>.IsAny))
                .Returns(new ExtractChdTracksDelegate((string src, string targetDir, out string cueOut) =>
                {
                    capturedExtractDir = targetDir;
                    Directory.CreateDirectory(targetDir);
                    File.WriteAllBytes(Path.Combine(targetDir, "disc (Track 1).bin"), track1Bytes);
                    File.WriteAllBytes(Path.Combine(targetDir, "disc (Track 2).bin"), track2Bytes);
                    cueOut = Path.Combine(targetDir, "disc.cue");
                    File.WriteAllText(cueOut, string.Join(
                        "\n",
                        "FILE \"disc (Track 1).bin\" BINARY",
                        "  TRACK 01 AUDIO",
                        "    INDEX 01 00:00:00",
                        "FILE \"disc (Track 2).bin\" BINARY",
                        "  TRACK 02 MODE1/2352",
                        "    INDEX 01 00:02:00"));
                    return true;
                }));

            var tgcdSeries = new Platform
            {
                Id = 30,
                CatalogId = 1021,
                Title = "NEC TurboGrafx-CD",
                CleanTitle = "necturbografxcd",
                TitleSlug = "tgcd",
                Path = tgcdDir
            };

            var gameEpisode = new Game
            {
                Id = 301,
                PlatformId = 30,
                RegionNumber = 1,
                GameNumber = 1,
                Title = "Lords of Thunder",
                FinaleType = "Retail (v1.0)"
            };

            Mocker.GetMock<IPlatformService>()
                .Setup(s => s.GetAllSeries())
                .Returns(new List<Platform> { tgcdSeries });

            Mocker.GetMock<IGameService>()
                .Setup(e => e.GetEpisodeBySeries(30))
                .Returns(new List<Game> { gameEpisode });

            var scanned = Subject.Scan(tgcdDir);

            scanned.Should().ContainSingle();
            scanned[0].Series.Should().NotBeNull();
            scanned[0].Series.TitleSlug.Should().Be("tgcd");
            scanned[0].Episodes.Should().ContainSingle(e => e.Id == 301);
            scanned[0].IsHighConfidenceMatch.Should().BeTrue();
            scanned[0].Hashes["CRC32"].Should().Be(expectedCrc32);
            scanned[0].Hashes["ROM_NAME"].Should().Be("Lords of Thunder (USA).chd");
            capturedExtractDir.Should().NotBeNullOrWhiteSpace();
            Directory.Exists(capturedExtractDir).Should().BeFalse();
        }

        [Test]
        public void should_not_lock_chd_file_in_tg16_folder_to_cartridge_platform()
        {
            var importDir = Path.Combine(_tempRoot, "Downloads", "TG16");
            var chdPath = Path.Combine(importDir, "Rondo of Blood (Japan).chd");
            Directory.CreateDirectory(importDir);
            File.WriteAllBytes(chdPath, new byte[1024]);

            var tg16Series = new Platform
            {
                Id = 40,
                Title = "NEC TurboGrafx-16",
                CleanTitle = "necturbografx16",
                TitleSlug = "tg16",
                Path = Path.Combine(_tempRoot, "Library", "NEC TurboGrafx-16")
            };

            Mocker.GetMock<IPlatformService>()
                .Setup(s => s.GetAllSeries())
                .Returns(new List<Platform> { tg16Series });

            var scanned = Subject.Scan(importDir);

            scanned.Should().ContainSingle();
            scanned[0].Series.Should().BeNull();
            scanned[0].IsHighConfidenceMatch.Should().BeFalse();
        }

        [Test]
        public void should_not_create_fake_episode_or_mark_verified_when_download_iso_has_no_dat_match()
        {
            var downloadDir = Path.Combine(_tempRoot, "Downloads");
            var isoPath = Path.Combine(downloadDir, "ROBINSONS_REQUEIM.iso");
            Directory.CreateDirectory(downloadDir);
            File.WriteAllBytes(isoPath, new byte[4096]);

            var jaguarCdSeries = new Platform
            {
                Id = 50,
                CatalogId = 1050,
                Title = "Atari Jaguar CD",
                CleanTitle = "atarijaguarcd",
                TitleSlug = "jaguarcd",
                Path = Path.Combine(_tempRoot, "Library", "Atari Jaguar CD")
            };

            var realEpisode = new Game
            {
                Id = 501,
                PlatformId = 50,
                RegionNumber = 1,
                GameNumber = 1,
                Title = "Robinson's Requiem"
            };

            Mocker.GetMock<IPlatformService>()
                .Setup(s => s.GetAllSeries())
                .Returns(new List<Platform> { jaguarCdSeries });

            Mocker.GetMock<IGameService>()
                .Setup(e => e.GetEpisodeBySeries(50))
                .Returns(new List<Game> { realEpisode });

            var localEpisode = new LocalGame
            {
                Path = isoPath,
                Series = jaguarCdSeries,
                Episodes = new List<Game>()
            };

            Subject.VerifyAndEnrichLocalEpisode(localEpisode);

            localEpisode.Episodes.Should().BeEmpty();
            localEpisode.RomHashVerified.Should().BeFalse();
            Mocker.GetMock<IGameService>()
                .Verify(e => e.InsertMany(It.IsAny<List<Game>>()), Times.Never());
        }

        [Test]
        public void should_mark_rom_hash_verified_true_when_dat_hash_matches()
        {
            var downloadDir = Path.Combine(_tempRoot, "Downloads");
            var romPath = Path.Combine(downloadDir, "ROBINSONS_REQUEIM.iso");
            Directory.CreateDirectory(downloadDir);
            var bytes = new byte[] { 10, 20, 30, 40, 50 };
            File.WriteAllBytes(romPath, bytes);

            var expectedHashes = UnmanagedDiskScanner.ComputeFileOrArchiveHashes(romPath);
            var expectedCrc32 = expectedHashes["CRC32"];
            var expectedMd5 = expectedHashes["MD5"];
            var expectedSha1 = expectedHashes["SHA-1"];

            var jaguarCdSeries = new Platform
            {
                Id = 50,
                CatalogId = 1050,
                Title = "Atari Jaguar CD",
                CleanTitle = "atarijaguarcd",
                TitleSlug = "jaguarcd",
                Path = Path.Combine(_tempRoot, "Library", "Atari Jaguar CD")
            };

            var realEpisode = new Game
            {
                Id = 501,
                PlatformId = 50,
                RegionNumber = 1,
                GameNumber = 1,
                Title = "Robinson's Requiem",
                FinaleType = "Retail (v1.0)"
            };

            var datEntry = new DatEntry
            {
                GameName = "Robinson's Requiem (USA)",
                RomName = "Robinson's Requiem (USA).iso",
                Crc32 = expectedCrc32,
                Md5 = expectedMd5,
                Sha1 = expectedSha1
            };

            Mocker.GetMock<IPlatformService>()
                .Setup(s => s.GetAllSeries())
                .Returns(new List<Platform> { jaguarCdSeries });

            Mocker.GetMock<IGameService>()
                .Setup(e => e.GetEpisodeBySeries(50))
                .Returns(new List<Game> { realEpisode });

            Mocker.GetMock<IDatCacheService>()
                .Setup(d => d.FindBestMatch(expectedCrc32, expectedMd5, expectedSha1, It.IsAny<string>(), "jaguarcd", "Atari Jaguar CD"))
                .Returns(datEntry);

            var localEpisode = new LocalGame
            {
                Path = romPath,
                Series = jaguarCdSeries,
                Episodes = new List<Game>()
            };

            Subject.VerifyAndEnrichLocalEpisode(localEpisode);

            localEpisode.RomHashVerified.Should().BeTrue();
            localEpisode.Episodes.Should().ContainSingle(e => e.Id == 501);
            Mocker.GetMock<IGameService>()
                .Verify(e => e.InsertMany(It.IsAny<List<Game>>()), Times.Never());
        }
        [Test]
        public void should_not_auto_match_episode_by_filename_when_dat_hash_is_missing()
        {
            var nesPath = Path.Combine(_tempRoot, "Nintendo", "NES");
            var romPath = Path.Combine(nesPath, "USA", "Super Mario Bros. (USA).nes");
            Directory.CreateDirectory(Path.GetDirectoryName(romPath));
            File.WriteAllBytes(romPath, new byte[] { 0xDE, 0xAD, 0xBE, 0xEF });

            var nesSeries = new Platform
            {
                Id = 55,
                Title = "Nintendo Entertainment System",
                CleanTitle = "nes",
                TitleSlug = "nes",
                Path = nesPath
            };

            Mocker.GetMock<IPlatformService>()
                .Setup(s => s.GetAllSeries())
                .Returns(new List<Platform> { nesSeries });

            Mocker.GetMock<IGameService>()
                .Setup(e => e.GetEpisodeBySeries(55))
                .Returns(new List<Game>
                {
                    new Game { Id = 5501, PlatformId = 55, RegionNumber = 1, Title = "Super Mario Bros.", FinaleType = "Retail (v1.0)" }
                });

            var scanned = Subject.Scan(nesPath);

            scanned.Should().ContainSingle();
            scanned[0].IsDatHashVerified.Should().BeFalse();
            scanned[0].IsHighConfidenceMatch.Should().BeFalse();
            scanned[0].Episodes.Should().BeEmpty();
        }

        [Test]
        public void should_assign_region_strictly_from_dat_db_and_not_cross_region_match_other_regions_rom()
        {
            var switchPath = Path.Combine(_tempRoot, "Nintendo", "Switch");
            var romPath = Path.Combine(switchPath, "Unlabeled_Title.nsp");
            Directory.CreateDirectory(switchPath);
            var payload = new byte[] { 0x4E, 0x53, 0x50, 0x31 };
            File.WriteAllBytes(romPath, payload);

            using var sha256Algo = System.Security.Cryptography.SHA256.Create();
            using var sha1Algo = System.Security.Cryptography.SHA1.Create();
            using var md5Algo = System.Security.Cryptography.MD5.Create();
            var expectedSha256 = Convert.ToHexString(sha256Algo.ComputeHash(payload)).ToLowerInvariant();
            var expectedSha1 = Convert.ToHexString(sha1Algo.ComputeHash(payload)).ToLowerInvariant();
            var expectedMd5 = Convert.ToHexString(md5Algo.ComputeHash(payload)).ToLowerInvariant();
            var expectedCrc32 = "7c8e5821";

            var switchSeries = new Platform
            {
                Id = 88,
                Title = "Nintendo Switch",
                CleanTitle = "nintendoswitch",
                TitleSlug = "switch",
                Path = switchPath
            };

            // Only a US (1) episode exists initially; the DB verification DAT says this hash is Korea (Other Regions = 4).
            var usEpisode = new Game
            {
                Id = 8801,
                PlatformId = 88,
                RegionNumber = GameCatalogProxy.RegionUsa,
                GameNumber = 1,
                Title = "Regional Exclusive",
                FinaleType = "Retail (v1.0)"
            };

            var datEntry = new DatEntry
            {
                DatFileId = 77,
                GameName = "Regional Exclusive",
                RomName = "Regional Exclusive.nsp",
                Region = "Korea",
                Crc32 = expectedCrc32,
                Md5 = expectedMd5,
                Sha1 = expectedSha1,
                Sha256 = expectedSha256
            };

            Mocker.GetMock<IPlatformService>()
                .Setup(s => s.GetAllSeries())
                .Returns(new List<Platform> { switchSeries });

            Mocker.GetMock<IGameService>()
                .Setup(e => e.GetEpisodeBySeries(88))
                .Returns(new List<Game> { usEpisode });

            Mocker.GetMock<IDatCacheService>()
                .Setup(d => d.FindBestMatch(It.IsAny<string>(), expectedMd5, expectedSha1, expectedSha256, "switch", "Nintendo Switch"))
                .Returns(datEntry);

            Mocker.GetMock<IDatCacheService>()
                .Setup(d => d.FindPlatformByHash(It.IsAny<string>(), expectedSha1, expectedMd5, expectedSha256))
                .Returns(new DatEntryWithPlatform
                {
                    DatEntry = datEntry,
                    DatFile = new DatFile { Id = 77, Name = "Nintendo - Nintendo Switch (No-Intro)", Category = "No-Intro" },
                    PlatformSlug = "switch"
                });

            Mocker.GetMock<IDatCacheService>()
                .Setup(d => d.GetDatFileById(77))
                .Returns(new DatFile { Id = 77, Name = "Nintendo - Nintendo Switch (No-Intro)", Category = "No-Intro" });

            var localEpisode = new LocalGame
            {
                Path = romPath,
                Series = switchSeries,
                Episodes = new List<Game>()
            };

            Subject.VerifyAndEnrichLocalEpisode(localEpisode);

            localEpisode.RomHashVerified.Should().BeTrue();
            localEpisode.Episodes.Should().BeEmpty();

            var scanned = Subject.Scan(switchPath);
            scanned.Should().ContainSingle();
            scanned[0].IsDatHashVerified.Should().BeTrue();
            scanned[0].RegionNumber.Should().Be(GameCatalogProxy.RegionOtherRegions);
            Mocker.GetMock<IGameService>()
                .Verify(e => e.InsertMany(It.Is<List<Game>>(l => l.Count == 1 && l[0].RegionNumber == GameCatalogProxy.RegionOtherRegions)), Times.Once());
        }

        [Test]
        public void should_compute_and_verify_hashes_for_neogeo_split_chip_zip()
        {
            var neogeoDir = Path.Combine(_tempRoot, "NeoGeo");
            Directory.CreateDirectory(neogeoDir);
            var zipPath = Path.Combine(neogeoDir, "Metal Slug X (mslugx).zip");

            var p1Bytes = new byte[] { 0x11, 0x22, 0x33, 0x44, 0x55 };
            var s1Bytes = new byte[] { 0x66, 0x77, 0x88, 0x99 };

            using (var archive = ZipFile.Open(zipPath, ZipArchiveMode.Create))
            {
                var p1Entry = archive.CreateEntry("250-p1.p1");
                using (var s = p1Entry.Open())
                {
                    s.Write(p1Bytes, 0, p1Bytes.Length);
                }

                var s1Entry = archive.CreateEntry("250-s1.s1");
                using (var s = s1Entry.Open())
                {
                    s.Write(s1Bytes, 0, s1Bytes.Length);
                }
            }

            var p1Temp = Path.Combine(neogeoDir, "250-p1.p1");
            File.WriteAllBytes(p1Temp, p1Bytes);
            var rawP1Hashes = UnmanagedDiskScanner.ComputeFileOrArchiveHashes(p1Temp);
            File.Delete(p1Temp);

            var expectedCrc32 = rawP1Hashes["CRC32"];
            var expectedMd5 = rawP1Hashes["MD5"];
            var expectedSha1 = rawP1Hashes["SHA-1"];
            var expectedSha256 = rawP1Hashes["SHA-256"];

            var computedHashes = UnmanagedDiskScanner.ComputeFileOrArchiveHashes(zipPath, new[] { ".zip" });
            computedHashes.Should().ContainKey("CRC32");
            computedHashes["CRC32"].Should().Be(expectedCrc32);
            computedHashes["SHA-1"].Should().Be(expectedSha1);
            computedHashes["ROM_NAME"].Should().Be("250-p1.p1");

            var neogeoSeries = new Platform
            {
                Id = 90,
                CatalogId = 1090,
                Title = "SNK Neo Geo",
                CleanTitle = "neogeo",
                TitleSlug = "neogeo",
                Path = neogeoDir
            };

            var game = new Game
            {
                Id = 901,
                PlatformId = 90,
                RegionNumber = GameCatalogProxy.RegionOtherRegions,
                GameNumber = 1,
                Title = "Metal Slug X",
                FinaleType = "Retail (v1.0)"
            };

            var datEntry = new DatEntry
            {
                DatFileId = 91,
                GameName = "mslugx",
                RomName = "250-p1.p1",
                Crc32 = expectedCrc32,
                Md5 = expectedMd5,
                Sha1 = expectedSha1,
                Sha256 = expectedSha256
            };

            Mocker.GetMock<IPlatformService>()
                .Setup(s => s.GetAllSeries())
                .Returns(new List<Platform> { neogeoSeries });
            Mocker.GetMock<IGameService>()
                .Setup(e => e.GetEpisodeBySeries(90))
                .Returns(new List<Game> { game });
            Mocker.GetMock<IDatCacheService>()
                .Setup(d => d.FindBestMatch(expectedCrc32, expectedMd5, expectedSha1, expectedSha256, "neogeo", "SNK Neo Geo"))
                .Returns(datEntry);
            Mocker.GetMock<IDatCacheService>()
                .Setup(d => d.GetDatFileById(91))
                .Returns(new DatFile { Id = 91, Name = "FBNeo (Neo Geo)", Category = "FBNeo" });

            var localEpisode = new LocalGame
            {
                Path = zipPath,
                Series = neogeoSeries,
                Episodes = new List<Game>()
            };

            Subject.VerifyAndEnrichLocalEpisode(localEpisode);

            localEpisode.RomHashVerified.Should().BeTrue();
            localEpisode.RomHashes["ROM_NAME"].Should().Be("250-p1.p1");
        }

        [Test]
        public void should_scan_loose_genesis_md_rom_and_skip_markdown_readme()
        {
            var megaDir = Path.Combine(_tempRoot, "Mega EverDrive", "1 USA - A-M");
            Directory.CreateDirectory(megaDir);
            var romPath = Path.Combine(megaDir, "Sonic the Hedgehog (USA).md");
            var readmePath = Path.Combine(megaDir, "README.md");

            var romBytes = new byte[] { 0x53, 0x45, 0x47, 0x41, 0x20, 0x4D, 0x45, 0x47, 0x41 };
            File.WriteAllBytes(romPath, romBytes);
            File.WriteAllText(readmePath, "# Mega EverDrive Pack");

            var genesisSeries = new Platform
            {
                Id = 92,
                CatalogId = 1092,
                Title = "Sega Genesis",
                CleanTitle = "segagenesis",
                TitleSlug = "genesis",
                Path = megaDir
            };

            Mocker.GetMock<IPlatformCatalogService>()
                .Setup(s => s.GetAll())
                .Returns(new List<PlatformDefinition>
                {
                    new PlatformDefinition
                    {
                        Slug = "genesis",
                        Name = "Sega Genesis",
                        RomFileExtensions = new List<string> { ".md", ".gen", ".bin" }
                    }
                });

            Mocker.GetMock<IPlatformService>()
                .Setup(s => s.GetAllSeries())
                .Returns(new List<Platform> { genesisSeries });

            var results = Subject.Scan(megaDir);

            results.Should().ContainSingle();
            results[0].Path.Should().Be(romPath);
            results[0].Series.Should().NotBeNull();
            results[0].Series.TitleSlug.Should().Be("genesis");
            results[0].Hashes.Should().ContainKey("CRC32");
            results[0].Hashes.Should().ContainKey("SHA-1");
            results[0].Hashes.Should().ContainKey("MD5");
            results[0].Hashes.Should().ContainKey("SHA-256");
        }

        [Test]
        public void should_compute_and_verify_hashes_for_genesis_md_inside_zip_with_readme()
        {
            var megaDir = Path.Combine(_tempRoot, "Mega EverDrive");
            Directory.CreateDirectory(megaDir);
            var zipPath = Path.Combine(megaDir, "Streets of Rage 2 (USA).zip");

            var romBytes = new byte[] { 0x10, 0x20, 0x30, 0x40, 0x50, 0x60 };
            var readmeBytes = System.Text.Encoding.UTF8.GetBytes("# HTGDB Genesis Pack");

            using (var archive = ZipFile.Open(zipPath, ZipArchiveMode.Create))
            {
                var readmeEntry = archive.CreateEntry("README.md");
                using (var s = readmeEntry.Open())
                {
                    s.Write(readmeBytes, 0, readmeBytes.Length);
                }

                var romEntry = archive.CreateEntry("Streets of Rage 2 (USA).md");
                using (var s = romEntry.Open())
                {
                    s.Write(romBytes, 0, romBytes.Length);
                }
            }

            var rawRomTemp = Path.Combine(megaDir, "Streets of Rage 2 (USA).md");
            File.WriteAllBytes(rawRomTemp, romBytes);
            var rawRomHashes = UnmanagedDiskScanner.ComputeFileOrArchiveHashes(rawRomTemp);
            File.Delete(rawRomTemp);

            var expectedCrc32 = rawRomHashes["CRC32"];
            var expectedMd5 = rawRomHashes["MD5"];
            var expectedSha1 = rawRomHashes["SHA-1"];
            var expectedSha256 = rawRomHashes["SHA-256"];

            var computedHashes = UnmanagedDiskScanner.ComputeFileOrArchiveHashes(zipPath, new[] { ".zip", ".md", ".gen", ".bin" });
            computedHashes.Should().ContainKey("CRC32");
            computedHashes["CRC32"].Should().Be(expectedCrc32);
            computedHashes["SHA-1"].Should().Be(expectedSha1);
            computedHashes["ROM_NAME"].Should().Be("Streets of Rage 2 (USA).md");

            var genesisSeries = new Platform
            {
                Id = 93,
                CatalogId = 1093,
                Title = "Sega Genesis",
                CleanTitle = "segagenesis",
                TitleSlug = "genesis",
                Path = megaDir
            };

            var game = new Game
            {
                Id = 931,
                PlatformId = 93,
                RegionNumber = GameCatalogProxy.RegionUsa,
                GameNumber = 1,
                Title = "Streets of Rage 2",
                FinaleType = "Retail (v1.0)"
            };

            var datEntry = new DatEntry
            {
                DatFileId = 94,
                GameName = "Streets of Rage 2 (USA)",
                RomName = "Streets of Rage 2 (USA).md",
                Crc32 = expectedCrc32,
                Md5 = expectedMd5,
                Sha1 = expectedSha1,
                Sha256 = expectedSha256
            };

            Mocker.GetMock<IPlatformService>()
                .Setup(s => s.GetAllSeries())
                .Returns(new List<Platform> { genesisSeries });
            Mocker.GetMock<IGameService>()
                .Setup(e => e.GetEpisodeBySeries(93))
                .Returns(new List<Game> { game });
            Mocker.GetMock<IDatCacheService>()
                .Setup(d => d.FindBestMatch(expectedCrc32, expectedMd5, expectedSha1, expectedSha256, "genesis", "Sega Genesis"))
                .Returns(datEntry);
            Mocker.GetMock<IDatCacheService>()
                .Setup(d => d.GetDatFileById(94))
                .Returns(new DatFile { Id = 94, Name = "Mega EverDrive SMDB", Category = "SmokeMonster SMDB" });

            var localEpisode = new LocalGame
            {
                Path = zipPath,
                Series = genesisSeries,
                Episodes = new List<Game>()
            };

            Subject.VerifyAndEnrichLocalEpisode(localEpisode);

            localEpisode.RomHashVerified.Should().BeTrue();
            localEpisode.RomHashes["ROM_NAME"].Should().Be("Streets of Rage 2 (USA).md");
        }

        [Test]
        public void should_skip_sha256_on_optical_disc_images_and_compute_it_on_cartridge_roms()
        {
            UnmanagedDiskScanner.ClearFileHashCache();
            var tempDir = Path.Combine(Path.GetTempPath(), $"controllarr_sha256_skip_{Guid.NewGuid():N}");
            Directory.CreateDirectory(tempDir);

            try
            {
                var isoPath = Path.Combine(tempDir, "Game (USA).iso");
                var sfcPath = Path.Combine(tempDir, "Game (USA).sfc");
                File.WriteAllBytes(isoPath, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });
                File.WriteAllBytes(sfcPath, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });

                var isoHashes = UnmanagedDiskScanner.ComputeFileOrArchiveHashes(isoPath);
                var sfcHashes = UnmanagedDiskScanner.ComputeFileOrArchiveHashes(sfcPath);

                isoHashes.Should().ContainKeys("CRC32", "MD5", "SHA-1");
                isoHashes.Should().NotContainKey("SHA-256");

                sfcHashes.Should().ContainKeys("CRC32", "MD5", "SHA-1", "SHA-256");
            }
            finally
            {
                UnmanagedDiskScanner.ClearFileHashCache();
                if (Directory.Exists(tempDir))
                {
                    Directory.Delete(tempDir, true);
                }
            }
        }

        [Test]
        public void should_cache_file_hashes_and_invalidate_when_file_changes()
        {
            UnmanagedDiskScanner.ClearFileHashCache();
            var tempDir = Path.Combine(Path.GetTempPath(), $"controllarr_hash_cache_{Guid.NewGuid():N}");
            Directory.CreateDirectory(tempDir);

            try
            {
                var romPath = Path.Combine(tempDir, "Test (USA).sfc");
                File.WriteAllBytes(romPath, new byte[] { 10, 20, 30, 40 });

                var firstHashes = UnmanagedDiskScanner.ComputeFileOrArchiveHashes(romPath);
                var secondHashes = UnmanagedDiskScanner.ComputeFileOrArchiveHashes(romPath);

                secondHashes["SHA-1"].Should().Be(firstHashes["SHA-1"]);
                secondHashes["CRC32"].Should().Be(firstHashes["CRC32"]);

                File.WriteAllBytes(romPath, new byte[] { 50, 60, 70, 80, 90 });
                File.SetLastWriteTimeUtc(romPath, DateTime.UtcNow.AddSeconds(5));

                var updatedHashes = UnmanagedDiskScanner.ComputeFileOrArchiveHashes(romPath);
                updatedHashes["SHA-1"].Should().NotBe(firstHashes["SHA-1"]);
            }
            finally
            {
                UnmanagedDiskScanner.ClearFileHashCache();
                if (Directory.Exists(tempDir))
                {
                    Directory.Delete(tempDir, true);
                }
            }
        }

        [Test]
        public void should_precompute_hashes_in_parallel_for_multiple_compatible_roms()
        {
            UnmanagedDiskScanner.ClearFileHashCache();
            var tempDir = Path.Combine(Path.GetTempPath(), $"controllarr_precompute_{Guid.NewGuid():N}");
            Directory.CreateDirectory(tempDir);

            try
            {
                var rom1 = Path.Combine(tempDir, "Game One (USA).sfc");
                var rom2 = Path.Combine(tempDir, "Game Two (USA).sfc");
                File.WriteAllBytes(rom1, new byte[] { 1, 2, 3, 4 });
                File.WriteAllBytes(rom2, new byte[] { 5, 6, 7, 8 });

                var snesSeries = new Platform { Id = 1, Title = "Super Nintendo Entertainment System", TitleSlug = "snes" };
                Subject.PrecomputeHashes(new List<string> { rom1, rom2 }, snesSeries);

                var h1 = UnmanagedDiskScanner.ComputeFileOrArchiveHashes(rom1);
                var h2 = UnmanagedDiskScanner.ComputeFileOrArchiveHashes(rom2);

                h1.Should().ContainKey("CRC32");
                h2.Should().ContainKey("CRC32");
                h1["CRC32"].Should().NotBe(h2["CRC32"]);
            }
            finally
            {
                UnmanagedDiskScanner.ClearFileHashCache();
                if (Directory.Exists(tempDir))
                {
                    Directory.Delete(tempDir, true);
                }
            }
        }

        [Test]
        public void should_accept_wad_for_wiiware_and_all_configured_verifiable_platform_extensions()
        {
            var expectedExtensions = new[]
            {
                ".wad", ".xiso", ".min", ".chf", ".cpr", ".st", ".st2", ".sv", ".tgc", ".o2",
                ".pc2", ".raw", ".rom", ".sc", ".sf", ".sf7", ".gam", ".fxe", ".gxb", ".hex", ".arduboy"
            };

            foreach (var ext in expectedExtensions)
            {
                Controllarr.Core.MediaFiles.MediaFileExtensions.Extensions.Should().Contain(ext);
                Controllarr.Core.MediaFiles.MediaFileExtensions.RomExtensions.Should().Contain(ext);
            }

            Controllarr.Core.Parser.PlatformCompatibilityValidator.IsLocalFileCompatible("World of Goo (USA).wad", "wiiware", "Nintendo WiiWare").Should().BeTrue();
            Controllarr.Core.Parser.PlatformCompatibilityValidator.IsLocalFileCompatible("World of Goo (USA).wad", "snes", "Super Nintendo Entertainment System").Should().BeFalse();

            UnmanagedDiskScanner.ClearFileHashCache();
            var tempDir = Path.Combine(Path.GetTempPath(), $"controllarr_wad_hash_{Guid.NewGuid():N}");
            Directory.CreateDirectory(tempDir);

            try
            {
                var wadPath = Path.Combine(tempDir, "World of Goo (USA).wad");
                File.WriteAllBytes(wadPath, new byte[] { 0x00, 0x01, 0x02, 0x03, 0x49, 0x73, 0x00, 0x00 });

                var hashes = UnmanagedDiskScanner.ComputeFileOrArchiveHashes(wadPath);
                hashes.Should().ContainKeys("CRC32", "MD5", "SHA-1", "SHA-256");
            }
            finally
            {
                UnmanagedDiskScanner.ClearFileHashCache();
                if (Directory.Exists(tempDir))
                {
                    Directory.Delete(tempDir, true);
                }
            }
        }

        [Test]
        public void should_persist_and_reload_file_hash_cache_across_restarts()
        {
            var tempDir = Path.Combine(Path.GetTempPath(), $"controllarr_persist_hash_{Guid.NewGuid():N}");
            Directory.CreateDirectory(tempDir);
            var cacheFile = Path.Combine(tempDir, "file_hash_cache.json");

            try
            {
                UnmanagedDiskScanner.ClearFileHashCache();
                UnmanagedDiskScanner.ConfigureFileHashCachePath(cacheFile);

                var isoPath = Path.Combine(tempDir, "Sonic Adventure (USA).iso");
                File.WriteAllBytes(isoPath, new byte[] { 11, 22, 33, 44, 55, 66 });

                var computed = UnmanagedDiskScanner.ComputeFileOrArchiveHashes(isoPath);
                UnmanagedDiskScanner.FlushFileHashCache();
                File.Exists(cacheFile).Should().BeTrue();

                UnmanagedDiskScanner.ReloadFileHashCacheForTests();
                var reloaded = UnmanagedDiskScanner.ComputeFileOrArchiveHashes(isoPath);

                reloaded["CRC32"].Should().Be(computed["CRC32"]);
                reloaded["SHA-1"].Should().Be(computed["SHA-1"]);
            }
            finally
            {
                UnmanagedDiskScanner.ClearFileHashCache();
                UnmanagedDiskScanner.ConfigureFileHashCachePath(null);
                if (Directory.Exists(tempDir))
                {
                    Directory.Delete(tempDir, true);
                }
            }
        }

        [Test]
        public void should_ignore_stale_hashless_chd_file_hash_cache_entry_and_not_persist_hashless_chd()
        {
            var tempDir = Path.Combine(Path.GetTempPath(), $"controllarr_chd_poison_{Guid.NewGuid():N}");
            Directory.CreateDirectory(tempDir);

            try
            {
                UnmanagedDiskScanner.ClearFileHashCache();

                var chdPath = Path.Combine(tempDir, "Einhander (USA).chd");
                File.WriteAllBytes(chdPath, new byte[] { 0x4D, 0x43, 0x6F, 0x6D, 0x70, 0x48, 0x44, 0x00 });
                var info = new FileInfo(chdPath);

                FileHashCacheStore.Set(
                    chdPath,
                    info.Length,
                    info.LastWriteTimeUtc.Ticks,
                    includedSha256: false,
                    new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                    {
                        ["INNER_TRACKS_HASHED"] = "true"
                    });

                var datCacheMock = new Mock<IDatCacheService>();
                var chdCacheMock = new Mock<IChdCacheService>();
                chdCacheMock
                    .Setup(c => c.IsUnverifiedChdUnchanged(chdPath, info.Length, info.LastWriteTimeUtc.Ticks))
                    .Returns(false);

                var trackBytes = new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 };
                var discMock = new Mock<IDiscCompressionService>();
                discMock
                    .Setup(c => c.ExtractChdTracksForVerification(It.IsAny<string>(), It.IsAny<string>(), out It.Ref<string>.IsAny))
                    .Returns(new ExtractChdTracksDelegate((string src, string targetDir, out string cueOut) =>
                    {
                        Directory.CreateDirectory(targetDir);
                        File.WriteAllBytes(Path.Combine(targetDir, "disc (Track 1).bin"), trackBytes);
                        cueOut = Path.Combine(targetDir, "disc.cue");
                        File.WriteAllText(cueOut, "FILE \"disc (Track 1).bin\" BINARY\n  TRACK 01 MODE2/2352\n    INDEX 01 00:00:00");
                        return true;
                    }));

                var hashes = UnmanagedDiskScanner.ComputeFileOrArchiveHashes(
                    chdPath,
                    null,
                    datCacheMock.Object,
                    null,
                    discMock.Object,
                    FileHashCacheStore.DefaultInstance,
                    chdCacheMock.Object);

                discMock.Verify(c => c.ExtractChdTracksForVerification(chdPath, It.IsAny<string>(), out It.Ref<string>.IsAny), Times.Once());
                hashes.Should().NotContainKey("CRC32");

                // Unverified CHD should not overwrite FileHashCache with a hashless INNER_TRACKS_HASHED entry
                var chdPath2 = Path.Combine(tempDir, "Unverified (USA).chd");
                File.WriteAllBytes(chdPath2, new byte[] { 0x4D, 0x43, 0x6F, 0x6D, 0x70, 0x48, 0x44, 0x00 });
                var info2 = new FileInfo(chdPath2);
                UnmanagedDiskScanner.ClearFileHashCache();

                UnmanagedDiskScanner.ComputeFileOrArchiveHashes(
                    chdPath2,
                    null,
                    datCacheMock.Object,
                    null,
                    discMock.Object,
                    FileHashCacheStore.DefaultInstance,
                    chdCacheMock.Object);

                FileHashCacheStore.TryGet(chdPath2, info2.Length, info2.LastWriteTimeUtc.Ticks, requireSha256: false, out _).Should().BeFalse();
            }
            finally
            {
                UnmanagedDiskScanner.ClearFileHashCache();
                if (Directory.Exists(tempDir))
                {
                    Directory.Delete(tempDir, true);
                }
            }
        }

        [Test]
        public void should_treat_sharpcompress_index_out_of_range_as_corrupt_archive_exception()
        {
            var sharpCompressException = new IndexOutOfRangeException("Index was outside the bounds of the array.")
            {
                Source = "SharpCompress"
            };

            var unrelatedException = new IndexOutOfRangeException("Index was outside the bounds of the array.")
            {
                Source = "Controllarr.Core"
            };

            UnmanagedDiskScanner.IsCorruptArchiveException(sharpCompressException).Should().BeTrue();
            UnmanagedDiskScanner.IsCorruptArchiveException(unrelatedException).Should().BeFalse();
        }
    }
}
