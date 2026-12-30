using System;
using System.Collections.Generic;
using Controllarr.Core.PlatformStats;

namespace Controllarr.Api.V3.Platforms
{
    public class RegionStatisticsResource
    {
        public DateTime? NextRelease { get; set; }
        public DateTime? PreviousRelease { get; set; }
        public int EpisodeFileCount { get; set; }
        public int EpisodeCount { get; set; }
        public int TotalEpisodeCount { get; set; }
        public long SizeOnDisk { get; set; }
        public List<string> ReleaseGroups { get; set; }

        public decimal PercentOfEpisodes
        {
            get
            {
                if (EpisodeCount == 0)
                {
                    return 0;
                }

                return (decimal)EpisodeFileCount / (decimal)EpisodeCount * 100;
            }
        }
    }

    public class SeasonStatisticsResource : RegionStatisticsResource
    {
    }

    public static class RegionStatisticsResourceMapper
    {
        public static SeasonStatisticsResource ToResource(this SeasonStatistics model)
        {
            if (model == null)
            {
                return null;
            }

            return new SeasonStatisticsResource
            {
                NextRelease = model.NextRelease,
                PreviousRelease = model.PreviousRelease,
                EpisodeFileCount = model.EpisodeFileCount,
                EpisodeCount = model.EpisodeCount,
                TotalEpisodeCount = model.TotalEpisodeCount,
                SizeOnDisk = model.SizeOnDisk,
                ReleaseGroups = model.ReleaseGroups
            };
        }
    }
}
