using System.Collections.Generic;
using System.Linq;
using Controllarr.Common.Disk;
using Controllarr.Core.Download;
using Controllarr.Core.Download.TrackedDownloads;
using Controllarr.Core.History;
using Controllarr.Core.MediaFiles;
using Controllarr.Core.MediaFiles.GameImport;
using Controllarr.Core.Messaging.Events;
using Controllarr.Core.Parser;
using Controllarr.Core.Parser.Model;
using Controllarr.Core.Platforms;
using Controllarr.Core.Test.Framework;
using Controllarr.Test.Common;
using FizzWare.NBuilder;
using FluentAssertions;
using Moq;
using NUnit.Framework;

namespace Controllarr.Core.Test.Download.CompletedDownloadServiceTests
{
    [TestFixture]
    public class ImportFixture : CoreTest<CompletedDownloadService>
    {
        private TrackedDownload _trackedDownload;
        private Game _episode1;
        private Game _episode2;
        private Game _episode3;

        [SetUp]
        public void Setup()
        {
            _episode1 = new Game { Id = 1, RegionNumber = 1, GameNumber = 1 };
            _episode2 = new Game { Id = 2, RegionNumber = 1, GameNumber = 2 };
            _episode3 = new Game { Id = 2, RegionNumber = 1, GameNumber = 3 };

            var completed = Builder<DownloadClientItem>.CreateNew()
                                                    .With(h => h.Status = DownloadItemStatus.Completed)
                                                    .With(h => h.OutputPath = new OsPath(@"C:\DropFolder\MyDownload".AsOsAgnostic()))
                                                    .With(h => h.Title = "Drone.S01E01.HDTV")
                                                    .Build();

            var remoteEpisode = BuildRemoteEpisode();

            _trackedDownload = Builder<TrackedDownload>.CreateNew()
                    .With(c => c.State = TrackedDownloadState.Downloading)
                    .With(c => c.DownloadItem = completed)
                    .With(c => c.RemoteEpisode = remoteEpisode)
                    .Build();

            Mocker.GetMock<IDownloadClient>()
              .SetupGet(c => c.Definition)
              .Returns(new DownloadClientDefinition { Id = 1, Name = "testClient" });

            Mocker.GetMock<IProvideDownloadClient>()
                  .Setup(c => c.Get(It.IsAny<int>()))
                  .Returns(Mocker.GetMock<IDownloadClient>().Object);

            Mocker.GetMock<IHistoryService>()
                  .Setup(s => s.MostRecentForDownloadId(_trackedDownload.DownloadItem.DownloadId))
                  .Returns(new GameHistory());

            Mocker.GetMock<IParsingService>()
                  .Setup(s => s.GetSeries("Drone.S01E01.HDTV"))
                  .Returns(remoteEpisode.Series);

            Mocker.GetMock<IHistoryService>()
                  .Setup(s => s.FindByDownloadId(It.IsAny<string>()))
                  .Returns(new List<GameHistory>());

            Mocker.GetMock<IProvideImportItemService>()
                  .Setup(s => s.ProvideImportItem(It.IsAny<DownloadClientItem>(), It.IsAny<DownloadClientItem>()))
                  .Returns<DownloadClientItem, DownloadClientItem>((i, p) => i);

            Mocker.GetMock<IGameService>()
                .Setup(s => s.GetEpisodes(It.IsAny<IEnumerable<int>>()))
                .Returns(new List<Game>());
        }

        private RemoteGame BuildRemoteEpisode()
        {
            return new RemoteGame
            {
                Series = new Platform(),
                Episodes = new List<Game>
                {
                    _episode1
                }
            };
        }

        private void GivenABadlyNamedDownload()
        {
            _trackedDownload.DownloadItem.DownloadId = "1234";
            _trackedDownload.DownloadItem.Title = "Droned Pilot"; // Set a badly named download
            Mocker.GetMock<IHistoryService>()
               .Setup(s => s.MostRecentForDownloadId(It.Is<string>(i => i == "1234")))
               .Returns(new GameHistory() { SourceTitle = "Droned S01E01" });

            Mocker.GetMock<IParsingService>()
               .Setup(s => s.GetSeries(It.IsAny<string>()))
               .Returns((Platform)null);

            Mocker.GetMock<IParsingService>()
                .Setup(s => s.GetSeries("Droned S01E01"))
                .Returns(BuildRemoteEpisode().Series);
        }

        private void GivenSeriesMatch()
        {
            Mocker.GetMock<IParsingService>()
                  .Setup(s => s.GetSeries(It.IsAny<string>()))
                  .Returns(_trackedDownload.RemoteEpisode.Series);
        }

        [Test]
        public void should_not_mark_as_imported_if_all_files_were_rejected()
        {
            Mocker.GetMock<IDownloadedGamesImportService>()
                .Setup(v => v.ProcessPath(It.IsAny<string>(), It.IsAny<ImportMode>(), It.IsAny<Platform>(), It.IsAny<DownloadClientItem>()))
                .Returns(new List<ImportResult>
                {
                    new ImportResult(
                        new ImportDecision(
                            new LocalGame { Path = @"C:\TestPath\Droned.S01E01.mkv", Episodes = { _episode1 } },
                            new ImportRejection(ImportRejectionReason.Unknown, "Rejected!")),
                        "Test Failure"),

                    new ImportResult(
                        new ImportDecision(
                            new LocalGame { Path = @"C:\TestPath\Droned.S01E02.mkv", Episodes = { _episode2 } },
                            new ImportRejection(ImportRejectionReason.Unknown, "Rejected!")),
                        "Test Failure")
                });

            Subject.Import(_trackedDownload);

            Mocker.GetMock<IEventAggregator>()
                .Verify(v => v.PublishEvent<DownloadCompletedEvent>(It.IsAny<DownloadCompletedEvent>()), Times.Never());

            AssertNotImported();
        }

        [Test]
        public void should_not_mark_as_imported_if_no_episodes_were_parsed()
        {
            Mocker.GetMock<IDownloadedGamesImportService>()
                  .Setup(v => v.ProcessPath(It.IsAny<string>(), It.IsAny<ImportMode>(), It.IsAny<Platform>(), It.IsAny<DownloadClientItem>()))
                  .Returns(new List<ImportResult>
                           {
                               new ImportResult(
                                   new ImportDecision(
                                       new LocalGame { Path = @"C:\TestPath\Droned.S01E01.mkv", Episodes = { _episode1 } }, new ImportRejection(ImportRejectionReason.Unknown, "Rejected!")),
                                   "Test Failure"),

                               new ImportResult(
                                   new ImportDecision(
                                       new LocalGame { Path = @"C:\TestPath\Droned.S01E02.mkv", Episodes = { _episode2 } }, new ImportRejection(ImportRejectionReason.Unknown, "Rejected!")),
                                   "Test Failure")
                           });

            _trackedDownload.RemoteEpisode.Episodes.Clear();

            Subject.Import(_trackedDownload);

            AssertNotImported();
        }

