using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Controllarr.Common.Disk;
using Controllarr.Core.Organizer;
using Controllarr.Core.Platforms;
using Controllarr.Core.Platforms.Commands;
using Controllarr.Core.RootFolders;
using Controllarr.Core.Test.Framework;
using Controllarr.Test.Common;
using FizzWare.NBuilder;
using FluentAssertions;
using Moq;
using NUnit.Framework;

namespace Controllarr.Core.Test.PlatformTests
{
    [TestFixture]
    public class MovePlatformServiceFixture : CoreTest<MovePlatformService>
    {
        private Platform _series;
        private MovePlatformCommand _command;
        private BulkMovePlatformCommand _bulkCommand;

        [SetUp]
        public void Setup()
        {
            _series = Builder<Platform>
                .CreateNew()
                .Build();

            _command = new MovePlatformCommand
                       {
                           PlatformId = 1,
                           SourcePath = @"C:\Test\TV\Series".AsOsAgnostic(),
                           DestinationPath = @"C:\Test\TV2\Series".AsOsAgnostic()
                       };

            _bulkCommand = new BulkMovePlatformCommand
                       {
                           Series = new List<BulkMovePlatform>
                                    {
                                        new BulkMovePlatform
                                        {
                                            PlatformId = 1,
                                            SourcePath = @"C:\Test\TV\Series".AsOsAgnostic()
                                        }
                                    },
                           DestinationRootFolder = @"C:\Test\TV2".AsOsAgnostic()
                       };

            Mocker.GetMock<IPlatformService>()
                  .Setup(s => s.GetSeries(It.IsAny<int>()))
                  .Returns(_series);

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.FolderExists(It.IsAny<string>()))
                  .Returns(true);
        }

        private void GivenFailedMove()
        {
            Mocker.GetMock<IDiskTransferService>()
                  .Setup(s => s.TransferFolder(It.IsAny<string>(), It.IsAny<string>(), TransferMode.Move))
                  .Throws<IOException>();
        }

        [Test]
        public void should_log_error_when_move_throws_an_exception()
        {
            GivenFailedMove();

            Subject.Execute(_command);

            ExceptionVerification.ExpectedErrors(1);
        }

        [Test]
        public void should_revert_series_path_on_error()
        {
            GivenFailedMove();

            Subject.Execute(_command);

            ExceptionVerification.ExpectedErrors(1);

            Mocker.GetMock<IPlatformService>()
                  .Verify(v => v.UpdateSeries(It.IsAny<Platform>(), It.IsAny<bool>(), It.IsAny<bool>()), Times.Once());
        }

        [Test]
        public void should_update_series_path_after_successful_move()
        {
            Subject.Execute(_command);

            Mocker.GetMock<IDiskTransferService>()
                  .Verify(v => v.TransferFolder(_command.SourcePath, _command.DestinationPath, TransferMode.Move), Times.Once());

            Mocker.GetMock<IPlatformService>()
                  .Verify(v => v.UpdateSeries(It.Is<Platform>(s => s.Path == _command.DestinationPath), It.IsAny<bool>(), It.IsAny<bool>()), Times.Once());
        }

        [Test]
        public void should_use_destination_path()
        {
            Subject.Execute(_command);

            Mocker.GetMock<IDiskTransferService>()
                  .Verify(v => v.TransferFolder(_command.SourcePath, _command.DestinationPath, TransferMode.Move), Times.Once());

            Mocker.GetMock<IBuildFileNames>()
                  .Verify(v => v.GetSeriesFolder(It.IsAny<Platform>(), null), Times.Never());
        }

        [Test]
        public void should_build_new_path_when_root_folder_is_provided()
        {
            var seriesFolder = "Platform";
            var expectedPath = Path.Combine(_bulkCommand.DestinationRootFolder, seriesFolder);

            Mocker.GetMock<IBuildFileNames>()
                    .Setup(s => s.GetSeriesFolder(It.IsAny<Platform>(), null))
                    .Returns(seriesFolder);

            Subject.Execute(_bulkCommand);

            Mocker.GetMock<IDiskTransferService>()
                  .Verify(v => v.TransferFolder(_bulkCommand.Series.First().SourcePath, expectedPath, TransferMode.Move), Times.Once());
        }

