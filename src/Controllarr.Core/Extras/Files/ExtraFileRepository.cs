using System.Collections.Generic;
using System.Linq;
using Controllarr.Core.Datastore;
using Controllarr.Core.Messaging.Events;

namespace Controllarr.Core.Extras.Files
{
    public interface IExtraFileRepository<TExtraFile> : IBasicRepository<TExtraFile>
        where TExtraFile : ExtraFile, new()
    {
        void DeleteForSeriesIds(List<int> platformIds);
        void DeleteForSeason(int platformId, int regionNumber);
        void DeleteForEpisodeFile(int romFileId);
        List<TExtraFile> GetFilesBySeries(int platformId);
        List<TExtraFile> GetFilesBySeason(int platformId, int regionNumber);
        List<TExtraFile> GetFilesByEpisodeFile(int romFileId);
        TExtraFile FindByPath(int platformId, string path);
    }

    public class ExtraFileRepository<TExtraFile> : BasicRepository<TExtraFile>, IExtraFileRepository<TExtraFile>
        where TExtraFile : ExtraFile, new()
    {
        public ExtraFileRepository(IMainDatabase database, IEventAggregator eventAggregator)
            : base(database, eventAggregator)
        {
        }

        public void DeleteForSeriesIds(List<int> platformIds)
        {
            Delete(c => platformIds.Contains(c.PlatformId));
        }

        public void DeleteForSeason(int platformId, int regionNumber)
        {
            Delete(c => c.PlatformId == platformId && c.RegionNumber == regionNumber);
        }

        public void DeleteForEpisodeFile(int romFileId)
        {
            Delete(c => c.RomFileId == romFileId);
        }

        public List<TExtraFile> GetFilesBySeries(int platformId)
        {
            return Query(c => c.PlatformId == platformId);
        }

        public List<TExtraFile> GetFilesBySeason(int platformId, int regionNumber)
        {
            return Query(c => c.PlatformId == platformId && c.RegionNumber == regionNumber);
        }

        public List<TExtraFile> GetFilesByEpisodeFile(int romFileId)
        {
            return Query(c => c.RomFileId == romFileId);
        }

        public TExtraFile FindByPath(int platformId, string path)
        {
            return Query(c => c.PlatformId == platformId && c.RelativePath == path).SingleOrDefault();
        }
    }
}
