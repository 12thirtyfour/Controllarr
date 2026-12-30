using System.Threading.Tasks;
using Controllarr.Core.Download;
using Controllarr.Core.Download.Pending;
using Controllarr.Http;
using Controllarr.Http.REST;
using Microsoft.AspNetCore.Mvc;

namespace Controllarr.Api.V3.Queue
{
    [V3ApiController("queue")]
    public class QueueActionController : Controller
    {
        private readonly IPendingReleaseService _pendingReleaseService;
        private readonly IDownloadService _downloadService;

        public QueueActionController(IPendingReleaseService pendingReleaseService,
                                     IDownloadService downloadService)
        {
            _pendingReleaseService = pendingReleaseService;
            _downloadService = downloadService;
        }

        [HttpPost("grab/{id:int}")]
        public async Task<object> Grab([FromRoute] int id)
        {
            var pendingRelease = _pendingReleaseService.FindPendingQueueItem(id);

            if (pendingRelease == null)
            {
                throw new NotFoundException();
            }

            if (pendingRelease.RemoteEpisode?.Release != null)
            {
                pendingRelease.RemoteEpisode.Release.PendingReleaseReason = null;
            }

            await _downloadService.DownloadReport(pendingRelease.RemoteEpisode, null);

            return new { };
        }

        [HttpPost("grab/bulk")]
        [Consumes("application/json")]
        public async Task<object> Grab([FromBody] QueueBulkResource resource)
        {
            foreach (var id in resource.Ids)
            {
                var pendingRelease = _pendingReleaseService.FindPendingQueueItem(id);

                if (pendingRelease == null)
                {
                    throw new NotFoundException();
                }

                if (pendingRelease.RemoteEpisode?.Release != null)
                {
                    pendingRelease.RemoteEpisode.Release.PendingReleaseReason = null;
                }

                await _downloadService.DownloadReport(pendingRelease.RemoteEpisode, null);
            }

            return new { };
        }
    }
}
