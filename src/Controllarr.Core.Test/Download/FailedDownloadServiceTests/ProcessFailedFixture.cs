using System.Collections.Generic;
using Controllarr.Common.Disk;
using Controllarr.Core.Download;
using Controllarr.Core.Download.TrackedDownloads;
using Controllarr.Core.History;
using Controllarr.Core.Messaging.Events;
using Controllarr.Core.Parser.Model;
using Controllarr.Core.Platforms;
using Controllarr.Core.Test.Framework;
using Controllarr.Test.Common;
using FizzWare.NBuilder;
using FluentAssertions;
using Moq;
using NUnit.Framework;

namespace Controllarr.Core.Test.Download.FailedDownloadServiceTests
{
    [TestFixture]
    public class ProcessFailedFixture : CoreTest<FailedDownloadService>
    {
        private TrackedDownload _trackedDownload;
        private List<GameHistory> _grabHistory;

        [SetUp]
        public void Setup()
        {
            var completed = Builder<DownloadClientItem>.CreateNew()
                                                    .With(h => h.Status = DownloadItemStatus.Completed)
                                                    .With(h => h.OutputPath = new OsPath(@"C:\DropFolder\MyDownload".AsOsAgnostic()))
                                                    .With(h => h.Title = "Drone.S01E01.HDTV")
                                                    .Build();

            _grabHistory = Builder<GameHistory>.CreateListOfSize(2).BuildList();

            var remoteEpisode = new RemoteGame
            {
                Series = new Platform(),
                Episodes = new List<Game> { new Game { Id = 1 } }
            };

            _trackedDownload = Builder<TrackedDownload>.CreateNew()
                    .With(c => c.State = TrackedDownloadState.FailedPending)
                    .With(c => c.DownloadItem = completed)
                    .With(c => c.RemoteEpisode = remoteEpisode)
                    .Build();

            Mocker.GetMock<IHistoryService>()
                  .Setup(s => s.Find(_trackedDownload.DownloadItem.DownloadId, GameHistoryEventType.Grabbed))
                  .Returns(_grabHistory);
        }

        [Test]
        public void should_mark_failed_if_encrypted()
        {
            _trackedDownload.DownloadItem.IsEncrypted = true;

            Subject.ProcessFailed(_trackedDownload);

            AssertDownloadFailed();
        }

        [Test]
        public void should_mark_failed_if_download_item_is_failed()
        {
            _trackedDownload.DownloadItem.Status = DownloadItemStatus.Failed;

            Subject.ProcessFailed(_trackedDownload);

            AssertDownloadFailed();
        }

        [Test]
        public void should_include_tracked_download_in_message()
        {
            _trackedDownload.DownloadItem.Status = DownloadItemStatus.Failed;

            Subject.ProcessFailed(_trackedDownload);

            Mocker.GetMock<IEventAggregator>()
                  .Verify(v => v.PublishEvent(It.Is<DownloadFailedEvent>(c => c.TrackedDownload != null)), Times.Once());

            AssertDownloadFailed();
        }

        [Test]
        public void should_propagate_skip_redownload_when_marking_history_item_with_download_id_as_failed()
        {
            var history = Builder<GameHistory>.CreateNew()
                .With(h => h.Id = 99)
                .With(h => h.EventType = GameHistoryEventType.Grabbed)
                .With(h => h.DownloadId = "dl-99")
                .Build();

            Mocker.GetMock<IHistoryService>()
                  .Setup(s => s.Get(99))
                  .Returns(history);
            Mocker.GetMock<IHistoryService>()
                  .Setup(s => s.Find("dl-99", GameHistoryEventType.Grabbed))
                  .Returns(new List<GameHistory> { history });

            Subject.MarkAsFailed(99, "Manual failure", skipRedownload: true);

            Mocker.GetMock<IEventAggregator>()
                  .Verify(v => v.PublishEvent(It.Is<DownloadFailedEvent>(e => e.SkipRedownload)), Times.Once());
        }

        [Test]
        public void should_use_status_message_reason_when_processing_failed_download()
        {
            _trackedDownload.Warn(new TrackedDownloadStatusMessage("Unverified.Game", "Unverified ROM Hash: Checksum does not match any verified DAT entry."));
            _trackedDownload.Fail();

            Subject.ProcessFailed(_trackedDownload);

            Mocker.GetMock<IEventAggregator>()
                  .Verify(
                      v => v.PublishEvent(It.Is<DownloadFailedEvent>(e => e.Message == "Unverified ROM Hash: Checksum does not match any verified DAT entry.")),
                      Times.Once());

            AssertDownloadFailed();
        }

        private void AssertDownloadNotFailed()
        {
            Mocker.GetMock<IEventAggregator>()
               .Verify(v => v.PublishEvent(It.IsAny<DownloadFailedEvent>()), Times.Never());

            _trackedDownload.State.Should().NotBe(TrackedDownloadState.Failed);
        }

        private void AssertDownloadFailed()
        {
            Mocker.GetMock<IEventAggregator>()
            .Verify(v => v.PublishEvent(It.IsAny<DownloadFailedEvent>()), Times.Once());

            _trackedDownload.State.Should().Be(TrackedDownloadState.Failed);
        }
    }
}
