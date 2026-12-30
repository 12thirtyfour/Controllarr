using System;
using System.Collections.Generic;
using System.Formats.Tar;
using System.IO;
using System.IO.Compression;
using System.Linq;
using Controllarr.Common.Disk;
using Controllarr.Core.Download;
using Controllarr.Core.Download.TrackedDownloads;
using Controllarr.Core.MediaFiles;
using Controllarr.Core.MediaFiles.GameImport;
using Controllarr.Core.MediaFiles.GameImport.Manual;
using Controllarr.Core.MediaFiles.Intake;
using Controllarr.Core.MediaFiles.LibraryImport;
using Controllarr.Core.Messaging.Events;
using Controllarr.Core.Parser.Model;
using Controllarr.Core.Platforms;
using Controllarr.Core.Qualities;
using Controllarr.Core.Test.Framework;
using FluentAssertions;
using Moq;
using NUnit.Framework;

namespace Controllarr.Core.Test.MediaFiles.GameImport.Manual
{
    [TestFixture]
    public class ManualImportServiceFixture : CoreTest<ManualImportService>
    {
        private string _tempDir;

        [SetUp]
        public void Setup()
        {
            _tempDir = Path.Combine(Path.GetTempPath(), "mis_" + Guid.NewGuid().ToString("N"));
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
        public void should_deduplicate_companion_bin_when_submitted_with_cue_in_manual_import_command()
        {
            var cuePath = Path.Combine(_tempDir, "Game (USA).cue");
            var binPath = Path.Combine(_tempDir, "Game (USA).bin");
            File.WriteAllText(cuePath, "FILE \"Game (USA).bin\" BINARY\r\n  TRACK 01 MODE1/2352\r\n    INDEX 01 00:00:00\r\n");
            File.WriteAllBytes(binPath, new byte[4096]);

            var libraryPath = Path.Combine(_tempDir, "Library");
            Directory.CreateDirectory(libraryPath);

            var platform = new Platform { Id = 1, Title = "Philips CD-i", TitleSlug = "cdi", Path = libraryPath };
            var game = new Game { Id = 10, RegionNumber = 1, GameNumber = 1, Title = "The Apprentice", PlatformId = 1 };

            Mocker.GetMock<IPlatformService>().Setup(s => s.GetSeries(1)).Returns(platform);
            Mocker.GetMock<IGameService>().Setup(s => s.GetEpisodes(It.IsAny<IEnumerable<int>>())).Returns(new List<Game> { game });
            Mocker.GetMock<Controllarr.Core.MediaFiles.GameImport.Aggregation.IAggregationService>()
                .Setup(a => a.Augment(It.IsAny<LocalGame>(), It.IsAny<DownloadClientItem>()))
                .Returns<LocalGame, DownloadClientItem>((le, dl) => le);

            var importedPaths = new List<string>();
            Mocker.GetMock<IImportApprovedGames>()
                .Setup(i => i.Import(It.IsAny<List<ImportDecision>>(), true, null, ImportMode.Move))
                .Returns<List<ImportDecision>, bool, DownloadClientItem, ImportMode>((decisions, newDl, dl, mode) =>
                {
                    importedPaths.Add(decisions[0].LocalEpisode.Path);
                    return new List<ImportResult>
                    {
                        new ImportResult(decisions[0], new RomFile { PlatformId = 1, RegionNumber = 1, RelativePath = "Game (USA).cue" })
                    };
                });

            var command = new ManualImportCommand
            {
                ImportMode = ImportMode.Move,
                Files = new List<ManualImportFile>
                {
                    new ManualImportFile { Path = cuePath, PlatformId = 1, GameIds = new List<int> { 10 }, Quality = new QualityModel(Quality.VerifiedGoodDump) },
                    new ManualImportFile { Path = binPath, PlatformId = 1, GameIds = new List<int> { 10 }, Quality = new QualityModel(Quality.VerifiedGoodDump) }
                }
            };

            Subject.Execute(command);

            importedPaths.Should().ContainSingle().Which.Should().Be(cuePath);
        }

        [Test]
        public void should_extract_nested_archives_recursively_when_scanning_file_for_manual_import()
        {
            var tarGzPath = Path.Combine(_tempDir, "inner.tar.gz");
            using (var fs = File.Create(tarGzPath))
            using (var gz = new GZipStream(fs, CompressionMode.Compress))
            using (var tar = new TarWriter(gz, TarEntryFormat.Pax))
            {
                var entry = new PaxTarEntry(TarEntryType.RegularFile, "Super Mario World (USA).sfc")
                {
                    DataStream = new MemoryStream(new byte[] { 1, 2, 3, 4 })
                };
                tar.WriteEntry(entry);
            }

            var outerZipPath = Path.Combine(_tempDir, "SuperMarioWorld.zip");
            using (var zip = ZipFile.Open(outerZipPath, ZipArchiveMode.Create))
            {
                zip.CreateEntryFromFile(tarGzPath, "nested/inner.tar.gz");
            }

            File.Delete(tarGzPath);

            var expectedExtractDir = Path.Combine(_tempDir, "SuperMarioWorld_extracted");

            Mocker.GetMock<IDiskProvider>().Setup(d => d.FolderExists(It.IsAny<string>())).Returns<string>(p => Directory.Exists(p));
            Mocker.GetMock<IDiskProvider>().Setup(d => d.FileExists(It.IsAny<string>())).Returns<string>(p => File.Exists(p));
            Mocker.GetMock<IUnmanagedDiskScanner>().Setup(s => s.Scan(It.Is<string>(p => Directory.Exists(p))))
                .Returns<string>(dir => Directory.GetFiles(dir, "*.sfc", SearchOption.AllDirectories)
                    .Select(f => new ManualImportItem
                    {
                        Path = f,
                        Name = Path.GetFileNameWithoutExtension(f)
                    })
                    .ToList());

            var items = Subject.GetMediaFiles(outerZipPath, null, null, false);

            Directory.Exists(expectedExtractDir).Should().BeTrue();
            items.Should().ContainSingle();
            items[0].Path.Should().EndWith("Super Mario World (USA).sfc");
        }

        [Test]
        public void should_allow_post_process_compression_for_disc_and_archive_files_when_enabled()
        {
            var libraryPath = Path.Combine(_tempDir, "Library");
            Directory.CreateDirectory(libraryPath);
            var existingCuePath = Path.Combine(libraryPath, "Game (USA)", "Game (USA).cue");
            Directory.CreateDirectory(Path.GetDirectoryName(existingCuePath));
            File.WriteAllText(existingCuePath, "FILE \"Game (USA).bin\" BINARY\r\n");

            var ps1Compressed = new Platform { Id = 1, Title = "Sony PlayStation", TitleSlug = "psx", Path = libraryPath, PreferredArchiveFormat = "auto" };
            var ps1Uncompressed = new Platform { Id = 2, Title = "Sony PlayStation", TitleSlug = "psx", Path = libraryPath, PreferredArchiveFormat = "none" };
            var game = new Game { Id = 10, RegionNumber = 1, GameNumber = 1, Title = "Game", PlatformId = 1 };

            RomFileMovingService.ShouldPostProcessInPlace(existingCuePath, ps1Compressed).Should().BeTrue();
            RomFileMovingService.ShouldPostProcessInPlace(Path.Combine(_tempDir, "Game (USA).7z"), ps1Compressed).Should().BeTrue();
            RomFileMovingService.ShouldPostProcessInPlace(existingCuePath, ps1Uncompressed).Should().BeFalse();

            Mocker.GetMock<IPlatformService>().Setup(s => s.GetSeries(1)).Returns(ps1Compressed);
            Mocker.GetMock<IGameService>().Setup(s => s.GetEpisodes(It.IsAny<IEnumerable<int>>())).Returns(new List<Game> { game });
            Mocker.GetMock<Controllarr.Core.MediaFiles.GameImport.Aggregation.IAggregationService>()
                .Setup(a => a.Augment(It.IsAny<LocalGame>(), It.IsAny<DownloadClientItem>()))
                .Returns<LocalGame, DownloadClientItem>((le, _) => le);

            var importedDecisions = new List<ImportDecision>();
            Mocker.GetMock<IImportApprovedGames>()
                .Setup(i => i.Import(It.IsAny<List<ImportDecision>>(), It.IsAny<bool>(), It.IsAny<DownloadClientItem>(), ImportMode.Move))
                .Returns<List<ImportDecision>, bool, DownloadClientItem, ImportMode>((decisions, _, _, _) =>
                {
                    importedDecisions.AddRange(decisions);
                    return new List<ImportResult>
                    {
                        new ImportResult(decisions[0], new RomFile { PlatformId = 1, RegionNumber = 1, RelativePath = "Game (USA).chd" })
                    };
                });

            var command = new ManualImportCommand
            {
                ImportMode = ImportMode.Move,
                Files = new List<ManualImportFile>
                {
                    new ManualImportFile { Path = existingCuePath, PlatformId = 1, GameIds = new List<int> { 10 }, Quality = new QualityModel(Quality.VerifiedGoodDump) }
                }
            };

            Subject.Execute(command);

            importedDecisions.Should().ContainSingle().Which.LocalEpisode.Path.Should().Be(existingCuePath);
        }

        [Test]
        public void should_mark_tracked_download_imported_and_cleanup_extracted_folder_when_manual_import_completes()
        {
            var extractDir = Path.Combine(_tempDir, "GameRelease_extracted");
            Directory.CreateDirectory(extractDir);
            var romPath = Path.Combine(extractDir, "Game (USA).sfc");
            File.WriteAllBytes(romPath, new byte[128]);

            var libraryPath = Path.Combine(_tempDir, "Library");
            Directory.CreateDirectory(libraryPath);

            var platform = new Platform { Id = 1, Title = "Super Nintendo", TitleSlug = "snes", Path = libraryPath };
            var game1 = new Game { Id = 10, RegionNumber = 1, GameNumber = 1, Title = "Game", PlatformId = 1 };
            var game2 = new Game { Id = 11, RegionNumber = 1, GameNumber = 2, Title = "Game Bonus", PlatformId = 1 };

            var trackedDownload = new TrackedDownload
            {
                DownloadItem = new DownloadClientItem { DownloadId = "ia-dl-1", Title = "Game (USA)", OutputPath = new OsPath(Path.Combine(_tempDir, "GameRelease.zip")) },
                ImportItem = new DownloadClientItem { DownloadId = "ia-dl-1", Title = "Game (USA)", OutputPath = new OsPath(Path.Combine(_tempDir, "GameRelease.zip")) },
                RemoteGame = new RemoteGame { Series = platform, Episodes = new List<Game> { game1, game2 } },
                State = TrackedDownloadState.ImportPending
            };

            Mocker.GetMock<IPlatformService>().Setup(s => s.GetSeries(1)).Returns(platform);
            Mocker.GetMock<IGameService>().Setup(s => s.GetEpisodes(It.IsAny<IEnumerable<int>>())).Returns(new List<Game> { game1 });
            Mocker.GetMock<ITrackedDownloadService>().Setup(s => s.Find("ia-dl-1")).Returns(trackedDownload);
            Mocker.GetMock<IDiskProvider>().Setup(d => d.FolderExists(It.IsAny<string>())).Returns<string>(Directory.Exists);
            Mocker.GetMock<IDiskProvider>()
                .Setup(d => d.DeleteFolder(It.IsAny<string>(), true))
                .Callback<string, bool>((p, _) =>
                {
                    if (Directory.Exists(p))
                    {
                        Directory.Delete(p, true);
                    }
                });
            Mocker.GetMock<Controllarr.Core.MediaFiles.GameImport.Aggregation.IAggregationService>()
                .Setup(a => a.Augment(It.IsAny<LocalGame>(), It.IsAny<DownloadClientItem>()))
                .Returns<LocalGame, DownloadClientItem>((le, _) => le);

            Mocker.GetMock<IImportApprovedGames>()
                .Setup(i => i.Import(It.IsAny<List<ImportDecision>>(), It.IsAny<bool>(), It.IsAny<DownloadClientItem>(), ImportMode.Move))
                .Returns<List<ImportDecision>, bool, DownloadClientItem, ImportMode>((decisions, _, _, _) =>
                    new List<ImportResult>
                    {
                        new ImportResult(decisions[0], new RomFile { PlatformId = 1, RegionNumber = 1, RelativePath = "Game (USA).sfc" })
                    });

            var command = new ManualImportCommand
            {
                ImportMode = ImportMode.Move,
                Files = new List<ManualImportFile>
                {
                    new ManualImportFile
                    {
                        Path = romPath,
                        PlatformId = 1,
                        GameIds = new List<int> { 10 },
                        Quality = new QualityModel(Quality.NoIntroVerified),
                        DownloadId = "ia-dl-1"
                    }
                }
            };

            Subject.Execute(command);

            trackedDownload.State.Should().Be(TrackedDownloadState.Imported);
            Directory.Exists(extractDir).Should().BeFalse();
            Mocker.GetMock<IEventAggregator>().Verify(
                e => e.PublishEvent(It.Is<DownloadCompletedEvent>(ev => ev.TrackedDownload == trackedDownload)),
                Times.Once());
        }

        [Test]
        public void should_extract_nested_7z_inside_zip_in_folder_during_manual_import_scan()
        {
            const string zipInside7zBase64 = "N3q8ryccAAMNsEr9WwAAAAAAAAB9AAAAAAAAAOCPeRUAKBK8YCiX1V06UEW0+OYC1yWvWPLyRREzfeYMUgGmbGRjSdAMCxi/KBBYRNWD/rgXmMmVgMi9VVg19GSxuw2QUnBpCUzbBjDxLf76cHt0rzFF5DNRvzn+AOkAAQQGAAEJWwAHCwEAASMDAQEFXQAAgAAMgI8ACAoBKGeMlwAABQERJwBUAGUAcwB0AEcAYQBtAGUAIAAoAFUAUwBBACkALgB6AGkAcAAAABQKAQBzTZX/H4DdARIKAQArkZP/H4DdARMKAQDZXpb/H4DdARUGAQAggLaBAAA=";

            var scanDir = Path.Combine(_tempDir, "DownloadBatch");
            Directory.CreateDirectory(scanDir);

            var inner7zPath = Path.Combine(_tempDir, "inner.7z");
            File.WriteAllBytes(inner7zPath, Convert.FromBase64String(zipInside7zBase64));

            var outerZipPath = Path.Combine(scanDir, "NestedBundle.zip");
            using (var outerZip = ZipFile.Open(outerZipPath, ZipArchiveMode.Create))
            {
                outerZip.CreateEntryFromFile(inner7zPath, "USA/inner.7z");
            }

            File.Delete(inner7zPath);

            Mocker.GetMock<IDiskProvider>().Setup(d => d.FolderExists(It.IsAny<string>())).Returns<string>(Directory.Exists);
            Mocker.GetMock<IDiskProvider>().Setup(d => d.FileExists(It.IsAny<string>())).Returns<string>(File.Exists);
            Mocker.GetMock<IUnmanagedDiskScanner>().Setup(s => s.Scan(It.Is<string>(p => Directory.Exists(p))))
                .Returns<string>(dir => Directory.GetFiles(dir, "*.nes", SearchOption.AllDirectories)
                    .Select(f => new ManualImportItem
                    {
                        Path = f,
                        Name = Path.GetFileNameWithoutExtension(f)
                    })
                    .ToList());

            var items = Subject.GetMediaFiles(scanDir, null, null, false);

            items.Should().ContainSingle();
            items[0].Path.Should().EndWith("TestGame (USA).nes");
            File.Exists(outerZipPath).Should().BeTrue();
        }

        [Test]
        public void should_skip_missing_file_without_throwing_in_manual_import_command()
        {
            var missingPath = Path.Combine(_tempDir, "VanishedGame.a78");
            Mocker.GetMock<IDiskProvider>().Setup(d => d.FileExists(missingPath)).Returns(false);

            var command = new ManualImportCommand
            {
                ImportMode = ImportMode.Move,
                Files = new List<ManualImportFile>
                {
                    new ManualImportFile
                    {
                        Path = missingPath,
                        PlatformId = 1,
                        GameIds = new List<int> { 10 },
                        Quality = new QualityModel(Quality.VerifiedGoodDump)
                    }
                }
            };

            Action act = () => Subject.Execute(command);

            act.Should().NotThrow();
            Mocker.GetMock<IDiskProvider>().Verify(d => d.GetFileSize(missingPath), Times.Never);
            Mocker.GetMock<IImportApprovedGames>().Verify(
                i => i.Import(It.IsAny<List<ImportDecision>>(), It.IsAny<bool>(), It.IsAny<DownloadClientItem>(), It.IsAny<ImportMode>()),
                Times.Never);
        }

        [Test]
        public void should_populate_rom_hash_and_skip_duplicate_hash_and_game_in_manual_import_command()
        {
            var romBytes = new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 };
            var rom1 = Path.Combine(_tempDir, "Game (USA).nes");
            var rom2 = Path.Combine(_tempDir, "Game (USA) (Copy).nes");
            File.WriteAllBytes(rom1, romBytes);
            File.WriteAllBytes(rom2, romBytes);

            var libraryPath = Path.Combine(_tempDir, "Library");
            Directory.CreateDirectory(libraryPath);

            var platform = new Platform { Id = 1, Title = "Nintendo Entertainment System", TitleSlug = "nes", Path = libraryPath };
            var game1 = new Game { Id = 10, RegionNumber = 1, GameNumber = 1, Title = "Game", PlatformId = 1 };
            var game2 = new Game { Id = 11, RegionNumber = 1, GameNumber = 2, Title = "Game Alt", PlatformId = 1 };

            Mocker.GetMock<IPlatformService>().Setup(s => s.GetSeries(1)).Returns(platform);
            Mocker.GetMock<IGameService>().Setup(s => s.GetEpisodes(It.Is<IEnumerable<int>>(ids => ids.Contains(10)))).Returns(new List<Game> { game1 });
            Mocker.GetMock<IGameService>().Setup(s => s.GetEpisodes(It.Is<IEnumerable<int>>(ids => ids.Contains(11)))).Returns(new List<Game> { game2 });
            Mocker.GetMock<IMediaFileService>().Setup(m => m.GetFilesBySeries(1)).Returns(new List<RomFile>());
            Mocker.GetMock<Controllarr.Core.MediaFiles.GameImport.Aggregation.IAggregationService>()
                .Setup(a => a.Augment(It.IsAny<LocalGame>(), It.IsAny<DownloadClientItem>()))
                .Returns<LocalGame, DownloadClientItem>((le, _) => le);

            var importedGames = new List<LocalGame>();
            Mocker.GetMock<IImportApprovedGames>()
                .Setup(i => i.Import(It.IsAny<List<ImportDecision>>(), It.IsAny<bool>(), It.IsAny<DownloadClientItem>(), ImportMode.Move))
                .Returns<List<ImportDecision>, bool, DownloadClientItem, ImportMode>((decisions, _, _, _) =>
                {
                    importedGames.Add(decisions[0].LocalEpisode);
                    return new List<ImportResult>
                    {
                        new ImportResult(decisions[0], new RomFile { PlatformId = 1, RegionNumber = 1, RelativePath = "US/Game (USA).nes" })
                    };
                });

            var command = new ManualImportCommand
            {
                ImportMode = ImportMode.Move,
                Files = new List<ManualImportFile>
                {
                    new ManualImportFile { Path = rom1, PlatformId = 1, GameIds = new List<int> { 10 }, Quality = new QualityModel(Quality.VerifiedGoodDump) },
                    new ManualImportFile { Path = rom2, PlatformId = 1, GameIds = new List<int> { 11 }, Quality = new QualityModel(Quality.VerifiedGoodDump) }
                }
            };

            Subject.Execute(command);

            importedGames.Should().ContainSingle();
            importedGames[0].Path.Should().Be(rom1);
            importedGames[0].ReleaseHash.Should().NotBeNullOrWhiteSpace();
        }

