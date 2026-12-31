using System.Net;
using Controllarr.Core.Datastore.Events;
using Controllarr.Core.DecisionEngine.Specifications;
using Controllarr.Core.Exceptions;
using Controllarr.Core.Languages;
using Controllarr.Core.MediaFiles;
using Controllarr.Core.MediaFiles.Events;
using Controllarr.Core.Messaging.Events;
using Controllarr.Core.Parser;
using Controllarr.Core.Parser.Model;
using Controllarr.Core.Platforms;
using Controllarr.Http;
using Controllarr.Http.REST;
using Controllarr.Http.REST.Attributes;
using Controllarr.SignalR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using BadRequestException = Controllarr.Http.REST.BadRequestException;

namespace Controllarr.Api.V5.RomFiles;

[V5ApiController]
public class RomFileController : RestControllerWithSignalR<RomFileResource, RomFile>,
                             IHandle<RomFileAddedEvent>,
                             IHandle<RomFileDeletedEvent>
{
    private readonly IMediaFileService _mediaFileService;
    private readonly IDeleteMediaFiles _mediaFileDeletionService;
    private readonly IPlatformService _seriesService;
    private readonly IUpgradableSpecification _upgradableSpecification;

    public RomFileController(IBroadcastSignalRMessage signalRBroadcaster,
                         IMediaFileService mediaFileService,
                         IDeleteMediaFiles mediaFileDeletionService,
                         IPlatformService seriesService,
                         IUpgradableSpecification upgradableSpecification)
        : base(signalRBroadcaster)
    {
        _mediaFileService = mediaFileService;
        _mediaFileDeletionService = mediaFileDeletionService;
        _seriesService = seriesService;
        _upgradableSpecification = upgradableSpecification;
    }

    protected override RomFileResource GetResourceById(int id)
    {
        var romFile = _mediaFileService.Get(id);
        var series = _seriesService.GetSeries(romFile.PlatformId);

        var resource = romFile.ToResource(series, _upgradableSpecification);

        return resource;
    }

    [HttpGet]
    [Produces("application/json")]
    public Results<Ok<List<RomFileResource>>, BadRequest> GetEpisodeFiles(int? platformId, [FromQuery] List<int>? romFileIds)
    {
        if (!platformId.HasValue && (romFileIds == null || !romFileIds.Any()))
        {
            throw new BadRequestException("platformId or romFileIds must be provided");
        }

        if (platformId.HasValue)
        {
            var series = _seriesService.GetSeries(platformId.Value);
            var files = _mediaFileService.GetFilesBySeries(platformId.Value);

            if (files == null)
            {
                return TypedResults.Ok(new List<RomFileResource>());
            }

            return TypedResults.Ok(files.ConvertAll(e => e.ToResource(series, _upgradableSpecification)));
        }
        else
        {
            var romFiles = _mediaFileService.Get(romFileIds);

            return TypedResults.Ok(romFiles.GroupBy(e => e.PlatformId)
                               .SelectMany(f =>
                               {
                                   var series = _seriesService.GetSeries(f.Key);
                                   return f.ToList().ConvertAll(e => e.ToResource(series, _upgradableSpecification));
                               })
                               .ToList());
        }
    }

    [RestPutById]
    [Consumes("application/json")]
    public Results<Accepted<RomFileResource>, NotFound> SetQuality([FromBody] RomFileResource episodeFileResource)
    {
        var romFile = _mediaFileService.Get(episodeFileResource.Id);
        romFile.Quality = episodeFileResource.Quality;

        if (episodeFileResource.SceneName != null && SceneChecker.IsSceneTitle(episodeFileResource.SceneName))
        {
            romFile.SceneName = episodeFileResource.SceneName;
        }

        if (episodeFileResource.ReleaseGroup != null)
        {
            romFile.ReleaseGroup = episodeFileResource.ReleaseGroup;
        }

        _mediaFileService.Update(romFile);
        return TypedAccepted(romFile.Id);
    }

    [RestDeleteById]
    public Results<NoContent, NotFound> DeleteEpisodeFile(int id)
    {
        var romFile = _mediaFileService.Get(id);

        if (romFile == null)
        {
            throw new ControllarrClientException(HttpStatusCode.NotFound, "Episode file not found");
        }

        var series = _seriesService.GetSeries(romFile.PlatformId);

        _mediaFileDeletionService.DeleteEpisodeFile(series, romFile);

        return TypedResults.NoContent();
    }

    [HttpDelete("bulk")]
    [Consumes("application/json")]
    public NoContent DeleteEpisodeFiles([FromBody] EpisodeFileListResource resource)
    {
        if (resource?.RomFileIds == null || !resource.RomFileIds.Any())
        {
            return TypedResults.NoContent();
        }

        var romFiles = _mediaFileService.GetFiles(resource.RomFileIds);
        if (romFiles == null || romFiles.Count == 0)
        {
            return TypedResults.NoContent();
        }

        foreach (var group in romFiles.GroupBy(f => f.PlatformId))
        {
            var series = _seriesService.GetSeries(group.Key);

            foreach (var romFile in group)
            {
                _mediaFileDeletionService.DeleteEpisodeFile(series, romFile);
            }
        }

        return TypedResults.NoContent();
    }

    [HttpPut("bulk")]
    [Consumes("application/json")]
    public Ok<List<RomFileResource>> SetPropertiesBulk([FromBody] List<RomFileResource> resources)
    {
        if (resources == null || resources.Count == 0)
        {
            return TypedResults.Ok(new List<RomFileResource>());
        }

        var romFiles = _mediaFileService.GetFiles(resources.Select(r => r.Id));
        if (romFiles == null || romFiles.Count == 0)
        {
            return TypedResults.Ok(new List<RomFileResource>());
        }

        var resourceById = resources.GroupBy(r => r.Id).ToDictionary(g => g.Key, g => g.First());

        foreach (var romFile in romFiles)
        {
            var resourceEpisodeFile = resourceById[romFile.Id];

            if (resourceEpisodeFile.Languages != null)
            {
                // Don't allow user to set files with 'Original' language
                romFile.Languages = resourceEpisodeFile.Languages.Where(l => l != null && l != Language.Original).ToList();
            }

            if (resourceEpisodeFile.Quality != null)
            {
                romFile.Quality = resourceEpisodeFile.Quality;
            }

            if (resourceEpisodeFile.SceneName != null && SceneChecker.IsSceneTitle(resourceEpisodeFile.SceneName))
            {
                romFile.SceneName = resourceEpisodeFile.SceneName;
            }

            if (resourceEpisodeFile.ReleaseGroup != null)
            {
                romFile.ReleaseGroup = resourceEpisodeFile.ReleaseGroup;
            }

            if (resourceEpisodeFile.IndexerFlags.HasValue)
            {
                romFile.IndexerFlags = (IndexerFlags)resourceEpisodeFile.IndexerFlags;
            }

            if (resourceEpisodeFile.ReleaseType != null)
            {
                romFile.ReleaseType = (ReleaseType)resourceEpisodeFile.ReleaseType;
            }
        }

        _mediaFileService.Update(romFiles);

        var updated = romFiles.GroupBy(f => f.PlatformId)
                                  .SelectMany(group =>
                                  {
                                      var series = _seriesService.GetSeries(group.Key);
                                      return group.Select(f => f.ToResource(series, _upgradableSpecification));
                                  })
                                  .ToList();

        return TypedResults.Ok(updated);
    }

    [NonAction]
    public void Handle(RomFileAddedEvent message)
    {
        BroadcastResourceChange(ModelAction.Updated, message.RomFile.Id);
    }

    [NonAction]
    public void Handle(RomFileDeletedEvent message)
    {
        BroadcastResourceChange(ModelAction.Deleted, message.RomFile.Id);
    }
}
