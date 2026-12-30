using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Controllarr.Common.Disk;
using Controllarr.Common.Extensions;
using Controllarr.Common.Instrumentation.Extensions;
using Controllarr.Core.MediaFiles.Commands;
using Controllarr.Core.MediaFiles.Events;
using Controllarr.Core.Messaging.Commands;
using Controllarr.Core.Messaging.Events;
using Controllarr.Core.Organizer;
using Controllarr.Core.Platforms;
using Controllarr.Core.ProgressMessaging;
using NLog;

namespace Controllarr.Core.MediaFiles
{
    public interface IRenameRomFileService
    {
        List<RenameRomFilePreview> GetRenamePreviews(int platformId);
        List<RenameRomFilePreview> GetRenamePreviews(int platformId, int regionNumber);
        List<RenameRomFilePreview> GetRenamePreviews(List<int> platformIds);
    }

    public class RenameRomFileService : IRenameRomFileService,
                                            IExecute<RenameFilesCommand>,
                                            IExecute<RenamePlatformCommand>
    {
        private readonly IPlatformService _seriesService;
        private readonly IMediaFileService _mediaFileService;
        private readonly IMoveRomFiles _episodeFileMover;
        private readonly IEventAggregator _eventAggregator;
        private readonly IGameService _episodeService;
        private readonly IBuildFileNames _filenameBuilder;
        private readonly IDiskProvider _diskProvider;
        private readonly Logger _logger;

        public RenameRomFileService(IPlatformService seriesService,
                                        IMediaFileService mediaFileService,
                                        IMoveRomFiles episodeFileMover,
                                        IEventAggregator eventAggregator,
                                        IGameService episodeService,
                                        IBuildFileNames filenameBuilder,
                                        IDiskProvider diskProvider,
                                        Logger logger)
        {
            _seriesService = seriesService;
            _mediaFileService = mediaFileService;
            _episodeFileMover = episodeFileMover;
            _eventAggregator = eventAggregator;
            _episodeService = episodeService;
            _filenameBuilder = filenameBuilder;
            _diskProvider = diskProvider;
            _logger = logger;
        }

        public List<RenameRomFilePreview> GetRenamePreviews(int platformId)
        {
            var series = _seriesService.GetSeries(platformId);
            var episodes = _episodeService.GetEpisodeBySeries(platformId);
            var files = _mediaFileService.GetFilesBySeries(platformId);

            return GetPreviews(series, episodes, files)
                .OrderByDescending(e => e.RegionNumber)
                .ThenByDescending(e => e.GameNumbers.First())
                .ToList();
        }

        public List<RenameRomFilePreview> GetRenamePreviews(int platformId, int regionNumber)
        {
            var series = _seriesService.GetSeries(platformId);
            var episodes = _episodeService.GetEpisodesBySeason(platformId, regionNumber);
            var files = _mediaFileService.GetFilesBySeason(platformId, regionNumber);

            return GetPreviews(series, episodes, files)
                .OrderByDescending(e => e.GameNumbers.First()).ToList();
        }

        public List<RenameRomFilePreview> GetRenamePreviews(List<int> platformIds)
        {
            var seriesList = _seriesService.GetSeries(platformIds);
            var episodesList = _episodeService.GetEpisodesBySeries(platformIds).ToLookup(e => e.PlatformId);
            var filesList = _mediaFileService.GetFilesBySeriesIds(platformIds).ToLookup(f => f.PlatformId);

            return seriesList.SelectMany(series =>
                {
                    var episodes = episodesList[series.Id].ToList();
                    var files = filesList[series.Id].ToList();

                    return GetPreviews(series, episodes, files);
                })
                .OrderByDescending(e => e.PlatformId)
                .ThenByDescending(e => e.RegionNumber)
                .ThenByDescending(e => e.GameNumbers.First())
                .ToList();
        }

        private IEnumerable<RenameRomFilePreview> GetPreviews(Platform series, List<Game> episodes, List<RomFile> files)
        {
            var episodesByFileId = episodes.ToLookup(e => e.RomFileId);
            var candidates = new List<(RomFile File, List<Game> EpisodesInFile, string ExistingPath, string BaseNewPath)>();

            foreach (var file in files)
            {
                var episodesInFile = episodesByFileId[file.Id].ToList();
                var episodeFilePath = Path.Combine(series.Path, file.RelativePath);

                if (!episodesInFile.Any())
                {
                    _logger.Warn("File ({0}) is not linked to any games", episodeFilePath);
                    continue;
                }

                var baseNewPath = _filenameBuilder.BuildFilePath(episodesInFile, series, file, MediaFileExtensions.GetRomExtension(episodeFilePath));
                candidates.Add((file, episodesInFile, episodeFilePath, baseNewPath));
            }

            // Files already sitting at their exact un-suffixed base path claim it first so disambiguated variants are not flagged for collision.
            var orderedCandidates = candidates
                .OrderByDescending(c => c.ExistingPath.PathEquals(c.BaseNewPath, StringComparison.OrdinalIgnoreCase))
                .ThenBy(c => c.File.Id)
                .ToList();

            var plannedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var previews = new List<RenameRomFilePreview>();

            foreach (var candidate in orderedCandidates)
            {
                var newPath = candidate.BaseNewPath;
                if (plannedPaths.Contains(newPath))
                {
                    newPath = RomFileMovingService.ResolveCollisionFreePath(
                        candidate.BaseNewPath,
                        candidate.ExistingPath,
                        candidate.File,
                        candidate.EpisodesInFile,
                        null,
                        p => plannedPaths.Contains(p));
                }

                plannedPaths.Add(newPath);

                if (!candidate.ExistingPath.PathEquals(newPath, StringComparison.Ordinal))
                {
                    var regionNumber = candidate.EpisodesInFile.First().RegionNumber;
                    previews.Add(new RenameRomFilePreview
                    {
                        PlatformId = series.Id,
                        RegionNumber = regionNumber,
                        GameNumbers = candidate.EpisodesInFile.Select(e => e.GameNumber).ToList(),
                        RomFileId = candidate.File.Id,
                        ExistingPath = candidate.File.RelativePath,
                        NewPath = series.Path.GetRelativePath(newPath)
                    });
                }
            }

            return previews;
        }

        private List<RenamedRomFile> RenameFiles(List<RomFile> romFiles, Platform series)
        {
            var renamed = new List<RenamedRomFile>();

            foreach (var romFile in romFiles)
            {
                ProgressMessageContext.CancellationToken.ThrowIfCancellationRequested();

                var previousRelativePath = romFile.RelativePath;
                var previousPath = Path.Combine(series.Path, romFile.RelativePath);

                try
                {
                    _logger.Debug("Renaming ROM file: {0}", romFile);
                    _episodeFileMover.MoveEpisodeFile(romFile, series);

                    _mediaFileService.Update(romFile);

                    renamed.Add(new RenamedRomFile
                                {
                                    RomFile = romFile,
                                    PreviousRelativePath = previousRelativePath,
                                    PreviousPath = previousPath
                                });

                    _logger.Debug("Renamed ROM file: {0}", romFile);

                    _eventAggregator.PublishEvent(new RomFileRenamedEvent(series, romFile, previousPath));
                }
                catch (FileAlreadyExistsException ex)
                {
                    _logger.Warn("File not renamed, there is already a file at the destination: {0}", ex.Filename);
                }
                catch (SameFilenameException ex)
                {
                    _logger.Debug("File not renamed, source and destination are the same: {0}", ex.Filename);
                }
                catch (Exception ex)
                {
                    _logger.Error(ex, "Failed to rename file {0}", previousPath);
                }
            }

            if (renamed.Any())
            {
                _eventAggregator.PublishEvent(new PlatformRenamedEvent(series, renamed));

                var vacatedDirs = new List<string>();
                var currentDirs = new List<string>();

                foreach (var item in renamed)
                {
                    var previousDir = Path.GetDirectoryName(item.PreviousPath);
                    var currentPath = Path.Combine(series.Path, item.RomFile.RelativePath);
                    var currentDir = Path.GetDirectoryName(currentPath);

                    if (!string.IsNullOrWhiteSpace(currentDir))
                    {
                        currentDirs.Add(currentDir);
                    }

                    if (!string.IsNullOrWhiteSpace(previousDir) &&
                        !string.IsNullOrWhiteSpace(currentDir) &&
                        !previousDir.PathEquals(currentDir))
                    {
                        vacatedDirs.Add(previousDir);
                    }
                }

                if (vacatedDirs.Count > 0)
                {
                    RenameFolderCleanupHelper.CleanupVacatedDirectories(vacatedDirs, series.Path, currentDirs, _logger);
                }

                _diskProvider.RemoveEmptySubfolders(series.Path);
            }

            return renamed;
        }

        public void Execute(RenameFilesCommand message)
        {
            var series = _seriesService.GetSeries(message.PlatformId);
            var romFiles = _mediaFileService.Get(message.Files);

            _logger.ProgressInfo("Renaming {0} files for {1}", romFiles.Count, series.Title);
            var renamedFiles = RenameFiles(romFiles, series);
            _logger.ProgressInfo("{0} selected ROM files renamed for {1}", renamedFiles.Count, series.Title);

            _eventAggregator.PublishEvent(new RenameCompletedEvent());
        }

        public void Execute(RenamePlatformCommand message)
        {
            _logger.Debug("Renaming all files for selected platforms");
            var seriesToRename = _seriesService.GetSeries(message.PlatformIds);

            foreach (var series in seriesToRename)
            {
                ProgressMessageContext.CancellationToken.ThrowIfCancellationRequested();

                var romFiles = _mediaFileService.GetFilesBySeries(series.Id);
                _logger.ProgressInfo("Renaming all files in platform: {0}", series.Title);
                var renamedFiles = RenameFiles(romFiles, series);
                _logger.ProgressInfo("{0} ROM files renamed for {1}", renamedFiles.Count, series.Title);
            }

            _eventAggregator.PublishEvent(new RenameCompletedEvent());
        }
    }
}
