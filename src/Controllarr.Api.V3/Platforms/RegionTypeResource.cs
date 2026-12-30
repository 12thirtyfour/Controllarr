using System.Collections.Generic;
using System.Linq;
using Controllarr.Core.Platforms;

namespace Controllarr.Api.V3.Platforms
{
    public class RegionTypeResource
    {
        public string Name { get; set; }
        public string Type { get; set; }
        public List<int> RegionNumbers { get; set; }
        public int EpisodeCount { get; set; }
    }

    public class SeasonTypeResource : RegionTypeResource
    {
    }

    public static class RegionTypeResourceMapper
    {
        public static SeasonTypeResource ToResource(this SeasonType model)
        {
            if (model == null)
            {
                return null;
            }

            return new SeasonTypeResource
            {
                Name = model.Name,
                Type = model.Type,
                RegionNumbers = model.RegionNumbers,
                EpisodeCount = model.EpisodeCount
            };
        }

        public static SeasonType ToModel(this SeasonTypeResource resource)
        {
            if (resource == null)
            {
                return null;
            }

            return new SeasonType
            {
                Name = resource.Name,
                Type = resource.Type,
                RegionNumbers = resource.RegionNumbers,
                EpisodeCount = resource.EpisodeCount
            };
        }

        public static List<SeasonTypeResource> ToResource(this IEnumerable<SeasonType> models)
        {
            return models.Select(ToResource).ToList();
        }

        public static List<SeasonType> ToModel(this IEnumerable<SeasonTypeResource> resources)
        {
            return resources.Select(ToModel).ToList();
        }
    }
}
