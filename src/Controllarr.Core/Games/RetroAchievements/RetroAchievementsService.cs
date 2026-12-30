using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using Controllarr.Common.EnvironmentInfo;
using Controllarr.Common.Extensions;
using Controllarr.Common.Http;
using Controllarr.Core.Dat;
using NLog;

namespace Controllarr.Core.Games.RetroAchievements
{
    public class RetroAchievementBadge
    {
        public int Id { get; set; }
        public string Title { get; set; }
        public string Description { get; set; }
        public int Points { get; set; }
        public string BadgeName { get; set; }
        public bool Unlocked { get; set; }
        public bool HardcoreUnlocked { get; set; }
    }

    public class RetroAchievementsGameProgress
    {
        public int GameId { get; set; }
        public string Username { get; set; }
        public string GameTitle { get; set; }
        public string ConsoleName { get; set; }
        public string RomMd5Hash { get; set; }
        public List<string> RomMd5Hashes { get; set; } = new List<string>();
        public int TotalAchievements { get; set; }
        public int UnlockedAchievements { get; set; }
        public int HardcoreUnlockedAchievements { get; set; }
        public decimal MasteryPercentage { get; set; }
        public bool IsMastered { get; set; }
        public List<RetroAchievementBadge> Badges { get; set; } = new List<RetroAchievementBadge>();
    }

    public class RetroAchievementsSavedCredentials
    {
        public string Username { get; set; }
        public string WebApiKey { get; set; }
    }

    public interface IRetroAchievementsService
    {
        bool ValidateCredentials(string username, string webApiKey);
        RetroAchievementsSavedCredentials GetSavedCredentials();
        RetroAchievementsGameProgress CalculateMasteryProgress(
            string username,
            string gameTitle,
            string romMd5Hash,
            IReadOnlyCollection<RetroAchievementBadge> badges,
            string consoleName = null);
        List<RetroAchievementsGameProgress> GetUserLibraryProgress(string username = null, string webApiKey = null, string console = null);
        int SyncPlatformVerifiedHashesToDatCache(string platformSlug, string platformName = null, IDatCacheService datCacheService = null);
    }

    public class RetroAchievementsService : IRetroAchievementsService
    {
        private static readonly Regex ApiKeyRegex = new Regex("^[A-Za-z0-9]{16,64}$", RegexOptions.Compiled);
        private static readonly Regex RegionTagRegex = new Regex(@"\s*\([^)]*\)|\s*\[[^\]]*\]", RegexOptions.Compiled);
        private static readonly Regex NonAlphanumericRegex = new Regex(@"[^a-z0-9]+", RegexOptions.Compiled);

        private static readonly ConcurrentDictionary<string, (DateTime FetchedAtUtc, List<RetroAchievementsGameProgress> Items)> LibraryCache =
            new ConcurrentDictionary<string, (DateTime, List<RetroAchievementsGameProgress>)>(StringComparer.OrdinalIgnoreCase);

        private static readonly ConcurrentDictionary<int, (DateTime FetchedAtUtc, List<RetroAchievementsGameProgress> Items)> ConsoleGamesCache =
            new ConcurrentDictionary<int, (DateTime, List<RetroAchievementsGameProgress>)>();

        private readonly IHttpClient _httpClient;
        private readonly IAppFolderInfo _appFolderInfo;
        private readonly IDatCacheService _datCacheService;
        private readonly Logger _logger;

        public RetroAchievementsService(
            IHttpClient httpClient = null,
            IAppFolderInfo appFolderInfo = null,
            Logger logger = null,
            IDatCacheService datCacheService = null)
        {
            _httpClient = httpClient;
            _appFolderInfo = appFolderInfo;
            _datCacheService = datCacheService;
            _logger = logger;
        }

        public bool ValidateCredentials(string username, string webApiKey)
        {
            if (username.IsNullOrWhiteSpace() || webApiKey.IsNullOrWhiteSpace())
            {
                return false;
            }

            var trimmedUser = username.Trim();
            var trimmedKey = webApiKey.Trim();

            var isFormatValid = trimmedUser.Length >= 2 && trimmedUser.Length <= 32 && ApiKeyRegex.IsMatch(trimmedKey);
            if (!isFormatValid)
            {
                return false;
            }

            SaveCredentials(trimmedUser, trimmedKey);
            LibraryCache.TryRemove(trimmedUser, out _);

            return true;
        }

