using Controllarr.Http.REST;
using NzbDrone.Core.ImportLists.Exclusions;

namespace Controllarr.Api.V5.ImportLists;

public class ImportListExclusionResource : RestResource
{
    public int TvdbId { get; set; }
    public string? Title { get; set; }
}

public static class ImportListExclusionResourceMapper
{
    public static ImportListExclusionResource ToResource(this ImportListExclusion model)
    {
        return new ImportListExclusionResource
        {
            Id = model.Id,
            TvdbId = model.CatalogId,
            Title = model.Title,
        };
    }

    public static ImportListExclusion ToModel(this ImportListExclusionResource resource)
    {
        return new ImportListExclusion
        {
            Id = resource.Id,
            CatalogId = resource.TvdbId,
            Title = resource.Title
        };
    }

    public static List<ImportListExclusionResource> ToResource(this IEnumerable<ImportListExclusion> models)
    {
        return models.Select(ToResource).ToList();
    }
}
