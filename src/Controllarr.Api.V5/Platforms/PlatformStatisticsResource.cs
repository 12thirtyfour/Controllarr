using Controllarr.Core.Parser.Model;
using Controllarr.Core.PlatformStats;
using Controllarr.Core.Qualities;

namespace Controllarr.Api.V5.Platforms;

public class PlatformStatisticsResource
{
    public int SeasonCount { get; set; }
    public int RomFileCount { get; set; }
    public int GameCount { get; set; }
    public int TotalGameCount { get; set; }
    public int MonitoredGameCount { get; set; }
    public long SizeOnDisk { get; set; }
    public List<string>? ReleaseGroups { get; set; }
    public List<ReleaseType>? ReleaseTypes { get; set; }
    public List<Quality>? RomFileQualities { get; set; }

    public decimal PercentOfGames
    {
        get
        {
            if (GameCount == 0)
            {
                return 0;
            }

            return (decimal)RomFileCount / (decimal)GameCount * 100;
        }
    }
}

public class SeriesStatisticsResource : PlatformStatisticsResource
{
}

public static class PlatformStatisticsResourceMapper
{
    public static SeriesStatisticsResource ToResource(this SeriesStatistics model, List<SeasonResource>? seasons)
    {
        return new SeriesStatisticsResource
        {
            SeasonCount = seasons?.Count(s => s.RegionNumber > 0) ?? 0,
            RomFileCount = model.EpisodeFileCount,
            GameCount = model.EpisodeCount,
            TotalGameCount = model.TotalEpisodeCount,
            MonitoredGameCount = model.MonitoredEpisodeCount,
            SizeOnDisk = model.SizeOnDisk,
            ReleaseGroups = model.ReleaseGroups,
            ReleaseTypes = model.ReleaseTypes,
            RomFileQualities = model.EpisodeFileQualities
        };
    }
}
