using System;
using System.IO;
using Controllarr.Common.Disk;
using Controllarr.Common.Extensions;
using Controllarr.Common.Instrumentation.Extensions;
using Controllarr.Core.MediaFiles;
using Controllarr.Core.Messaging.Commands;
using Controllarr.Core.Messaging.Events;
using Controllarr.Core.Organizer;
using Controllarr.Core.Platforms.Commands;
using Controllarr.Core.Platforms.Events;
using Controllarr.Core.ProgressMessaging;
using Controllarr.Core.RootFolders;
using NLog;

namespace Controllarr.Core.Platforms
{
    public class MovePlatformService : IExecute<MovePlatformCommand>, IExecute<BulkMovePlatformCommand>
    {
        private readonly IPlatformService _seriesService;
        private readonly IBuildFileNames _filenameBuilder;
        private readonly IDiskProvider _diskProvider;
        private readonly IDiskTransferService _diskTransferService;
        private readonly IRootFolderService _rootFolderService;
        private readonly IEventAggregator _eventAggregator;
        private readonly Logger _logger;

        public MovePlatformService(IPlatformService seriesService,
                                 IBuildFileNames filenameBuilder,
                                 IDiskProvider diskProvider,
                                 IDiskTransferService diskTransferService,
                                 IRootFolderService rootFolderService,
                                 IEventAggregator eventAggregator,
                                 Logger logger)
        {
            _seriesService = seriesService;
            _filenameBuilder = filenameBuilder;
            _diskProvider = diskProvider;
            _diskTransferService = diskTransferService;
            _rootFolderService = rootFolderService;
            _eventAggregator = eventAggregator;
            _logger = logger;
        }

        private void MoveSingleSeries(Platform series, string sourcePath, string destinationPath, int? index = null, int? total = null)
        {
            if (!sourcePath.IsPathValid(PathValidationType.CurrentOs))
            {
                _logger.Warn("Folder '{0}' for '{1}' is invalid, unable to move platform. Try moving files manually", sourcePath, series.Title);
                UpdatePath(series.Id, destinationPath);
                return;
            }

            if (!_diskProvider.FolderExists(sourcePath))
            {
                if (_diskProvider.FolderExists(destinationPath))
                {
                    _logger.Debug("Folder '{0}' for '{1}' does not exist, but '{2}' does, assuming the move already completed.", sourcePath, series.Title, destinationPath);
                    UpdatePath(series.Id, destinationPath);
                }
                else
                {
                    _logger.Warn("Folder '{0}' for '{1}' does not exist and '{2}' was not found either, updating the platform path anyway. Try moving files manually", sourcePath, series.Title, destinationPath);
                    UpdatePath(series.Id, destinationPath);
                }

                return;
            }

            if (index != null && total != null)
            {
                _logger.ProgressInfo("Moving {0} from '{1}' to '{2}' ({3}/{4})", series.Title, sourcePath, destinationPath, index + 1, total);
            }
            else
            {
                _logger.ProgressInfo("Moving {0} from '{1}' to '{2}'", series.Title, sourcePath, destinationPath);
            }

            if (sourcePath.PathEquals(destinationPath))
            {
                _logger.ProgressInfo("{0} is already in the specified location '{1}'.", series, destinationPath);
                UpdatePath(series.Id, destinationPath);
                return;
            }

            try
            {
                // Ensure the parent of the series folder exists, this will often just be the root folder, but
                // in cases where people are using subfolders for first letter (etc) it may not yet exist.
                _diskProvider.CreateFolder(new DirectoryInfo(destinationPath).Parent.FullName);
                _diskTransferService.TransferFolder(sourcePath, destinationPath, TransferMode.Move);

                var rootFolderPath = _rootFolderService?.GetBestRootFolderPath(sourcePath);
                if (!string.IsNullOrWhiteSpace(rootFolderPath))
                {
                    RenameFolderCleanupHelper.CleanupVacatedDirectories(new[] { sourcePath }, rootFolderPath, new[] { destinationPath }, _logger);
                }

                _logger.ProgressInfo("{0} moved successfully to {1}", series.Title, destinationPath);

                UpdatePath(series.Id, destinationPath);

                _eventAggregator.PublishEvent(new PlatformMovedEvent(series, sourcePath, destinationPath));
            }
            catch (IOException ex)
            {
                _logger.Error(ex, "Unable to move platform from '{0}' to '{1}'. Try moving files manually", sourcePath, destinationPath);

                UpdatePath(series.Id, sourcePath);
            }
            catch (Exception)
            {
                UpdatePath(series.Id, sourcePath);
                throw;
            }
        }

        private void UpdatePath(int platformId, string path)
        {
            var series = _seriesService.GetSeries(platformId);

            series.Path = path;
            series.PendingPath = null;
            _seriesService.UpdateSeries(series);
        }

        public void Execute(MovePlatformCommand message)
        {
            ProgressMessageContext.CancellationToken.ThrowIfCancellationRequested();

            var series = _seriesService.GetSeries(message.PlatformId);
            MoveSingleSeries(series, message.SourcePath, message.DestinationPath);
        }

        public void Execute(BulkMovePlatformCommand message)
        {
            var cancellationToken = ProgressMessageContext.CancellationToken;
            cancellationToken.ThrowIfCancellationRequested();

            var seriesToMove = message.Series;
            var destinationRootFolder = message.DestinationRootFolder;

            _logger.ProgressInfo("Moving {0} platforms to '{1}'", seriesToMove.Count, destinationRootFolder);

            for (var index = 0; index < seriesToMove.Count; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var s = seriesToMove[index];
                var series = _seriesService.GetSeries(s.PlatformId);
                var destinationPath = Path.Combine(destinationRootFolder, _filenameBuilder.GetSeriesFolder(series));

                MoveSingleSeries(series, s.SourcePath, destinationPath, index, seriesToMove.Count);
            }

            _logger.ProgressInfo("Finished moving {0} platforms to '{1}'", seriesToMove.Count, destinationRootFolder);
        }
    }
}