        public List<RetroAchievementsGameProgress> GetUserLibraryProgress(string username = null, string webApiKey = null, string console = null)
        {
            var resolvedCredentials = ResolveCredentials(username, webApiKey);
            if (resolvedCredentials == null)
            {
                return new List<RetroAchievementsGameProgress>();
            }

            var user = resolvedCredentials.Username;
            var key = resolvedCredentials.WebApiKey;

            List<RetroAchievementsGameProgress> userCompletion;
            if (LibraryCache.TryGetValue(user, out var cached) &&
                (DateTime.UtcNow - cached.FetchedAtUtc) < TimeSpan.FromMinutes(5))
            {
                userCompletion = cached.Items;
            }
            else
            {
                userCompletion = FetchCompletionProgressFromApi(user, key);
                LibraryCache[user] = (DateTime.UtcNow, userCompletion);
            }

            if (string.IsNullOrWhiteSpace(console))
            {
                return userCompletion;
            }

            var consoleId = ResolveConsoleId(console);
            if (consoleId <= 0)
            {
                return userCompletion;
            }

            var consoleGames = FetchConsoleGameList(key, consoleId, console);
            if (consoleGames.Count == 0)
            {
                return userCompletion;
            }

            var userProgressByGameId = new Dictionary<int, RetroAchievementsGameProgress>();
            var userProgressByNormTitle = new Dictionary<string, RetroAchievementsGameProgress>(StringComparer.OrdinalIgnoreCase);

            foreach (var prog in userCompletion)
            {
                if (prog.GameId > 0 && !userProgressByGameId.ContainsKey(prog.GameId))
                {
                    userProgressByGameId[prog.GameId] = prog;
                }

                var norm = NormalizeGameTitle(prog.GameTitle);
                if (!string.IsNullOrEmpty(norm) && !userProgressByNormTitle.ContainsKey(norm))
                {
                    userProgressByNormTitle[norm] = prog;
                }
            }

            var combined = new List<RetroAchievementsGameProgress>(consoleGames.Count);
            var seenIds = new HashSet<int>();

            foreach (var game in consoleGames)
            {
                if (!seenIds.Add(game.GameId))
                {
                    continue;
                }

                if (userProgressByGameId.TryGetValue(game.GameId, out var userProg) ||
                    userProgressByNormTitle.TryGetValue(NormalizeGameTitle(game.GameTitle), out userProg))
                {
                    combined.Add(new RetroAchievementsGameProgress
                    {
                        GameId = game.GameId,
                        Username = user,
                        GameTitle = game.GameTitle,
                        ConsoleName = game.ConsoleName,
                        TotalAchievements = userProg.TotalAchievements > 0 ? userProg.TotalAchievements : game.TotalAchievements,
                        UnlockedAchievements = userProg.UnlockedAchievements,
                        HardcoreUnlockedAchievements = userProg.HardcoreUnlockedAchievements,
                        MasteryPercentage = userProg.MasteryPercentage,
                        IsMastered = userProg.IsMastered,
                        RomMd5Hash = !string.IsNullOrWhiteSpace(userProg.RomMd5Hash) ? userProg.RomMd5Hash : game.RomMd5Hash,
                        Badges = userProg.Badges
                    });
                }
                else
                {
                    combined.Add(new RetroAchievementsGameProgress
                    {
                        GameId = game.GameId,
                        Username = user,
                        GameTitle = game.GameTitle,
                        ConsoleName = game.ConsoleName,
                        TotalAchievements = game.TotalAchievements,
                        UnlockedAchievements = 0,
                        HardcoreUnlockedAchievements = 0,
                        MasteryPercentage = 0m,
                        IsMastered = false,
                        RomMd5Hash = game.RomMd5Hash
                    });
                }
            }

            foreach (var prog in userCompletion)
            {
                if (prog.GameId > 0 && seenIds.Add(prog.GameId) && MatchesConsole(prog.ConsoleName, console))
                {
                    combined.Add(prog);
                }
            }

            return combined;
        }

        public RetroAchievementsGameProgress CalculateMasteryProgress(
            string username,
            string gameTitle,
            string romMd5Hash,
            IReadOnlyCollection<RetroAchievementBadge> badges,
            string consoleName = null)
        {
            var badgeList = badges != null ? new List<RetroAchievementBadge>(badges) : new List<RetroAchievementBadge>();

            if (badgeList.Count == 0 && _httpClient != null && gameTitle.IsNotNullOrWhiteSpace())
            {
                var remoteProgress = TryFetchRemoteGameProgress(username, gameTitle, romMd5Hash, consoleName);
                if (remoteProgress != null)
                {
                    return remoteProgress;
                }
            }

            var total = badgeList.Count;
            var unlocked = 0;
            var hardcore = 0;

            foreach (var badge in badgeList)
            {
                if (badge == null)
                {
                    continue;
                }

                if (badge.Unlocked || badge.HardcoreUnlocked)
                {
                    unlocked++;
                }

                if (badge.HardcoreUnlocked)
                {
                    hardcore++;
                }
            }

            var percentage = total > 0
                ? Math.Round((decimal)unlocked / total * 100m, 2, MidpointRounding.AwayFromZero)
                : 0m;

            return new RetroAchievementsGameProgress
            {
                Username = username?.Trim() ?? string.Empty,
                GameTitle = gameTitle?.Trim() ?? string.Empty,
                RomMd5Hash = romMd5Hash?.Trim().ToLowerInvariant() ?? string.Empty,
                TotalAchievements = total,
                UnlockedAchievements = unlocked,
                HardcoreUnlockedAchievements = hardcore,
                MasteryPercentage = percentage,
                IsMastered = total > 0 && hardcore == total,
                Badges = badgeList
            };
        }

