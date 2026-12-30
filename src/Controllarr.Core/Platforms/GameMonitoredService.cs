using System;
using System.Collections.Generic;
using System.Linq;
using Controllarr.Core.Configuration;
using Controllarr.Core.Games;
using Controllarr.Core.MetadataSource.Game;
using NLog;

namespace Controllarr.Core.Platforms
{
    public interface IGameMonitoredService
    {
        void SetGameMonitoredStatus(Platform platform, MonitoringOptions monitoringOptions);
    }

    public class GameMonitoredService : IGameMonitoredService
    {
        private readonly IPlatformService _platformService;
        private readonly IGameService _gameService;
        private readonly IGameCatalogService _gameCatalogService;
        private readonly IConfigService _configService;
        private readonly Logger _logger;

        public GameMonitoredService(
            IPlatformService platformService,
            IGameService gameService,
            IGameCatalogService gameCatalogService,
            Logger logger,
            IConfigService configService = null)
        {
            _platformService = platformService;
            _gameService = gameService;
            _gameCatalogService = gameCatalogService;
            _configService = configService;
            _logger = logger;
        }

        public void SetGameMonitoredStatus(Platform platform, MonitoringOptions monitoringOptions)
        {
            var hiddenRegions = HiddenRegionsHelper.ParseHiddenRegions(_configService?.HiddenRegions);
            if (hiddenRegions.Count > 0 && platform.Seasons != null)
            {
                foreach (var hiddenSeason in platform.Seasons.Where(s => hiddenRegions.Contains(s.RegionNumber)))
                {
                    hiddenSeason.Monitored = false;
                }
            }

            // Update the platform without changing the games
            if (monitoringOptions == null)
            {
                _platformService.UpdateSeries(platform, false);
                return;
            }

            if (_gameCatalogService != null && _gameCatalogService.HasPendingGameSelections(platform.CatalogId))
            {
                var selectedGameIds = _gameCatalogService.GetSelectedGameIdsForPlatform(platform.CatalogId);
                var games = _gameService.GetEpisodeBySeries(platform.Id) ?? new List<Game>();
                var activeRegions = new HashSet<int>();

                foreach (var game in games)
                {
                    game.Monitored = !hiddenRegions.Contains(game.RegionNumber) && selectedGameIds.Contains(game.CatalogId);
                    if (game.Monitored)
                    {
                        activeRegions.Add(game.RegionNumber);
                    }
                }

                if (games.Any())
                {
                    _gameService.UpdateEpisodes(games);
                }

                foreach (var region in platform.Seasons)
                {
                    if (!hiddenRegions.Contains(region.RegionNumber) && activeRegions.Contains(region.RegionNumber))
                    {
                        region.Monitored = true;
                    }
                }

                _gameCatalogService.ClearPendingPlatformSelections(platform.CatalogId);
                _platformService.UpdateSeries(platform, false);
                return;
            }

            // Skip game-level monitoring and use region information when platform was added
            if (monitoringOptions.Monitor == MonitorTypes.Skip || monitoringOptions.Monitor == MonitorTypes.Unknown)
            {
                return;
            }

            var initialRegionMonitored = platform.Seasons.ToDictionary(s => s.RegionNumber, s => s.Monitored);

            var defaultRegionNumber = monitoringOptions.Monitor == MonitorTypes.DefaultRegion
                ? ResolveDefaultRegionSeason(_configService?.ConsoleRegion)
                : platform.Seasons.Select(s => s.RegionNumber).Where(s => s > 0).MinOrDefault();
            var lastRegionNumber = platform.Seasons.Select(s => s.RegionNumber).MaxOrDefault();

            _logger.Debug("[{0}] Setting game monitored status to {1}", platform.Title, monitoringOptions.Monitor);

            if (monitoringOptions.Monitor == MonitorTypes.None)
            {
                platform.Monitored = false;
            }
            else if (monitoringOptions.Monitor != MonitorTypes.Unknown &&
                     monitoringOptions.Monitor != MonitorTypes.Skip)
            {
                platform.Monitored = true;
            }

            var monitoredRegions = _gameService.SetEpisodeMonitoredBySeries(platform.Id, monitoringOptions.Monitor, defaultRegionNumber, lastRegionNumber);

            foreach (var region in platform.Seasons)
            {
                var regionNumber = region.RegionNumber;

                if (hiddenRegions.Contains(regionNumber))
                {
                    region.Monitored = false;
                    continue;
                }

                if (monitoringOptions.Monitor == MonitorTypes.None)
                {
                    region.Monitored = false;
                    continue;
                }

                if (monitoringOptions.Monitor == MonitorTypes.All)
                {
                    region.Monitored = true;
                    continue;
                }

                if (monitoringOptions.Monitor == MonitorTypes.DefaultRegion)
                {
                    region.Monitored = regionNumber == defaultRegionNumber;
                    continue;
                }

                if (monitoringOptions.Monitor == MonitorTypes.AllRetail)
                {
                    region.Monitored = regionNumber is GameCatalogProxy.RegionUsa
                        or GameCatalogProxy.RegionEurope
                        or GameCatalogProxy.RegionJapan
                        or GameCatalogProxy.RegionOtherRegions;
                    continue;
                }

                if (monitoringOptions.Monitor == MonitorTypes.NonRetail)
                {
                    region.Monitored = regionNumber is GameCatalogProxy.RegionUnlicensed
                        or GameCatalogProxy.RegionAftermarketAndHomebrew
                        or GameCatalogProxy.RegionRomHacks
                        or GameCatalogProxy.RegionUtilities
                        or GameCatalogProxy.RegionBooksMagazinesAndSamplers
                        or GameCatalogProxy.RegionTranslations;
                    continue;
                }

                if (monitoringOptions.Monitor == MonitorTypes.Missing)
                {
                    region.Monitored = monitoredRegions.Contains(regionNumber);
                    continue;
                }

                if (regionNumber == GameCatalogProxy.RegionUnlicensed ||
                    regionNumber == GameCatalogProxy.RegionAftermarketAndHomebrew ||
                    regionNumber == GameCatalogProxy.RegionRomHacks ||
                    regionNumber == GameCatalogProxy.RegionUtilities ||
                    regionNumber == GameCatalogProxy.RegionBooksMagazinesAndSamplers ||
                    regionNumber == GameCatalogProxy.RegionTranslations)
                {
                    region.Monitored = initialRegionMonitored.TryGetValue(regionNumber, out var wasMonitored) && wasMonitored;
                    continue;
                }

                region.Monitored = monitoredRegions.Contains(regionNumber);
            }

            var allGames = _gameService.GetEpisodeBySeries(platform.Id) ?? new List<Game>();
            if (allGames.Any())
            {
                var originalMonitored = new bool[allGames.Count];
                for (var i = 0; i < allGames.Count; i++)
                {
                    originalMonitored[i] = allGames[i].Monitored;
                }

                var monitoredRegionSet = platform.Seasons != null
                    ? platform.Seasons.Where(s => s.Monitored).Select(s => s.RegionNumber).ToHashSet()
                    : new HashSet<int>();

                if (monitoringOptions.Monitor == MonitorTypes.Missing)
                {
                    foreach (var item in allGames)
                    {
                        item.Monitored = item.RegionNumber >= 0 &&
                                         item.RegionNumber != GameCatalogProxy.RegionBios &&
                                         !hiddenRegions.Contains(item.RegionNumber) &&
                                         item.RomFileId == 0;
                    }
                }
                else if (platform.CollectionStrategy == CollectionStrategy.Preservationist)
                {
                    foreach (var item in allGames)
                    {
                        item.Monitored = monitoredRegionSet.Contains(item.RegionNumber);
                    }
                }
                else
                {
                    foreach (var game in allGames)
                    {
                        if (!monitoredRegionSet.Contains(game.RegionNumber))
                        {
                            game.Monitored = false;
                        }
                    }

                    var preferInitial = platform.RevisionPreference == RevisionPreference.InitialRelease;
                    var encryptionPref = platform.EncryptionPreference;

                    var groups = platform.CollectionStrategy == CollectionStrategy.OneGameOneRom
                        ? allGames
                            .Where(e => monitoredRegionSet.Contains(e.RegionNumber))
                            .GroupBy(e => ExtractBaseTitle(e.Title, e.FinaleType).ToLowerInvariant())
                        : allGames
                            .Where(e => monitoredRegionSet.Contains(e.RegionNumber))
                            .GroupBy(e => $"{e.RegionNumber}:{ExtractBaseTitle(e.Title, e.FinaleType).ToLowerInvariant()}");

                    foreach (var group in groups)
                    {
                        var groupList = group.ToList();

                        // Prototypes and Betas never count as "the first version" or "the latest version" for 1G1R
                        var retailList = groupList
                            .Where(e => !GameCatalogProxy.IsPreReleaseVersion(e.FinaleType, e.Title))
                            .ToList();

                        var candidateList = retailList.Count > 0 ? retailList : groupList;

                        var preferredGames = new HashSet<Game>();

                        void AddPreferredVersionGames(List<Game> candidates)
                        {
                            if (candidates.Count == 0)
                            {
                                return;
                            }

                            var regionCandidates = candidates;
                            if (platform.CollectionStrategy == CollectionStrategy.OneGameOneRom)
                            {
                                var bestRegion = candidates
                                    .Select(c => c.RegionNumber)
                                    .OrderBy(GameCatalogProxy.GetRegionPriority)
                                    .FirstOrDefault();
                                regionCandidates = candidates.Where(c => c.RegionNumber == bestRegion).ToList();
                            }

                            var versionGroups = regionCandidates
                                .GroupBy(e => GameCatalogProxy.ExtractVersionOnly(e.FinaleType, e.Title))
                                .OrderBy(vg => GameCatalogProxy.GetRevisionSortOrder(vg.Key))
                                .ToList();

                            if (versionGroups.Count == 0)
                            {
                                return;
                            }

                            var chosenVersionGroup = preferInitial ? versionGroups.First() : versionGroups.Last();
                            foreach (var game in chosenVersionGroup)
                            {
                                preferredGames.Add(game);
                            }
                        }

                        void ProcessCandidatePool(List<Game> pool)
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

                            if (encryptionPref == EncryptionPreference.NotEncrypted ||
                                encryptionPref == EncryptionPreference.Both)
                            {
                                if (unencryptedRetail.Count > 0)
                                {
                                    AddPreferredVersionGames(unencryptedRetail);
                                }
                                else if (encryptionPref == EncryptionPreference.NotEncrypted && encryptedRetail.Count > 0)
                                {
                                    AddPreferredVersionGames(encryptedRetail);
                                }
                            }

                            if (encryptionPref == EncryptionPreference.Encrypted ||
                                encryptionPref == EncryptionPreference.Both)
                            {
                                if (encryptedRetail.Count > 0)
                                {
                                    AddPreferredVersionGames(encryptedRetail);
                                }
                                else if (encryptionPref == EncryptionPreference.Encrypted && unencryptedRetail.Count > 0)
                                {
                                    AddPreferredVersionGames(unencryptedRetail);
                                }
                            }
                        }

                        var baseGamePool = candidateList.Where(e => !GameCatalogProxy.IsUpdateVersion(e.FinaleType, e.Title)).ToList();
                        var patchUpdatePool = candidateList.Where(e => GameCatalogProxy.IsPatchUpdateVersion(e.FinaleType, e.Title)).ToList();
                        var dlcPool = candidateList.Where(e => GameCatalogProxy.IsUpdateVersion(e.FinaleType, e.Title) && !GameCatalogProxy.IsPatchUpdateVersion(e.FinaleType, e.Title)).ToList();

                        if (baseGamePool.Count > 0)
                        {
                            ProcessCandidatePool(baseGamePool);
                        }
                        else if (patchUpdatePool.Count == 0 && dlcPool.Count == 0)
                        {
                            ProcessCandidatePool(candidateList);
                        }

                        if (patchUpdatePool.Count > 0)
                        {
                            ProcessCandidatePool(patchUpdatePool);
                        }

                        if (dlcPool.Count > 0)
                        {
                            ProcessCandidatePool(dlcPool);
                        }

                        foreach (var item in groupList)
                        {
                            item.Monitored = preferredGames.Contains(item);
                        }
                    }
                }

                var changedGames = new List<Game>();
                for (var i = 0; i < allGames.Count; i++)
                {
                    if (allGames[i].Monitored != originalMonitored[i])
                    {
                        changedGames.Add(allGames[i]);
                    }
                }

                if (changedGames.Count > 0)
                {
                    _gameService.UpdateEpisodes(changedGames);
                }
            }

