using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using Controllarr.Common.Disk;
using Controllarr.Common.Extensions;
using Controllarr.Core.Configuration;
using Controllarr.Core.MediaFiles;
using Controllarr.Core.MediaFiles.Events;
using Controllarr.Core.MediaFiles.GameImport;
using Controllarr.Core.Messaging.Events;
using Controllarr.Core.Platforms;
using Controllarr.Core.RootFolders;
using Controllarr.Core.Test.Framework;
using Controllarr.Test.Common;
using FizzWare.NBuilder;
using FluentAssertions;
using Moq;
using NUnit.Framework;

namespace Controllarr.Core.Test.MediaFiles.DiskScanServiceTests
{
    [TestFixture]
    public class ScanFixture : CoreTest<DiskScanService>
    {
        private Platform _series;
        private string _rootFolder;
        private string _otherSeriesFolder;

        [SetUp]
        public void Setup()
        {
            _rootFolder = @"C:\Test\TV".AsOsAgnostic();
            _otherSeriesFolder = @"C:\Test\TV\OtherSeries".AsOsAgnostic();
            var seriesFolder = @"C:\Test\TV\Series".AsOsAgnostic();

            _series = Builder<Platform>.CreateNew()
                                     .With(s => s.Path = seriesFolder)
                                     .Build();

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.FolderExists(It.IsAny<string>()))
                  .Returns(false);

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.GetParentFolder(It.IsAny<string>()))
                  .Returns((string path) => Directory.GetParent(path).FullName);

            Mocker.GetMock<IRootFolderService>()
                  .Setup(s => s.GetBestRootFolderPath(It.IsAny<string>()))
                  .Returns(_rootFolder);

