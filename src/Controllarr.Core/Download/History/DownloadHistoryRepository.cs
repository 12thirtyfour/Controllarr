using System.Collections.Generic;
using System.Linq;
using Controllarr.Core.Datastore;
using Controllarr.Core.Messaging.Events;

namespace Controllarr.Core.Download.History
{
    public interface IDownloadHistoryRepository : IBasicRepository<DownloadHistory>
    {
        List<DownloadHistory> FindByDownloadId(string downloadId);
        void DeleteBySeriesIds(List<int> platformIds);
    }

    public class DownloadHistoryRepository : BasicRepository<DownloadHistory>, IDownloadHistoryRepository
    {
        public DownloadHistoryRepository(IMainDatabase database, IEventAggregator eventAggregator)
            : base(database, eventAggregator)
        {
        }

        public List<DownloadHistory> FindByDownloadId(string downloadId)
        {
            return Query(h => h.DownloadId == downloadId).OrderByDescending(h => h.Date).ToList();
        }

        public void DeleteBySeriesIds(List<int> platformIds)
        {
            Delete(r => platformIds.Contains(r.PlatformId));
        }
    }
}
