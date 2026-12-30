using System;
using Controllarr.Core.Datastore;
using Controllarr.Core.Parser.Model;

namespace Controllarr.Core.Download.Pending
{
    public class PendingRelease : ModelBase
    {
        public int PlatformId { get; set; }
        public string Title { get; set; }
        public DateTime Added { get; set; }
        public ParsedGameInfo ParsedEpisodeInfo { get; set; }
        public ReleaseInfo Release { get; set; }
        public PendingReleaseReason Reason { get; set; }
        public PendingReleaseAdditionalInfo AdditionalInfo { get; set; }

        // Not persisted
        public RemoteGame RemoteEpisode { get; set; }

        public PendingRelease Clone()
        {
            return MemberwiseClone() as PendingRelease;
        }
    }

    public class PendingReleaseAdditionalInfo
    {
        public PlatformMatchType PlatformMatchType { get; set; }
        public ReleaseSourceType ReleaseSource { get; set; }
    }
}
