using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Controllarr.Common.Disk;
using Controllarr.Common.Extensions;
using Controllarr.Core.Configuration;
using Controllarr.Core.Download;
using Controllarr.Core.Extras.Files;
using Controllarr.Core.MediaCover;
using Controllarr.Core.MediaFiles;
using Controllarr.Core.MediaFiles.Archive;
using Controllarr.Core.MediaFiles.Disc;
using Controllarr.Core.MediaFiles.Events;
using Controllarr.Core.Messaging.Events;
using Controllarr.Core.Parser.Model;
using Controllarr.Core.Platforms;
using NLog;

namespace Controllarr.Core.Extras
{
    public interface IExtraService
    {
        void MoveFilesAfterRename(Platform series, RomFile romFile);
        void ImportEpisode(LocalGame localEpisode, RomFile romFile, bool isReadOnly);
    }

    public class ExtraService : IExtraService,
                                IHandle<MediaCoversUpdatedEvent>,
                                IHandle<GameFolderCreatedEvent>,
                                IHandle<PlatformScannedEvent>,
                                IHandle<PlatformRenamedEvent>,
                                IHandle<DownloadsProcessedEvent>
    {
        private readonly IMediaFileService _mediaFileService;
        private readonly IGameService _episodeService;
        private readonly IDiskProvider _diskProvider;
        private readonly IConfigService _configService;
        private readonly List<IManageExtraFiles> _extraFileManagers;
        private readonly Dictionary<int, Platform> _seriesWithImportedFiles;

        public ExtraService(IMediaFileService mediaFileService,
                            IGameService episodeService,
                            IDiskProvider diskProvider,
                            IConfigService configService,
                            IEnumerable<IManageExtraFiles> extraFileManagers,
                            Logger logger)
        {
            _mediaFileService = mediaFileService;
            _episodeService = episodeService;
            _diskProvider = diskProvider;
            _configService = configService;
            _extraFileManagers = extraFileManagers.OrderBy(e => e.Order).ToList();
            _seriesWithImportedFiles = new Dictionary<int, Platform>();
        }

        public void ImportEpisode(LocalGame localEpisode, RomFile romFile, bool isReadOnly)
        {
            ImportExtraFiles(localEpisode, romFile, isReadOnly);

            CreateAfterEpisodeImport(localEpisode.Series, romFile);
        }

        private void ImportExtraFiles(LocalGame localEpisode, RomFile romFile, bool isReadOnly)
        {
            if (!_configService.ImportExtraFiles)
            {
                return;
            }

            var folderSearchOption = localEpisode.FolderEpisodeInfo != null;

            var wantedExtensions = _configService.ExtraFileExtensions.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
                                                                     .Select(e => e.Trim(' ', '.')
                                                                     .Insert(0, "."))
                                                                     .ToList();

            var sourceFolder = _diskProvider.GetParentFolder(localEpisode.Path);
            var files = _diskProvider.GetFiles(sourceFolder, folderSearchOption);
            var managedFiles = _extraFileManagers.Select((i) => new List<string>()).ToArray();

            foreach (var file in files)
            {
                if (file.PathEquals(localEpisode.Path))
                {
                    continue;
                }

                var extension = Path.GetExtension(file);
                if (string.IsNullOrWhiteSpace(extension) ||
                    MediaFileExtensions.RomExtensions.Contains(extension) ||
                    DiscSheetHelper.IsCompanionTrackExtension(extension) ||
                    ArchiveRepackService.IsJunkEntry(file, Path.GetFileName(file)))
                {
                    continue;
                }

                var matchingExtension = wantedExtensions.FirstOrDefault(e => e.Equals(extension, StringComparison.OrdinalIgnoreCase));

                if (matchingExtension == null)
                {
                    continue;
                }

                for (var i = 0; i < _extraFileManagers.Count; i++)
                {
                    if (_extraFileManagers[i].CanImportFile(localEpisode, romFile, file, extension, isReadOnly))
                    {
                        managedFiles[i].Add(file);
                        break;
                    }
                }
            }

            for (var i = 0; i < _extraFileManagers.Count; i++)
            {
                _extraFileManagers[i].ImportFiles(localEpisode, romFile, managedFiles[i], isReadOnly);
            }
        }

        private void CreateAfterEpisodeImport(Platform series, RomFile romFile)
        {
            lock (_seriesWithImportedFiles)
            {
                _seriesWithImportedFiles.TryAdd(series.Id, series);
            }

            foreach (var extraFileManager in _extraFileManagers)
            {
                extraFileManager.CreateAfterEpisodeImport(series, romFile);
            }
        }

        public void Handle(MediaCoversUpdatedEvent message)
        {
            if (message.Updated)
            {
                var series = message.Series;

                foreach (var extraFileManager in _extraFileManagers)
                {
                    extraFileManager.CreateAfterMediaCoverUpdate(series);
                }
            }
        }

        public void Handle(PlatformScannedEvent message)
        {
            var series = message.Series;
            var romFiles = GetEpisodeFiles(series.Id);

            foreach (var extraFileManager in _extraFileManagers)
            {
                extraFileManager.CreateAfterSeriesScan(series, romFiles);
            }
        }

        public void Handle(GameFolderCreatedEvent message)
        {
            var series = message.Series;

            foreach (var extraFileManager in _extraFileManagers)
            {
                extraFileManager.CreateAfterEpisodeFolder(series, message.SeriesFolder, message.RegionFolder);
            }
        }

        public void MoveFilesAfterRename(Platform series, RomFile romFile)
        {
            var romFiles = new List<RomFile> { romFile };

            foreach (var extraFileManager in _extraFileManagers)
            {
                extraFileManager.MoveFilesAfterRename(series, romFiles);
            }
        }

        public void Handle(PlatformRenamedEvent message)
        {
            var series = message.Series;
            var romFiles = GetEpisodeFiles(series.Id);

            foreach (var extraFileManager in _extraFileManagers)
            {
                extraFileManager.MoveFilesAfterRename(series, romFiles);
            }
        }

        public void Handle(DownloadsProcessedEvent message)
        {
            var allSeries = new List<Platform>();

            lock (_seriesWithImportedFiles)
            {
                allSeries.AddRange(_seriesWithImportedFiles.Values);

                _seriesWithImportedFiles.Clear();
            }

            foreach (var series in allSeries)
            {
                foreach (var extraFileManager in _extraFileManagers)
                {
                    extraFileManager.CreateAfterEpisodesImported(series);
                }
            }
        }

        private List<RomFile> GetEpisodeFiles(int platformId)
        {
            var romFiles = _mediaFileService.GetFilesBySeries(platformId);
            var episodesByFileId = _episodeService.GetEpisodeBySeries(platformId).ToLookup(e => e.RomFileId);

            foreach (var romFile in romFiles)
            {
                romFile.Games = episodesByFileId[romFile.Id].ToList();
            }

            return romFiles;
        }
    }
}
