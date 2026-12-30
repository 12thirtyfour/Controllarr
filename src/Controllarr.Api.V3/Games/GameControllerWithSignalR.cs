using System.Collections.Generic;
using Controllarr.Api.V3.Platforms;
using Controllarr.Api.V3.RomFiles;
using Controllarr.Core.Datastore.Events;
using Controllarr.Core.DecisionEngine.Specifications;
using Controllarr.Core.Download;
using Controllarr.Core.MediaFiles.Events;
using Controllarr.Core.Messaging.Events;
using Controllarr.Core.Platforms;
using Controllarr.Http.REST;
using Controllarr.SignalR;
using Microsoft.AspNetCore.Mvc;

namespace Controllarr.Api.V3.Games
{
    public abstract class GameControllerWithSignalR : RestControllerWithSignalR<EpisodeResource, Game>,
                                                         IHandle<GameGrabbedEvent>,
                                                         IHandle<GameImportedEvent>,
                                                         IHandle<RomFileDeletedEvent>
    {
        protected readonly IGameService _episodeService;
        protected readonly IPlatformService _seriesService;
        protected readonly IUpgradableSpecification _upgradableSpecification;

        protected GameControllerWithSignalR(IGameService episodeService,
                                           IPlatformService seriesService,
                                           IUpgradableSpecification upgradableSpecification,
                                           IBroadcastSignalRMessage signalRBroadcaster)
            : base(signalRBroadcaster)
        {
            _episodeService = episodeService;
            _seriesService = seriesService;
            _upgradableSpecification = upgradableSpecification;
        }

        protected GameControllerWithSignalR(IGameService episodeService,
                                           IPlatformService seriesService,
                                           IUpgradableSpecification upgradableSpecification,
                                           IBroadcastSignalRMessage signalRBroadcaster,
                                           string resource)
            : base(signalRBroadcaster)
        {
            _episodeService = episodeService;
            _seriesService = seriesService;
            _upgradableSpecification = upgradableSpecification;
        }

        protected override EpisodeResource GetResourceById(int id)
        {
            var episode = _episodeService.GetEpisode(id);
            var resource = MapToResource(episode, true, true, true);
            return resource;
        }

        protected EpisodeResource MapToResource(Game episode, bool includeSeries, bool includeEpisodeFile, bool includeImages)
        {
            var resource = episode.ToResource();

            if (includeSeries || includeEpisodeFile || includeImages)
            {
                var series = episode.Platform ?? _seriesService.GetSeries(episode.PlatformId);

                if (includeSeries)
                {
                    resource.Series = series.ToResource();
                }

                if (includeEpisodeFile && episode.RomFileId != 0)
                {
                    resource.EpisodeFile = episode.RomFile.Value.ToResource(series, _upgradableSpecification);
                }

                if (includeImages)
                {
                    resource.Images = episode.Images;
                }
            }

            return resource;
        }

        protected List<EpisodeResource> MapToResource(List<Game> episodes, bool includeSeries, bool includeEpisodeFile, bool includeImages)
        {
            var result = episodes.ToResource();

            if (includeSeries || includeEpisodeFile || includeImages)
            {
                var seriesDict = new Dictionary<int, Controllarr.Core.Platforms.Platform>();
                for (var i = 0; i < episodes.Count; i++)
                {
                    var episode = episodes[i];
                    var resource = result[i];

                    var series = episode.Platform ?? seriesDict.GetValueOrDefault(episodes[i].PlatformId) ?? _seriesService.GetSeries(episodes[i].PlatformId);
                    seriesDict[series.Id] = series;

                    if (includeSeries)
                    {
                        resource.Series = series.ToResource();
                    }

                    if (includeEpisodeFile && episode.RomFileId != 0)
                    {
                        resource.EpisodeFile = episode.RomFile.Value.ToResource(series, _upgradableSpecification);
                    }

                    if (includeImages)
                    {
                        resource.Images = episode.Images;
                    }
                }
            }

            return result;
        }

        [NonAction]
        public void Handle(GameGrabbedEvent message)
        {
            foreach (var episode in message.Episode.Episodes)
            {
                var resource = episode.ToResource();
                resource.Grabbed = true;

                BroadcastResourceChange(ModelAction.Updated, resource);
            }
        }

        [NonAction]
        public void Handle(GameImportedEvent message)
        {
            foreach (var episode in message.EpisodeInfo.Episodes)
            {
                BroadcastResourceChange(ModelAction.Updated, episode.Id);
            }
        }

        [NonAction]
        public void Handle(RomFileDeletedEvent message)
        {
            foreach (var episode in message.EpisodeFile.Games.Value)
            {
                BroadcastResourceChange(ModelAction.Updated, episode.Id);
            }
        }
    }
}
