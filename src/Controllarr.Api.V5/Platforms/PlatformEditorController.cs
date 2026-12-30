using Controllarr.Common.Extensions;
using Controllarr.Core.Platforms;
using Controllarr.Http;
using FluentValidation;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace Controllarr.Api.V5.Platforms;

[V5ApiController("platform/editor")]
public class PlatformEditorController : Controller
{
    private readonly IPlatformService _seriesService;
    private readonly SeriesEditorValidator _seriesEditorValidator;

    public PlatformEditorController(IPlatformService seriesService, SeriesEditorValidator seriesEditorValidator)
    {
        _seriesService = seriesService;
        _seriesEditorValidator = seriesEditorValidator;
    }

    [HttpPut]
    [Consumes("application/json")]
    [Produces("application/json")]
    public Results<Ok<List<PlatformResource>>, BadRequest> SaveAll([FromBody] SeriesEditorResource resource)
    {
        var seriesToUpdate = _seriesService.GetSeries(resource.PlatformIds);

        foreach (var series in seriesToUpdate)
        {
            if (resource.Monitored.HasValue)
            {
                series.Monitored = resource.Monitored.Value;
            }

            if (resource.MonitorNewItems.HasValue)
            {
                series.MonitorNewItems = resource.MonitorNewItems.Value;
            }

            if (resource.QualityProfileId.HasValue)
            {
                series.QualityProfileId = resource.QualityProfileId.Value;
            }

            if (resource.SeriesType.HasValue)
            {
                series.SeriesType = resource.SeriesType.Value;
            }

            if (resource.CollectionStrategy.HasValue)
            {
                series.CollectionStrategy = resource.CollectionStrategy.Value;
            }

            if (resource.RevisionPreference.HasValue)
            {
                series.RevisionPreference = resource.RevisionPreference.Value;
            }

            if (resource.RegionFolder.HasValue)
            {
                series.RegionFolder = resource.RegionFolder.Value;
            }

            if (resource.RootFolderPath.IsNotNullOrWhiteSpace())
            {
                series.RootFolderPath = resource.RootFolderPath;
            }

            if (resource.Language != null)
            {
                series.Language = resource.Language;
            }

            if (resource.Tags != null)
            {
                var newTags = resource.Tags;
                var applyTags = resource.ApplyTags;

                switch (applyTags)
                {
                    case ApplyTags.Add:
                        newTags.ForEach(t => series.Tags.Add(t));
                        break;
                    case ApplyTags.Remove:
                        newTags.ForEach(t => series.Tags.Remove(t));
                        break;
                    case ApplyTags.Replace:
                        series.Tags = new HashSet<int>(newTags);
                        break;
                }
            }

            var validationResult = _seriesEditorValidator.Validate(series);

            if (!validationResult.IsValid)
            {
                throw new ValidationException(validationResult.Errors);
            }
        }

        var updated = _seriesService.UpdateSeries(seriesToUpdate, resource.MoveFiles);

        return TypedResults.Ok(updated.ToResource());
    }

    [HttpDelete]
    [Consumes("application/json")]
    public NoContent DeleteSeries([FromBody] SeriesEditorResource resource)
    {
        _seriesService.DeleteSeries(resource.PlatformIds, resource.DeleteFiles);

        return TypedResults.NoContent();
    }
}
