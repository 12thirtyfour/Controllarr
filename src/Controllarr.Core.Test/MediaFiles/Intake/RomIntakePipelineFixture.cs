using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Threading;
using Controllarr.Common.Disk;
using Controllarr.Core.Bios;
using Controllarr.Core.Dat;
using Controllarr.Core.Download;
using Controllarr.Core.Games;
using Controllarr.Core.MediaFiles;
using Controllarr.Core.MediaFiles.Disc;
using Controllarr.Core.MediaFiles.GameImport;
using Controllarr.Core.MediaFiles.Intake;
using Controllarr.Core.MediaFiles.LibraryImport;
using Controllarr.Core.MetadataSource.Game;
using Controllarr.Core.Parser.Model;
using Controllarr.Core.Platforms;
using Controllarr.Core.Qualities;
using Controllarr.Core.Test.Framework;
using FluentAssertions;
using Moq;
using NUnit.Framework;

namespace Controllarr.Core.Test.MediaFiles.Intake
{
    [TestFixture]
    public class RomIntakePipelineFixture : CoreTest<RomIntakePipeline>
    {
        private string _tempDir;

        [SetUp]
        public void Setup()
        {
            _tempDir = Path.Combine(Path.GetTempPath(), "rom_intake_test_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempDir);

            Mocker.GetMock<IDiskProvider>().Setup(d => d.FolderExists(It.IsAny<string>())).Returns<string>(Directory.Exists);
            Mocker.GetMock<IDiskProvider>().Setup(d => d.FileExists(It.IsAny<string>())).Returns<string>(File.Exists);
            Mocker.GetMock<IDiskProvider>().Setup(d => d.CreateFolder(It.IsAny<string>())).Callback<string>(p => Directory.CreateDirectory(p));
            Mocker.GetMock<IDiskProvider>().Setup(d => d.GetFileSize(It.IsAny<string>())).Returns<string>(p => File.Exists(p) ? new FileInfo(p).Length : 0);
            Mocker.GetMock<IDiskProvider>()
                .Setup(d => d.GetFiles(It.IsAny<string>(), It.IsAny<bool>()))
                .Returns<string, bool>((p, rec) => Directory.Exists(p)
                    ? Directory.GetFiles(p, "*", rec ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly)
                    : Array.Empty<string>());
            Mocker.GetMock<IDiskProvider>()
                .Setup(d => d.MoveFile(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<bool>()))
                .Callback<string, string, bool>((src, dst, overwrite) =>
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(dst));
                    File.Move(src, dst, overwrite);
                });
            Mocker.GetMock<IDiskProvider>()
                .Setup(d => d.CopyFile(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<bool>()))
                .Callback<string, string, bool>((src, dst, overwrite) =>
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(dst));
                    File.Copy(src, dst, overwrite);
                });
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
        public void should_identify_platform_by_dat_hash_for_garbled_folder_name()
        {
            var dropFolder = Path.Combine(_tempDir, "x9f2a1_random_drop");
            Directory.CreateDirectory(dropFolder);

            var romBytes = new byte[] { 10, 11, 12, 13, 14, 15, 16, 17 };
            var sha1 = Convert.ToHexString(SHA1.HashData(romBytes)).ToLowerInvariant();
            File.WriteAllBytes(Path.Combine(dropFolder, "mystery.rom"), romBytes);
            File.WriteAllBytes(Path.Combine(dropFolder, "mystery.sfc"), romBytes);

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
                    DatEntry = new DatEntry { GameName = "Chrono Trigger (USA)", RomName = "Chrono Trigger (USA).sfc", Sha1 = sha1 }
                });

            var resolved = Subject.IdentifyPlatformForPath(dropFolder);

            resolved.Should().NotBeNull();
            resolved.Id.Should().Be(7);
        }

        [Test]
        public void should_scan_multi_game_zip_in_memory_and_commit_selected_entry()
        {
            var zipPath = Path.Combine(_tempDir, "MultiPack.zip");
            var rom1 = new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 };
            var rom2 = new byte[] { 21, 22, 23, 24, 25, 26, 27, 28 };
            var sha1First = Convert.ToHexString(SHA1.HashData(rom1)).ToLowerInvariant();
            var sha1Second = Convert.ToHexString(SHA1.HashData(rom2)).ToLowerInvariant();

            using (var zip = ZipFile.Open(zipPath, ZipArchiveMode.Create))
            {
                using (var s1 = zip.CreateEntry("Game One (USA).nes").Open())
                {
                    s1.Write(rom1);
                }

                using (var s2 = zip.CreateEntry("Game Two (Europe).nes").Open())
                {
                    s2.Write(rom2);
                }
            }

            var nesPath = Path.Combine(_tempDir, "Library", "NES");
            var nesPlatform = new Platform
            {
                Id = 3,
                CatalogId = 1001,
                Title = "Nintendo Entertainment System",
                TitleSlug = "nes",
                Path = nesPath,
                PreferredArchiveFormat = "none"
            };

            Mocker.GetMock<IPlatformService>().Setup(s => s.GetAllSeries()).Returns(new List<Platform> { nesPlatform });
            Mocker.GetMock<IMediaFileService>().Setup(m => m.GetFilesBySeries(3)).Returns(new List<RomFile>());
            Mocker.GetMock<IDatCacheService>()
                .Setup(d => d.FindPlatformByHash(It.IsAny<string>(), sha1First, It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
                .Returns(new DatEntryWithPlatform
                {
                    PlatformSlug = "nes",
                    DatEntry = new DatEntry { GameName = "Game One (USA)", RomName = "Game One (USA).nes", Sha1 = sha1First }
                });
            Mocker.GetMock<IDatCacheService>()
                .Setup(d => d.FindPlatformByHash(It.IsAny<string>(), sha1Second, It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
                .Returns(new DatEntryWithPlatform
                {
                    PlatformSlug = "nes",
                    DatEntry = new DatEntry { GameName = "Game Two (Europe)", RomName = "Game Two (Europe).nes", Sha1 = sha1Second }
                });

            var scan = Subject.ScanPath(zipPath, new RomIntakeScanOptions { InspectArchivesInMemory = true });

            scan.TotalFilesScanned.Should().Be(2);
            scan.Candidates.Should().HaveCount(2);
            scan.Candidates.Should().OnlyContain(c => c.SourceArchivePath == zipPath && c.Status == RomIntakeStatus.Verified);

            var selected = scan.Candidates.Find(c => c.FileName == "Game One (USA).nes");
            var commit = Subject.CommitLibraryCandidate(selected, nesPlatform, RomIntakeCommitMode.Move);

            commit.Imported.Should().BeTrue();
            commit.NeedsPlatformRefresh.Should().BeTrue();
            File.Exists(Path.Combine(nesPath, "US", "Game One (USA).nes")).Should().BeTrue();
        }

        [Test]
        public void should_commit_verified_rom_directly_via_import_approved_games_when_game_exists()
        {
            var romPath = Path.Combine(_tempDir, "Super Mario Bros. (USA).nes");
            var romBytes = new byte[] { 31, 32, 33, 34, 35, 36, 37, 38 };
            var sha1 = Convert.ToHexString(SHA1.HashData(romBytes)).ToLowerInvariant();
            File.WriteAllBytes(romPath, romBytes);

            var nesPlatform = new Platform
            {
                Id = 4,
                CatalogId = 1001,
                Title = "Nintendo Entertainment System",
                TitleSlug = "nes",
                Path = Path.Combine(_tempDir, "Library", "NES")
            };
            var game = new Game { Id = 44, PlatformId = 4, Title = "Super Mario Bros.", RegionNumber = 1, GameNumber = 1 };

            Mocker.GetMock<IPlatformService>().Setup(s => s.GetAllSeries()).Returns(new List<Platform> { nesPlatform });
            Mocker.GetMock<IGameService>().Setup(g => g.GetEpisodeBySeries(4)).Returns(new List<Game> { game });
            Mocker.GetMock<IMediaFileService>().Setup(m => m.GetFilesBySeries(4)).Returns(new List<RomFile>());
            Mocker.GetMock<IDatCacheService>()
                .Setup(d => d.FindPlatformByHash(It.IsAny<string>(), sha1, It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
                .Returns(new DatEntryWithPlatform
                {
                    PlatformSlug = "nes",
                    DatEntry = new DatEntry { GameName = "Super Mario Bros. (USA)", RomName = "Super Mario Bros. (USA).nes", Sha1 = sha1 }
                });
            Mocker.GetMock<IImportApprovedGames>()
                .Setup(i => i.Import(It.IsAny<List<ImportDecision>>(), true, null, ImportMode.Move))
                .Returns<List<ImportDecision>, bool, DownloadClientItem, ImportMode>((decisions, _, _, _) =>
                    new List<ImportResult>
                    {
                        new ImportResult(decisions[0], new RomFile { PlatformId = 4, RelativePath = "US/Super Mario Bros. (USA).nes" })
                    });

            var candidate = Subject.IdentifyFile(romPath);
            var commit = Subject.CommitLibraryCandidate(candidate, nesPlatform, RomIntakeCommitMode.Move);

            commit.Imported.Should().BeTrue();
            commit.UsedDirectImportApproved.Should().BeTrue();
            commit.NeedsPlatformRefresh.Should().BeFalse();
        }

        [Test]
        public void should_keep_file_in_place_when_adopt_in_place_and_already_under_platform_path()
        {
            var platformPath = Path.Combine(_tempDir, "Library", "NES");
            var regionDir = Path.Combine(platformPath, "US");
            Directory.CreateDirectory(regionDir);

            var romPath = Path.Combine(regionDir, "Zelda.nes");
            File.WriteAllBytes(romPath, new byte[] { 1, 2, 3, 4 });

            var nesPlatform = new Platform { Id = 5, Title = "Nintendo Entertainment System", TitleSlug = "nes", Path = platformPath };
            var candidate = new RomIntakeCandidate
            {
                FilePath = romPath,
                FileName = "Zelda.nes",
                Status = RomIntakeStatus.Verified,
                ExistingPlatform = nesPlatform,
                RegionFolder = "US"
            };

            var commit = Subject.CommitLibraryCandidate(candidate, nesPlatform, RomIntakeCommitMode.AdoptInPlace);

            commit.Imported.Should().BeTrue();
            commit.DestinationPath.Should().Be(romPath);
            File.Exists(romPath).Should().BeTrue();
            Mocker.GetMock<IDiskProvider>().Verify(d => d.MoveFile(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<bool>()), Times.Never);
            Mocker.GetMock<IDiskProvider>().Verify(d => d.CopyFile(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<bool>()), Times.Never);
        }

        [Test]
        public void should_adopt_in_place_when_mode_is_move_and_file_is_already_under_platform_path()
        {
            var platformPath = Path.Combine(_tempDir, "Library", "NES");
            var regionDir = Path.Combine(platformPath, "US");
            Directory.CreateDirectory(regionDir);

            var romPath = Path.Combine(regionDir, "Super Mario Bros. (USA).nes");
            var romBytes = new byte[] { 41, 42, 43, 44, 45, 46, 47, 48 };
            var sha1 = Convert.ToHexString(SHA1.HashData(romBytes)).ToLowerInvariant();
            File.WriteAllBytes(romPath, romBytes);

            var nesPlatform = new Platform
            {
                Id = 6,
                Title = "Nintendo Entertainment System",
                TitleSlug = "nes",
                Path = platformPath
            };
            var game = new Game { Id = 66, PlatformId = 6, Title = "Super Mario Bros.", RegionNumber = 1, GameNumber = 1 };

            Mocker.GetMock<IGameService>().Setup(g => g.GetEpisodeBySeries(6)).Returns(new List<Game> { game });
            Mocker.GetMock<IMediaFileService>().Setup(m => m.GetFilesBySeries(6)).Returns(new List<RomFile>());
            Mocker.GetMock<IImportApprovedGames>()
                .Setup(i => i.Import(It.IsAny<List<ImportDecision>>(), false, null, ImportMode.Auto))
                .Returns<List<ImportDecision>, bool, DownloadClientItem, ImportMode>((decisions, _, _, _) =>
                    new List<ImportResult>
                    {
                        new ImportResult(decisions[0], new RomFile { PlatformId = 6, RelativePath = Path.Combine("US", "Super Mario Bros. (USA).nes") })
                    });

            var candidate = new RomIntakeCandidate
            {
                FilePath = romPath,
                FileName = "Super Mario Bros. (USA).nes",
                Status = RomIntakeStatus.Verified,
                ExistingPlatform = nesPlatform,
                MatchedGame = game,
                RegionFolder = "US",
                Sha1 = sha1,
                Hashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { { "SHA-1", sha1 } }
            };

            var commit = Subject.CommitLibraryCandidate(candidate, nesPlatform, RomIntakeCommitMode.Move);

            commit.Imported.Should().BeTrue();
            commit.UsedDirectImportApproved.Should().BeTrue();
            commit.DestinationPath.Should().Be(romPath);
            Mocker.GetMock<IImportApprovedGames>().Verify(
                i => i.Import(It.IsAny<List<ImportDecision>>(), false, null, ImportMode.Auto),
                Times.Once);
            Mocker.GetMock<IImportApprovedGames>().Verify(
                i => i.Import(It.IsAny<List<ImportDecision>>(), true, null, It.IsAny<ImportMode>()),
                Times.Never);
        }

        [Test]
        public void should_route_bios_file_to_platform_bios_folder()
        {
            var biosPath = Path.Combine(_tempDir, "scph1001.bin");
            File.WriteAllBytes(biosPath, new byte[] { 0xAA, 0xBB, 0xCC });

            var psxPlatform = new Platform
            {
                Id = 9,
                Title = "Sony PlayStation",
                TitleSlug = "psx",
                Path = Path.Combine(_tempDir, "Library", "PSX")
            };

            Mocker.GetMock<IPlatformService>().Setup(s => s.GetAllSeries()).Returns(new List<Platform> { psxPlatform });
            Mocker.GetMock<IBiosService>().Setup(b => b.IsKnownBiosFileName("scph1001.bin")).Returns(true);
            var expectedBios = new BiosFile { FileName = "scph1001.bin", GamePlatform = "psx", Description = "PS1 BIOS" };
            Mocker.GetMock<IBiosService>()
                .Setup(b => b.TryGetBiosFile("scph1001.bin", out expectedBios, It.IsAny<string>()))
                .Returns(true);
            Mocker.GetMock<IBiosService>()
                .Setup(b => b.ProcessCandidateBiosFile(biosPath, psxPlatform, true))
                .Returns(true);

            var candidate = Subject.IdentifyFile(biosPath);
            candidate.Status.Should().Be(RomIntakeStatus.Bios);
            candidate.ExistingPlatform.Should().Be(psxPlatform);

            var commit = Subject.CommitLibraryCandidate(candidate, psxPlatform, RomIntakeCommitMode.Move);
            commit.Imported.Should().BeTrue();
            commit.DestinationPath.Should().Be(Path.Combine(psxPlatform.Path, "BIOS", "scph1001.bin"));
        }

        [Test]
        public void should_decompress_and_verify_rvz_disc_via_disc_compression_service()
        {
            var rvzPath = Path.Combine(_tempDir, "Melee.rvz");
            File.WriteAllBytes(rvzPath, new byte[] { 1, 2, 3, 4 });

            var isoBytes = new byte[] { 50, 51, 52, 53, 54, 55, 56, 57 };
            var isoSha1 = Convert.ToHexString(SHA1.HashData(isoBytes)).ToLowerInvariant();

            Mocker.GetMock<IDiscCompressionService>()
                .Setup(d => d.DecompressDisc(rvzPath, It.IsAny<string>(), out It.Ref<string>.IsAny, "Melee", "gamecube"))
                .Callback((string _, string outDir, out string outPath, string _, string _) =>
                {
                    outPath = Path.Combine(outDir, "Melee.iso");
                    File.WriteAllBytes(outPath, isoBytes);
                })
                .Returns(true);

            Mocker.GetMock<IDatCacheService>()
                .Setup(d => d.FindPlatformByHash(It.IsAny<string>(), isoSha1, It.IsAny<string>(), It.IsAny<string>(), "gamecube"))
                .Returns(new DatEntryWithPlatform
                {
                    PlatformSlug = "gamecube",
                    DatEntry = new DatEntry { GameName = "Super Smash Bros. Melee (USA)", RomName = "Super Smash Bros. Melee (USA).iso", Sha1 = isoSha1 }
                });

            var gcPlatform = new Platform { Id = 15, Title = "Nintendo GameCube", TitleSlug = "gamecube" };

            using var verification = Subject.TryDecompressAndVerifyDisc(rvzPath, gcPlatform);

            verification.Should().NotBeNull();
            verification.Success.Should().BeTrue();
            verification.DatMatch.Should().NotBeNull();
            verification.DatMatch.PlatformSlug.Should().Be("gamecube");
        }

        [Test]
        public void should_detect_library_duplicate_and_skip_rehash_when_stored_hash_differs()
        {
            var romPath = Path.Combine(_tempDir, "sample.nes");
            File.WriteAllBytes(romPath, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });

            var nesPlatform = new Platform { Id = 1, Title = "NES", TitleSlug = "nes", Path = Path.Combine(_tempDir, "Library", "NES") };
            var differentHashFile = new RomFile { PlatformId = 1, RelativePath = "Other.nes", Size = 8, ReleaseHash = "2222222222222222222222222222222222222222" };
            var matchingHashFile = new RomFile { PlatformId = 1, RelativePath = "Same.nes", Size = 999, ReleaseHash = "1111111111111111111111111111111111111111" };

            Mocker.GetMock<IPlatformService>().Setup(s => s.GetAllSeries()).Returns(new List<Platform> { nesPlatform });
            Mocker.GetMock<IMediaFileService>()
                .Setup(m => m.GetFilesBySeriesIds(It.IsAny<List<int>>()))
                .Returns(new List<RomFile> { differentHashFile });

            var noMatch = Subject.FindMatchingLibraryFile(
                romPath,
                8,
                new Dictionary<string, string> { ["SHA-1"] = "1111111111111111111111111111111111111111" },
                allowDiskBackfill: true);

            noMatch.Should().BeNull();
            Mocker.GetMock<IDiskProvider>()
                .Verify(d => d.FileExists(It.Is<string>(p => p.EndsWith("Other.nes", StringComparison.OrdinalIgnoreCase))), Times.Never);

            Mocker.GetMock<IMediaFileService>()
                .Setup(m => m.GetFilesBySeriesIds(It.IsAny<List<int>>()))
                .Returns(new List<RomFile> { matchingHashFile });

            var found = Subject.FindMatchingLibraryFile(
                romPath,
                8,
                new Dictionary<string, string> { ["SHA-1"] = "1111111111111111111111111111111111111111" },
                allowDiskBackfill: true);

            found.Should().Be(matchingHashFile);
        }

        [Test]
        public void should_mark_corrupt_archive_as_corrupt_during_scan()
        {
            var incomingDir = Path.Combine(_tempDir, "incoming");
            Directory.CreateDirectory(incomingDir);

            var corruptZip = Path.Combine(incomingDir, "BrokenGame (USA).zip");
            File.WriteAllBytes(corruptZip, new byte[] { 0x50, 0x4B, 0x03, 0x04, 0xFF, 0x00 });

            var scan = Subject.ScanPath(incomingDir, new RomIntakeScanOptions { InspectArchivesInMemory = true });

            scan.TotalFilesScanned.Should().Be(1);
            scan.Candidates.Should().ContainSingle();
            scan.Candidates[0].Status.Should().Be(RomIntakeStatus.Corrupt);
        }

        [Test]
        public void should_extract_collection_archive_with_bios_and_nested_archives_via_archive_intake_extractor()
        {
            const string tiny7zBase64 = "N3q8ryccAAMNfPnNEQAAAAAAAAB8AAAAAAAAAEtTMMAAJxFGq5zdckZaF5///c8gAAEEBgABCREABwsBAAEjAwEBBV0AAIAADAcACAoBVT5cEwAABQERJwBUAGUAcwB0AEcAYQBtAGUAIAAoAFUAUwBBACkALgBuAGUAcwAAABQKAQAmAGLi6X7dARIKAQAmAGLi6X7dARMKAQBx6mLi6X7dARUGAQAggLaBAAA=";

            var nesDir = Path.Combine(_tempDir, "Library", "NES");
            Directory.CreateDirectory(nesDir);

            var inner7zTemp = Path.Combine(_tempDir, "inner.7z");
            File.WriteAllBytes(inner7zTemp, Convert.FromBase64String(tiny7zBase64));

            var outerZipPath = Path.Combine(nesDir, "NES_Collection.zip");
            using (var zip = ZipFile.Open(outerZipPath, ZipArchiveMode.Create))
            {
                var biosEntry = zip.CreateEntry("BIOS/bios_test.bin");
                using (var biosStream = biosEntry.Open())
                {
                    biosStream.Write(new byte[] { 0x01, 0x02, 0x03, 0x04 });
                }

                zip.CreateEntryFromFile(inner7zTemp, "USA/inner.7z");
            }

            File.Delete(inner7zTemp);

            var nesPlatform = new Platform
            {
                Id = 12,
                Title = "Nintendo Entertainment System",
                CleanTitle = "nes",
                TitleSlug = "nes",
                Path = nesDir,
                PreferredArchiveFormat = "none"
            };

            Mocker.GetMock<IDiskProvider>()
                .Setup(d => d.SaveStream(It.IsAny<Stream>(), It.IsAny<string>()))
                .Callback<Stream, string>((stream, dest) =>
                {
                    var dir = Path.GetDirectoryName(dest);
                    if (!string.IsNullOrWhiteSpace(dir))
                    {
                        Directory.CreateDirectory(dir);
                    }

                    using var fs = File.Create(dest);
                    stream.CopyTo(fs);
                });
            Mocker.GetMock<IDiskProvider>()
                .Setup(d => d.DeleteFile(It.IsAny<string>()))
                .Callback<string>(p =>
                {
                    if (File.Exists(p))
                    {
                        File.Delete(p);
                    }
                });
            Mocker.GetMock<IBiosService>()
                .Setup(b => b.IsKnownBiosFileName("bios_test.bin"))
                .Returns(true);

            var extracted = ArchiveIntakeExtractor.ExtractCollectionArchive(
                Mocker.GetMock<IDiskProvider>().Object,
                outerZipPath,
                nesPlatform,
                Mocker.GetMock<IBiosService>().Object,
                deleteOriginalAfterConversion: true);

            extracted.Should().BeGreaterThan(0);
            var expectedBios = Path.Combine(nesDir, "BIOS", "bios_test.bin");
            var expectedRom = Path.Combine(nesDir, "US", "TestGame (USA).nes");
            File.Exists(expectedBios).Should().BeTrue();
            File.Exists(expectedRom).Should().BeTrue();
            File.ReadAllText(expectedRom).Should().Be("NESDATA");
            File.Exists(outerZipPath).Should().BeFalse();
            Directory.GetFiles(nesDir, "*.7z", SearchOption.AllDirectories).Should().BeEmpty();

            Mocker.GetMock<IBiosService>()
                .Verify(b => b.ProcessCandidateBiosFile(expectedBios, nesPlatform, false), Times.Once());
        }

        [Test]
        public void should_enrich_local_game_matching_region_and_revision_via_dat_hash()
        {
            var romPath = Path.Combine(_tempDir, "Super Mario World (USA) (Rev 1).sfc");
            var romBytes = new byte[] { 41, 42, 43, 44, 45, 46, 47, 48 };
            File.WriteAllBytes(romPath, romBytes);
            var sha1 = Convert.ToHexString(SHA1.HashData(romBytes)).ToLowerInvariant();

            var snesPlatform = new Platform { Id = 20, CatalogId = 1002, Title = "Super Nintendo Entertainment System", TitleSlug = "snes", Path = Path.Combine(_tempDir, "Library", "SNES") };
            var usaV1 = new Game { Id = 201, PlatformId = 20, RegionNumber = 1, GameNumber = 1, Title = "Super Mario World", FinaleType = "Retail (v1.0)" };
            var usaRev1 = new Game { Id = 202, PlatformId = 20, RegionNumber = 1, GameNumber = 2, Title = "Super Mario World", FinaleType = "Rev 1" };
            var japanV1 = new Game { Id = 203, PlatformId = 20, RegionNumber = 3, GameNumber = 1, Title = "Super Mario World", FinaleType = "Retail (v1.0)" };

            Mocker.GetMock<IPlatformService>().Setup(s => s.GetAllSeries()).Returns(new List<Platform> { snesPlatform });
            Mocker.GetMock<IGameService>().Setup(s => s.GetEpisodeBySeries(20)).Returns(new List<Game> { japanV1, usaV1, usaRev1 });
            Mocker.GetMock<IDatCacheService>()
                .Setup(d => d.FindPlatformByHash(It.IsAny<string>(), sha1, It.IsAny<string>(), It.IsAny<string>(), "snes"))
                .Returns(new DatEntryWithPlatform
                {
                    PlatformSlug = "snes",
                    DatEntry = new DatEntry
                    {
                        GameName = "Super Mario World (USA) (Rev 1)",
                        RomName = "Super Mario World (USA) (Rev 1).sfc",
                        Region = "USA",
                        Sha1 = sha1
                    }
                });

            var localGame = new LocalGame
            {
                Path = romPath,
                Series = snesPlatform,
                FileEpisodeInfo = new ParsedGameInfo()
            };

            Subject.EnrichLocalGame(localGame);

            localGame.RomHashVerified.Should().BeTrue();
            localGame.ReleaseHash.Should().Be(sha1);
            localGame.Quality.Quality.Should().Be(Quality.VerifiedGoodDump);
            localGame.Episodes.Should().ContainSingle().Which.Id.Should().Be(202);
            localGame.FileEpisodeInfo.RegionNumber.Should().Be(1);
            localGame.FileEpisodeInfo.GameNumbers.Should().Equal(2);
        }

        [Test]
        public void should_enrich_local_game_via_game_catalog_service_hash_lookup_first()
        {
            var romPath = Path.Combine(_tempDir, "UnusualFilename.nes");
            var romBytes = new byte[] { 51, 52, 53, 54, 55, 56, 57, 58 };
            File.WriteAllBytes(romPath, romBytes);
            var sha1 = Convert.ToHexString(SHA1.HashData(romBytes)).ToLowerInvariant();

            var nesPlatform = new Platform { Id = 21, CatalogId = 1001, Title = "NES", TitleSlug = "nes", Path = Path.Combine(_tempDir, "Library", "NES") };
            var catalogMatchedGame = new Game { Id = 301, PlatformId = 21, CatalogId = 999111, RegionNumber = 1, GameNumber = 7, Title = "Exact Catalog Game" };
            var otherGame = new Game { Id = 302, PlatformId = 21, CatalogId = 999222, RegionNumber = 1, GameNumber = 8, Title = "Other Game" };

            Mocker.GetMock<IPlatformService>().Setup(s => s.GetAllSeries()).Returns(new List<Platform> { nesPlatform });
            Mocker.GetMock<IGameService>().Setup(s => s.GetEpisodeBySeries(21)).Returns(new List<Game> { otherGame, catalogMatchedGame });
            Mocker.GetMock<IDatCacheService>()
                .Setup(d => d.FindPlatformByHash(It.IsAny<string>(), sha1, It.IsAny<string>(), It.IsAny<string>(), "nes"))
                .Returns(new DatEntryWithPlatform
                {
                    PlatformSlug = "nes",
                    DatEntry = new DatEntry { GameName = "Other Game (USA)", RomName = "Other Game (USA).nes", Sha1 = sha1 }
                });

            var catalogEntry = new GameCatalogEntry { CatalogId = 999111, Title = "Exact Catalog Game" };
            Mocker.GetMock<IGameCatalogService>()
                .Setup(c => c.TryFindGameByHash(1001, It.IsAny<string>(), sha1, It.IsAny<string>(), It.IsAny<string>(), out catalogEntry))
                .Returns(true);

            var localGame = new LocalGame { Path = romPath, Series = nesPlatform };

            Subject.EnrichLocalGame(localGame);

            localGame.RomHashVerified.Should().BeTrue();
            localGame.Episodes.Should().ContainSingle().Which.Id.Should().Be(301);
        }

        [Test]
        public void should_flag_corrupt_archive_during_enrich_local_game_and_precompute_hashes()
        {
            var corruptZip = Path.Combine(_tempDir, "Corrupt (USA).zip");
            File.WriteAllBytes(corruptZip, new byte[] { 0x50, 0x4B, 0x03, 0x04, 0xFF, 0x00 });

            var rom1 = Path.Combine(_tempDir, "Pre1.nes");
            var rom2 = Path.Combine(_tempDir, "Pre2.nes");
            File.WriteAllBytes(rom1, new byte[] { 1, 2, 3, 4 });
            File.WriteAllBytes(rom2, new byte[] { 5, 6, 7, 8 });

            var nesPlatform = new Platform { Id = 22, Title = "NES", TitleSlug = "nes", Path = Path.Combine(_tempDir, "Library", "NES") };

            var localCorrupt = new LocalGame { Path = corruptZip, Series = nesPlatform };
            Subject.EnrichLocalGame(localCorrupt);
            localCorrupt.IsCorruptArchive.Should().BeTrue();
            localCorrupt.RomHashVerified.Should().BeFalse();

            var cacheMock = Mocker.GetMock<IFileHashCacheService>();
            Subject.PrecomputeHashes(new List<string> { rom1, rom2 }, nesPlatform);
            cacheMock.Verify(
                c => c.Set(rom1, It.IsAny<long>(), It.IsAny<long>(), It.IsAny<bool>(), It.IsAny<Dictionary<string, string>>()),
                Times.AtLeastOnce());
            cacheMock.Verify(
                c => c.Set(rom2, It.IsAny<long>(), It.IsAny<long>(), It.IsAny<bool>(), It.IsAny<Dictionary<string, string>>()),
                Times.AtLeastOnce());
        }

        [Test]
        public void should_match_multi_edition_release_to_disambiguated_game_row_and_not_already_imported_base_retail()
        {
            var songbirdPath = Path.Combine(_tempDir, "Battle Morph (USA) (Songbird).chd");
            var songbirdBytes = new byte[] { 71, 72, 73, 74, 75, 76, 77, 78 };
            File.WriteAllBytes(songbirdPath, songbirdBytes);
            var songbirdSha1 = Convert.ToHexString(SHA1.HashData(songbirdBytes)).ToLowerInvariant();

            var plainPath = Path.Combine(_tempDir, "Battle Morph (USA).chd");
            var plainBytes = new byte[] { 81, 82, 83, 84, 85, 86, 87, 88 };
            File.WriteAllBytes(plainPath, plainBytes);
            var plainSha1 = Convert.ToHexString(SHA1.HashData(plainBytes)).ToLowerInvariant();

            var jagCd = new Platform { Id = 235, CatalogId = 1020, Title = "Atari Jaguar CD", TitleSlug = "jaguarcd", Path = Path.Combine(_tempDir, "Library", "JagCD") };
            var baseRetail = new Game
            {
                Id = 580141,
                PlatformId = 235,
                RegionNumber = 1,
                GameNumber = 2,
                Title = "Battle Morph",
                FinaleType = "Retail (v1.0)",
                Overview = "Overwritten IGDB synopsis text.",
                RomFileId = 264995
            };
            var songbirdEdition = new Game
            {
                Id = 580142,
                PlatformId = 235,
                RegionNumber = 1,
                GameNumber = 3,
                Title = "Battle Morph",
                FinaleType = "Retail (v1.0) • Songbird",
                Overview = "Overwritten IGDB synopsis text.",
                RomFileId = 0
            };

            Mocker.GetMock<IPlatformService>().Setup(s => s.GetAllSeries()).Returns(new List<Platform> { jagCd });
            Mocker.GetMock<IGameService>().Setup(s => s.GetEpisodeBySeries(235)).Returns(new List<Game> { baseRetail, songbirdEdition });
            Mocker.GetMock<IDatCacheService>()
                .Setup(d => d.FindPlatformByHash(It.IsAny<string>(), songbirdSha1, It.IsAny<string>(), It.IsAny<string>(), "jaguarcd"))
                .Returns(new DatEntryWithPlatform
                {
                    PlatformSlug = "jaguarcd",
                    DatEntry = new DatEntry
                    {
                        GameName = "Battle Morph (USA) (Songbird)",
                        RomName = "Battle Morph (USA) (Songbird).chd",
                        Region = "USA",
                        Sha1 = songbirdSha1
                    }
                });
            Mocker.GetMock<IDatCacheService>()
                .Setup(d => d.FindPlatformByHash(It.IsAny<string>(), plainSha1, It.IsAny<string>(), It.IsAny<string>(), "jaguarcd"))
                .Returns(new DatEntryWithPlatform
                {
                    PlatformSlug = "jaguarcd",
                    DatEntry = new DatEntry
                    {
                        GameName = "Battle Morph (USA)",
                        RomName = "Battle Morph (USA).chd",
                        Region = "USA",
                        Sha1 = plainSha1
                    }
                });

            var songbirdLocal = new LocalGame { Path = songbirdPath, Series = jagCd };
            Subject.EnrichLocalGame(songbirdLocal);
            songbirdLocal.Episodes.Should().ContainSingle().Which.Id.Should().Be(580142);

            var plainLocal = new LocalGame { Path = plainPath, Series = jagCd };
            Subject.EnrichLocalGame(plainLocal);
            plainLocal.Episodes.Should().ContainSingle().Which.Id.Should().Be(580141);
        }

        [Test]
        public void should_reuse_cached_platforms_and_indexed_games_across_batch_enrichment()
        {
            var rom1Path = Path.Combine(_tempDir, "Combat (USA).a26");
            var rom1Bytes = new byte[] { 10, 20, 30, 40 };
            File.WriteAllBytes(rom1Path, rom1Bytes);
            var sha1One = Convert.ToHexString(SHA1.HashData(rom1Bytes)).ToLowerInvariant();

            var rom2Path = Path.Combine(_tempDir, "Mystery Unmatched (USA).a26");
            var rom2Bytes = new byte[] { 50, 60, 70, 80 };
            File.WriteAllBytes(rom2Path, rom2Bytes);
            var sha1Two = Convert.ToHexString(SHA1.HashData(rom2Bytes)).ToLowerInvariant();

            var atari2600 = new Platform { Id = 184, CatalogId = 1084, Title = "Atari 2600", TitleSlug = "atari2600", Path = Path.Combine(_tempDir, "Library", "Atari2600") };
            var combatGame = new Game { Id = 1, PlatformId = 184, RegionNumber = 1, GameNumber = 1, Title = "Combat" };
            var otherGame = new Game { Id = 2, PlatformId = 184, RegionNumber = 1, GameNumber = 2, Title = "Pitfall!" };

            Mocker.GetMock<IPlatformService>().Setup(s => s.GetAllSeries()).Returns(new List<Platform> { atari2600 });
            Mocker.GetMock<IGameService>().Setup(s => s.GetEpisodeBySeries(184)).Returns(new List<Game> { combatGame, otherGame });
            Mocker.GetMock<IDatCacheService>()
                .Setup(d => d.FindPlatformByHash(It.IsAny<string>(), sha1One, It.IsAny<string>(), It.IsAny<string>(), "atari2600"))
                .Returns(new DatEntryWithPlatform
                {
                    PlatformSlug = "atari2600",
                    DatEntry = new DatEntry { GameName = "Combat (USA)", RomName = "Combat (USA).a26", Region = "USA", Sha1 = sha1One }
                });
            Mocker.GetMock<IDatCacheService>()
                .Setup(d => d.FindPlatformByHash(It.IsAny<string>(), sha1Two, It.IsAny<string>(), It.IsAny<string>(), "atari2600"))
                .Returns(new DatEntryWithPlatform
                {
                    PlatformSlug = "atari2600",
                    DatEntry = new DatEntry { GameName = "Totally Absent Title (USA)", RomName = "Totally Absent Title (USA).a26", Region = "USA", Sha1 = sha1Two }
                });

            var batchContext = new RomIntakeContext
            {
                PreferredPlatform = atari2600,
                CheckLibraryDuplicates = false,
                AllowDiscConversionVerification = false
            };

            var local1 = new LocalGame { Path = rom1Path, Series = atari2600 };
            var local2 = new LocalGame { Path = rom2Path, Series = atari2600 };

            Subject.EnrichLocalGame(local1, batchContext);
            Subject.EnrichLocalGame(local2, batchContext);

            local1.Episodes.Should().ContainSingle().Which.Id.Should().Be(1);
            local2.RomHashVerified.Should().BeTrue();
            local2.Episodes.Should().BeEmpty();

            Mocker.GetMock<IPlatformService>().Verify(s => s.GetAllSeries(), Times.Once());
            Mocker.GetMock<IGameService>().Verify(s => s.GetEpisodeBySeries(184), Times.Once());
            Mocker.GetMock<IGameService>().Verify(s => s.FindEpisodeByTitle(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>()), Times.Never());
        }

        [Test]
        public void should_detect_existing_library_duplicates_inside_multi_game_zip_and_not_pass_relative_entry_paths_to_disk_provider()
        {
            var zipPath = Path.Combine(_tempDir, "NestedPack.zip");
            var dupBytes = new byte[] { 101, 102, 103, 104, 105, 106, 107, 108 };
            var newBytes = new byte[] { 111, 112, 113, 114, 115, 116, 117, 118 };
            var dupSha1 = Convert.ToHexString(SHA1.HashData(dupBytes)).ToLowerInvariant();
            var newSha1 = Convert.ToHexString(SHA1.HashData(newBytes)).ToLowerInvariant();

            using (var zip = ZipFile.Open(zipPath, ZipArchiveMode.Create))
            {
                using (var s1 = zip.CreateEntry("4 Betas, Prototypes, Revisions/Prototypes/Game1.nes").Open())
                {
                    s1.Write(dupBytes);
                }

                using (var s2 = zip.CreateEntry("4 Betas, Prototypes, Revisions/Prototypes/Game2.nes").Open())
                {
                    s2.Write(newBytes);
                }
            }

            var nesPlatform = new Platform { Id = 30, CatalogId = 1001, Title = "Nintendo Entertainment System", TitleSlug = "nes", Path = Path.Combine(_tempDir, "Library", "NES") };

            Mocker.GetMock<IPlatformService>().Setup(s => s.GetAllSeries()).Returns(new List<Platform> { nesPlatform });
            Mocker.GetMock<IMediaFileService>()
                .Setup(m => m.GetFilesBySeriesIds(It.IsAny<List<int>>()))
                .Returns(new List<RomFile> { new RomFile { Id = 55, PlatformId = 30, ReleaseHash = dupSha1, RelativePath = "US/Game1.nes" } });
            Mocker.GetMock<IMediaFileService>().Setup(m => m.GetFilesBySeries(30)).Returns(new List<RomFile>());
            Mocker.GetMock<IDatCacheService>()
                .Setup(d => d.FindPlatformByHash(It.IsAny<string>(), dupSha1, It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
                .Returns(new DatEntryWithPlatform
                {
                    PlatformSlug = "nes",
                    DatEntry = new DatEntry { GameName = "Game1 (USA)", RomName = "Game1.nes", Sha1 = dupSha1 }
                });
            Mocker.GetMock<IDatCacheService>()
                .Setup(d => d.FindPlatformByHash(It.IsAny<string>(), newSha1, It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
                .Returns(new DatEntryWithPlatform
                {
                    PlatformSlug = "nes",
                    DatEntry = new DatEntry { GameName = "Game2 (USA)", RomName = "Game2.nes", Sha1 = newSha1 }
                });

            var scan = Subject.ScanPath(zipPath, new RomIntakeScanOptions { InspectArchivesInMemory = true });

            scan.Candidates.Should().HaveCount(2);
            scan.Candidates.Find(c => c.FileName == "Game1.nes").Status.Should().Be(RomIntakeStatus.Duplicate);
            scan.Candidates.Find(c => c.FileName == "Game2.nes").Status.Should().Be(RomIntakeStatus.Verified);
            Mocker.GetMock<IDiskProvider>().Verify(d => d.GetFileSize(It.Is<string>(p => !Path.IsPathRooted(p))), Times.Never());
        }

        [Test]
        public void should_not_fall_through_to_raw_copy_when_import_approved_rejects_duplicate_from_archive()
        {
            var zipPath = Path.Combine(_tempDir, "DupPack.zip");
            var romBytes = new byte[] { 121, 122, 123, 124, 125, 126, 127, 128 };
            var sha1 = Convert.ToHexString(SHA1.HashData(romBytes)).ToLowerInvariant();
            using (var zip = ZipFile.Open(zipPath, ZipArchiveMode.Create))
            {
                using (var s = zip.CreateEntry("Game (USA).nes").Open())
                {
                    s.Write(romBytes);
                }
            }

            var nesPath = Path.Combine(_tempDir, "Library", "NES_Dup");
            var nesPlatform = new Platform { Id = 31, CatalogId = 1001, Title = "NES", TitleSlug = "nes", Path = nesPath };
            var game = new Game { Id = 88, PlatformId = 31, Title = "Game", RegionNumber = 1, GameNumber = 1 };

            var candidate = new RomIntakeCandidate
            {
                FilePath = $"{zipPath}#Game (USA).nes",
                SourceArchivePath = zipPath,
                ArchiveEntryPath = "Game (USA).nes",
                FileName = "Game (USA).nes",
                Status = RomIntakeStatus.Verified,
                MatchedGame = game,
                RegionFolder = "US",
                Sha1 = sha1,
                Hashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["SHA-1"] = sha1 }
            };

            Mocker.GetMock<IImportApprovedGames>()
                .Setup(i => i.Import(It.IsAny<List<ImportDecision>>(), true, null, ImportMode.Move))
                .Returns<List<ImportDecision>, bool, DownloadClientItem, ImportMode>((d, _, _, _) =>
                    new List<ImportResult>
                    {
                        new ImportResult(
                            new ImportDecision(d[0].LocalEpisode, new ImportRejection(ImportRejectionReason.DuplicateLibraryHash, "ROM with matching hash has already been imported")),
                            "ROM with matching hash has already been imported")
                    });

            var commit = Subject.CommitLibraryCandidate(candidate, nesPlatform, RomIntakeCommitMode.Move);

            commit.Imported.Should().BeFalse();
            commit.SkippedDuplicate.Should().BeTrue();
            Directory.Exists(nesPath).Should().BeFalse();
        }

        [Test]
        public void should_compress_staged_rom_when_platform_compression_enabled_on_empty_catalog_platform()
        {
            var romPath = Path.Combine(_tempDir, "NewGame (USA).nes");
            var romBytes = new byte[] { 131, 132, 133, 134, 135, 136, 137, 138 };
            var sha1 = Convert.ToHexString(SHA1.HashData(romBytes)).ToLowerInvariant();
            File.WriteAllBytes(romPath, romBytes);

            var nesPath = Path.Combine(_tempDir, "Library", "NES_Zip");
            var nesPlatform = new Platform
            {
                Id = 32,
                CatalogId = 1001,
                Title = "Nintendo Entertainment System",
                TitleSlug = "nes",
                Path = nesPath,
                PreferredArchiveFormat = "zip"
            };

            Mocker.GetMock<IGameService>().Setup(g => g.GetEpisodeBySeries(32)).Returns(new List<Game>());
            Mocker.GetMock<IMediaFileService>().Setup(m => m.GetFilesBySeries(32)).Returns(new List<RomFile>());

            var candidate = new RomIntakeCandidate
            {
                FilePath = romPath,
                FileName = "NewGame (USA).nes",
                Status = RomIntakeStatus.Verified,
                RegionFolder = "US",
                Sha1 = sha1,
                Hashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["SHA-1"] = sha1 }
            };

            var commit = Subject.CommitLibraryCandidate(candidate, nesPlatform, RomIntakeCommitMode.Move);

            commit.Imported.Should().BeTrue();
            File.Exists(Path.Combine(nesPath, "US", "NewGame (USA).zip")).Should().BeTrue();
            File.Exists(Path.Combine(nesPath, "US", "NewGame (USA).nes")).Should().BeFalse();
        }

        [Test]
        public void should_scan_standalone_bin_roms_and_cue_bin_pairs_inside_archive_using_data_track_hash()
        {
            var zipPath = Path.Combine(_tempDir, "MixedDiscAndCart.zip");
            var track1Bytes = new byte[] { 1, 3, 5, 7, 9, 11, 13, 15 };
            var sonicBytes = new byte[] { 2, 4, 6, 8, 10, 12, 14, 16 };
            var track1Sha1 = Convert.ToHexString(SHA1.HashData(track1Bytes)).ToLowerInvariant();
            var sonicSha1 = Convert.ToHexString(SHA1.HashData(sonicBytes)).ToLowerInvariant();
            var cueText = "FILE \"Game (USA) (Track 1).bin\" BINARY\n  TRACK 01 MODE1/2352\n    INDEX 01 00:00:00\n";

            using (var zip = ZipFile.Open(zipPath, ZipArchiveMode.Create))
            {
                using (var s = zip.CreateEntry("Disc1/Game (USA).cue").Open())
                {
                    var cueBytes = System.Text.Encoding.UTF8.GetBytes(cueText);
                    s.Write(cueBytes);
                }

                using (var s = zip.CreateEntry("Disc1/Game (USA) (Track 1).bin").Open())
                {
                    s.Write(track1Bytes);
                }

                using (var s = zip.CreateEntry("Carts/Sonic (USA).bin").Open())
                {
                    s.Write(sonicBytes);
                }
            }

            var ps1 = new Platform { Id = 40, CatalogId = 1010, Title = "Sony PlayStation", TitleSlug = "ps1", Path = Path.Combine(_tempDir, "Library", "PS1") };
            var genesis = new Platform { Id = 41, CatalogId = 1011, Title = "Sega Genesis", TitleSlug = "genesis", Path = Path.Combine(_tempDir, "Library", "Genesis") };

            Mocker.GetMock<IPlatformService>().Setup(s => s.GetAllSeries()).Returns(new List<Platform> { ps1, genesis });
            Mocker.GetMock<IMediaFileService>().Setup(m => m.GetFilesBySeriesIds(It.IsAny<List<int>>())).Returns(new List<RomFile>());
            Mocker.GetMock<IMediaFileService>().Setup(m => m.GetFilesBySeries(It.IsAny<int>())).Returns(new List<RomFile>());
            Mocker.GetMock<IDatCacheService>()
                .Setup(d => d.FindPlatformByHash(It.IsAny<string>(), track1Sha1, It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
                .Returns(new DatEntryWithPlatform
                {
                    PlatformSlug = "ps1",
                    DatEntry = new DatEntry { GameName = "Game (USA)", RomName = "Game (USA) (Track 1).bin", Sha1 = track1Sha1 }
                });
            Mocker.GetMock<IDatCacheService>()
                .Setup(d => d.FindPlatformByHash(It.IsAny<string>(), sonicSha1, It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
                .Returns(new DatEntryWithPlatform
                {
                    PlatformSlug = "genesis",
                    DatEntry = new DatEntry { GameName = "Sonic (USA)", RomName = "Sonic (USA).bin", Sha1 = sonicSha1 }
                });

            var scan = Subject.ScanPath(zipPath, new RomIntakeScanOptions { InspectArchivesInMemory = true });

            scan.Candidates.Should().HaveCount(2);
            var cueCandidate = scan.Candidates.Find(c => c.FileName == "Game (USA).cue");
            cueCandidate.Should().NotBeNull();
            cueCandidate.Status.Should().Be(RomIntakeStatus.Verified);
            cueCandidate.PlatformSlug.Should().Be("ps1");
            cueCandidate.Sha1.Should().Be(track1Sha1);

            var binCandidate = scan.Candidates.Find(c => c.FileName == "Sonic (USA).bin");
            binCandidate.Should().NotBeNull();
            binCandidate.Status.Should().Be(RomIntakeStatus.Verified);
            binCandidate.PlatformSlug.Should().Be("genesis");
        }

        [Test]
        public void should_copy_and_compute_identical_hashes_in_single_streaming_pass()
        {
            var payload = new byte[128 * 1024];
            for (var i = 0; i < payload.Length; i++)
            {
                payload[i] = (byte)(((i * 31) + 17) & 0xFF);
            }

            var expectedHashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            using (var expectedStream = new MemoryStream(payload))
            {
                RomStreamHasher.ComputeStreamHashes(expectedStream, expectedHashes);
            }

            var actualHashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            long copiedBytes;
            using var sourceStream = new MemoryStream(payload);
            using var destStream = new MemoryStream();
            copiedBytes = RomStreamHasher.CopyAndComputeStreamHashes(sourceStream, destStream, actualHashes);

            copiedBytes.Should().Be(payload.Length);
            destStream.ToArray().Should().Equal(payload);
            actualHashes["CRC32"].Should().Be(expectedHashes["CRC32"]);
            actualHashes["MD5"].Should().Be(expectedHashes["MD5"]);
            actualHashes["SHA-1"].Should().Be(expectedHashes["SHA-1"]);
            actualHashes["SHA-256"].Should().Be(expectedHashes["SHA-256"]);
        }

        [Test]
        public void should_stream_loose_files_and_respect_cancellation()
        {
            var intakeDir = Path.Combine(_tempDir, "streaming_intake");
            Directory.CreateDirectory(intakeDir);

            var romBytes = new byte[] { 2, 4, 6, 8, 10, 12, 14, 16 };
            var sha1 = Convert.ToHexString(SHA1.HashData(romBytes)).ToLowerInvariant();
            File.WriteAllBytes(Path.Combine(intakeDir, "Alpha.nes"), romBytes);
            File.WriteAllBytes(Path.Combine(intakeDir, "Alpha_Dup.nes"), romBytes);

            var nes = new Platform { Id = 1, CatalogId = 1001, Title = "Nintendo Entertainment System", TitleSlug = "nes", Path = Path.Combine(_tempDir, "Library", "NES") };
            Mocker.GetMock<IPlatformService>().Setup(s => s.GetAllSeries()).Returns(new List<Platform> { nes });
            Mocker.GetMock<IMediaFileService>().Setup(m => m.GetFilesBySeriesIds(It.IsAny<List<int>>())).Returns(new List<RomFile>());
            Mocker.GetMock<IMediaFileService>().Setup(m => m.GetFilesBySeries(1)).Returns(new List<RomFile>());
            Mocker.GetMock<IDatCacheService>()
                .Setup(d => d.FindPlatformByHash(It.IsAny<string>(), sha1, It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
                .Returns(new DatEntryWithPlatform
                {
                    PlatformSlug = "nes",
                    DatEntry = new DatEntry { GameName = "Alpha (USA)", RomName = "Alpha (USA).nes", Sha1 = sha1 }
                });

            var emitted = new List<RomIntakeCandidate>();
            var scan = Subject.ScanPathStreaming(
                intakeDir,
                new RomIntakeScanOptions
                {
                    RetainCandidates = false,
                    MaxParallelHashers = 2,
                    OnCandidateProcessed = c => emitted.Add(c)
                });

            scan.TotalFilesScanned.Should().Be(2);
            scan.Candidates.Should().BeEmpty();
            emitted.Should().HaveCount(2);
            emitted.Should().ContainSingle(c => c.Status == RomIntakeStatus.Verified);
            emitted.Should().ContainSingle(c => c.Status == RomIntakeStatus.Duplicate);

            using var cts = new CancellationTokenSource();
            cts.Cancel();
            Action cancelledAct = () => Subject.ScanPathStreaming(
                intakeDir,
                new RomIntakeScanOptions { CancellationToken = cts.Token });
            cancelledAct.Should().Throw<OperationCanceledException>();
        }

        [Test]
        public void should_normalize_relative_paths_in_build_platform_hash_set_without_throwing()
        {
            var existingFiles = new List<RomFile>
            {
                new RomFile
                {
                    RelativePath = "US/101-in-1 Explosive Megamix.wad",
                    ReleaseHash = "deadbeef"
                },
                new RomFile
                {
                    RelativePath = "EUR/Pokemon Rumble.wad",
                    ReleaseHash = "cafebabe"
                }
            };

            var hashSet = RomHashHelper.BuildPlatformHashSet(existingFiles, @"US\101-in-1 Explosive Megamix.wad");

            hashSet.Should().NotContain("deadbeef");
            hashSet.Should().Contain("cafebabe");
        }

        [Test]
        public void should_not_decompress_chd_via_disc_compression_service_when_inner_tracks_were_already_hashed()
        {
            var chdPath = Path.Combine(_tempDir, "NiGHTS into Dreams... (USA) (Demo).chd");
            File.WriteAllBytes(chdPath, new byte[] { 1, 2, 3, 4 });

            var chdSha1 = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
            var context = new RomIntakeContext
            {
                AllowDiscConversionVerification = true,
                PrecomputedHashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["CHD-SHA1"] = chdSha1,
                    ["INNER_TRACKS_HASHED"] = "true"
                }
            };

            var candidate = Subject.IdentifyFile(chdPath, context);

            candidate.Status.Should().Be(RomIntakeStatus.Unverified);
            Mocker.GetMock<IDiscCompressionService>().Verify(
                s => s.DecompressDisc(
                    It.IsAny<string>(),
                    It.IsAny<string>(),
                    out It.Ref<string>.IsAny,
                    It.IsAny<string>(),
                    It.IsAny<string>()),
                Times.Never());
        }

        [Test]
        public void should_reject_crc32_collision_from_non_console_spectrum_zip_against_switch_eshop_nswdb()
        {
            var spectrumZipPath = Path.Combine(_tempDir, "@MiSTer Pack Add-on - Spectrum 2020-04-15.zip");
            string collidingCrc;

            using (var zip = ZipFile.Open(spectrumZipPath, ZipArchiveMode.Create))
            {
                var tap = zip.CreateEntry("Game1.tap");
                using (var s = tap.Open())
                {
                    s.Write(new byte[] { 10, 20, 30, 40 });
                }

                var tzx = zip.CreateEntry("Game2.tzx");
                using (var s = tzx.Open())
                {
                    s.Write(new byte[] { 50, 60, 70, 80 });
                }

                var z80 = zip.CreateEntry("Game3.z80");
                using (var s = z80.Open())
                {
                    s.Write(new byte[] { 90, 100, 110, 120 });
                }
            }

            using (var readZip = ZipFile.OpenRead(spectrumZipPath))
            {
                collidingCrc = readZip.Entries[0].Crc32.ToString("x8").ToLowerInvariant();
            }

            var collidingEntry = new DatEntry
            {
                GameName = "Party Golf (US)",
                RomName = "Party Golf (US).nsp",
                Crc32 = collidingCrc,
                Size = 0
            };

            Mocker.GetMock<IPlatformService>().Setup(s => s.GetAllSeries()).Returns(new List<Platform>());
            Mocker.GetMock<IDatCacheService>()
                .Setup(d => d.FindBestMatch(collidingCrc, null, null, null, null, null))
                .Returns(collidingEntry);
            Mocker.GetMock<IDatCacheService>()
                .Setup(d => d.FindByCrc32(collidingCrc))
                .Returns(collidingEntry);
            Mocker.GetMock<IDatCacheService>()
                .Setup(d => d.FindPlatformByHash(collidingCrc, It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
                .Returns(new DatEntryWithPlatform
                {
                    PlatformSlug = "switcheshop",
                    DatFile = new DatFile { Name = "Nintendo Switch eShop (NSWDB)", Category = "NSWDB" },
                    DatEntry = collidingEntry
                });

            var zipCandidate = Subject.IdentifyFile(spectrumZipPath);
            zipCandidate.Status.Should().Be(RomIntakeStatus.Unverified);

            var scan = Subject.ScanPath(spectrumZipPath, new RomIntakeScanOptions { InspectArchivesInMemory = true });
            scan.Candidates.Should().OnlyContain(c => c.Status == RomIntakeStatus.Unverified);

            var genuineNspPath = Path.Combine(_tempDir, "Party Golf (US).nsp");
            File.WriteAllBytes(genuineNspPath, new byte[] { 10, 20, 30, 40 });
            var nspCandidate = Subject.IdentifyFile(genuineNspPath);
            nspCandidate.Status.Should().Be(RomIntakeStatus.Verified);
            nspCandidate.PlatformSlug.Should().Be("switcheshop");
        }

        [Test]
        public void should_preserve_actual_dat_file_platform_slug_on_find_best_match_fallback_and_allow_sfc_for_sufamiturbo()
        {
            Controllarr.Core.Parser.PlatformCompatibilityValidator.IsLocalFileCompatible("Sailor Moon.sfc", "sufamiturbo").Should().BeTrue();

            var romPath = Path.Combine(_tempDir, "Sailor Moon.sfc");
            var romBytes = new byte[] { 1, 3, 5, 7, 9, 11, 13, 15 };
            File.WriteAllBytes(romPath, romBytes);
            var sha1 = Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(romBytes)).ToLowerInvariant();

            var satellaview = new Platform { Id = 240, CatalogId = 1004, Title = "Nintendo Satellaview", TitleSlug = "satellaview" };
            var sufami = new Platform { Id = 273, CatalogId = 1090, Title = "Bandai Sufami Turbo", TitleSlug = "sufamiturbo" };
            var sufamiDatFile = new DatFile { Id = 1621, Name = "Nintendo - Sufami Turbo (HTGDB)", Description = "sufamiturbo", Category = "HTGDB" };
            var sufamiEntry = new DatEntry
            {
                DatFileId = 1621,
                GameName = "Bishoujo Senshi Sailor Moon Sailor Stars - Fuwafuwa Panic 2 (Japan)",
                RomName = "Bishoujo Senshi Sailor Moon Sailor Stars - Fuwafuwa Panic 2 (Japan).sfc",
                Sha1 = sha1
            };

            Mocker.GetMock<IPlatformService>().Setup(s => s.GetAllSeries()).Returns(new List<Platform> { satellaview, sufami });
            Mocker.GetMock<IDatCacheService>()
                .Setup(d => d.FindPlatformByHash(It.IsAny<string>(), sha1, It.IsAny<string>(), It.IsAny<string>(), "satellaview"))
                .Returns((DatEntryWithPlatform)null);
            Mocker.GetMock<IDatCacheService>()
                .Setup(d => d.FindBestMatch(It.IsAny<string>(), It.IsAny<string>(), sha1, It.IsAny<string>(), "satellaview", "Nintendo Satellaview"))
                .Returns(sufamiEntry);
            Mocker.GetMock<IDatCacheService>()
                .Setup(d => d.GetDatFileById(1621))
                .Returns(sufamiDatFile);

            var candidate = Subject.IdentifyFile(romPath, new RomIntakeContext
            {
                PreferredPlatform = satellaview,
                CheckLibraryDuplicates = false,
                AllowDiscConversionVerification = false
            });

            candidate.Status.Should().Be(RomIntakeStatus.Verified);
            candidate.PlatformSlug.Should().Be("sufamiturbo");
            candidate.ExistingPlatform.Should().NotBeNull();
            candidate.ExistingPlatform.Id.Should().Be(273);
        }

        [Test]
        public void should_prefer_more_specific_dat_rom_name_when_multiple_editions_share_game_name()
        {
            var romPath = Path.Combine(_tempDir, "Disney's The Lion King - Simba's Big Adventure (Alt).bin");
            var romBytes = new byte[] { 2, 4, 6, 8, 10, 12, 14, 16 };
            File.WriteAllBytes(romPath, romBytes);
            var sha1 = Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(romBytes)).ToLowerInvariant();

            var vsmile = new Platform { Id = 263, CatalogId = 1091, Title = "VTech V.Smile", TitleSlug = "vsmile" };
            var altEdition = new Game
            {
                Id = 637291,
                PlatformId = 263,
                CatalogId = 637291,
                Title = "Disney's The Lion King - Simba's Big Adventure",
                RegionNumber = 1,
                GameNumber = 1,
                FinaleType = "Alt",
                Overview = "Verified VTech V.Smile release (Disney's The Lion King - Simba's Big Adventure (USA) (Alt)) [US • Alt].",
                RomFileId = 267626
            };
            var edition2004 = new Game
            {
                Id = 637292,
                PlatformId = 263,
                CatalogId = 637292,
                Title = "Disney's The Lion King - Simba's Big Adventure",
                RegionNumber = 1,
                GameNumber = 2,
                FinaleType = "Retail (v1.0) • 2004",
                Overview = "Verified VTech V.Smile release (Disney's The Lion King - Simba's Big Adventure (USA) (2004)) [US • Retail (v1.0)].",
                RomFileId = 0
            };
            var baseEdition = new Game
            {
                Id = 637293,
                PlatformId = 263,
                CatalogId = 637293,
                Title = "Disney's The Lion King - Simba's Big Adventure",
                RegionNumber = 1,
                GameNumber = 3,
                FinaleType = "Retail (v1.0) • Alt 2",
                Overview = "Verified VTech V.Smile release (Disney's The Lion King - Simba's Big Adventure (USA)) [US • Retail (v1.0)].",
                RomFileId = 0
            };

            Mocker.GetMock<IPlatformService>().Setup(s => s.GetAllSeries()).Returns(new List<Platform> { vsmile });
            Mocker.GetMock<IGameService>().Setup(g => g.GetEpisodeBySeries(263)).Returns(new List<Game> { altEdition, edition2004, baseEdition });
            Mocker.GetMock<IDatCacheService>()
                .Setup(d => d.FindPlatformByHash(It.IsAny<string>(), sha1, It.IsAny<string>(), It.IsAny<string>(), "vsmile"))
                .Returns(new DatEntryWithPlatform
                {
                    PlatformSlug = "vsmile",
                    DatEntry = new DatEntry
                    {
                        GameName = "Disney's The Lion King - Simba's Big Adventure (USA)",
                        RomName = "Disney's The Lion King - Simba's Big Adventure (USA) (Alt).bin",
                        Sha1 = sha1
                    }
                });

            var candidate = Subject.IdentifyFile(romPath, new RomIntakeContext
            {
                PreferredPlatform = vsmile,
                CheckLibraryDuplicates = false,
                AllowDiscConversionVerification = false
            });

            candidate.MatchedGame.Should().NotBeNull();
            candidate.MatchedGame.Id.Should().Be(637291);
        }

        [Test]
        public void should_fail_commit_when_disc_sheet_is_missing_companion_tracks()
        {
            var dcRoot = Path.Combine(_tempDir, "Library", "Dreamcast");
            Directory.CreateDirectory(dcRoot);
            var dcPlatform = new Platform
            {
                Id = 224,
                Title = "Sega Dreamcast",
                TitleSlug = "dreamcast",
                Path = dcRoot,
                RegionFolder = true,
                PreferredArchiveFormat = "none"
            };

            var gdiPath = Path.Combine(_tempDir, "Maken X.gdi");
            File.WriteAllText(gdiPath, "1\r\n1 0 4 2352 \"Maken X (Track 1).bin\" 0\r\n");

            var candidate = new RomIntakeCandidate
            {
                FilePath = gdiPath,
                FileName = "Maken X.gdi",
                Status = RomIntakeStatus.Verified,
                ExistingPlatform = dcPlatform,
                RegionFolder = "US"
            };

            var commit = Subject.CommitLibraryCandidate(candidate, dcPlatform, RomIntakeCommitMode.Move);

            commit.Failed.Should().BeTrue();
            commit.Imported.Should().BeFalse();
            commit.Error.Should().Contain("missing 1 referenced track file(s)");
            File.Exists(gdiPath).Should().BeTrue();
            File.Exists(Path.Combine(dcRoot, "US", "Maken X.gdi")).Should().BeFalse();
        }

        [TestCase("bios.gg", "gamegear", "gg")]
        [TestCase("sgb_bios.bin", "sgb", "snes")]
        public void should_resolve_gamegear_and_sgb_bios_to_valid_built_in_platform_catalog_ids(string fileName, string biosPlatform, string expectedSlug)
        {
            var biosDir = Path.Combine(_tempDir, "BiosIntake");
            Directory.CreateDirectory(biosDir);
            var biosPath = Path.Combine(biosDir, fileName);
            File.WriteAllBytes(biosPath, new byte[1024]);

            var biosEntry = new Controllarr.Core.Bios.BiosFile
            {
                FileName = fileName,
                GamePlatform = biosPlatform,
                Description = $"{biosPlatform} BIOS"
            };

            Mocker.GetMock<Controllarr.Core.Bios.IBiosService>()
                .Setup(b => b.TryGetBiosFile(fileName, out biosEntry))
                .Returns(true);

            var scan = Subject.ScanPath(biosDir, new RomIntakeScanOptions { IncludeBios = true });

            scan.Candidates.Should().ContainSingle();
            var candidate = scan.Candidates[0];
            candidate.Status.Should().Be(RomIntakeStatus.Bios);
            candidate.PlatformSlug.Should().Be(expectedSlug);
            candidate.PlatformCatalogId.Should().BeGreaterThan(0);
        }
    }
}
