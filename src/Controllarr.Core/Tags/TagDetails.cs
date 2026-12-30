using System.Collections.Generic;
using System.Linq;
using Controllarr.Core.Datastore;

namespace Controllarr.Core.Tags
{
    public class TagDetails : ModelBase
    {
        public string Label { get; set; }
        public List<int> PlatformIds { get; set; }
        public List<int> NotificationIds { get; set; }
        public List<int> IndexerIds { get; set; }
        public List<int> DownloadClientIds { get; set; }

        public bool InUse => PlatformIds.Any() ||
                             NotificationIds.Any() ||
                             IndexerIds.Any() ||
                             DownloadClientIds.Any();
    }
}
