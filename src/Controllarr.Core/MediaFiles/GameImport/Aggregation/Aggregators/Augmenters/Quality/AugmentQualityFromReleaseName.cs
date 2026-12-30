using Controllarr.Core.Download;
using Controllarr.Core.Download.History;
using Controllarr.Core.Parser;
using Controllarr.Core.Parser.Model;
using Controllarr.Core.Qualities;

namespace Controllarr.Core.MediaFiles.GameImport.Aggregation.Aggregators.Augmenters.Quality
{
    public class AugmentQualityFromReleaseName : IAugmentQuality
    {
        public int Order => 5;
        public string Name => "ReleaseName";

        private readonly IDownloadHistoryService _downloadHistoryService;

        public AugmentQualityFromReleaseName(IDownloadHistoryService downloadHistoryService)
        {
            _downloadHistoryService = downloadHistoryService;
        }

        public AugmentQualityResult AugmentQuality(LocalGame localEpisode, DownloadClientItem downloadClientItem)
        {
            // Don't try to augment if we can't lookup the grabbed history by downloadId
            if (downloadClientItem == null)
            {
                return null;
            }

            var history = _downloadHistoryService.GetLatestGrab(downloadClientItem.DownloadId);

            if (history == null)
            {
                return null;
            }

            var parsedRom = RomParser.ParseRomName(history.SourceTitle);
            var historyQuality = parsedRom?.Quality ?? QualityParser.ParseQuality(history.SourceTitle);

            var dumpTierConfidence = historyQuality.SourceDetectionSource == QualityDetectionSource.Name
                ? Confidence.Tag
                : Confidence.Fallback;

            var revisionConfidence = historyQuality.RevisionDetectionSource == QualityDetectionSource.Name
                ? Confidence.Tag
                : Confidence.Fallback;

            return new AugmentQualityResult(historyQuality.Quality,
                                            dumpTierConfidence,
                                            historyQuality.Revision,
                                            revisionConfidence);
        }
    }
}
