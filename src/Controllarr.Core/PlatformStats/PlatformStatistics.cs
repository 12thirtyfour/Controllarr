using System;
using System.Collections.Generic;
using Controllarr.Core.Datastore;
using Controllarr.Core.Parser.Model;
using Controllarr.Core.Qualities;

namespace Controllarr.Core.PlatformStats
{
    public class PlatformStatistics : ResultSet
    {
        public int PlatformId { get; set; }
        public DateTime? NextRelease { get; set; }
        public DateTime? PreviousRelease { get; set; }
        public DateTime? LastReleased { get; set; }
        public int EpisodeFileCount { get; set; }
        public int EpisodeCount { get; set; }
        public int TotalEpisodeCount { get; set; }
        public int MonitoredEpisodeCount { get; set; }
        public int RomFileCount { get => EpisodeFileCount; set => EpisodeFileCount = value; }
        public int GameCount { get => EpisodeCount; set => EpisodeCount = value; }
        public int TotalGameCount { get => TotalEpisodeCount; set => TotalEpisodeCount = value; }
        public int MonitoredGameCount { get => MonitoredEpisodeCount; set => MonitoredEpisodeCount = value; }
        public long SizeOnDisk { get; set; }
        public List<string> ReleaseGroups { get; set; }
        public List<ReleaseType> ReleaseTypes { get; set; }
        public List<Quality> EpisodeFileQualities { get; set; }
        public List<Quality> RomFileQualities { get => EpisodeFileQualities; set => EpisodeFileQualities = value; }
        public List<SeasonStatistics> SeasonStatistics { get; set; }
        public List<SeasonStatistics> RegionStatistics { get => SeasonStatistics; set => SeasonStatistics = value; }
    }

    public class SeriesStatistics : PlatformStatistics
    {
    }
}
