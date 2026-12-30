using Controllarr.Common.Extensions;
using Controllarr.Core.Download;
using Controllarr.Core.Parser.Model;

namespace Controllarr.Core.MediaFiles.GameImport.Aggregation.Aggregators
{
    public class AggregateReleaseHash : IAggregateLocalGame
    {
        public int Order => 1;

        public LocalGame Aggregate(LocalGame localEpisode, DownloadClientItem downloadClientItem)
        {
            var releaseHash = GetReleaseHash(localEpisode.FileEpisodeInfo);

            if (releaseHash.IsNullOrWhiteSpace())
            {
                releaseHash = GetReleaseHash(localEpisode.DownloadClientEpisodeInfo);
            }

            if (releaseHash.IsNullOrWhiteSpace())
            {
                releaseHash = GetReleaseHash(localEpisode.FolderEpisodeInfo);
            }

            localEpisode.ReleaseHash = releaseHash;

            return localEpisode;
        }

        private string GetReleaseHash(ParsedGameInfo episodeInfo)
        {
            // ReleaseHash doesn't make sense for a FullSeason, since hashes should be specific to a file
            if (episodeInfo == null || episodeInfo.FullSeason)
            {
                return null;
            }

            return episodeInfo.ReleaseHash;
        }
    }
}