        [Test]
        public void should_skip_corrupt_hashless_archive_in_manual_import_command()
        {
            var corruptZip = Path.Combine(_tempDir, "Corrupt (USA).zip");
            File.WriteAllBytes(corruptZip, new byte[] { 0x50, 0x4B, 0x03, 0x04, 0xFF });

            var libraryPath = Path.Combine(_tempDir, "Library");
            Directory.CreateDirectory(libraryPath);

            var platform = new Platform { Id = 1, Title = "Nintendo Entertainment System", TitleSlug = "nes", Path = libraryPath };
            var game = new Game { Id = 10, RegionNumber = 1, GameNumber = 1, Title = "Corrupt", PlatformId = 1 };

            Mocker.GetMock<IPlatformService>().Setup(s => s.GetSeries(1)).Returns(platform);
            Mocker.GetMock<IGameService>().Setup(s => s.GetEpisodes(It.IsAny<IEnumerable<int>>())).Returns(new List<Game> { game });
            Mocker.GetMock<Controllarr.Core.MediaFiles.GameImport.Aggregation.IAggregationService>()
                .Setup(a => a.Augment(It.IsAny<LocalGame>(), It.IsAny<DownloadClientItem>()))
                .Returns<LocalGame, DownloadClientItem>((le, _) => le);

            var command = new ManualImportCommand
            {
                ImportMode = ImportMode.Move,
                Files = new List<ManualImportFile>
                {
                    new ManualImportFile { Path = corruptZip, PlatformId = 1, GameIds = new List<int> { 10 }, Quality = new QualityModel(Quality.Unknown) }
                }
            };

            Subject.Execute(command);

            Mocker.GetMock<IImportApprovedGames>().Verify(
                i => i.Import(It.IsAny<List<ImportDecision>>(), It.IsAny<bool>(), It.IsAny<DownloadClientItem>(), It.IsAny<ImportMode>()),
                Times.Never);
        }