        [Test]
        public void should_not_mark_as_imported_if_all_files_were_skipped()
        {
            Mocker.GetMock<IDownloadedGamesImportService>()
                  .Setup(v => v.ProcessPath(It.IsAny<string>(), It.IsAny<ImportMode>(), It.IsAny<Platform>(), It.IsAny<DownloadClientItem>()))
                  .Returns(new List<ImportResult>
                           {
                               new ImportResult(new ImportDecision(new LocalGame { Path = @"C:\TestPath\Droned.S01E01.mkv", Episodes = { _episode1 } }), "Test Failure"),
                               new ImportResult(new ImportDecision(new LocalGame { Path = @"C:\TestPath\Droned.S01E02.mkv", Episodes = { _episode2 } }), "Test Failure")
                           });

            Subject.Import(_trackedDownload);

            AssertNotImported();
        }

        [Test]
        public void should_not_mark_as_imported_if_some_of_episodes_were_not_imported()
        {
            _trackedDownload.RemoteEpisode.Episodes = new List<Game>
            {
                new Game(),
                new Game(),
                new Game()
            };

            Mocker.GetMock<IDownloadedGamesImportService>()
                  .Setup(v => v.ProcessPath(It.IsAny<string>(), It.IsAny<ImportMode>(), It.IsAny<Platform>(), It.IsAny<DownloadClientItem>()))
                  .Returns(new List<ImportResult>
                           {
                               new ImportResult(new ImportDecision(new LocalGame { Path = @"C:\TestPath\Droned.S01E01.mkv" })),
                               new ImportResult(new ImportDecision(new LocalGame { Path = @"C:\TestPath\Droned.S01E01.mkv" }), "Test Failure"),
                               new ImportResult(new ImportDecision(new LocalGame { Path = @"C:\TestPath\Droned.S01E01.mkv" }), "Test Failure")
                           });

            Mocker.GetMock<IHistoryService>()
                  .Setup(s => s.FindByDownloadId(It.IsAny<string>()))
                  .Returns(new List<GameHistory>());

            Subject.Import(_trackedDownload);

            AssertNotImported();
        }

        [Test]
        public void should_not_mark_as_imported_if_some_of_episodes_were_not_imported_including_history()
        {
            _trackedDownload.RemoteEpisode.Episodes = new List<Game>
                                                      {
                                                          new Game(),
                                                          new Game(),
                                                          new Game()
                                                      };

            Mocker.GetMock<IDownloadedGamesImportService>()
                  .Setup(v => v.ProcessPath(It.IsAny<string>(), It.IsAny<ImportMode>(), It.IsAny<Platform>(), It.IsAny<DownloadClientItem>()))
                  .Returns(new List<ImportResult>
                           {
                               new ImportResult(new ImportDecision(new LocalGame { Path = @"C:\TestPath\Droned.S01E01.mkv" })),
                               new ImportResult(new ImportDecision(new LocalGame { Path = @"C:\TestPath\Droned.S01E01.mkv" }), "Test Failure"),
                               new ImportResult(new ImportDecision(new LocalGame { Path = @"C:\TestPath\Droned.S01E01.mkv" }), "Test Failure")
                           });

            var history = Builder<GameHistory>.CreateListOfSize(2)
                                                  .BuildList();

            Mocker.GetMock<IHistoryService>()
                  .Setup(s => s.FindByDownloadId(It.IsAny<string>()))
                  .Returns(history);

            Mocker.GetMock<ITrackedDownloadAlreadyImported>()
                  .Setup(s => s.IsImported(_trackedDownload, history))
                  .Returns(true);

            Subject.Import(_trackedDownload);

            AssertNotImported();
        }

        [Test]
        public void should_mark_as_imported_if_all_episodes_were_imported()
        {
            var episode1 = new Game { Id = 1 };
            var episode2 = new Game { Id = 2 };
            _trackedDownload.RemoteEpisode.Episodes = new List<Game> { episode1, episode2 };

            Mocker.GetMock<IDownloadedGamesImportService>()
                  .Setup(v => v.ProcessPath(It.IsAny<string>(), It.IsAny<ImportMode>(), It.IsAny<Platform>(), It.IsAny<DownloadClientItem>()))
                  .Returns(new List<ImportResult>
                           {
                               new ImportResult(
                                   new ImportDecision(
                                       new LocalGame { Path = @"C:\TestPath\Droned.S01E01.mkv", Episodes = new List<Game> { episode1 } })),

                               new ImportResult(
                                   new ImportDecision(
                                       new LocalGame { Path = @"C:\TestPath\Droned.S01E02.mkv", Episodes = new List<Game> { episode2 } }))
                           });

            Subject.Import(_trackedDownload);

            AssertImported();
        }

        [Test]
        public void should_mark_as_imported_if_all_episodes_were_imported_including_history()
        {
            var episode1 = new Game { Id = 1 };
            var episode2 = new Game { Id = 2 };
            _trackedDownload.RemoteEpisode.Episodes = new List<Game> { episode1, episode2 };

            Mocker.GetMock<IDownloadedGamesImportService>()
                .Setup(v => v.ProcessPath(It.IsAny<string>(), It.IsAny<ImportMode>(), It.IsAny<Platform>(), It.IsAny<DownloadClientItem>()))
                .Returns(
                    new List<ImportResult>
                    {
                        new ImportResult(
                            new ImportDecision(
                                new LocalGame
                                {
                                    Path = @"C:\TestPath\Droned.S01E01.mkv", Episodes = new List<Game> { episode1 }
                                })),

                        new ImportResult(
                            new ImportDecision(
                                new LocalGame
                                {
                                    Path = @"C:\TestPath\Droned.S01E02.mkv", Episodes = new List<Game> { episode2 }
                                }),
                            "Test Failure")
                    });

            var history = Builder<GameHistory>.CreateListOfSize(2)
                                                  .BuildList();

            Mocker.GetMock<IHistoryService>()
                  .Setup(s => s.FindByDownloadId(It.IsAny<string>()))
                  .Returns(history);

            Mocker.GetMock<ITrackedDownloadAlreadyImported>()
                  .Setup(s => s.IsImported(It.IsAny<TrackedDownload>(), It.IsAny<List<GameHistory>>()))
                  .Returns(true);

            Subject.Import(_trackedDownload);

            AssertImported();
        }

