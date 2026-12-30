using Controllarr.Common.Extensions;
using Controllarr.Core.Languages;
using Controllarr.Core.MediaFiles.GameImport.Manual;
using Controllarr.Core.Qualities;
using Controllarr.Http;
using Controllarr.Http.REST;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace Controllarr.Api.V5.ManualImport;

[V5ApiController]
public class ManualImportController : Controller
{
    private readonly IManualImportService _manualImportService;

    public ManualImportController(IManualImportService manualImportService)
    {
        _manualImportService = manualImportService;
    }

    [HttpGet]
    [Produces("application/json")]
    public Ok<List<ManualImportResource>> GetMediaFiles(string? folder, int? platformId, int? regionNumber, [FromQuery] string[]? downloadIds = null, bool filterExistingFiles = true)
    {
        if (platformId.HasValue && downloadIds == null)
        {
            return TypedResults.Ok(_manualImportService.GetMediaFiles(platformId.Value, regionNumber)
                .ToResource()
                .Select(AddQualityWeight)
                .ToList());
        }

        if (downloadIds != null && downloadIds.Any())
        {
            var files = new List<ManualImportItem>();

            foreach (var downloadId in downloadIds.Distinct())
            {
                files.AddRange(_manualImportService.GetMediaFiles(null, downloadId, platformId, filterExistingFiles));
            }

            return TypedResults.Ok(files.ToResource()
                .Select(AddQualityWeight)
                .ToList());
        }

        return TypedResults.Ok(_manualImportService.GetMediaFiles(folder, null, platformId, filterExistingFiles)
            .ToResource()
            .Select(AddQualityWeight)
            .ToList());
    }

    [HttpPost]
    [Consumes("application/json")]
    public Results<Ok<List<ManualImportResource>>, BadRequest> ReprocessItems([FromBody] List<ManualImportReprocessResource> items)
    {
        if (items is { Count: 0 })
        {
            throw new BadRequestException("items must be provided");
        }

        var updatedItems = new List<ManualImportItem>();

        foreach (var item in items)
        {
            var processedItem = _manualImportService.ReprocessItem(item.Path, item.DownloadId, item.PlatformId, item.RegionNumber, item.GameIds ?? new List<int>(), item.ReleaseGroup, item.Quality, item.Languages, item.IndexerFlags, item.ReleaseType);

            // Only use the processed item's languages, quality, and release group if the user hasn't specified them.
            // Languages won't be returned when reprocessing if the season/episode isn't filled in yet and we don't want to return no languages to the client.
            if (processedItem.Languages.Empty() || item.Languages.Count > 1 || (item.Languages.SingleOrDefault() ?? Language.Unknown) == Language.Unknown)
            {
                processedItem.Languages = item.Languages;
            }

            if (item.Quality?.Quality != Quality.Unknown)
            {
                processedItem.Quality = item.Quality;
            }

            if (item.ReleaseGroup.IsNotNullOrWhiteSpace())
            {
                processedItem.ReleaseGroup = item.ReleaseGroup;
            }

            if (item.RegionNumber.HasValue && !processedItem.RegionNumber.HasValue)
            {
                processedItem.RegionNumber = item.RegionNumber;
            }

            if (item.RelativePath.IsNotNullOrWhiteSpace())
            {
                processedItem.RelativePath = item.RelativePath;
            }

            updatedItems.Add(processedItem);
        }

        return TypedResults.Ok(updatedItems.ToResource());
    }

    private ManualImportResource AddQualityWeight(ManualImportResource item)
    {
        if (item.Quality != null)
        {
            item.QualityWeight = Quality.DefaultQualityDefinitions.Single(q => q.Quality == item.Quality.Quality).Weight;
            item.QualityWeight += item.Quality.Revision.Real * 10;
            item.QualityWeight += item.Quality.Revision.Version;
        }

        return item;
    }
}
