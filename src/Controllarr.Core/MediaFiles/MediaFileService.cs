using System.Collections.Generic;
using System.IO;
using System.Linq;
using Controllarr.Common;
using Controllarr.Core.MediaFiles.Events;
using Controllarr.Core.Messaging.Events;
using Controllarr.Core.Platforms;
using Controllarr.Core.Platforms.Events;
using NLog;

namespace Controllarr.Core.MediaFiles
{
    public interface IMediaFileService
    {
        RomFile Add(RomFile romFile);
        void Update(RomFile romFile);
        void Update(List<RomFile> romFiles);
        void Delete(RomFile romFile, DeleteMediaFileReason reason);
        List<RomFile> GetFilesBySeries(int platformId);
        List<RomFile> GetFilesBySeriesIds(List<int> platformIds);
        List<RomFile> GetFilesBySeason(int platformId, int regionNumber);
        List<RomFile> GetFiles(IEnumerable<int> ids);
        List<string> FilterExistingFiles(List<string> files, Platform series);
        RomFile Get(int id);
        List<RomFile> Get(IEnumerable<int> ids);
        List<RomFile> GetFilesWithRelativePath(int platformId, string relativePath);
    }

    public class MediaFileService : IMediaFileService, IHandleAsync<PlatformDeletedEvent>
    {
        private readonly IEventAggregator _eventAggregator;
        private readonly IMediaFileRepository _mediaFileRepository;
        private readonly Logger _logger;

        public MediaFileService(IMediaFileRepository mediaFileRepository, IEventAggregator eventAggregator, Logger logger)
        {
            _mediaFileRepository = mediaFileRepository;
            _eventAggregator = eventAggregator;
            _logger = logger;
        }

        public RomFile Add(RomFile romFile)
        {
            var addedFile = _mediaFileRepository.Insert(romFile);
            _eventAggregator.PublishEvent(new RomFileAddedEvent(addedFile));
            return addedFile;
        }

        public void Update(RomFile romFile)
        {
            _mediaFileRepository.Update(romFile);
        }

        public void Update(List<RomFile> romFiles)
        {
            _mediaFileRepository.UpdateMany(romFiles);
        }

        public void Delete(RomFile romFile, DeleteMediaFileReason reason)
        {
            // Little hack so we have the episodes and series attached for the event consumers
            romFile.Games.LazyLoad();
            romFile.Path = Path.Combine(romFile.Platform.Value.Path, romFile.RelativePath);

            _mediaFileRepository.Delete(romFile);
            _eventAggregator.PublishEvent(new RomFileDeletedEvent(romFile, reason));
        }

        public List<RomFile> GetFilesBySeries(int platformId)
        {
            return _mediaFileRepository.GetFilesBySeries(platformId);
        }

        public List<RomFile> GetFilesBySeriesIds(List<int> platformIds)
        {
            return _mediaFileRepository.GetFilesBySeriesIds(platformIds);
        }

        public List<RomFile> GetFilesBySeason(int platformId, int regionNumber)
        {
            return _mediaFileRepository.GetFilesBySeason(platformId, regionNumber);
        }

        public List<RomFile> GetFiles(IEnumerable<int> ids)
        {
            return _mediaFileRepository.Get(ids).ToList();
        }

        public List<string> FilterExistingFiles(List<string> files, Platform series)
        {
            var seriesFiles = GetFilesBySeries(series.Id);

            return FilterExistingFiles(files, seriesFiles, series);
        }

        public RomFile Get(int id)
        {
            return _mediaFileRepository.Get(id);
        }

        public List<RomFile> Get(IEnumerable<int> ids)
        {
            return _mediaFileRepository.Get(ids).ToList();
        }

        public List<RomFile> GetFilesWithRelativePath(int platformId, string relativePath)
        {
            return _mediaFileRepository.GetFilesWithRelativePath(platformId, relativePath);
        }

        public void HandleAsync(PlatformDeletedEvent message)
        {
            _mediaFileRepository.DeleteForSeries(message.Series.Select(s => s.Id).ToList());
        }

        public static List<string> FilterExistingFiles(List<string> files, List<RomFile> seriesFiles, Platform series)
        {
            var seriesFilePaths = seriesFiles.Select(f => Path.Combine(series.Path, f.RelativePath)).ToList();

            if (!seriesFilePaths.Any())
            {
                return files;
            }

            return files.Except(seriesFilePaths, PathEqualityComparer.Instance).ToList();
        }
    }
}
