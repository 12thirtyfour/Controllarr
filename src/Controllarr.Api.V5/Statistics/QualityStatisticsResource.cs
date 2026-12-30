using Controllarr.Core.Qualities;
using Controllarr.Core.Statistics;

namespace Controllarr.Api.V5.Statistics;

public class QualityStatisticsResource
{
    public required Quality Quality { get; set; }
    public int RomFileCount { get; set; }
    public long SizeOnDisk { get; set; }
}

public static class QualityStatisticsResourceMapper
{
    public static QualityStatisticsResource MapToResource(this QualityStatistics model)
    {
        return new QualityStatisticsResource
        {
            Quality = model.Quality,
            RomFileCount = model.RomFileCount,
            SizeOnDisk = model.SizeOnDisk
        };
    }
}
