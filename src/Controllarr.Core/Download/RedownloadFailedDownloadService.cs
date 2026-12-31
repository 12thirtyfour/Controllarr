using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using Controllarr.Core.Configuration;
using Controllarr.Core.Datastore;
using Controllarr.Core.IndexerSearch;
using Controllarr.Core.Messaging;
using Controllarr.Core.Messaging.Commands;
using Controllarr.Core.Messaging.Events;
using Controllarr.Core.Parser.Model;
using Controllarr.Core.Platforms;
using NLog;

namespace Controllarr.Core.Download
{
    public class RedownloadFailedDownloadService : IHandle<DownloadFailedEvent>
    {
        private const int MaxAutoRedownloadsPerWindow = 2;
        private static readonly TimeSpan AutoRedownloadWindow = TimeSpan.FromMinutes(30);

        private readonly ConcurrentDictionary<int, List<DateTime>> _recentRetriesByGame = new();
        private readonly IConfigService _configService;
        private readonly IGameService _episodeService;
        private readonly IManageCommandQueue _commandQueueManager;
        private readonly Logger _logger;

        public RedownloadFailedDownloadService(IConfigService configService,
                                               IGameService episodeService,
                                               IManageCommandQueue commandQueueManager,
                                               Logger logger)
        {
            _configService = configService;
            _episodeService = episodeService;
            _commandQueueManager = commandQueueManager;
            _logger = logger;
        }

        [EventHandleOrder(EventHandleOrder.Last)]
        public void Handle(DownloadFailedEvent message)
        {
            if (message.SkipRedownload)
            {
                _logger.Debug("Skip redownloading requested by user");
                return;
            }

            if (!_configService.AutoRedownloadFailed)
            {
                _logger.Debug("Auto redownloading failed games is disabled");
                return;
            }

            if (message.ReleaseSource == ReleaseSourceType.InteractiveSearch && !_configService.AutoRedownloadFailedFromInteractiveSearch)
            {
                _logger.Debug("Auto redownloading failed games from interactive search is disabled");
                return;
            }

            if (message.GameIds == null || message.GameIds.Count == 0)
            {
                return;
            }

            if (IsRetryLimitReached(message.GameIds))
            {
                _logger.Info(
                    "Skipping automatic redownload for game(s) [{0}]: reached retry cap ({1} retries within {2} minutes).",
                    string.Join(", ", message.GameIds),
                    MaxAutoRedownloadsPerWindow,
                    (int)AutoRedownloadWindow.TotalMinutes);
                return;
            }

            RecordRetryAttempt(message.GameIds);

            if (message.GameIds.Count == 1)
            {
                _logger.Debug("Failed download only contains one game, searching again");

                _commandQueueManager.Push(new GameSearchCommand(message.GameIds));

                return;
            }

            Game firstGame;
            try
            {
                firstGame = _episodeService.GetEpisode(message.GameIds.First());
            }
            catch (ModelNotFoundException)
            {
                firstGame = null;
            }

            if (firstGame == null)
            {
                _logger.Debug("Game {0} no longer exists in library, falling back to game search", message.GameIds.First());
                _commandQueueManager.Push(new GameSearchCommand(message.GameIds));
                return;
            }

            var regionNumber = firstGame.RegionNumber;
            var episodesInSeason = _episodeService.GetEpisodesBySeason(message.PlatformId, regionNumber);

            if (message.GameIds.Count == episodesInSeason.Count)
            {
                _logger.Debug("Failed download was entire region, searching again");

                _commandQueueManager.Push(new RegionSearchCommand
                {
                    PlatformId = message.PlatformId,
                    RegionNumber = regionNumber
                });

                return;
            }

            _logger.Debug("Failed download contains multiple games, searching again");

            _commandQueueManager.Push(new GameSearchCommand(message.GameIds));
        }

        private bool IsRetryLimitReached(IEnumerable<int> gameIds)
        {
            var cutoff = DateTime.UtcNow - AutoRedownloadWindow;

            foreach (var gameId in gameIds)
            {
                if (!_recentRetriesByGame.TryGetValue(gameId, out var timestamps))
                {
                    continue;
                }

                lock (timestamps)
                {
                    timestamps.RemoveAll(t => t < cutoff);
                    if (timestamps.Count >= MaxAutoRedownloadsPerWindow)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private void RecordRetryAttempt(IEnumerable<int> gameIds)
        {
            var now = DateTime.UtcNow;
            var cutoff = now - AutoRedownloadWindow;

            foreach (var gameId in gameIds)
            {
                var timestamps = _recentRetriesByGame.GetOrAdd(gameId, _ => new List<DateTime>());
                lock (timestamps)
                {
                    timestamps.RemoveAll(t => t < cutoff);
                    timestamps.Add(now);
                }
            }
        }
    }
}
