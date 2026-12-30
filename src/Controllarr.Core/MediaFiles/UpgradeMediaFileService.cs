using System.Collections.Generic;
using System.IO;
using System.Linq;
using Controllarr.Common.Disk;
using Controllarr.Common.Extensions;
using Controllarr.Core.MediaFiles.Disc;
using Controllarr.Core.MediaFiles.GameImport;
using Controllarr.Core.Parser.Model;
using NLog;

namespace Controllarr.Core.MediaFiles
{
    public interface IUpgradeMediaFiles
    {
        RomFileMoveResult UpgradeEpisodeFile(RomFile episodeFile, LocalGame localEpisode, bool copyOnly = false);
    }

    public class UpgradeMediaFileService : IUpgradeMediaFiles
    {
        private readonly IRecycleBinProvider _recycleBinProvider;
        private readonly IMediaFileService _mediaFileService;
        private readonly IMoveRomFiles _episodeFileMover;
        private readonly IDiskProvider _diskProvider;
        private readonly Logger _logger;

        public UpgradeMediaFileService(IRecycleBinProvider recycleBinProvider,
                                       IMediaFileService mediaFileService,
                                       IMoveRomFiles episodeFileMover,
                                       IDiskProvider diskProvider,
                                       Logger logger)
        {
            _recycleBinProvider = recycleBinProvider;
            _mediaFileService = mediaFileService;
            _episodeFileMover = episodeFileMover;
            _diskProvider = diskProvider;
            _logger = logger;
        }

        public RomFileMoveResult UpgradeEpisodeFile(RomFile episodeFile, LocalGame localEpisode, bool copyOnly = false)
        {
            var moveFileResult = new RomFileMoveResult();
            var existingFiles = localEpisode.Episodes
                                            .Where(e => e.RomFileId > 0)
                                            .Select(e => e.RomFile.Value)
                                            .Where(e => e != null)
                                            .GroupBy(e => e.Id)
                                            .ToList();

            var rootFolder = _diskProvider.GetParentFolder(localEpisode.Series.Path);

            // If there are existing episode files and the root folder is missing, throw, so the old file isn't left behind during the import process.
            if (existingFiles.Any() && !_diskProvider.FolderExists(rootFolder))
            {
                throw new RootFolderNotFoundException($"Root folder '{rootFolder}' was not found.");
            }

            foreach (var existingFile in existingFiles)
            {
                var file = existingFile.First();
                var episodeFilePath = Path.Combine(localEpisode.Series.Path, file.RelativePath);
                var subfolder = rootFolder.GetRelativePath(_diskProvider.GetParentFolder(episodeFilePath));
                string recycleBinPath = null;

                if (_diskProvider.FileExists(episodeFilePath))
                {
                    _logger.Debug("Removing existing ROM file: {0}", file);
                    List<string> companionTracks = null;
                    if (DiscSheetHelper.IsDiscSheetExtension(Path.GetExtension(episodeFilePath)) && File.Exists(episodeFilePath))
                    {
                        companionTracks = DiscSheetHelper.ResolveTrackFiles(episodeFilePath);
                    }

                    recycleBinPath = _recycleBinProvider.DeleteFile(episodeFilePath, subfolder);

                    if (companionTracks != null)
                    {
                        foreach (var trackPath in companionTracks)
                        {
                            if (string.IsNullOrWhiteSpace(trackPath) ||
                                trackPath.PathEquals(episodeFilePath) ||
                                (!_diskProvider.FileExists(trackPath) && !File.Exists(trackPath)))
                            {
                                continue;
                            }

                            var trackParent = _diskProvider.GetParentFolder(trackPath);
                            var trackSubfolder = !string.IsNullOrWhiteSpace(trackParent) && rootFolder.IsParentPath(trackParent)
                                ? rootFolder.GetRelativePath(trackParent)
                                : subfolder;

                            _recycleBinProvider.DeleteFile(trackPath, trackSubfolder);
                        }
                    }
                }
                else
                {
                    _logger.Warn("Existing ROM file missing from disk: {0}", episodeFilePath);
                }

                moveFileResult.OldFiles.Add(new DeletedRomFile(file, recycleBinPath));
                _mediaFileService.Delete(file, DeleteMediaFileReason.Upgrade);
            }

            localEpisode.OldFiles = moveFileResult.OldFiles;

            if (copyOnly)
            {
                moveFileResult.EpisodeFile = _episodeFileMover.CopyEpisodeFile(episodeFile, localEpisode);
            }
            else
            {
                moveFileResult.EpisodeFile = _episodeFileMover.MoveEpisodeFile(episodeFile, localEpisode);
            }

            return moveFileResult;
        }
    }
}
