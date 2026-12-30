using System;
using System.Collections.Generic;
using System.Linq;
using Controllarr.Common.Extensions;
using Controllarr.Core.Configuration;
using Controllarr.Core.Games;
using Controllarr.Core.Messaging.Events;
using Controllarr.Core.MetadataSource.Game;
using Controllarr.Core.Platforms.Events;
using NLog;

namespace Controllarr.Core.Platforms
{
    public interface IRefreshGameService
    {
        void RefreshGameInfo(Platform platform, IEnumerable<Game> remoteGames);
    }

    public class RefreshGameService : IRefreshGameService
    {
        private readonly IGameService _gameService;
        private readonly IEventAggregator _eventAggregator;
        private readonly IConfigService _configService;
        private readonly Logger _logger;

        public RefreshGameService(IGameService gameService, IEventAggregator eventAggregator, Logger logger, IConfigService configService = null)
        {
            _gameService = gameService;
            _eventAggregator = eventAggregator;
            _configService = configService;
            _logger = logger;
        }

        public void RefreshGameInfo(Platform platform, IEnumerable<Game> remoteGames)
        {
            _logger.Info("Starting game info refresh for: {0}", platform);
            var successCount = 0;
            var failCount = 0;

            var existingGames = _gameService.GetEpisodeBySeries(platform.Id);
            var regions = platform.Seasons;
            var hasExisting = existingGames.Any();

            var updateList = new List<Game>();
            var newList = new List<Game>();
            var dupeFreeRemoteGames = remoteGames.DistinctBy(m => new { m.RegionNumber, m.GameNumber }).ToList();

            var filteredGames = FilterGamesForCollectionStrategy(platform, dupeFreeRemoteGames, existingGames);
            var orderedGames = OrderGames(filteredGames.ToList()).ToList();

            var validExisting = existingGames
                .Where(e => (string.IsNullOrWhiteSpace(e.Title) || GameCatalogProxy.IsValidGameTitle(e.Title)) &&
                            (!RegionHelper.IsBios(e.Title) || e.RegionNumber == GameCatalogProxy.RegionBios))
                .ToList();

            var claimedGames = new HashSet<Game>(ReferenceEqualityComparer.Instance);
            var byCatalogId = new Dictionary<int, Queue<Game>>();
            var byRegionTitleFinale = new Dictionary<(int RegionNumber, string Title, string FinaleType), Queue<Game>>();
            var byRegionTitle = new Dictionary<(int RegionNumber, string Title), Queue<Game>>();
            var byTitle = new Dictionary<string, Queue<Game>>(StringComparer.OrdinalIgnoreCase);
            var byRegionGameNumber = new Dictionary<(int RegionNumber, int GameNumber), Queue<Game>>();

            static void AddToBucket<TKey>(Dictionary<TKey, Queue<Game>> dict, TKey key, Game game)
            {
                if (!dict.TryGetValue(key, out var queue))
                {
                    queue = new Queue<Game>();
                    dict[key] = queue;
                }

                queue.Enqueue(game);
            }

            Game PopUnclaimed<TKey>(Dictionary<TKey, Queue<Game>> dict, TKey key)
            {
                if (!dict.TryGetValue(key, out var queue))
                {
                    return null;
                }

                while (queue.Count > 0)
                {
                    var candidate = queue.Dequeue();
                    if (!claimedGames.Contains(candidate))
                    {
                        return candidate;
                    }
                }

                return null;
            }

            foreach (var existing in validExisting)
            {
                if (existing.CatalogId > 0)
                {
                    AddToBucket(byCatalogId, existing.CatalogId, existing);
                }

                if (existing.Title != null)
                {
                    var titleUpper = existing.Title.ToUpperInvariant();
                    var finaleUpper = (existing.FinaleType ?? string.Empty).ToUpperInvariant();
                    AddToBucket(byRegionTitleFinale, (existing.RegionNumber, titleUpper, finaleUpper), existing);
                    AddToBucket(byRegionTitle, (existing.RegionNumber, titleUpper), existing);
                    AddToBucket(byTitle, existing.Title, existing);
                }

                AddToBucket(byRegionGameNumber, (existing.RegionNumber, existing.GameNumber), existing);
            }

            var matchedExisting = new Game[orderedGames.Count];

            // Pass 1a: Exact CatalogId identity match
            for (var i = 0; i < orderedGames.Count; i++)
            {
                var game = orderedGames[i];
                if (game.CatalogId > 0)
                {
                    var match = PopUnclaimed(byCatalogId, game.CatalogId);
                    if (match != null)
                    {
                        matchedExisting[i] = match;
                        claimedGames.Add(match);
                    }
                }
            }

            // Pass 1b: Exact (RegionNumber, Title, FinaleType) match
            for (var i = 0; i < orderedGames.Count; i++)
            {
                if (matchedExisting[i] != null)
                {
                    continue;
                }

                var game = orderedGames[i];
                if (game.Title != null)
                {
                    var titleUpper = game.Title.ToUpperInvariant();
                    var finaleUpper = (game.FinaleType ?? string.Empty).ToUpperInvariant();
                    var match = PopUnclaimed(byRegionTitleFinale, (game.RegionNumber, titleUpper, finaleUpper));
                    if (match != null)
                    {
                        matchedExisting[i] = match;
                        claimedGames.Add(match);
                    }
                }
            }

            // Pass 1c: (RegionNumber, Title) match
            for (var i = 0; i < orderedGames.Count; i++)
            {
                if (matchedExisting[i] != null)
                {
                    continue;
                }

                var game = orderedGames[i];
                if (game.Title != null)
                {
                    var titleUpper = game.Title.ToUpperInvariant();
                    var match = PopUnclaimed(byRegionTitle, (game.RegionNumber, titleUpper));
                    if (match != null)
                    {
                        matchedExisting[i] = match;
                        claimedGames.Add(match);
                    }
                }
            }

            // Pass 1d: Title-only match
            for (var i = 0; i < orderedGames.Count; i++)
            {
                if (matchedExisting[i] != null)
                {
                    continue;
                }

                var game = orderedGames[i];
                if (game.Title != null)
                {
                    var match = PopUnclaimed(byTitle, game.Title);
                    if (match != null)
                    {
                        matchedExisting[i] = match;
                        claimedGames.Add(match);
                    }
                }
            }

            // Pass 2: Legacy slot fallback ONLY for synthetic/non-catalog entries with no RomFileId
            for (var i = 0; i < orderedGames.Count; i++)
            {
                if (matchedExisting[i] != null)
                {
                    continue;
                }

                var game = orderedGames[i];
                if (byRegionGameNumber.TryGetValue((game.RegionNumber, game.GameNumber), out var slotQueue))
                {
                    while (slotQueue.Count > 0)
                    {
                        var candidate = slotQueue.Dequeue();
                        if (!claimedGames.Contains(candidate) &&
                            candidate.CatalogId == 0 &&
                            candidate.RomFileId == 0)
                        {
                            matchedExisting[i] = candidate;
                            claimedGames.Add(candidate);
                            break;
                        }
                    }
                }
            }

            // Pass 3: Apply updates or insert new games
            for (var i = 0; i < orderedGames.Count; i++)
            {
                var game = orderedGames[i];
                try
                {
                    var gameToUpdate = matchedExisting[i];

                    var isNewGame = false;
                    if (gameToUpdate == null)
                    {
                        isNewGame = true;
                        gameToUpdate = new Game();
                        gameToUpdate.Monitored = GetMonitoredStatus(game, regions);
                        newList.Add(gameToUpdate);
                    }

                    var newTitle = game.Title ?? "TBA";
                    var mustUnmonitorHidden = !isNewGame &&
                                              gameToUpdate.Monitored &&
                                              HiddenRegionsHelper.IsRegionHidden(_configService, game.RegionNumber);
                    if (mustUnmonitorHidden)
                    {
                        gameToUpdate.Monitored = false;
                    }

                    var changed = isNewGame ||
                                  mustUnmonitorHidden ||
                                  gameToUpdate.PlatformId != platform.Id ||
                                  gameToUpdate.CatalogId != game.CatalogId ||
                                  gameToUpdate.GameNumber != game.GameNumber ||
                                  gameToUpdate.RegionNumber != game.RegionNumber ||
                                  !string.Equals(gameToUpdate.Title, newTitle, StringComparison.Ordinal) ||
                                  !string.Equals(gameToUpdate.Overview, game.Overview, StringComparison.Ordinal) ||
                                  !string.Equals(gameToUpdate.ReleaseDate, game.ReleaseDate, StringComparison.Ordinal) ||
                                  gameToUpdate.ReleaseDateUtc != game.ReleaseDateUtc ||
                                  !string.Equals(gameToUpdate.FinaleType, game.FinaleType, StringComparison.Ordinal) ||
                                  !AreRatingsEqual(gameToUpdate.Ratings, game.Ratings) ||
                                  !AreImagesEqual(gameToUpdate.Images, game.Images);

                    if (!isNewGame && changed)
                    {
                        updateList.Add(gameToUpdate);
                    }

                    if (changed)
                    {
                        gameToUpdate.PlatformId = platform.Id;
                        gameToUpdate.CatalogId = game.CatalogId;
                        gameToUpdate.GameNumber = game.GameNumber;
                        gameToUpdate.RegionNumber = game.RegionNumber;
                        gameToUpdate.Title = newTitle;
                        gameToUpdate.Overview = game.Overview;
                        gameToUpdate.ReleaseDate = game.ReleaseDate;
                        gameToUpdate.ReleaseDateUtc = game.ReleaseDateUtc;
                        gameToUpdate.FinaleType = game.FinaleType;
                        gameToUpdate.Ratings = game.Ratings;
                        gameToUpdate.Images = game.Images;
                    }

                    successCount++;
                }
                catch (Exception e)
                {
                    _logger.Fatal(e, "An error has occurred while updating game info for platform {0}. {1}", platform, game);
                    failCount++;
                }
            }

            UnmonitorReaddedGames(platform, newList, hasExisting);

            var unreferencedExisting = existingGames
                .Where(e => !claimedGames.Contains(e))
                .ToList();

            var gamesToDelete = unreferencedExisting
                .Where(e => e.RegionNumber != GameCatalogProxy.RegionBios)
                .ToList();

            _gameService.DeleteMany(gamesToDelete);
            if (updateList.Count > 0)
            {
                _gameService.UpdateMany(updateList);
            }

            _gameService.InsertMany(newList);

            _eventAggregator.PublishEvent(new GameInfoRefreshedEvent(platform, newList, updateList, unreferencedExisting));

            if (failCount != 0)
            {
                _logger.Info("Finished game refresh for platform: {0}. Successful: {1} - Failed: {2} ",
                    platform.Title,
                    successCount,
                    failCount);
            }
            else
            {
                _logger.Info("Finished game refresh for platform: {0}.", platform);
            }
        }

