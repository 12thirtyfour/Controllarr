using Controllarr.Core.Download;
using Controllarr.Core.Parser.Model;
using Controllarr.Core.Qualities;

namespace Controllarr.Core.MediaFiles.GameImport.Aggregation.Aggregators.Augmenters.Quality
{
    public class AugmentQualityFromDownloadClientItem : IAugmentQuality
    {
        public int Order => 3;
        public string Name => "DownloadClientItem";

        public AugmentQualityResult AugmentQuality(LocalGame localEpisode, DownloadClientItem downloadClientItem)
        {
            var quality = localEpisode.DownloadClientEpisodeInfo?.Quality;

            if (quality == null)
            {
                return null;
            }

            var dumpTierConfidence = quality.SourceDetectionSource == QualityDetectionSource.Name
                ? Confidence.Tag
                : Confidence.Fallback;

            var revisionConfidence = quality.RevisionDetectionSource == QualityDetectionSource.Name
                ? Confidence.Tag
                : Confidence.Fallback;

            return new AugmentQualityResult(quality.Quality,
                                            dumpTierConfidence,
                                            quality.Revision,
                                            revisionConfidence);
        }
    }
}