        [Test]
        public void should_reject_hashless_and_duplicate_scanned_items_in_get_media_files()
        {
            var scanDir = Path.Combine(_tempDir, "ScanBatch");
            Directory.CreateDirectory(scanDir);
            var rom1 = Path.Combine(scanDir, "Game1.nes");
            var rom2 = Path.Combine(scanDir, "Game2.nes");
            var rom3 = Path.Combine(scanDir, "NoHash.nes");
            File.WriteAllBytes(rom1, new byte[] { 1, 2, 3 });
            File.WriteAllBytes(rom2, new byte[] { 1, 2, 3 });
            File.WriteAllBytes(rom3, new byte[] { 4, 5, 6 });

            var platform = new Platform { Id = 1, Title = "Nintendo Entertainment System", TitleSlug = "nes", Path = Path.Combine(_tempDir, "Library") };
            Mocker.GetMock<IPlatformService>().Setup(s => s.GetSeries(1)).Returns(platform);
            Mocker.GetMock<IMediaFileService>().Setup(m => m.GetFilesBySeries(1)).Returns(new List<RomFile>());
            Mocker.GetMock<IDiskProvider>().Setup(d => d.FolderExists(scanDir)).Returns(true);
            Mocker.GetMock<IUnmanagedDiskScanner>().Setup(s => s.Scan(scanDir)).Returns(new List<ManualImportItem>
            {
                new ManualImportItem
                {
                    Path = rom1,
                    Series = platform,
                    Hashes = new Dictionary<string, string> { { "CRC32", "aaaaaaaa" } }
                },
                new ManualImportItem
                {
                    Path = rom2,
                    Series = platform,
                    Hashes = new Dictionary<string, string> { { "CRC32", "aaaaaaaa" } }
                },
                new ManualImportItem
                {
                    Path = rom3,
                    Series = platform,
                    Hashes = new Dictionary<string, string>()
                }
            });

            var unfiltered = Subject.GetMediaFiles(scanDir, null, 1, filterExistingFiles: false);
            unfiltered.Should().HaveCount(3);
            unfiltered[0].Rejections.Should().BeEmpty();
            unfiltered[1].Rejections.Should().Contain(r => r.Reason == ImportRejectionReason.DuplicateLibraryHash);
            unfiltered[2].Rejections.Should().Contain(r => r.Reason == ImportRejectionReason.UnverifiedRomHash);

            var filtered = Subject.GetMediaFiles(scanDir, null, 1, filterExistingFiles: true);
            filtered.Should().HaveCount(2);
            filtered.Select(i => i.Path).Should().NotContain(rom2);
        }