        [Test]
        public void should_mark_as_imported_if_double_episode_file_is_imported()
        {
            var episode1 = new Game { Id = 1 };
            var episode2 = new Game { Id = 2 };
            _trackedDownload.RemoteEpisode.Episodes = new List<Game> { episode1, episode2 };

            Mocker.GetMock<IDownloadedGamesImportService>()
                  .Setup(v => v.ProcessPath(It.IsAny<string>(), It.IsAny<ImportMode>(), It.IsAny<Platform>(), It.IsAny<DownloadClientItem>()))
                  .Returns(new List<ImportResult>
                           {
                               new ImportResult(
                                   new ImportDecision(
                                       new LocalGame { Path = @"C:\TestPath\Droned.S01E01-E02.mkv", Episodes = new List<Game> { episode1, episode2 } }))
                           });

            Subject.Import(_trackedDownload);

            AssertImported();
        }

        [Test]
        public void should_mark_as_imported_if_all_episodes_were_imported_but_extra_files_were_not()
        {
            GivenSeriesMatch();

            _trackedDownload.RemoteEpisode.Episodes = new List<Game>
                                                      {
                                                          new Game()
                                                      };

            Mocker.GetMock<IDownloadedGamesImportService>()
                  .Setup(v => v.ProcessPath(It.IsAny<string>(), It.IsAny<ImportMode>(), It.IsAny<Platform>(), It.IsAny<DownloadClientItem>()))
                  .Returns(new List<ImportResult>
                           {
                               new ImportResult(new ImportDecision(new LocalGame { Path = @"C:\TestPath\Droned.S01E01.mkv", Episodes = _trackedDownload.RemoteEpisode.Episodes })),
                               new ImportResult(new ImportDecision(new LocalGame { Path = @"C:\TestPath\Droned.S01E01.mkv" }), "Test Failure")
                           });

            Subject.Import(_trackedDownload);

            AssertImported();
        }

        [Test]
        public void should_mark_as_imported_if_the_download_can_be_tracked_using_the_source_seriesid()
        {
            GivenABadlyNamedDownload();

            Mocker.GetMock<IDownloadedGamesImportService>()
                  .Setup(v => v.ProcessPath(It.IsAny<string>(), It.IsAny<ImportMode>(), It.IsAny<Platform>(), It.IsAny<DownloadClientItem>()))
                  .Returns(new List<ImportResult>
                           {
                               new ImportResult(new ImportDecision(new LocalGame { Path = @"C:\TestPath\Droned.S01E01.mkv", Episodes = _trackedDownload.RemoteEpisode.Episodes }))
                           });

            Mocker.GetMock<IPlatformService>()
                  .Setup(v => v.GetSeries(It.IsAny<int>()))
                  .Returns(BuildRemoteEpisode().Series);

            Subject.Import(_trackedDownload);

            AssertImported();
        }

        [Test]
        public void should_block_import_and_publish_manual_interaction_event_for_dangerous_file_that_is_not_failed()
        {
            Mocker.GetMock<IDownloadedGamesImportService>()
                  .Setup(v => v.ProcessPath(It.IsAny<string>(), It.IsAny<ImportMode>(), It.IsAny<Platform>(), It.IsAny<DownloadClientItem>()))
                  .Returns(new List<ImportResult>
                           {
                               new ImportResult(
                                   new ImportDecision(
                                       new LocalGame { Path = @"C:\TestPath\Droned.exe", Episodes = { _episode1 } },
                                       new ImportRejection(ImportRejectionReason.DangerousFile, "Caution: Found potentially dangerous file with extension: .exe")),
                                   "Caution: Found potentially dangerous file with extension: .exe")
                           });

            Mocker.GetMock<IRejectedImportService>()
                  .Setup(s => s.Process(It.IsAny<TrackedDownload>(), It.IsAny<ImportResult>()))
                  .Callback<TrackedDownload, ImportResult>((td, ir) => td.Warn(new TrackedDownloadStatusMessage(td.DownloadItem.Title, ir.Errors)))
                  .Returns(true);

            Subject.Import(_trackedDownload);

            _trackedDownload.State.Should().Be(TrackedDownloadState.ImportBlocked);

            Mocker.GetMock<IEventAggregator>()
                  .Verify(v => v.PublishEvent(It.IsAny<ManualInteractionRequiredEvent>()), Times.Once());
        }

        [Test]
        public void should_fail_download_when_nothing_was_imported_and_download_client_reports_a_rejected_file()
        {
            GivenNoFilesToImport();
            GivenDownloadClientFiles("Drone.S01E01.HDTV/Drone.S01E01.HDTV.bat");

            Mocker.GetMock<IRejectedFileExtensionService>()
                  .Setup(s => s.GetRejection(It.IsAny<IEnumerable<string>>()))
                  .Returns(new ImportRejection(ImportRejectionReason.ExecutableFile, "Caution: Found executable file with extension: .bat"));

            Mocker.GetMock<IRejectedImportService>()
                  .Setup(s => s.Process(It.IsAny<TrackedDownload>(), It.IsAny<ImportResult>()))
                  .Callback<TrackedDownload, ImportResult>((td, _) => td.Fail())
                  .Returns(true);

            Subject.Import(_trackedDownload);

            _trackedDownload.State.Should().Be(TrackedDownloadState.FailedPending);
            _trackedDownload.DownloadItem.CanBeRemoved.Should().BeTrue();
        }

        [Test]
        public void should_block_import_when_download_client_reports_a_rejected_file_that_is_not_failed()
        {
            GivenNoFilesToImport();
            GivenDownloadClientFiles("Drone.S01E01.HDTV/Drone.S01E01.HDTV.bat");

            Mocker.GetMock<IRejectedFileExtensionService>()
                  .Setup(s => s.GetRejection(It.IsAny<IEnumerable<string>>()))
                  .Returns(new ImportRejection(ImportRejectionReason.ExecutableFile, "Caution: Found executable file with extension: .bat"));

            Mocker.GetMock<IRejectedImportService>()
                  .Setup(s => s.Process(It.IsAny<TrackedDownload>(), It.IsAny<ImportResult>()))
                  .Callback<TrackedDownload, ImportResult>((td, ir) => td.Warn(new TrackedDownloadStatusMessage(td.DownloadItem.Title, ir.Errors)))
                  .Returns(true);

            Subject.Import(_trackedDownload);

            _trackedDownload.State.Should().Be(TrackedDownloadState.ImportBlocked);

            Mocker.GetMock<IEventAggregator>()
                  .Verify(v => v.PublishEvent(It.IsAny<ManualInteractionRequiredEvent>()), Times.Once());
        }