        [Test]
        public void should_skip_series_folder_if_it_does_not_exist_and_update_path_when_destination_exists()
        {
            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.FolderExists(_command.SourcePath))
                  .Returns(false);

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.FolderExists(_command.DestinationPath))
                  .Returns(true);

            Subject.Execute(_command);

            Mocker.GetMock<IDiskTransferService>()
                  .Verify(v => v.TransferFolder(_command.SourcePath, _command.DestinationPath, TransferMode.Move), Times.Never());

            Mocker.GetMock<IBuildFileNames>()
                  .Verify(v => v.GetSeriesFolder(It.IsAny<Platform>(), null), Times.Never());

            Mocker.GetMock<IPlatformService>()
                  .Verify(v => v.UpdateSeries(It.Is<Platform>(s => s.Path == _command.DestinationPath), It.IsAny<bool>(), It.IsAny<bool>()), Times.Once());
        }

        [Test]
        public void should_update_path_to_destination_if_neither_source_nor_destination_folder_exists()
        {
            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.FolderExists(It.IsAny<string>()))
                  .Returns(false);

            Subject.Execute(_command);

            ExceptionVerification.ExpectedWarns(1);

            Mocker.GetMock<IDiskTransferService>()
                  .Verify(v => v.TransferFolder(_command.SourcePath, _command.DestinationPath, TransferMode.Move), Times.Never());

            Mocker.GetMock<IPlatformService>()
                  .Verify(v => v.UpdateSeries(It.Is<Platform>(s => s.Path == _command.DestinationPath && s.PendingPath == null), It.IsAny<bool>(), It.IsAny<bool>()), Times.Once());
        }

        [Test]
        public void should_update_path_to_destination_when_source_path_is_invalid()
        {
            _command.SourcePath = string.Empty;

            Subject.Execute(_command);

            ExceptionVerification.ExpectedWarns(1);

            Mocker.GetMock<IPlatformService>()
                  .Verify(v => v.UpdateSeries(It.Is<Platform>(s => s.Path == _command.DestinationPath), It.IsAny<bool>(), It.IsAny<bool>()), Times.Once());
        }

        [Test]
        public void should_clear_pending_path_after_successful_move()
        {
            _series.PendingPath = _command.DestinationPath;

            Subject.Execute(_command);

            Mocker.GetMock<IPlatformService>()
                  .Verify(v => v.UpdateSeries(It.Is<Platform>(s => s.PendingPath == null), It.IsAny<bool>(), It.IsAny<bool>()), Times.Once());
        }

        [Test]
        public void should_clear_pending_path_after_failed_move()
        {
            GivenFailedMove();
            _series.PendingPath = _command.DestinationPath;

            Subject.Execute(_command);

            ExceptionVerification.ExpectedErrors(1);

            Mocker.GetMock<IPlatformService>()
                  .Verify(v => v.UpdateSeries(It.Is<Platform>(s => s.PendingPath == null), It.IsAny<bool>(), It.IsAny<bool>()), Times.Once());
        }

        [Test]
        public void should_clear_pending_path_when_already_at_destination()
        {
            _series.PendingPath = _command.DestinationPath;

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.FolderExists(It.IsAny<string>()))
                  .Returns(true);

            Subject.Execute(new MovePlatformCommand
            {
                PlatformId = 1,
                SourcePath = _command.SourcePath,
                DestinationPath = _command.SourcePath
            });

            Mocker.GetMock<IPlatformService>()
                  .Verify(v => v.UpdateSeries(It.Is<Platform>(s => s.PendingPath == null), It.IsAny<bool>(), It.IsAny<bool>()), Times.Once());
        }

        [Test]
        public void should_clean_up_empty_old_manufacturer_folder_after_moving_platform()
        {
            var rootDir = Path.Combine(Path.GetTempPath(), "controllarr_move_platform_" + Guid.NewGuid().ToString("N"));
            try
            {
                var oldManufacturer = Path.Combine(rootDir, "Panasonic");
                var sourceDir = Path.Combine(oldManufacturer, "3DO");
                var destDir = Path.Combine(rootDir, "3DO");
                Directory.CreateDirectory(sourceDir);
                File.WriteAllText(Path.Combine(sourceDir, "game.chd"), "rom");
                File.WriteAllText(Path.Combine(oldManufacturer, "Thumbs.db"), "junk");

                Mocker.GetMock<IRootFolderService>()
                      .Setup(s => s.GetBestRootFolderPath(sourceDir))
                      .Returns(rootDir);

                Mocker.GetMock<IDiskTransferService>()
                      .Setup(s => s.TransferFolder(sourceDir, destDir, TransferMode.Move))
                      .Callback(() => Directory.Move(sourceDir, destDir))
                      .Returns(TransferMode.Move);

                Subject.Execute(new MovePlatformCommand
                {
                    PlatformId = _series.Id,
                    SourcePath = sourceDir,
                    DestinationPath = destDir
                });

                Directory.Exists(oldManufacturer).Should().BeFalse();
                Directory.Exists(rootDir).Should().BeTrue();
                Directory.Exists(destDir).Should().BeTrue();
                File.Exists(Path.Combine(destDir, "game.chd")).Should().BeTrue();
            }
            finally
            {
                if (Directory.Exists(rootDir))
                {
                    Directory.Delete(rootDir, true);
                }
            }
        }

        [Test]
        public void should_preserve_old_parent_folder_when_another_platform_exists_inside_it()
        {
            var rootDir = Path.Combine(Path.GetTempPath(), "controllarr_move_platform_keep_" + Guid.NewGuid().ToString("N"));
            try
            {
                var oldManufacturer = Path.Combine(rootDir, "Panasonic");
                var sourceDir = Path.Combine(oldManufacturer, "3DO");
                var destDir = Path.Combine(rootDir, "3DO");
                var siblingDir = Path.Combine(oldManufacturer, "OtherPlatform");
                var siblingFile = Path.Combine(siblingDir, "game.rom");
                Directory.CreateDirectory(sourceDir);
                Directory.CreateDirectory(siblingDir);
                File.WriteAllText(Path.Combine(sourceDir, "game.chd"), "rom");
                File.WriteAllText(siblingFile, "other");

                Mocker.GetMock<IRootFolderService>()
                      .Setup(s => s.GetBestRootFolderPath(sourceDir))
                      .Returns(rootDir);

                Mocker.GetMock<IDiskTransferService>()
                      .Setup(s => s.TransferFolder(sourceDir, destDir, TransferMode.Move))
                      .Callback(() => Directory.Move(sourceDir, destDir))
                      .Returns(TransferMode.Move);

                Subject.Execute(new MovePlatformCommand
                {
                    PlatformId = _series.Id,
                    SourcePath = sourceDir,
                    DestinationPath = destDir
                });

                Directory.Exists(oldManufacturer).Should().BeTrue();
                File.Exists(siblingFile).Should().BeTrue();
                Directory.Exists(destDir).Should().BeTrue();
            }
            finally
            {
                if (Directory.Exists(rootDir))
                {
                    Directory.Delete(rootDir, true);
                }
            }
        }
    }
}