        private static bool AreRatingsEqual(Ratings left, Ratings right)
        {
            if (ReferenceEquals(left, right))
            {
                return true;
            }

            if (left == null || right == null)
            {
                return false;
            }

            return left.Votes == right.Votes && left.Value == right.Value;
        }

        private static bool AreImagesEqual(List<MediaCover.MediaCover> left, List<MediaCover.MediaCover> right)
        {
            if (ReferenceEquals(left, right))
            {
                return true;
            }

            var leftCount = left?.Count ?? 0;
            var rightCount = right?.Count ?? 0;
            if (leftCount != rightCount)
            {
                return false;
            }

            for (var i = 0; i < leftCount; i++)
            {
                if (left[i]?.CoverType != right[i]?.CoverType ||
                    !string.Equals(left[i]?.RemoteUrl, right[i]?.RemoteUrl, StringComparison.Ordinal) ||
                    !string.Equals(left[i]?.Url, right[i]?.Url, StringComparison.Ordinal))
                {
                    return false;
                }
            }

            return true;
        }

        private bool GetMonitoredStatus(Game game, IEnumerable<Region> regions)
        {
            if (HiddenRegionsHelper.IsRegionHidden(_configService, game.RegionNumber))
            {
                return false;
            }

            if (game.GameNumber == 0 && game.RegionNumber != 1)
            {
                return false;
            }

            var region = regions.SingleOrDefault(c => c.RegionNumber == game.RegionNumber);
            return region == null || region.Monitored;
        }

