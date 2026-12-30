using System.Collections.Generic;
using System.Linq;
using Controllarr.Core.Datastore;
using Controllarr.Core.Messaging.Events;

namespace Controllarr.Core.MediaFiles
{
    public interface IMediaFileRepository : IBasicRepository<RomFile>
    {
        List<RomFile> GetFilesBySeries(int platformId);
        List<RomFile> GetFilesBySeriesIds(List<int> platformIds);
        List<RomFile> GetFilesBySeason(int platformId, int regionNumber);
        List<RomFile> GetFilesWithRelativePath(int platformId, string relativePath);
        void DeleteForSeries(List<int> platformIds);
    }

    public class MediaFileRepository : BasicRepository<RomFile>, IMediaFileRepository
    {
        public MediaFileRepository(IMainDatabase database, IEventAggregator eventAggregator)
            : base(database, eventAggregator)
        {
        }

        public List<RomFile> GetFilesBySeries(int platformId)
        {
            return Query(c => c.PlatformId == platformId).ToList();
        }

        public List<RomFile> GetFilesBySeriesIds(List<int> platformIds)
        {
            return Query(c => platformIds.Contains(c.PlatformId)).ToList();
        }

        public List<RomFile> GetFilesBySeason(int platformId, int regionNumber)
        {
            return Query(c => c.PlatformId == platformId && c.RegionNumber == regionNumber).ToList();
        }

        public List<RomFile> GetFilesWithRelativePath(int platformId, string relativePath)
        {
            return Query(c => c.PlatformId == platformId && c.RelativePath == relativePath)
                        .ToList();
        }

        public void DeleteForSeries(List<int> platformIds)
        {
            Delete(x => platformIds.Contains(x.PlatformId));
        }
    }
}
