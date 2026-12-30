using System;
using System.Collections.Generic;
using System.Linq;
using Controllarr.Common.Cache;
using Controllarr.Core.Configuration;
using Controllarr.Core.Datastore;
using Controllarr.Core.MediaFiles;
using Controllarr.Core.MediaFiles.Events;
using Controllarr.Core.Messaging.Events;
using Controllarr.Core.Platforms.Events;
using NLog;

namespace Controllarr.Core.Platforms
{
    public interface IGameService
    {
        Game GetEpisode(int id);
        List<Game> GetEpisodes(IEnumerable<int> ids);
        Game FindEpisode(int platformId, int regionNumber, int gameNumber);
        Game FindEpisode(int platformId, int absoluteEpisodeNumber);
        Game FindEpisodeByTitle(int platformId, int regionNumber, string releaseTitle);
        List<Game> FindEpisodesBySceneNumbering(int platformId, int regionNumber, int gameNumber);
        List<Game> FindEpisodesBySceneNumbering(int platformId, int sceneAbsoluteEpisodeNumber);
        Game FindEpisode(int platformId, string date, int? part);
        List<Game> GetEpisodeBySeries(int platformId);
        List<Game> GetEpisodesBySeries(List<int> platformIds);
        List<Game> GetEpisodesBySeason(int platformId, int regionNumber);
        List<Game> GetEpisodesBySceneSeason(int platformId, int sceneSeasonNumber);
        List<Game> EpisodesWithFiles(int platformId);
        PagingSpec<Game> EpisodesWithoutFiles(PagingSpec<Game> pagingSpec, bool includeSpecials, HashSet<int> seriesTags = null);
        List<Game> GetEpisodesByFileId(int romFileId);
        List<Game> SearchByTitle(string term, int limit = 15);
        void UpdateEpisode(Game episode);
        void SetEpisodeMonitored(int gameId, bool monitored);
        void SetMonitored(IEnumerable<int> ids, bool monitored);
        void UpdateEpisodes(List<Game> episodes);
        void UpdateLastSearchTime(List<Game> episodes);
        List<Game> EpisodesBetweenDates(DateTime start, DateTime end, bool includeUnmonitored, bool includeSpecials);
        void InsertMany(List<Game> episodes);
        void UpdateMany(List<Game> episodes);
        void DeleteMany(List<Game> episodes);
        void SetEpisodeMonitoredBySeason(int platformId, int regionNumber, bool monitored);
        List<int> SetEpisodeMonitoredBySeries(int platformId, MonitorTypes monitor, int firstSeason, int lastSeason);
    }

