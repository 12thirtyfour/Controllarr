using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Threading;
using Controllarr.Common.Disk;
using Controllarr.Core.Dat;
using Controllarr.Core.MediaFiles;
using Controllarr.Core.MediaFiles.Commands;
using Controllarr.Core.MediaFiles.Intake;
using Controllarr.Core.MediaFiles.LibraryImport;
using Controllarr.Core.Messaging.Commands;
using Controllarr.Core.Platforms;
using Controllarr.Core.Platforms.Commands;
using Controllarr.Core.RootFolders;
using Controllarr.Core.Test.Framework;
using FluentAssertions;
using Moq;
using NUnit.Framework;

namespace Controllarr.Core.Test.LibraryImportTests
{
    [TestFixture]
    public class SmartLibraryImportServiceFixture : CoreTest<SmartLibraryImportService>
    {
        private string _tempDir;

        [SetUp]
        public void Setup()
        {
            _tempDir = Path.Combine(Path.GetTempPath(), "smart_import_test_" + Guid.NewGuid().ToString("N"));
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
        public void should_scan_and_group_verified_roms_skipping_duplicates_and_unverified()
        {
            var intakeDir = Path.Combine(_tempDir, "intake");
            Directory.CreateDirectory(intakeDir);

            var nesBytes = new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 };
            var ddBytes = new byte[] { 11, 22, 33, 44, 55, 66, 77, 88 };
            var unknownBytes = new byte[] { 99, 98, 97, 96 };

            var nesSha1 = Convert.ToHexString(SHA1.HashData(nesBytes)).ToLowerInvariant();
            var ddSha1 = Convert.ToHexString(SHA1.HashData(ddBytes)).ToLowerInvariant();

            var nesPath = Path.Combine(intakeDir, "Mario.nes");
            var dupNesPath = Path.Combine(intakeDir, "Mario_Dup.nes");
            var ddPath = Path.Combine(intakeDir, "Doshin.ndd");
            var unknownPath = Path.Combine(intakeDir, "Unknown.sfc");

            File.WriteAllBytes(nesPath, nesBytes);
            File.WriteAllBytes(dupNesPath, nesBytes);
            File.WriteAllBytes(ddPath, ddBytes);
            File.WriteAllBytes(unknownPath, unknownBytes);

            var nesPlatform = new Platform { Id = 1, CatalogId = 1001, Title = "Nintendo Entertainment System", TitleSlug = "nes", Path = Path.Combine(_tempDir, "Library", "Nintendo", "NES") };

            Mocker.GetMock<IPlatformService>().Setup(s => s.GetAllSeries()).Returns(new List<Platform> { nesPlatform });
            Mocker.GetMock<IMediaFileService>().Setup(s => s.GetFilesBySeries(1)).Returns(new List<RomFile>());
            Mocker.GetMock<IDiskProvider>().Setup(d => d.FolderExists(It.IsAny<string>())).Returns<string>(Directory.Exists);
            Mocker.GetMock<IDiskProvider>().Setup(d => d.GetFiles(intakeDir, true)).Returns(Directory.GetFiles(intakeDir, "*", SearchOption.AllDirectories));
            Mocker.GetMock<IDiskProvider>().Setup(d => d.GetFileSize(It.IsAny<string>())).Returns<string>(p => new FileInfo(p).Length);

            Mocker.GetMock<IDatCacheService>()
                .Setup(d => d.FindPlatformByHash(It.IsAny<string>(), nesSha1, It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
                .Returns(new DatEntryWithPlatform
                {
                    PlatformSlug = "nes",
                    DatEntry = new DatEntry { GameName = "Super Mario Bros. (USA)", RomName = "Super Mario Bros. (USA).nes", Sha1 = nesSha1 }
                });

            Mocker.GetMock<IDatCacheService>()
                .Setup(d => d.FindPlatformByHash(It.IsAny<string>(), ddSha1, It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
                .Returns(new DatEntryWithPlatform
                {
                    PlatformSlug = "64dd",
                    DatEntry = new DatEntry { GameName = "Kyojin no Doshin 1 (Japan)", RomName = "Kyojin no Doshin 1 (Japan).ndd", Sha1 = ddSha1 }
                });

            var scan = Subject.ScanFolder(intakeDir);

            scan.TotalFilesScanned.Should().Be(4);
            scan.VerifiedCount.Should().Be(2);
            scan.DuplicateCount.Should().Be(1);
            scan.UnverifiedCount.Should().Be(1);
            scan.Platforms.Should().HaveCount(2);
            scan.Platforms.Should().Contain(p => p.PlatformSlug == "nes" && !p.IsNewPlatform && p.VerifiedCount == 1 && p.DuplicateCount == 1);
            scan.Platforms.Should().Contain(p => p.PlatformSlug == "64dd" && p.IsNewPlatform && p.VerifiedCount == 1);
        }

        [Test]
        public void should_auto_provision_missing_platform_and_move_verified_files_leaving_unverified_untouched()
        {
            var intakeDir = Path.Combine(_tempDir, "intake");
            var rootDir = Path.Combine(_tempDir, "Library");
            var ddDestRoot = Path.Combine(rootDir, "Nintendo", "64DD");
            Directory.CreateDirectory(intakeDir);
            Directory.CreateDirectory(rootDir);

            var ddBytes = new byte[] { 11, 22, 33, 44, 55, 66, 77, 88 };
            var unknownBytes = new byte[] { 99, 98, 97, 96 };
            var ddSha1 = Convert.ToHexString(SHA1.HashData(ddBytes)).ToLowerInvariant();

            var ddPath = Path.Combine(intakeDir, "Doshin.ndd");
            var unknownPath = Path.Combine(intakeDir, "Unknown.sfc");
            File.WriteAllBytes(ddPath, ddBytes);
            File.WriteAllBytes(unknownPath, unknownBytes);

            Mocker.GetMock<IPlatformService>().Setup(s => s.GetAllSeries()).Returns(new List<Platform>());
            Mocker.GetMock<IRootFolderService>().Setup(r => r.All()).Returns(new List<RootFolder> { new RootFolder { Id = 1, Path = rootDir } });
            Mocker.GetMock<IDiskProvider>().Setup(d => d.FolderExists(It.IsAny<string>())).Returns<string>(Directory.Exists);
            Mocker.GetMock<IDiskProvider>().Setup(d => d.CreateFolder(It.IsAny<string>())).Callback<string>(p => Directory.CreateDirectory(p));
            Mocker.GetMock<IDiskProvider>().Setup(d => d.FileExists(It.IsAny<string>())).Returns<string>(File.Exists);
            Mocker.GetMock<IDiskProvider>().Setup(d => d.GetFiles(intakeDir, true)).Returns(Directory.GetFiles(intakeDir, "*", SearchOption.AllDirectories));
            Mocker.GetMock<IDiskProvider>().Setup(d => d.GetFileSize(It.IsAny<string>())).Returns<string>(p => new FileInfo(p).Length);
            Mocker.GetMock<IDiskProvider>()
                .Setup(d => d.MoveFile(It.IsAny<string>(), It.IsAny<string>(), false))
                .Callback<string, string, bool>((s, dst, _) =>
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(dst));
                    File.Move(s, dst);
                });

            Mocker.GetMock<IDatCacheService>()
                .Setup(d => d.FindPlatformByHash(It.IsAny<string>(), ddSha1, It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
                .Returns(new DatEntryWithPlatform
                {
                    PlatformSlug = "64dd",
                    DatEntry = new DatEntry { GameName = "Kyojin no Doshin 1 (Japan)", RomName = "Kyojin no Doshin 1 (Japan).ndd", Sha1 = ddSha1 }
                });

            Mocker.GetMock<IAddPlatformService>()
                .Setup(a => a.AddSeries(It.Is<Platform>(p => p.TitleSlug == "64dd")))
                .Returns(new Platform { Id = 55, CatalogId = 1006, Title = "Nintendo 64DD", TitleSlug = "64dd", Path = ddDestRoot });

            var result = Subject.ExecuteImport(new SmartImportExecuteRequest
            {
                FolderPath = intakeDir,
                RootFolderPath = rootDir,
                Mode = SmartImportMode.Move,
                AutoAddMissingPlatforms = true
            });

            result.ImportedCount.Should().Be(1);
            result.SkippedUnverifiedCount.Should().Be(1);
            result.PlatformsProvisionedCount.Should().Be(1);
            result.AffectedPlatformIds.Should().ContainSingle(id => id == 55);

            File.Exists(Path.Combine(ddDestRoot, "JPN", "Doshin.zip")).Should().BeTrue();
            File.Exists(Path.Combine(ddDestRoot, "JPN", "Doshin.ndd")).Should().BeFalse();
            File.Exists(unknownPath).Should().BeTrue();

            Mocker.GetMock<IManageCommandQueue>().Verify(
                q => q.Push(
                    It.Is<RefreshPlatformCommand>(c => c.PlatformIds.Contains(55)),
                    It.IsAny<CommandPriority>(),
                    It.IsAny<CommandTrigger>()),
                Times.Once);
        }

        [Test]
        public void should_reuse_cached_scan_id_without_rescanning_folder()
        {
            var intakeDir = Path.Combine(_tempDir, "intake");
            var rootDir = Path.Combine(_tempDir, "Library");
            var ddDestRoot = Path.Combine(rootDir, "Nintendo", "64DD");
            Directory.CreateDirectory(intakeDir);
            Directory.CreateDirectory(rootDir);

            var ddBytes = new byte[] { 15, 25, 35, 45, 55, 65, 75, 85 };
            var ddSha1 = Convert.ToHexString(SHA1.HashData(ddBytes)).ToLowerInvariant();
            File.WriteAllBytes(Path.Combine(intakeDir, "Doshin.ndd"), ddBytes);

            Mocker.GetMock<IPlatformService>().Setup(s => s.GetAllSeries()).Returns(new List<Platform>());
            Mocker.GetMock<IRootFolderService>().Setup(r => r.All()).Returns(new List<RootFolder> { new RootFolder { Id = 1, Path = rootDir } });
            Mocker.GetMock<IDiskProvider>().Setup(d => d.FolderExists(It.IsAny<string>())).Returns<string>(Directory.Exists);
            Mocker.GetMock<IDiskProvider>().Setup(d => d.CreateFolder(It.IsAny<string>())).Callback<string>(p => Directory.CreateDirectory(p));
            Mocker.GetMock<IDiskProvider>().Setup(d => d.FileExists(It.IsAny<string>())).Returns<string>(File.Exists);
            Mocker.GetMock<IDiskProvider>().Setup(d => d.GetFiles(intakeDir, true)).Returns(Directory.GetFiles(intakeDir, "*", SearchOption.AllDirectories));
            Mocker.GetMock<IDiskProvider>().Setup(d => d.GetFileSize(It.IsAny<string>())).Returns<string>(p => new FileInfo(p).Length);
            Mocker.GetMock<IDiskProvider>()
                .Setup(d => d.MoveFile(It.IsAny<string>(), It.IsAny<string>(), false))
                .Callback<string, string, bool>((s, dst, _) =>
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(dst));
                    File.Move(s, dst);
                });

            Mocker.GetMock<IDatCacheService>()
                .Setup(d => d.FindPlatformByHash(It.IsAny<string>(), ddSha1, It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
                .Returns(new DatEntryWithPlatform
                {
                    PlatformSlug = "64dd",
                    DatEntry = new DatEntry { GameName = "Kyojin no Doshin 1 (Japan)", RomName = "Kyojin no Doshin 1 (Japan).ndd", Sha1 = ddSha1 }
                });

            Mocker.GetMock<IAddPlatformService>()
                .Setup(a => a.AddSeries(It.Is<Platform>(p => p.TitleSlug == "64dd")))
                .Returns(new Platform { Id = 55, CatalogId = 1006, Title = "Nintendo 64DD", TitleSlug = "64dd", Path = ddDestRoot });

            var scan = Subject.ScanFolder(intakeDir);
            scan.ScanId.Should().NotBeNullOrWhiteSpace();
            scan.VerifiedCount.Should().Be(1);

            var result = Subject.ExecuteImport(new SmartImportExecuteRequest
            {
                FolderPath = intakeDir,
                RootFolderPath = rootDir,
                Mode = SmartImportMode.Move,
                AutoAddMissingPlatforms = true,
                ScanId = scan.ScanId
            });

            result.ImportedCount.Should().Be(1);
            Mocker.GetMock<IDatCacheService>().Verify(
                d => d.FindPlatformByHash(It.IsAny<string>(), ddSha1, It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()),
                Times.Once);
        }

        [Test]
        public void should_stream_zip_archive_single_pass_and_skip_library_duplicate_by_header_crc32()
        {
            var intakeDir = Path.Combine(_tempDir, "intake");
            var rootDir = Path.Combine(_tempDir, "Library");
            var nesDestRoot = Path.Combine(rootDir, "Nintendo", "NES");
            Directory.CreateDirectory(intakeDir);
            Directory.CreateDirectory(nesDestRoot);

            var dupBytes = new byte[] { 10, 20, 30, 40, 50, 60, 70, 80 };
            var newBytes = new byte[] { 11, 21, 31, 41, 51, 61, 71, 81 };
            var dupHashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var newHashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            using (var ms = new MemoryStream(dupBytes))
            {
                RomStreamHasher.ComputeStreamHashes(ms, dupHashes);
            }

            using (var ms = new MemoryStream(newBytes))
            {
                RomStreamHasher.ComputeStreamHashes(ms, newHashes);
            }

            var zipPath = Path.Combine(intakeDir, "NES_Pack.zip");
            using (var zip = ZipFile.Open(zipPath, ZipArchiveMode.Create))
            {
                using (var s1 = zip.CreateEntry("DupGame (USA).nes").Open())
                {
                    s1.Write(dupBytes);
                }

                using (var s2 = zip.CreateEntry("NewGame (USA).nes").Open())
                {
                    s2.Write(newBytes);
                }
            }

            var nesPlatform = new Platform
            {
                Id = 1,
                CatalogId = 1001,
                Title = "Nintendo Entertainment System",
                TitleSlug = "nes",
                Path = nesDestRoot
            };

            Mocker.GetMock<IPlatformService>().Setup(s => s.GetAllSeries()).Returns(new List<Platform> { nesPlatform });
            Mocker.GetMock<IRootFolderService>().Setup(r => r.All()).Returns(new List<RootFolder> { new RootFolder { Id = 1, Path = rootDir } });
            Mocker.GetMock<IMediaFileService>()
                .Setup(m => m.GetFilesBySeriesIds(It.IsAny<List<int>>()))
                .Returns(new List<RomFile> { new RomFile { Id = 99, PlatformId = 1, ReleaseHash = dupHashes["SHA-1"] } });
            Mocker.GetMock<IMediaFileService>()
                .Setup(m => m.GetFilesBySeries(1))
                .Returns(new List<RomFile> { new RomFile { Id = 99, PlatformId = 1, ReleaseHash = dupHashes["SHA-1"] } });

            Mocker.GetMock<IDiskProvider>().Setup(d => d.FolderExists(It.IsAny<string>())).Returns<string>(Directory.Exists);
            Mocker.GetMock<IDiskProvider>().Setup(d => d.CreateFolder(It.IsAny<string>())).Callback<string>(p => Directory.CreateDirectory(p));
            Mocker.GetMock<IDiskProvider>().Setup(d => d.FileExists(It.IsAny<string>())).Returns<string>(File.Exists);
            Mocker.GetMock<IDiskProvider>().Setup(d => d.GetFiles(intakeDir, true)).Returns(Directory.GetFiles(intakeDir, "*", SearchOption.AllDirectories));
            Mocker.GetMock<IDiskProvider>().Setup(d => d.GetFileSize(It.IsAny<string>())).Returns<string>(p => File.Exists(p) ? new FileInfo(p).Length : 0);
            Mocker.GetMock<IDiskProvider>()
                .Setup(d => d.CopyFile(It.IsAny<string>(), It.IsAny<string>(), false))
                .Callback<string, string, bool>((s, dst, _) =>
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(dst));
                    File.Copy(s, dst);
                });

            Mocker.GetMock<IDatCacheService>()
                .Setup(d => d.FindPlatformByHash(dupHashes["CRC32"], null, null, null, It.IsAny<string>()))
                .Returns(new DatEntryWithPlatform
                {
                    PlatformSlug = "nes",
                    DatEntry = new DatEntry { GameName = "DupGame (USA)", RomName = "DupGame (USA).nes", Crc32 = dupHashes["CRC32"], Sha1 = dupHashes["SHA-1"] }
                });
            Mocker.GetMock<IDatCacheService>()
                .Setup(d => d.FindPlatformByHash(It.IsAny<string>(), newHashes["SHA-1"], It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
                .Returns(new DatEntryWithPlatform
                {
                    PlatformSlug = "nes",
                    DatEntry = new DatEntry { GameName = "NewGame (USA)", RomName = "NewGame (USA).nes", Crc32 = newHashes["CRC32"], Sha1 = newHashes["SHA-1"] }
                });

            var result = Subject.ExecuteImport(new SmartImportExecuteRequest
            {
                FolderPath = intakeDir,
                RootFolderPath = rootDir,
                Mode = SmartImportMode.Move,
                AutoAddMissingPlatforms = false
            });

            result.ImportedCount.Should().Be(1);
            result.SkippedDuplicateCount.Should().Be(1);
            result.FailedCount.Should().Be(0);
            File.Exists(Path.Combine(nesDestRoot, "US", "NewGame (USA).zip")).Should().BeTrue();

            Mocker.GetMock<IDatCacheService>().Verify(
                d => d.FindPlatformByHash(It.IsAny<string>(), dupHashes["SHA-1"], It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()),
                Times.Never);
            Mocker.GetMock<IManageCommandQueue>().Verify(
                q => q.Push(
                    It.Is<RefreshPlatformCommand>(c => c.PlatformIds.Contains(1)),
                    It.IsAny<CommandPriority>(),
                    It.IsAny<CommandTrigger>()),
                Times.Once);
        }

        [Test]
        public void should_run_background_job_and_support_cancellation_and_dismissal()
        {
            var intakeDir = Path.Combine(_tempDir, "intake");
            var rootDir = Path.Combine(_tempDir, "Library");
            var nesDestRoot = Path.Combine(rootDir, "Nintendo", "NES");
            Directory.CreateDirectory(intakeDir);
            Directory.CreateDirectory(nesDestRoot);

            var romBytes = new byte[] { 1, 3, 5, 7, 9, 11, 13, 15 };
            var sha1 = Convert.ToHexString(SHA1.HashData(romBytes)).ToLowerInvariant();
            File.WriteAllBytes(Path.Combine(intakeDir, "Game.nes"), romBytes);

            var nesPlatform = new Platform { Id = 1, CatalogId = 1001, Title = "Nintendo Entertainment System", TitleSlug = "nes", Path = nesDestRoot };
            Mocker.GetMock<IPlatformService>().Setup(s => s.GetAllSeries()).Returns(new List<Platform> { nesPlatform });
            Mocker.GetMock<IRootFolderService>().Setup(r => r.All()).Returns(new List<RootFolder> { new RootFolder { Id = 1, Path = rootDir } });
            Mocker.GetMock<IMediaFileService>().Setup(m => m.GetFilesBySeriesIds(It.IsAny<List<int>>())).Returns(new List<RomFile>());
            Mocker.GetMock<IMediaFileService>().Setup(m => m.GetFilesBySeries(1)).Returns(new List<RomFile>());
            Mocker.GetMock<IDiskProvider>().Setup(d => d.FolderExists(It.IsAny<string>())).Returns<string>(Directory.Exists);
            Mocker.GetMock<IDiskProvider>().Setup(d => d.CreateFolder(It.IsAny<string>())).Callback<string>(p => Directory.CreateDirectory(p));
            Mocker.GetMock<IDiskProvider>().Setup(d => d.FileExists(It.IsAny<string>())).Returns<string>(File.Exists);
            Mocker.GetMock<IDiskProvider>().Setup(d => d.GetFiles(intakeDir, true)).Returns(Directory.GetFiles(intakeDir, "*", SearchOption.AllDirectories));
            Mocker.GetMock<IDiskProvider>().Setup(d => d.GetFileSize(It.IsAny<string>())).Returns<string>(p => File.Exists(p) ? new FileInfo(p).Length : 0);
            Mocker.GetMock<IDiskProvider>()
                .Setup(d => d.MoveFile(It.IsAny<string>(), It.IsAny<string>(), false))
                .Callback<string, string, bool>((s, dst, _) =>
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(dst));
                    File.Move(s, dst);
                });
            Mocker.GetMock<IDatCacheService>()
                .Setup(d => d.FindPlatformByHash(It.IsAny<string>(), sha1, It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
                .Returns(new DatEntryWithPlatform
                {
                    PlatformSlug = "nes",
                    DatEntry = new DatEntry { GameName = "Game (USA)", RomName = "Game (USA).nes", Sha1 = sha1 }
                });

            SmartLibraryImportCommand pushedCommand = null;
            Mocker.GetMock<IManageCommandQueue>()
                .Setup(q => q.Push(It.IsAny<SmartLibraryImportCommand>(), It.IsAny<CommandPriority>(), It.IsAny<CommandTrigger>()))
                .Callback<SmartLibraryImportCommand, CommandPriority, CommandTrigger>((cmd, _, _) => pushedCommand = cmd)
                .Returns((SmartLibraryImportCommand cmd, CommandPriority _, CommandTrigger _) => new CommandModel { Id = 12, Body = cmd });

            var started = Subject.StartJob(new SmartImportStartJobRequest
            {
                FolderPath = intakeDir,
                RootFolderPath = rootDir,
                Mode = SmartImportMode.Move,
                AutoAddMissingPlatforms = false,
                DryRun = false
            });

            pushedCommand.Should().NotBeNull();
            started.State.Should().Be(SmartImportJobState.Queued);
            Subject.DismissJob(started.JobId).Should().BeFalse();

            Subject.Execute(pushedCommand);

            var completed = Subject.GetJob(started.JobId);
            completed.State.Should().Be(SmartImportJobState.Completed);
            completed.ImportedCount.Should().Be(1);
            Subject.DismissJob(started.JobId).Should().BeTrue();
            Subject.GetJob(started.JobId).Should().BeNull();

            var cancelJob = Subject.StartJob(new SmartImportStartJobRequest
            {
                FolderPath = intakeDir,
                RootFolderPath = rootDir,
                Mode = SmartImportMode.Copy,
                DryRun = true
            });
            var cancelCmd = pushedCommand;
            Subject.CancelJob(cancelJob.JobId);
            Subject.Execute(cancelCmd);

            var cancelledStatus = Subject.GetJob(cancelJob.JobId);
            cancelledStatus.State.Should().Be(SmartImportJobState.Cancelled);
        }

        [Test]
        public void should_deduplicate_active_job_for_same_folder_and_dry_run_mode()
        {
            var intakeDir = Path.Combine(_tempDir, "intake");
            Directory.CreateDirectory(intakeDir);

            Mocker.GetMock<IManageCommandQueue>()
                .Setup(q => q.Push(It.IsAny<SmartLibraryImportCommand>(), It.IsAny<CommandPriority>(), It.IsAny<CommandTrigger>()))
                .Returns((SmartLibraryImportCommand cmd, CommandPriority _, CommandTrigger _) => new CommandModel { Id = 77, Body = cmd });

            var first = Subject.StartJob(new SmartImportStartJobRequest { FolderPath = intakeDir, DryRun = false });
            var second = Subject.StartJob(new SmartImportStartJobRequest { FolderPath = intakeDir + Path.DirectorySeparatorChar, DryRun = false });
            var preview = Subject.StartJob(new SmartImportStartJobRequest { FolderPath = intakeDir, DryRun = true });

            second.JobId.Should().Be(first.JobId);
            preview.JobId.Should().NotBe(first.JobId);

            Mocker.GetMock<IManageCommandQueue>().Verify(
                q => q.Push(It.IsAny<SmartLibraryImportCommand>(), It.IsAny<CommandPriority>(), It.IsAny<CommandTrigger>()),
                Times.Exactly(2));
        }

        [Test]
        public void should_wait_for_active_dat_catalog_update_before_scanning_folder()
        {
            var intakeDir = Path.Combine(_tempDir, "intake_wait");
            Directory.CreateDirectory(intakeDir);
            Mocker.GetMock<IDiskProvider>().Setup(d => d.FolderExists(intakeDir)).Returns(true);
            Mocker.GetMock<IDiskProvider>().Setup(d => d.GetFiles(intakeDir, true)).Returns(Array.Empty<string>());

            var pollCount = 0;
            Mocker.GetMock<IManageCommandQueue>()
                .Setup(q => q.All())
                .Returns(() =>
                {
                    pollCount++;
                    return pollCount == 1
                        ? new List<CommandModel>
                        {
                            new CommandModel
                            {
                                Id = 1,
                                Name = "UpdateDatCatalogs",
                                Status = CommandStatus.Started
                            }
                        }
                        : new List<CommandModel>();
                });

            var result = Subject.ScanFolder(intakeDir);

            result.Should().NotBeNull();
            pollCount.Should().BeGreaterThanOrEqualTo(2);
            Mocker.GetMock<IDiskProvider>().Verify(d => d.GetFiles(intakeDir, true), Times.Once());
        }
    }
}