        private void UnmonitorReaddedGames(Platform platform, List<Game> games, bool hasExisting)
        {
            if (platform.AddOptions != null)
            {
                return;
            }

            var threshold = DateTime.UtcNow.AddDays(-14);

            var oldGames = games.Where(e => e.ReleaseDateUtc.HasValue && e.ReleaseDateUtc.Value.Before(threshold)).ToList();

            if (oldGames.Any())
            {
                if (hasExisting)
                {
                    _logger.Warn("Platform {0} ({1}) had {2} old games appear, please check monitored status.", platform.CatalogId, platform.Title, oldGames.Count);
                }
                else
                {
                    threshold = DateTime.UtcNow.AddDays(-1);

                    foreach (var game in games)
                    {
                        if (game.ReleaseDateUtc.HasValue && game.ReleaseDateUtc.Value.Before(threshold))
                        {
                            game.Monitored = false;
                        }
                    }

                    _logger.Warn("Platform {0} ({1}) had {2} old games appear, unmonitored released games to prevent unexpected downloads.", platform.CatalogId, platform.Title, oldGames.Count);
                }
            }
        }

        private IEnumerable<Game> FilterGamesForCollectionStrategy(Platform platform, IEnumerable<Game> games, List<Game> existingGames)
        {
            if (platform.CollectionStrategy == CollectionStrategy.Preservationist)
            {
                return games;
            }

            var preferInitial = platform.RevisionPreference == RevisionPreference.InitialRelease;
            var encryptionPref = platform.EncryptionPreference;

            var groups = games.GroupBy(e => $"{e.RegionNumber}:{GameCatalogProxy.ExtractBaseTitle(e.Title, e.FinaleType).ToLowerInvariant()}");
            var filtered = new List<Game>();

            foreach (var group in groups)
            {
                var groupList = group.ToList();

                var retailList = groupList
                    .Where(e => !GameCatalogProxy.IsPreReleaseVersion(e.FinaleType, e.Title))
                    .ToList();

                var candidateList = retailList.Count > 0 ? retailList : groupList;

                var baseGamePool = candidateList.Where(e => !GameCatalogProxy.IsUpdateVersion(e.FinaleType, e.Title)).ToList();
                var patchUpdatePool = candidateList.Where(e => GameCatalogProxy.IsPatchUpdateVersion(e.FinaleType, e.Title)).ToList();
                var dlcPool = candidateList.Where(e => GameCatalogProxy.IsUpdateVersion(e.FinaleType, e.Title) && !GameCatalogProxy.IsPatchUpdateVersion(e.FinaleType, e.Title)).ToList();

                void AddPreferredVersionGames(List<Game> candidates)
                {
                    if (candidates.Count == 0)
                    {
                        return;
                    }

                    var versionGroups = candidates
                        .GroupBy(e => GameCatalogProxy.ExtractVersionOnly(e.FinaleType, e.Title))
                        .OrderBy(vg => GameCatalogProxy.GetRevisionSortOrder(vg.Key))
                        .ToList();

                    if (versionGroups.Count == 0)
                    {
                        return;
                    }

                    var chosenVersionGroup = preferInitial ? versionGroups.First() : versionGroups.Last();
                    filtered.AddRange(chosenVersionGroup);
                }

                void ProcessPool(List<Game> pool)
                {
                    if (pool.Count == 0)
                    {
                        return;
                    }

                    var unencryptedRetail = pool
                        .Where(e => !GameCatalogProxy.IsEncryptedVersion(e.FinaleType, e.Title))
                        .ToList();
                    var encryptedRetail = pool
                        .Where(e => GameCatalogProxy.IsEncryptedVersion(e.FinaleType, e.Title))
                        .ToList();

                    if (encryptionPref == Games.EncryptionPreference.NotEncrypted ||
                        encryptionPref == Games.EncryptionPreference.Both)
                    {
                        if (unencryptedRetail.Count > 0)
                        {
                            AddPreferredVersionGames(unencryptedRetail);
                        }
                        else if (encryptionPref == Games.EncryptionPreference.NotEncrypted && encryptedRetail.Count > 0)
                        {
                            AddPreferredVersionGames(encryptedRetail);
                        }
                    }

                    if (encryptionPref == Games.EncryptionPreference.Encrypted ||
                        encryptionPref == Games.EncryptionPreference.Both)
                    {
                        if (encryptedRetail.Count > 0)
                        {
                            AddPreferredVersionGames(encryptedRetail);
                        }
                        else if (encryptionPref == Games.EncryptionPreference.Encrypted && unencryptedRetail.Count > 0)
                        {
                            AddPreferredVersionGames(unencryptedRetail);
                        }
                    }
                }

                if (baseGamePool.Count > 0)
                {
                    ProcessPool(baseGamePool);
                }
                else if (patchUpdatePool.Count == 0 && dlcPool.Count == 0)
                {
                    ProcessPool(candidateList);
                }

                if (patchUpdatePool.Count > 0)
                {
                    ProcessPool(patchUpdatePool);
                }

                if (dlcPool.Count > 0)
                {
                    ProcessPool(dlcPool);
                }
            }

            if (existingGames != null)
            {
                var filteredKeys = filtered
                    .Select(f => (f.RegionNumber, f.GameNumber))
                    .ToHashSet();

                foreach (var gameWithFile in existingGames)
                {
                    if (gameWithFile.RomFileId > 0 &&
                        filteredKeys.Add((gameWithFile.RegionNumber, gameWithFile.GameNumber)))
                    {
                        filtered.Add(gameWithFile);
                    }
                }
            }

            return filtered;
        }

        private IEnumerable<Game> OrderGames(List<Game> games)
        {
            return games.OrderBy(e => e.RegionNumber).ThenBy(e => e.GameNumber);
        }
    }
}
