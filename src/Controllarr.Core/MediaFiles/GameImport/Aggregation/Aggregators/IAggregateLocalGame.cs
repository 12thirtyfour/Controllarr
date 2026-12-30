using Controllarr.Core.Download;
using Controllarr.Core.Parser.Model;

namespace Controllarr.Core.MediaFiles.GameImport.Aggregation.Aggregators
{
    public interface IAggregateLocalGame
    {
        int Order { get; }
        LocalGame Aggregate(LocalGame localEpisode, DownloadClientItem downloadClientItem);
    }
}