        [Test]
        public void should_warn_when_nothing_was_imported_and_download_client_files_are_not_rejected()
        {
            GivenNoFilesToImport();
            GivenDownloadClientFiles("Drone.S01E01.HDTV/Drone.S01E01.HDTV.mkv");

            Subject.Import(_trackedDownload);

            _trackedDownload.State.Should().Be(TrackedDownloadState.ImportPending);
            _trackedDownload.Status.Should().Be(TrackedDownloadStatus.Warning);

            Mocker.GetMock<IRejectedImportService>()
                  .Verify(v => v.Process(It.IsAny<TrackedDownload>(), It.IsAny<ImportResult>()), Times.Never());
        }

        [Test]
        public void should_warn_when_download_client_reports_a_rejected_file_that_is_not_processed()
        {
            GivenNoFilesToImport();
            GivenDownloadClientFiles("Drone.S01E01.HDTV/Drone.S01E01.HDTV.bat");

            _trackedDownload.RemoteEpisode.Release = null;

            Mocker.GetMock<IRejectedFileExtensionService>()
                  .Setup(s => s.GetRejection(It.IsAny<IEnumerable<string>>()))
                  .Returns(new ImportRejection(ImportRejectionReason.ExecutableFile, "Caution: Found executable file with extension: .bat"));

            Mocker.GetMock<IRejectedImportService>()
                  .Setup(s => s.Process(It.IsAny<TrackedDownload>(), It.IsAny<ImportResult>()))
                  .Returns(false);

            Subject.Import(_trackedDownload);

            _trackedDownload.State.Should().Be(TrackedDownloadState.ImportPending);
            _trackedDownload.Status.Should().Be(TrackedDownloadStatus.Warning);
        }

        [Test]
        public void should_not_check_download_client_files_when_files_were_imported()
        {
            Mocker.GetMock<IDownloadedGamesImportService>()
                  .Setup(v => v.ProcessPath(It.IsAny<string>(), It.IsAny<ImportMode>(), It.IsAny<Platform>(), It.IsAny<DownloadClientItem>()))
                  .Returns(new List<ImportResult>
                           {
                               new ImportResult(new ImportDecision(new LocalGame { Path = @"C:\TestPath\Droned.S01E01.mkv", Episodes = new List<Game> { _episode1 } }))
                           });

            Subject.Import(_trackedDownload);

            Mocker.GetMock<IDownloadClient>()
                  .Verify(v => v.GetFiles(It.IsAny<DownloadClientItem>()), Times.Never());
        }

        [Test]
        public void should_fail_download_when_multiple_files_all_fail_with_auto_fail_reasons()
        {
            Mocker.GetMock<IDownloadedGamesImportService>()
                  .Setup(v => v.ProcessPath(It.IsAny<string>(), It.IsAny<ImportMode>(), It.IsAny<Platform>(), It.IsAny<DownloadClientItem>()))
                  .Returns(new List<ImportResult>
                           {
                               new ImportResult(
                                   new ImportDecision(
                                       new LocalGame { Path = @"C:\TestPath\part1.rar" },
                                       new ImportRejection(ImportRejectionReason.ArchiveFile, "Failed to extract archive")),
                                   "Failed to extract archive"),
                               new ImportResult(
                                   new ImportDecision(
                                       new LocalGame { Path = @"C:\TestPath\bad.sfc" },
                                       new ImportRejection(ImportRejectionReason.UnverifiedRomHash, "Unverified ROM hash")),
                                   "Unverified ROM hash")
                           });

            Mocker.GetMock<IRejectedImportService>()
                  .Setup(s => s.Process(It.IsAny<TrackedDownload>(), It.IsAny<ImportResult>()))
                  .Callback<TrackedDownload, ImportResult>((td, _) => td.Fail())
                  .Returns(true);

            Subject.Import(_trackedDownload);

            _trackedDownload.State.Should().Be(TrackedDownloadState.FailedPending);
            _trackedDownload.DownloadItem.CanBeRemoved.Should().BeTrue();
            Mocker.GetMock<IEventAggregator>()
                  .Verify(v => v.PublishEvent(It.IsAny<ManualInteractionRequiredEvent>()), Times.Never());
        }

        [Test]
        public void should_fail_download_when_multiple_files_fail_and_at_least_one_has_unverified_rom_hash()
        {
            Mocker.GetMock<IDownloadedGamesImportService>()
                  .Setup(v => v.ProcessPath(It.IsAny<string>(), It.IsAny<ImportMode>(), It.IsAny<Platform>(), It.IsAny<DownloadClientItem>()))
                  .Returns(new List<ImportResult>
                           {
                               new ImportResult(
                                   new ImportDecision(
                                       new LocalGame { Path = @"C:\TestPath\Track 01.bin" },
                                       new ImportRejection(ImportRejectionReason.Unknown, "Unable to identify game")),
                                   "Unable to identify game"),
                               new ImportResult(
                                   new ImportDecision(
                                       new LocalGame { Path = @"C:\TestPath\Game.cue" },
                                       new ImportRejection(ImportRejectionReason.GameAlreadyImported, "Already imported"),
                                       new ImportRejection(ImportRejectionReason.UnverifiedRomHash, "Unverified ROM hash")),
                                   "Unverified ROM hash")
                           });

            Mocker.GetMock<IRejectedImportService>()
                  .Setup(s => s.Process(It.IsAny<TrackedDownload>(), It.IsAny<ImportResult>()))
                  .Callback<TrackedDownload, ImportResult>((td, _) => td.Fail())
                  .Returns(true);

            Subject.Import(_trackedDownload);

            _trackedDownload.State.Should().Be(TrackedDownloadState.FailedPending);
            _trackedDownload.DownloadItem.CanBeRemoved.Should().BeTrue();
            Mocker.GetMock<IEventAggregator>()
                  .Verify(v => v.PublishEvent(It.IsAny<ManualInteractionRequiredEvent>()), Times.Never());
        }

