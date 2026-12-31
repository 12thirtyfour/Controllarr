using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using Controllarr.Common.Disk;
using Controllarr.Common.EnvironmentInfo;
using Controllarr.Core.Dat;
using Controllarr.Core.MediaFiles;
using Controllarr.Core.MediaFiles.Intake;
using Controllarr.Core.MediaFiles.LibraryImport;
using Controllarr.Core.MediaFiles.Triage;
using Controllarr.Core.Platforms;
using Controllarr.Core.Test.Framework;
using FluentAssertions;
using Moq;
using NUnit.Framework;

namespace Controllarr.Core.Test.MediaFiles.TriageTests
{
    [TestFixture]
    public class LibraryTriageServiceFixture : CoreTest<LibraryTriageService>
    {
        private string _tempDir;
        private string _gbDir;
        private string _gbcDir;
        private string _appDataDir;
        private Platform _gbPlatform;
        private Platform _gbcPlatform;

        [SetUp]
        public void Setup()
        {
            _tempDir = Path.Combine(Path.GetTempPath(), "controllarr_triage_test_" + Guid.NewGuid().ToString("N"));
            _gbDir = Path.Combine(_tempDir, "gb");
            _gbcDir = Path.Combine(_tempDir, "gbc");
            _appDataDir = Path.Combine(_tempDir, "appdata");
            Directory.CreateDirectory(_gbDir);
            Directory.CreateDirectory(_gbcDir);
            Directory.CreateDirectory(_appDataDir);

            _gbPlatform = new Platform { Id = 1, Title = "Nintendo Game Boy", TitleSlug = "gb", Path = _gbDir };
            _gbcPlatform = new Platform { Id = 2, Title = "Nintendo Game Boy Color", TitleSlug = "gbc", Path = _gbcDir };

            Mocker.GetMock<IPlatformService>()
                .Setup(s => s.GetSeries(1))
                .Returns(_gbPlatform);
            Mocker.GetMock<IPlatformService>()
                .Setup(s => s.GetSeries(2))
                .Returns(_gbcPlatform);
            Mocker.GetMock<IPlatformService>()
                .Setup(s => s.GetAllSeries())
                .Returns(new List<Platform> { _gbPlatform, _gbcPlatform });

            Mocker.GetMock<IAppFolderInfo>()
                .Setup(a => a.AppDataFolder)
                .Returns(_appDataDir);

            Mocker.GetMock<IMediaFileService>()
                .Setup(m => m.GetFilesBySeries(It.IsAny<int>()))
                .Returns(new List<RomFile>());

            Mocker.GetMock<IDiskProvider>()
                .Setup(d => d.FolderExists(It.IsAny<string>()))
                .Returns((string p) => Directory.Exists(p));
            Mocker.GetMock<IDiskProvider>()
                .Setup(d => d.FileExists(It.IsAny<string>()))
                .Returns((string p) => File.Exists(p));
            Mocker.GetMock<IDiskProvider>()
                .Setup(d => d.GetFiles(It.IsAny<string>(), true))
                .Returns((string p, bool _) => Directory.GetFiles(p, "*", SearchOption.AllDirectories));
            Mocker.GetMock<IDiskProvider>()
                .Setup(d => d.GetFileSize(It.IsAny<string>()))
                .Returns((string p) => new FileInfo(p).Length);
            Mocker.GetMock<IDiskProvider>()
                .Setup(d => d.OpenReadStream(It.IsAny<string>()))
                .Returns((string p) => File.OpenRead(p));
            Mocker.GetMock<IDiskProvider>()
                .Setup(d => d.CreateFolder(It.IsAny<string>()))
                .Callback((string p) => Directory.CreateDirectory(p));
            Mocker.GetMock<IDiskProvider>()
                .Setup(d => d.MoveFile(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<bool>()))
                .Callback((string src, string dst, bool _) => File.Move(src, dst));
            Mocker.GetMock<IDiskProvider>()
                .Setup(d => d.DeleteFile(It.IsAny<string>()))
                .Callback((string p) => File.Delete(p));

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
        public void should_classify_duplicate_misfiled_unverified_and_corrupt_files()
        {
            var unverifiedPath = Path.Combine(_gbDir, "Unknown Hack.gb");
            File.WriteAllBytes(unverifiedPath, Encoding.UTF8.GetBytes("UNVERIFIED_ROM_DATA_123"));

            var dupPath1 = Path.Combine(_gbDir, "Clone A.gb");
            var dupPath2 = Path.Combine(_gbDir, "Clone B.gb");
            var dupBytes = Encoding.UTF8.GetBytes("DUPLICATE_ROM_PAYLOAD_999");
            File.WriteAllBytes(dupPath1, dupBytes);
            File.WriteAllBytes(dupPath2, dupBytes);

            var misfiledPath = Path.Combine(_gbDir, "Pokemon Crystal.gbc");
            var misfiledBytes = Encoding.UTF8.GetBytes("MISFILED_GBC_ROM");
            File.WriteAllBytes(misfiledPath, misfiledBytes);

            var corruptZipPath = Path.Combine(_gbDir, "Broken.zip");
            File.WriteAllBytes(corruptZipPath, Encoding.UTF8.GetBytes("NOT_A_VALID_ZIP_ARCHIVE"));

            Mocker.GetMock<IDatCacheService>()
                .Setup(d => d.FindPlatformByHash(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
                .Returns((string crc, string sha1, string _, string __, string preferredSlug) =>
                {
                    if (crc != null && Path.GetFileName(misfiledPath) == "Pokemon Crystal.gbc")
                    {
                        // Match only the hash of misfiledBytes by checking against a known precomputed check
                        var expectedSha1 = Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(misfiledBytes)).ToLowerInvariant();
                        if (string.Equals(sha1, expectedSha1, StringComparison.OrdinalIgnoreCase))
                        {
                            return new DatEntryWithPlatform
                            {
                                PlatformSlug = "gbc",
                                DatEntry = new DatEntry { GameName = "Pokemon - Crystal Version (USA)" }
                            };
                        }
                    }

                    return null;
                });

            var result = Subject.ScanPlatform(1);

            result.TotalUnmappedCount.Should().Be(5);
            result.CorruptCount.Should().Be(1);
            result.DuplicateCount.Should().Be(1);
            result.MisfiledCount.Should().Be(1);
            result.UnverifiedCount.Should().Be(2);

            var misfiledItem = result.Items.Find(i => i.FilePath == misfiledPath);
            misfiledItem.Should().NotBeNull();
            misfiledItem.Category.Should().Be(LibraryTriageCategory.Misfiled);
            misfiledItem.SuggestedPlatformId.Should().Be(2);
            misfiledItem.SuggestedPlatformSlug.Should().Be("gbc");

            var dupItem = result.Items.Find(i => i.Category == LibraryTriageCategory.Duplicate);
            dupItem.Should().NotBeNull();
            result.ReclaimableBytes.Should().Be(dupBytes.Length + new FileInfo(corruptZipPath).Length);
        }

        [Test]
        public void should_skip_non_rom_subdirectories_and_tracked_files()
        {
            var trackedPath = Path.Combine(_gbDir, "Tetris.zip");
            using (var archive = ZipFile.Open(trackedPath, ZipArchiveMode.Create))
            {
                var entry = archive.CreateEntry("Tetris.gb");
                using var s = entry.Open();
                s.Write(Encoding.UTF8.GetBytes("TETRIS_ROM"));
            }

            var mediaDir = Path.Combine(_gbDir, "media", "box2d");
            Directory.CreateDirectory(mediaDir);
            File.WriteAllBytes(Path.Combine(mediaDir, "Tetris.png"), new byte[] { 1, 2, 3 });

            Mocker.GetMock<IMediaFileService>()
                .Setup(m => m.GetFilesBySeries(1))
                .Returns(new List<RomFile> { new RomFile { Id = 10, PlatformId = 1, Path = trackedPath, RelativePath = "Tetris.zip" } });

            var result = Subject.ScanPlatform(1);

            result.TotalUnmappedCount.Should().Be(0);
            result.Items.Should().BeEmpty();
        }

        [Test]
        public void should_move_misfiled_files_and_ignore_and_delete_safely()
        {
            var misfiledPath = Path.Combine(_gbDir, "GameColor.gbc");
            File.WriteAllBytes(misfiledPath, Encoding.UTF8.GetBytes("GBC_BYTES"));

            var unverifiedPath = Path.Combine(_gbDir, "Hack.gb");
            File.WriteAllBytes(unverifiedPath, Encoding.UTF8.GetBytes("HACK_BYTES"));

            var outsidePath = Path.Combine(_tempDir, "outside.gb");
            File.WriteAllBytes(outsidePath, Encoding.UTF8.GetBytes("OUTSIDE"));

            var moveResult = Subject.MoveFilesToPlatform(1, 2, new List<string> { misfiledPath, outsidePath });
            moveResult.ProcessedCount.Should().Be(1);
            moveResult.SkippedCount.Should().Be(1);
            File.Exists(misfiledPath).Should().BeFalse();
            File.Exists(Path.Combine(_gbcDir, "GameColor.gbc")).Should().BeTrue();
            File.Exists(outsidePath).Should().BeTrue();

            var ignoreResult = Subject.SetIgnored(1, new List<string> { unverifiedPath }, true);
            ignoreResult.ProcessedCount.Should().Be(1);

            var scanExcluded = Subject.ScanPlatform(1, includeIgnored: false);
            scanExcluded.IgnoredCount.Should().Be(1);
            scanExcluded.TotalUnmappedCount.Should().Be(0);

            var scanIncluded = Subject.ScanPlatform(1, includeIgnored: true);
            scanIncluded.TotalUnmappedCount.Should().Be(1);
            scanIncluded.Items[0].IsIgnored.Should().BeTrue();

            var deleteResult = Subject.DeleteFiles(1, new List<string> { unverifiedPath, outsidePath });
            deleteResult.ProcessedCount.Should().Be(1);
            deleteResult.SkippedCount.Should().Be(1);
            File.Exists(unverifiedPath).Should().BeFalse();
            File.Exists(outsidePath).Should().BeTrue();
        }

        [Test]
        public void should_skip_unmapped_file_that_disappears_mid_scan()
        {
            var vanishedPath = Path.Combine(_gbDir, "Vanished.gb");
            var remainingPath = Path.Combine(_gbDir, "Remaining.gb");
            File.WriteAllBytes(vanishedPath, Encoding.UTF8.GetBytes("VANISHED"));
            File.WriteAllBytes(remainingPath, Encoding.UTF8.GetBytes("REMAINING"));

            Mocker.GetMock<IDiskProvider>()
                .Setup(d => d.GetFileSize(vanishedPath))
                .Throws(new FileNotFoundException("File doesn't exist", vanishedPath));

            var result = Subject.ScanPlatform(1, includeIgnored: false);

            result.TotalUnmappedCount.Should().Be(1);
            result.Items.Should().ContainSingle(i => i.FilePath == remainingPath);
        }

        [Test]
        public void should_aggregate_global_triage_summary_and_invalidate_cache_on_change()
        {
            var misfiledPath = Path.Combine(_gbDir, "GameColor.gbc");
            var misfiledBytes = Encoding.UTF8.GetBytes("GBC_BYTES");
            File.WriteAllBytes(misfiledPath, misfiledBytes);

            Mocker.GetMock<IDatCacheService>()
                .Setup(d => d.FindPlatformByHash(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
                .Returns(new DatEntryWithPlatform
                {
                    PlatformSlug = "gbc",
                    DatEntry = new DatEntry { GameName = "Game Color (USA)" }
                });

            var initialSummary = Subject.GetGlobalSummary();
            initialSummary.ScannedPlatforms.Should().Be(2);
            initialSummary.MisfiledCount.Should().Be(1);
            initialSummary.Platforms.Should().ContainSingle(p => p.PlatformId == 1 && p.MisfiledCount == 1);

            // Delete should invalidate the cached summary
            Subject.DeleteFiles(1, new List<string> { misfiledPath });

            var refreshedSummary = Subject.GetGlobalSummary();
            refreshedSummary.MisfiledCount.Should().Be(0);
            refreshedSummary.Platforms.Should().BeEmpty();
        }

        [Test]
        public void should_not_flag_64dd_file_as_misfiled_to_n64_when_resolved_to_64dd()
        {
            var ddRoot = Path.Combine(_tempDir, "64dd");
            var n64Root = Path.Combine(_tempDir, "n64");
            Directory.CreateDirectory(ddRoot);
            Directory.CreateDirectory(n64Root);

            var ddPlatform = new Platform
            {
                Id = 10,
                Title = "Nintendo 64DD",
                TitleSlug = "64dd",
                Path = ddRoot
            };
            var n64Platform = new Platform
            {
                Id = 11,
                Title = "Nintendo 64",
                TitleSlug = "n64",
                Path = n64Root
            };

            Mocker.GetMock<IPlatformService>()
                .Setup(s => s.GetSeries(10))
                .Returns(ddPlatform);
            Mocker.GetMock<IPlatformService>()
                .Setup(s => s.GetSeries(11))
                .Returns(n64Platform);
            Mocker.GetMock<IPlatformService>()
                .Setup(s => s.GetAllSeries())
                .Returns(new List<Platform> { ddPlatform, n64Platform });

            var ddFile = Path.Combine(ddRoot, "Doshin The Giant 1 (J) v1.1 Zoinkity.z64");
            File.WriteAllBytes(ddFile, new byte[] { 10, 20, 30, 40, 50 });

            Mocker.GetMock<IDatCacheService>()
                .Setup(d => d.FindPlatformByHash(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), "64dd"))
                .Returns(new DatEntryWithPlatform
                {
                    PlatformSlug = "64dd",
                    DatEntry = new DatEntry { GameName = "Doshin The Giant 1 (J) v1.1 Zoinkity" }
                });

            var scan = Subject.ScanPlatform(10, includeIgnored: true);
            scan.Items.Should().ContainSingle();
            scan.Items[0].Category.Should().Be(LibraryTriageCategory.Unverified);
            scan.Items[0].SuggestedPlatformSlug.Should().BeNull();
        }

        [Test]
        public void should_flag_64dd_file_sitting_in_n64_as_misfiled_to_64dd()
        {
            var ddRoot = Path.Combine(_tempDir, "64dd");
            var n64Root = Path.Combine(_tempDir, "n64");
            Directory.CreateDirectory(ddRoot);
            Directory.CreateDirectory(n64Root);

            var ddPlatform = new Platform
            {
                Id = 10,
                Title = "Nintendo 64DD",
                TitleSlug = "64dd",
                Path = ddRoot
            };
            var n64Platform = new Platform
            {
                Id = 11,
                Title = "Nintendo 64",
                TitleSlug = "n64",
                Path = n64Root
            };

            Mocker.GetMock<IPlatformService>()
                .Setup(s => s.GetSeries(10))
                .Returns(ddPlatform);
            Mocker.GetMock<IPlatformService>()
                .Setup(s => s.GetSeries(11))
                .Returns(n64Platform);
            Mocker.GetMock<IPlatformService>()
                .Setup(s => s.GetAllSeries())
                .Returns(new List<Platform> { ddPlatform, n64Platform });

            var misplacedDdFile = Path.Combine(n64Root, "Doshin The Giant 1 (J) v1.1 Zoinkity.z64");
            File.WriteAllBytes(misplacedDdFile, new byte[] { 10, 20, 30, 40, 50 });

            Mocker.GetMock<IDatCacheService>()
                .Setup(d => d.FindPlatformByHash(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), "n64"))
                .Returns(new DatEntryWithPlatform
                {
                    PlatformSlug = "64dd",
                    DatEntry = new DatEntry { GameName = "Doshin The Giant 1 (J) v1.1 Zoinkity" }
                });

            var scan = Subject.ScanPlatform(11, includeIgnored: true);
            scan.Items.Should().ContainSingle();
            scan.Items[0].Category.Should().Be(LibraryTriageCategory.Misfiled);
            scan.Items[0].SuggestedPlatformId.Should().Be(10);
            scan.Items[0].SuggestedPlatformSlug.Should().Be("64dd");
        }

        [Test]
        public void should_flag_misfiled_for_unadded_platform_and_provision_on_add_and_move()
        {
            var n64Root = Path.Combine(_tempDir, "n64_only");
            var ddRoot = Path.Combine(_tempDir, "64dd_new");
            Directory.CreateDirectory(n64Root);

            var n64Platform = new Platform
            {
                Id = 11,
                Title = "Nintendo 64",
                TitleSlug = "n64",
                Path = n64Root,
                RootFolderPath = _tempDir
            };

            Mocker.GetMock<IPlatformService>()
                .Setup(s => s.GetSeries(11))
                .Returns(n64Platform);
            Mocker.GetMock<IPlatformService>()
                .Setup(s => s.GetAllSeries())
                .Returns(new List<Platform> { n64Platform });

            var misplacedDdFile = Path.Combine(n64Root, "F-Zero X Expansion Kit.ndd");
            File.WriteAllBytes(misplacedDdFile, new byte[] { 1, 2, 3, 4, 5 });

            Mocker.GetMock<IDatCacheService>()
                .Setup(d => d.FindPlatformByHash(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), "n64"))
                .Returns(new DatEntryWithPlatform
                {
                    PlatformSlug = "64dd",
                    DatEntry = new DatEntry { GameName = "F-Zero X - Expansion Kit (Japan)" }
                });

            var scan = Subject.ScanPlatform(11, includeIgnored: true);
            scan.Items.Should().ContainSingle();
            scan.Items[0].Category.Should().Be(LibraryTriageCategory.Misfiled);
            scan.Items[0].SuggestedPlatformId.Should().BeNull();
            scan.Items[0].SuggestedPlatformSlug.Should().Be("64dd");
            scan.Items[0].SuggestedPlatformCatalogId.Should().BeGreaterThan(0);

            var provisionedDd = new Platform { Id = 99, Title = "Nintendo 64DD", TitleSlug = "64dd", Path = ddRoot };
            Mocker.GetMock<IAddPlatformService>()
                .Setup(a => a.AddSeries(It.Is<Platform>(p => p.TitleSlug == "64dd")))
                .Returns(provisionedDd);
            Mocker.GetMock<IPlatformService>()
                .Setup(s => s.GetSeries(99))
                .Returns(provisionedDd);

            var moveResult = Subject.AddPlatformAndMoveFiles(11, "64dd", new List<string> { misplacedDdFile });
            moveResult.ProcessedCount.Should().Be(1);
            File.Exists(Path.Combine(ddRoot, "F-Zero X Expansion Kit.ndd")).Should().BeTrue();
        }

        [Test]
        public void should_exclude_and_protect_companion_bin_tracks_for_tracked_cue_sheet()
        {
            var ps1Root = Path.Combine(_tempDir, "ps1_cue");
            var gameDir = Path.Combine(ps1Root, "US", "Metal Gear Solid");
            Directory.CreateDirectory(gameDir);

            var cuePath = Path.Combine(gameDir, "Metal Gear Solid (USA).cue");
            var binPath = Path.Combine(gameDir, "Metal Gear Solid (USA) (Track 1).bin");
            File.WriteAllText(cuePath, "FILE \"Metal Gear Solid (USA) (Track 1).bin\" BINARY\n  TRACK 01 MODE2/2352\n    INDEX 01 00:00:00\n");
            File.WriteAllBytes(binPath, new byte[] { 1, 2, 3, 4, 5, 6 });

            var ps1Platform = new Platform { Id = 70, Title = "Sony PlayStation", TitleSlug = "ps1", Path = ps1Root, PreferredArchiveFormat = "none" };
            Mocker.GetMock<IPlatformService>().Setup(s => s.GetSeries(70)).Returns(ps1Platform);
            Mocker.GetMock<IPlatformService>().Setup(s => s.GetAllSeries()).Returns(new List<Platform> { ps1Platform });
            Mocker.GetMock<IMediaFileService>()
                .Setup(m => m.GetFilesBySeries(70))
                .Returns(new List<RomFile>
                {
                    new RomFile { Id = 500, PlatformId = 70, Path = cuePath, RelativePath = Path.Combine("US", "Metal Gear Solid", "Metal Gear Solid (USA).cue") }
                });

            var scan = Subject.ScanPlatform(70, includeIgnored: true);
            scan.Items.Should().BeEmpty();

            var deleteResult = Subject.DeleteFiles(70, new List<string> { binPath });
            deleteResult.SkippedCount.Should().Be(1);
            deleteResult.ProcessedCount.Should().Be(0);
            File.Exists(binPath).Should().BeTrue();
        }

        [Test]
        public void should_classify_misfiled_file_already_tracked_in_target_platform_as_duplicate_and_skip_move()
        {
            var wsRoot = Path.Combine(_tempDir, "ws_root");
            var wscRoot = Path.Combine(_tempDir, "wsc_root");
            Directory.CreateDirectory(Path.Combine(wsRoot, "JPN"));
            Directory.CreateDirectory(wscRoot);

            var wsBytes = Encoding.UTF8.GetBytes("GUNPEY_MONOCHROME_WS_ROM");
            var wsSha1 = Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(wsBytes)).ToLowerInvariant();

            var trackedZipPath = Path.Combine(wsRoot, "JPN", "GunPey.zip");
            File.WriteAllBytes(trackedZipPath, new byte[] { 1, 2, 3 });

            var unmappedWsInWsc = Path.Combine(wscRoot, "GunPey (Japan).ws");
            File.WriteAllBytes(unmappedWsInWsc, wsBytes);

            var wsPlatform = new Platform { Id = 10, Title = "Bandai WonderSwan", TitleSlug = "ws", Path = wsRoot };
            var wscPlatform = new Platform { Id = 11, Title = "Bandai WonderSwan Color", TitleSlug = "wonderswan", Path = wscRoot };

            Mocker.GetMock<IPlatformService>().Setup(s => s.GetSeries(10)).Returns(wsPlatform);
            Mocker.GetMock<IPlatformService>().Setup(s => s.GetSeries(11)).Returns(wscPlatform);
            Mocker.GetMock<IPlatformService>().Setup(s => s.GetAllSeries()).Returns(new List<Platform> { wsPlatform, wscPlatform });

            Mocker.GetMock<IMediaFileService>()
                .Setup(m => m.GetFilesBySeries(10))
                .Returns(new List<RomFile>
                {
                    new RomFile { Id = 777, PlatformId = 10, Path = trackedZipPath, RelativePath = Path.Combine("JPN", "GunPey.zip"), ReleaseHash = wsSha1 }
                });
            Mocker.GetMock<IMediaFileService>()
                .Setup(m => m.GetFilesBySeries(11))
                .Returns(new List<RomFile>());

            Mocker.GetMock<IDatCacheService>()
                .Setup(d => d.FindPlatformByHash(It.IsAny<string>(), wsSha1, It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
                .Returns(new DatEntryWithPlatform
                {
                    PlatformSlug = "ws",
                    DatEntry = new DatEntry { GameName = "GunPey (Japan)", RomName = "GunPey (Japan).ws", Sha1 = wsSha1 }
                });

            var scan = Subject.ScanPlatform(11, includeIgnored: true);
            scan.Items.Should().ContainSingle();
            scan.Items[0].Category.Should().Be(LibraryTriageCategory.Duplicate);
            scan.Items[0].DuplicateOfRomFileId.Should().Be(777);
            scan.Items[0].Reason.Should().Contain("Bandai WonderSwan");
            scan.MisfiledCount.Should().Be(0);
            scan.DuplicateCount.Should().Be(1);

            var moveResult = Subject.MoveFilesToPlatform(11, 10, new List<string> { unmappedWsInWsc });
            moveResult.ProcessedCount.Should().Be(0);
            moveResult.SkippedCount.Should().Be(1);
            File.Exists(unmappedWsInWsc).Should().BeTrue();
            File.Exists(Path.Combine(wsRoot, "GunPey (Japan).ws")).Should().BeFalse();
        }

        [Test]
        public void should_classify_same_platform_matched_game_with_file_and_empty_release_hash_as_duplicate()
        {
            var genesisRoot = Path.Combine(_tempDir, "genesis_dup_root");
            Directory.CreateDirectory(Path.Combine(genesisRoot, "US"));
            Directory.CreateDirectory(Path.Combine(genesisRoot, "Other Regions"));

            var romBytes = Encoding.UTF8.GetBytes("GENESIS_PROTO_DUPLICATE_TEST");
            var romSha1 = Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(romBytes)).ToLowerInvariant();

            var trackedPath = Path.Combine(genesisRoot, "US", "Revenge of Shinobi.zip");
            File.WriteAllBytes(trackedPath, new byte[] { 9, 8, 7 });

            var unmappedDupPath = Path.Combine(genesisRoot, "Other Regions", "The Revenge of Shinobi (proto).bin");
            File.WriteAllBytes(unmappedDupPath, romBytes);

            var genesisPlatform = new Platform { Id = 226, CatalogId = 1026, Title = "Sega Genesis", TitleSlug = "genesis", Path = genesisRoot };
            var existingGame = new Game
            {
                Id = 557499,
                PlatformId = 226,
                CatalogId = 557499,
                Title = "The Revenge of Shinobi",
                RegionNumber = 1,
                GameNumber = 1,
                RomFileId = 243789
            };
            var trackedRomFile = new RomFile
            {
                Id = 243789,
                PlatformId = 226,
                Path = trackedPath,
                RelativePath = Path.Combine("US", "Revenge of Shinobi.zip"),
                ReleaseHash = string.Empty
            };

            Mocker.GetMock<IPlatformService>().Setup(s => s.GetSeries(226)).Returns(genesisPlatform);
            Mocker.GetMock<IPlatformService>().Setup(s => s.GetAllSeries()).Returns(new List<Platform> { genesisPlatform });
            Mocker.GetMock<IMediaFileService>().Setup(m => m.GetFilesBySeries(226)).Returns(new List<RomFile> { trackedRomFile });
            Mocker.GetMock<IGameService>().Setup(g => g.GetEpisodeBySeries(226)).Returns(new List<Game> { existingGame });
            Mocker.GetMock<IDatCacheService>()
                .Setup(d => d.FindPlatformByHash(It.IsAny<string>(), romSha1, It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
                .Returns(new DatEntryWithPlatform
                {
                    PlatformSlug = "genesis",
                    DatEntry = new DatEntry { GameName = "Revenge of Shinobi, The (USA, Europe) (Rev A) (Beta)", RomName = "Revenge of Shinobi, The (USA, Europe) (Rev A) (Beta).md", Sha1 = romSha1 }
                });

            var scan = Subject.ScanPlatform(226, includeIgnored: true);
            scan.Items.Should().ContainSingle();
            scan.Items[0].Category.Should().Be(LibraryTriageCategory.Duplicate);
            scan.Items[0].DuplicateOfRomFileId.Should().Be(243789);
            scan.Items[0].DuplicateOfRelativePath.Should().Be(Path.Combine("US", "Revenge of Shinobi.zip"));
            scan.Items[0].Reason.Should().Contain("Duplicate of tracked library file");
            scan.UnverifiedCount.Should().Be(0);
            scan.DuplicateCount.Should().Be(1);
        }

        [Test]
        public void should_classify_cross_platform_matched_game_with_file_and_empty_release_hash_as_duplicate()
        {
            var satellaviewRoot = Path.Combine(_tempDir, "satellaview_root");
            var sufamiRoot = Path.Combine(_tempDir, "sufami_root");
            Directory.CreateDirectory(satellaviewRoot);
            Directory.CreateDirectory(Path.Combine(sufamiRoot, "JPN"));

            var romBytes = Encoding.UTF8.GetBytes("SUFAMI_TURBO_CROSS_DUP");
            var romSha1 = Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(romBytes)).ToLowerInvariant();

            var trackedSufamiPath = Path.Combine(sufamiRoot, "JPN", "Sailor Moon.zip");
            File.WriteAllBytes(trackedSufamiPath, new byte[] { 1, 2, 3 });

            var unmappedInSatellaview = Path.Combine(satellaviewRoot, "Sailor Moon.sfc");
            File.WriteAllBytes(unmappedInSatellaview, romBytes);

            var satellaview = new Platform { Id = 240, CatalogId = 1004, Title = "Nintendo Satellaview", TitleSlug = "satellaview", Path = satellaviewRoot };
            var sufami = new Platform { Id = 273, CatalogId = 1090, Title = "Bandai Sufami Turbo", TitleSlug = "sufamiturbo", Path = sufamiRoot };
            var trackedSufamiFile = new RomFile
            {
                Id = 266645,
                PlatformId = 273,
                Path = trackedSufamiPath,
                RelativePath = Path.Combine("JPN", "Sailor Moon.zip"),
                ReleaseHash = string.Empty
            };
            var sufamiGame = new Game
            {
                Id = 9001,
                PlatformId = 273,
                CatalogId = 9001,
                Title = "Bishoujo Senshi Sailor Moon Sailor Stars - Fuwafuwa Panic 2",
                RegionNumber = 3,
                GameNumber = 1,
                RomFileId = 266645
            };

            Mocker.GetMock<IPlatformService>().Setup(s => s.GetSeries(240)).Returns(satellaview);
            Mocker.GetMock<IPlatformService>().Setup(s => s.GetSeries(273)).Returns(sufami);
            Mocker.GetMock<IPlatformService>().Setup(s => s.GetAllSeries()).Returns(new List<Platform> { satellaview, sufami });
            Mocker.GetMock<IMediaFileService>().Setup(m => m.GetFilesBySeries(240)).Returns(new List<RomFile>());
            Mocker.GetMock<IMediaFileService>().Setup(m => m.GetFilesBySeries(273)).Returns(new List<RomFile> { trackedSufamiFile });
            Mocker.GetMock<IGameService>().Setup(g => g.GetEpisodeBySeries(273)).Returns(new List<Game> { sufamiGame });
            Mocker.GetMock<IDatCacheService>()
                .Setup(d => d.FindPlatformByHash(It.IsAny<string>(), romSha1, It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
                .Returns(new DatEntryWithPlatform
                {
                    PlatformSlug = "sufamiturbo",
                    DatEntry = new DatEntry { GameName = "Bishoujo Senshi Sailor Moon Sailor Stars - Fuwafuwa Panic 2 (Japan)", RomName = "Bishoujo Senshi Sailor Moon Sailor Stars - Fuwafuwa Panic 2 (Japan).st", Sha1 = romSha1 }
                });

            var scan = Subject.ScanPlatform(240, includeIgnored: true);
            scan.Items.Should().ContainSingle();
            scan.Items[0].Category.Should().Be(LibraryTriageCategory.Duplicate);
            scan.Items[0].DuplicateOfRomFileId.Should().Be(266645);
            scan.Items[0].Reason.Should().Contain("Bandai Sufami Turbo");
            scan.MisfiledCount.Should().Be(0);
            scan.UnverifiedCount.Should().Be(0);
            scan.DuplicateCount.Should().Be(1);
        }

        [Test]
        public void should_report_unlinked_library_game_message_when_matched_game_has_no_file()
        {
            var wiiwareRoot = Path.Combine(_tempDir, "wiiware_unlinked_root");
            Directory.CreateDirectory(wiiwareRoot);

            var romBytes = Encoding.UTF8.GetBytes("WIIWARE_UNLINKED_GAME_BYTES");
            var romSha1 = Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(romBytes)).ToLowerInvariant();

            var wadPath = Path.Combine(wiiwareRoot, "Viral Survival.wad");
            File.WriteAllBytes(wadPath, romBytes);

            var wiiware = new Platform { Id = 221, CatalogId = 1051, Title = "Nintendo WiiWare", TitleSlug = "wiiware", Path = wiiwareRoot };
            var unlinkedGame = new Game
            {
                Id = 721698,
                PlatformId = 221,
                CatalogId = 638289,
                Title = "Viral Survival",
                RegionNumber = 2,
                GameNumber = 341,
                RomFileId = 0
            };

            Mocker.GetMock<IPlatformService>().Setup(s => s.GetSeries(221)).Returns(wiiware);
            Mocker.GetMock<IPlatformService>().Setup(s => s.GetAllSeries()).Returns(new List<Platform> { wiiware });
            Mocker.GetMock<IMediaFileService>().Setup(m => m.GetFilesBySeries(221)).Returns(new List<RomFile>());
            Mocker.GetMock<IGameService>().Setup(g => g.GetEpisodeBySeries(221)).Returns(new List<Game> { unlinkedGame });
            Mocker.GetMock<IDatCacheService>()
                .Setup(d => d.FindPlatformByHash(It.IsAny<string>(), romSha1, It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
                .Returns(new DatEntryWithPlatform
                {
                    PlatformSlug = "wiiware",
                    DatEntry = new DatEntry { GameName = "Viral Survival (Europe) (WiiWare)", RomName = "Viral Survival (Europe) (WiiWare).wad", Sha1 = romSha1 }
                });

            var scan = Subject.ScanPlatform(221, includeIgnored: true);
            scan.Items.Should().ContainSingle();
            scan.Items[0].Category.Should().Be(LibraryTriageCategory.Unverified);
            scan.Items[0].Reason.Should().Contain("matches unlinked library game 'Viral Survival'");
        }

        [Test]
        public void should_flag_and_delete_incomplete_tracked_dreamcast_gdi_sheet_without_compression_mismatch_duplicate()
        {
            var dcDir = Path.Combine(_tempDir, "dreamcast");
            var gameDir = Path.Combine(dcDir, "US", "ECW Hardcore Revolution");
            Directory.CreateDirectory(gameDir);

            var gdiPath = Path.Combine(gameDir, "ECW Hardcore Revolution.gdi");
            File.WriteAllText(gdiPath, "1\n1 0 4 2352 \"ECW Hardcore Revolution (Track 1).bin\" 0\n");

            var dcPlatform = new Platform
            {
                Id = 224,
                Title = "Sega Dreamcast",
                TitleSlug = "dreamcast",
                Path = dcDir,
                PreferredArchiveFormat = "chd"
            };

            var trackedRom = new RomFile
            {
                Id = 9001,
                PlatformId = 224,
                RelativePath = Path.GetRelativePath(dcDir, gdiPath),
                Size = new FileInfo(gdiPath).Length
            };

            Mocker.GetMock<IPlatformService>().Setup(s => s.GetSeries(224)).Returns(dcPlatform);
            Mocker.GetMock<IPlatformService>().Setup(s => s.GetAllSeries()).Returns(new List<Platform> { dcPlatform });
            Mocker.GetMock<IMediaFileService>().Setup(m => m.GetFilesBySeries(224)).Returns(new List<RomFile> { trackedRom });

            var scan = Subject.ScanPlatform(224, includeIgnored: true);
            scan.CorruptCount.Should().Be(1);
            scan.CompressionMismatchCount.Should().Be(0);
            scan.Items.Should().ContainSingle();
            scan.Items[0].Category.Should().Be(LibraryTriageCategory.Corrupt);
            scan.Items[0].RomFileId.Should().Be(9001);
            scan.Items[0].Reason.Should().Contain("missing 1 referenced track file(s)");

            var deleteResult = Subject.DeleteFiles(224, new List<string> { gdiPath });
            deleteResult.ProcessedCount.Should().Be(1);
            deleteResult.FailedCount.Should().Be(0);
            File.Exists(gdiPath).Should().BeFalse();
            Mocker.GetMock<IMediaFileService>()
                .Verify(m => m.Delete(trackedRom, DeleteMediaFileReason.Manual), Times.Once());
        }

        [Test]
        public void should_flag_unmapped_incomplete_cue_as_corrupt_and_accept_repairable_cue()
        {
            var ps1Dir = Path.Combine(_tempDir, "ps1");
            var brokenDir = Path.Combine(ps1Dir, "Broken");
            var repairableDir = Path.Combine(ps1Dir, "Repairable");
            Directory.CreateDirectory(brokenDir);
            Directory.CreateDirectory(repairableDir);

            var brokenCue = Path.Combine(brokenDir, "MissingTrack (USA).cue");
            File.WriteAllText(brokenCue, "FILE \"MissingTrack (USA).bin\" BINARY\n  TRACK 01 MODE2/2352\n    INDEX 01 00:00:00\n");

            var repairableCue = Path.Combine(repairableDir, "FixedGame (USA).cue");
            var actualBin = Path.Combine(repairableDir, "FixedGame (USA).bin");
            File.WriteAllText(repairableCue, "FILE \"SubFolder/FixedGame (USA).bin\" BINARY\n  TRACK 01 MODE2/2352\n    INDEX 01 00:00:00\n");
            File.WriteAllBytes(actualBin, new byte[2048]);

            var ps1Platform = new Platform
            {
                Id = 301,
                Title = "Sony PlayStation",
                TitleSlug = "ps1",
                Path = ps1Dir
            };

            Mocker.GetMock<IPlatformService>().Setup(s => s.GetSeries(301)).Returns(ps1Platform);
            Mocker.GetMock<IPlatformService>().Setup(s => s.GetAllSeries()).Returns(new List<Platform> { ps1Platform });

            var scan = Subject.ScanPlatform(301, includeIgnored: true);
            scan.CorruptCount.Should().Be(1);
            scan.Items.Should().Contain(i => i.FilePath == brokenCue && i.Category == LibraryTriageCategory.Corrupt);
            scan.Items.Should().NotContain(i => i.FilePath == repairableCue && i.Category == LibraryTriageCategory.Corrupt);
            File.ReadAllText(repairableCue).Should().NotContain("SubFolder/");
        }

        [Test]
        public void should_move_and_delete_unshared_companion_tracks_for_unmapped_disc_sheets()
        {
            var ps1Dir = Path.Combine(_tempDir, "ps1_src");
            var saturnDir = Path.Combine(_tempDir, "saturn_dst");
            Directory.CreateDirectory(ps1Dir);
            Directory.CreateDirectory(saturnDir);

            var ps1Platform = new Platform { Id = 401, Title = "Sony PlayStation", TitleSlug = "ps1", Path = ps1Dir };
            var saturnPlatform = new Platform { Id = 402, Title = "Sega Saturn", TitleSlug = "saturn", Path = saturnDir };
            Mocker.GetMock<IPlatformService>().Setup(s => s.GetSeries(401)).Returns(ps1Platform);
            Mocker.GetMock<IPlatformService>().Setup(s => s.GetSeries(402)).Returns(saturnPlatform);

            var sharedBin = Path.Combine(ps1Dir, "SharedTrack.bin");
            File.WriteAllBytes(sharedBin, new byte[1024]);

            var cueKeep = Path.Combine(ps1Dir, "KeepGame.cue");
            File.WriteAllText(cueKeep, "FILE \"SharedTrack.bin\" BINARY\n  TRACK 01 MODE1/2352\n    INDEX 01 00:00:00\n");

            var cueMove = Path.Combine(ps1Dir, "MoveGame.cue");
            var moveBin = Path.Combine(ps1Dir, "MoveGame.bin");
            File.WriteAllBytes(moveBin, new byte[2048]);
            File.WriteAllText(cueMove, "FILE \"MoveGame.bin\" BINARY\n  TRACK 01 MODE1/2352\n    INDEX 01 00:00:00\nFILE \"SharedTrack.bin\" BINARY\n  TRACK 02 AUDIO\n    INDEX 01 00:00:00\n");

            var moveResult = Subject.MoveFilesToPlatform(401, 402, new List<string> { cueMove });
            moveResult.ProcessedCount.Should().Be(1);
            File.Exists(Path.Combine(saturnDir, "MoveGame.cue")).Should().BeTrue();
            File.Exists(Path.Combine(saturnDir, "MoveGame.bin")).Should().BeTrue();
            File.Exists(sharedBin).Should().BeTrue();

            var cueDelete = Path.Combine(ps1Dir, "DeleteGame.cue");
            var deleteBin = Path.Combine(ps1Dir, "DeleteGame.bin");
            File.WriteAllBytes(deleteBin, new byte[512]);
            File.WriteAllText(cueDelete, "FILE \"DeleteGame.bin\" BINARY\n  TRACK 01 MODE1/2352\n    INDEX 01 00:00:00\nFILE \"SharedTrack.bin\" BINARY\n  TRACK 02 AUDIO\n    INDEX 01 00:00:00\n");

            var deleteResult = Subject.DeleteFiles(401, new List<string> { cueDelete });
            deleteResult.ProcessedCount.Should().Be(1);
            File.Exists(cueDelete).Should().BeFalse();
            File.Exists(deleteBin).Should().BeFalse();
            File.Exists(sharedBin).Should().BeTrue();
            deleteResult.BytesReclaimed.Should().Be(new FileInfo(cueDelete).Exists ? 0 : deleteResult.BytesReclaimed);
            deleteResult.BytesReclaimed.Should().BeGreaterThan(512);
        }

        [Test]
        public void should_suppress_triage_alerts_while_smart_import_is_actively_running_on_platform()
        {
            var corruptZip = Path.Combine(_gbDir, "InProgressImport.zip");
            File.WriteAllBytes(corruptZip, new byte[] { 0x00, 0x01, 0x02 });

            Mocker.GetMock<ISmartLibraryImportService>()
                .Setup(s => s.GetJobs())
                .Returns(new List<SmartImportJobStatus>
                {
                    new SmartImportJobStatus
                    {
                        JobId = "job-active",
                        FolderPath = _tempDir,
                        RootFolderPath = _tempDir,
                        State = SmartImportJobState.Importing
                    }
                });

            var scanWhileImporting = Subject.ScanPlatform(_gbPlatform.Id);
            scanWhileImporting.Items.Should().BeEmpty();
            scanWhileImporting.CorruptCount.Should().Be(0);

            var globalWhileImporting = Subject.GetGlobalSummary(forceRefresh: true);
            globalWhileImporting.CorruptCount.Should().Be(0);
            globalWhileImporting.Platforms.Should().BeEmpty();
        }
    }
}
