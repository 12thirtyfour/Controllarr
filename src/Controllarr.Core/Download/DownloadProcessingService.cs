using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Controllarr.Core.Configuration;
using Controllarr.Core.Download.TrackedDownloads;
using Controllarr.Core.Messaging.Commands;
using Controllarr.Core.Messaging.Events;
using Controllarr.Core.ProgressMessaging;
using NLog;

namespace Controllarr.Core.Download
{
    public class DownloadProcessingService : IExecute<ProcessMonitoredDownloadsCommand>
    {
        private readonly IConfigService _configService;
        private readonly ICompletedDownloadService _completedDownloadService;
        private readonly IFailedDownloadService _failedDownloadService;
        private readonly ITrackedDownloadService _trackedDownloadService;
        private readonly IEventAggregator _eventAggregator;
        private readonly Logger _logger;

        public DownloadProcessingService(IConfigService configService,
                                         ICompletedDownloadService completedDownloadService,
                                         IFailedDownloadService failedDownloadService,
                                         ITrackedDownloadService trackedDownloadService,
                                         IEventAggregator eventAggregator,
                                         Logger logger)
        {
            _configService = configService;
            _completedDownloadService = completedDownloadService;
            _failedDownloadService = failedDownloadService;
            _trackedDownloadService = trackedDownloadService;
            _eventAggregator = eventAggregator;
            _logger = logger;
        }

        private void RemoveCompletedDownloads()
        {
            var trackedDownloads = _trackedDownloadService.GetTrackedDownloads()
                                                          .Where(t => t.DownloadItem.CanBeRemoved &&
                                                                      (t.State == TrackedDownloadState.Imported || t.State == TrackedDownloadState.Failed))
                                                          .ToList();

            foreach (var trackedDownload in trackedDownloads)
            {
                _eventAggregator.PublishEvent(new DownloadCanBeRemovedEvent(trackedDownload));
            }
        }

        public void Execute(ProcessMonitoredDownloadsCommand message)
        {
            var cancellationToken = ProgressMessageContext.CancellationToken;
            cancellationToken.ThrowIfCancellationRequested();

            var enableCompletedDownloadHandling = _configService.EnableCompletedDownloadHandling;
            var maxConcurrentImports = Math.Clamp(_configService.MaxConcurrentImports, 1, 8);
            var trackedDownloads = _trackedDownloadService.GetTrackedDownloads()
                                                          .Where(t => t.IsTrackable)
                                                          .ToList();

            var importPending = enableCompletedDownloadHandling
                ? trackedDownloads.Where(t => t.State == TrackedDownloadState.ImportPending).ToList()
                : new List<TrackedDownload>();
            var alreadyFailedPending = trackedDownloads.Where(t => t.State == TrackedDownloadState.FailedPending).ToList();

            if (maxConcurrentImports <= 1 || importPending.Count <= 1)
            {
                foreach (var trackedDownload in trackedDownloads)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    ProcessSingleTrackedDownload(trackedDownload, enableCompletedDownloadHandling);
                }
            }
            else
            {
                var importGroups = importPending
                    .GroupBy(
                        t =>
                        {
                            var outputPath = t.DownloadItem?.OutputPath.FullPath;
                            return !string.IsNullOrWhiteSpace(outputPath)
                                ? Path.GetFullPath(outputPath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                                : "__dl__" + (t.DownloadItem?.DownloadId ?? Guid.NewGuid().ToString("N"));
                        },
                        StringComparer.OrdinalIgnoreCase)
                    .ToList();

                Parallel.ForEach(
                    importGroups,
                    new ParallelOptions
                    {
                        MaxDegreeOfParallelism = maxConcurrentImports,
                        CancellationToken = cancellationToken
                    },
                    group =>
                    {
                        foreach (var trackedDownload in group)
                        {
                            cancellationToken.ThrowIfCancellationRequested();
                            ProcessSingleTrackedDownload(trackedDownload, enableCompletedDownloadHandling);
                        }
                    });

                foreach (var trackedDownload in alreadyFailedPending)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    try
                    {
                        _failedDownloadService.ProcessFailed(trackedDownload);
                    }
                    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                    {
                        throw;
                    }
                    catch (Exception e)
                    {
                        _logger.Debug(e, "Failed to process download: {0}", trackedDownload.DownloadItem.Title);
                    }
                }
            }

            // Imported downloads are no longer trackable so process them after processing trackable downloads
            RemoveCompletedDownloads();

            _eventAggregator.PublishEvent(new DownloadsProcessedEvent());
        }

        private void ProcessSingleTrackedDownload(TrackedDownload trackedDownload, bool enableCompletedDownloadHandling)
        {
            try
            {
                // Process completed items followed by failed, this allows failed imports to have
                // their state changed and be processed immediately instead of the next execution.
                if (enableCompletedDownloadHandling && trackedDownload.State == TrackedDownloadState.ImportPending)
                {
                    _completedDownloadService.Import(trackedDownload);
                }

                if (trackedDownload.State == TrackedDownloadState.FailedPending)
                {
                    _failedDownloadService.ProcessFailed(trackedDownload);
                }
            }
            catch (Exception e)
            {
                _logger.Debug(e, "Failed to process download: {0}", trackedDownload.DownloadItem.Title);
            }
        }
    }
}
