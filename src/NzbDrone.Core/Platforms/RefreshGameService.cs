using System;
using System.Collections.Generic;
using System.Linq;
using NLog;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Games;
using NzbDrone.Core.Messaging.Events;
using NzbDrone.Core.MetadataSource.Game;
using NzbDrone.Core.Platforms.Events;

namespace NzbDrone.Core.Platforms
{
    public interface IRefreshGameService
    {
        void RefreshGameInfo(Series platform, IEnumerable<Episode> remoteGames);
    }

    public class RefreshGameService : IRefreshGameService
    {
        private readonly IEpisodeService _gameService;
        private readonly IEventAggregator _eventAggregator;
        private readonly Logger _logger;

        public RefreshGameService(IEpisodeService gameService, IEventAggregator eventAggregator, Logger logger)
        {
            _gameService = gameService;
            _eventAggregator = eventAggregator;
            _logger = logger;
        }

        public void RefreshGameInfo(Series platform, IEnumerable<Episode> remoteGames)
        {
            _logger.Info("Starting game info refresh for: {0}", platform);
            var successCount = 0;
            var failCount = 0;

            var existingGames = _gameService.GetEpisodeBySeries(platform.Id);
            var regions = platform.Seasons;
            var hasExisting = existingGames.Any();

            var updateList = new List<Episode>();
            var newList = new List<Episode>();
            var dupeFreeRemoteGames = remoteGames.DistinctBy(m => new { m.RegionNumber, m.GameNumber }).ToList();

            var filteredGames = FilterGamesForCollectionStrategy(platform, dupeFreeRemoteGames, existingGames);
            var orderedGames = OrderGames(filteredGames.ToList()).ToList();

            var validExisting = existingGames
                .Where(e => (string.IsNullOrWhiteSpace(e.Title) || GameCatalogProxy.IsValidGameTitle(e.Title)) &&
                            (!RegionHelper.IsBios(e.Title) || e.RegionNumber == GameCatalogProxy.RegionBios) &&
                            !GameCatalogProxy.IsExcludedReleaseEdition(e.Title, e.Overview) &&
                            !GameCatalogProxy.IsExcludedReleaseEditionLabel(e.FinaleType))
                .ToList();

            var claimedGames = new HashSet<Episode>(ReferenceEqualityComparer.Instance);
            var byCatalogId = new Dictionary<int, Queue<Episode>>();
            var byRegionTitleFinale = new Dictionary<(int RegionNumber, string Title, string FinaleType), Queue<Episode>>();
            var byRegionTitle = new Dictionary<(int RegionNumber, string Title), Queue<Episode>>();
            var byTitle = new Dictionary<string, Queue<Episode>>(StringComparer.OrdinalIgnoreCase);
            var byRegionGameNumber = new Dictionary<(int RegionNumber, int GameNumber), Queue<Episode>>();

            static void AddToBucket<TKey>(Dictionary<TKey, Queue<Episode>> dict, TKey key, Episode game)
            {
                if (!dict.TryGetValue(key, out var queue))
                {
                    queue = new Queue<Episode>();
                    dict[key] = queue;
                }

                queue.Enqueue(game);
            }

            Episode PopUnclaimed<TKey>(Dictionary<TKey, Queue<Episode>> dict, TKey key)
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
                if (existing.TvdbId > 0)
                {
                    AddToBucket(byCatalogId, existing.TvdbId, existing);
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

            foreach (var game in orderedGames)
            {
                try
                {
                    Episode gameToUpdate = null;

                    if (game.TvdbId > 0)
                    {
                        gameToUpdate = PopUnclaimed(byCatalogId, game.TvdbId);
                    }

                    if (gameToUpdate == null && game.Title != null)
                    {
                        var titleUpper = game.Title.ToUpperInvariant();
                        var finaleUpper = (game.FinaleType ?? string.Empty).ToUpperInvariant();
                        gameToUpdate = PopUnclaimed(byRegionTitleFinale, (game.RegionNumber, titleUpper, finaleUpper))
                            ?? PopUnclaimed(byRegionTitle, (game.RegionNumber, titleUpper))
                            ?? PopUnclaimed(byTitle, game.Title);
                    }

                    if (gameToUpdate == null)
                    {
                        gameToUpdate = PopUnclaimed(byRegionGameNumber, (game.RegionNumber, game.GameNumber));
                    }

                    var isNewGame = false;
                    if (gameToUpdate != null)
                    {
                        claimedGames.Add(gameToUpdate);
                    }
                    else
                    {
                        isNewGame = true;
                        gameToUpdate = new Episode();
                        gameToUpdate.Monitored = GetMonitoredStatus(game, regions);
                        newList.Add(gameToUpdate);
                    }

                    var newTitle = game.Title ?? "TBA";
                    var changed = isNewGame ||
                                  gameToUpdate.PlatformId != platform.Id ||
                                  gameToUpdate.TvdbId != game.TvdbId ||
                                  gameToUpdate.GameNumber != game.GameNumber ||
                                  gameToUpdate.RegionNumber != game.RegionNumber ||
                                  !string.Equals(gameToUpdate.Title, newTitle, StringComparison.Ordinal) ||
                                  !string.Equals(gameToUpdate.Overview, game.Overview, StringComparison.Ordinal) ||
                                  !string.Equals(gameToUpdate.ReleaseDate, game.ReleaseDate, StringComparison.Ordinal) ||
                                  gameToUpdate.ReleaseDateUtc != game.ReleaseDateUtc ||
                                  gameToUpdate.Runtime != game.Runtime ||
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
                        gameToUpdate.TvdbId = game.TvdbId;
                        gameToUpdate.GameNumber = game.GameNumber;
                        gameToUpdate.RegionNumber = game.RegionNumber;
                        gameToUpdate.Title = newTitle;
                        gameToUpdate.Overview = game.Overview;
                        gameToUpdate.ReleaseDate = game.ReleaseDate;
                        gameToUpdate.ReleaseDateUtc = game.ReleaseDateUtc;
                        gameToUpdate.Runtime = game.Runtime;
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

        private bool GetMonitoredStatus(Episode game, IEnumerable<Season> regions)
        {
            if (game.GameNumber == 0 && game.RegionNumber != 1)
            {
                return false;
            }

            var region = regions.SingleOrDefault(c => c.SeasonNumber == game.RegionNumber);
            return region == null || region.Monitored;
        }

        private void UnmonitorReaddedGames(Series platform, List<Episode> games, bool hasExisting)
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
                    _logger.Warn("Platform {0} ({1}) had {2} old games appear, please check monitored status.", platform.TvdbId, platform.Title, oldGames.Count);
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

                    _logger.Warn("Platform {0} ({1}) had {2} old games appear, unmonitored released games to prevent unexpected downloads.", platform.TvdbId, platform.Title, oldGames.Count);
                }
            }
        }

        private IEnumerable<Episode> FilterGamesForCollectionStrategy(Series platform, IEnumerable<Episode> games, List<Episode> existingGames)
        {
            if (platform.CollectionStrategy == CollectionStrategy.Preservationist)
            {
                return games;
            }

            var preferInitial = platform.RevisionPreference == RevisionPreference.InitialRelease;
            var encryptionPref = platform.EncryptionPreference;

            var groups = games.GroupBy(e => $"{e.RegionNumber}:{GameCatalogProxy.ExtractBaseTitle(e.Title, e.FinaleType).ToLowerInvariant()}");
            var filtered = new List<Episode>();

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

                void AddPreferredVersionGames(List<Episode> candidates)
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

                void ProcessPool(List<Episode> pool)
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

        private IEnumerable<Episode> OrderGames(List<Episode> games)
        {
            return games.OrderBy(e => e.RegionNumber).ThenBy(e => e.GameNumber);
        }
    }
}
