using System;
using System.Collections.Generic;
using System.Linq;
using Controllarr.Common.Cache;
using Controllarr.Common.Extensions;
using Controllarr.Core.IndexerSearch;
using Controllarr.Core.Messaging.Commands;
using Controllarr.Core.Messaging.Events;
using Controllarr.Core.Platforms.Events;
using NLog;

namespace Controllarr.Core.Platforms
{
    public interface IGameRefreshedService
    {
        void Search(Platform series);
    }

    public class GameRefreshedService : IGameRefreshedService, IHandle<GameInfoRefreshedEvent>
    {
        private readonly IManageCommandQueue _commandQueueManager;
        private readonly IGameService _episodeService;
        private readonly Logger _logger;
        private readonly ICached<List<int>> _searchCache;

        public GameRefreshedService(ICacheManager cacheManager,
                                   IManageCommandQueue commandQueueManager,
                                   IGameService episodeService,
                                   Logger logger)
        {
            _commandQueueManager = commandQueueManager;
            _episodeService = episodeService;
            _logger = logger;
            _searchCache = cacheManager.GetCache<List<int>>(GetType());
        }

        public void Search(Platform series)
        {
            var previouslyReleased = _searchCache.Find(series.Id.ToString());

            if (previouslyReleased != null && previouslyReleased.Any())
            {
                var missing = previouslyReleased.Select(e => _episodeService.GetEpisode(e)).Where(e => !e.HasFile).ToList();

                if (missing.Any())
                {
                    _logger.Info("Searching for {MissingCount} games from '{SeriesTitle}' that were recently added or had absolute episode number added", missing.Count, series.Title);
                    _commandQueueManager.Push(new GameSearchCommand(missing.Select(e => e.Id).ToList()));
                }
            }

            _searchCache.Remove(series.Id.ToString());
        }

        public void Handle(GameInfoRefreshedEvent message)
        {
            if (message.Series.AddOptions == null)
            {
                var toSearch = new List<int>();

                if (!message.Series.Monitored)
                {
                    _logger.Debug("Series is not monitored");
                    return;
                }

                var previouslyReleased = message.Added.Where(a =>
                        a.ReleaseDateUtc.HasValue &&
                        a.ReleaseDateUtc.Value.Between(DateTime.UtcNow.AddDays(-14), DateTime.UtcNow.AddDays(1)) &&
                        a.Monitored)
                    .Select(e => e.Id)
                    .ToList();

                if (previouslyReleased.Empty())
                {
                    _logger.Debug("Newly added games all release in the future");
                }

                toSearch.AddRange(previouslyReleased);

                if (toSearch.Any())
                {
                    _searchCache.Set(message.Series.Id.ToString(), toSearch.Distinct().ToList());
                }
            }
        }
    }
}
