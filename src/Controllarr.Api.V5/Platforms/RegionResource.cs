using Controllarr.Core.MediaCover;
using Controllarr.Core.Platforms;

namespace Controllarr.Api.V5.Platforms;

public class RegionResource
{
    public int RegionNumber { get; set; }
    public bool Monitored { get; set; }
    public string? Title { get; set; }
    public SeasonStatisticsResource? Statistics { get; set; }
    public List<MediaCover>? Images { get; set; }
}

public class SeasonResource : RegionResource
{
}

public static class RegionResourceMapper
{
    public static SeasonResource ToResource(this Region model, bool includeImages = false)
    {
        return new SeasonResource
        {
            RegionNumber = model.RegionNumber,
            Monitored = model.Monitored,
            Title = model.Title,
            Images = includeImages ? model.Images : null
        };
    }

    public static Region ToModel(this SeasonResource resource)
    {
        return new Region
        {
            RegionNumber = resource.RegionNumber,
            Monitored = resource.Monitored,
            Title = resource.Title
        };
    }

    public static List<SeasonResource> ToResource(this IEnumerable<Region> models, bool includeImages = false)
    {
        return models.Select(s => ToResource(s, includeImages)).ToList();
    }

    public static List<Region> ToModel(this IEnumerable<SeasonResource> resources)
    {
        return resources.Select(ToModel).ToList();
    }
}