            Mocker.GetMock<IMediaFileService>()
                  .Setup(s => s.GetFilesBySeries(It.IsAny<int>()))
                  .Returns(new List<RomFile>());
        }

        private void GivenRootFolder(params string[] subfolders)
        {
            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.FolderExists(_rootFolder))
                  .Returns(true);

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.GetDirectories(_rootFolder))
                  .Returns(subfolders);

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.FolderEmpty(_rootFolder))
                  .Returns(subfolders.Empty());

            foreach (var folder in subfolders)
            {
                Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.FolderExists(folder))
                  .Returns(true);
            }
        }

        private void GivenSeriesFolder()
        {
            GivenRootFolder(_series.Path);
        }

        private void GivenFiles(IEnumerable<string> files)
        {
            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.GetFiles(It.IsAny<string>(), true))
                  .Returns(files.ToArray());
        }

        [Test]
        public void should_not_scan_if_root_folder_does_not_exist()
        {
            Subject.Scan(_series);

            ExceptionVerification.ExpectedWarns(1);

            Mocker.GetMock<IDiskProvider>()
                  .Verify(v => v.GetFiles(_series.Path, true), Times.Never());

            Mocker.GetMock<IDiskProvider>()
                  .Verify(v => v.CreateFolder(_series.Path), Times.Never());

            Mocker.GetMock<IMediaFileTableCleanupService>()
                  .Verify(v => v.Clean(It.IsAny<Platform>(), It.IsAny<List<string>>()), Times.Never());
        }

        [Test]
        public void should_not_scan_if_series_root_folder_is_empty()
        {
            GivenRootFolder();

            Subject.Scan(_series);

            ExceptionVerification.ExpectedWarns(1);

            Mocker.GetMock<IDiskProvider>()
                  .Verify(v => v.GetFiles(_series.Path, true), Times.Never());

            Mocker.GetMock<IDiskProvider>()
                  .Verify(v => v.CreateFolder(_series.Path), Times.Never());

            Mocker.GetMock<IMediaFileTableCleanupService>()
                  .Verify(v => v.Clean(It.IsAny<Platform>(), It.IsAny<List<string>>()), Times.Never());

            Mocker.GetMock<IMakeImportDecision>()
                  .Verify(v => v.GetImportDecisions(It.IsAny<List<string>>(), _series, false), Times.Never());
        }

        [Test]
        public void should_create_if_series_folder_does_not_exist_but_create_folder_enabled()
        {
            GivenRootFolder(_otherSeriesFolder);

            Mocker.GetMock<IConfigService>()
                  .Setup(s => s.CreateEmptySeriesFolders)
                  .Returns(true);

            Subject.Scan(_series);

            Mocker.GetMock<IDiskProvider>()
                  .Verify(v => v.CreateFolder(_series.Path), Times.Once());
        }

        [Test]
        public void should_not_create_if_series_folder_does_not_exist_and_create_folder_disabled()
        {
            GivenRootFolder(_otherSeriesFolder);

            Mocker.GetMock<IConfigService>()
                  .Setup(s => s.CreateEmptySeriesFolders)
                  .Returns(false);

            Subject.Scan(_series);

            Mocker.GetMock<IDiskProvider>()
                  .Verify(v => v.CreateFolder(_series.Path), Times.Never());
        }

        [Test]
        public void should_clean_but_not_import_if_series_folder_does_not_exist()
        {
            GivenRootFolder(_otherSeriesFolder);

            Subject.Scan(_series);

            Mocker.GetMock<IDiskProvider>()
                  .Verify(v => v.FolderExists(_series.Path), Times.Once());

            Mocker.GetMock<IMediaFileTableCleanupService>()
                  .Verify(v => v.Clean(It.IsAny<Platform>(), It.IsAny<List<string>>()), Times.Once());

            Mocker.GetMock<IMakeImportDecision>()
                  .Verify(v => v.GetImportDecisions(It.IsAny<List<string>>(), _series, false), Times.Never());
        }

        [Test]
        public void should_not_scan_various_extras_subfolders()
        {
            GivenSeriesFolder();

            GivenFiles(new List<string>
                       {
                           Path.Combine(_series.Path, "Extras", "file1.nes").AsOsAgnostic(),
                           Path.Combine(_series.Path, "Samples", "file5.nes").AsOsAgnostic(),
                           Path.Combine(_series.Path, "Other", "file9.nes").AsOsAgnostic(),
                           Path.Combine(_series.Path, "Super Mario Bros. (USA).nes").AsOsAgnostic(),
                       });

            Subject.Scan(_series);

            Mocker.GetMock<IMakeImportDecision>()
                  .Verify(v => v.GetImportDecisions(It.Is<List<string>>(l => l.Count == 1), _series, false), Times.Once());
        }

        [Test]
        public void should_clean_but_not_import_if_series_folder_does_not_exist_and_create_folder_enabled()
        {
            GivenRootFolder(_otherSeriesFolder);

            Mocker.GetMock<IConfigService>()
                  .Setup(s => s.CreateEmptySeriesFolders)
                  .Returns(true);

            Subject.Scan(_series);

            Mocker.GetMock<IMediaFileTableCleanupService>()
                  .Verify(v => v.Clean(It.IsAny<Platform>(), It.IsAny<List<string>>()), Times.Once());

            Mocker.GetMock<IMakeImportDecision>()
                  .Verify(v => v.GetImportDecisions(It.IsAny<List<string>>(), _series, false), Times.Never());
        }

        [Test]
        public void should_find_files_at_root_of_series_folder()
        {
            GivenSeriesFolder();

            GivenFiles(new List<string>
                       {
                           Path.Combine(_series.Path, "file1.nes").AsOsAgnostic(),
                           Path.Combine(_series.Path, "s01e01.nes").AsOsAgnostic()
                       });

            Subject.Scan(_series);

            Mocker.GetMock<IMakeImportDecision>()
                  .Verify(v => v.GetImportDecisions(It.Is<List<string>>(l => l.Count == 2), _series, false), Times.Once());
        }

        [Test]
        public void should_not_scan_extras_subfolder()
        {
            GivenSeriesFolder();

            GivenFiles(new List<string>
                       {
                           Path.Combine(_series.Path, "EXTRAS", "file1.nes").AsOsAgnostic(),
                           Path.Combine(_series.Path, "Extras", "file2.nes").AsOsAgnostic(),
                           Path.Combine(_series.Path, "EXTRAs", "file3.nes").AsOsAgnostic(),
                           Path.Combine(_series.Path, "ExTrAs", "file4.nes").AsOsAgnostic(),
                           Path.Combine(_series.Path, "Season 1", "s01e01.nes").AsOsAgnostic()
                       });

            Subject.Scan(_series);

            Mocker.GetMock<IDiskProvider>()
                  .Verify(v => v.GetFiles(It.IsAny<string>(), It.IsAny<bool>()), Times.Once());

            Mocker.GetMock<IMakeImportDecision>()
                  .Verify(v => v.GetImportDecisions(It.Is<List<string>>(l => l.Count == 1), _series, false), Times.Once());
        }

        [Test]
        public void should_not_scan_AppleDouble_subfolder()
        {
            GivenSeriesFolder();

            GivenFiles(new List<string>
                       {
                           Path.Combine(_series.Path, ".AppleDouble", "file1.nes").AsOsAgnostic(),
                           Path.Combine(_series.Path, ".appledouble", "file2.nes").AsOsAgnostic(),
                           Path.Combine(_series.Path, "Season 1", "s01e01.nes").AsOsAgnostic()
                       });

            Subject.Scan(_series);

            Mocker.GetMock<IMakeImportDecision>()
                  .Verify(v => v.GetImportDecisions(It.Is<List<string>>(l => l.Count == 1), _series, false), Times.Once());
        }

        [Test]
        public void should_scan_extras_series_and_subfolders()
        {
            _series.Path = @"C:\Test\TV\Extras".AsOsAgnostic();

            GivenSeriesFolder();

            GivenFiles(new List<string>
                       {
                           Path.Combine(_series.Path, "Extras", "file1.nes").AsOsAgnostic(),
                           Path.Combine(_series.Path, ".AppleDouble", "file2.nes").AsOsAgnostic(),
                           Path.Combine(_series.Path, "Season 1", "s01e01.nes").AsOsAgnostic(),
                           Path.Combine(_series.Path, "Season 1", "s01e02.nes").AsOsAgnostic(),
                           Path.Combine(_series.Path, "Season 2", "s02e01.nes").AsOsAgnostic(),
                           Path.Combine(_series.Path, "Season 2", "s02e02.nes").AsOsAgnostic(),
                       });

            Subject.Scan(_series);

            Mocker.GetMock<IMakeImportDecision>()
                  .Verify(v => v.GetImportDecisions(It.Is<List<string>>(l => l.Count == 4), _series, false), Times.Once());
        }

        [Test]
        public void should_not_scan_subfolders_that_start_with_period()
        {
            GivenSeriesFolder();

            GivenFiles(new List<string>
                       {
                           Path.Combine(_series.Path, ".@__thumb", "file1.nes").AsOsAgnostic(),
                           Path.Combine(_series.Path, ".@__THUMB", "file2.nes").AsOsAgnostic(),
                           Path.Combine(_series.Path, ".hidden", "file2.nes").AsOsAgnostic(),
                           Path.Combine(_series.Path, "Season 1", "s01e01.nes").AsOsAgnostic()
                       });

            Subject.Scan(_series);

            Mocker.GetMock<IMakeImportDecision>()
                  .Verify(v => v.GetImportDecisions(It.Is<List<string>>(l => l.Count == 1), _series, false), Times.Once());
        }

        [Test]
        public void should_scan_files_that_start_with_period()
        {
            GivenSeriesFolder();

            GivenFiles(new List<string>
                       {
                           Path.Combine(_series.Path, "Season 1", ".s01e01.nes").AsOsAgnostic()
                       });

            Subject.Scan(_series);

            Mocker.GetMock<IMakeImportDecision>()
                  .Verify(v => v.GetImportDecisions(It.Is<List<string>>(l => l.Count == 1), _series, false), Times.Once());
        }

        [Test]
        public void should_not_scan_subfolder_of_season_folder_that_starts_with_a_period()
        {
            GivenSeriesFolder();

            GivenFiles(new List<string>
                       {
                           Path.Combine(_series.Path, "Season 1", ".@__thumb", "file1.nes").AsOsAgnostic(),
                           Path.Combine(_series.Path, "Season 1", ".@__THUMB", "file2.nes").AsOsAgnostic(),
                           Path.Combine(_series.Path, "Season 1", ".hidden", "file2.nes").AsOsAgnostic(),
                           Path.Combine(_series.Path, "Season 1", ".AppleDouble", "s01e01.nes").AsOsAgnostic(),
                           Path.Combine(_series.Path, "Season 1", "s01e01.nes").AsOsAgnostic()
                       });

            Subject.Scan(_series);

            Mocker.GetMock<IMakeImportDecision>()
                  .Verify(v => v.GetImportDecisions(It.Is<List<string>>(l => l.Count == 1), _series, false), Times.Once());
        }

        [Test]
        public void should_not_scan_Synology_eaDir()
        {
            GivenSeriesFolder();

            GivenFiles(new List<string>
                       {
                           Path.Combine(_series.Path, "@eaDir", "file1.nes").AsOsAgnostic(),
                           Path.Combine(_series.Path, "Season 1", "s01e01.nes").AsOsAgnostic()
                       });

            Subject.Scan(_series);

            Mocker.GetMock<IMakeImportDecision>()
                  .Verify(v => v.GetImportDecisions(It.Is<List<string>>(l => l.Count == 1), _series, false), Times.Once());
        }

        [Test]
        public void should_not_scan_thumb_folder()
        {
            GivenSeriesFolder();

            GivenFiles(new List<string>
                       {
                           Path.Combine(_series.Path, ".@__thumb", "file1.nes").AsOsAgnostic(),
                           Path.Combine(_series.Path, "Season 1", "s01e01.nes").AsOsAgnostic()
                       });

            Subject.Scan(_series);

            Mocker.GetMock<IMakeImportDecision>()
                  .Verify(v => v.GetImportDecisions(It.Is<List<string>>(l => l.Count == 1), _series, false), Times.Once());
        }

        [Test]
        public void should_exclude_media_artwork_subfolder()
        {
            var root = @"C:\Test\Genesis".AsOsAgnostic();
            var filtered = Subject.FilterPaths(root, new[]
            {
                Path.Combine(root, "media", "screenshots", "Busytown (Beta) (1994-08-25).png").AsOsAgnostic(),
                Path.Combine(root, "media", "box2d", "Busytown (Beta) (1994-08-25).png").AsOsAgnostic(),
                Path.Combine(root, "US", "Sonic the Hedgehog (USA).md").AsOsAgnostic()
            });

            filtered.Should().ContainSingle()
                .Which.Should().EndWith("Sonic the Hedgehog (USA).md");
        }

        [Test]
        public void should_scan_dotHack_folder()
        {
            _series.Path = @"C:\Test\TV\.hack".AsOsAgnostic();

            GivenSeriesFolder();

            GivenFiles(new List<string>
                       {
                           Path.Combine(_series.Path, "Season 1", "file1.nes").AsOsAgnostic(),
                           Path.Combine(_series.Path, "Season 1", "s01e01.nes").AsOsAgnostic()
                       });

            Subject.Scan(_series);

            Mocker.GetMock<IMakeImportDecision>()
                  .Verify(v => v.GetImportDecisions(It.Is<List<string>>(l => l.Count == 2), _series, false), Times.Once());
        }

        [Test]
        public void should_exclude_inline_extra_files()
        {
            GivenSeriesFolder();

            GivenFiles(new List<string>
                       {
                           Path.Combine(_series.Path, "Super Mario Bros. (USA).nes").AsOsAgnostic(),
                           Path.Combine(_series.Path, "The World of Pandora-other.nes").AsOsAgnostic()
                       });

            Subject.Scan(_series);

            Mocker.GetMock<IMakeImportDecision>()
                  .Verify(v => v.GetImportDecisions(It.Is<List<string>>(l => l.Count == 1), _series, false), Times.Once());
        }

        [Test]
        public void should_exclude_osx_metadata_files()
        {
            GivenSeriesFolder();

            GivenFiles(new List<string>
                       {
                           Path.Combine(_series.Path, "._24 The Status Quo Combustion.nes").AsOsAgnostic(),
                           Path.Combine(_series.Path, "24 The Status Quo Combustion.nes").AsOsAgnostic()
                       });

            Subject.Scan(_series);

            Mocker.GetMock<IMakeImportDecision>()
                  .Verify(v => v.GetImportDecisions(It.Is<List<string>>(l => l.Count == 1), _series, false), Times.Once());
        }

        [Test]
        public void should_not_scan_excluded_files()
        {
            GivenSeriesFolder();

            GivenFiles(new List<string>
            {
                Path.Combine(_series.Path, ".DS_Store").AsOsAgnostic(),
                Path.Combine(_series.Path, ".unmanic").AsOsAgnostic(),
                Path.Combine(_series.Path, ".unmanic.part").AsOsAgnostic(),
                Path.Combine(_series.Path, "24 The Status Quo Combustion.nes").AsOsAgnostic()
            });

            Subject.Scan(_series);

            Mocker.GetMock<IMakeImportDecision>()
                .Verify(v => v.GetImportDecisions(It.Is<List<string>>(l => l.Count == 1), _series, false), Times.Once());

            Mocker.GetMock<IEventAggregator>()
                .Verify(v => v.PublishEvent(It.Is<PlatformScannedEvent>(c => c.Series != null && c.PossibleExtraFiles.Count == 0)), Times.Once());
        }

        [Test]
        public void should_extract_collection_archive_with_multiple_cue_discs()
        {
            GivenSeriesFolder();

            var tempZip = Path.Combine(Path.GetTempPath(), "SegaCD_Collection_" + Guid.NewGuid() + ".zip");
            try
            {
                using (var archive = ZipFile.Open(tempZip, ZipArchiveMode.Create))
                {
                    var e1 = archive.CreateEntry("Sonic CD (USA)/Sonic CD.cue");
                    using (var s1 = e1.Open())
                    {
                        s1.Write(new byte[] { 1, 2, 3 }, 0, 3);
                    }

                    var e2 = archive.CreateEntry("Sonic CD (USA)/Sonic CD (Track 1).bin");
                    using (var s2 = e2.Open())
                    {
                        s2.Write(new byte[] { 4, 5, 6 }, 0, 3);
                    }

                    var e3 = archive.CreateEntry("Lunar (USA)/Lunar.cue");
                    using (var s3 = e3.Open())
                    {
                        s3.Write(new byte[] { 7, 8, 9 }, 0, 3);
                    }

                    var e4 = archive.CreateEntry("Lunar (USA)/Lunar (Track 1).bin");
                    using (var s4 = e4.Open())
                    {
                        s4.Write(new byte[] { 10, 11, 12 }, 0, 3);
                    }
                }

                _series.Title = "Sega CD";
                _series.CleanTitle = "Sega CD";

                Mocker.GetMock<IDiskProvider>()
                    .Setup(s => s.GetFiles(_series.Path, true))
                    .Returns(new[] { tempZip });

                Subject.Scan(_series);

                Mocker.GetMock<IDiskProvider>()
                    .Verify(s => s.SaveStream(It.IsAny<Stream>(), It.Is<string>(p => p.EndsWith("Sonic CD.cue"))), Times.Once());

                Mocker.GetMock<IDiskProvider>()
                    .Verify(s => s.SaveStream(It.IsAny<Stream>(), It.Is<string>(p => p.EndsWith("Lunar.cue"))), Times.Once());
            }
            finally
            {
                if (File.Exists(tempZip))
                {
                    File.Delete(tempZip);
                }
            }
        }

        [Test]
        public void should_not_extract_single_rom_archive_during_scan()
        {
            var tempDir = Path.Combine(Path.GetTempPath(), "SeriesScan_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            var tempZip = Path.Combine(tempDir, "Super Mario Bros (USA).zip");

            try
            {
                using (var archive = ZipFile.Open(tempZip, ZipArchiveMode.Create))
                {
                    var entry = archive.CreateEntry("Super Mario Bros (USA).nes");
                    using var stream = entry.Open();
                    stream.Write(new byte[] { 0x4E, 0x45, 0x53, 0x1A }, 0, 4);
                }

                _series.Path = tempDir;
                _series.Title = "Nintendo Entertainment System";
                _series.CleanTitle = "Nintendo Entertainment System";

                GivenSeriesFolder();

                Mocker.GetMock<IDiskProvider>()
                    .Setup(s => s.GetFiles(_series.Path, true))
                    .Returns(new[] { tempZip });

                Subject.Scan(_series);

                Mocker.GetMock<IDiskProvider>()
                    .Verify(s => s.SaveStream(It.IsAny<Stream>(), It.IsAny<string>()), Times.Never());

                Mocker.GetMock<IMakeImportDecision>()
                    .Verify(v => v.GetImportDecisions(It.Is<List<string>>(l => l.Contains(tempZip)), _series, false), Times.Once());
            }
            finally
            {
                if (Directory.Exists(tempDir))
                {
                    Directory.Delete(tempDir, true);
                }
            }
        }

        [Test]
        public void should_not_extract_multi_chip_neogeo_romset_zip_during_scan()
        {
            var tempDir = Path.Combine(Path.GetTempPath(), "NeoGeoScan_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            var tempZip = Path.Combine(tempDir, "Andro Dunos.zip");

            try
            {
                using (var archive = ZipFile.Open(tempZip, ZipArchiveMode.Create))
                {
                    for (var i = 1; i <= 18; i++)
                    {
                        var entry = archive.CreateEntry($"049-c{i}.bin");
                        using var stream = entry.Open();
                        stream.Write(new byte[] { 0x01, 0x02, 0x03, 0x04 }, 0, 4);
                    }
                }

                _series.Path = tempDir;
                _series.Title = "SNK Neo Geo";
                _series.CleanTitle = "SNK Neo Geo";
                _series.TitleSlug = "neogeo";

                GivenSeriesFolder();

                Mocker.GetMock<IDiskProvider>()
                    .Setup(s => s.GetFiles(_series.Path, true))
                    .Returns(new[] { tempZip });

                Subject.Scan(_series);

                Mocker.GetMock<IDiskProvider>()
                    .Verify(s => s.SaveStream(It.IsAny<Stream>(), It.IsAny<string>()), Times.Never());

                Mocker.GetMock<IMakeImportDecision>()
                    .Verify(v => v.GetImportDecisions(It.Is<List<string>>(l => l.Contains(tempZip)), _series, false), Times.Once());
            }
            finally
            {
                if (Directory.Exists(tempDir))
                {
                    Directory.Delete(tempDir, true);
                }
            }
        }

        [Test]
        public void should_not_delete_empty_folders_for_recently_added_platform_when_delete_empty_folders_enabled()
        {
            _series.Added = DateTime.UtcNow;
            GivenSeriesFolder();

            Mocker.GetMock<IConfigService>()
                  .Setup(s => s.DeleteEmptyFolders)
                  .Returns(true);

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.FolderEmpty(_series.Path))
                  .Returns(true);

            Subject.Scan(_series);

            Mocker.GetMock<IDiskProvider>()
                  .Verify(v => v.RemoveEmptySubfolders(It.IsAny<string>()), Times.Never());
            Mocker.GetMock<IDiskProvider>()
                  .Verify(v => v.DeleteFolder(It.IsAny<string>(), It.IsAny<bool>()), Times.Never());
        }

        [Test]
        public void should_suppress_companion_bin_tracks_referenced_by_cue_sheet()
        {
            var tempDir = Path.Combine(Path.GetTempPath(), "disk_scan_cue_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);

            try
            {
                var cuePath = Path.Combine(tempDir, "Crash 'n Burn (USA).cue");
                var bin1Path = Path.Combine(tempDir, "Crash 'n Burn (USA) (Track 1).bin");
                var bin2Path = Path.Combine(tempDir, "Crash 'n Burn (USA) (Track 2).bin");

                File.WriteAllText(
                    cuePath,
                    "FILE \"Crash 'n Burn (USA) (Track 1).bin\" BINARY\r\n  TRACK 01 MODE1/2352\r\n" +
                    "FILE \"Crash 'n Burn (USA) (Track 2).bin\" BINARY\r\n  TRACK 02 AUDIO\r\n");
                File.WriteAllBytes(bin1Path, new byte[2048]);
                File.WriteAllBytes(bin2Path, new byte[1024]);

                Mocker.GetMock<IDiskProvider>()
                    .Setup(s => s.GetFiles(tempDir, true))
                    .Returns(new[] { cuePath, bin1Path, bin2Path });

                var files = Subject.GetVideoFiles(tempDir, true);

                files.Should().ContainSingle().Which.Should().Be(cuePath);
            }
            finally
            {
                if (Directory.Exists(tempDir))
                {
                    Directory.Delete(tempDir, true);
                }
            }
        }

        [Test]
        public void should_skip_concurrent_duplicate_disk_scan_for_same_platform()
        {
            using var firstScanEntered = new System.Threading.ManualResetEventSlim(false);
            using var releaseFirstScan = new System.Threading.ManualResetEventSlim(false);
            var scanCalls = 0;

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.FolderExists(_series.Path))
                  .Returns(() =>
                  {
                      if (System.Threading.Interlocked.Increment(ref scanCalls) == 1)
                      {
                          firstScanEntered.Set();
                          releaseFirstScan.Wait(TimeSpan.FromSeconds(5));
                      }

                      return false;
                  });

            var firstTask = System.Threading.Tasks.Task.Run(() => Subject.Scan(_series));
            firstScanEntered.Wait(TimeSpan.FromSeconds(5)).Should().BeTrue();

            // Second scan for the same platform while the first is in-flight must return immediately without touching disk
            Subject.Scan(_series);

            releaseFirstScan.Set();
            firstTask.Wait(TimeSpan.FromSeconds(5));

            scanCalls.Should().Be(1);
            ExceptionVerification.ExpectedWarns(1);
        }

        [Test]
        public void should_extract_7z_and_nested_7z_in_zip_collection_archives_during_disk_scan()
        {
            const string tiny7zBase64 = "N3q8ryccAAMNfPnNEQAAAAAAAAB8AAAAAAAAAEtTMMAAJxFGq5zdckZaF5///c8gAAEEBgABCREABwsBAAEjAwEBBV0AAIAADAcACAoBVT5cEwAABQERJwBUAGUAcwB0AEcAYQBtAGUAIAAoAFUAUwBBACkALgBuAGUAcwAAABQKAQAmAGLi6X7dARIKAQAmAGLi6X7dARMKAQBx6mLi6X7dARUGAQAggLaBAAA=";
            const string solidTwoGames7zBase64 = "N3q8ryccAANxb47cnAAAAAAAAAAiAAAAAAAAABLk09QAJxFGq5zdckOZ4clXgYxLn5ZzONz/9dKAAAAAgTMHrg/PpC64D+vqngENYgON00xCPw5/Xw1HvIf3nVbm8ocIrH3pFW5JpxmLjWnJ4B0SB5gbbKM7jXqjfdcd72Y6OzGqh/NboCUBBqSDN4hVUQMmY3vBxCIpl5rRkYcB/ZYhXj91CniMJWBI4bOiLcHddomT0EaqBtru//7/1sAXBhoBCYCCAAcLAQABIwMBAQVdAACAAAyAwAoBj8Uj6AAA";

            var tempRoot = Path.Combine(Path.GetTempPath(), "disk_scan_nested_" + Guid.NewGuid().ToString("N"));
            var seriesPath = Path.Combine(tempRoot, "Nintendo - NES");
            Directory.CreateDirectory(seriesPath);

            try
            {
                var solid7zPath = Path.Combine(seriesPath, "solid_pack.7z");
                File.WriteAllBytes(solid7zPath, Convert.FromBase64String(solidTwoGames7zBase64));

                var inner7zTemp = Path.Combine(tempRoot, "inner.7z");
                File.WriteAllBytes(inner7zTemp, Convert.FromBase64String(tiny7zBase64));
                var outerZipPath = Path.Combine(seriesPath, "outer_nested.zip");
                using (var zip = ZipFile.Open(outerZipPath, ZipArchiveMode.Create))
                {
                    zip.CreateEntryFromFile(inner7zTemp, "USA/inner.7z");
                }

                File.Delete(inner7zTemp);

                var series = new Platform
                {
                    Id = 200,
                    Title = "Nintendo Entertainment System",
                    CleanTitle = "nes",
                    TitleSlug = "nes",
                    Path = seriesPath,
                    PreferredArchiveFormat = "none"
                };

                Mocker.GetMock<IRootFolderService>()
                      .Setup(s => s.GetBestRootFolderPath(It.IsAny<string>()))
                      .Returns(tempRoot);
                Mocker.GetMock<IDiskProvider>()
                      .Setup(s => s.FolderExists(It.IsAny<string>()))
                      .Returns<string>(Directory.Exists);
                Mocker.GetMock<IDiskProvider>()
                      .Setup(s => s.FolderEmpty(It.IsAny<string>()))
                      .Returns<string>(p => !Directory.Exists(p) || !Directory.EnumerateFileSystemEntries(p).Any());
                Mocker.GetMock<IDiskProvider>()
                      .Setup(s => s.CreateFolder(It.IsAny<string>()))
                      .Callback<string>(p => Directory.CreateDirectory(p));
                Mocker.GetMock<IDiskProvider>()
                      .Setup(s => s.FileExists(It.IsAny<string>()))
                      .Returns<string>(File.Exists);
                Mocker.GetMock<IDiskProvider>()
                      .Setup(s => s.GetFiles(It.IsAny<string>(), It.IsAny<bool>()))
                      .Returns<string, bool>((p, rec) => Directory.Exists(p)
                          ? Directory.GetFiles(p, "*", rec ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly)
                          : Array.Empty<string>());
                Mocker.GetMock<IDiskProvider>()
                      .Setup(s => s.GetDirectories(It.IsAny<string>()))
                      .Returns<string>(p => Directory.Exists(p) ? Directory.GetDirectories(p) : Array.Empty<string>());
                Mocker.GetMock<IDiskProvider>()
                      .Setup(s => s.SaveStream(It.IsAny<Stream>(), It.IsAny<string>()))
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
                      .Setup(s => s.DeleteFile(It.IsAny<string>()))
                      .Callback<string>(p =>
                      {
                          if (File.Exists(p))
                          {
                              File.Delete(p);
                          }
                      });

                Subject.Scan(series);

                var game1 = Path.Combine(seriesPath, "US", "Game1 (USA).nes");
                var game2 = Path.Combine(seriesPath, "EUR", "Game2 (Europe).nes");
                var game3 = Path.Combine(seriesPath, "US", "TestGame (USA).nes");

                File.Exists(game1).Should().BeTrue();
                File.ReadAllText(game1).Should().Be("NESDATA_ONE");
                File.Exists(game2).Should().BeTrue();
                File.ReadAllText(game2).Should().Be("NESDATA_TWO");
                File.Exists(game3).Should().BeTrue();
                File.ReadAllText(game3).Should().Be("NESDATA");
                File.Exists(solid7zPath).Should().BeFalse();
                File.Exists(outerZipPath).Should().BeFalse();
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
        public void should_migrate_and_merge_legacy_region_folders_and_update_mapped_paths()
        {
            var tempRoot = Path.Combine(Path.GetTempPath(), "disk_scan_migrate_" + Guid.NewGuid().ToString("N"));
            var seriesPath = Path.Combine(tempRoot, "Nintendo - NES");
            Directory.CreateDirectory(Path.Combine(seriesPath, "USA"));
            Directory.CreateDirectory(Path.Combine(seriesPath, "Homebrew"));
            Directory.CreateDirectory(Path.Combine(seriesPath, "Aftermarket"));
            Directory.CreateDirectory(Path.Combine(seriesPath, "Test & Utilities"));

            var usaFile = Path.Combine(seriesPath, "USA", "Super Mario Bros. (USA).nes");
            var hbwFile = Path.Combine(seriesPath, "Homebrew", "Blade Buster (World) (Homebrew).nes");
            var aftFile = Path.Combine(seriesPath, "Aftermarket", "Micro Mages (World) (Aftermarket).nes");
            var utilFile = Path.Combine(seriesPath, "Test & Utilities", "NTF2 Test Cart (USA).nes");

            File.WriteAllText(usaFile, "USAROM");
            File.WriteAllText(hbwFile, "HBWROM");
            File.WriteAllText(aftFile, "AFTROM");
            File.WriteAllText(utilFile, "UTILROM");

            try
            {
                var mappedFiles = new List<RomFile>
                {
                    new RomFile { Id = 1, RelativePath = Path.Combine("USA", "Super Mario Bros. (USA).nes") },
                    new RomFile { Id = 2, RelativePath = Path.Combine("Aftermarket", "Micro Mages (World) (Aftermarket).nes") }
                };

                var series = new Platform
                {
                    Id = 205,
                    Title = "Nintendo Entertainment System",
                    CleanTitle = "nes",
                    TitleSlug = "nes",
                    Path = seriesPath,
                    RegionFolder = true,
                    PreferredArchiveFormat = "none"
                };

                Mocker.GetMock<IRootFolderService>()
                      .Setup(s => s.GetBestRootFolderPath(It.IsAny<string>()))
                      .Returns(tempRoot);
                Mocker.GetMock<IMediaFileService>()
                      .Setup(s => s.GetFilesBySeries(205))
                      .Returns(mappedFiles);
                Mocker.GetMock<IDiskProvider>()
                      .Setup(s => s.FolderExists(It.IsAny<string>()))
                      .Returns<string>(Directory.Exists);
                Mocker.GetMock<IDiskProvider>()
                      .Setup(s => s.FolderEmpty(It.IsAny<string>()))
                      .Returns<string>(p => !Directory.Exists(p) || !Directory.EnumerateFileSystemEntries(p).Any());
                Mocker.GetMock<IDiskProvider>()
                      .Setup(s => s.CreateFolder(It.IsAny<string>()))
                      .Callback<string>(p => Directory.CreateDirectory(p));
                Mocker.GetMock<IDiskProvider>()
                      .Setup(s => s.FileExists(It.IsAny<string>()))
                      .Returns<string>(File.Exists);
                Mocker.GetMock<IDiskProvider>()
                      .Setup(s => s.GetFiles(It.IsAny<string>(), It.IsAny<bool>()))
                      .Returns<string, bool>((p, rec) => Directory.Exists(p)
                          ? Directory.GetFiles(p, "*", rec ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly)
                          : Array.Empty<string>());
                Mocker.GetMock<IDiskProvider>()
                      .Setup(s => s.GetDirectories(It.IsAny<string>()))
                      .Returns<string>(p => Directory.Exists(p) ? Directory.GetDirectories(p) : Array.Empty<string>());
                Mocker.GetMock<IDiskProvider>()
                      .Setup(s => s.MoveFolder(It.IsAny<string>(), It.IsAny<string>()))
                      .Callback<string, string>(Directory.Move);
                Mocker.GetMock<IDiskProvider>()
                      .Setup(s => s.MoveFile(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<bool>()))
                      .Callback<string, string, bool>((src, dest, overwrite) => File.Move(src, dest, overwrite));
                Mocker.GetMock<IDiskProvider>()
                      .Setup(s => s.DeleteFolder(It.IsAny<string>(), It.IsAny<bool>()))
                      .Callback<string, bool>((p, rec) =>
                      {
                          if (Directory.Exists(p))
                          {
                              Directory.Delete(p, rec);
                          }
                      });

                Subject.Scan(series);

                File.Exists(Path.Combine(seriesPath, "US", "Super Mario Bros. (USA).nes")).Should().BeTrue();
                File.Exists(Path.Combine(seriesPath, "Aftermarket & Homebrew", "Blade Buster (World) (Homebrew).nes")).Should().BeTrue();
                File.Exists(Path.Combine(seriesPath, "Aftermarket & Homebrew", "Micro Mages (World) (Aftermarket).nes")).Should().BeTrue();
                File.Exists(Path.Combine(seriesPath, "Utilities", "NTF2 Test Cart (USA).nes")).Should().BeTrue();

                Directory.Exists(Path.Combine(seriesPath, "USA")).Should().BeFalse();
                Directory.Exists(Path.Combine(seriesPath, "Homebrew")).Should().BeFalse();
                Directory.Exists(Path.Combine(seriesPath, "Aftermarket")).Should().BeFalse();
                Directory.Exists(Path.Combine(seriesPath, "Test & Utilities")).Should().BeFalse();

                mappedFiles[0].RelativePath.Should().Be(Path.Combine("US", "Super Mario Bros. (USA).nes"));
                mappedFiles[1].RelativePath.Should().Be(Path.Combine("Aftermarket & Homebrew", "Micro Mages (World) (Aftermarket).nes"));
                Mocker.GetMock<IMediaFileService>().Verify(s => s.Update(It.Is<List<RomFile>>(l => l.Count == 2)), Times.Once());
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
        public void should_repair_stale_legacy_relative_paths_even_when_legacy_folders_are_already_renamed()
        {
            var tempRoot = Path.Combine(Path.GetTempPath(), "disk_scan_stale_relpath_" + Guid.NewGuid().ToString("N"));
            var seriesPath = Path.Combine(tempRoot, "Nintendo - Game Boy");
            Directory.CreateDirectory(Path.Combine(seriesPath, "US"));
            var canonicalFile = Path.Combine(seriesPath, "US", "Kirby's Dream Land.zip");
            File.WriteAllText(canonicalFile, "GBROM");

            try
            {
                var mappedFiles = new List<RomFile>
                {
                    new RomFile { Id = 10, RelativePath = Path.Combine("USA", "Kirby's Dream Land.zip") }
                };

                var series = new Platform
                {
                    Id = 206,
                    Title = "Game Boy",
                    CleanTitle = "gb",
                    TitleSlug = "gb",
                    Path = seriesPath,
                    RegionFolder = true,
                    PreferredArchiveFormat = "none"
                };

                Mocker.GetMock<IRootFolderService>()
                      .Setup(s => s.GetBestRootFolderPath(It.IsAny<string>()))
                      .Returns(tempRoot);
                Mocker.GetMock<IMediaFileService>()
                      .Setup(s => s.GetFilesBySeries(206))
                      .Returns(mappedFiles);
                Mocker.GetMock<IDiskProvider>()
                      .Setup(s => s.FolderExists(It.IsAny<string>()))
                      .Returns<string>(Directory.Exists);
                Mocker.GetMock<IDiskProvider>()
                      .Setup(s => s.FolderEmpty(It.IsAny<string>()))
                      .Returns<string>(p => !Directory.Exists(p) || !Directory.EnumerateFileSystemEntries(p).Any());
                Mocker.GetMock<IDiskProvider>()
                      .Setup(s => s.FileExists(It.IsAny<string>()))
                      .Returns<string>(File.Exists);
                Mocker.GetMock<IDiskProvider>()
                      .Setup(s => s.GetFiles(It.IsAny<string>(), It.IsAny<bool>()))
                      .Returns<string, bool>((p, rec) => Directory.Exists(p)
                          ? Directory.GetFiles(p, "*", rec ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly)
                          : Array.Empty<string>());
                Mocker.GetMock<IDiskProvider>()
                      .Setup(s => s.GetDirectories(It.IsAny<string>()))
                      .Returns<string>(p => Directory.Exists(p) ? Directory.GetDirectories(p) : Array.Empty<string>());

                Subject.Scan(series);

                mappedFiles[0].RelativePath.Should().Be(Path.Combine("US", "Kirby's Dream Land.zip"));
                Mocker.GetMock<IMediaFileService>().Verify(s => s.Update(It.Is<List<RomFile>>(l => l.Count == 1)), Times.Once());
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
        public void should_skip_appledouble_zip_files_during_collection_extraction()
        {
            var tempRoot = Path.Combine(Path.GetTempPath(), $"controllarr_appledouble_{Guid.NewGuid():N}");
            var platformPath = Path.Combine(tempRoot, "Game Boy Color");
            var usDir = Path.Combine(platformPath, "US");
            Directory.CreateDirectory(usDir);

            try
            {
                var appleDoubleZip = Path.Combine(usDir, "._Super Bowling (USA).zip");
                File.WriteAllBytes(appleDoubleZip, new byte[] { 0x00, 0x05, 0x16, 0x07, 0x00, 0x02, 0x00, 0x00 });

                var series = new Platform
                {
                    Id = 207,
                    Title = "Nintendo Game Boy Color",
                    TitleSlug = "gbc",
                    Path = platformPath,
                    RegionFolder = true
                };

                Mocker.GetMock<IRootFolderService>()
                      .Setup(s => s.GetBestRootFolderPath(It.IsAny<string>()))
                      .Returns(tempRoot);
                Mocker.GetMock<IMediaFileService>()
                      .Setup(s => s.GetFilesBySeries(207))
                      .Returns(new List<RomFile>());
                Mocker.GetMock<IDiskProvider>()
                      .Setup(s => s.FolderExists(It.IsAny<string>()))
                      .Returns<string>(Directory.Exists);
                Mocker.GetMock<IDiskProvider>()
                      .Setup(s => s.FolderEmpty(It.IsAny<string>()))
                      .Returns<string>(p => !Directory.Exists(p) || !Directory.EnumerateFileSystemEntries(p).Any());
                Mocker.GetMock<IDiskProvider>()
                      .Setup(s => s.FileExists(It.IsAny<string>()))
                      .Returns<string>(File.Exists);
                Mocker.GetMock<IDiskProvider>()
                      .Setup(s => s.GetFiles(It.IsAny<string>(), It.IsAny<bool>()))
                      .Returns<string, bool>((p, rec) => Directory.Exists(p)
                          ? Directory.GetFiles(p, "*", rec ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly)
                          : Array.Empty<string>());
                Mocker.GetMock<IDiskProvider>()
                      .Setup(s => s.GetDirectories(It.IsAny<string>()))
                      .Returns<string>(p => Directory.Exists(p) ? Directory.GetDirectories(p) : Array.Empty<string>());

                Subject.Scan(series);

                File.Exists(appleDoubleZip).Should().BeTrue();
                Mocker.GetMock<IMakeImportDecision>()
                      .Verify(v => v.GetImportDecisions(It.Is<List<string>>(l => l.Count == 0), series, false), Times.Once());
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
