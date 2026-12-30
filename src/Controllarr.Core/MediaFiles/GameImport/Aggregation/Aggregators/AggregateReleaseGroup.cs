using Controllarr.Common.Extensions;
using Controllarr.Core.Download;
using Controllarr.Core.Parser.Model;

namespace Controllarr.Core.MediaFiles.GameImport.Aggregation.Aggregators
{
    public class AggregateReleaseGroup : IAggregateLocalGame
    {
        public int Order => 1;

        public LocalGame Aggregate(LocalGame localEpisode, DownloadClientItem downloadClientItem)
        {
            // Prefer ReleaseGroup from DownloadClient/Folder if they're not a season pack
            var releaseGroup = GetReleaseGroup(localEpisode.DownloadClientEpisodeInfo, true);

            if (releaseGroup.IsNullOrWhiteSpace())
            {
                releaseGroup = GetReleaseGroup(localEpisode.FolderEpisodeInfo, true);
            }

            if (releaseGroup.IsNullOrWhiteSpace())
            {
                releaseGroup = GetReleaseGroup(localEpisode.FileEpisodeInfo, false);
            }

            if (releaseGroup.IsNullOrWhiteSpace())
            {
                releaseGroup = GetReleaseGroup(localEpisode.DownloadClientEpisodeInfo, false);
            }

            if (releaseGroup.IsNullOrWhiteSpace())
            {
                releaseGroup = GetReleaseGroup(localEpisode.FolderEpisodeInfo, false);
            }

            localEpisode.ReleaseGroup = releaseGroup;

            return localEpisode;
        }

        private string GetReleaseGroup(ParsedGameInfo episodeInfo, bool skipFullSeason)
        {
            if (episodeInfo == null || (episodeInfo.FullSeason && skipFullSeason))
            {
                return null;
            }

            return episodeInfo.ReleaseGroup;
        }
    }
}