        [Test]
        public void should_skip_rechecking_import_blocked_download_within_cooldown()
        {
            Mocker.GetMock<IDiskProvider>().Setup(d => d.FolderExists(It.IsAny<string>())).Returns(true);
            _trackedDownload.State = TrackedDownloadState.ImportBlocked;
            _trackedDownload.LastImportAttempt = System.DateTime.UtcNow;

            Subject.Check(_trackedDownload);

            _trackedDownload.State.Should().Be(TrackedDownloadState.ImportBlocked);
        }

        [Test]
        public void should_recheck_import_blocked_download_after_cooldown_expires()
        {
            Mocker.GetMock<IDiskProvider>().Setup(d => d.FolderExists(It.IsAny<string>())).Returns(true);
            _trackedDownload.State = TrackedDownloadState.ImportBlocked;
            _trackedDownload.LastImportAttempt = System.DateTime.UtcNow.AddMinutes(-10);

            Subject.Check(_trackedDownload);

            _trackedDownload.State.Should().Be(TrackedDownloadState.ImportPending);
        }

        [Test]
        public void should_mark_collection_download_imported_when_verified_inner_files_import_and_unverified_inner_files_fail_hash_check()
        {
            _trackedDownload.RemoteEpisode.ParsedEpisodeInfo = new ParsedGameInfo { FullSeason = true };
            _trackedDownload.RemoteEpisode.Episodes = new List<Game> { _episode1, _episode2, _episode3 };

            Mocker.GetMock<IDownloadedGamesImportService>()
                  .Setup(v => v.ProcessPath(It.IsAny<string>(), It.IsAny<ImportMode>(), It.IsAny<Platform>(), It.IsAny<DownloadClientItem>()))
                  .Returns(new List<ImportResult>
                  {
                      new ImportResult(new ImportDecision(new LocalGame { Path = @"C:\TestPath\Verified.sfc", Episodes = new List<Game> { _episode1 } })),
                      new ImportResult(
                          new ImportDecision(
                              new LocalGame { Path = @"C:\TestPath\Hashless.sfc" },
                              new ImportRejection(ImportRejectionReason.UnverifiedRomHash, "Unverified ROM Hash")),
                          "Unverified ROM Hash")
                  });

            Subject.Import(_trackedDownload);

            AssertImported();
        }

        [Test]
        public void should_fail_collection_download_when_all_inner_files_fail_hash_verification()
        {
            _trackedDownload.RemoteEpisode.ParsedEpisodeInfo = new ParsedGameInfo { FullSeason = true };

            Mocker.GetMock<IDownloadedGamesImportService>()
                  .Setup(v => v.ProcessPath(It.IsAny<string>(), It.IsAny<ImportMode>(), It.IsAny<Platform>(), It.IsAny<DownloadClientItem>()))
                  .Returns(new List<ImportResult>
                  {
                      new ImportResult(
                          new ImportDecision(
                              new LocalGame { Path = @"C:\TestPath\Unverified1.sfc" },
                              new ImportRejection(ImportRejectionReason.UnverifiedRomHash, "Unverified ROM Hash")),
                          "Unverified ROM Hash"),
                      new ImportResult(
                          new ImportDecision(
                              new LocalGame { Path = @"C:\TestPath\Unverified2.sfc" },
                              new ImportRejection(ImportRejectionReason.UnverifiedRomHash, "Unverified ROM Hash")),
                          "Unverified ROM Hash")
                  });

            Mocker.GetMock<IRejectedImportService>()
                  .Setup(s => s.Process(It.IsAny<TrackedDownload>(), It.IsAny<ImportResult>()))
                  .Callback<TrackedDownload, ImportResult>((td, _) => td.Fail())
                  .Returns(true);

            Subject.Import(_trackedDownload);

            _trackedDownload.State.Should().Be(TrackedDownloadState.FailedPending);
            _trackedDownload.DownloadItem.CanBeRemoved.Should().BeTrue();
        }

        [Test]
        public void should_mark_single_file_download_imported_when_remote_game_matches_duplicate_catalog_entries()
        {
            var primaryGame = new Game { Id = 10, Title = "Alshark" };
            var duplicateGame = new Game { Id = 11, Title = "Alshark" };
            _trackedDownload.RemoteEpisode.Episodes = new List<Game> { primaryGame, duplicateGame };

            Mocker.GetMock<IDownloadedGamesImportService>()
                  .Setup(v => v.ProcessPath(It.IsAny<string>(), It.IsAny<ImportMode>(), It.IsAny<Platform>(), It.IsAny<DownloadClientItem>()))
                  .Returns(new List<ImportResult>
                  {
                      new ImportResult(new ImportDecision(new LocalGame { Path = @"C:\TestPath\Alshark (Japan).chd", Episodes = new List<Game> { primaryGame } }))
                  });

            Subject.Import(_trackedDownload);

            AssertImported();
            Mocker.GetMock<IEventAggregator>()
                  .Verify(v => v.PublishEvent(It.IsAny<ManualInteractionRequiredEvent>()), Times.Never());
        }

        [Test]
        public void should_mark_as_imported_when_game_already_imported_and_only_skippable_rejections_remain()
        {
            var game1 = new Game { Id = 1 };
            var game2 = new Game { Id = 2 };
            _trackedDownload.RemoteEpisode.Episodes = new List<Game> { game1, game2 };

            Mocker.GetMock<IDownloadedGamesImportService>()
                  .Setup(v => v.ProcessPath(It.IsAny<string>(), It.IsAny<ImportMode>(), It.IsAny<Platform>(), It.IsAny<DownloadClientItem>()))
                  .Returns(new List<ImportResult>
                  {
                      new ImportResult(
                          new ImportDecision(
                              new LocalGame { Path = @"C:\TestPath\Zelda.sfc", Episodes = new List<Game> { game1 } },
                              new ImportRejection(ImportRejectionReason.GameAlreadyImported, "ROM file already imported")),
                          "ROM file already imported"),
                      new ImportResult(
                          new ImportDecision(
                              new LocalGame { Path = @"C:\TestPath\Palette.ips" },
                              new ImportRejection(ImportRejectionReason.UnverifiedRomHash, "Unverified ROM Hash")),
                          "Unverified ROM Hash")
                  });

            Subject.Import(_trackedDownload);

            AssertImported();
        }

