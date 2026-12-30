using System;
using System.Collections.Generic;
using System.Linq;
using Controllarr.Core.Download.Clients;
using Controllarr.Core.Languages;
using Controllarr.Core.Platforms;

namespace Controllarr.Core.Parser.Model
{
    public class RemoteGame
    {
        public ReleaseInfo Release { get; set; }
        public ParsedGameInfo ParsedEpisodeInfo { get; set; }
        public int? MappedSeasonNumber { get; set; }
        public Platform Series { get; set; }
        public List<Game> Episodes { get; set; }
        public bool EpisodeRequested { get; set; }
        public bool DownloadAllowed { get; set; }
        public TorrentSeedConfiguration SeedConfiguration { get; set; }
        public PlatformMatchType PlatformMatchType { get; set; }
        public List<Language> Languages { get; set; }
        public ReleaseSourceType ReleaseSource { get; set; }

        public ParsedRomInfo ParsedRomInfo { get; set; }

        public RemoteGame()
        {
            Episodes = new List<Game>();
            Languages = new List<Language>();
        }

        public bool IsRecentEpisode()
        {
            return Episodes.Any(e => e.ReleaseDateUtc >= DateTime.UtcNow.Date.AddDays(-14));
        }

        public override string ToString()
        {
            return Release.Title;
        }
    }

    public enum ReleaseSourceType
    {
        Unknown = 0,
        Rss = 1,
        Search = 2,
        UserInvokedSearch = 3,
        InteractiveSearch = 4,
        ReleasePush = 5
    }
}