            _platformService.UpdateSeries(platform, false);
        }

        private static string ExtractBaseTitle(string title, string finaleType = null)
        {
            if (string.IsNullOrWhiteSpace(title))
            {
                return string.Empty;
            }

            var clean = title;
            if (!string.IsNullOrWhiteSpace(finaleType) &&
                !string.Equals(finaleType, "Retail (v1.0)", StringComparison.OrdinalIgnoreCase) &&
                clean.EndsWith($"({finaleType})", StringComparison.OrdinalIgnoreCase))
            {
                clean = clean.Substring(0, clean.Length - finaleType.Length - 2).Trim();
            }

            var parenIdx = clean.IndexOf(" (", StringComparison.Ordinal);
            var bracketIdx = clean.IndexOf(" [", StringComparison.Ordinal);
            var cutIdx = -1;
            if (parenIdx > 0 && bracketIdx > 0)
            {
                cutIdx = Math.Min(parenIdx, bracketIdx);
            }
            else if (parenIdx > 0)
            {
                cutIdx = parenIdx;
            }
            else if (bracketIdx > 0)
            {
                cutIdx = bracketIdx;
            }

            if (cutIdx > 0)
            {
                clean = clean.Substring(0, cutIdx).Trim();
            }

            clean = GameCatalogProxy.DiscTagRegex.Replace(clean, string.Empty).Trim(' ', '-', ':');
            return clean;
        }

        private static int ResolveDefaultRegionSeason(string consoleRegion)
        {
            if (string.IsNullOrWhiteSpace(consoleRegion))
            {
                return GameCatalogProxy.RegionUsa;
            }

            return consoleRegion.Trim().ToUpperInvariant() switch
            {
                "EU" or "EUR" or "EUROPE" or "PAL" => GameCatalogProxy.RegionEurope,
                "JP" or "JPN" or "JAPAN" or "NTSC-J" => GameCatalogProxy.RegionJapan,
                "OTHER" or "OTHER REGIONS" => GameCatalogProxy.RegionOtherRegions,
                _ => GameCatalogProxy.RegionUsa
            };
        }
    }
}