        [Test]
        public void should_keep_import_blocked_when_only_unverified_or_unmonitored_rejections_exist()
        {
            var game1 = new Game { Id = 1 };
            _trackedDownload.RemoteEpisode.Episodes = new List<Game> { game1 };

            Mocker.GetMock<IDownloadedGamesImportService>()
                  .Setup(v => v.ProcessPath(It.IsAny<string>(), It.IsAny<ImportMode>(), It.IsAny<Platform>(), It.IsAny<DownloadClientItem>()))
                  .Returns(new List<ImportResult>
                  {
                      new ImportResult(
                          new ImportDecision(
                              new LocalGame { Path = @"C:\TestPath\BulkSlash.cue" },
                              new ImportRejection(ImportRejectionReason.UnverifiedRomHash, "Unverified ROM Hash")),
                          "Unverified ROM Hash")
                  });

            Subject.Import(_trackedDownload);

            AssertNotImported();
        }

        [Test]
        public void should_queue_gap_fill_search_after_collection_import_when_missing_monitored_games_remain()
        {
            var importedEp = new Game { Id = 1, PlatformId = _trackedDownload.RemoteEpisode.Series.Id, Monitored = true, RomFileId = 10 };
            var remainingMissing = new Game { Id = 2, PlatformId = _trackedDownload.RemoteEpisode.Series.Id, Monitored = true, RomFileId = 0 };
            _trackedDownload.RemoteEpisode.Episodes = new List<Game> { importedEp };
            _trackedDownload.RemoteEpisode.ParsedEpisodeInfo = new ParsedGameInfo { FullSeason = true };

            Mocker.GetMock<IGameService>()
                  .Setup(s => s.GetEpisodeBySeries(_trackedDownload.RemoteEpisode.Series.Id))
                  .Returns(new List<Game> { importedEp, remainingMissing });

            Mocker.GetMock<IDownloadedGamesImportService>()
                  .Setup(v => v.ProcessPath(It.IsAny<string>(), It.IsAny<ImportMode>(), It.IsAny<Platform>(), It.IsAny<DownloadClientItem>()))
                  .Returns(new List<ImportResult>
                  {
                      new ImportResult(new ImportDecision(new LocalGame { Path = @"C:\TestPath\Sonic.zip", Episodes = new List<Game> { importedEp } }))
                  });

            Subject.Import(_trackedDownload);

            AssertImported();
            Mocker.GetMock<Controllarr.Core.Messaging.Commands.IManageCommandQueue>()
                  .Verify(q => q.Push(
                      It.Is<Controllarr.Core.IndexerSearch.PlatformSearchCommand>(c =>
                          c.SeriesId == _trackedDownload.RemoteEpisode.Series.Id && !c.SearchCollectionFirst),
                      It.IsAny<Controllarr.Core.Messaging.Commands.CommandPriority>(),
                      It.IsAny<Controllarr.Core.Messaging.Commands.CommandTrigger>()),
                  Times.Once());
        }

        [Test]
        public void should_mark_as_imported_when_game_is_duplicate_library_hash_and_only_other_file_is_bundled_bios()
        {
            GivenSeriesMatch();

            var game = new Game { Id = 42, Title = "Top Hunter - Roddy & Cathy", RomFileId = 100 };
            _trackedDownload.RemoteEpisode.Episodes = new List<Game> { game };

            Mocker.GetMock<IDownloadedGamesImportService>()
                  .Setup(v => v.ProcessPath(It.IsAny<string>(), It.IsAny<ImportMode>(), It.IsAny<Platform>(), It.IsAny<DownloadClientItem>()))
                  .Returns(new List<ImportResult>
                  {
                      new ImportResult(
                          new ImportDecision(
                              new LocalGame { Path = @"C:\TestPath\tophuntr.zip", Episodes = new List<Game> { game } },
                              new ImportRejection(ImportRejectionReason.DuplicateLibraryHash, "ROM hash matches existing library file")),
                          "ROM hash matches existing library file"),
                      new ImportResult(
                          new ImportDecision(
                              new LocalGame { Path = @"C:\TestPath\neogeo.zip" },
                              new ImportRejection(ImportRejectionReason.NoGames, "Unable to identify BIOS archive")),
                          "Unable to identify BIOS archive")
                  });

            Subject.Import(_trackedDownload);

            AssertImported();
        }

        [Test]
        public void should_fail_and_blocklist_when_duplicate_library_hash_targets_missing_game_slot()
        {
            GivenSeriesMatch();

            var missingGame = new Game { Id = 44, Title = "Castlevania Legends", RomFileId = 0 };
            _trackedDownload.RemoteEpisode.Episodes = new List<Game> { missingGame };

            var rejectedResult = new ImportResult(
                new ImportDecision(
                    new LocalGame { Path = @"C:\TestPath\gbcastlevanialegends.zip", Episodes = new List<Game> { missingGame } },
                    new ImportRejection(ImportRejectionReason.DuplicateLibraryHash, "ROM with matching hash has already been imported")),
                "ROM with matching hash has already been imported");

            Mocker.GetMock<IDownloadedGamesImportService>()
                  .Setup(v => v.ProcessPath(It.IsAny<string>(), It.IsAny<ImportMode>(), It.IsAny<Platform>(), It.IsAny<DownloadClientItem>()))
                  .Returns(new List<ImportResult> { rejectedResult });

            Mocker.GetMock<IRejectedImportService>()
                  .Setup(v => v.Process(_trackedDownload, rejectedResult))
                  .Callback<TrackedDownload, ImportResult>((td, _) => td.Fail())
                  .Returns(true);

            Subject.Import(_trackedDownload);

            _trackedDownload.State.Should().Be(TrackedDownloadState.FailedPending);
            Mocker.GetMock<IEventAggregator>()
                  .Verify(v => v.PublishEvent(It.IsAny<DownloadCompletedEvent>()), Times.Never());
            Mocker.GetMock<IRejectedImportService>()
                  .Verify(v => v.Process(_trackedDownload, rejectedResult), Times.Once());
        }

