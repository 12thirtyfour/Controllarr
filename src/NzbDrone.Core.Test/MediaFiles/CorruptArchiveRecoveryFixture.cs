using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FluentAssertions;
using Moq;
using NLog;
using NUnit.Framework;
using NzbDrone.Common.Disk;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.Dat;
using NzbDrone.Core.Games;
using NzbDrone.Core.IndexerSearch;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.MediaFiles.GameImport;
using NzbDrone.Core.MediaFiles.LibraryImport;
using NzbDrone.Core.MediaFiles.MediaInfo;
using NzbDrone.Core.Messaging.Commands;
using NzbDrone.Core.Messaging.Events;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Platforms;
using NzbDrone.Core.RootFolders;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.MediaFiles
{
    [TestFixture]
    public class CorruptArchiveRecoveryFixture : TestBase
    {
        [Test]
        public void should_flag_corrupt_zip_and_not_cache_hashes()
        {
            var tempDir = Path.Combine(Path.GetTempPath(), $"controllarr_corrupt_zip_{Guid.NewGuid():N}");
            Directory.CreateDirectory(tempDir);

            try
            {
                var corruptZipPath = Path.Combine(tempDir, "Shock Troopers (set 2) (shocktroa).zip");
                File.WriteAllBytes(corruptZipPath, new byte[] { 0x00, 0x01, 0x02, 0x03, 0x04, 0x05 });

                var hashCache = new FileHashCacheService();
                var scanner = new UnmanagedDiskScanner(
                    new Mock<ISeriesService>().Object,
                    new Mock<IEpisodeService>().Object,
                    new PlatformCatalogService(),
                    new Mock<IDatCacheService>().Object,
                    LogManager.GetCurrentClassLogger(),
                    fileHashCacheService: hashCache);

                var localEpisode = new LocalGame
                {
                    Path = corruptZipPath,
                    Series = new Platform { Id = 1, Title = "Neo Geo", TitleSlug = "neogeo", Path = tempDir }
                };

                scanner.VerifyAndEnrichLocalEpisode(localEpisode);

                localEpisode.IsCorruptArchive.Should().BeTrue();
                var fileInfo = new FileInfo(corruptZipPath);
                hashCache.TryGet(corruptZipPath, fileInfo.Length, fileInfo.LastWriteTimeUtc.Ticks, requireSha256: false, out _).Should().BeFalse();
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
        public void should_delete_corrupt_archive_and_queue_replacement_search_for_monitored_missing_game()
        {
            var platformPath = Path.Combine(Path.GetTempPath(), "Controllarr_ScanCorrupt_" + Guid.NewGuid().ToString("N"));
            var corruptPath = Path.Combine(platformPath, "Other Regions", "Shock Troopers (set 2) (shocktroa).zip");

            var series = new Platform
            {
                Id = 7,
                Title = "Neo Geo",
                TitleSlug = "neogeo",
                Path = platformPath
            };

            var missingGame = new Game
            {
                Id = 42,
                PlatformId = 7,
                Title = "Shock Troopers (set 2)",
                Monitored = true,
                RomFileId = 0
            };

            var diskProvider = new Mock<IDiskProvider>();
            diskProvider.Setup(d => d.FolderExists(platformPath)).Returns(true);
            diskProvider.Setup(d => d.GetFiles(platformPath, true)).Returns(new[] { corruptPath });
            diskProvider.Setup(d => d.GetFiles(platformPath, false)).Returns(Array.Empty<string>());
            diskProvider.Setup(d => d.GetDirectories(platformPath)).Returns(Array.Empty<string>());
            diskProvider.Setup(d => d.FileExists(corruptPath)).Returns(true);

            var importDecisionMaker = new Mock<IMakeImportDecision>();
            importDecisionMaker
                .Setup(m => m.GetImportDecisions(It.IsAny<List<string>>(), series, false))
                .Returns(new List<ImportDecision>
                {
                    new ImportDecision(new LocalGame
                    {
                        Path = corruptPath,
                        Series = series,
                        IsCorruptArchive = true
                    })
                });

            var importApproved = new Mock<IImportApprovedGames>();
            var episodeService = new Mock<IEpisodeService>();
            episodeService.Setup(e => e.GetEpisodeBySeries(7)).Returns(new List<Game> { missingGame });

            var commandQueue = new Mock<IManageCommandQueue>();

            var mediaFileService = new Mock<IMediaFileService>();
            mediaFileService.Setup(m => m.GetFilesBySeries(It.IsAny<int>())).Returns(new List<RomFile>());

            var scanner = new DiskScanService(
                diskProvider.Object,
                importDecisionMaker.Object,
                importApproved.Object,
                new Mock<IConfigService>().Object,
                new Mock<ISeriesService>().Object,
                mediaFileService.Object,
                new Mock<IMediaFileTableCleanupService>().Object,
                new Mock<IRootFolderService>().Object,
                new Mock<IUpdateMediaInfo>().Object,
                new Mock<IEventAggregator>().Object,
                LogManager.GetCurrentClassLogger(),
                episodeService: episodeService.Object,
                commandQueueManager: commandQueue.Object);

            scanner.Scan(series);

            diskProvider.Verify(d => d.DeleteFile(corruptPath), Times.Once);
            importApproved.Verify(i => i.Import(It.Is<List<ImportDecision>>(l => l.Count == 0), false), Times.Once);
            commandQueue.Verify(
                q => q.Push(It.Is<GameSearchCommand>(c => c.GameIds.SequenceEqual(new[] { 42 })), CommandPriority.Normal, CommandTrigger.Unspecified),
                Times.Once);
        }

        [Test]
        public void should_not_delete_outside_platform_path_or_search_unmonitored_game()
        {
            var platformPath = Path.Combine(Path.GetTempPath(), "Controllarr_ScanSafe_" + Guid.NewGuid().ToString("N"));
            var outsidePath = Path.Combine(Path.GetTempPath(), "OutsideDir", "Bad.zip");
            var insideUnmonitoredPath = Path.Combine(platformPath, "Unmonitored Game (USA).zip");

            var series = new Platform
            {
                Id = 8,
                Title = "Neo Geo",
                TitleSlug = "neogeo",
                Path = platformPath
            };

            var unmonitoredGame = new Game
            {
                Id = 99,
                PlatformId = 8,
                Title = "Unmonitored Game",
                Monitored = false,
                RomFileId = 0
            };

            var diskProvider = new Mock<IDiskProvider>();
            diskProvider.Setup(d => d.FolderExists(platformPath)).Returns(true);
            diskProvider.Setup(d => d.GetFiles(platformPath, true)).Returns(new[] { insideUnmonitoredPath });
            diskProvider.Setup(d => d.GetFiles(platformPath, false)).Returns(Array.Empty<string>());
            diskProvider.Setup(d => d.GetDirectories(platformPath)).Returns(Array.Empty<string>());
            diskProvider.Setup(d => d.FileExists(It.IsAny<string>())).Returns(true);

            var importDecisionMaker = new Mock<IMakeImportDecision>();
            importDecisionMaker
                .Setup(m => m.GetImportDecisions(It.IsAny<List<string>>(), series, false))
                .Returns(new List<ImportDecision>
                {
                    new ImportDecision(new LocalGame { Path = outsidePath, Series = series, IsCorruptArchive = true }),
                    new ImportDecision(new LocalGame { Path = insideUnmonitoredPath, Series = series, IsCorruptArchive = true, Episodes = new List<Game> { unmonitoredGame } })
                });

            var commandQueue = new Mock<IManageCommandQueue>();

            var mediaFileService = new Mock<IMediaFileService>();
            mediaFileService.Setup(m => m.GetFilesBySeries(It.IsAny<int>())).Returns(new List<RomFile>());

            var scanner = new DiskScanService(
                diskProvider.Object,
                importDecisionMaker.Object,
                new Mock<IImportApprovedGames>().Object,
                new Mock<IConfigService>().Object,
                new Mock<ISeriesService>().Object,
                mediaFileService.Object,
                new Mock<IMediaFileTableCleanupService>().Object,
                new Mock<IRootFolderService>().Object,
                new Mock<IUpdateMediaInfo>().Object,
                new Mock<IEventAggregator>().Object,
                LogManager.GetCurrentClassLogger(),
                episodeService: new Mock<IEpisodeService>().Object,
                commandQueueManager: commandQueue.Object);

            scanner.Scan(series);

            diskProvider.Verify(d => d.DeleteFile(outsidePath), Times.Never);
            diskProvider.Verify(d => d.DeleteFile(insideUnmonitoredPath), Times.Once);
            commandQueue.Verify(q => q.Push(It.IsAny<GameSearchCommand>(), It.IsAny<CommandPriority>(), It.IsAny<CommandTrigger>()), Times.Never);
        }
    }
}
