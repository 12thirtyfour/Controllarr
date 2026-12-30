using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Controllarr.Common.Disk;
using Controllarr.Common.Extensions;
using Controllarr.Core.Configuration;
using Controllarr.Core.MediaFiles;
using Controllarr.Core.Parser.Model;
using Controllarr.Core.Platforms;
using NLog;

namespace Controllarr.Core.Extras.Files
{
    public interface IManageExtraFiles
    {
        int Order { get; }
        IEnumerable<ExtraFile> CreateAfterMediaCoverUpdate(Platform series);
        IEnumerable<ExtraFile> CreateAfterSeriesScan(Platform series, List<RomFile> episodeFiles);
        IEnumerable<ExtraFile> CreateAfterEpisodesImported(Platform series);
        IEnumerable<ExtraFile> CreateAfterEpisodeImport(Platform series, RomFile episodeFile);
        IEnumerable<ExtraFile> CreateAfterEpisodeFolder(Platform series, string seriesFolder, string regionFolder);
        IEnumerable<ExtraFile> MoveFilesAfterRename(Platform series, List<RomFile> episodeFiles);
        bool CanImportFile(LocalGame localEpisode, RomFile episodeFile, string path, string extension, bool readOnly);
        IEnumerable<ExtraFile> ImportFiles(LocalGame localEpisode, RomFile episodeFile, List<string> files, bool isReadOnly);
    }

    public abstract class ExtraFileManager<TExtraFile> : IManageExtraFiles
        where TExtraFile : ExtraFile, new()
    {
        private readonly IConfigService _configService;
        private readonly IDiskProvider _diskProvider;
        private readonly IDiskTransferService _diskTransferService;
        private readonly Logger _logger;

        public ExtraFileManager(IConfigService configService,
                                IDiskProvider diskProvider,
                                IDiskTransferService diskTransferService,
                                Logger logger)
        {
            _configService = configService;
            _diskProvider = diskProvider;
            _diskTransferService = diskTransferService;
            _logger = logger;
        }

        public abstract int Order { get; }
        public abstract IEnumerable<ExtraFile> CreateAfterMediaCoverUpdate(Platform series);
        public abstract IEnumerable<ExtraFile> CreateAfterSeriesScan(Platform series, List<RomFile> episodeFiles);
        public abstract IEnumerable<ExtraFile> CreateAfterEpisodesImported(Platform series);
        public abstract IEnumerable<ExtraFile> CreateAfterEpisodeImport(Platform series, RomFile episodeFile);
        public abstract IEnumerable<ExtraFile> CreateAfterEpisodeFolder(Platform series, string seriesFolder, string regionFolder);
        public abstract IEnumerable<ExtraFile> MoveFilesAfterRename(Platform series, List<RomFile> episodeFiles);
        public abstract bool CanImportFile(LocalGame localEpisode, RomFile episodeFile, string path, string extension, bool readOnly);
        public abstract IEnumerable<ExtraFile> ImportFiles(LocalGame localEpisode, RomFile episodeFile, List<string> files, bool isReadOnly);

        protected TExtraFile ImportFile(Platform series, RomFile episodeFile, string path, bool readOnly, string extension, string fileNameSuffix = null)
        {
            var newFolder = Path.GetDirectoryName(Path.Combine(series.Path, episodeFile.RelativePath));
            var filenameBuilder = new StringBuilder(Path.GetFileNameWithoutExtension(episodeFile.RelativePath));

            if (fileNameSuffix.IsNotNullOrWhiteSpace())
            {
                filenameBuilder.Append(fileNameSuffix);
            }

            filenameBuilder.Append(extension);

            var newFileName = Path.Combine(newFolder, filenameBuilder.ToString());
            var transferMode = TransferMode.Move;

            if (readOnly)
            {
                transferMode = _configService.CopyUsingHardlinks ? TransferMode.HardLinkOrCopy : TransferMode.Copy;
            }

            _diskTransferService.TransferFile(path, newFileName, transferMode, true);

            return new TExtraFile
            {
                PlatformId = series.Id,
                RegionNumber = episodeFile.RegionNumber,
                RomFileId = episodeFile.Id,
                RelativePath = series.Path.GetRelativePath(newFileName),
                Extension = extension
            };
        }

        protected TExtraFile MoveFile(Platform series, RomFile episodeFile, TExtraFile extraFile, string fileNameSuffix = null)
        {
            _logger.Trace("Renaming extra file: {0}", extraFile);

            var newFolder = Path.GetDirectoryName(Path.Combine(series.Path, episodeFile.RelativePath));
            var filenameBuilder = new StringBuilder(Path.GetFileNameWithoutExtension(episodeFile.RelativePath));

            if (fileNameSuffix.IsNotNullOrWhiteSpace())
            {
                filenameBuilder.Append(fileNameSuffix);
            }

            filenameBuilder.Append(extraFile.Extension);

            var existingFileName = Path.Combine(series.Path, extraFile.RelativePath);
            var newFileName = Path.Combine(newFolder, filenameBuilder.ToString());

            if (newFileName.PathNotEquals(existingFileName))
            {
                try
                {
                    _logger.Trace("Renaming extra file: {0} to {1}", extraFile, newFileName);

                    _diskProvider.MoveFile(existingFileName, newFileName);
                    extraFile.RelativePath = series.Path.GetRelativePath(newFileName);

                    _logger.Trace("Renamed extra file from: {0}", extraFile);

                    return extraFile;
                }
                catch (Exception ex)
                {
                    _logger.Warn(ex, "Unable to move file after rename: {0}", existingFileName);
                }
            }

            return null;
        }
    }
}