        [Test]
        public void should_not_mark_as_imported_when_duplicate_library_hash_has_no_matched_episodes()
        {
            GivenSeriesMatch();

            _trackedDownload.RemoteEpisode.Episodes = new List<Game> { new Game { Id = 43, Title = "Requested Game" } };

            var rejectedResult = new ImportResult(
                new ImportDecision(
                    new LocalGame { Path = @"C:\TestPath\othergame.zip" },
                    new ImportRejection(ImportRejectionReason.DuplicateLibraryHash, "Wrong game hash matches existing library file")),
                "Wrong game hash matches existing library file");

            Mocker.GetMock<IDownloadedGamesImportService>()
                  .Setup(v => v.ProcessPath(It.IsAny<string>(), It.IsAny<ImportMode>(), It.IsAny<Platform>(), It.IsAny<DownloadClientItem>()))
                  .Returns(new List<ImportResult> { rejectedResult });

            Mocker.GetMock<IRejectedImportService>()
                  .Setup(v => v.Process(_trackedDownload, rejectedResult))
                  .Returns(true);

            Subject.Import(_trackedDownload);

            Mocker.GetMock<IEventAggregator>()
                  .Verify(v => v.PublishEvent(It.IsAny<DownloadCompletedEvent>()), Times.Never());
            Mocker.GetMock<IRejectedImportService>()
                  .Verify(v => v.Process(_trackedDownload, rejectedResult), Times.Once());
        }

        [Test]
        public void should_auto_fail_multi_file_download_with_empty_archive_and_no_imported_games()
        {
            var emptyArchiveResult = new ImportResult(
                new ImportDecision(
                    new LocalGame { Path = @"C:\TestPath\GTA2 - Deutsche Texte.7z" },
                    new ImportRejection(ImportRejectionReason.ArchiveFile, "Extracted archive 'GTA2 - Deutsche Texte.7z' did not contain any valid importable ROM files")),
                "Extracted archive 'GTA2 - Deutsche Texte.7z' did not contain any valid importable ROM files");

            var nonRejectedResult = new ImportResult(
                new ImportDecision(
                    new LocalGame { Path = @"C:\TestPath\readme.txt" }),
                "Skipped");

            Mocker.GetMock<IDownloadedGamesImportService>()
                  .Setup(v => v.ProcessPath(It.IsAny<string>(), It.IsAny<ImportMode>(), It.IsAny<Platform>(), It.IsAny<DownloadClientItem>()))
                  .Returns(new List<ImportResult> { emptyArchiveResult, nonRejectedResult });

            Mocker.GetMock<IRejectedImportService>()
                  .Setup(v => v.Process(_trackedDownload, emptyArchiveResult))
                  .Callback<TrackedDownload, ImportResult>((td, _) => td.Fail())
                  .Returns(true);

            Subject.Import(_trackedDownload);

            _trackedDownload.State.Should().Be(TrackedDownloadState.FailedPending);
            Mocker.GetMock<IRejectedImportService>()
                  .Verify(v => v.Process(_trackedDownload, emptyArchiveResult), Times.Once());
        }

        [Test]
        public void should_hold_multi_file_download_when_unmonitored_dat_match_is_present()
        {
            var unmonitoredMatchResult = new ImportResult(
                new ImportDecision(
                    new LocalGame { Path = @"C:\TestPath\Cave Story (USA).md" },
                    new ImportRejection(ImportRejectionReason.UnmonitoredDatMatch, "Held for review (unmonitored ROM)")),
                "Held for review (unmonitored ROM)");

            var unverifiedResult = new ImportResult(
                new ImportDecision(
                    new LocalGame { Path = @"C:\TestPath\readme.txt" },
                    new ImportRejection(ImportRejectionReason.UnverifiedRomHash, "Unverified")),
                "Unverified");

            Mocker.GetMock<IDownloadedGamesImportService>()
                  .Setup(v => v.ProcessPath(It.IsAny<string>(), It.IsAny<ImportMode>(), It.IsAny<Platform>(), It.IsAny<DownloadClientItem>()))
                  .Returns(new List<ImportResult> { unmonitoredMatchResult, unverifiedResult });

            Subject.Import(_trackedDownload);

            AssertNotImported();
            Mocker.GetMock<IRejectedImportService>()
                  .Verify(v => v.Process(It.IsAny<TrackedDownload>(), It.IsAny<ImportResult>()), Times.Never());
        }

        [Test]
        public void should_mark_collection_download_imported_when_remaining_files_are_not_quality_upgrade_or_invalid_game()
        {
            _trackedDownload.RemoteEpisode.ParsedEpisodeInfo = new ParsedGameInfo { FullSeason = true };
            _trackedDownload.RemoteEpisode.Episodes = new List<Game> { _episode1, _episode2, _episode3 };

            Mocker.GetMock<IDownloadedGamesImportService>()
                  .Setup(v => v.ProcessPath(It.IsAny<string>(), It.IsAny<ImportMode>(), It.IsAny<Platform>(), It.IsAny<DownloadClientItem>()))
                  .Returns(new List<ImportResult>
                  {
                      new ImportResult(new ImportDecision(new LocalGame { Path = @"C:\TestPath\Imported.a26", Episodes = new List<Game> { _episode1 } })),
                      new ImportResult(
                          new ImportDecision(
                              new LocalGame { Path = @"C:\TestPath\BetaGame (Proto).a26" },
                              new ImportRejection(ImportRejectionReason.NotQualityUpgrade, "Not an upgrade for existing ROM file(s). Existing quality: VerifiedGoodDump. New Quality BetaProto.")),
                          "Not an upgrade"),
                      new ImportResult(
                          new ImportDecision(
                              new LocalGame { Path = @"C:\TestPath\Unmatched.a26" },
                              new ImportRejection(ImportRejectionReason.InvalidRegionOrGame, "Invalid region or game")),
                          "Invalid region or game"),
                      new ImportResult(
                          new ImportDecision(
                              new LocalGame { Path = @"C:\TestPath\Stub.a26" },
                              new ImportRejection(ImportRejectionReason.PlatformFormatRejected, "File is less than 1KB (corrupt/stub)")),
                          "File is less than 1KB"),
                      new ImportResult(
                          new ImportDecision(
                              new LocalGame { Path = @"C:\TestPath\Duplicate.a26" },
                              new ImportRejection(ImportRejectionReason.DuplicateLibraryHash, "ROM hash matches existing library file")),
                          "Duplicate hash")
                  });

            Subject.Import(_trackedDownload);

            AssertImported();
        }