        public static string NormalizeGameTitle(string title)
        {
            if (title.IsNullOrWhiteSpace())
            {
                return string.Empty;
            }

            var withoutRegions = RegionTagRegex.Replace(title, " ").Trim();
            withoutRegions = Regex.Replace(withoutRegions, @"^(?:the|a|an)\s+", string.Empty, RegexOptions.IgnoreCase);
            withoutRegions = Regex.Replace(withoutRegions, @",\s*(?:the|a|an)$", string.Empty, RegexOptions.IgnoreCase);
            withoutRegions = withoutRegions.ToLowerInvariant();
            return NonAlphanumericRegex.Replace(withoutRegions, string.Empty);
        }

        public static int ResolveConsoleId(string console)
        {
            var key = ResolveConsoleKey(console);
            return key switch
            {
                "genesis" => 1,
                "n64" => 2,
                "snes" => 3,
                "gb" => 4,
                "gba" => 5,
                "gbc" => 6,
                "nes" => 7,
                "tg16" => 8,
                "segacd" => 9,
                "32x" => 10,
                "sms" => 11,
                "ps1" => 12,
                "lynx" => 13,
                "ngpc" => 14,
                "gg" => 15,
                "jaguar" => 17,
                "gamecube" => 16,
                "nds" => 18,
                "ps2" => 21,
                "odyssey2" => 23,
                "pokemonmini" => 24,
                "atari2600" => 25,
                "atari5200" => 50,
                "neogeo" => 27,
                "vb" => 28,
                "sg1000" => 33,
                "wonderswan" => 38,
                "ws" => 38,
                "ngp" => 14,
                "supergrafx" => 8,
                "videopacplus" => 23,
                "saturn" => 39,
                "dreamcast" => 40,
                "psp" => 41,
                "3do" => 43,
                "colecovision" => 44,
                "intellivision" => 45,
                "vectrex" => 46,
                "tgcd" => 47,
                "atari7800" => 49,
                "jaguarcd" => 51,
                "neogeocd" => 56,
                "channelf" => 57,
                "supervision" => 63,
                "arduboy" => 71,
                "wasm4" => 72,
                "arcadia2001" => 73,
                "vc4000" => 74,
                "dsiware" => 78,
                "uzebox" => 80,
                _ => 0
            };
        }

