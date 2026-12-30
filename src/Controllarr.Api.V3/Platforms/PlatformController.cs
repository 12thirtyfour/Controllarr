using System.Collections.Generic;
using System.Linq;
using Controllarr.Common.Extensions;
using Controllarr.Core.Dat;
using Controllarr.Core.Datastore;
using Controllarr.Core.Datastore.Events;
using Controllarr.Core.MediaCover;
using Controllarr.Core.MediaFiles;
using Controllarr.Core.MediaFiles.Events;
using Controllarr.Core.Messaging.Events;
using Controllarr.Core.MetadataSource.Game;
using Controllarr.Core.Platforms;
using Controllarr.Core.Platforms.Events;
using Controllarr.Core.PlatformStats;
using Controllarr.Core.RootFolders;
using Controllarr.Core.Validation;
using Controllarr.Core.Validation.Paths;
using Controllarr.Http;
using Controllarr.Http.Extensions;
using Controllarr.Http.REST;
using Controllarr.Http.REST.Attributes;
using Controllarr.SignalR;
using FluentValidation;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace Controllarr.Api.V3.Platforms
{
    [V3ApiController]
    [Route("api/v3/platform")]
    [Route("api/v3/series")]
    public class PlatformController : RestControllerWithSignalR<PlatformResource, Controllarr.Core.Platforms.Platform>,
                                IHandle<GameImportedEvent>,
                                IHandle<RomFileDeletedEvent>,
                                IHandle<PlatformUpdatedEvent>,
                                IHandle<PlatformEditedEvent>,
                                IHandle<PlatformDeletedEvent>,
                                IHandle<PlatformRenamedEvent>,
                                IHandle<PlatformBulkEditedEvent>,
                                IHandle<MediaCoversUpdatedEvent>
    {
        private readonly IPlatformService _seriesService;
        private readonly IPlatformTranslationService _seriesTranslationService;
        private readonly IAddPlatformService _addSeriesService;
        private readonly ISeriesStatisticsService _seriesStatisticsService;
        private readonly IMapCoversToLocal _coverMapper;
        private readonly IRootFolderService _rootFolderService;
        private readonly IDatCacheService _datCacheService;

        public PlatformController(IBroadcastSignalRMessage signalRBroadcaster,
                            IPlatformService seriesService,
                            IPlatformTranslationService seriesTranslationService,
                            IAddPlatformService addSeriesService,
                            ISeriesStatisticsService seriesStatisticsService,
                            IMapCoversToLocal coverMapper,
                            IRootFolderService rootFolderService,
                            RootFolderValidator rootFolderValidator,
                            MappedNetworkDriveValidator mappedNetworkDriveValidator,
                            SeriesPathValidator seriesPathValidator,
                            SeriesExistsValidator seriesExistsValidator,
                            SeriesAncestorValidator seriesAncestorValidator,
                            SystemFolderValidator systemFolderValidator,
                            QualityProfileExistsValidator qualityProfileExistsValidator,
                            RootFolderExistsValidator rootFolderExistsValidator,
                            SeriesFolderAsRootFolderValidator seriesFolderAsRootFolderValidator,
                            IDatCacheService datCacheService = null)
            : base(signalRBroadcaster)
        {
            _seriesService = seriesService;
            _seriesTranslationService = seriesTranslationService;
            _addSeriesService = addSeriesService;
            _seriesStatisticsService = seriesStatisticsService;

            _coverMapper = coverMapper;
            _rootFolderService = rootFolderService;
            _datCacheService = datCacheService;

            SharedValidator.RuleFor(s => s.Path).Cascade(CascadeMode.Stop)
                .IsValidPath()
                .SetValidator(rootFolderValidator)
                .SetValidator(mappedNetworkDriveValidator)
                .SetValidator(seriesPathValidator)
                .SetValidator(seriesAncestorValidator)
                .SetValidator(systemFolderValidator)
                .When(s => s.Path.IsNotNullOrWhiteSpace());

            PostValidator.RuleFor(s => s.Path).Cascade(CascadeMode.Stop)
                .NotEmpty()
                .IsValidPath()
                .When(s => s.RootFolderPath.IsNullOrWhiteSpace());
            PostValidator.RuleFor(s => s.RootFolderPath).Cascade(CascadeMode.Stop)
                .NotEmpty()
                .IsValidPath()
                .SetValidator(rootFolderExistsValidator)
                .SetValidator(seriesFolderAsRootFolderValidator)
                .When(s => s.Path.IsNullOrWhiteSpace());

            PutValidator.RuleFor(s => s.Path).Cascade(CascadeMode.Stop)
                .NotEmpty()
                .IsValidPath();

            SharedValidator.RuleFor(s => s.QualityProfileId).Cascade(CascadeMode.Stop)
                .ValidId()
                .SetValidator(qualityProfileExistsValidator);

            PostValidator.RuleFor(s => s.Title).NotEmpty();
            PostValidator.RuleFor(s => s.CatalogId).GreaterThan(0).SetValidator(seriesExistsValidator);
        }

        [HttpGet]
        [Produces("application/json")]
        public List<PlatformResource> AllSeries(int? catalogId, bool includeSeasonImages = false)
        {
            var seriesStats = _seriesStatisticsService.SeriesStatistics();
            var seriesResources = new List<PlatformResource>();
            var translations = new List<PlatformTranslation>();

            if (catalogId.HasValue)
            {
                seriesResources.AddIfNotNull(_seriesService.FindByCatalogId(catalogId.Value).ToResource(includeSeasonImages));
            }
            else
            {
                seriesResources.AddRange(_seriesService.GetAllSeries().Select(s => s.ToResource(includeSeasonImages)));
            }

            if (seriesResources.Count == 1)
            {
                translations.AddRange(_seriesTranslationService.GetTranslations(seriesResources.First().Id));
            }
            else if (seriesResources.Count > 1)
            {
                translations.AddRange(_seriesTranslationService.GetTranslations());
            }

            MapCoversToLocal(seriesResources.ToArray());
            LinkSeriesStatistics(seriesResources, seriesStats.ToDictionary(x => x.SeriesId));
            PopulateAlternateTitles(seriesResources);
            PopulateTranslations(seriesResources, translations.GroupBy(x => x.PlatformId).ToDictionary(x => x.Key, g => g.ToList()));
            PopulateVerificationInfo(seriesResources);
            seriesResources.ForEach(LinkRootFolderPath);

            return seriesResources;
        }

        [NonAction]
        public override Results<Ok<PlatformResource>, NotFound> GetResourceByIdWithErrorHandler(int id)
        {
            return base.GetResourceByIdWithErrorHandler(id);
        }

        [RestGetById]
        [Produces("application/json")]
        public ActionResult<PlatformResource> GetResourceByIdWithErrorHandler(int id, [FromQuery] bool includeSeasonImages = false)
        {
            try
            {
                return GetSeriesResourceById(id, includeSeasonImages);
            }
            catch (ModelNotFoundException)
            {
                return NotFound();
            }
        }

        protected override PlatformResource GetResourceById(int id)
        {
            var includeSeasonImages = Request?.GetBooleanQueryParameter("includeSeasonImages", false) ?? false;

            // Parse IncludeImages and use it
            return GetSeriesResourceById(id, includeSeasonImages);
        }

        private PlatformResource GetSeriesResourceById(int id, bool includeSeasonImages = false)
        {
            var series = _seriesService.GetSeries(id);

            // Parse IncludeImages and use it
            return GetSeriesResource(series, includeSeasonImages);
        }

        [RestPostById]
        [Consumes("application/json")]
        [Produces("application/json")]
        public ActionResult<PlatformResource> AddSeries([FromBody] PlatformResource seriesResource)
        {
            var series = _addSeriesService.AddSeries(seriesResource.ToModel());

            return Created(series.Id);
        }

        [RestPutById]
        [Consumes("application/json")]
        [Produces("application/json")]
        public ActionResult<PlatformResource> UpdateSeries([FromBody] PlatformResource seriesResource, [FromQuery] bool moveFiles = false)
        {
            var series = _seriesService.GetSeries(seriesResource.Id);
            var sourcePath = series.Path;
            var destinationPath = seriesResource.Path;
            var seasonType = series.SeasonType;
            var language = series.Language;

            var model = seriesResource.ToModel(series);

            // Preserve existing seasonType unless encryption preference or seasonType was explicitly updated
            if (seriesResource.SeasonType.IsNullOrWhiteSpace() &&
                seriesResource.EncryptionPreference == series.EncryptionPreference &&
                seriesResource.PreferEncryptedRoms == series.PreferEncryptedRoms)
            {
                model.SeasonType = seasonType;
            }

            model.Language = seriesResource.Language ?? language;

            _seriesService.UpdateSeries(model, sourcePath, destinationPath, moveFiles);

            return Accepted(seriesResource.Id);
        }

        [RestDeleteById]
        public void DeleteSeries(int id, [FromQuery] bool deleteFiles = false)
        {
            if (!deleteFiles && Request?.Query != null &&
                Request.Query.TryGetValue("deleteFiles", out var dfVal) &&
                bool.TryParse(dfVal.FirstOrDefault(), out var parsedDf))
            {
                deleteFiles = parsedDf;
            }

            _seriesService.DeleteSeries(new List<int> { id }, deleteFiles);
        }

        private PlatformResource GetSeriesResource(Controllarr.Core.Platforms.Platform series, bool includeSeasonImages)
        {
            if (series == null)
            {
                return null;
            }

            var resource = series.ToResource(includeSeasonImages);
            MapCoversToLocal(resource);
            FetchAndLinkSeriesStatistics(resource);
            PopulateAlternateTitles(resource);
            FetchAndPopulateTranslations(resource);
            PopulateVerificationInfo(resource);
            LinkRootFolderPath(resource);

            return resource;
        }

        private void MapCoversToLocal(params IEnumerable<PlatformResource> series)
        {
            foreach (var seriesResource in series)
            {
                seriesResource.Images ??= new List<MediaCover>();
                GameCatalogProxy.EnsureCanonicalPlatformImages(seriesResource.CatalogId, seriesResource.TitleSlug, seriesResource.Title, seriesResource.Images);
                _coverMapper.ConvertToLocalUrls(seriesResource.Id, seriesResource.Images, seriesResource.Added);
            }
        }

        private void FetchAndLinkSeriesStatistics(PlatformResource resource)
        {
            LinkSeriesStatistics(resource, _seriesStatisticsService.SeriesStatistics(resource.Id, resource.QualityProfileId));
        }

        private void LinkSeriesStatistics(List<PlatformResource> resources, Dictionary<int, SeriesStatistics> seriesStatistics)
        {
            foreach (var series in resources)
            {
                if (seriesStatistics.TryGetValue(series.Id, out var stats))
                {
                    LinkSeriesStatistics(series, stats);
                }
            }
        }

        private void LinkSeriesStatistics(PlatformResource resource, SeriesStatistics seriesStatistics)
        {
            // Only set last released from statistics if it's missing from the series itself
            resource.LastReleased ??= seriesStatistics.LastReleased;

            resource.PreviousRelease = seriesStatistics.PreviousRelease;
            resource.NextRelease = seriesStatistics.NextRelease;
            resource.Statistics = seriesStatistics.ToResource(resource.Seasons);

            if (seriesStatistics.SeasonStatistics != null)
            {
                foreach (var season in resource.Seasons)
                {
                    season.Statistics = seriesStatistics.SeasonStatistics.SingleOrDefault(s => s.SeasonNumber == season.SeasonNumber)?.ToResource();
                }

                resource.Seasons = resource.Seasons
                    .Where(s => s.Statistics == null || s.Statistics.TotalEpisodeCount > 0)
                    .ToList();
            }
        }

        private void PopulateAlternateTitles(List<PlatformResource> resources)
        {
            foreach (var resource in resources)
            {
                PopulateAlternateTitles(resource);
            }
        }

        private void PopulateAlternateTitles(PlatformResource resource)
        {
            resource.AlternateTitles = new List<AlternateTitleResource>();
        }

        private void FetchAndPopulateTranslations(PlatformResource resource)
        {
            var translations = _seriesTranslationService.GetTranslations(resource.Id);

            PopulateTranslations(resource, translations);
        }

        private void PopulateTranslations(List<PlatformResource> resources, Dictionary<int, List<PlatformTranslation>> translations)
        {
            foreach (var resource in resources)
            {
                if (translations.TryGetValue(resource.Id, out var seriesTranslations))
                {
                    PopulateTranslations(resource, seriesTranslations);
                }
            }
        }

        private void PopulateTranslations(PlatformResource resource, List<PlatformTranslation> translations)
        {
            resource.Translations = translations.ToResource();
        }

        private void LinkRootFolderPath(PlatformResource resource)
        {
            resource.RootFolderPath = _rootFolderService.GetBestRootFolderPath(resource.Path);
        }

        private void PopulateVerificationInfo(List<PlatformResource> resources)
        {
            var allDatFiles = _datCacheService?.GetAllDatFiles();
            if (allDatFiles == null || allDatFiles.Count == 0)
            {
                return;
            }

            foreach (var resource in resources)
            {
                var verification = GameCatalogProxy.GetPlatformVerificationInfo(
                    resource.CatalogId,
                    resource.TitleSlug,
                    resource.Title,
                    resource.EncryptionPreference,
                    allDatFiles);

                resource.VerificationDatabases = verification.Databases;
                resource.VerificationMethods = verification.Methods;
            }
        }

        private void PopulateVerificationInfo(PlatformResource resource)
        {
            var allDatFiles = _datCacheService?.GetAllDatFiles();
            if (allDatFiles == null || allDatFiles.Count == 0)
            {
                return;
            }

            var verification = GameCatalogProxy.GetPlatformVerificationInfo(
                resource.CatalogId,
                resource.TitleSlug,
                resource.Title,
                resource.EncryptionPreference,
                allDatFiles);

            resource.VerificationDatabases = verification.Databases;
            resource.VerificationMethods = verification.Methods;
        }

        [NonAction]
        public void Handle(GameImportedEvent message)
        {
            BroadcastResourceChange(ModelAction.Updated, message.ImportedEpisode.PlatformId);
        }

        [NonAction]
        public void Handle(RomFileDeletedEvent message)
        {
            if (message.Reason == DeleteMediaFileReason.Upgrade)
            {
                return;
            }

            BroadcastResourceChange(ModelAction.Updated, message.EpisodeFile.PlatformId);
        }

        [NonAction]
        public void Handle(PlatformUpdatedEvent message)
        {
            BroadcastResourceChange(ModelAction.Updated, message.Series.Id);
        }

        [NonAction]
        public void Handle(PlatformEditedEvent message)
        {
            var resource = GetSeriesResource(message.Series, false);
            resource.EpisodesChanged = message.EpisodesChanged;
            BroadcastResourceChange(ModelAction.Updated, resource);
        }

        [NonAction]
        public void Handle(PlatformDeletedEvent message)
        {
            foreach (var series in message.Series)
            {
                BroadcastResourceChange(ModelAction.Deleted, GetSeriesResource(series, false));
            }
        }

        [NonAction]
        public void Handle(PlatformRenamedEvent message)
        {
            BroadcastResourceChange(ModelAction.Updated, message.Series.Id);
        }

        [NonAction]
        public void Handle(PlatformBulkEditedEvent message)
        {
            foreach (var series in message.Series)
            {
                BroadcastResourceChange(ModelAction.Updated, GetSeriesResource(series, false));
            }
        }

        [NonAction]
        public void Handle(MediaCoversUpdatedEvent message)
        {
            if (message.Updated)
            {
                BroadcastResourceChange(ModelAction.Updated, message.Series.Id);
            }
        }
    }
}
