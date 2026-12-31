using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using Controllarr.Common.Disk;
using Controllarr.Common.Extensions;
using Controllarr.Common.Instrumentation.Extensions;
using Controllarr.Core.Bios;
using Controllarr.Core.Configuration;
using Controllarr.Core.Exceptions;
using Controllarr.Core.MediaFiles.Commands;
using Controllarr.Core.MediaFiles.Disc;
using Controllarr.Core.MediaFiles.Events;
using Controllarr.Core.Messaging;
using Controllarr.Core.Messaging.Commands;
using Controllarr.Core.Messaging.Events;
using Controllarr.Core.Platforms;
using Controllarr.Core.Platforms.Events;
using Controllarr.Core.ProgressMessaging;
using Controllarr.Core.RootFolders;
using NLog;

namespace Controllarr.Core.MediaFiles
{
    public interface IDeleteMediaFiles
    {
        void DeleteEpisodeFile(Platform series, RomFile romFile);
    }

    public class MediaFileDeletionService : IDeleteMediaFiles,
                                            IExecute<DeletePlatformFilesCommand>,
                                            IHandle<PlatformDeletedEvent>,
                                            IHandle<RomFileDeletedEvent>
    {
        private readonly IDiskProvider _diskProvider;
        private readonly IRecycleBinProvider _recycleBinProvider;
        private readonly IMediaFileService _mediaFileService;
        private readonly IPlatformService _seriesService;
        private readonly IRootFolderService _rootFolderService;
        private readonly IConfigService _configService;
        private readonly ICommandResultReporter _commandResultReporter;
        private readonly IEventAggregator _eventAggregator;
        private readonly IBiosService _biosService;
        private readonly Logger _logger;

        public MediaFileDeletionService(IDiskProvider diskProvider,
                                        IRecycleBinProvider recycleBinProvider,
                                        IMediaFileService mediaFileService,
                                        IPlatformService seriesService,
                                        IRootFolderService rootFolderService,
                                        IConfigService configService,
                                        ICommandResultReporter commandResultReporter,
                                        IEventAggregator eventAggregator,
                                        Logger logger,
                                        IBiosService biosService = null)
        {
            _diskProvider = diskProvider;
            _recycleBinProvider = recycleBinProvider;
            _mediaFileService = mediaFileService;
            _seriesService = seriesService;
            _rootFolderService = rootFolderService;
            _configService = configService;
            _commandResultReporter = commandResultReporter;
            _eventAggregator = eventAggregator;
            _biosService = biosService;
            _logger = logger;
        }

        public void DeleteEpisodeFile(Platform series, RomFile romFile)
        {
            var fullPath = Path.Combine(series.Path, romFile.RelativePath);
            var rootFolder = _rootFolderService.GetBestRootFolderPath(series.Path);

            if (!_diskProvider.FolderExists(rootFolder))
            {
                _logger.Warn("Platform's root folder ({0}) doesn't exist.", rootFolder);
                throw new ControllarrClientException(HttpStatusCode.Conflict, "Platform's root folder ({0}) doesn't exist.", rootFolder);
            }

            if (_diskProvider.GetDirectories(rootFolder).Empty())
            {
                _logger.Warn("Platform's root folder ({0}) is empty.", rootFolder);
                throw new ControllarrClientException(HttpStatusCode.Conflict, "Platform's root folder ({0}) is empty.", rootFolder);
            }

            if (_diskProvider.FolderExists(series.Path) && _diskProvider.FileExists(fullPath))
            {
                _logger.Info("Deleting ROM file: {0}", fullPath);

                var subfolder = _diskProvider.GetParentFolder(series.Path).GetRelativePath(_diskProvider.GetParentFolder(fullPath));

                try
                {
                    DeleteRomAndCompanionTracks(series, fullPath, subfolder);
                }
                catch (Exception e)
                {
                    _logger.Error(e, "Unable to delete ROM file");
                    throw new ControllarrClientException(HttpStatusCode.InternalServerError, "Unable to delete ROM file");
                }
            }

            // Delete the episode file from the database to clean it up even if the file was already deleted
            _mediaFileService.Delete(romFile, DeleteMediaFileReason.Manual);

            _eventAggregator.PublishEvent(new DeleteCompletedEvent());
        }

        public void Execute(DeletePlatformFilesCommand message)
        {
            var cancellationToken = ProgressMessageContext.CancellationToken;

            foreach (var platformId in message.PlatformIds)
            {
                cancellationToken.ThrowIfCancellationRequested();

                try
                {
                    var series = _seriesService.GetSeries(platformId);
                    var mediaFiles = _mediaFileService.GetFilesBySeries(platformId);

                    _logger.ProgressDebug("{0}: Deleting ROM files", series.Title);

                    _biosService?.DeletePlatformBiosFiles(series);

                    if (mediaFiles.Count == 0)
                    {
                        _logger.Debug("No files found for platform: {0}", series.Title);
                        continue;
                    }

                    var rootFolder = _rootFolderService.GetBestRootFolderPath(series.Path);

                    if (!_diskProvider.FolderExists(rootFolder))
                    {
                        _logger.Warn("Platform's root folder ({0}) doesn't exist.", rootFolder);
                        _commandResultReporter.Report(CommandResult.Indeterminate);
                        continue;
                    }

                    if (_diskProvider.GetDirectories(rootFolder).Empty())
                    {
                        _logger.Warn("Platform's root folder ({0}) is empty.", rootFolder);
                        _commandResultReporter.Report(CommandResult.Indeterminate);
                        continue;
                    }

                    if (!_diskProvider.FolderExists(series.Path))
                    {
                        _logger.Warn("Platform's folder ({0}) does not exist.", series.Path);
                        _commandResultReporter.Report(CommandResult.Indeterminate);
                        continue;
                    }

                    foreach (var romFile in mediaFiles)
                    {
                        cancellationToken.ThrowIfCancellationRequested();

                        var fullPath = Path.Combine(series.Path, romFile.RelativePath);

                        if (_diskProvider.FileExists(fullPath))
                        {
                            _logger.Info("Deleting ROM file: {0}", fullPath);

                            var subfolder = _diskProvider.GetParentFolder(series.Path).GetRelativePath(_diskProvider.GetParentFolder(fullPath));

                            try
                            {
                                DeleteRomAndCompanionTracks(series, fullPath, subfolder);
                            }
                            catch (Exception e)
                            {
                                _logger.Error(e, "Unable to delete ROM file");
                                _commandResultReporter.Report(CommandResult.Indeterminate);
                                continue;
                            }

                            _mediaFileService.Delete(romFile, DeleteMediaFileReason.Manual);
                        }
                    }

                    _logger.ProgressDebug("{0}: Deleted ROM files", series.Title);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    _logger.Warn(ex, "Unable to delete files for platform with ID: {0}", platformId);
                    _commandResultReporter.Report(CommandResult.Indeterminate);
                }
            }
        }

        public void Handle(PlatformDeletedEvent message)
        {
            if (message.DeleteFiles)
            {
                var allSeries = _seriesService.GetAllSeriesPaths() ?? new System.Collections.Generic.Dictionary<int, string>();

                foreach (var series in message.Series)
                {
                    if (string.IsNullOrWhiteSpace(series?.Path))
                    {
                        continue;
                    }

                    var skipDelete = false;

                    foreach (var s in allSeries)
                    {
                        if (s.Key == series.Id || string.IsNullOrWhiteSpace(s.Value))
                        {
                            continue;
                        }

                        if (series.Path.IsParentPath(s.Value))
                        {
                            _logger.Error("Platform path: '{0}' is a parent of another platform, not deleting files.", series.Path);
                            skipDelete = true;
                            break;
                        }

                        if (series.Path.PathEquals(s.Value))
                        {
                            _logger.Error("Platform path: '{0}' is the same as another platform, not deleting files.", series.Path);
                            skipDelete = true;
                            break;
                        }
                    }

                    if (skipDelete)
                    {
                        continue;
                    }

                    if (_diskProvider.FolderExists(series.Path))
                    {
                        _recycleBinProvider.DeleteFolder(series.Path);
                    }

                    _biosService?.DeletePlatformBiosFiles(series);

                    _eventAggregator.PublishEvent(new DeleteCompletedEvent());
                }
            }
        }

        public void HandleAsync(PlatformDeletedEvent message)
        {
            Handle(message);
        }

        [EventHandleOrder(EventHandleOrder.Last)]
        public void Handle(RomFileDeletedEvent message)
        {
            if (!_configService.DeleteEmptyFolders || message.Reason == DeleteMediaFileReason.MissingFromDisk)
            {
                return;
            }

            var series = message.RomFile?.Platform?.Value;
            var seriesPath = series?.Path;
            var romFilePath = message.RomFile?.Path;

            if (string.IsNullOrWhiteSpace(seriesPath) || string.IsNullOrWhiteSpace(romFilePath))
            {
                return;
            }

            var folder = romFilePath.GetParentPath();

            while (seriesPath.IsParentPath(folder))
            {
                if (_diskProvider.FolderExists(folder))
                {
                    _diskProvider.RemoveEmptySubfolders(folder);
                }

                folder = folder.GetParentPath();
            }

            _diskProvider.RemoveEmptySubfolders(seriesPath);

            if (message.Reason != DeleteMediaFileReason.Upgrade && _diskProvider.FolderEmpty(seriesPath))
            {
                _diskProvider.DeleteFolder(seriesPath, true);
            }
        }

        private void DeleteRomAndCompanionTracks(Platform series, string fullPath, string subfolder)
        {
            List<string> companionTracks = null;
            if (DiscSheetHelper.IsDiscSheetExtension(Path.GetExtension(fullPath)) && File.Exists(fullPath))
            {
                companionTracks = DiscSheetHelper.ResolveTrackFiles(fullPath);
            }

            _recycleBinProvider.DeleteFile(fullPath, subfolder);

            if (companionTracks == null || companionTracks.Count == 0)
            {
                return;
            }

            var seriesParentFolder = _diskProvider.GetParentFolder(series.Path);
            foreach (var trackPath in companionTracks)
            {
                if (string.IsNullOrWhiteSpace(trackPath) ||
                    trackPath.PathEquals(fullPath) ||
                    (!_diskProvider.FileExists(trackPath) && !File.Exists(trackPath)))
                {
                    continue;
                }

                var trackParent = _diskProvider.GetParentFolder(trackPath);
                var trackSubfolder = !string.IsNullOrWhiteSpace(trackParent) &&
                                     !string.IsNullOrWhiteSpace(seriesParentFolder) &&
                                     seriesParentFolder.IsParentPath(trackParent)
                    ? seriesParentFolder.GetRelativePath(trackParent)
                    : subfolder;

                _recycleBinProvider.DeleteFile(trackPath, trackSubfolder);
            }
        }
    }
}
