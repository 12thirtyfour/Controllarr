using System.Collections.Generic;
using System.Linq;
using NzbDrone.Core.Datastore;
using NzbDrone.Core.Messaging.Events;

namespace NzbDrone.Core.MediaFiles
{
    public interface IMediaFileRepository : IBasicRepository<RomFile>
    {
        List<RomFile> GetFilesBySeries(int seriesId);
        List<RomFile> GetFilesBySeriesIds(List<int> seriesIds);
        List<RomFile> GetFilesBySeason(int seriesId, int seasonNumber);
        List<RomFile> GetFilesWithoutMediaInfo();
        List<RomFile> GetFilesWithRelativePath(int seriesId, string relativePath);
        void DeleteForSeries(List<int> seriesIds);
    }

    public class MediaFileRepository : BasicRepository<RomFile>, IMediaFileRepository
    {
        public MediaFileRepository(IMainDatabase database, IEventAggregator eventAggregator)
            : base(database, eventAggregator)
        {
        }

        public List<RomFile> GetFilesBySeries(int seriesId)
        {
            return Query(c => c.PlatformId == seriesId).ToList();
        }

        public List<RomFile> GetFilesBySeriesIds(List<int> seriesIds)
        {
            return Query(c => seriesIds.Contains(c.PlatformId)).ToList();
        }

        public List<RomFile> GetFilesBySeason(int seriesId, int seasonNumber)
        {
            return Query(c => c.PlatformId == seriesId && c.RegionNumber == seasonNumber).ToList();
        }

        public List<RomFile> GetFilesWithoutMediaInfo()
        {
            return Query(c => c.MediaInfo == null).ToList();
        }

        public List<RomFile> GetFilesWithRelativePath(int seriesId, string relativePath)
        {
            return Query(c => c.PlatformId == seriesId && c.RelativePath == relativePath)
                        .ToList();
        }

        public void DeleteForSeries(List<int> seriesIds)
        {
            Delete(x => seriesIds.Contains(x.PlatformId));
        }
    }
}
