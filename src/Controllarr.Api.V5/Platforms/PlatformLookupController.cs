using Controllarr.Http;
using Controllarr.Http.REST;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.ImportLists.Exclusions;
using NzbDrone.Core.Languages;
using NzbDrone.Core.MediaCover;
using NzbDrone.Core.MetadataSource;
using NzbDrone.Core.MetadataSource.Game;
using NzbDrone.Core.Organizer;
using NzbDrone.Core.Parser;
using NzbDrone.Core.PlatformStats;

namespace Controllarr.Api.V5.Platforms;

[V5ApiController("series/lookup")]
[Route("api/v5/platform/lookup")]
[Route("api/v5/series/lookup")]
public class PlatformLookupController : Controller
{
    private readonly ISearchForNewPlatforms _searchProxy;
    private readonly IGameCatalogService _gameCatalogService;
    private readonly IBuildFileNames _fileNameBuilder;
    private readonly IMapCoversToLocal _coverMapper;
    private readonly IImportListExclusionService _importListExclusionService;
    private readonly IConfigService _configService;

    public PlatformLookupController(
        ISearchForNewPlatforms searchProxy,
        IGameCatalogService gameCatalogService,
        IBuildFileNames fileNameBuilder,
        IMapCoversToLocal coverMapper,
        IImportListExclusionService importListExclusionService,
        IConfigService configService)
    {
        _searchProxy = searchProxy;
        _gameCatalogService = gameCatalogService;
        _fileNameBuilder = fileNameBuilder;
        _coverMapper = coverMapper;
        _importListExclusionService = importListExclusionService;
        _configService = configService;
    }

    [HttpGet]
    [Produces("application/json")]
    public Ok<IEnumerable<SeriesResource>> Search([FromQuery] string term, [FromQuery] int? language = null)
    {
        var languageId = language ?? _configService.PreferredMetadataLanguage;
        var searchLanguage = Language.All.FirstOrDefault(l => l.Id == languageId);

        if (searchLanguage == null || IsoLanguages.Get(searchLanguage) == null)
        {
            throw new BadRequestException($"Invalid language: {languageId}");
        }

        var catalogResults = _searchProxy.SearchForNewSeries(term, searchLanguage);
        return TypedResults.Ok(MapToResource(catalogResults));
    }

    private IEnumerable<SeriesResource> MapToResource(IEnumerable<NzbDrone.Core.Platforms.Platform> series)
    {
        foreach (var currentSeries in series)
        {
            var resource = currentSeries.ToResource();

            _coverMapper.ConvertToLocalUrls(resource.Id, resource.Images, resource.Added);

            var poster = currentSeries.Images.FirstOrDefault(c => c.CoverType == MediaCoverTypes.Poster);

            if (poster != null)
            {
                resource.RemotePoster = poster.RemoteUrl;
            }

            if (_gameCatalogService != null &&
                _gameCatalogService.TryGetGameEntry(currentSeries.CatalogId, out var gameEntry))
            {
                var platformSeries = new NzbDrone.Core.Platforms.Platform
                {
                    CatalogId = gameEntry.PlatformCatalogId,
                    Title = gameEntry.PlatformName,
                    Year = gameEntry.ReleaseYear
                };
                resource.Folder = _fileNameBuilder.GetSeriesFolder(platformSeries);
            }
            else
            {
                resource.Folder = _fileNameBuilder.GetSeriesFolder(currentSeries);
            }

            resource.Folders = [];
            resource.Statistics = new SeriesStatistics().ToResource(resource.Seasons);
            resource.IsExcluded = _importListExclusionService.FindByTvdbId(currentSeries.CatalogId) is not null;

            foreach (var translation in currentSeries.Translations)
            {
                resource.Folders.Add(new SeriesFolderResource
                {
                    Language = translation.Language,
                    Folder = _fileNameBuilder.GetSeriesFolder(currentSeries, translation.Title)
                });
            }

            yield return resource;
        }
    }
}
