using System;
using System.IO;
using Controllarr.Common.Extensions;
using Controllarr.Core.Organizer;
using Controllarr.Core.RootFolders;
using NLog;

namespace Controllarr.Core.Platforms
{
    public interface IBuildPlatformPaths
    {
        string BuildPath(Platform series, bool useExistingRelativeFolder);
    }

    public interface IBuildSeriesPaths : IBuildPlatformPaths
    {
    }

    public class PlatformPathBuilder : IBuildSeriesPaths
    {
        private readonly IBuildFileNames _fileNameBuilder;
        private readonly IRootFolderService _rootFolderService;
        private readonly Logger _logger;

        public PlatformPathBuilder(IBuildFileNames fileNameBuilder, IRootFolderService rootFolderService, Logger logger)
        {
            _fileNameBuilder = fileNameBuilder;
            _rootFolderService = rootFolderService;
            _logger = logger;
        }

        public string BuildPath(Platform series, bool useExistingRelativeFolder)
        {
            if (series.RootFolderPath.IsNullOrWhiteSpace())
            {
                throw new ArgumentException("Root folder was not provided", nameof(series));
            }

            if (useExistingRelativeFolder && series.Path.IsNotNullOrWhiteSpace())
            {
                var relativePath = GetExistingRelativePath(series);
                return Path.Combine(series.RootFolderPath, relativePath);
            }

            return Path.Combine(series.RootFolderPath, _fileNameBuilder.GetSeriesFolder(series));
        }

        private string GetExistingRelativePath(Platform series)
        {
            var rootFolderPath = _rootFolderService.GetBestRootFolderPath(series.Path);

            if (rootFolderPath.IsParentPath(series.Path))
            {
                return rootFolderPath.GetRelativePath(series.Path);
            }

            var directoryName = series.Path.GetDirectoryName();

            _logger.Warn("Unable to get relative path for series path {0}, using series folder name {1}", series.Path, directoryName);

            return directoryName;
        }
    }

    public class SeriesPathBuilder : PlatformPathBuilder
    {
        public SeriesPathBuilder(IBuildFileNames fileNameBuilder, IRootFolderService rootFolderService, Logger logger)
            : base(fileNameBuilder, rootFolderService, logger)
        {
        }
    }
}
