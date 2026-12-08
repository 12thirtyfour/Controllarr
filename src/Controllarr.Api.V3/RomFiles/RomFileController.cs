using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using Controllarr.Http;
using Controllarr.Http.REST;
using Controllarr.Http.REST.Attributes;
using Microsoft.AspNetCore.Mvc;
using NzbDrone.Core.CustomFormats;
using NzbDrone.Core.Datastore.Events;
using NzbDrone.Core.DecisionEngine.Specifications;
using NzbDrone.Core.Exceptions;
using NzbDrone.Core.Languages;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.MediaFiles.Events;
using NzbDrone.Core.Messaging.Events;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Platforms;
using NzbDrone.SignalR;
using BadRequestException = Controllarr.Http.REST.BadRequestException;

namespace Controllarr.Api.V3.RomFiles
{
    [V3ApiController]
    [Route("api/v3/romfile")]
    [Route("api/v3/episodefile")]
    public class RomFileController : RestControllerWithSignalR<EpisodeFileResource, RomFile>,
                                 IHandle<RomFileAddedEvent>,
                                 IHandle<RomFileDeletedEvent>
    {
        private readonly IMediaFileService _mediaFileService;
        private readonly IDeleteMediaFiles _mediaFileDeletionService;
        private readonly IPlatformService _seriesService;
        private readonly ICustomFormatCalculationService _formatCalculator;
        private readonly IUpgradableSpecification _upgradableSpecification;

        public RomFileController(IBroadcastSignalRMessage signalRBroadcaster,
                             IMediaFileService mediaFileService,
                             IDeleteMediaFiles mediaFileDeletionService,
                             IPlatformService seriesService,
                             ICustomFormatCalculationService formatCalculator,
                             IUpgradableSpecification upgradableSpecification)
            : base(signalRBroadcaster)
        {
            _mediaFileService = mediaFileService;
            _mediaFileDeletionService = mediaFileDeletionService;
            _seriesService = seriesService;
            _formatCalculator = formatCalculator;
            _upgradableSpecification = upgradableSpecification;
        }

        protected override EpisodeFileResource GetResourceById(int id)
        {
            var episodeFile = _mediaFileService.Get(id);
            var series = _seriesService.GetSeries(episodeFile.PlatformId);

            var resource = episodeFile.ToResource(series, _upgradableSpecification, _formatCalculator);

            return resource;
        }

        [HttpGet]
        [Produces("application/json")]
        public List<EpisodeFileResource> GetEpisodeFiles(int? seriesId, [FromQuery] List<int> episodeFileIds)
        {
            if (!seriesId.HasValue && (episodeFileIds == null || !episodeFileIds.Any()))
            {
                throw new BadRequestException("seriesId or episodeFileIds must be provided");
            }

            if (seriesId.HasValue)
            {
                var series = _seriesService.GetSeries(seriesId.Value);
                var files = _mediaFileService.GetFilesBySeries(seriesId.Value);

                if (files == null)
                {
                    return new List<EpisodeFileResource>();
                }

                return files.ConvertAll(e => e.ToResource(series, _upgradableSpecification, _formatCalculator))
                            .ToList();
            }
            else
            {
                var episodeFiles = _mediaFileService.Get(episodeFileIds);

                return episodeFiles.GroupBy(e => e.PlatformId)
                                   .SelectMany(f =>
                                   {
                                       var series = _seriesService.GetSeries(f.Key);
                                       return f.ToList().ConvertAll(e => e.ToResource(series, _upgradableSpecification, _formatCalculator));
                                   })
                                   .ToList();
            }
        }

        [RestPutById]
        [Consumes("application/json")]
        public ActionResult<EpisodeFileResource> SetQuality([FromBody] EpisodeFileResource episodeFileResource)
        {
            var episodeFile = _mediaFileService.Get(episodeFileResource.Id);
            episodeFile.Quality = episodeFileResource.Quality;

            if (episodeFileResource.SceneName != null && SceneChecker.IsSceneTitle(episodeFileResource.SceneName))
            {
                episodeFile.SceneName = episodeFileResource.SceneName;
            }

            if (episodeFileResource.ReleaseGroup != null)
            {
                episodeFile.ReleaseGroup = episodeFileResource.ReleaseGroup;
            }

            _mediaFileService.Update(episodeFile);
            return Accepted(episodeFile.Id);
        }

        [Obsolete("Use bulk endpoint instead")]
        [HttpPut("editor")]
        [Consumes("application/json")]
        public object SetQuality([FromBody] EpisodeFileListResource resource)
        {
            if (resource?.EpisodeFileIds == null || !resource.EpisodeFileIds.Any())
            {
                return Accepted(new List<EpisodeFileResource>());
            }

            var episodeFiles = _mediaFileService.GetFiles(resource.EpisodeFileIds);
            if (episodeFiles == null || episodeFiles.Count == 0)
            {
                return Accepted(new List<EpisodeFileResource>());
            }

            foreach (var episodeFile in episodeFiles)
            {
                if (resource.Languages != null)
                {
                    episodeFile.Languages = resource.Languages;
                }

                if (resource.Quality != null)
                {
                    episodeFile.Quality = resource.Quality;
                }

                if (resource.SceneName != null && SceneChecker.IsSceneTitle(resource.SceneName))
                {
                    episodeFile.SceneName = resource.SceneName;
                }

                if (resource.ReleaseGroup != null)
                {
                    episodeFile.ReleaseGroup = resource.ReleaseGroup;
                }
            }

            _mediaFileService.Update(episodeFiles);

            var updated = episodeFiles.GroupBy(f => f.PlatformId)
                                      .SelectMany(group =>
                                      {
                                          var series = _seriesService.GetSeries(group.Key);
                                          return group.Select(f => f.ToResource(series, _upgradableSpecification, _formatCalculator));
                                      })
                                      .ToList();

            return Accepted(updated);
        }

        [RestDeleteById]
        public void DeleteEpisodeFile(int id)
        {
            var episodeFile = _mediaFileService.Get(id);

            if (episodeFile == null)
            {
                throw new NzbDroneClientException(HttpStatusCode.NotFound, "Episode file not found");
            }

            var series = _seriesService.GetSeries(episodeFile.PlatformId);

            _mediaFileDeletionService.DeleteEpisodeFile(series, episodeFile);
        }

        [HttpDelete("bulk")]
        [Consumes("application/json")]
        public object DeleteEpisodeFiles([FromBody] EpisodeFileListResource resource)
        {
            if (resource?.EpisodeFileIds == null || !resource.EpisodeFileIds.Any())
            {
                return new { };
            }

            var episodeFiles = _mediaFileService.GetFiles(resource.EpisodeFileIds);
            if (episodeFiles == null || episodeFiles.Count == 0)
            {
                return new { };
            }

            foreach (var group in episodeFiles.GroupBy(f => f.PlatformId))
            {
                var series = _seriesService.GetSeries(group.Key);

                foreach (var episodeFile in group)
                {
                    _mediaFileDeletionService.DeleteEpisodeFile(series, episodeFile);
                }
            }

            return new { };
        }

        [HttpPut("bulk")]
        [Consumes("application/json")]
        public object SetPropertiesBulk([FromBody] List<EpisodeFileResource> resources)
        {
            if (resources == null || resources.Count == 0)
            {
                return Accepted(new List<EpisodeFileResource>());
            }

            var episodeFiles = _mediaFileService.GetFiles(resources.Select(r => r.Id));
            if (episodeFiles == null || episodeFiles.Count == 0)
            {
                return Accepted(new List<EpisodeFileResource>());
            }

            var resourceById = resources.GroupBy(r => r.Id).ToDictionary(g => g.Key, g => g.First());

            foreach (var episodeFile in episodeFiles)
            {
                var resourceEpisodeFile = resourceById[episodeFile.Id];

                if (resourceEpisodeFile.Languages != null)
                {
                    // Don't allow user to set files with 'Original' language
                    episodeFile.Languages = resourceEpisodeFile.Languages.Where(l => l != null && l != Language.Original).ToList();
                }

                if (resourceEpisodeFile.Quality != null)
                {
                    episodeFile.Quality = resourceEpisodeFile.Quality;
                }

                if (resourceEpisodeFile.SceneName != null && SceneChecker.IsSceneTitle(resourceEpisodeFile.SceneName))
                {
                    episodeFile.SceneName = resourceEpisodeFile.SceneName;
                }

                if (resourceEpisodeFile.ReleaseGroup != null)
                {
                    episodeFile.ReleaseGroup = resourceEpisodeFile.ReleaseGroup;
                }

                if (resourceEpisodeFile.IndexerFlags.HasValue)
                {
                    episodeFile.IndexerFlags = (IndexerFlags)resourceEpisodeFile.IndexerFlags;
                }

                if (resourceEpisodeFile.ReleaseType != null)
                {
                    episodeFile.ReleaseType = (ReleaseType)resourceEpisodeFile.ReleaseType;
                }
            }

            _mediaFileService.Update(episodeFiles);

            var updated = episodeFiles.GroupBy(f => f.PlatformId)
                                      .SelectMany(group =>
                                      {
                                          var series = _seriesService.GetSeries(group.Key);
                                          return group.Select(f => f.ToResource(series, _upgradableSpecification, _formatCalculator));
                                      })
                                      .ToList();

            return Accepted(updated);
        }

        [NonAction]
        public void Handle(RomFileAddedEvent message)
        {
            BroadcastResourceChange(ModelAction.Updated, message.EpisodeFile.Id);
        }

        [NonAction]
        public void Handle(RomFileDeletedEvent message)
        {
            BroadcastResourceChange(ModelAction.Deleted, message.EpisodeFile.Id);
        }
    }
}