        [Test]
        public void should_not_recheck_deterministically_blocked_download_even_after_cooldown_when_output_unchanged()
        {
            var initialWriteTime = new System.DateTime(2026, 12, 20, 10, 0, 0, System.DateTimeKind.Utc);
            var currentWriteTime = initialWriteTime;
            var fullPath = _trackedDownload.DownloadItem.OutputPath.FullPath;

            Mocker.GetMock<IDiskProvider>().Setup(d => d.FileExists(fullPath)).Returns(true);
            Mocker.GetMock<IDiskProvider>().Setup(d => d.FolderExists(fullPath)).Returns(false);
            Mocker.GetMock<IDiskProvider>().Setup(d => d.FileGetLastWrite(fullPath)).Returns(() => currentWriteTime);

            Mocker.GetMock<IDownloadedGamesImportService>()
                  .Setup(v => v.ProcessPath(It.IsAny<string>(), It.IsAny<ImportMode>(), It.IsAny<Platform>(), It.IsAny<DownloadClientItem>()))
                  .Returns(new List<ImportResult>
                  {
                      new ImportResult(
                          new ImportDecision(
                              new LocalGame { Path = @"C:\TestPath\Unmonitored.a26" },
                              new ImportRejection(ImportRejectionReason.UnmonitoredDatMatch, "Unmonitored ROM")),
                          "Unmonitored ROM"),
                      new ImportResult(
                          new ImportDecision(
                              new LocalGame { Path = @"C:\TestPath\Unverified.a26" },
                              new ImportRejection(ImportRejectionReason.UnverifiedRomHash, "Unverified ROM")),
                          "Unverified ROM")
                  });

            Subject.Import(_trackedDownload);

            _trackedDownload.State.Should().Be(TrackedDownloadState.ImportBlocked);
            _trackedDownload.IsImportBlockedDeterministic.Should().BeTrue();
            _trackedDownload.BlockedOutputWriteTimeUtc.Should().Be(initialWriteTime);

            _trackedDownload.LastImportAttempt = System.DateTime.UtcNow.AddMinutes(-30);
            Subject.Check(_trackedDownload);
            _trackedDownload.State.Should().Be(TrackedDownloadState.ImportBlocked);

            currentWriteTime = initialWriteTime.AddMinutes(5);
            Subject.Check(_trackedDownload);
            _trackedDownload.State.Should().Be(TrackedDownloadState.ImportPending);
        }

        [Test]
        public void should_recheck_transiently_blocked_download_after_cooldown_expires()
        {
            var fullPath = _trackedDownload.DownloadItem.OutputPath.FullPath;
            Mocker.GetMock<IDiskProvider>().Setup(d => d.FolderExists(fullPath)).Returns(true);

            Mocker.GetMock<IDownloadedGamesImportService>()
                  .Setup(v => v.ProcessPath(It.IsAny<string>(), It.IsAny<ImportMode>(), It.IsAny<Platform>(), It.IsAny<DownloadClientItem>()))
                  .Returns(new List<ImportResult>
                  {
                      new ImportResult(
                          new ImportDecision(
                              new LocalGame { Path = @"C:\TestPath\Locked.a26" },
                              new ImportRejection(ImportRejectionReason.FileLocked, "File is locked")),
                          "File is locked"),
                      new ImportResult(
                          new ImportDecision(
                              new LocalGame { Path = @"C:\TestPath\Second.a26" },
                              new ImportRejection(ImportRejectionReason.FileLocked, "File is locked")),
                          "File is locked")
                  });

            Subject.Import(_trackedDownload);

            _trackedDownload.State.Should().Be(TrackedDownloadState.ImportBlocked);
            _trackedDownload.IsImportBlockedDeterministic.Should().BeFalse();

            _trackedDownload.LastImportAttempt = System.DateTime.UtcNow.AddMinutes(-10);
            Subject.Check(_trackedDownload);
            _trackedDownload.State.Should().Be(TrackedDownloadState.ImportPending);
        }

        [Test]
        public void should_cap_and_summarize_status_messages_when_large_multi_file_pack_is_blocked()
        {
            var results = Enumerable.Range(1, 60)
                .Select(i => new ImportResult(
                    new ImportDecision(
                        new LocalGame { Path = $@"C:\TestPath\Game_{i:00}.a26" },
                        new ImportRejection(ImportRejectionReason.UnmonitoredDatMatch, "Held for review (unmonitored ROM)")),
                    "Held for review (unmonitored ROM)"))
                .ToList();

            Mocker.GetMock<IDownloadedGamesImportService>()
                  .Setup(v => v.ProcessPath(It.IsAny<string>(), It.IsAny<ImportMode>(), It.IsAny<Platform>(), It.IsAny<DownloadClientItem>()))
                  .Returns(results);

            Subject.Import(_trackedDownload);

            _trackedDownload.State.Should().Be(TrackedDownloadState.ImportBlocked);
            _trackedDownload.StatusMessages.Should().HaveCount(22);
            _trackedDownload.StatusMessages.Last().Title.Should().Contain("40 additional skipped/rejected file(s)");
            _trackedDownload.StatusMessages.Last().Messages.Should().ContainSingle().Which.Should().Contain("40x UnmonitoredDatMatch");
        }

        private void GivenNoFilesToImport()
        {
            Mocker.GetMock<IDownloadedGamesImportService>()
                  .Setup(v => v.ProcessPath(It.IsAny<string>(), It.IsAny<ImportMode>(), It.IsAny<Platform>(), It.IsAny<DownloadClientItem>()))
                  .Returns(new List<ImportResult>());
        }

        private void GivenDownloadClientFiles(params string[] files)
        {
            Mocker.GetMock<IDownloadClient>()
                  .Setup(v => v.GetFiles(It.IsAny<DownloadClientItem>()))
                  .Returns(files.Select(f => new DownloadClientFile { RelativePath = f }).ToList());
        }

        private void AssertNotImported()
        {
            Mocker.GetMock<IEventAggregator>()
                  .Verify(v => v.PublishEvent(It.IsAny<DownloadCompletedEvent>()), Times.Never());

            _trackedDownload.State.Should().Be(TrackedDownloadState.ImportBlocked);
        }

        private void AssertImported()
        {
            Mocker.GetMock<IDownloadedGamesImportService>()
                .Verify(v => v.ProcessPath(_trackedDownload.DownloadItem.OutputPath.FullPath, ImportMode.Auto, _trackedDownload.RemoteEpisode.Series, _trackedDownload.DownloadItem), Times.Once());

            Mocker.GetMock<IEventAggregator>()
                  .Verify(v => v.PublishEvent(It.IsAny<DownloadCompletedEvent>()), Times.Once());

            _trackedDownload.State.Should().Be(TrackedDownloadState.Imported);
        }
    }
}
