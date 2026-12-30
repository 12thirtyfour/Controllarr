using Controllarr.Core.Download;
using Controllarr.Core.Parser.Model;

namespace Controllarr.Core.MediaFiles.GameImport.Aggregation.Aggregators.Augmenters.Quality
{
    public interface IAugmentQuality
    {
        int Order { get; }
        string Name { get; }
        AugmentQualityResult AugmentQuality(LocalGame localEpisode, DownloadClientItem downloadClientItem);
    }
}
