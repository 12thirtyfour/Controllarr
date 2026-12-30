using Controllarr.Common.Extensions;
using Controllarr.Common.TPL;
using Controllarr.Core.Configuration;
using Controllarr.Core.Dat;
using Controllarr.Core.Datastore;
using Controllarr.Core.Datastore.Events;
using Controllarr.Core.Games;
using Controllarr.Core.Languages;
using Controllarr.Core.MediaCover;
using Controllarr.Core.MediaFiles;
using Controllarr.Core.MediaFiles.Events;
using Controllarr.Core.Messaging.Events;
using Controllarr.Core.MetadataSource;
using Controllarr.Core.MetadataSource.Game;
using Controllarr.Core.Parser;
using Controllarr.Core.Platforms;
using Controllarr.Core.Platforms.Events;
using Controllarr.Core.PlatformStats;
using Controllarr.Core.RootFolders;
using Controllarr.Core.Validation;
using Controllarr.Core.Validation.Paths;
using Controllarr.Http;
using Controllarr.Http.REST;
using Controllarr.Http.REST.Attributes;
using Controllarr.SignalR;
using FluentValidation;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace Controllarr.Api.V5.Platforms;

[V5ApiController]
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
    private readonly IAddPlatformService _addSeriesService;
    private readonly ISeriesStatisticsService _seriesStatisticsService;
    private readonly IPlatformTranslationService _seriesTranslationService;
    private readonly IMapCoversToLocal _coverMapper;
    private readonly IRootFolderService _rootFolderService;
    private readonly ISearchForNewPlatforms _searchProxy;
    private readonly IDatCacheService? _datCacheService;
    private readonly IConfigService? _configService;
    private readonly InlineValidator<AddAllPlatformsResource> _addAllValidator = new();

    private readonly LockByIdPool _seriesLockPool = new();
    private static readonly object AllSeriesCacheLock = new();
    private static readonly TimeSpan AllSeriesCacheTtl = TimeSpan.FromSeconds(5);
    private static readonly Dictionary<bool, (DateTime ExpiresUtc, List<PlatformResource> Resources)> AllSeriesCache = new();

    public PlatformController(IBroadcastSignalRMessage signalRBroadcaster,
                        IPlatformService seriesService,
                        IAddPlatformService addSeriesService,
                        ISeriesStatisticsService seriesStatisticsService,
                        IPlatformTranslationService seriesTranslationService,
                        IMapCoversToLocal coverMapper,
                        IRootFolderService rootFolderService,
                        ISearchForNewPlatforms searchProxy,
                        RootFolderValidator rootFolderValidator,
                        MappedNetworkDriveValidator mappedNetworkDriveValidator,
                        SeriesPathValidator seriesPathValidator,
                        SeriesExistsValidator seriesExistsValidator,
                        SeriesAncestorValidator seriesAncestorValidator,
                        SystemFolderValidator systemFolderValidator,
                        QualityProfileExistsValidator qualityProfileExistsValidator,
                        RootFolderExistsValidator rootFolderExistsValidator,
                        SeriesFolderAsRootFolderValidator seriesFolderAsRootFolderValidator,
                        SeriesSeasonTypeValidator seriesSeasonTypeValidator,
                        IDatCacheService? datCacheService = null,
                        IConfigService? configService = null)
        : base(signalRBroadcaster)
    {
        _seriesService = seriesService;
        _addSeriesService = addSeriesService;
        _seriesStatisticsService = seriesStatisticsService;
        _seriesTranslationService = seriesTranslationService;

        _coverMapper = coverMapper;
        _rootFolderService = rootFolderService;
        _searchProxy = searchProxy;
        _datCacheService = datCacheService;
        _configService = configService;

        _addAllValidator.RuleFor(s => s.RootFolderPath).Cascade(CascadeMode.Stop)
            .NotEmpty()
            .IsValidPath()
            .Must(path => _rootFolderService.All().Exists(r => r.Path.IsPathValid(Controllarr.Common.Disk.PathValidationType.CurrentOs) && r.Path.PathEquals(path)))
            .WithMessage("Root folder '{PropertyValue}' does not exist");
        _addAllValidator.RuleFor(s => s.QualityProfileId).Cascade(CascadeMode.Stop)
            .ValidId();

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

        SharedValidator.RuleFor(s => s.Language).Cascade(CascadeMode.Stop)
            .NotNull()
            .Must(l => IsoLanguages.Get(l!) != null)
            .WithMessage("Invalid Language value");

        SharedValidator.RuleFor(s => s.SeasonType).NotEmpty();
        PutValidator.RuleFor(s => s.SeasonType).SetValidator(seriesSeasonTypeValidator);

        PostValidator.RuleFor(s => s.Title).NotEmpty();
        PostValidator.RuleFor(s => s.CatalogId).GreaterThan(0).SetValidator(seriesExistsValidator);
    }

    [HttpGet]
    [Produces("application/json")]
    public Ok<List<PlatformResource>> AllSeries(int? catalogId, [FromQuery] SeriesSubresource[]? includeSubresources = null)
    {
        var includeSeasonImages = includeSubresources.Contains(SeriesSubresource.SeasonImages);

        if (!catalogId.HasValue)
        {
            lock (AllSeriesCacheLock)
            {
                if (AllSeriesCache.TryGetValue(includeSeasonImages, out var cached) &&
                    DateTime.UtcNow < cached.ExpiresUtc)
                {
                    return TypedResults.Ok(cached.Resources);
                }
            }
        }

        var seriesStats = _seriesStatisticsService.SeriesStatistics();
        var seriesResources = new List<PlatformResource>();

        if (catalogId.HasValue)
        {
            seriesResources.AddIfNotNull(_seriesService.FindByCatalogId(catalogId.Value)?.ToResource(includeSeasonImages));
        }
        else
        {
            seriesResources.AddRange(_seriesService.GetAllSeries().Select(s => s.ToResource(includeSeasonImages)));
        }

        MapCoversToLocal(seriesResources.ToArray());
        LinkSeriesStatistics(seriesResources, seriesStats.ToDictionary(x => x.SeriesId));
        PopulateAlternateTitles(seriesResources);
        PopulateTranslations(seriesResources);
        PopulateVerificationInfo(seriesResources);
        seriesResources.ForEach(LinkRootFolderPath);

        if (!catalogId.HasValue)
        {
            lock (AllSeriesCacheLock)
            {
                AllSeriesCache[includeSeasonImages] = (DateTime.UtcNow.Add(AllSeriesCacheTtl), seriesResources);
            }
        }

        return TypedResults.Ok(seriesResources);
    }

    private static void InvalidateAllSeriesCache()
    {
        lock (AllSeriesCacheLock)
        {
            AllSeriesCache.Clear();
        }
    }

    [NonAction]
    public override Results<Ok<PlatformResource>, NotFound> GetResourceByIdWithErrorHandler(int id)
    {
        return base.GetResourceByIdWithErrorHandler(id);
    }

    [RestGetById]
    [Produces("application/json")]
    public Results<Ok<PlatformResource>, NotFound> GetResourceByIdWithErrorHandler(int id, [FromQuery] SeriesSubresource[]? includeSubresources = null)
    {
        var includeSeasonImages = includeSubresources.Contains(SeriesSubresource.SeasonImages);

        try
        {
            var series = GetSeriesResourceById(id, includeSeasonImages);

            return series == null ? TypedResults.NotFound() : TypedResults.Ok(series);
        }
        catch (ModelNotFoundException)
        {
            return TypedResults.NotFound();
        }
    }

    protected override PlatformResource? GetResourceById(int id)
    {
        var includeSubresources = Request?.Query["includeSubresources"].Select(v =>
        {
            if (Enum.TryParse<SeriesSubresource>(v, true, out var enumValue))
            {
                return enumValue;
            }

            throw new BadRequestException($"The value '{v}' is not valid.");
        }) ?? [];

        var includeSeasonImages = includeSubresources.Contains(SeriesSubresource.SeasonImages);

        return GetSeriesResourceById(id, includeSeasonImages);
    }

    private PlatformResource? GetSeriesResourceById(int id, bool includeSeasonImages)
    {
        var series = _seriesService.GetSeries(id);

        return GetSeriesResource(series, includeSeasonImages);
    }

    [RestPostById]
    [Consumes("application/json")]
    [Produces("application/json")]
    public Results<Created<PlatformResource>, NotFound> AddSeries([FromBody] PlatformResource seriesResource)
    {
        var series = _addSeriesService.AddSeries(seriesResource.ToModel());
        InvalidateAllSeriesCache();

        return TypedCreated(series.Id);
    }

    private static readonly HashSet<string> DiscPlatformSlugs = new(StringComparer.OrdinalIgnoreCase)
    {
        "ps1", "ps2", "ps3", "psp", "segacd", "saturn", "dreamcast", "tgcd",
        "gamecube", "wii", "wiiu", "xbox", "xbox360", "jaguarcd", "3do",
        "cdi", "pcfx", "neogeocd", "amigacd32"
    };

    [HttpPost("addall")]
    [Consumes("application/json")]
    [Produces("application/json")]
    public Ok<List<PlatformResource>> AddAllPlatforms([FromBody] AddAllPlatformsResource resource)
    {
        var validationResult = _addAllValidator.Validate(resource);
        if (!validationResult.IsValid)
        {
            throw new ValidationException(validationResult.Errors);
        }

        var language = resource.Language ?? Language.English;
        var allCatalogPlatforms = _searchProxy.GetAllPlatforms(language);
        var isMonitorNone = resource.Monitor == MonitorTypes.None;
        var isCompletionist = resource.CollectionStrategy == CollectionStrategy.Preservationist;

        var existingSeries = _seriesService.GetAllSeries() ?? new List<Controllarr.Core.Platforms.Platform>();
        var existingCatalogIds = existingSeries.Select(s => s.CatalogId).ToHashSet();
        var existingSlugs = existingSeries
            .Where(s => !string.IsNullOrWhiteSpace(s.TitleSlug))
            .Select(s => s.TitleSlug)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var existingTitles = existingSeries
            .Where(s => !string.IsNullOrWhiteSpace(s.Title))
            .Select(s => s.Title)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var addedPlatforms = new List<Controllarr.Core.Platforms.Platform>();

        foreach (var platform in allCatalogPlatforms)
        {
            var slug = platform.TitleSlug ?? string.Empty;
            if (existingCatalogIds.Contains(platform.CatalogId) ||
                (!string.IsNullOrWhiteSpace(slug) && existingSlugs.Contains(slug)) ||
                (!string.IsNullOrWhiteSpace(platform.Title) && existingTitles.Contains(platform.Title)))
            {
                continue;
            }

            var isDisc = DiscPlatformSlugs.Contains(slug);
            var enableCompression = isDisc ? resource.DiscCompression : resource.CartridgeCompression;
            var archiveFormat = enableCompression ? "auto" : "none";

            var isNds = platform.CatalogId == 1012 || slug.Equals("nds", StringComparison.OrdinalIgnoreCase);
            var is3ds = platform.CatalogId == 1013 || slug.Equals("3ds", StringComparison.OrdinalIgnoreCase);
            var hasEncryptedCollections = isNds || is3ds;

            var encryptionPref = isNds
                ? resource.NdsEncryptionPreference
                : is3ds
                    ? resource.ThreeDsEncryptionPreference
                    : "notEncrypted";

            var effectiveEncryption = isCompletionist ? "both" : encryptionPref;
            var preferEncrypted = hasEncryptedCollections &&
                                  !isCompletionist &&
                                  string.Equals(effectiveEncryption, "encrypted", StringComparison.OrdinalIgnoreCase);

            var defaultSeasonType = platform.SeasonTypes?.FirstOrDefault(s => s.Type == "official")?.Type ??
                                    platform.SeasonTypes?.FirstOrDefault()?.Type ??
                                    "official";

            if (platform.Seasons != null)
            {
                foreach (var season in platform.Seasons)
                {
                    if (isMonitorNone)
                    {
                        season.Monitored = false;
                    }
                    else if (season.SeasonNumber == 0)
                    {
                        season.Monitored = resource.TrackUnlicensed;
                    }
                    else if (season.SeasonNumber == 5)
                    {
                        season.Monitored = resource.TrackHomebrew || resource.TrackAftermarket;
                    }
                    else if (season.SeasonNumber == 6)
                    {
                        season.Monitored = resource.TrackRomHacks;
                    }
                    else if (season.SeasonNumber == 9)
                    {
                        season.Monitored = resource.TrackTranslations;
                    }
                }
            }

            platform.Monitored = !isMonitorNone;
            platform.RootFolderPath = resource.RootFolderPath;
            platform.QualityProfileId = resource.QualityProfileId > 0 ? resource.QualityProfileId : 1;
            platform.OriginalLanguage = language;
            platform.RegionFolder = true;
            platform.SeriesType = (SeriesTypes)resource.SeriesType;
            platform.CollectionStrategy = resource.CollectionStrategy;
            platform.RevisionPreference = resource.RevisionPreference;
            platform.PinnedVersion = resource.PinnedVersion ?? string.Empty;
            platform.PreferredArchiveFormat = archiveFormat;
            platform.Certification = archiveFormat;
            platform.PreferEncryptedRoms = preferEncrypted;
            platform.UseSceneNumbering = preferEncrypted;
            platform.SeasonType = hasEncryptedCollections ? effectiveEncryption : defaultSeasonType;
            platform.Tags = resource.Tags ?? new HashSet<int>();
            platform.AddOptions = new Controllarr.Core.Platforms.AddPlatformOptions
            {
                Monitor = resource.Monitor,
                SearchForMissingEpisodes = resource.SearchForMissingGames,
                SearchForCutoffUnmetEpisodes = resource.SearchForCutoffUnmetGames
            };

            try
            {
                var added = _addSeriesService.AddSeries(platform);
                if (added != null)
                {
                    addedPlatforms.Add(added);
                    existingCatalogIds.Add(added.CatalogId);
                    if (!string.IsNullOrWhiteSpace(added.TitleSlug))
                    {
                        existingSlugs.Add(added.TitleSlug);
                    }

                    if (!string.IsNullOrWhiteSpace(added.Title))
                    {
                        existingTitles.Add(added.Title);
                    }
                }
            }
            catch (Exception)
            {
                // Skip platforms that already exist or fail per-platform constraints during bulk add
            }
        }

        if (addedPlatforms.Count > 0)
        {
            InvalidateAllSeriesCache();
        }

        return TypedResults.Ok(addedPlatforms.ToResource());
    }

    [RestPutById]
    [Consumes("application/json")]
    [Produces("application/json")]
    public Results<Accepted<PlatformResource>, NotFound> UpdateSeries([FromBody] PlatformResource seriesResource, [FromQuery] bool moveFiles = false)
    {
        var series = _seriesService.GetSeries(seriesResource.Id);
        var sourcePath = series.Path;
        var destinationPath = seriesResource.Path;

        var model = seriesResource.ToModel(series);

        _seriesService.UpdateSeries(model, sourcePath, destinationPath, moveFiles);
        InvalidateAllSeriesCache();

        return TypedAccepted(seriesResource.Id);
    }

    [HttpPut("{id:int}/season")]
    [Consumes("application/json")]
    [Produces("application/json")]
    public Results<Ok<SeasonResource>, NotFound> UpdateSeasonMonitored([FromRoute] int id, [FromBody] SeasonResource seasonResource)
    {
        lock (_seriesLockPool.GetLock(id))
        {
            var series = _seriesService.GetSeries(id);
            var season = series.Seasons.FirstOrDefault(s => s.SeasonNumber == seasonResource.SeasonNumber);

            if (season == null)
            {
                return TypedResults.NotFound();
            }

            var desiredMonitored = seasonResource.Monitored;
            if (desiredMonitored && HiddenRegionsHelper.IsRegionHidden(_configService, season.SeasonNumber))
            {
                desiredMonitored = false;
            }

            season.Monitored = desiredMonitored;

            _seriesService.UpdateSeries(series);

            if (desiredMonitored && !series.Monitored)
            {
                series.Monitored = true;
                _seriesService.UpdateSeries(series, updateEpisodesToMatchSeason: false);
            }

            InvalidateAllSeriesCache();
            BroadcastResourceChange(ModelAction.Updated, GetSeriesResource(series, false)!);

            return TypedResults.Ok(season.ToResource());
        }
    }

    [RestDeleteById]
    public NoContent DeleteSeries(int id, [FromQuery] bool deleteFiles = false)
    {
        if (!deleteFiles && Request?.Query != null &&
            Request.Query.TryGetValue("deleteFiles", out var dfVal) &&
            bool.TryParse(dfVal.FirstOrDefault(), out var parsedDf))
        {
            deleteFiles = parsedDf;
        }

        _seriesService.DeleteSeries(new List<int> { id }, deleteFiles);
        InvalidateAllSeriesCache();

        return TypedResults.NoContent();
    }

    private PlatformResource? GetSeriesResource(Controllarr.Core.Platforms.Platform? series, bool includeSeasonImages)
    {
        if (series == null)
        {
            return null;
        }

        var resource = series.ToResource(includeSeasonImages);
        MapCoversToLocal(resource);
        FetchAndLinkSeriesStatistics(resource);
        PopulateAlternateTitles(resource);
        PopulateTranslations(resource);
        PopulateVerificationInfo(resource);
        LinkRootFolderPath(resource);

        return resource;
    }

    private void MapCoversToLocal(params PlatformResource[] series)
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
                season.Statistics = seriesStatistics.SeasonStatistics?.SingleOrDefault(s => s.SeasonNumber == season.SeasonNumber)?.ToResource();
            }

            resource.Seasons = resource.Seasons
                .Where(s => s.Statistics == null || s.Statistics.TotalGameCount > 0)
                .ToList();
        }
    }

    private void PopulateTranslations(List<PlatformResource> resources)
    {
        var translations = _seriesTranslationService.GetTranslations()
            .GroupBy(t => t.PlatformId)
            .ToDictionary(g => g.Key, g => g.ToList());

        foreach (var resource in resources)
        {
            if (translations.TryGetValue(resource.Id, out var seriesTranslations))
            {
                resource.Translations = seriesTranslations
                    .Select(t => new PlatformTranslationResource
                    {
                        Language = t.Language,
                        Title = t.Title
                    })
                    .ToList();
            }
        }
    }

    private void PopulateTranslations(PlatformResource resource)
    {
        resource.Translations = _seriesTranslationService.GetTranslations(resource.Id).ToResource();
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

    private void LinkRootFolderPath(PlatformResource resource)
    {
        resource.RootFolderPath = _rootFolderService.GetBestRootFolderPath(resource.Path);
    }

    private static EncryptionPreference ResolveEncryptionPreference(PlatformResource resource)
    {
        if (string.Equals(resource.SeasonType, "both", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(resource.SeasonType, "encrypted", StringComparison.OrdinalIgnoreCase))
        {
            return GameCatalogProxy.ParseEncryptionPreference(resource.SeasonType);
        }

        return resource.PreferEncryptedRoms
            ? EncryptionPreference.Encrypted
            : EncryptionPreference.NotEncrypted;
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
                ResolveEncryptionPreference(resource),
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
            ResolveEncryptionPreference(resource),
            allDatFiles);

        resource.VerificationDatabases = verification.Databases;
        resource.VerificationMethods = verification.Methods;
    }

    [NonAction]
    public void Handle(GameImportedEvent message)
    {
        InvalidateAllSeriesCache();
        BroadcastResourceChange(ModelAction.Updated, message.ImportedEpisode.PlatformId);
    }

    [NonAction]
    public void Handle(RomFileDeletedEvent message)
    {
        if (message.Reason == DeleteMediaFileReason.Upgrade)
        {
            return;
        }

        InvalidateAllSeriesCache();
        BroadcastResourceChange(ModelAction.Updated, message.EpisodeFile.PlatformId);
    }

    [NonAction]
    public void Handle(PlatformUpdatedEvent message)
    {
        InvalidateAllSeriesCache();
        BroadcastResourceChange(ModelAction.Updated, message.Series.Id);
    }

    [NonAction]
    public void Handle(PlatformEditedEvent message)
    {
        InvalidateAllSeriesCache();
        var resource = GetSeriesResource(message.Series, false);

        if (resource == null)
        {
            return;
        }

        resource.GamesChanged = message.EpisodesChanged;
        BroadcastResourceChange(ModelAction.Updated, resource);
    }

    [NonAction]
    public void Handle(PlatformDeletedEvent message)
    {
        InvalidateAllSeriesCache();

        foreach (var series in message.Series)
        {
            var resource = GetSeriesResource(series, false);

            if (resource == null)
            {
                continue;
            }

            BroadcastResourceChange(ModelAction.Deleted, resource);
        }
    }

    [NonAction]
    public void Handle(PlatformRenamedEvent message)
    {
        InvalidateAllSeriesCache();
        BroadcastResourceChange(ModelAction.Updated, message.Series.Id);
    }

    [NonAction]
    public void Handle(PlatformBulkEditedEvent message)
    {
        InvalidateAllSeriesCache();

        foreach (var series in message.Series)
        {
            var resource = GetSeriesResource(series, false);

            if (resource == null)
            {
                continue;
            }

            BroadcastResourceChange(ModelAction.Updated, resource);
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