        public List<RetroAchievementsGameProgress> FetchConsoleGameList(string webApiKey, int consoleId, string consoleName = null)
        {
            if (consoleId <= 0)
            {
                return new List<RetroAchievementsGameProgress>();
            }

            if (ConsoleGamesCache.TryGetValue(consoleId, out var cached) &&
                (DateTime.UtcNow - cached.FetchedAtUtc) < TimeSpan.FromHours(24))
            {
                return cached.Items;
            }

            var cacheDir = _appFolderInfo != null && _appFolderInfo.AppDataFolder.IsNotNullOrWhiteSpace()
                ? Path.Combine(_appFolderInfo.AppDataFolder, "ra_cache")
                : null;
            var cacheFile = cacheDir != null ? Path.Combine(cacheDir, $"console_{consoleId}.json") : null;

            if (cacheFile != null && File.Exists(cacheFile))
            {
                try
                {
                    var writeTime = File.GetLastWriteTimeUtc(cacheFile);
                    if ((DateTime.UtcNow - writeTime) < TimeSpan.FromHours(24))
                    {
                        var json = File.ReadAllText(cacheFile);
                        var loaded = JsonSerializer.Deserialize<List<RetroAchievementsGameProgress>>(json);
                        if (loaded != null && loaded.Count > 0)
                        {
                            ConsoleGamesCache[consoleId] = (writeTime, loaded);
                            return loaded;
                        }
                    }
                }
                catch (Exception ex)
                {
                    _logger?.Debug(ex, "Failed to read cached RetroAchievements console games for console {0}", consoleId);
                }
            }

            if (_httpClient == null || string.IsNullOrWhiteSpace(webApiKey))
            {
                if (cacheFile != null && File.Exists(cacheFile))
                {
                    try
                    {
                        var json = File.ReadAllText(cacheFile);
                        var loaded = JsonSerializer.Deserialize<List<RetroAchievementsGameProgress>>(json);
                        if (loaded != null && loaded.Count > 0)
                        {
                            return loaded;
                        }
                    }
                    catch (Exception ex)
                    {
                        _logger.Debug(ex, "Unable to read cached RetroAchievements game progress from {0}", cacheFile);

                        // Stale cache fallback failed
                    }
                }

                return new List<RetroAchievementsGameProgress>();
            }

            try
            {
                var url = $"https://retroachievements.org/API/API_GetGameList.php?y={Uri.EscapeDataString(webApiKey)}&i={consoleId}&f=1&h=1";
                var request = new HttpRequest(url)
                {
                    RequestTimeout = TimeSpan.FromSeconds(20),
                    SuppressHttpError = true
                };

                var response = _httpClient.Get(request);
                if (response != null && !response.HasHttpError && response.Content.IsNotNullOrWhiteSpace())
                {
                    using var doc = JsonDocument.Parse(response.Content);
                    if (doc.RootElement.ValueKind == JsonValueKind.Array)
                    {
                        var list = new List<RetroAchievementsGameProgress>();
                        foreach (var item in doc.RootElement.EnumerateArray())
                        {
                            var id = item.TryGetProperty("ID", out var idEl) && idEl.TryGetInt32(out var parsedId) ? parsedId : 0;
                            var title = item.TryGetProperty("Title", out var tEl) ? tEl.GetString() : null;
                            var numAch = item.TryGetProperty("NumAchievements", out var naEl) && naEl.TryGetInt32(out var na) ? na : 0;
                            var cName = item.TryGetProperty("ConsoleName", out var cnEl) ? cnEl.GetString() : consoleName;

                            if (id <= 0 || string.IsNullOrWhiteSpace(title) || numAch <= 0)
                            {
                                continue;
                            }

                            var hashes = new List<string>();
                            var seenHashes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                            if (item.TryGetProperty("Hashes", out var hEl) && hEl.ValueKind == JsonValueKind.Array)
                            {
                                foreach (var hVal in hEl.EnumerateArray())
                                {
                                    var str = hVal.GetString();
                                    if (!string.IsNullOrWhiteSpace(str))
                                    {
                                        var normalized = str.Trim().ToLowerInvariant();
                                        if (seenHashes.Add(normalized))
                                        {
                                            hashes.Add(normalized);
                                        }
                                    }
                                }
                            }

                            list.Add(new RetroAchievementsGameProgress
                            {
                                GameId = id,
                                GameTitle = title.Trim(),
                                ConsoleName = cName ?? consoleName ?? string.Empty,
                                TotalAchievements = numAch,
                                UnlockedAchievements = 0,
                                HardcoreUnlockedAchievements = 0,
                                MasteryPercentage = 0m,
                                IsMastered = false,
                                RomMd5Hash = hashes.FirstOrDefault() ?? string.Empty,
                                RomMd5Hashes = hashes
                            });
                        }

                        if (list.Count > 0)
                        {
                            ConsoleGamesCache[consoleId] = (DateTime.UtcNow, list);
                            if (cacheDir != null && cacheFile != null)
                            {
                                try
                                {
                                    Directory.CreateDirectory(cacheDir);
                                    File.WriteAllText(cacheFile, JsonSerializer.Serialize(list));
                                }
                                catch (Exception ex)
                                {
                                    _logger?.Debug(ex, "Failed to persist RetroAchievements console game cache for console {0}", consoleId);
                                }
                            }

                            return list;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                _logger?.Debug(ex, "Failed to fetch RetroAchievements console game list for console {0}", consoleId);
            }

            if (cacheFile != null && File.Exists(cacheFile))
            {
                try
                {
                    var json = File.ReadAllText(cacheFile);
                    var loaded = JsonSerializer.Deserialize<List<RetroAchievementsGameProgress>>(json);
                    if (loaded != null && loaded.Count > 0)
                    {
                        return loaded;
                    }
                }
                catch (Exception ex)
                {
                    _logger.Debug(ex, "Unable to read fallback RetroAchievements console list from {0}", cacheFile);

                    // Stale fallback
                }
            }

            return new List<RetroAchievementsGameProgress>();
        }

        public static string ResolveConsoleKey(string console)
        {
            if (string.IsNullOrWhiteSpace(console))
            {
                return string.Empty;
            }

            var c = console.Trim().ToLowerInvariant();
            if (c.Contains("super nintendo") || c.Contains("super famicom") || c == "sfc" || c.Contains("snes"))
            {
                return "snes";
            }

            if (c.Contains("genesis") || c.Contains("mega drive") || c == "md")
            {
                return "genesis";
            }

            if (c.Contains("nintendo entertainment system") || c.Contains("famicom") || c == "fc" || c == "nes" || c.StartsWith("nes ") || c.EndsWith(" nes") || c.Contains(" nes ") || c.Contains("-nes") || c.Contains("nes-") || c.Contains("nes/"))
            {
                return "nes";
            }

            if (c.Contains("nintendo 64") || c.Contains("n64"))
            {
                return "n64";
            }

            if (c.Contains("game boy advance") || c.Contains("gba"))
            {
                return "gba";
            }

            if (c.Contains("game boy color") || c.Contains("gbc"))
            {
                return "gbc";
            }

            if (c.Contains("game boy") || c == "gb")
            {
                return "gb";
            }

            if (c.Contains("nintendo ds") || c.Contains("nds"))
            {
                return "nds";
            }

            if (c.Contains("playstation 2") || c.Contains("ps2"))
            {
                return "ps2";
            }

            if (c.Contains("playstation portable") || c.Contains("psp"))
            {
                return "psp";
            }

            if (c.Contains("playstation") || c.Contains("ps1") || c.Contains("psx"))
            {
                return "ps1";
            }

            if (c.Contains("sega cd") || c.Contains("mega cd") || c.Contains("segacd"))
            {
                return "segacd";
            }

            if (c.Contains("saturn"))
            {
                return "saturn";
            }

            if (c.Contains("dreamcast"))
            {
                return "dreamcast";
            }

            if (c.Contains("sg-1000") || c.Contains("sg1000"))
            {
                return "sg1000";
            }

            if (c.Contains("master system") || c == "sms")
            {
                return "sms";
            }

            if (c.Contains("genesis") || c.Contains("mega drive") || c == "md")
            {
                return "genesis";
            }

            if (c.Contains("turbografx-cd") || c.Contains("turbografx cd") || c.Contains("pc engine cd") || c == "tgcd")
            {
                return "tgcd";
            }

            if (c.Contains("pc engine") || c.Contains("turbografx") || c.Contains("supergrafx") || c == "tg16" || c == "pce")
            {
                return "tg16";
            }

            if (c.Contains("neo geo pocket") || c.Contains("neogeo pocket") || c == "ngpc" || c == "ngp")
            {
                return "ngpc";
            }

            if (c.Contains("neo geo cd") || c.Contains("neogeocd") || c == "ngcd")
            {
                return "neogeocd";
            }

            if (c.Contains("neo geo") || c.Contains("neogeo"))
            {
                return "neogeo";
            }

            if (c.Contains("wonderswan") || c == "wsc" || c == "ws")
            {
                return "wonderswan";
            }

            if (c.Contains("videopac") || c.Contains("odyssey"))
            {
                return "odyssey2";
            }

            if (c.Contains("supervision"))
            {
                return "supervision";
            }

            if (c.Contains("arduboy"))
            {
                return "arduboy";
            }

            if (c.Contains("arcadia 2001") || c.Contains("arcadia2001"))
            {
                return "arcadia2001";
            }

            if (c.Contains("vc 4000") || c.Contains("vc-4000") || c.Contains("vc4000"))
            {
                return "vc4000";
            }

            if (c.Contains("2600"))
            {
                return "atari2600";
            }

            if (c.Contains("7800"))
            {
                return "atari7800";
            }

            if (c.Contains("5200"))
            {
                return "atari5200";
            }

            if (c.Contains("channel f") || c.Contains("channelf"))
            {
                return "channelf";
            }

            if (c.Contains("wasm-4") || c.Contains("wasm4"))
            {
                return "wasm4";
            }

            if (c.Contains("uzebox"))
            {
                return "uzebox";
            }

            return NonAlphanumericRegex.Replace(c, string.Empty);
        }

        public int SyncPlatformVerifiedHashesToDatCache(string platformSlug, string platformName = null, IDatCacheService datCacheService = null)
        {
            var cache = datCacheService ?? _datCacheService;
            if (cache == null || string.IsNullOrWhiteSpace(platformSlug))
            {
                return 0;
            }

            var creds = ResolveCredentials(null, null);
            if (creds == null)
            {
                return 0;
            }

            var consoleId = ResolveConsoleId(platformSlug);
            if (consoleId <= 0)
            {
                return 0;
            }

            var systemLabel = !string.IsNullOrWhiteSpace(platformName) ? platformName : platformSlug;
            var catalogName = $"{systemLabel} (RetroAchievements)";

            var existingDat = cache.GetAllDatFiles()?.FirstOrDefault(d =>
                string.Equals(d.Name, catalogName, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(d.Category, "RetroAchievements", StringComparison.OrdinalIgnoreCase));

            if (existingDat != null && (DateTime.UtcNow - existingDat.CreatedAt) < TimeSpan.FromHours(24))
            {
                return 0;
            }

            var games = FetchConsoleGameList(creds.WebApiKey, consoleId, platformName ?? platformSlug);
            if (games == null || games.Count == 0)
            {
                return 0;
            }

            var datEntries = new List<DatEntry>();
            var seenMd5 = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var game in games)
            {
                if (game == null || string.IsNullOrWhiteSpace(game.GameTitle) || IsAddonTitleForParentPlatform(platformSlug, game.GameTitle))
                {
                    continue;
                }

                var candidateHashes = (game.RomMd5Hashes != null && game.RomMd5Hashes.Count > 0)
                    ? game.RomMd5Hashes
                    : (!string.IsNullOrWhiteSpace(game.RomMd5Hash) ? new List<string> { game.RomMd5Hash } : null);

                if (candidateHashes == null)
                {
                    continue;
                }

                foreach (var rawHash in candidateHashes)
                {
                    var md5 = DatEntryHashHelper.NormalizeHash(rawHash);
                    if (string.IsNullOrWhiteSpace(md5) || md5.Length != 32 || !seenMd5.Add(md5))
                    {
                        continue;
                    }

                    datEntries.Add(new DatEntry
                    {
                        GameName = game.GameTitle,
                        RomName = $"{game.GameTitle} (RA Verified)",
                        Md5 = md5,
                        Region = "RetroAchievements"
                    });
                }
            }

            if (datEntries.Count == 0)
            {
                return 0;
            }

            cache.Insert(
                new DatFile
                {
                    Name = catalogName,
                    Description = platformSlug.ToLowerInvariant(),
                    Category = "RetroAchievements",
                    Version = "API_GetGameList",
                    CreatedAt = DateTime.UtcNow
                },
                datEntries);

            return datEntries.Count;
        }

        private static bool IsAddonTitleForParentPlatform(string platformSlug, string gameTitle)
        {
            if (string.IsNullOrWhiteSpace(platformSlug) || string.IsNullOrWhiteSpace(gameTitle))
            {
                return false;
            }

            switch (platformSlug.Trim().ToLowerInvariant())
            {
                case "n64":
                    return gameTitle.Contains("(64DD)", StringComparison.OrdinalIgnoreCase) ||
                           gameTitle.Contains("64DD", StringComparison.OrdinalIgnoreCase);
                case "snes":
                    return gameTitle.Contains("Satellaview", StringComparison.OrdinalIgnoreCase) ||
                           gameTitle.Contains("Sufami Turbo", StringComparison.OrdinalIgnoreCase) ||
                           gameTitle.Contains("(BS)", StringComparison.OrdinalIgnoreCase) ||
                           gameTitle.StartsWith("BS ", StringComparison.OrdinalIgnoreCase);
                case "nes":
                    return gameTitle.Contains("Famicom Disk System", StringComparison.OrdinalIgnoreCase) ||
                           gameTitle.Contains("(FDS)", StringComparison.OrdinalIgnoreCase);
                default:
                    return false;
            }
        }

        public static bool MatchesConsole(string raConsole, string targetConsole)
        {
            if (string.IsNullOrWhiteSpace(raConsole) || string.IsNullOrWhiteSpace(targetConsole))
            {
                return true;
            }

            var raKey = ResolveConsoleKey(raConsole);
            var targetKey = ResolveConsoleKey(targetConsole);

            if (string.IsNullOrWhiteSpace(raKey) || string.IsNullOrWhiteSpace(targetKey))
            {
                return true;
            }

            return string.Equals(raKey, targetKey, StringComparison.OrdinalIgnoreCase);
        }

        private RetroAchievementsGameProgress TryFetchRemoteGameProgress(string username, string gameTitle, string romMd5Hash, string consoleName = null)
        {
            try
            {
                var creds = ResolveCredentials(username, null);
                if (creds == null)
                {
                    return null;
                }

                var library = GetUserLibraryProgress(creds.Username, creds.WebApiKey, consoleName);
                var normalizedTarget = NormalizeGameTitle(gameTitle);
                var candidates = library.Where(g => NormalizeGameTitle(g.GameTitle) == normalizedTarget).ToList();

                if (candidates.Count == 0 && !string.IsNullOrWhiteSpace(romMd5Hash))
                {
                    var cleanHash = romMd5Hash.Trim().ToLowerInvariant();
                    candidates = library.Where(g => string.Equals(g.RomMd5Hash, cleanHash, StringComparison.OrdinalIgnoreCase)).ToList();
                }

                if (candidates.Count == 0)
                {
                    return null;
                }

                var matched = !string.IsNullOrWhiteSpace(consoleName)
                    ? candidates.FirstOrDefault(g => MatchesConsole(g.ConsoleName, consoleName))
                    : candidates.FirstOrDefault();

                if (matched == null)
                {
                    return null;
                }

                if (matched.GameId <= 0)
                {
                    return matched;
                }

                var url = $"https://retroachievements.org/API/API_GetGameInfoAndUserProgress.php?z={Uri.EscapeDataString(creds.Username)}&y={Uri.EscapeDataString(creds.WebApiKey)}&u={Uri.EscapeDataString(creds.Username)}&g={matched.GameId}";
                var request = new HttpRequest(url)
                {
                    RequestTimeout = TimeSpan.FromSeconds(10),
                    SuppressHttpError = true
                };

                var response = _httpClient.Get(request);
                if (response == null || response.HasHttpError || response.Content.IsNullOrWhiteSpace())
                {
                    return matched;
                }

                using var doc = JsonDocument.Parse(response.Content);
                var root = doc.RootElement;
                var badges = new List<RetroAchievementBadge>();

                if (root.TryGetProperty("Achievements", out var achievementsElem) &&
                    achievementsElem.ValueKind == JsonValueKind.Object)
                {
                    foreach (var prop in achievementsElem.EnumerateObject())
                    {
                        var ach = prop.Value;
                        var id = ach.TryGetProperty("ID", out var idEl) && idEl.TryGetInt32(out var parsedId) ? parsedId : 0;
                        var title = ach.TryGetProperty("Title", out var tEl) ? tEl.GetString() ?? string.Empty : string.Empty;
                        var desc = ach.TryGetProperty("Description", out var dEl) ? dEl.GetString() ?? string.Empty : string.Empty;
                        var pts = ach.TryGetProperty("Points", out var pEl) && pEl.TryGetInt32(out var parsedPts) ? parsedPts : 0;
                        var badgeName = ach.TryGetProperty("BadgeName", out var bEl) ? bEl.GetString() ?? string.Empty : string.Empty;
                        var earnedSoft = ach.TryGetProperty("DateEarned", out var deEl) && deEl.ValueKind == JsonValueKind.String && deEl.GetString().IsNotNullOrWhiteSpace();
                        var earnedHard = ach.TryGetProperty("DateEarnedHardcore", out var dhEl) && dhEl.ValueKind == JsonValueKind.String && dhEl.GetString().IsNotNullOrWhiteSpace();

                        badges.Add(new RetroAchievementBadge
                        {
                            Id = id,
                            Title = title,
                            Description = desc,
                            Points = pts,
                            BadgeName = badgeName,
                            Unlocked = earnedSoft || earnedHard,
                            HardcoreUnlocked = earnedHard
                        });
                    }
                }

                var total = matched.TotalAchievements > 0 ? matched.TotalAchievements : badges.Count;
                var unlocked = matched.UnlockedAchievements > 0 ? matched.UnlockedAchievements : badges.Count(b => b.Unlocked || b.HardcoreUnlocked);
                var hardcore = matched.HardcoreUnlockedAchievements > 0 ? matched.HardcoreUnlockedAchievements : badges.Count(b => b.HardcoreUnlocked);
                var pct = total > 0 ? Math.Round((decimal)unlocked / total * 100m, 2, MidpointRounding.AwayFromZero) : 0m;

                return new RetroAchievementsGameProgress
                {
                    GameId = matched.GameId,
                    Username = creds.Username,
                    GameTitle = gameTitle.Trim(),
                    ConsoleName = matched.ConsoleName,
                    RomMd5Hash = romMd5Hash?.Trim().ToLowerInvariant() ?? string.Empty,
                    TotalAchievements = total,
                    UnlockedAchievements = unlocked,
                    HardcoreUnlockedAchievements = hardcore,
                    MasteryPercentage = pct,
                    IsMastered = total > 0 && hardcore >= total,
                    Badges = badges
                };
            }
            catch (Exception ex)
            {
                _logger?.Debug(ex, "Unable to fetch detailed RetroAchievements game progress for {0}", gameTitle);
                return null;
            }
        }

        private List<RetroAchievementsGameProgress> FetchCompletionProgressFromApi(string username, string webApiKey)
        {
            var results = new List<RetroAchievementsGameProgress>();

            try
            {
                var url = $"https://retroachievements.org/API/API_GetUserCompletionProgress.php?z={Uri.EscapeDataString(username)}&y={Uri.EscapeDataString(webApiKey)}&u={Uri.EscapeDataString(username)}&c=500&o=0";
                var request = new HttpRequest(url)
                {
                    RequestTimeout = TimeSpan.FromSeconds(12),
                    SuppressHttpError = true
                };

                var response = _httpClient.Get(request);
                if (response != null && !response.HasHttpError && response.Content.IsNotNullOrWhiteSpace())
                {
                    using var doc = JsonDocument.Parse(response.Content);
                    if (doc.RootElement.ValueKind == JsonValueKind.Object &&
                        doc.RootElement.TryGetProperty("Results", out var resultsElem) &&
                        resultsElem.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var item in resultsElem.EnumerateArray())
                        {
                            var gameId = item.TryGetProperty("GameID", out var gidEl) && gidEl.TryGetInt32(out var gid) ? gid : 0;
                            var title = item.TryGetProperty("Title", out var tEl) ? tEl.GetString() ?? string.Empty : string.Empty;
                            var consoleName = item.TryGetProperty("ConsoleName", out var cEl) ? cEl.GetString() ?? string.Empty : string.Empty;
                            var maxPossible = item.TryGetProperty("MaxPossible", out var mpEl) && mpEl.TryGetInt32(out var mp) ? mp : 0;
                            var numAwarded = item.TryGetProperty("NumAwarded", out var naEl) && naEl.TryGetInt32(out var na) ? na : 0;
                            var numHardcore = item.TryGetProperty("NumAwardedHardcore", out var nhEl) && nhEl.TryGetInt32(out var nh) ? nh : 0;
                            var highestAward = item.TryGetProperty("HighestAwardKind", out var haEl) ? haEl.GetString() ?? string.Empty : string.Empty;

                            if (title.IsNullOrWhiteSpace() || maxPossible <= 0)
                            {
                                continue;
                            }

                            var unlocked = Math.Max(numAwarded, numHardcore);
                            var isMastered = (maxPossible > 0 && numHardcore >= maxPossible) ||
                                             string.Equals(highestAward, "mastered", StringComparison.OrdinalIgnoreCase);
                            var pct = Math.Round((decimal)unlocked / maxPossible * 100m, 2, MidpointRounding.AwayFromZero);

                            results.Add(new RetroAchievementsGameProgress
                            {
                                GameId = gameId,
                                Username = username,
                                GameTitle = title,
                                ConsoleName = consoleName,
                                TotalAchievements = maxPossible,
                                UnlockedAchievements = unlocked,
                                HardcoreUnlockedAchievements = numHardcore,
                                MasteryPercentage = pct,
                                IsMastered = isMastered
                            });
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                _logger?.Debug(ex, "Failed to query RetroAchievements completion progress for {0}", username);
            }

            return results;
        }

        public RetroAchievementsSavedCredentials GetSavedCredentials()
        {
            return LoadCredentials();
        }

        private RetroAchievementsSavedCredentials ResolveCredentials(string username, string webApiKey)
        {
            if (username.IsNotNullOrWhiteSpace() && webApiKey.IsNotNullOrWhiteSpace())
            {
                var u = username.Trim();
                var k = webApiKey.Trim();
                if (u.Length >= 2 && u.Length <= 32 && ApiKeyRegex.IsMatch(k))
                {
                    SaveCredentials(u, k);
                    return new RetroAchievementsSavedCredentials { Username = u, WebApiKey = k };
                }
            }

            var saved = LoadCredentials();
            if (saved != null &&
                saved.Username.IsNotNullOrWhiteSpace() &&
                saved.WebApiKey.IsNotNullOrWhiteSpace())
            {
                return saved;
            }

            return null;
        }

        private void SaveCredentials(string username, string webApiKey)
        {
            if (_appFolderInfo == null || _appFolderInfo.AppDataFolder.IsNullOrWhiteSpace())
            {
                return;
            }

            try
            {
                var path = Path.Combine(_appFolderInfo.AppDataFolder, "retroachievements.json");
                var json = JsonSerializer.Serialize(new RetroAchievementsSavedCredentials
                {
                    Username = username,
                    WebApiKey = webApiKey
                });
                File.WriteAllText(path, json);
            }
            catch (Exception ex)
            {
                _logger?.Debug(ex, "Unable to persist RetroAchievements credentials");
            }
        }

        private RetroAchievementsSavedCredentials LoadCredentials()
        {
            if (_appFolderInfo == null || _appFolderInfo.AppDataFolder.IsNullOrWhiteSpace())
            {
                return null;
            }

            try
            {
                var path = Path.Combine(_appFolderInfo.AppDataFolder, "retroachievements.json");
                if (!File.Exists(path))
                {
                    return null;
                }

                var json = File.ReadAllText(path);
                return JsonSerializer.Deserialize<RetroAchievementsSavedCredentials>(json);
            }
            catch (Exception ex)
            {
                _logger?.Debug(ex, "Unable to read persisted RetroAchievements credentials");
                return null;
            }
        }
    }
}