        [Test]
        public void should_mark_tracked_download_imported_and_stop_tracking_on_manual_import()
        {
            var romPath = Path.Combine(_tempDir, "HeldRom.nes");
            File.WriteAllBytes(romPath, new byte[] { 10, 20, 30, 40, 50 });

            var libraryPath = Path.Combine(_tempDir, "Library");
            Directory.CreateDirectory(libraryPath);

            var platform = new Platform { Id = 1, Title = "Nintendo Entertainment System", TitleSlug = "nes", Path = libraryPath };
            var game = new Game { Id = 10, RegionNumber = 1, GameNumber = 1, Title = "Held Rom", PlatformId = 1 };
            var downloadItem = new Controllarr.Core.Download.DownloadClientItem
            {
                DownloadId = "dl-manual-1",
                Title = "HeldRom.nes",
                CanMoveFiles = true,
                CanBeRemoved = true,
                Status = Controllarr.Core.Download.DownloadItemStatus.Completed
            };
            var trackedDownload = new Controllarr.Core.Download.TrackedDownloads.TrackedDownload
            {
                DownloadItem = downloadItem,
                State = Controllarr.Core.Download.TrackedDownloads.TrackedDownloadState.ImportBlocked,
                RemoteGame = new Controllarr.Core.Parser.Model.RemoteGame
                {
                    Series = platform,
                    Episodes = new List<Game> { game }
                }
            };

            Mocker.GetMock<Controllarr.Core.Download.TrackedDownloads.ITrackedDownloadService>()
                .Setup(t => t.Find("dl-manual-1"))
                .Returns(trackedDownload);
            Mocker.GetMock<IPlatformService>().Setup(s => s.GetSeries(1)).Returns(platform);
            Mocker.GetMock<IGameService>().Setup(s => s.GetEpisodes(It.IsAny<IEnumerable<int>>())).Returns(new List<Game> { game });
            Mocker.GetMock<Controllarr.Core.MediaFiles.GameImport.Aggregation.IAggregationService>()
                .Setup(a => a.Augment(It.IsAny<LocalGame>(), It.IsAny<Controllarr.Core.Download.DownloadClientItem>()))
                .Returns<LocalGame, Controllarr.Core.Download.DownloadClientItem>((le, _) => le);

            Mocker.GetMock<IImportApprovedGames>()
                .Setup(i => i.Import(It.IsAny<List<ImportDecision>>(), It.IsAny<bool>(), downloadItem, ImportMode.Move))
                .Returns<List<ImportDecision>, bool, Controllarr.Core.Download.DownloadClientItem, ImportMode>((decisions, _, _, _) =>
                    new List<ImportResult>
                    {
                        new ImportResult(decisions[0], new RomFile { PlatformId = 1, RegionNumber = 1, RelativePath = "US/HeldRom.nes" })
                    });

            Subject.Execute(new ManualImportCommand
            {
                ImportMode = ImportMode.Move,
                Files = new List<ManualImportFile>
                {
                    new ManualImportFile
                    {
                        Path = romPath,
                        PlatformId = 1,
                        GameIds = new List<int> { 10 },
                        DownloadId = "dl-manual-1",
                        Quality = new QualityModel(Quality.VerifiedGoodDump)
                    }
                }
            });

            trackedDownload.State.Should().Be(Controllarr.Core.Download.TrackedDownloads.TrackedDownloadState.Imported);
            Mocker.GetMock<Controllarr.Core.Download.TrackedDownloads.ITrackedDownloadService>()
                .Verify(t => t.StopTracking("dl-manual-1"), Times.Once);
        }
    }
}
