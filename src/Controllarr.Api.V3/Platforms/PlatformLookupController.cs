using System.Collections.Generic;
using System.Linq;
using Controllarr.Core.Languages;
using Controllarr.Core.MediaCover;
using Controllarr.Core.MetadataSource;
using Controllarr.Core.MetadataSource.Game;
using Controllarr.Core.Organizer;
using Controllarr.Core.Parser;
using Controllarr.Core.PlatformStats;
using Controllarr.Http;
using Controllarr.Http.REST;
using Microsoft.AspNetCore.Mvc;

namespace Controllarr.Api.V3.Platforms
{
    [V3ApiController("series/lookup")]
    [Route("api/v3/platform/lookup")]
    [Route("api/v3/series/lookup")]
    public class PlatformLookupController : Controller
    {
        private readonly ISearchForNewPlatforms _searchProxy;
        private readonly IGameCatalogService _gameCatalogService;
        private readonly IBuildFileNames _fileNameBuilder;
        private readonly IMapCoversToLocal _coverMapper;

        public PlatformLookupController(
            ISearchForNewPlatforms searchProxy,
            IGameCatalogService gameCatalogService,
            IBuildFileNames fileNameBuilder,
            IMapCoversToLocal coverMapper)
        {
            _searchProxy = searchProxy;
            _gameCatalogService = gameCatalogService;
            _fileNameBuilder = fileNameBuilder;
            _coverMapper = coverMapper;
        }

        [HttpGet]
        public IEnumerable<PlatformResource> Search([FromQuery] string term, [FromQuery] int? language = null)
        {
            var languageId = language ?? Language.English.Id;
            var searchLanguage = Language.All.FirstOrDefault(l => l.Id == languageId);

            if (searchLanguage == null || IsoLanguages.Get(searchLanguage) == null)
            {
                throw new BadRequestException($"Invalid language: {languageId}");
            }

            var catalogResults = _searchProxy.SearchForNewSeries(term, searchLanguage);
            return MapToResource(catalogResults);
        }

        private IEnumerable<PlatformResource> MapToResource(IEnumerable<Controllarr.Core.Platforms.Platform> series)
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
                    var platformSeries = new Controllarr.Core.Platforms.Platform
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

                resource.Folders = new List<SeriesFolderResource>();
                resource.Statistics = new SeriesStatistics().ToResource(resource.Seasons);
                resource.Translations = currentSeries.Translations.ToResource();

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
}