    public class GameService : IGameService,
                                  IHandle<RomFileDeletedEvent>,
                                  IHandle<RomFileAddedEvent>,
                                  IHandleAsync<PlatformDeletedEvent>,
                                  IHandleAsync<PlatformScannedEvent>
    {
        private readonly IEpisodeRepository _episodeRepository;
        private readonly IConfigService _configService;
        private readonly ICached<HashSet<int>> _cache;
        private readonly Logger _logger;

        public GameService(IEpisodeRepository episodeRepository, IConfigService configService, ICacheManager cacheManager, Logger logger)
        {
            _episodeRepository = episodeRepository;
            _configService = configService;
            _cache = cacheManager.GetCache<HashSet<int>>(GetType());
            _logger = logger;
        }

        public Game GetEpisode(int id)
        {
            return _episodeRepository.Get(id);
        }

        public List<Game> GetEpisodes(IEnumerable<int> ids)
        {
            if (ids == null)
            {
                return new List<Game>();
            }

            var distinctIds = ids.Where(id => id > 0).Distinct().ToList();
            if (distinctIds.Count == 0)
            {
                return new List<Game>();
            }

            try
            {
                return _episodeRepository.Get(distinctIds).ToList();
            }
            catch (ApplicationException ex)
            {
                _logger.Debug(ex, "Some requested game IDs no longer exist; returning available games");

                var results = new List<Game>(distinctIds.Count);
                foreach (var id in distinctIds)
                {
                    try
                    {
                        var game = _episodeRepository.Get(id);
                        if (game != null)
                        {
                            results.Add(game);
                        }
                    }
                    catch (ModelNotFoundException)
                    {
                        // Skip stale or deleted game IDs so batch API queries remain resilient
                    }
                }

                return results;
            }
        }

        public Game FindEpisode(int platformId, int regionNumber, int gameNumber)
        {
            return _episodeRepository.Find(platformId, regionNumber, gameNumber);
        }

        public Game FindEpisode(int platformId, int absoluteEpisodeNumber)
        {
            return _episodeRepository.Find(platformId, absoluteEpisodeNumber);
        }

        public List<Game> FindEpisodesBySceneNumbering(int platformId, int regionNumber, int gameNumber)
        {
            return _episodeRepository.FindEpisodesBySceneNumbering(platformId, regionNumber, gameNumber);
        }

        public List<Game> FindEpisodesBySceneNumbering(int platformId, int sceneAbsoluteEpisodeNumber)
        {
            return _episodeRepository.FindEpisodesBySceneNumbering(platformId, sceneAbsoluteEpisodeNumber);
        }

        public Game FindEpisode(int platformId, string date, int? part)
        {
            return FindOneByReleaseDate(platformId, date, part);
        }

        public List<Game> GetEpisodeBySeries(int platformId)
        {
            return _episodeRepository.GetEpisodes(platformId).ToList();
        }

        public List<Game> GetEpisodesBySeries(List<int> platformIds)
        {
            return _episodeRepository.GetEpisodesBySeriesIds(platformIds).ToList();
        }

        public List<Game> GetEpisodesBySeason(int platformId, int regionNumber)
        {
            return _episodeRepository.GetEpisodes(platformId, regionNumber);
        }

        public List<Game> GetEpisodesBySceneSeason(int platformId, int sceneSeasonNumber)
        {
            return _episodeRepository.GetEpisodesBySceneSeason(platformId, sceneSeasonNumber);
        }

        public List<Game> SearchByTitle(string term, int limit = 15)
        {
            if (string.IsNullOrWhiteSpace(term))
            {
                return new List<Game>();
            }

            return _episodeRepository.SearchByTitle(term, limit);
        }

        public Game FindEpisodeByTitle(int platformId, int regionNumber, string releaseTitle)
        {
            // TODO: can replace this search mechanism with something smarter/faster/better
            var normalizedReleaseTitle = Parser.Parser.NormalizeEpisodeTitle(releaseTitle);
            var cleanNormalizedReleaseTitle = Parser.Parser.CleanSeriesTitle(normalizedReleaseTitle);
            var episodes = _episodeRepository.GetEpisodes(platformId, regionNumber);

            var possibleMatches = episodes.SelectMany(
                episode => new[]
                {
                    new
                    {
                        Position = normalizedReleaseTitle.IndexOf(Parser.Parser.NormalizeEpisodeTitle(episode.Title), StringComparison.CurrentCultureIgnoreCase),
                        Length = Parser.Parser.NormalizeEpisodeTitle(episode.Title).Length,
                        Episode = episode
                    },
                    new
                    {
                        Position = cleanNormalizedReleaseTitle.IndexOf(Parser.Parser.CleanSeriesTitle(Parser.Parser.NormalizeEpisodeTitle(episode.Title)), StringComparison.CurrentCultureIgnoreCase),
                        Length = Parser.Parser.NormalizeEpisodeTitle(episode.Title).Length,
                        Episode = episode
                    }
                });

            var matches = possibleMatches
                                .Where(e => e.Episode.Title.Length > 0 && e.Position >= 0)
                                .OrderBy(e => e.Position)
                                .ThenByDescending(e => e.Length)
                                .ToList();

            if (matches.Any())
            {
                return matches.First().Episode;
            }

            return null;
        }

        public List<Game> EpisodesWithFiles(int platformId)
        {
            return _episodeRepository.EpisodesWithFiles(platformId);
        }

        public PagingSpec<Game> EpisodesWithoutFiles(PagingSpec<Game> pagingSpec, bool includeSpecials, HashSet<int> seriesTags = null)
        {
            return _episodeRepository.EpisodesWithoutFiles(pagingSpec, includeSpecials, seriesTags);
        }

        public List<Game> GetEpisodesByFileId(int romFileId)
        {
            return _episodeRepository.GetEpisodeByFileId(romFileId);
        }

        public void UpdateEpisode(Game episode)
        {
            _episodeRepository.Update(episode);
        }

        public void SetEpisodeMonitored(int gameId, bool monitored)
        {
            var episode = _episodeRepository.Get(gameId);
            if (monitored && HiddenRegionsHelper.IsRegionHidden(_configService, episode.RegionNumber))
            {
                _logger.Debug("Keeping Game:{0} unmonitored because region {1} is hidden.", gameId, episode.RegionNumber);
                monitored = false;
            }

            _episodeRepository.SetMonitoredFlat(episode, monitored);

            _logger.Debug("Monitored flag for Episode:{0} was set to {1}", gameId, monitored);
        }

        public void SetMonitored(IEnumerable<int> ids, bool monitored)
        {
            if (monitored)
            {
                var hiddenRegions = HiddenRegionsHelper.ParseHiddenRegions(_configService?.HiddenRegions);
                if (hiddenRegions.Count > 0)
                {
                    var games = GetEpisodes(ids);
                    var allowedIds = games.Where(g => !hiddenRegions.Contains(g.RegionNumber)).Select(g => g.Id).ToList();
                    if (allowedIds.Count == 0)
                    {
                        return;
                    }

                    _episodeRepository.SetMonitored(allowedIds, true);
                    return;
                }
            }

            _episodeRepository.SetMonitored(ids, monitored);
        }

        public void SetEpisodeMonitoredBySeason(int platformId, int regionNumber, bool monitored)
        {
            if (monitored && HiddenRegionsHelper.IsRegionHidden(_configService, regionNumber))
            {
                _logger.Debug("Keeping region {0} on platform {1} unmonitored because it is hidden.", regionNumber, platformId);
                monitored = false;
            }

            _episodeRepository.SetMonitoredBySeason(platformId, regionNumber, monitored);
        }

        public List<int> SetEpisodeMonitoredBySeries(int platformId, MonitorTypes monitor, int firstSeason, int lastSeason)
        {
            var monitoredRegions = _episodeRepository.SetMonitored(platformId, monitor, firstSeason, lastSeason) ?? new List<int>();
            var hiddenRegions = HiddenRegionsHelper.ParseHiddenRegions(_configService?.HiddenRegions);
            if (hiddenRegions.Count > 0)
            {
                foreach (var region in hiddenRegions.Where(r => r >= 0))
                {
                    _episodeRepository.SetMonitoredBySeason(platformId, region, false);
                }

                monitoredRegions = monitoredRegions.Where(r => !hiddenRegions.Contains(r)).ToList();
            }

            return monitoredRegions;
        }

        public void UpdateEpisodes(List<Game> episodes)
        {
            _episodeRepository.UpdateMany(episodes);
        }

        public void UpdateLastSearchTime(List<Game> episodes)
        {
            _episodeRepository.SetFields(episodes, e => e.LastSearchTime);
        }

        public List<Game> EpisodesBetweenDates(DateTime start, DateTime end, bool includeUnmonitored, bool includeSpecials)
        {
            var episodes = _episodeRepository.EpisodesBetweenDates(start.ToUniversalTime(), end.ToUniversalTime(), includeUnmonitored, includeSpecials);

            return episodes;
        }

        public void InsertMany(List<Game> episodes)
        {
            _episodeRepository.InsertMany(episodes);
        }

        public void UpdateMany(List<Game> episodes)
        {
            _episodeRepository.UpdateMany(episodes);
        }

        public void DeleteMany(List<Game> episodes)
        {
            _episodeRepository.DeleteMany(episodes);
        }

        private Game FindOneByReleaseDate(int platformId, string date, int? part)
        {
            var episodes = _episodeRepository.Find(platformId, date);

            if (!episodes.Any())
            {
                return null;
            }

            if (episodes.Count == 1)
            {
                return episodes.First();
            }

            _logger.Debug("Multiple games with the same release date were found, will exclude special regions");

            var regularEpisodes = episodes.Where(e => e.RegionNumber > 0).ToList();

            if (regularEpisodes.Count == 1 && !part.HasValue)
            {
                _logger.Debug("Left with one game after excluding special regions");
                return regularEpisodes.First();
            }
            else if (part.HasValue && part.Value <= regularEpisodes.Count)
            {
                var sortedEpisodes = regularEpisodes.OrderBy(e => e.RegionNumber)
                                                               .ThenBy(e => e.GameNumber)
                                                                .ToList();

                return sortedEpisodes[part.Value - 1];
            }

            throw new InvalidOperationException($"Multiple games with the same release date found. Date: {date}");
        }

        public void Handle(RomFileDeletedEvent message)
        {
            foreach (var episode in GetEpisodesByFileId(message.RomFile.Id))
            {
                _logger.Debug("Detaching episode {0} from file.", episode.Id);

                var unmonitorEpisodes = _configService.AutoUnmonitorPreviouslyDownloadedGames;

                var unmonitorForReason = message.Reason != DeleteMediaFileReason.Upgrade &&
                                         message.Reason != DeleteMediaFileReason.ManualOverride &&
                                         message.Reason != DeleteMediaFileReason.MissingFromDisk;

                // If episode is being unlinked because it's missing from disk store it for
                if (message.Reason == DeleteMediaFileReason.MissingFromDisk && unmonitorEpisodes)
                {
                    lock (_cache)
                    {
                        var ids = _cache.Get(episode.PlatformId.ToString(), () => new HashSet<int>());

                        ids.Add(episode.Id);
                    }
                }

                _episodeRepository.ClearFileId(episode, unmonitorForReason && unmonitorEpisodes);
            }
        }

        public void Handle(RomFileAddedEvent message)
        {
            foreach (var episode in message.RomFile.Games.Value)
            {
                _episodeRepository.SetFileId(episode, message.RomFile.Id);

                lock (_cache)
                {
                    var ids = _cache.Find(episode.PlatformId.ToString());

                    if (ids?.Contains(episode.Id) == true)
                    {
                        ids.Remove(episode.Id);
                    }
                }

                _logger.Debug("Linking [{0}] > [{1}]", message.RomFile.RelativePath, episode);
            }
        }

        public void HandleAsync(PlatformDeletedEvent message)
        {
            var episodes = _episodeRepository.GetEpisodesBySeriesIds(message.Series.Select(s => s.Id).ToList());
            _episodeRepository.DeleteMany(episodes);
        }

        public void HandleAsync(PlatformScannedEvent message)
        {
            lock (_cache)
            {
                var ids = _cache.Find(message.Series.Id.ToString());

                if (ids?.Any() == true)
                {
                    _episodeRepository.SetMonitored(ids, false);
                }

                _cache.Remove(message.Series.Id.ToString());
            }
        }
    }
}
