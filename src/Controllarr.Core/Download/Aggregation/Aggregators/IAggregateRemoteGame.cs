using Controllarr.Core.Parser.Model;

namespace Controllarr.Core.Download.Aggregation.Aggregators
{
    public interface IAggregateRemoteGame
    {
        RemoteGame Aggregate(RemoteGame remoteEpisode);
    }
}
