using System;
using System.Collections.Generic;
using Controllarr.Core.Download;
using Controllarr.Core.Download.TrackedDownloads;
using Controllarr.Core.History;
using Controllarr.Core.Messaging.Events;
using Controllarr.Core.Parser.Model;
using Controllarr.Core.Test.Framework;
using FluentAssertions;
using Moq;
using NUnit.Framework;

namespace Controllarr.Core.Test.Download.FailedDownloadServiceTests
{
    [TestFixture]
    public class FailedDownloadBatchScopingFixture : CoreTest<FailedDownloadService>
    {
        [Test]
        public void should_only_fail_most_recent_grab_batch_for_legacy_shared_download_id()
        {
            var sharedPathId = "/downloads/incomplete/ouiouidetectivedunjourvsmile.zip";
            var now = DateTime.UtcNow;

            var grabbedHistory = new List<GameHistory>
            {
                new GameHistory
                {
                    Id = 1,
                    GameId = 637612,
                    PlatformId = 263,
                    SourceTitle = "Oui-Oui Detective D'un Jour (V.Smile)",
                    DownloadId = sharedPathId,
                    Date = now,
                    EventType = GameHistoryEventType.Grabbed,
                    Data = new Dictionary<string, string>()
                },
                new GameHistory
                {
                    Id = 2,
                    GameId = 637608,
                    PlatformId = 263,
                    SourceTitle = "Oui-Oui Detective D'un Jour (V.Smile)",
                    DownloadId = sharedPathId,
                    Date = now.AddSeconds(-1),
                    EventType = GameHistoryEventType.Grabbed,
                    Data = new Dictionary<string, string>()
                },
                new GameHistory
                {
                    Id = 3,
                    GameId = 637607,
                    PlatformId = 263,
                    SourceTitle = "Noddy - Detective for a Day (V.Smile)",
                    DownloadId = sharedPathId,
                    Date = now.AddMinutes(-20),
                    EventType = GameHistoryEventType.Grabbed,
                    Data = new Dictionary<string, string>()
                }
            };

            Mocker.GetMock<IHistoryService>()
                .Setup(s => s.Find(sharedPathId, GameHistoryEventType.Grabbed))
                .Returns(grabbedHistory);

            DownloadFailedEvent published = null;
            Mocker.GetMock<IEventAggregator>()
                .Setup(e => e.PublishEvent(It.IsAny<DownloadFailedEvent>()))
                .Callback<DownloadFailedEvent>(ev => published = ev);

            var tracked = new TrackedDownload
            {
                State = TrackedDownloadState.FailedPending,
                DownloadItem = new DownloadClientItem
                {
                    DownloadId = sharedPathId,
                    Title = "Oui-Oui Detective D'un Jour (V.Smile)"
                }
            };

            Subject.ProcessFailed(tracked);

            published.Should().NotBeNull();
            published.GameIds.Should().BeEquivalentTo(new[] { 637612, 637608 });
            published.GameIds.Should().NotContain(637607);
        }

        [Test]
        public void should_populate_protocol_and_size_in_fallback_history_when_no_grabbed_history_exists()
        {
            Mocker.GetMock<IHistoryService>()
                .Setup(s => s.Find("dl-fallback", GameHistoryEventType.Grabbed))
                .Returns(new List<GameHistory>());

            DownloadFailedEvent published = null;
            Mocker.GetMock<IEventAggregator>()
                .Setup(e => e.PublishEvent(It.IsAny<DownloadFailedEvent>()))
                .Callback<DownloadFailedEvent>(ev => published = ev);

            var tracked = new TrackedDownload
            {
                State = TrackedDownloadState.FailedPending,
                Protocol = Controllarr.Core.Indexers.DownloadProtocol.Http,
                DownloadItem = new DownloadClientItem
                {
                    DownloadId = "dl-fallback",
                    Title = "Super Mario World (USA).sfc",
                    TotalSize = 524288
                }
            };

            Subject.ProcessFailed(tracked);

            published.Should().NotBeNull();
            published.Data.Should().ContainKey("protocol").WhoseValue.Should().Be(((int)Controllarr.Core.Indexers.DownloadProtocol.Http).ToString());
            published.Data.Should().ContainKey("size").WhoseValue.Should().Be("524288");
        }
    }
}
