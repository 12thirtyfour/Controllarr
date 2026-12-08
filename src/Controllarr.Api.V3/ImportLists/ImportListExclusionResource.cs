using System.Collections.Generic;
using System.Linq;
using Controllarr.Http.REST;
using NzbDrone.Core.ImportLists.Exclusions;

namespace Controllarr.Api.V3.ImportLists
{
    public class ImportListExclusionResource : RestResource
    {
        public int TvdbId { get; set; }
        public string Title { get; set; }
    }

    public static class ImportListExclusionResourceMapper
    {
        public static ImportListExclusionResource ToResource(this ImportListExclusion model)
        {
            if (model == null)
            {
                return null;
            }

            return new ImportListExclusionResource
            {
                Id = model.Id,
                TvdbId = model.CatalogId,
                Title = model.Title,
            };
        }

        public static ImportListExclusion ToModel(this ImportListExclusionResource resource)
        {
            if (resource == null)
            {
                return null;
            }

            return new ImportListExclusion
            {
                Id = resource.Id,
                CatalogId = resource.TvdbId,
                Title = resource.Title
            };
        }

        public static List<ImportListExclusionResource> ToResource(this IEnumerable<ImportListExclusion> filters)
        {
            return filters.Select(ToResource).ToList();
        }
    }
}
