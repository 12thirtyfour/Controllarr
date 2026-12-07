using System;
using System.Collections.Generic;
using System.IO;
using NLog;
using NzbDrone.Common;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Games;
using NzbDrone.Core.Platforms;

namespace NzbDrone.Core.MediaFiles
{
    public interface IMediaFileTableCleanupService
    {
        void Clean(Platform series, List<string> filesOnDisk);
    }

    public class MediaFileTableCleanupService : IMediaFileTableCleanupService
    {
        private readonly IMediaFileService _mediaFileService;
        private readonly IEpisodeService _episodeService;
        private readonly Logger _logger;

        public MediaFileTableCleanupService(IMediaFileService mediaFileService,
                                            IEpisodeService episodeService,
                                            Logger logger)
        {
            _mediaFileService = mediaFileService;
            _episodeService = episodeService;
            _logger = logger;
        }

        public void Clean(Platform series, List<string> filesOnDisk)
        {
            var seriesFiles = _mediaFileService.GetFilesBySeries(series.Id);
            var episodes = _episodeService.GetEpisodeBySeries(series.Id);

            var filesOnDiskKeys = new HashSet<string>(filesOnDisk, PathEqualityComparer.Instance);

            foreach (var seriesFile in seriesFiles)
            {
                var episodeFile = seriesFile;
                var episodeFilePath = Path.Combine(series.Path, episodeFile.RelativePath);

                try
                {
                    if (!filesOnDiskKeys.Contains(episodeFilePath))
                    {
                        if (TryRemapLegacyRegionRelativePath(series.Path, episodeFile.RelativePath, filesOnDiskKeys, out var remappedRelativePath))
                        {
                            _logger.Info("Updating migrated relative path for [{0}]: {1} -> {2}", seriesFile.Id, episodeFile.RelativePath, remappedRelativePath);
                            seriesFile.RelativePath = remappedRelativePath;
                            _mediaFileService.Update(seriesFile);
                        }
                        else
                        {
                            _logger.Debug("File [{0}] no longer exists on disk, removing from db", episodeFilePath);
                            _mediaFileService.Delete(seriesFile, DeleteMediaFileReason.MissingFromDisk);
                            continue;
                        }
                    }

                    if (episodes.None(e => e.EpisodeFileId == episodeFile.Id))
                    {
                        _logger.Debug("File [{0}] is not assigned to any games, removing from db", episodeFilePath);
                        _mediaFileService.Delete(episodeFile, DeleteMediaFileReason.NoLinkedEpisodes);
                        continue;
                    }

// var localEpsiode = _parsingService.GetLocalEpisode(episodeFile.Path, series);
//
//                    if (localEpsiode == null || episodes.Count != localEpsiode.Episodes.Count)
//                    {
//                        _logger.Debug("File [{0}] parsed episodes has changed, removing from db", episodeFile.Path);
//                        _mediaFileService.Delete(episodeFile);
//                        continue;
//                    }
                }
                catch (Exception ex)
                {
                    _logger.Error(ex, "Unable to cleanup ROM file in DB: {0}", episodeFile.Id);
                }
            }

            foreach (var e in episodes)
            {
                var episode = e;

                if (episode.EpisodeFileId > 0 && seriesFiles.None(f => f.Id == episode.EpisodeFileId))
                {
                    episode.EpisodeFileId = 0;
                    _episodeService.UpdateEpisode(episode);
                }
            }
        }

        private static bool TryRemapLegacyRegionRelativePath(
            string seriesPath,
            string relativePath,
            HashSet<string> filesOnDiskKeys,
            out string remappedRelativePath)
        {
            remappedRelativePath = null;

            if (string.IsNullOrWhiteSpace(seriesPath) || string.IsNullOrWhiteSpace(relativePath))
            {
                return false;
            }

            foreach (var pair in RegionHelper.LegacySeasonFolderMappings)
            {
                if (!relativePath.StartsWith(pair.Key + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) &&
                    !relativePath.StartsWith(pair.Key + "/", StringComparison.OrdinalIgnoreCase) &&
                    !relativePath.StartsWith(pair.Key + "\\", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var trimmedSuffix = relativePath.Substring(pair.Key.Length)
                    .TrimStart('/', '\\')
                    .Replace('/', Path.DirectorySeparatorChar)
                    .Replace('\\', Path.DirectorySeparatorChar);
                var candidateRelativePath = Path.Combine(pair.Value, trimmedSuffix);
                var candidateFullPath = Path.Combine(seriesPath, candidateRelativePath);

                if (filesOnDiskKeys.Contains(candidateFullPath))
                {
                    remappedRelativePath = candidateRelativePath;
                    return true;
                }
            }

            return false;
        }
    }
}
