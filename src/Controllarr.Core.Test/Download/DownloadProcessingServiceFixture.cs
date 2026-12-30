using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using Controllarr.Common.Disk;
using Controllarr.Core.Configuration;
using Controllarr.Core.Download;
using Controllarr.Core.Download.TrackedDownloads;
using Controllarr.Core.Messaging.Events;
using Controllarr.Core.Test.Framework;
using FluentAssertions;
using Moq;
using NUnit.Framework;

namespace Controllarr.Core.Test.Download
{
    [TestFixture]
    public class DownloadProcessingServiceFixture : CoreTest<DownloadProcessingService>
    {
        private TrackedDownload BuildPendingDownload(string downloadId, string title, string outputPath)
        {
            return new TrackedDownload
            {
                IsTrackable = true,
                State = TrackedDownloadState.ImportPending,
                DownloadItem = new DownloadClientItem
                {
                    DownloadId = downloadId,
                    Title = title,
                    OutputPath = new OsPath(outputPath)
                }
            };
        }

        [Test]
        public void should_import_distinct_output_paths_concurrently_when_max_concurrent_imports_gt_1()
        {
            var downloads = new List<TrackedDownload>
            {
                BuildPendingDownload("dl-1", "Game 1", Path.Combine(Path.GetTempPath(), "dl_parallel_1")),
                BuildPendingDownload("dl-2", "Game 2", Path.Combine(Path.GetTempPath(), "dl_parallel_2"))
            };

            Mocker.GetMock<IConfigService>().Setup(s => s.EnableCompletedDownloadHandling).Returns(true);
            Mocker.GetMock<IConfigService>().Setup(s => s.MaxConcurrentImports).Returns(2);
            Mocker.GetMock<ITrackedDownloadService>().Setup(s => s.GetTrackedDownloads()).Returns(downloads);

            using var bothEntered = new Barrier(2);
            var activeCount = 0;
            var maxObservedConcurrent = 0;
            var bothSucceededInParallel = false;

            Mocker.GetMock<ICompletedDownloadService>()
                .Setup(s => s.Import(It.IsAny<TrackedDownload>()))
                .Callback<TrackedDownload>(td =>
                {
                    var current = Interlocked.Increment(ref activeCount);
                    if (current > maxObservedConcurrent)
                    {
                        Interlocked.Exchange(ref maxObservedConcurrent, current);
                    }

                    bothSucceededInParallel = bothEntered.SignalAndWait(TimeSpan.FromSeconds(5));
                    td.State = TrackedDownloadState.Imported;
                    td.IsTrackable = false;
                    Interlocked.Decrement(ref activeCount);
                });

            Subject.Execute(new ProcessMonitoredDownloadsCommand());

            bothSucceededInParallel.Should().BeTrue();
            maxObservedConcurrent.Should().Be(2);
            Mocker.GetMock<ICompletedDownloadService>().Verify(s => s.Import(It.IsAny<TrackedDownload>()), Times.Exactly(2));
            Mocker.GetMock<IEventAggregator>().Verify(e => e.PublishEvent(It.IsAny<DownloadsProcessedEvent>()), Times.Once());
        }

        [Test]
        public void should_import_sequentially_when_max_concurrent_imports_is_1()
        {
            var downloads = new List<TrackedDownload>
            {
                BuildPendingDownload("dl-1", "Game 1", Path.Combine(Path.GetTempPath(), "dl_seq_1")),
                BuildPendingDownload("dl-2", "Game 2", Path.Combine(Path.GetTempPath(), "dl_seq_2"))
            };

            Mocker.GetMock<IConfigService>().Setup(s => s.EnableCompletedDownloadHandling).Returns(true);
            Mocker.GetMock<IConfigService>().Setup(s => s.MaxConcurrentImports).Returns(1);
            Mocker.GetMock<ITrackedDownloadService>().Setup(s => s.GetTrackedDownloads()).Returns(downloads);

            var activeCount = 0;
            var maxObservedConcurrent = 0;

            Mocker.GetMock<ICompletedDownloadService>()
                .Setup(s => s.Import(It.IsAny<TrackedDownload>()))
                .Callback<TrackedDownload>(td =>
                {
                    var current = Interlocked.Increment(ref activeCount);
                    if (current > maxObservedConcurrent)
                    {
                        Interlocked.Exchange(ref maxObservedConcurrent, current);
                    }

                    Thread.Sleep(25);
                    td.State = TrackedDownloadState.Imported;
                    td.IsTrackable = false;
                    Interlocked.Decrement(ref activeCount);
                });

            Subject.Execute(new ProcessMonitoredDownloadsCommand());

            maxObservedConcurrent.Should().Be(1);
            Mocker.GetMock<ICompletedDownloadService>().Verify(s => s.Import(It.IsAny<TrackedDownload>()), Times.Exactly(2));
        }

        [Test]
        public void should_serialize_downloads_sharing_same_output_path_even_when_parallel_enabled()
        {
            var sharedOutputPath = Path.Combine(Path.GetTempPath(), "dl_shared_folder");
            var downloads = new List<TrackedDownload>
            {
                BuildPendingDownload("dl-1", "Game 1", sharedOutputPath),
                BuildPendingDownload("dl-2", "Game 2", sharedOutputPath)
            };

            Mocker.GetMock<IConfigService>().Setup(s => s.EnableCompletedDownloadHandling).Returns(true);
            Mocker.GetMock<IConfigService>().Setup(s => s.MaxConcurrentImports).Returns(4);
            Mocker.GetMock<ITrackedDownloadService>().Setup(s => s.GetTrackedDownloads()).Returns(downloads);

            var activeCount = 0;
            var maxObservedConcurrent = 0;

            Mocker.GetMock<ICompletedDownloadService>()
                .Setup(s => s.Import(It.IsAny<TrackedDownload>()))
                .Callback<TrackedDownload>(td =>
                {
                    var current = Interlocked.Increment(ref activeCount);
                    if (current > maxObservedConcurrent)
                    {
                        Interlocked.Exchange(ref maxObservedConcurrent, current);
                    }

                    Thread.Sleep(30);
                    td.State = TrackedDownloadState.Imported;
                    td.IsTrackable = false;
                    Interlocked.Decrement(ref activeCount);
                });

            Subject.Execute(new ProcessMonitoredDownloadsCommand());

            maxObservedConcurrent.Should().Be(1);
            Mocker.GetMock<ICompletedDownloadService>().Verify(s => s.Import(It.IsAny<TrackedDownload>()), Times.Exactly(2));
        }
    }
}
