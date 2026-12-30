using System.Linq;
using Controllarr.Common.Extensions;
using Controllarr.Core.Download;
using Controllarr.Core.History;
using Controllarr.Core.Parser.Model;

namespace Controllarr.Core.MediaFiles.GameImport.Aggregation.Aggregators
{
    public class AggregateReleaseInfo : IAggregateLocalGame
    {
        public int Order => 1;

        private readonly IHistoryService _historyService;

        public AggregateReleaseInfo(IHistoryService historyService)
        {
            _historyService = historyService;
        }

        public LocalGame Aggregate(LocalGame localEpisode, DownloadClientItem downloadClientItem)
        {
            if (downloadClientItem == null || localEpisode.ReleaseInfoLoaded)
            {
                return localEpisode;
            }

            var grabbedHistories = _historyService.FindByDownloadId(downloadClientItem.DownloadId)
                .Where(h => h.EventType == GameHistoryEventType.Grabbed)
                .ToList();

            localEpisode.ReleaseInfoLoaded = true;

            if (grabbedHistories.Empty())
            {
                return localEpisode;
            }

            localEpisode.Release = new GrabbedReleaseInfo(grabbedHistories);

            return localEpisode;
        }
    }
}
