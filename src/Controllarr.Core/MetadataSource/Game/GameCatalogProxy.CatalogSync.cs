using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Controllarr.Common.Http;
using Controllarr.Core.Dat;
using Controllarr.Core.Games;
using Controllarr.Core.Parser;

namespace Controllarr.Core.MetadataSource.Game
{
    public partial class GameCatalogProxy
    {
        private List<GameCatalogEntry> SyncOnlineCatalogForPlatform(
            PlatformCatalogEntry platform,
            Games.EncryptionPreference encryptionPreference = Games.EncryptionPreference.NotEncrypted,
            bool forceRefresh = false)
        {
            if (platform == null || string.IsNullOrWhiteSpace(platform.LibretroSystemName) || _httpClient == null)
            {
                return new List<GameCatalogEntry>();
            }

            var cacheKey = $"{platform.CatalogId}:{(int)encryptionPreference}";
            if (!forceRefresh && SyncedPlatformGamesCache.TryGetValue(cacheKey, out var cached))
            {
                return cached;
            }

            var syncedList = new List<GameCatalogEntry>();
            var seenNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var seenHashes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            try
            {
                var escapedSystem = Uri.EscapeDataString(platform.LibretroSystemName);
                var releaseYearLookup = FetchReleaseYearLookup(escapedSystem, forceRefresh);

                var datFeeds = BuildDatFeedsForPlatform(platform, escapedSystem, encryptionPreference);
                var hasAuthoritativeRetailFeed = false;
                var syncedOfficialRedump = false;
                var seenTitleRegionVersion = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                var redumpOfficialUrl = GetRedumpOfficialDatUrl(platform.Slug);
                if (!string.IsNullOrWhiteSpace(redumpOfficialUrl))
                {
                    try
                    {
                        var redumpBytes = FetchRemoteBytesWithRetry(redumpOfficialUrl, TimeSpan.FromSeconds(45), platform.Name, forceRefresh);
                        if (redumpBytes != null &&
                            redumpBytes.Length >= 4 &&
                            redumpBytes[0] == 0x50 &&
                            redumpBytes[1] == 0x4B)
                        {
                            using var redumpStream = new MemoryStream(redumpBytes);
                            using var redumpZip = new ZipArchive(redumpStream, ZipArchiveMode.Read);
                            var datZipEntry = redumpZip.Entries.FirstOrDefault(e =>
                                !e.FullName.EndsWith("/", StringComparison.Ordinal) &&
                                (e.Name.EndsWith(".dat", StringComparison.OrdinalIgnoreCase) ||
                                 e.Name.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)));

                            if (datZipEntry != null)
                            {
                                using var entryStream = datZipEntry.Open();
                                using var reader = new StreamReader(entryStream);
                                var redumpXml = reader.ReadToEnd();
                                if (!string.IsNullOrWhiteSpace(redumpXml))
                                {
                                    var officialRedumpEntries = ParseRedumpXmlContent(
                                        platform,
                                        redumpXml,
                                        "Redump",
                                        releaseYearLookup,
                                        seenNames,
                                        forceRefresh,
                                        seenHashes);
                                    if (officialRedumpEntries.Count > 0)
                                    {
                                        foreach (var entry in officialRedumpEntries)
                                        {
                                            seenTitleRegionVersion.Add(BuildTitleRegionVersionKey(entry));
                                            syncedList.Add(entry);
                                        }

                                        hasAuthoritativeRetailFeed = true;
                                        syncedOfficialRedump = true;
                                    }
                                }
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        _logger?.Debug(ex, "Unable to sync official redump.org DAT {0} for {1}; falling back to Libretro mirror", redumpOfficialUrl, platform.Name);
                    }
                }

                var primaryFeeds = new List<(string Url, string SourceLabel)>();
                var supplementalFeeds = new List<(string Url, string SourceLabel)>();
                foreach (var feed in datFeeds)
                {
                    var isSupplemental = string.Equals(feed.SourceLabel, "TOSEC", StringComparison.OrdinalIgnoreCase) ||
                                         string.Equals(feed.SourceLabel, "Libretro DAT", StringComparison.OrdinalIgnoreCase);
                    if (isSupplemental)
                    {
                        supplementalFeeds.Add(feed);
                    }
                    else
                    {
                        primaryFeeds.Add(feed);
                    }
                }

                void SyncDatFeed((string Url, string SourceLabel) feed, bool isSupplementalFeed)
                {
                    if (syncedOfficialRedump &&
                        string.Equals(feed.SourceLabel, "Redump", StringComparison.OrdinalIgnoreCase))
                    {
                        return;
                    }

                    if (hasAuthoritativeRetailFeed &&
                        string.Equals(feed.SourceLabel, "Libretro DAT", StringComparison.OrdinalIgnoreCase))
                    {
                        return;
                    }

                    try
                    {
                        var request = new HttpRequest(feed.Url)
                        {
                            SuppressHttpError = true,
                            RequestTimeout = TimeSpan.FromSeconds(15)
                        };

                        var response = _httpClient.Execute(request);
                        if (response != null && !response.HasHttpError && !string.IsNullOrWhiteSpace(response.Content))
                        {
                            var shouldCacheDat = ShouldCacheRemoteDatContent(platform, feed.SourceLabel, forceRefresh);
                            var collectedDatEntries = shouldCacheDat ? new List<DatEntry>() : null;
                            var useScratchSets = hasAuthoritativeRetailFeed && isSupplementalFeed;
                            var targetSeenNames = useScratchSets
                                ? new HashSet<string>(StringComparer.OrdinalIgnoreCase)
                                : seenNames;
                            var targetSeenHashes = useScratchSets
                                ? new HashSet<string>(StringComparer.OrdinalIgnoreCase)
                                : seenHashes;
                            var existingSeenNames = useScratchSets ? seenNames : null;
                            var existingSeenHashes = useScratchSets ? seenHashes : null;

                            var parsedEntries = ParseLibretroDatContentCore(
                                platform,
                                response.Content,
                                feed.SourceLabel,
                                releaseYearLookup,
                                targetSeenNames,
                                targetSeenHashes,
                                collectedDatEntries,
                                existingSeenNames,
                                existingSeenHashes);
                            if (parsedEntries.Count > 0)
                            {
                                if (shouldCacheDat)
                                {
                                    TryCacheRemoteDatContent(platform, feed.SourceLabel, response.Content, forceRefresh, collectedDatEntries);
                                }

                                if (useScratchSets)
                                {
                                    foreach (var entry in parsedEntries)
                                    {
                                        if (HasAnyHash(entry) && seenTitleRegionVersion.Add(BuildTitleRegionVersionKey(entry)))
                                        {
                                            if (!string.IsNullOrWhiteSpace(entry.NoIntroName ?? entry.Title))
                                            {
                                                seenNames.Add(entry.NoIntroName ?? entry.Title);
                                            }

                                            RegisterHashes(seenHashes, entry.ExpectedSha256, entry.ExpectedSha1, entry.ExpectedMd5, entry.ExpectedCrc32);
                                            syncedList.Add(entry);
                                        }
                                    }
                                }
                                else
                                {
                                    foreach (var entry in parsedEntries)
                                    {
                                        seenTitleRegionVersion.Add(BuildTitleRegionVersionKey(entry));
                                        syncedList.Add(entry);
                                    }
                                }

                                if (feed.SourceLabel != null &&
                                    (feed.SourceLabel.StartsWith("No-Intro", StringComparison.OrdinalIgnoreCase) ||
                                     feed.SourceLabel.StartsWith("Redump", StringComparison.OrdinalIgnoreCase)))
                                {
                                    hasAuthoritativeRetailFeed = true;
                                }
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        _logger?.Debug(ex, "Unable to sync DAT feed {0} for {1}", feed.Url, platform.Name);
                    }
                }

                foreach (var feed in primaryFeeds)
                {
                    SyncDatFeed(feed, isSupplementalFeed: false);
                }

                var smdbUrls = GetHtgdbSmdbUrls(platform.Slug);
                if (smdbUrls.Count > 0)
                {
                    var combinedSmdbContents = new List<string>(smdbUrls.Count);
                    foreach (var smdbUrl in smdbUrls)
                    {
                        try
                        {
                            var smdbRequest = new HttpRequest(smdbUrl)
                            {
                                SuppressHttpError = true,
                                RequestTimeout = TimeSpan.FromSeconds(15)
                            };

                            var smdbResponse = _httpClient.Execute(smdbRequest);
                            if (smdbResponse != null && !smdbResponse.HasHttpError && !string.IsNullOrWhiteSpace(smdbResponse.Content))
                            {
                                combinedSmdbContents.Add(smdbResponse.Content);
                            }
                        }
                        catch (Exception ex)
                        {
                            _logger?.Debug(ex, "Unable to sync HTGDB feed {0} for {1}", smdbUrl, platform.Name);
                        }
                    }

                    if (combinedSmdbContents.Count > 0)
                    {
                        try
                        {
                            var combinedContent = combinedSmdbContents.Count == 1
                                ? combinedSmdbContents[0]
                                : string.Join("\n", combinedSmdbContents);
                            var smdbEntries = ParseHtgdbContent(platform, combinedContent, releaseYearLookup, seenNames, forceRefresh, seenHashes);
                            if (smdbEntries.Count > 0)
                            {
                                foreach (var entry in smdbEntries)
                                {
                                    seenTitleRegionVersion.Add(BuildTitleRegionVersionKey(entry));
                                    syncedList.Add(entry);
                                }
                            }
                        }
                        catch (Exception ex)
                        {
                            _logger?.Debug(ex, "Unable to parse HTGDB feed for {0}", platform.Name);
                        }
                    }
                }

                foreach (var feed in supplementalFeeds)
                {
                    SyncDatFeed(feed, isSupplementalFeed: true);
                }

                if (string.Equals(platform.Slug, "switch", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(platform.Slug, "switcheshop", StringComparison.OrdinalIgnoreCase))
                {
                    var nswdbContent = FetchRemoteContentWithRetry("https://nswdb.com/xml.php", TimeSpan.FromSeconds(45), platform.Name, forceRefresh);
                    if (!string.IsNullOrWhiteSpace(nswdbContent))
                    {
                        var nswdbEntries = ParseNswdbXmlContent(platform, nswdbContent, seenNames, forceRefresh, seenHashes);
                        if (nswdbEntries.Count > 0)
                        {
                            syncedList.AddRange(nswdbEntries);
                        }
                    }
                }

                var gameTdbUrl = GetGameTdbUrl(platform.Slug);
                if (!string.IsNullOrWhiteSpace(gameTdbUrl))
                {
                    var tdbBytes = FetchRemoteBytesWithRetry(gameTdbUrl, TimeSpan.FromSeconds(60), platform.Name, forceRefresh);
                    if (tdbBytes != null && tdbBytes.Length > 0)
                    {
                        var tdbEntries = ParseGameTdbZipContent(platform, tdbBytes, seenNames, forceRefresh, seenHashes);
                        if (tdbEntries.Count > 0)
                        {
                            syncedList.AddRange(tdbEntries);
                        }
                    }
                }

                var indieCatalogUrl = GetIndieHandheldCatalogUrl(platform.Slug);
                if (!string.IsNullOrWhiteSpace(indieCatalogUrl) &&
                    string.Equals(platform.Slug, "arduboy", StringComparison.OrdinalIgnoreCase))
                {
                    var arduboyJson = FetchRemoteContentWithRetry(indieCatalogUrl, TimeSpan.FromSeconds(45), platform.Name, forceRefresh);
                    if (!string.IsNullOrWhiteSpace(arduboyJson))
                    {
                        var arduboyEntries = ParseArduboyRepoJsonContent(platform, arduboyJson, seenNames);
                        if (arduboyEntries.Count > 0)
                        {
                            syncedList.AddRange(arduboyEntries);
                        }
                    }
                }

                var mameSoftwareListUrl = GetMameSoftwareListUrl(platform.Slug);
                if (!string.IsNullOrWhiteSpace(mameSoftwareListUrl))
                {
                    var mameXml = FetchRemoteContentWithRetry(mameSoftwareListUrl, TimeSpan.FromSeconds(45), platform.Name, forceRefresh);
                    if (!string.IsNullOrWhiteSpace(mameXml))
                    {
                        var mameSeenNames = hasAuthoritativeRetailFeed
                            ? new HashSet<string>(StringComparer.OrdinalIgnoreCase)
                            : seenNames;
                        var mameSeenHashes = hasAuthoritativeRetailFeed
                            ? new HashSet<string>(StringComparer.OrdinalIgnoreCase)
                            : seenHashes;
                        var mameExistingSeenNames = hasAuthoritativeRetailFeed ? seenNames : null;
                        var mameExistingSeenHashes = hasAuthoritativeRetailFeed ? seenHashes : null;
                        var mameEntries = ParseMameSoftwareListXmlContent(
                            platform,
                            mameXml,
                            mameSeenNames,
                            forceRefresh,
                            mameSeenHashes,
                            mameExistingSeenNames,
                            mameExistingSeenHashes);
                        if (mameEntries.Count > 0)
                        {
                            if (hasAuthoritativeRetailFeed)
                            {
                                foreach (var entry in mameEntries)
                                {
                                    if (HasAnyHash(entry) && seenTitleRegionVersion.Add(BuildTitleRegionVersionKey(entry)))
                                    {
                                        if (!string.IsNullOrWhiteSpace(entry.NoIntroName ?? entry.Title))
                                        {
                                            seenNames.Add(entry.NoIntroName ?? entry.Title);
                                        }

                                        RegisterHashes(seenHashes, entry.ExpectedSha256, entry.ExpectedSha1, entry.ExpectedMd5, entry.ExpectedCrc32);
                                        syncedList.Add(entry);
                                    }
                                }
                            }
                            else
                            {
                                foreach (var entry in mameEntries)
                                {
                                    seenTitleRegionVersion.Add(BuildTitleRegionVersionKey(entry));
                                    syncedList.Add(entry);
                                }
                            }
                        }
                    }
                }

                var siblingAddonFeeds = BuildSiblingAddonDatFeedsForRetailPlatform(platform.Slug);
                foreach (var addonFeed in siblingAddonFeeds)
                {
                    try
                    {
                        var addonContent = FetchRemoteContentWithRetry(addonFeed.Url, TimeSpan.FromSeconds(30), platform.Name, forceRefresh);
                        if (string.IsNullOrWhiteSpace(addonContent))
                        {
                            continue;
                        }

                        var scratchNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        var scratchHashes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        var collectedDatEntries = new List<DatEntry>();
                        var parsedAddonEntries = ParseLibretroDatContentCore(
                            platform,
                            addonContent,
                            addonFeed.SourceLabel,
                            releaseYearLookup,
                            scratchNames,
                            scratchHashes,
                            collectedDatEntries,
                            seenNames,
                            seenHashes);

                        var filteredAddons = parsedAddonEntries
                            .Where(e => e != null &&
                                        IsUpdateVersion(e.RevisionTag, e.NoIntroName) &&
                                        !VirtualConsoleTagRegex.IsMatch(e.NoIntroName ?? string.Empty))
                            .ToList();

                        if (filteredAddons.Count > 0)
                        {
                            var allowedAddonHashes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                            foreach (var addon in filteredAddons)
                            {
                                RegisterHashes(allowedAddonHashes, addon.ExpectedSha256, addon.ExpectedSha1, addon.ExpectedMd5, addon.ExpectedCrc32);
                                if (!HasSeenHash(seenHashes, addon.ExpectedSha256, addon.ExpectedSha1, addon.ExpectedMd5, addon.ExpectedCrc32))
                                {
                                    RegisterHashes(seenHashes, addon.ExpectedSha256, addon.ExpectedSha1, addon.ExpectedMd5, addon.ExpectedCrc32);
                                    if (!string.IsNullOrWhiteSpace(addon.NoIntroName ?? addon.Title))
                                    {
                                        seenNames.Add(addon.NoIntroName ?? addon.Title);
                                    }

                                    syncedList.Add(addon);
                                }
                            }

                            if (_datCacheService != null)
                            {
                                var filteredDatEntries = collectedDatEntries
                                    .Where(de => de != null && HasSeenHash(allowedAddonHashes, de.Sha256, de.Sha1, de.Md5, de.Crc32))
                                    .ToList();

                                if (filteredDatEntries.Count > 0)
                                {
                                    var catalogName = $"{platform.LibretroSystemName} ({addonFeed.SourceLabel})";
                                    var existing = _datCacheService.GetAllDatFiles();
                                    if (forceRefresh || existing == null || !existing.Any(d => string.Equals(d.Name, catalogName, StringComparison.OrdinalIgnoreCase)))
                                    {
                                        _datCacheService.Insert(
                                            new DatFile
                                            {
                                                Name = catalogName,
                                                Description = platform.Slug,
                                                Category = addonFeed.SourceLabel,
                                                CreatedAt = DateTime.UtcNow
                                            },
                                            filteredDatEntries);
                                    }
                                }
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        _logger?.Debug(ex, "Unable to sync sibling addon DAT feed {0} for {1}", addonFeed.Url, platform.Name);
                    }
                }

                var npsFeeds = GetNoPayStationTsvFeeds(platform.Slug);
                if (npsFeeds.Count > 0)
                {
                    var npsDatEntries = new List<DatEntry>();
                    foreach (var (npsUrl, feedKind) in npsFeeds)
                    {
                        var npsTsv = FetchRemoteContentWithRetry(npsUrl, TimeSpan.FromSeconds(60), platform.Name, forceRefresh);
                        if (!string.IsNullOrWhiteSpace(npsTsv))
                        {
                            var npsEntries = ParseNoPayStationTsvContent(platform, npsTsv, seenNames, forceRefresh, seenHashes, feedKind, npsDatEntries);
                            if (npsEntries.Count > 0)
                            {
                                syncedList.AddRange(npsEntries);
                            }
                        }
                    }

                    if (npsDatEntries.Count > 0 && _datCacheService != null)
                    {
                        var catalogName = $"{platform.Name} (NoPayStation)";
                        var existing = _datCacheService.GetAllDatFiles();
                        if (forceRefresh || existing == null || !existing.Any(d => string.Equals(d.Name, catalogName, StringComparison.OrdinalIgnoreCase)))
                        {
                            _datCacheService.Insert(
                                new DatFile
                                {
                                    Name = catalogName,
                                    Description = platform.Slug,
                                    Category = "NoPayStation",
                                    CreatedAt = DateTime.UtcNow
                                },
                                npsDatEntries);
                        }
                    }
                }

                try
                {
                    _retroAchievementsService?.SyncPlatformVerifiedHashesToDatCache(platform.Slug, platform.Name, _datCacheService);
                }
                catch (Exception ex)
                {
                    _logger?.Debug(ex, "Unable to sync RetroAchievements verified hashes for {0}", platform.Name);
                }

                if (forceRefresh && hasAuthoritativeRetailFeed)
                {
                    _datCacheService?.PruneRedundantDatFilesForPlatform(
                        platform.Slug,
                        removeRetiredGameTdb: string.IsNullOrWhiteSpace(gameTdbUrl));
                }
            }
            catch (Exception ex)
            {
                _logger?.Debug(ex, "Offline or unable to sync remote No-Intro/Redump/HTGDB DAT for {0}; using built-in catalog.", platform.Name);
            }

            if (syncedList.Count > 0)
            {
                lock (SyncedCacheLock)
                {
                    if (!SyncedPlatformGamesCache.ContainsKey(cacheKey))
                    {
                        SyncedCacheEvictionOrder.Enqueue(cacheKey);
                    }

                    var assignedIds = new Dictionary<int, string>();
                    foreach (var entry in syncedList)
                    {
                        var entryKey = entry.NoIntroName ?? entry.Title ?? string.Empty;
                        if (assignedIds.TryGetValue(entry.CatalogId, out var existingEntryKey) &&
                            !string.Equals(existingEntryKey, entryKey, StringComparison.OrdinalIgnoreCase))
                        {
                            var attempt = 1;
                            int resolvedId;
                            do
                            {
                                resolvedId = ComputeCollisionFallbackGameId(platform.Slug, entryKey, attempt++);
                            }
                            while (assignedIds.ContainsKey(resolvedId) ||
                                   (DynamicGames.TryGetValue(resolvedId, out var existingDyn) &&
                                    existingDyn.PlatformCatalogId != platform.CatalogId));

                            entry.CatalogId = resolvedId;
                        }

                        assignedIds.TryAdd(entry.CatalogId, entryKey);
                        DynamicGames[entry.CatalogId] = entry;
                    }

                    SyncedPlatformGamesCache[cacheKey] = syncedList;
                    InvalidatePlatformHashIndex(platform.CatalogId);

                    while (SyncedCacheEvictionOrder.Count > MaxCachedPlatformCatalogs)
                    {
                        var oldestKey = SyncedCacheEvictionOrder.Dequeue();
                        if (SyncedPlatformGamesCache.TryRemove(oldestKey, out var evicted))
                        {
                            foreach (var evictedEntry in evicted)
                            {
                                DynamicGames.TryRemove(evictedEntry.CatalogId, out _);
                            }

                            foreach (var evictedPlatformId in evicted.Select(e => e.PlatformCatalogId).Distinct())
                            {
                                InvalidatePlatformHashIndex(evictedPlatformId);
                            }
                        }
                    }
                }
            }

            return syncedList;
        }

        private string FetchRemoteContentWithRetry(string url, TimeSpan timeout, string platformName, bool forceRefresh = false)
        {
            return TryFetchRemoteWithRetry(url, timeout, platformName, forceRefresh).Content;
        }

        private byte[] FetchRemoteBytesWithRetry(string url, TimeSpan timeout, string platformName, bool forceRefresh = false)
        {
            return TryFetchRemoteWithRetry(url, timeout, platformName, forceRefresh).Bytes;
        }

        internal static TimeSpan RemoteFetchRetryBaseDelay { get; set; } = TimeSpan.FromMilliseconds(1500);

        private (byte[] Bytes, string Content) TryFetchRemoteWithRetry(string url, TimeSpan timeout, string platformName, bool forceRefresh = false)
        {
            if (_httpClient == null || string.IsNullOrWhiteSpace(url))
            {
                return (null, null);
            }

            var clientKey = $"{RuntimeHelpers.GetHashCode(_httpClient)}:{url}";
            if (!forceRefresh && RemoteArchiveCache.TryGetValue(clientKey, out var cached))
            {
                if (DateTime.UtcNow - cached.FetchedAtUtc < TimeSpan.FromMinutes(10))
                {
                    return (cached.Bytes, cached.Content);
                }

                RemoteArchiveCache.TryRemove(clientKey, out _);
            }

            const int maxAttempts = 3;
            Exception lastEx = null;
            for (var attempt = 1; attempt <= maxAttempts; attempt++)
            {
                try
                {
                    var request = new HttpRequest(url)
                    {
                        SuppressHttpError = true,
                        RequestTimeout = timeout
                    };

                    var response = _httpClient.Execute(request);
                    if (response != null && !response.HasHttpError &&
                        ((response.ResponseData != null && response.ResponseData.Length > 0) ||
                         !string.IsNullOrWhiteSpace(response.Content)))
                    {
                        lock (SyncedCacheLock)
                        {
                            var cutoff = DateTime.UtcNow.AddMinutes(-10);
                            foreach (var staleKey in RemoteArchiveCache.Where(kv => kv.Value.FetchedAtUtc < cutoff).Select(kv => kv.Key).ToList())
                            {
                                RemoteArchiveCache.TryRemove(staleKey, out _);
                            }

                            if (!RemoteArchiveCache.ContainsKey(clientKey))
                            {
                                RemoteArchiveEvictionOrder.Enqueue(clientKey);
                            }

                            RemoteArchiveCache[clientKey] = (response.ResponseData, response.Content, DateTime.UtcNow);

                            while (RemoteArchiveCache.Count > MaxRemoteArchiveCacheEntries && RemoteArchiveEvictionOrder.Count > 0)
                            {
                                var oldestKey = RemoteArchiveEvictionOrder.Dequeue();
                                if (!string.Equals(oldestKey, clientKey, StringComparison.OrdinalIgnoreCase))
                                {
                                    RemoteArchiveCache.TryRemove(oldestKey, out _);
                                }
                            }
                        }

                        return (response.ResponseData, response.Content);
                    }

                    if (response == null)
                    {
                        break;
                    }

                    if (response.HasHttpError)
                    {
                        _logger?.Warn("Catalog sync HTTP {0} from {1} for {2} (attempt {3}/{4})", response.StatusCode, url, platformName, attempt, maxAttempts);
                        if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
                        {
                            break;
                        }
                    }
                }
                catch (Exception ex)
                {
                    lastEx = ex;
                    _logger?.Warn(ex, "Catalog sync failed fetching {0} for {1} (attempt {2}/{3})", url, platformName, attempt, maxAttempts);
                }

                if (attempt < maxAttempts && RemoteFetchRetryBaseDelay > TimeSpan.Zero)
                {
                    System.Threading.Thread.Sleep(TimeSpan.FromMilliseconds(RemoteFetchRetryBaseDelay.TotalMilliseconds * attempt));
                }
            }

            if (lastEx != null)
            {
                _logger?.Debug(lastEx, "Exhausted retries fetching {0} for {1}", url, platformName);
            }

            return (null, null);
        }

        internal static List<(string Url, string SourceLabel)> BuildDatFeedsForPlatform(
            PlatformCatalogEntry platform,
            string escapedSystem,
            Games.EncryptionPreference encryptionPreference)
        {
            var feeds = new List<(string Url, string SourceLabel)>();
            var slug = (platform?.Slug ?? string.Empty).ToLowerInvariant();

            if (slug == "nds")
            {
                if (encryptionPreference == Games.EncryptionPreference.NotEncrypted ||
                    encryptionPreference == Games.EncryptionPreference.Both)
                {
                    feeds.Add(("https://raw.githubusercontent.com/libretro/libretro-database/master/metadat/no-intro/Nintendo%20-%20Nintendo%20DS%20(Decrypted).dat", "No-Intro (Decrypted)"));
                }

                if (encryptionPreference == Games.EncryptionPreference.Encrypted ||
                    encryptionPreference == Games.EncryptionPreference.Both)
                {
                    feeds.Add(($"https://raw.githubusercontent.com/libretro/libretro-database/master/metadat/no-intro/{escapedSystem}.dat", "No-Intro (Encrypted)"));
                }
            }
            else if (slug == "dsiware")
            {
                feeds.Add(("https://raw.githubusercontent.com/libretro/libretro-database/master/metadat/no-intro/Nintendo%20-%20Nintendo%20DSi.dat", "No-Intro DSiWare"));
            }
            else if (slug == "3ds")
            {
                if (encryptionPreference == Games.EncryptionPreference.NotEncrypted ||
                    encryptionPreference == Games.EncryptionPreference.Both)
                {
                    feeds.Add(("https://raw.githubusercontent.com/libretro/libretro-database/master/metadat/no-intro/Nintendo%20-%20Nintendo%203DS%20(Decrypted).dat", "No-Intro (Decrypted)"));
                    feeds.Add(("https://raw.githubusercontent.com/libretro/libretro-database/master/metadat/no-intro/Nintendo%20-%20New%20Nintendo%203DS%20(Decrypted).dat", "No-Intro New 3DS (Decrypted)"));
                }

                if (encryptionPreference == Games.EncryptionPreference.Encrypted ||
                    encryptionPreference == Games.EncryptionPreference.Both)
                {
                    feeds.Add(($"https://raw.githubusercontent.com/libretro/libretro-database/master/metadat/no-intro/{escapedSystem}.dat", "No-Intro (Encrypted)"));
                    feeds.Add(("https://raw.githubusercontent.com/libretro/libretro-database/master/metadat/no-intro/Nintendo%20-%20New%20Nintendo%203DS.dat", "No-Intro New 3DS (Encrypted)"));
                }
            }
            else if (slug == "3dseshop")
            {
                feeds.Add(("https://raw.githubusercontent.com/libretro/libretro-database/master/metadat/no-intro/Nintendo%20-%20Nintendo%203DS%20(Digital).dat", "No-Intro 3DS Digital"));
                feeds.Add(("https://raw.githubusercontent.com/libretro/libretro-database/master/metadat/no-intro/Nintendo%20-%20New%20Nintendo%203DS%20(Digital).dat", "No-Intro New 3DS Digital"));
            }
            else if (slug == "3dsvc")
            {
                feeds.Add(("https://raw.githubusercontent.com/libretro/libretro-database/master/metadat/no-intro/Nintendo%20-%20Nintendo%203DS%20(Digital).dat", "No-Intro 3DS Virtual Console"));
                feeds.Add(("https://raw.githubusercontent.com/libretro/libretro-database/master/metadat/no-intro/Nintendo%20-%20New%20Nintendo%203DS%20(Digital).dat", "No-Intro New 3DS Virtual Console"));
            }
            else if (slug == "neogeo")
            {
                feeds.Add(("https://raw.githubusercontent.com/libretro/libretro-database/master/dat/SNK%20-%20Neo%20Geo.dat", "FBNeo / Neo Geo AES"));
                feeds.Add(($"https://raw.githubusercontent.com/libretro/libretro-database/master/metadat/no-intro/{escapedSystem}.dat", "No-Intro"));
            }
            else if (slug == "wiiu")
            {
                feeds.Add(("https://raw.githubusercontent.com/libretro/libretro-database/master/dat/Nintendo%20-%20Wii%20U.dat", "Wii U Catalog"));
                feeds.Add(($"https://raw.githubusercontent.com/libretro/libretro-database/master/metadat/redump/{escapedSystem}.dat", "Redump Wii U"));
            }
            else if (slug == "wiiueshop")
            {
                feeds.Add(("https://raw.githubusercontent.com/libretro/libretro-database/master/metadat/no-intro/Nintendo%20-%20Wii%20U%20(Digital).dat", "No-Intro Wii U Digital"));
            }
            else if (slug == "wiiuvc")
            {
                feeds.Add(("https://raw.githubusercontent.com/libretro/libretro-database/master/metadat/no-intro/Nintendo%20-%20Wii%20U%20(Digital).dat", "No-Intro Wii U Virtual Console"));
            }
            else if (slug == "wiiware")
            {
                feeds.Add(("https://raw.githubusercontent.com/libretro/libretro-database/master/metadat/no-intro/Nintendo%20-%20Wii%20(Digital).dat", "No-Intro WiiWare"));
            }
            else if (slug == "wiivc")
            {
                feeds.Add(("https://raw.githubusercontent.com/libretro/libretro-database/master/metadat/no-intro/Nintendo%20-%20Wii%20(Digital).dat", "No-Intro Wii Virtual Console"));
            }
            else if (slug == "xbox360digital")
            {
                feeds.Add(("https://raw.githubusercontent.com/libretro/libretro-database/master/metadat/no-intro/Microsoft%20-%20Xbox%20360%20(Digital).dat", "No-Intro Xbox 360 Digital"));
                feeds.Add(("https://raw.githubusercontent.com/libretro/libretro-database/master/metadat/no-intro/Microsoft%20-%20XBOX%20360%20(Games%20on%20Demand).dat", "No-Intro Xbox 360 Games on Demand"));
                feeds.Add(("https://raw.githubusercontent.com/libretro/libretro-database/master/metadat/no-intro/Microsoft%20-%20XBOX%20360%20(Title%20Updates).dat", "No-Intro Xbox 360 Title Updates"));
            }
            else if (slug == "sufamiturbo")
            {
                feeds.Add(("https://raw.githubusercontent.com/libretro/libretro-database/master/metadat/no-intro/Nintendo%20-%20Sufami%20Turbo.dat", "No-Intro"));
                feeds.Add(("https://raw.githubusercontent.com/libretro/libretro-database/master/dat/Nintendo%20-%20Sufami%20Turbo.dat", "Libretro DAT"));
            }
            else if (slug is "switch" or "switcheshop")
            {
                // Nintendo Switch and Switch eShop catalogs are sourced from NSWDB and GameTDB (switchtdb.zip)
            }
            else if (PlatformRegistry.Default.IsOpticalRedump(slug))
            {
                feeds.Add(($"https://raw.githubusercontent.com/libretro/libretro-database/master/metadat/redump/{escapedSystem}.dat", "Redump"));
                feeds.Add(($"https://raw.githubusercontent.com/libretro/libretro-database/master/metadat/tosec/{escapedSystem}.dat", "TOSEC"));
                feeds.Add(($"https://raw.githubusercontent.com/libretro/libretro-database/master/dat/{escapedSystem}.dat", "Libretro DAT"));
            }
            else
            {
                feeds.Add(($"https://raw.githubusercontent.com/libretro/libretro-database/master/metadat/no-intro/{escapedSystem}.dat", "No-Intro"));
                feeds.Add(($"https://raw.githubusercontent.com/libretro/libretro-database/master/metadat/tosec/{escapedSystem}.dat", "TOSEC"));
                feeds.Add(($"https://raw.githubusercontent.com/libretro/libretro-database/master/dat/{escapedSystem}.dat", "Libretro DAT"));
            }

            feeds.Add(($"https://raw.githubusercontent.com/libretro/libretro-database/master/metadat/homebrew/{escapedSystem}.dat", "Aftermarket & Homebrew"));
            feeds.Add(($"https://raw.githubusercontent.com/libretro/libretro-database/master/metadat/hacks/{escapedSystem}.dat", "ROM Hacks"));

            return feeds;
        }

        internal static List<(string Url, string SourceLabel)> BuildSiblingAddonDatFeedsForRetailPlatform(string slug)
        {
            var feeds = new List<(string Url, string SourceLabel)>();
            switch ((slug ?? string.Empty).Trim().ToLowerInvariant())
            {
                case "wii":
                    feeds.Add(("https://raw.githubusercontent.com/libretro/libretro-database/master/metadat/no-intro/Nintendo%20-%20Wii%20(Digital).dat", "No-Intro Wii Updates & DLC"));
                    break;
                case "wiiu":
                    feeds.Add(("https://raw.githubusercontent.com/libretro/libretro-database/master/metadat/no-intro/Nintendo%20-%20Wii%20U%20(Digital).dat", "No-Intro Wii U Updates & DLC"));
                    break;
                case "3ds":
                    feeds.Add(("https://raw.githubusercontent.com/libretro/libretro-database/master/metadat/no-intro/Nintendo%20-%20Nintendo%203DS%20(Digital).dat", "No-Intro 3DS Updates & DLC"));
                    feeds.Add(("https://raw.githubusercontent.com/libretro/libretro-database/master/metadat/no-intro/Nintendo%20-%20New%20Nintendo%203DS%20(Digital).dat", "No-Intro New 3DS Updates & DLC"));
                    break;
                case "xbox360":
                    feeds.Add(("https://raw.githubusercontent.com/libretro/libretro-database/master/metadat/no-intro/Microsoft%20-%20Xbox%20360%20(Digital).dat", "No-Intro Xbox 360 Updates & DLC"));
                    feeds.Add(("https://raw.githubusercontent.com/libretro/libretro-database/master/metadat/no-intro/Microsoft%20-%20XBOX%20360%20(Title%20Updates).dat", "No-Intro Xbox 360 Title Updates"));
                    break;
                case "ps3":
                    feeds.Add(("https://raw.githubusercontent.com/libretro/libretro-database/master/metadat/no-intro/Sony%20-%20PlayStation%203%20(PSN).dat", "No-Intro PS3 Updates & DLC"));
                    break;
                case "psp":
                    feeds.Add(("https://raw.githubusercontent.com/libretro/libretro-database/master/metadat/no-intro/Sony%20-%20PlayStation%20Portable%20(PSN).dat", "No-Intro PSP Updates & DLC"));
                    break;
            }

            return feeds;
        }

        private static readonly Regex AnyTrackNumberRegex = new Regex(
            @"(?:[\(\[]\s*Track\s*(?<num>\d+)\s*[\)\]]|(?:^|[\s_\-])Track[-_\s]*(?<num>\d+)(?=\b|$))",
            RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

        private static readonly Regex StripTrackTagRegex = new Regex(
            @"\s*[\(\[]\s*Track\s*\d+\s*[\)\]]|\s*Track[-_\s]*\d+(?=\b|$)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

        private static readonly HashSet<string> RedumpExcludedCategories = new(StringComparer.OrdinalIgnoreCase)
        {
            "Audio"
        };

        internal static string GetRedumpOfficialDatUrl(string platformSlug)
        {
            if (string.IsNullOrWhiteSpace(platformSlug))
            {
                return null;
            }

            const string baseUrl = "http://redump.org/datfile/";

            return platformSlug.Trim().ToLowerInvariant() switch
            {
                "ps1" => baseUrl + "psx/",
                "ps2" => baseUrl + "ps2/",
                "ps3" => baseUrl + "ps3/",
                "psp" => baseUrl + "psp/",
                "saturn" => baseUrl + "ss/",
                "dreamcast" => baseUrl + "dc/",
                "segacd" => baseUrl + "mcd/",
                "tgcd" => baseUrl + "pce/",
                "pcfx" => baseUrl + "pc-fx/",
                "3do" => baseUrl + "3do/",
                "neogeocd" => baseUrl + "ngcd/",
                "cd32" => baseUrl + "cd32/",
                "cdi" => baseUrl + "cdi/",
                "jaguarcd" => baseUrl + "ajcd/",
                "gamecube" => baseUrl + "gc/",
                "wii" => baseUrl + "wii/",
                "xbox" => baseUrl + "xbox/",
                "xbox360" => baseUrl + "xbox360/",
                _ => null
            };
        }

        internal static string GetHtgdbSmdbUrl(string platformSlug)
        {
            return GetHtgdbSmdbUrls(platformSlug).FirstOrDefault();
        }

        internal static List<string> GetHtgdbSmdbUrls(string platformSlug)
        {
            var urls = new List<string>();
            if (string.IsNullOrWhiteSpace(platformSlug))
            {
                return urls;
            }

            const string baseUrl = "https://raw.githubusercontent.com/frederic-mahe/Hardware-Target-Game-Database/master/EverDrive%20Pack%20SMDBs/";

            switch (platformSlug.ToLowerInvariant())
            {
                case "nes":
                    urls.Add(baseUrl + "EverDrive%20N8%20%26%20PowerPak%20SMDB.txt");
                    urls.Add(baseUrl + "NES2.0%20SMDB.txt");
                    break;
                case "fds":
                    urls.Add(baseUrl + "Famicom%20Disk%20System%20SMDB.txt");
                    break;
                case "snes":
                case "satellaview":
                case "sufamiturbo":
                    urls.Add(baseUrl + "Super%20EverDrive%20%26%20SD2SNES%20SMDB.txt");
                    break;
                case "n64":
                case "64dd":
                    urls.Add(baseUrl + "EverDrive%2064%20%26%2064drive%20SMDB.txt");
                    break;
                case "gb":
                    urls.Add(baseUrl + "Game%20Boy%20SMDB.txt");
                    break;
                case "gbc":
                    urls.Add(baseUrl + "Game%20Boy%20Color%20SMDB.txt");
                    break;
                case "gba":
                    urls.Add(baseUrl + "EverDrive%20GBA%20SMDB.txt");
                    break;
                case "genesis":
                    urls.Add(baseUrl + "Mega%20EverDrive%20SMDB.txt");
                    urls.Add(baseUrl + "MegaSD%20SMDB.txt");
                    break;
                case "segacd":
                    urls.Add(baseUrl + "SegaCD.txt");
                    break;
                case "32x":
                    urls.Add(baseUrl + "Sega%2032X%20SMDB.txt");
                    break;
                case "sms":
                    urls.Add(baseUrl + "Master%20EverDrive%20SMDB.txt");
                    break;
                case "gg":
                    urls.Add(baseUrl + "EverDrive%20GG%20SMDB.txt");
                    break;
                case "tg16":
                case "supergrafx":
                    urls.Add(baseUrl + "Turbo%20EverDrive%20%26%20Super%20SD%20System%203%20SMDB.txt");
                    break;
                case "tgcd":
                    urls.Add(baseUrl + "PC%20Engine%20CD%20Redump%20Supplement.txt");
                    break;
                case "neogeo":
                    urls.Add(baseUrl + "Darksoft%20Neo%20Geo%20SMDB.txt");
                    urls.Add(baseUrl + "MiSTer%20Neo%20Geo%20Add-On.txt");
                    break;
                case "atari2600":
                    urls.Add(baseUrl + "Atari%202600%20SMDB.txt");
                    break;
                case "atari5200":
                    urls.Add(baseUrl + "Atari%205200%20SMDB.txt");
                    break;
                case "atari7800":
                    urls.Add(baseUrl + "Atari%207800%20SMDB.txt");
                    break;
                case "lynx":
                    urls.Add(baseUrl + "Atari%20Lynx%20SMDB.txt");
                    break;
                case "jaguar":
                    urls.Add(baseUrl + "Atari%20Jaguar%20SMDB.txt");
                    break;
                case "vb":
                    urls.Add(baseUrl + "Virtual%20Boy%20SMDB.txt");
                    break;
                case "ngp":
                case "ngpc":
                    urls.Add(baseUrl + "NGPC%20RetroHQ%20SMDB.txt");
                    break;
                case "ws":
                case "wonderswan":
                    urls.Add(baseUrl + "Wonderswan%20SMDB.txt");
                    break;
                case "sg1000":
                    urls.Add(baseUrl + "Sega%20SG-1000%20SMDB.txt");
                    break;
                case "supervision":
                    urls.Add(baseUrl + "Watara%20Supervision%20SMDB.txt");
                    break;
                case "colecovision":
                case "coleco":
                    urls.Add(baseUrl + "Colecovision%20SMDB.txt");
                    break;
                case "channelf":
                    urls.Add(baseUrl + "Fairchild%20Channel%20F%20SMDB.txt");
                    break;
                case "vectrex":
                    urls.Add(baseUrl + "Vectrex%20SMDB.txt");
                    break;
                case "dreamcast":
                    urls.Add(baseUrl + "Dreamcast%20Supplement.txt");
                    break;
                case "ps1":
                case "psx":
                    urls.Add(baseUrl + "PlayStation%20Redump%20Supplement.txt");
                    break;
                case "saturn":
                    urls.Add(baseUrl + "Saturn%20Redump%20Supplement.txt");
                    break;
            }

            return urls;
        }

        internal List<GameCatalogEntry> ParseRedumpXmlContent(
            PlatformCatalogEntry platform,
            string xmlContent,
            string sourceLabel,
            Dictionary<string, ReleaseDateInfo> releaseYearLookup,
            HashSet<string> seenNames,
            bool forceRefresh = false,
            HashSet<string> seenHashes = null)
        {
            var results = new List<GameCatalogEntry>();
            if (platform == null || string.IsNullOrWhiteSpace(xmlContent))
            {
                return results;
            }

            var datEntries = new List<DatEntry>();
            var seenCacheHashes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string headerVersion = null;
            var slug = (platform.Slug ?? string.Empty).Trim().ToLowerInvariant();
            var effectiveSourceLabel = string.IsNullOrWhiteSpace(sourceLabel) ? "Redump" : sourceLabel;

            var settings = new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Ignore,
                IgnoreWhitespace = true,
                IgnoreComments = true
            };

            using (var stringReader = new StringReader(xmlContent))
            using (var reader = XmlReader.Create(stringReader, settings))
            {
                if (!reader.ReadToFollowing("datafile"))
                {
                    return results;
                }

                reader.Read();
                while (!reader.EOF)
                {
                    if (reader.NodeType == XmlNodeType.Element && reader.Name == "header")
                    {
                        var headerEl = (XElement)XNode.ReadFrom(reader);
                        headerVersion = ((string)headerEl.Element("version"))?.Trim();
                        continue;
                    }

                    if (reader.NodeType != XmlNodeType.Element || (reader.Name != "game" && reader.Name != "machine"))
                    {
                        reader.Read();
                        continue;
                    }

                    var gameEl = (XElement)XNode.ReadFrom(reader);
                    var blockName = ((string)gameEl.Attribute("name"))?.Trim();
                    var category = ((string)gameEl.Element("category"))?.Trim();
                    var isBiosAttr = ((string)gameEl.Attribute("isbios"))?.Trim();

                    if (!string.IsNullOrWhiteSpace(category) && RedumpExcludedCategories.Contains(category))
                    {
                        continue;
                    }

                    var isBios = (!string.IsNullOrWhiteSpace(isBiosAttr) &&
                                  (isBiosAttr.Equals("yes", StringComparison.OrdinalIgnoreCase) ||
                                   isBiosAttr.Equals("true", StringComparison.OrdinalIgnoreCase) ||
                                   isBiosAttr.Equals("1", StringComparison.OrdinalIgnoreCase))) ||
                                 (!string.IsNullOrWhiteSpace(category) &&
                                  (category.Equals("BIOS", StringComparison.OrdinalIgnoreCase) ||
                                   category.Equals("Firmware", StringComparison.OrdinalIgnoreCase) ||
                                   category.Equals("Boot ROM", StringComparison.OrdinalIgnoreCase))) ||
                                 (!string.IsNullOrWhiteSpace(blockName) &&
                                  blockName.StartsWith("[BIOS]", StringComparison.OrdinalIgnoreCase));

                    if (isBios)
                    {
                        continue;
                    }

                    var romItems = new List<DatEntry>();
                    foreach (var rom in gameEl.Elements("rom"))
                    {
                        var romName = ((string)rom.Attribute("name"))?.Trim();
                        if (!string.IsNullOrWhiteSpace(romName) && romName.EndsWith(".unh", StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }

                        var romEntry = new DatEntry
                        {
                            RomName = romName,
                            Size = long.TryParse((string)rom.Attribute("size"), out var parsedSize) && parsedSize > 0 ? parsedSize : 0,
                            Crc32 = (string)rom.Attribute("crc"),
                            Md5 = (string)rom.Attribute("md5"),
                            Sha1 = (string)rom.Attribute("sha1"),
                            Sha256 = (string)rom.Attribute("sha256"),
                            Status = (string)rom.Attribute("status")
                        };
                        DatEntryHashHelper.NormalizeEntryHashes(romEntry);
                        if (DatEntryHashHelper.HasAnyHash(romEntry))
                        {
                            romItems.Add(romEntry);
                        }
                    }

                    if (romItems.Count == 0)
                    {
                        continue;
                    }

                    var preferredTrack = SelectPreferredUniqueRedumpTrack(slug, romItems, seenHashes);
                    if (!TryNormalizeDatEntryTitle(
                        platform,
                        blockName,
                        preferredTrack?.RomName,
                        smdbPath: null,
                        explicitRegion: null,
                        sourceLabel: effectiveSourceLabel,
                        isHackOrHomebrewFeed: false,
                        allowProseOverride: false,
                        rejectSecondaryTracks: false,
                        appendEncryptedTag: false,
                        out var rawName))
                    {
                        continue;
                    }

                    var isVideoCategory = string.Equals(category, "Video", StringComparison.OrdinalIgnoreCase);

                    foreach (var romItem in romItems)
                    {
                        if (!HasSeenHash(seenCacheHashes, romItem.Sha256, romItem.Sha1, romItem.Md5, romItem.Crc32))
                        {
                            RegisterHashes(seenCacheHashes, romItem.Sha256, romItem.Sha1, romItem.Md5, romItem.Crc32);
                            romItem.GameName = rawName;
                            romItem.Region = isVideoCategory ? "Miscellaneous" : ResolveCatalogRegionLabel(null, null, null, rawName);
                            datEntries.Add(romItem);
                        }
                    }

                    if (preferredTrack == null ||
                        HasSeenHash(seenHashes, preferredTrack.Sha256, preferredTrack.Sha1, preferredTrack.Md5, preferredTrack.Crc32) ||
                        !seenNames.Add(rawName))
                    {
                        continue;
                    }

                    RegisterHashes(seenHashes, preferredTrack.Sha256, preferredTrack.Sha1, preferredTrack.Md5, preferredTrack.Crc32);

                    var year = platform.ReleaseYear;
                    string releaseDate = null;
                    var mappedDateInfo = ResolveReleaseDateInfo(releaseYearLookup, preferredTrack.Crc32, rawName, blockName);
                    if (mappedDateInfo != null)
                    {
                        year = mappedDateInfo.Year;
                        releaseDate = mappedDateInfo.ReleaseDate;
                    }

                    var entrySourceLabel = isVideoCategory ? $"{effectiveSourceLabel} | Miscellaneous" : effectiveSourceLabel;
                    var entryExplicitRegion = isVideoCategory ? "Miscellaneous" : null;
                    var entry = CreateCatalogEntryFromNoIntroName(platform, rawName, year, entrySourceLabel, customReleaseDate: releaseDate, explicitDatRegion: entryExplicitRegion);
                    if (entry != null)
                    {
                        entry.ExpectedCrc32 = preferredTrack.Crc32;
                        entry.ExpectedMd5 = preferredTrack.Md5;
                        entry.ExpectedSha1 = preferredTrack.Sha1;
                        entry.ExpectedSha256 = preferredTrack.Sha256;
                        results.Add(entry);
                    }
                }
            }

            if (datEntries.Count > 0 && _datCacheService != null)
            {
                try
                {
                    var catalogName = !string.IsNullOrWhiteSpace(platform.LibretroSystemName)
                        ? $"{platform.LibretroSystemName} ({effectiveSourceLabel})"
                        : $"{platform.Name} ({effectiveSourceLabel})";
                    var existing = _datCacheService.GetAllDatFiles();
                    var existingFile = existing?.FirstOrDefault(d => string.Equals(d.Name, catalogName, StringComparison.OrdinalIgnoreCase));
                    if (forceRefresh || existingFile == null || !string.Equals(existingFile.Author, "redump.org", StringComparison.OrdinalIgnoreCase))
                    {
                        _datCacheService.Insert(
                            new DatFile
                            {
                                Name = catalogName,
                                Description = platform.Slug,
                                Version = headerVersion ?? string.Empty,
                                Author = "redump.org",
                                Category = effectiveSourceLabel,
                                CreatedAt = DateTime.UtcNow
                            },
                            datEntries);
                    }
                }
                catch (Exception ex)
                {
                    _logger?.Trace(ex, "Unable to cache official redump.org DAT entries for {0}", platform.Name);
                }
            }

            return results;
        }

        private static bool IsOpticalSheetFile(string romName)
        {
            if (string.IsNullOrWhiteSpace(romName))
            {
                return false;
            }

            var ext = Path.GetExtension(romName);
            return ext.Equals(".cue", StringComparison.OrdinalIgnoreCase) ||
                   ext.Equals(".gdi", StringComparison.OrdinalIgnoreCase) ||
                   ext.Equals(".ccd", StringComparison.OrdinalIgnoreCase) ||
                   ext.Equals(".sbi", StringComparison.OrdinalIgnoreCase);
        }

        private static int ParseOpticalTrackNumber(string romName)
        {
            if (string.IsNullOrWhiteSpace(romName))
            {
                return 0;
            }

            var m = AnyTrackNumberRegex.Match(romName);
            return m.Success && int.TryParse(m.Groups["num"].Value, out var n) ? n : 0;
        }

        private static DatEntry SelectPreferredUniqueRedumpTrack(string platformSlug, List<DatEntry> romItems, HashSet<string> seenHashes)
        {
            var preferred = SelectPreferredRedumpTrack(platformSlug, romItems);
            if (preferred == null ||
                seenHashes == null ||
                !HasSeenHash(seenHashes, preferred.Sha256, preferred.Sha1, preferred.Md5, preferred.Crc32))
            {
                return preferred;
            }

            var unseenNonSheet = romItems
                .Where(r => !IsOpticalSheetFile(r.RomName) &&
                            !HasSeenHash(seenHashes, r.Sha256, r.Sha1, r.Md5, r.Crc32))
                .ToList();

            if (unseenNonSheet.Count == 0)
            {
                return preferred;
            }

            return unseenNonSheet.FirstOrDefault(r => ParseOpticalTrackNumber(r.RomName) == 2)
                ?? unseenNonSheet.OrderBy(r => ParseOpticalTrackNumber(r.RomName) == 0 ? int.MaxValue : ParseOpticalTrackNumber(r.RomName)).First();
        }

        private static DatEntry SelectPreferredRedumpTrack(string platformSlug, List<DatEntry> romItems)
        {
            var nonSheet = romItems.Where(r => !IsOpticalSheetFile(r.RomName)).ToList();
            if (nonSheet.Count == 0)
            {
                return romItems[0];
            }

            if (platformSlug is "tgcd" or "pcfx")
            {
                return nonSheet.FirstOrDefault(r => ParseOpticalTrackNumber(r.RomName) == 2)
                    ?? nonSheet.FirstOrDefault(r => ParseOpticalTrackNumber(r.RomName) != 1)
                    ?? nonSheet[0];
            }

            if (platformSlug == "dreamcast")
            {
                return nonSheet.FirstOrDefault(r => ParseOpticalTrackNumber(r.RomName) == 3)
                    ?? nonSheet[0];
            }

            return nonSheet.FirstOrDefault(r => ParseOpticalTrackNumber(r.RomName) == 0)
                ?? nonSheet.FirstOrDefault(r => ParseOpticalTrackNumber(r.RomName) == 1)
                ?? nonSheet[0];
        }

        internal class ReleaseDateInfo
        {
            public int Year { get; set; }
            public string ReleaseDate { get; set; }
        }

        internal static bool ShouldSkipSmdbPath(string smdbPath)
        {
            if (string.IsNullOrWhiteSpace(smdbPath))
            {
                return false;
            }

            var normalizedSmdbPath = smdbPath.Replace('\\', '/');
            var pathSegments = normalizedSmdbPath.Split('/', StringSplitOptions.RemoveEmptyEntries);
            var directorySegments = pathSegments.Take(Math.Max(0, pathSegments.Length - 1)).ToArray();
            var fileName = Path.GetFileName(normalizedSmdbPath);

            if (!string.IsNullOrWhiteSpace(fileName))
            {
                var ext = Path.GetExtension(fileName);
                if (ext.Equals(".spc", StringComparison.OrdinalIgnoreCase) ||
                    ext.Equals(".nsf", StringComparison.OrdinalIgnoreCase) ||
                    ext.Equals(".nsfe", StringComparison.OrdinalIgnoreCase) ||
                    ext.Equals(".vgm", StringComparison.OrdinalIgnoreCase) ||
                    ext.Equals(".vgz", StringComparison.OrdinalIgnoreCase) ||
                    ext.Equals(".gbs", StringComparison.OrdinalIgnoreCase) ||
                    ext.Equals(".hes", StringComparison.OrdinalIgnoreCase) ||
                    ext.Equals(".psf", StringComparison.OrdinalIgnoreCase) ||
                    ext.Equals(".gsf", StringComparison.OrdinalIgnoreCase) ||
                    ext.Equals(".usf", StringComparison.OrdinalIgnoreCase) ||
                    ext.Equals(".2sf", StringComparison.OrdinalIgnoreCase) ||
                    ext.Equals(".rsn", StringComparison.OrdinalIgnoreCase) ||
                    fileName.Contains("VGM Player", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            if (directorySegments.Any(s => s.Equals("SPC", StringComparison.OrdinalIgnoreCase) ||
                                           s.Equals("4 SPC", StringComparison.OrdinalIgnoreCase) ||
                                           s.Contains("NSF Music", StringComparison.OrdinalIgnoreCase) ||
                                           s.Contains("VGM Music", StringComparison.OrdinalIgnoreCase) ||
                                           s.Contains("Music Player", StringComparison.OrdinalIgnoreCase) ||
                                           s.Contains("Soundtrack", StringComparison.OrdinalIgnoreCase) ||
                                           s.Contains("Chiptune", StringComparison.OrdinalIgnoreCase) ||
                                           s.Equals("GBS", StringComparison.OrdinalIgnoreCase) ||
                                           s.Equals("HES", StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }

            // Skip EverDrive duplicate playlist / collection sets (Best-Of, Top 100, Franchise, Genre, etc.),
            // subfolder audio/asset packs (FMVDATA, AUDIO, DATA, MD+, MSU-1), BIOS/firmware, and non-native emulator/tool folders
            // Check directorySegments only so playable filenames such as "... + ST BIOS (ST) [h1].sfc" are never dropped.
            return directorySegments.Any(s => s.Contains("Game Series Collections", StringComparison.OrdinalIgnoreCase) ||
                                              s.Contains("Best-Of", StringComparison.OrdinalIgnoreCase) ||
                                              s.Contains("Top 100", StringComparison.OrdinalIgnoreCase) ||
                                              s.Contains("FMVDATA", StringComparison.OrdinalIgnoreCase) ||
                                              s.Contains("AUDIO", StringComparison.OrdinalIgnoreCase) ||
                                              s.Equals("DATA", StringComparison.OrdinalIgnoreCase) ||
                                              s.Contains("BIOS", StringComparison.OrdinalIgnoreCase) ||
                                              s.Contains("Firmware", StringComparison.OrdinalIgnoreCase) ||
                                              s.Contains("Boot ROM", StringComparison.OrdinalIgnoreCase) ||
                                              s.Contains("BootROM", StringComparison.OrdinalIgnoreCase) ||
                                              s.Contains("Boot Image", StringComparison.OrdinalIgnoreCase) ||
                                              s.Contains("System ROM", StringComparison.OrdinalIgnoreCase) ||
                                              s.Contains("System Firmware", StringComparison.OrdinalIgnoreCase) ||
                                              s.Contains("Game Boy Emulator", StringComparison.OrdinalIgnoreCase) ||
                                              s.Equals("Scripts", StringComparison.OrdinalIgnoreCase) ||
                                              s.Contains("Jaguar CD", StringComparison.OrdinalIgnoreCase) ||
                                              s.Equals("InsmEdit", StringComparison.OrdinalIgnoreCase));
        }

        internal static bool ShouldSkipSmdbPathForPlatform(string platformSlug, string smdbPath, string romName = null)
        {
            if (ShouldSkipSmdbPath(smdbPath))
            {
                return true;
            }

            if (string.IsNullOrWhiteSpace(smdbPath))
            {
                return false;
            }

            var slug = (platformSlug ?? string.Empty).ToLowerInvariant();
            var normalizedPath = smdbPath?.Replace('\\', '/') ?? string.Empty;
            var segments = normalizedPath.Split('/', StringSplitOptions.RemoveEmptyEntries);
            var trimmedRom = romName?.Trim() ?? string.Empty;

            bool HasSegment(params string[] needles) =>
                segments.Any(s => needles.Any(n => s.Contains(n, StringComparison.OrdinalIgnoreCase)));

            bool HasExtension(params string[] exts) =>
                exts.Any(ext => normalizedPath.EndsWith(ext, StringComparison.OrdinalIgnoreCase) ||
                                trimmedRom.EndsWith(ext, StringComparison.OrdinalIgnoreCase));

            switch (slug)
            {
                case "snes":
                    return HasSegment("Satellaview", "BS-X", "Sufami Turbo") || HasExtension(".bs", ".st");
                case "satellaview":
                    if (segments.Any(s => s.Equals("Sufami Turbo", StringComparison.OrdinalIgnoreCase)) || HasExtension(".st"))
                    {
                        return true;
                    }

                    return !(HasSegment("BS-X", "Satellaview") || HasExtension(".bs"));
                case "sufamiturbo":
                    if (segments.Any(s => s.Equals("Sufami Turbo", StringComparison.OrdinalIgnoreCase)) || HasExtension(".st"))
                    {
                        return false;
                    }

                    if (HasSegment("BS-X", "Satellaview") || HasExtension(".bs"))
                    {
                        return true;
                    }

                    return !HasSegment("Sufami Turbo");
                case "nes":
                    return HasSegment("Famicom Disk System", "FDS") || HasExtension(".fds");
                case "n64":
                    return HasSegment("64DD") || HasExtension(".ndd");
                case "64dd":
                    return !HasSegment("64DD");
                case "genesis":
                    return HasSegment("32X", "Sega CD", "Mega-CD", "Mega CD", "Master System", "SG-1000", "Game Gear") ||
                           HasExtension(".32x", ".sms", ".gg", ".sg");
                case "sms":
                    return HasSegment("SG-1000", "Game Gear") || HasExtension(".sg", ".gg");
                case "tg16":
                    return HasSegment("SuperGrafx", "PC Engine CD", "TurboGrafx-CD", "CD-ROM") ||
                           HasExtension(".sgx") ||
                           IsSuperGrafxEntry(romName, null, romName, smdbPath);
                case "supergrafx":
                    return !(HasSegment("SuperGrafx") || HasExtension(".sgx"));
                case "gba":
                    return HasSegment("Nintendo Game Boy", "Game Boy &", "Game Boy Color", "Virtual Console") ||
                           HasExtension(".gb", ".gbc");
                case "gb":
                    return HasSegment("GBC Only", "GBC with GB Compatibility", "Black Carts") ||
                           HasExtension(".gbc");
                case "gbc":
                    return HasSegment("GB with GBC", "3 GB ") || HasExtension(".gb");
                case "ngp":
                    if (HasExtension(".ngc"))
                    {
                        return true;
                    }

                    if (HasExtension(".ngp"))
                    {
                        return false;
                    }

                    return !HasSegment("3 NGP", "NGP -");
                case "ngpc":
                    if (HasExtension(".ngc"))
                    {
                        return false;
                    }

                    if (HasExtension(".ngp"))
                    {
                        return true;
                    }

                    return HasSegment("3 NGP", "NGP -");
                case "ws":
                    if (HasExtension(".wsc"))
                    {
                        return true;
                    }

                    if (HasExtension(".ws"))
                    {
                        return false;
                    }

                    return !segments.Skip(1).Any(s => s.Contains("WonderSwan", StringComparison.OrdinalIgnoreCase) &&
                                                       !s.Contains("Color", StringComparison.OrdinalIgnoreCase));
                case "wonderswan":
                    if (HasExtension(".wsc"))
                    {
                        return false;
                    }

                    if (HasExtension(".ws"))
                    {
                        return true;
                    }

                    return segments.Skip(1).Any(s => s.Contains("WonderSwan", StringComparison.OrdinalIgnoreCase) &&
                                                     !s.Contains("Color", StringComparison.OrdinalIgnoreCase));
                case "segacd":
                    // Sega CD 32X titles are intentionally kept as versions inside Sega CD
                    return false;
                default:
                    return false;
            }
        }

        private static bool IsTranslationSmdbSegment(string segment)
        {
            if (string.IsNullOrWhiteSpace(segment))
            {
                return false;
            }

            if (segment.Contains("Translation", StringComparison.OrdinalIgnoreCase) &&
                !segment.Contains("Hack", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            return segment.Contains("T-En", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsRomHackSmdbSegment(string segment)
        {
            if (string.IsNullOrWhiteSpace(segment))
            {
                return false;
            }

            return segment.Contains("Translation", StringComparison.OrdinalIgnoreCase) ||
                   segment.Contains("Hack", StringComparison.OrdinalIgnoreCase) ||
                   segment.Contains("Enhancement", StringComparison.OrdinalIgnoreCase) ||
                   segment.Contains("Color Hack", StringComparison.OrdinalIgnoreCase) ||
                   segment.Contains("Colorization", StringComparison.OrdinalIgnoreCase) ||
                   segment.Contains("(Color)", StringComparison.OrdinalIgnoreCase) ||
                   segment.Contains("[Color]", StringComparison.OrdinalIgnoreCase) ||
                   segment.Contains("MSU-1", StringComparison.OrdinalIgnoreCase) ||
                   segment.Contains("MD+", StringComparison.OrdinalIgnoreCase) ||
                   (segment.Contains("Patch", StringComparison.OrdinalIgnoreCase) &&
                    !segment.Contains("Unpatched", StringComparison.OrdinalIgnoreCase)) ||
                   segment.Contains("Fix", StringComparison.OrdinalIgnoreCase);
        }

        internal static bool TryResolveMsuOrMdPlusFolderTitle(string smdbPath, out string resolvedTitle)
        {
            resolvedTitle = null;
            if (string.IsNullOrWhiteSpace(smdbPath))
            {
                return false;
            }

            var normalizedPath = smdbPath.Replace('\\', '/');
            var pathSegments = normalizedPath.Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (pathSegments.Length < 3)
            {
                return false;
            }

            var directorySegments = pathSegments.Take(pathSegments.Length - 1).ToArray();
            var isMsu1 = false;
            var isMdPlus = false;
            for (var i = 0; i < directorySegments.Length - 1; i++)
            {
                if (directorySegments[i].Contains("MSU-1", StringComparison.OrdinalIgnoreCase))
                {
                    isMsu1 = true;
                }
                else if (directorySegments[i].Contains("MD+", StringComparison.OrdinalIgnoreCase))
                {
                    isMdPlus = true;
                }
            }

            if (!isMsu1 && !isMdPlus)
            {
                return false;
            }

            var parentFolder = directorySegments[^1].Trim();
            if (string.IsNullOrWhiteSpace(parentFolder) ||
                parentFolder.Equals("MSU-1", StringComparison.OrdinalIgnoreCase) ||
                parentFolder.Equals("MD+", StringComparison.OrdinalIgnoreCase) ||
                parentFolder.Equals("3 MegaSD MD+", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            var cleaned = RomParser.CleanIndexPrefix(parentFolder);
            if (string.IsNullOrWhiteSpace(cleaned))
            {
                return false;
            }

            if (isMsu1 && !cleaned.Contains("MSU", StringComparison.OrdinalIgnoreCase))
            {
                cleaned = $"{cleaned} (MSU-1)";
            }
            else if (isMdPlus && !cleaned.Contains("MD+", StringComparison.OrdinalIgnoreCase))
            {
                cleaned = $"{cleaned} (MD+)";
            }

            resolvedTitle = cleaned;
            return true;
        }

        internal static bool IsRetailGameDemoInSmdb(string fileName)
        {
            return !string.IsNullOrWhiteSpace(fileName) &&
                   RegionHelper.IsDedicatedGameDemo(fileName) &&
                   !RegionHelper.IsHomebrewOrAftermarket(fileName) &&
                   !RegionHelper.IsUnlicensed(fileName);
        }

        private static string ClassifyHtgdbCategory(string[] pathSegments, string fileName = null)
        {
            var directorySegments = pathSegments.Take(Math.Max(0, pathSegments.Length - 1)).ToArray();

            if (pathSegments.Any(s => s.Contains("Tools & Service", StringComparison.OrdinalIgnoreCase) ||
                                      s.Contains("Tools & Test", StringComparison.OrdinalIgnoreCase) ||
                                      s.Contains("Service Test", StringComparison.OrdinalIgnoreCase) ||
                                      s.Contains("Test Carts", StringComparison.OrdinalIgnoreCase) ||
                                      s.Equals("Utilities", StringComparison.OrdinalIgnoreCase) ||
                                      s.Equals("Utility", StringComparison.OrdinalIgnoreCase) ||
                                      s.Equals("Diagnostics", StringComparison.OrdinalIgnoreCase)))
            {
                return "Utilities";
            }

            if (pathSegments.Any(IsTranslationSmdbSegment))
            {
                return "Translations";
            }

            if (pathSegments.Any(IsRomHackSmdbSegment))
            {
                return "ROM Hacks";
            }

            if (directorySegments.Any(s => s.Contains("Demos & Intros", StringComparison.OrdinalIgnoreCase) ||
                                           s.Equals("Demos", StringComparison.OrdinalIgnoreCase)))
            {
                if (IsRetailGameDemoInSmdb(fileName))
                {
                    return "HTGDB";
                }

                return RegionHelper.IsAftermarket(fileName) ? "Aftermarket" : "Homebrew";
            }

            if (pathSegments.Any(s => s.Contains("Aftermarket", StringComparison.OrdinalIgnoreCase)))
            {
                return "Aftermarket";
            }

            if (pathSegments.Any(s => s.Contains("Homebrew", StringComparison.OrdinalIgnoreCase) ||
                                      s.Contains("Atari ST Port", StringComparison.OrdinalIgnoreCase)))
            {
                return "Homebrew";
            }

            if (pathSegments.Any(s => s.Contains("Unlicensed", StringComparison.OrdinalIgnoreCase) ||
                                      s.Contains("Pirate", StringComparison.OrdinalIgnoreCase) ||
                                      s.Contains("Bootleg", StringComparison.OrdinalIgnoreCase)))
            {
                return "Unlicensed";
            }

            return "HTGDB";
        }

        private List<GameCatalogEntry> ParseHtgdbContent(
            PlatformCatalogEntry platform,
            string smdbContent,
            Dictionary<string, ReleaseDateInfo> releaseYearLookup,
            HashSet<string> seenNames,
            bool forceRefresh = false,
            HashSet<string> seenHashes = null)
        {
            var results = new List<GameCatalogEntry>();
            var datEntries = new List<DatEntry>();
            var seenCacheHashes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var lines = smdbContent.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            var slug = (platform?.Slug ?? string.Empty).Trim().ToLowerInvariant();
            var isOpticalPlatform = PlatformRegistry.Default.IsOpticalRedump(slug);

            if (isOpticalPlatform)
            {
                var groups = new Dictionary<string, List<(string RawName, string FileName, string SmdbPath, string[] PathSegments, int TrackNum, string Sha256, string Sha1, string Md5, string Crc32, long Size)>>(StringComparer.OrdinalIgnoreCase);
                var groupOrder = new List<string>();

                foreach (var line in lines)
                {
                    var parts = line.Split('\t');
                    if (parts.Length < 2)
                    {
                        continue;
                    }

                    var sha256 = parts[0].Trim().ToLowerInvariant();
                    var smdbPath = parts[1].Trim();
                    var sha1 = parts.Length > 2 ? parts[2].Trim().ToLowerInvariant() : string.Empty;
                    var md5 = parts.Length > 3 ? parts[3].Trim().ToLowerInvariant() : string.Empty;
                    var crc32 = parts.Length > 4 ? parts[4].Trim().ToLowerInvariant() : string.Empty;
                    var size = parts.Length > 5 && long.TryParse(parts[5].Trim(), out var parsedSize) && parsedSize > 0 ? parsedSize : 0L;

                    var normalizedSmdbPath = smdbPath.Replace('\\', '/');
                    var pathSegments = normalizedSmdbPath.Split('/', StringSplitOptions.RemoveEmptyEntries);
                    var fileName = Path.GetFileName(normalizedSmdbPath);
                    var fileExt = Path.GetExtension(fileName);

                    if (string.IsNullOrWhiteSpace(fileName) ||
                        ShouldSkipSmdbPathForPlatform(platform?.Slug, normalizedSmdbPath, fileName) ||
                        (!string.IsNullOrWhiteSpace(fileExt) &&
                         (NonRomOrAudioExtensions.Contains(fileExt) ||
                          fileExt.Equals(".cue", StringComparison.OrdinalIgnoreCase) ||
                          fileExt.Equals(".gdi", StringComparison.OrdinalIgnoreCase) ||
                          fileExt.Equals(".ccd", StringComparison.OrdinalIgnoreCase) ||
                          fileExt.Equals(".mds", StringComparison.OrdinalIgnoreCase))) ||
                        RegionHelper.IsBios(fileName) ||
                        RegionHelper.IsBios(smdbPath))
                    {
                        continue;
                    }

                    var trackMatch = AnyTrackNumberRegex.Match(fileName);
                    var trackNum = trackMatch.Success && int.TryParse(trackMatch.Groups["num"].Value, out var parsedTrackNum)
                        ? parsedTrackNum
                        : 0;

                    var baseStem = StripKnownRomExtension(fileName);
                    var rawName = StripTrackTagRegex.Replace(baseStem, string.Empty).Trim();
                    rawName = RomParser.CleanIndexPrefix(rawName);
                    if (string.IsNullOrWhiteSpace(rawName) && pathSegments.Length >= 2)
                    {
                        rawName = RomParser.CleanIndexPrefix(pathSegments[^2].Trim());
                    }

                    if (string.IsNullOrWhiteSpace(rawName) ||
                        RegionHelper.IsBios(rawName) ||
                        !IsValidGameTitle(rawName))
                    {
                        continue;
                    }

                    var parentDirKey = pathSegments.Length >= 2
                        ? string.Join("/", pathSegments.Take(pathSegments.Length - 1))
                        : string.Empty;
                    var groupKey = $"{parentDirKey}|{rawName}";
                    if (!groups.TryGetValue(groupKey, out var groupList))
                    {
                        groupList = new List<(string, string, string, string[], int, string, string, string, string, long)>();
                        groups[groupKey] = groupList;
                        groupOrder.Add(groupKey);
                    }

                    groupList.Add((rawName, fileName, smdbPath, pathSegments, trackNum, sha256, sha1, md5, crc32, size));
                }

                foreach (var groupKey in groupOrder)
                {
                    var groupRows = groups[groupKey];
                    var selectedRows = new List<(string RawName, string FileName, string SmdbPath, string[] PathSegments, int TrackNum, string Sha256, string Sha1, string Md5, string Crc32, long Size)>();

                    var mergedRows = groupRows.Where(r => r.TrackNum == 0).ToList();
                    var trackRows = groupRows.Where(r => r.TrackNum >= 1).ToList();
                    selectedRows.AddRange(mergedRows);

                    if (trackRows.Count > 0)
                    {
                        if (slug is "tgcd" or "pcfx")
                        {
                            var track2 = trackRows.Where(r => r.TrackNum == 2).ToList();
                            if (track2.Count > 0)
                            {
                                selectedRows.AddRange(track2);
                            }
                            else
                            {
                                var track1 = trackRows.Where(r => r.TrackNum == 1).ToList();
                                selectedRows.AddRange(track1.Count > 0 ? track1 : new[] { trackRows.OrderBy(r => r.TrackNum).First() });
                            }
                        }
                        else if (slug == "dreamcast")
                        {
                            var dcTracks = trackRows.Where(r => r.TrackNum == 3 || r.TrackNum == 1).ToList();
                            selectedRows.AddRange(dcTracks.Count > 0 ? dcTracks : new[] { trackRows.OrderBy(r => r.TrackNum).First() });
                        }
                        else
                        {
                            var primaryTracks = trackRows.Where(r => r.TrackNum == 1 || r.TrackNum == 2).ToList();
                            selectedRows.AddRange(primaryTracks.Count > 0 ? primaryTracks : new[] { trackRows.OrderBy(r => r.TrackNum).First() });
                        }
                    }

                    foreach (var row in selectedRows)
                    {
                        if (!HasSeenHash(seenCacheHashes, row.Sha256, row.Sha1, row.Md5, row.Crc32))
                        {
                            RegisterHashes(seenCacheHashes, row.Sha256, row.Sha1, row.Md5, row.Crc32);
                            datEntries.Add(new DatEntry
                            {
                                GameName = row.RawName,
                                RomName = row.FileName,
                                SmdbPath = row.SmdbPath,
                                Size = row.Size,
                                Sha256 = row.Sha256,
                                Sha1 = row.Sha1,
                                Md5 = row.Md5,
                                Crc32 = row.Crc32
                            });
                        }
                    }

                    if (selectedRows.Count == 0)
                    {
                        continue;
                    }

                    var preferredRow = selectedRows.FirstOrDefault(r => r.TrackNum == 0);
                    if (string.IsNullOrWhiteSpace(preferredRow.RawName))
                    {
                        var preferredTrackNum = slug is "tgcd" or "pcfx" ? 2 : (slug == "dreamcast" ? 3 : 1);
                        preferredRow = selectedRows.FirstOrDefault(r => r.TrackNum == preferredTrackNum);
                    }

                    if (string.IsNullOrWhiteSpace(preferredRow.RawName))
                    {
                        preferredRow = selectedRows[0];
                    }

                    if (HasSeenHash(seenHashes, preferredRow.Sha256, preferredRow.Sha1, preferredRow.Md5, preferredRow.Crc32))
                    {
                        var preferredTrackNum = slug is "tgcd" or "pcfx" ? 2 : (slug == "dreamcast" ? 3 : 1);
                        var unseenFallback = groupRows
                            .Where(r => !HasSeenHash(seenHashes, r.Sha256, r.Sha1, r.Md5, r.Crc32))
                            .OrderBy(r => r.TrackNum == preferredTrackNum ? 0 : (r.TrackNum == 2 ? 1 : 2))
                            .ThenBy(r => r.TrackNum == 0 ? int.MaxValue : r.TrackNum)
                            .FirstOrDefault();
                        if (!string.IsNullOrWhiteSpace(unseenFallback.RawName))
                        {
                            preferredRow = unseenFallback;
                        }
                    }

                    if (HasSeenHash(seenHashes, preferredRow.Sha256, preferredRow.Sha1, preferredRow.Md5, preferredRow.Crc32) ||
                        !seenNames.Add(preferredRow.RawName))
                    {
                        continue;
                    }

                    RegisterHashes(seenHashes, preferredRow.Sha256, preferredRow.Sha1, preferredRow.Md5, preferredRow.Crc32);

                    var smdbDateInfo = ResolveReleaseDateInfo(releaseYearLookup, preferredRow.Crc32, preferredRow.RawName);
                    var year = smdbDateInfo?.Year ?? platform.ReleaseYear;
                    var releaseDate = smdbDateInfo?.ReleaseDate;
                    var smdbCategory = ClassifyHtgdbCategory(preferredRow.PathSegments, preferredRow.FileName);
                    var effectiveVerificationSource = string.IsNullOrWhiteSpace(preferredRow.SmdbPath)
                        ? smdbCategory
                        : $"{smdbCategory} | {preferredRow.SmdbPath}";
                    var entry = CreateCatalogEntryFromNoIntroName(platform, preferredRow.RawName, year, effectiveVerificationSource, customReleaseDate: releaseDate);
                    if (entry != null)
                    {
                        entry.ExpectedSha256 = preferredRow.Sha256;
                        entry.ExpectedSha1 = preferredRow.Sha1;
                        entry.ExpectedMd5 = preferredRow.Md5;
                        entry.ExpectedCrc32 = preferredRow.Crc32;
                        results.Add(entry);
                    }
                }
            }
            else
            {
                foreach (var line in lines)
                {
                    var parts = line.Split('\t');
                    if (parts.Length < 2)
                    {
                        continue;
                    }

                    var sha256 = parts[0].Trim().ToLowerInvariant();
                    var smdbPath = parts[1].Trim();
                    var sha1 = parts.Length > 2 ? parts[2].Trim().ToLowerInvariant() : string.Empty;
                    var md5 = parts.Length > 3 ? parts[3].Trim().ToLowerInvariant() : string.Empty;
                    var crc32 = parts.Length > 4 ? parts[4].Trim().ToLowerInvariant() : string.Empty;
                    var size = parts.Length > 5 && long.TryParse(parts[5].Trim(), out var parsedSize) && parsedSize > 0 ? parsedSize : 0L;

                    var normalizedSmdbPath = smdbPath.Replace('\\', '/');
                    var pathSegments = normalizedSmdbPath.Split('/', StringSplitOptions.RemoveEmptyEntries);

                    var fileName = Path.GetFileName(normalizedSmdbPath);

                    if (ShouldSkipSmdbPathForPlatform(platform?.Slug, normalizedSmdbPath, fileName))
                    {
                        continue;
                    }

                    if (!TryNormalizeDatEntryTitle(
                        platform,
                        blockOrGameName: null,
                        romName: fileName,
                        smdbPath: smdbPath,
                        explicitRegion: null,
                        sourceLabel: null,
                        isHackOrHomebrewFeed: false,
                        allowProseOverride: false,
                        rejectSecondaryTracks: true,
                        appendEncryptedTag: false,
                        out var rawName,
                        allowBadDumpTags: true))
                    {
                        continue;
                    }

                    if (TryResolveMsuOrMdPlusFolderTitle(normalizedSmdbPath, out var folderTitle) &&
                        IsValidGameTitle(folderTitle, allowBadDumpTags: true))
                    {
                        rawName = folderTitle;
                    }

                    if (!HasSeenHash(seenCacheHashes, sha256, sha1, md5, crc32))
                    {
                        RegisterHashes(seenCacheHashes, sha256, sha1, md5, crc32);
                        datEntries.Add(new DatEntry
                        {
                            GameName = rawName,
                            RomName = fileName,
                            SmdbPath = smdbPath,
                            Size = size,
                            Sha256 = sha256,
                            Sha1 = sha1,
                            Md5 = md5,
                            Crc32 = crc32
                        });
                    }

                    if (HasSeenHash(seenHashes, sha256, sha1, md5, crc32) || !seenNames.Add(rawName))
                    {
                        continue;
                    }

                    RegisterHashes(seenHashes, sha256, sha1, md5, crc32);

                    var smdbDateInfo = ResolveReleaseDateInfo(releaseYearLookup, crc32, rawName);
                    var year = smdbDateInfo?.Year ?? platform.ReleaseYear;
                    var releaseDate = smdbDateInfo?.ReleaseDate;

                    var smdbCategory = ClassifyHtgdbCategory(pathSegments, fileName);
                    var effectiveVerificationSource = string.IsNullOrWhiteSpace(smdbPath) ? smdbCategory : $"{smdbCategory} | {smdbPath}";
                    var entry = CreateCatalogEntryFromNoIntroName(platform, rawName, year, effectiveVerificationSource, customReleaseDate: releaseDate, allowBadDumpTags: true);
                    if (entry != null)
                    {
                        entry.ExpectedSha256 = sha256;
                        entry.ExpectedSha1 = sha1;
                        entry.ExpectedMd5 = md5;
                        entry.ExpectedCrc32 = crc32;
                        results.Add(entry);
                    }
                }
            }

            if (datEntries.Count > 0 && _datCacheService != null)
            {
                try
                {
                    var catalogName = $"{platform.LibretroSystemName} (HTGDB)";
                    var existing = _datCacheService.GetAllDatFiles();
                    if (forceRefresh || existing == null || !existing.Any(d => string.Equals(d.Name, catalogName, StringComparison.OrdinalIgnoreCase)))
                    {
                        _datCacheService.Insert(
                            new DatFile
                            {
                                Name = catalogName,
                                Description = platform.Slug,
                                Category = "HTGDB",
                                CreatedAt = DateTime.UtcNow
                            },
                            datEntries);
                    }
                }
                catch (Exception ex)
                {
                    _logger?.Trace(ex, "Unable to cache remote HTGDB entries for {0}", platform?.Name);
                }
            }

            return results;
        }

        private List<GameCatalogEntry> ParseNswdbXmlContent(
            PlatformCatalogEntry platform,
            string xmlContent,
            HashSet<string> seenNames,
            bool forceRefresh = false,
            HashSet<string> seenHashes = null)
        {
            var results = new List<GameCatalogEntry>();
            var datEntries = new List<DatEntry>();
            var seenCacheHashes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            try
            {
                var doc = XDocument.Parse(xmlContent);
                foreach (var releaseEl in doc.Descendants("release"))
                {
                    var name = releaseEl.Element("name")?.Value?.Trim();
                    var releaseName = releaseEl.Element("releasename")?.Value?.Trim() ?? releaseEl.Element("filename")?.Value?.Trim();

                    if (string.IsNullOrWhiteSpace(name) || !IsValidGameTitle(name))
                    {
                        var resolvedTitle = CleanSceneReleaseTitle(releaseName);
                        if (!string.IsNullOrWhiteSpace(resolvedTitle) && IsValidGameTitle(resolvedTitle))
                        {
                            name = resolvedTitle;
                        }
                    }

                    if (string.IsNullOrWhiteSpace(name) || !IsValidGameTitle(name))
                    {
                        continue;
                    }

                    var region = releaseEl.Element("region")?.Value?.Trim();
                    var languages = releaseEl.Element("languages")?.Value?.Trim();
                    var serial = releaseEl.Element("serial")?.Value?.Trim();
                    var releaseType = releaseEl.Element("type")?.Value?.Trim();
                    var rawTitleId = releaseEl.Element("titleid")?.Value?.Trim();
                    var gameId = rawTitleId ?? serial;
                    var normalizedCrc = DatEntryHashHelper.NormalizeHash(releaseEl.Element("imgcrc")?.Value, isCrc32: true);
                    var revision = releaseEl.Element("revision")?.Value?.Trim();

                    var isDlc = string.Equals(releaseType, "3", StringComparison.OrdinalIgnoreCase);
                    var isUpdate = string.Equals(releaseType, "2", StringComparison.OrdinalIgnoreCase);

                    if (isDlc || isUpdate)
                    {
                        name = Regex.Replace(name, @"\s*(?:\*DLC\*|\[DLC\]|\*Update\*|\[Update\])\s*", " ", RegexOptions.IgnoreCase).Trim();
                    }

                    var isExplicitEshop = string.Equals(releaseType, "4", StringComparison.OrdinalIgnoreCase) ||
                                          (!string.IsNullOrWhiteSpace(serial) && serial.StartsWith("LA-N-", StringComparison.OrdinalIgnoreCase)) ||
                                          (!string.IsNullOrWhiteSpace(releaseName) && releaseName.Contains("eShop", StringComparison.OrdinalIgnoreCase));
                    var isExplicitCart = string.Equals(releaseType, "1", StringComparison.OrdinalIgnoreCase) ||
                                         (!string.IsNullOrWhiteSpace(serial) && serial.StartsWith("LA-H-", StringComparison.OrdinalIgnoreCase));

                    var isSwitchEshopPlatform = string.Equals(platform?.Slug, "switcheshop", StringComparison.OrdinalIgnoreCase);
                    if (isDlc || isUpdate)
                    {
                        if (isSwitchEshopPlatform && isExplicitCart)
                        {
                            continue;
                        }

                        if (!isSwitchEshopPlatform && isExplicitEshop)
                        {
                            continue;
                        }
                    }
                    else
                    {
                        if (isSwitchEshopPlatform && !isExplicitEshop)
                        {
                            continue;
                        }

                        if (!isSwitchEshopPlatform && isExplicitEshop)
                        {
                            continue;
                        }
                    }

                    var explicitXmlRegion = string.IsNullOrWhiteSpace(region) ? null : region;
                    var regionLabel = ResolveCatalogRegionLabel(region, languages, gameId, name);

                    var revSuffix = !string.IsNullOrWhiteSpace(revision) && revision != "0" && revision != "000"
                        ? $" (Rev {revision})"
                        : string.Empty;
                    var baseWithRegion = EnsureGeographicRegionTag(name, name, string.IsNullOrWhiteSpace(explicitXmlRegion) ? null : regionLabel);
                    var noIntroName = !string.IsNullOrEmpty(revSuffix) && !baseWithRegion.Contains("(Rev ", StringComparison.OrdinalIgnoreCase)
                        ? $"{baseWithRegion}{revSuffix}"
                        : baseWithRegion;

                    if (isDlc && !UpdateTagRegex.IsMatch(noIntroName))
                    {
                        noIntroName = $"{noIntroName} (DLC)";
                    }
                    else if (isUpdate && !PatchUpdateTagRegex.IsMatch(noIntroName))
                    {
                        noIntroName = $"{noIntroName} (Update)";
                    }

                    if (normalizedCrc != null && !HasSeenHash(seenCacheHashes, null, null, null, normalizedCrc))
                    {
                        RegisterHashes(seenCacheHashes, null, null, null, normalizedCrc);
                        datEntries.Add(new DatEntry
                        {
                            GameName = noIntroName,
                            RomName = isSwitchEshopPlatform ? $"{noIntroName}.nsp" : $"{noIntroName}.xci",
                            Crc32 = normalizedCrc,
                            Region = explicitXmlRegion ?? regionLabel
                        });
                    }

                    if (!IsValidCrc32(normalizedCrc) ||
                        HasSeenHash(seenHashes, null, null, null, normalizedCrc) ||
                        !seenNames.Add(noIntroName))
                    {
                        continue;
                    }

                    RegisterHashes(seenHashes, null, null, null, normalizedCrc);

                    var entry = CreateCatalogEntryFromNoIntroName(
                        platform,
                        noIntroName,
                        platform.ReleaseYear,
                        "NSWDB Switch Catalog",
                        explicitDatRegion: explicitXmlRegion);
                    if (entry != null)
                    {
                        entry.ExpectedCrc32 = normalizedCrc;
                        entry.TitleId = !string.IsNullOrWhiteSpace(rawTitleId) ? rawTitleId : gameId;
                        results.Add(entry);
                    }
                }

                if (datEntries.Count > 0 && _datCacheService != null)
                {
                    var catalogName = $"{platform.Name} (NSWDB)";
                    var existing = _datCacheService.GetAllDatFiles();
                    var existingFile = existing?.FirstOrDefault(d => string.Equals(d.Name, catalogName, StringComparison.OrdinalIgnoreCase));
                    if (forceRefresh || existingFile == null || !string.Equals(existingFile.Version, "v3", StringComparison.OrdinalIgnoreCase))
                    {
                        _datCacheService.Insert(
                            new DatFile
                            {
                                Name = catalogName,
                                Description = platform.Slug,
                                Version = "v3",
                                Category = "NSWDB",
                                CreatedAt = DateTime.UtcNow
                            },
                            datEntries);
                    }
                }
            }
            catch (Exception ex)
            {
                _logger?.Warn(ex, "Unable to parse NSWDB XML catalog for {0}", platform.Name);
            }

            return results;
        }

        public static string GetIndieHandheldCatalogUrl(string slug)
        {
            return slug?.ToLowerInvariant() switch
            {
                "arduboy" => "https://arduboy.ried.cl/repo.json",
                _ => null
            };
        }

        public List<GameCatalogEntry> ParseArduboyRepoJsonContent(
            PlatformCatalogEntry platform,
            string jsonContent,
            HashSet<string> seenNames)
        {
            var results = new List<GameCatalogEntry>();

            if (platform == null || string.IsNullOrWhiteSpace(jsonContent))
            {
                return results;
            }

            try
            {
                var root = Newtonsoft.Json.Linq.JObject.Parse(jsonContent);
                if (root["items"] is not Newtonsoft.Json.Linq.JArray items)
                {
                    return results;
                }

                foreach (var item in items.OfType<Newtonsoft.Json.Linq.JObject>())
                {
                    var title = ((string)item["title"])?.Trim();
                    if (string.IsNullOrWhiteSpace(title) || !IsValidGameTitle(title))
                    {
                        continue;
                    }

                    var formattedName = title.Contains('(') ? title : $"{title} (World)";
                    if (seenNames != null && !seenNames.Add(formattedName))
                    {
                        continue;
                    }

                    var releaseYear = platform.ReleaseYear;
                    var dateString = ((string)item["date"])?.Trim();
                    if (!string.IsNullOrWhiteSpace(dateString) &&
                        DateTime.TryParse(dateString, out var parsedDate) &&
                        parsedDate.Year >= 2010 &&
                        parsedDate.Year <= 2035)
                    {
                        releaseYear = parsedDate.Year;
                    }

                    var entry = CreateCatalogEntryFromNoIntroName(platform, formattedName, releaseYear, "Arduboy Community Repo");
                    if (entry == null)
                    {
                        continue;
                    }

                    var description = ((string)item["description"])?.Trim();
                    if (!string.IsNullOrWhiteSpace(description))
                    {
                        entry.Overview = description;
                    }

                    var banner = ((string)item["banner"])?.Trim();
                    if (!string.IsNullOrWhiteSpace(banner) &&
                        banner.StartsWith("https://", StringComparison.OrdinalIgnoreCase) &&
                        string.IsNullOrWhiteSpace(entry.PosterUrl))
                    {
                        entry.PosterUrl = banner;
                    }

                    results.Add(entry);
                }
            }
            catch (Exception ex)
            {
                _logger?.Debug(ex, "Failed to parse Arduboy repository JSON for {0}", platform.Name);
            }

            return results;
        }

        private static string BuildTitleRegionVersionKey(GameCatalogEntry entry)
        {
            var cleanTitle = Parser.Parser.CleanSeriesTitle(entry?.Title ?? string.Empty);
            var version = string.IsNullOrWhiteSpace(entry?.RevisionTag) ? "Retail (v1.0)" : entry.RevisionTag.Trim();
            return $"{cleanTitle}|{entry?.RegionNumber ?? 0}|{version}";
        }

        public static string GetMameSoftwareListUrl(string slug)
        {
            return slug?.ToLowerInvariant() switch
            {
                "satellaview" => "https://raw.githubusercontent.com/mamedev/mame/master/hash/snes_bspack.xml",
                "sufamiturbo" => "https://raw.githubusercontent.com/mamedev/mame/master/hash/snes_strom.xml",
                "n64dd" => "https://raw.githubusercontent.com/mamedev/mame/master/hash/n64dd.xml",
                "ereader" => "https://raw.githubusercontent.com/mamedev/mame/master/hash/gba_ereader.xml",
                "pico" => "https://raw.githubusercontent.com/mamedev/mame/master/hash/pico.xml",
                "supergrafx" => "https://raw.githubusercontent.com/mamedev/mame/master/hash/sgx.xml",
                "gamecom" => "https://raw.githubusercontent.com/mamedev/mame/master/hash/gamecom.xml",
                "supervision" => "https://raw.githubusercontent.com/mamedev/mame/master/hash/svision.xml",
                "megaduck" => "https://raw.githubusercontent.com/mamedev/mame/master/hash/megaduck.xml",
                "gamate" => "https://raw.githubusercontent.com/mamedev/mame/master/hash/gamate.xml",
                "neogeo" => "https://raw.githubusercontent.com/mamedev/mame/master/hash/neogeo.xml",
                "gx4000" => "https://raw.githubusercontent.com/mamedev/mame/master/hash/gx4000.xml",
                "adventurevision" => "https://raw.githubusercontent.com/mamedev/mame/master/hash/advision.xml",
                "arcadia2001" => "https://raw.githubusercontent.com/mamedev/mame/master/hash/arcadia.xml",
                "atari2600" => "https://raw.githubusercontent.com/mamedev/mame/master/hash/a2600.xml",
                "atari5200" => "https://raw.githubusercontent.com/mamedev/mame/master/hash/a5200.xml",
                "atari7800" => "https://raw.githubusercontent.com/mamedev/mame/master/hash/a7800.xml",
                "cdi" => "https://raw.githubusercontent.com/mamedev/mame/master/hash/cdi.xml",
                "channelf" => "https://raw.githubusercontent.com/mamedev/mame/master/hash/channelf.xml",
                "colecovision" => "https://raw.githubusercontent.com/mamedev/mame/master/hash/coleco.xml",
                "creativision" => "https://raw.githubusercontent.com/mamedev/mame/master/hash/crvision.xml",
                "gamemaster" => "https://raw.githubusercontent.com/mamedev/mame/master/hash/gmaster.xml",
                "gg" => "https://raw.githubusercontent.com/mamedev/mame/master/hash/gamegear.xml",
                "gp32" => "https://raw.githubusercontent.com/mamedev/mame/master/hash/gp32.xml",
                "intellivision" => "https://raw.githubusercontent.com/mamedev/mame/master/hash/intv.xml",
                "jaguar" => "https://raw.githubusercontent.com/mamedev/mame/master/hash/jaguar.xml",
                "loopy" => "https://raw.githubusercontent.com/mamedev/mame/master/hash/casloopy.xml",
                "lynx" => "https://raw.githubusercontent.com/mamedev/mame/master/hash/lynx.xml",
                "ngp" => "https://raw.githubusercontent.com/mamedev/mame/master/hash/ngp.xml",
                "ngpc" => "https://raw.githubusercontent.com/mamedev/mame/master/hash/ngpc.xml",
                "pocketchallengev2" => "https://raw.githubusercontent.com/mamedev/mame/master/hash/pockchalv2.xml",
                "pokemonmini" => "https://raw.githubusercontent.com/mamedev/mame/master/hash/pokemini.xml",
                "pv1000" => "https://raw.githubusercontent.com/mamedev/mame/master/hash/pv1000.xml",
                "scv" => "https://raw.githubusercontent.com/mamedev/mame/master/hash/scv.xml",
                "sg1000" => "https://raw.githubusercontent.com/mamedev/mame/master/hash/sg1000.xml",
                "sms" => "https://raw.githubusercontent.com/mamedev/mame/master/hash/sms.xml",
                "studio2" => "https://raw.githubusercontent.com/mamedev/mame/master/hash/studio2.xml",
                "superacan" => "https://raw.githubusercontent.com/mamedev/mame/master/hash/supracan.xml",
                "tg16" => "https://raw.githubusercontent.com/mamedev/mame/master/hash/pce.xml",
                "vb" or "virtualboy" => "https://raw.githubusercontent.com/mamedev/mame/master/hash/vboy.xml",
                "vc4000" => "https://raw.githubusercontent.com/mamedev/mame/master/hash/vc4000.xml",
                "vectrex" => "https://raw.githubusercontent.com/mamedev/mame/master/hash/vectrex.xml",
                "videopacplus" => "https://raw.githubusercontent.com/mamedev/mame/master/hash/videopac.xml",
                "vsmile" => "https://raw.githubusercontent.com/mamedev/mame/master/hash/vsmile_cart.xml",
                "wonderswan" => "https://raw.githubusercontent.com/mamedev/mame/master/hash/wscolor.xml",
                "ws" => "https://raw.githubusercontent.com/mamedev/mame/master/hash/wswan.xml",
                _ => null
            };
        }

        public List<GameCatalogEntry> ParseMameSoftwareListXmlContent(
            PlatformCatalogEntry platform,
            string xmlContent,
            HashSet<string> seenNames,
            bool forceRefresh = false,
            HashSet<string> seenHashes = null,
            HashSet<string> existingSeenNames = null,
            HashSet<string> existingSeenHashes = null)
        {
            var results = new List<GameCatalogEntry>();
            if (platform == null || string.IsNullOrWhiteSpace(xmlContent))
            {
                return results;
            }

            try
            {
                var settings = new XmlReaderSettings
                {
                    DtdProcessing = DtdProcessing.Ignore,
                    IgnoreComments = true,
                    IgnoreWhitespace = true
                };

                var datEntries = new List<DatEntry>();
                using var stringReader = new StringReader(xmlContent);
                using var xmlReader = XmlReader.Create(stringReader, settings);

                while (xmlReader.Read())
                {
                    if (xmlReader.NodeType != XmlNodeType.Element ||
                        !string.Equals(xmlReader.Name, "software", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    using var subtree = xmlReader.ReadSubtree();
                    var softwareDoc = XDocument.Load(subtree);
                    var root = softwareDoc.Root;
                    if (root == null)
                    {
                        continue;
                    }

                    var description = root.Element("description")?.Value?.Trim();
                    if (string.IsNullOrWhiteSpace(description) ||
                        !IsValidGameTitle(description))
                    {
                        continue;
                    }

                    var yearStr = root.Element("year")?.Value?.Trim();
                    var releaseYear = int.TryParse(yearStr, out var parsedYear) && parsedYear >= 1970 && parsedYear <= 2035
                        ? parsedYear
                        : platform.ReleaseYear;

                    string primaryRomName = null;
                    string primaryCrc = null;
                    string primarySha1 = null;
                    long primarySize = 0;

                    foreach (var romElem in root.Descendants("rom"))
                    {
                        var romName = romElem.Attribute("name")?.Value?.Trim();
                        var crc = romElem.Attribute("crc")?.Value?.Trim()?.ToLowerInvariant();
                        var sha1 = romElem.Attribute("sha1")?.Value?.Trim()?.ToLowerInvariant();
                        var sizeStr = romElem.Attribute("size")?.Value?.Trim();
                        var size = long.TryParse(sizeStr, out var parsedSize) ? parsedSize : 0;

                        if (string.IsNullOrWhiteSpace(crc) && string.IsNullOrWhiteSpace(sha1))
                        {
                            continue;
                        }

                        if (primaryCrc == null && primarySha1 == null)
                        {
                            primaryRomName = romName;
                            primaryCrc = crc;
                            primarySha1 = sha1;
                            primarySize = size;
                        }

                        datEntries.Add(new DatEntry
                        {
                            GameName = description,
                            RomName = romName ?? description,
                            Size = size,
                            Crc32 = crc,
                            Sha1 = sha1
                        });
                    }

                    if ((existingSeenHashes != null &&
                         ((!string.IsNullOrWhiteSpace(primarySha1) && existingSeenHashes.Contains("sha1:" + primarySha1)) ||
                          (!string.IsNullOrWhiteSpace(primaryCrc) && existingSeenHashes.Contains("crc:" + primaryCrc)))) ||
                        (seenHashes != null &&
                         ((!string.IsNullOrWhiteSpace(primarySha1) && !seenHashes.Add("sha1:" + primarySha1)) ||
                          (!string.IsNullOrWhiteSpace(primaryCrc) && !seenHashes.Add("crc:" + primaryCrc)))))
                    {
                        continue;
                    }

                    var normKey = description.ToUpperInvariant();
                    if ((existingSeenNames != null && existingSeenNames.Contains(normKey)) ||
                        (seenNames != null && !seenNames.Add(normKey)))
                    {
                        continue;
                    }

                    var entry = CreateCatalogEntryFromNoIntroName(platform, description, releaseYear, "MAME Software List");
                    if (entry == null)
                    {
                        continue;
                    }

                    entry.ExpectedCrc32 = primaryCrc;
                    entry.ExpectedSha1 = primarySha1;
                    if (!string.IsNullOrWhiteSpace(primaryRomName))
                    {
                        entry.NoIntroName = Path.GetFileNameWithoutExtension(primaryRomName);
                    }

                    results.Add(entry);
                }

                if (datEntries.Count > 0 && _datCacheService != null)
                {
                    var catalogName = $"{platform.Name} (MAME Software List)";
                    var existing = _datCacheService.GetAllDatFiles();
                    if (forceRefresh || existing == null || !existing.Any(d => string.Equals(d.Name, catalogName, StringComparison.OrdinalIgnoreCase)))
                    {
                        _datCacheService.Insert(
                            new DatFile
                            {
                                Name = catalogName,
                                Description = platform.Slug,
                                Category = "MAME Software List",
                                CreatedAt = DateTime.UtcNow
                            },
                            datEntries);
                    }
                }
            }
            catch (Exception ex)
            {
                _logger?.Debug(ex, "Unable to parse MAME Software List XML for {0}", platform.Name);
            }

            return results;
        }

        public static string GetNoPayStationTsvUrl(string slug)
        {
            return slug?.ToLowerInvariant() switch
            {
                "psvita" => "https://nopaystation.com/tsv/PSV_GAMES.tsv",
                "ps3" or "ps3psn" => "https://nopaystation.com/tsv/PS3_GAMES.tsv",
                "psp" or "psppsn" => "https://nopaystation.com/tsv/PSP_GAMES.tsv",
                "ps1" => "https://nopaystation.com/tsv/PSX_GAMES.tsv",
                _ => null
            };
        }

        public static List<(string Url, string FeedKind)> GetNoPayStationTsvFeeds(string slug)
        {
            return slug?.ToLowerInvariant() switch
            {
                "psvita" => new List<(string, string)>
                {
                    ("https://nopaystation.com/tsv/PSV_GAMES.tsv", "Game"),
                    ("https://nopaystation.com/tsv/PSV_DLCS.tsv", "DLC"),
                    ("https://nopaystation.com/tsv/PSV_UPDATES.tsv", "Update"),
                    ("https://nopaystation.com/tsv/PSV_THEMES.tsv", "Theme"),
                    ("https://nopaystation.com/tsv/PSV_DEMOS.tsv", "Demo")
                },
                "psppsn" => new List<(string, string)>
                {
                    ("https://nopaystation.com/tsv/PSP_GAMES.tsv", "Game"),
                    ("https://nopaystation.com/tsv/PSP_DLCS.tsv", "DLC"),
                    ("https://nopaystation.com/tsv/PSP_UPDATES.tsv", "Update"),
                    ("https://nopaystation.com/tsv/PSP_THEMES.tsv", "Theme"),
                    ("https://nopaystation.com/tsv/PSP_DEMOS.tsv", "Demo")
                },
                "psp" => new List<(string, string)>
                {
                    ("https://nopaystation.com/tsv/PSP_DLCS.tsv", "DLC"),
                    ("https://nopaystation.com/tsv/PSP_UPDATES.tsv", "Update"),
                    ("https://nopaystation.com/tsv/PSP_THEMES.tsv", "Theme"),
                    ("https://nopaystation.com/tsv/PSP_DEMOS.tsv", "Demo")
                },
                "ps3psn" => new List<(string, string)>
                {
                    ("https://nopaystation.com/tsv/PS3_GAMES.tsv", "Game"),
                    ("https://nopaystation.com/tsv/PS3_DLCS.tsv", "DLC"),
                    ("https://nopaystation.com/tsv/PS3_UPDATES.tsv", "Update"),
                    ("https://nopaystation.com/tsv/PS3_THEMES.tsv", "Theme"),
                    ("https://nopaystation.com/tsv/PS3_AVATARS.tsv", "Avatar"),
                    ("https://nopaystation.com/tsv/PS3_DEMOS.tsv", "Demo")
                },
                "ps3" => new List<(string, string)>
                {
                    ("https://nopaystation.com/tsv/PS3_DLCS.tsv", "DLC"),
                    ("https://nopaystation.com/tsv/PS3_UPDATES.tsv", "Update"),
                    ("https://nopaystation.com/tsv/PS3_THEMES.tsv", "Theme"),
                    ("https://nopaystation.com/tsv/PS3_AVATARS.tsv", "Avatar"),
                    ("https://nopaystation.com/tsv/PS3_DEMOS.tsv", "Demo")
                },
                "ps1" => new List<(string, string)>
                {
                    ("https://nopaystation.com/tsv/PSX_GAMES.tsv", "Game")
                },
                _ => new List<(string, string)>()
            };
        }

        public List<GameCatalogEntry> ParseNoPayStationTsvContent(
            PlatformCatalogEntry platform,
            string tsvContent,
            HashSet<string> seenNames,
            bool forceRefresh = false,
            HashSet<string> seenHashes = null,
            string feedKind = "Game",
            List<DatEntry> sharedDatEntries = null)
        {
            var results = new List<GameCatalogEntry>();
            if (platform == null || string.IsNullOrWhiteSpace(tsvContent))
            {
                return results;
            }

            try
            {
                var lines = tsvContent.Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries);
                if (lines.Length < 2)
                {
                    return results;
                }

                var headers = lines[0].Split('\t');
                var titleIdIdx = Array.FindIndex(headers, h => string.Equals(h?.Trim(), "Title ID", StringComparison.OrdinalIgnoreCase));
                var nameIdx = Array.FindIndex(headers, h => string.Equals(h?.Trim(), "Name", StringComparison.OrdinalIgnoreCase));
                var regionIdx = Array.FindIndex(headers, h => string.Equals(h?.Trim(), "Region", StringComparison.OrdinalIgnoreCase));
                var updateVerIdx = Array.FindIndex(headers, h => string.Equals(h?.Trim(), "Update Version", StringComparison.OrdinalIgnoreCase));
                var sha256Idx = Array.FindIndex(headers, h => string.Equals(h?.Trim(), "SHA256", StringComparison.OrdinalIgnoreCase));
                var sizeIdx = Array.FindIndex(headers, h => string.Equals(h?.Trim(), "File Size", StringComparison.OrdinalIgnoreCase));

                if (nameIdx < 0)
                {
                    return results;
                }

                var datEntries = sharedDatEntries ?? new List<DatEntry>();
                var normalizedKind = string.IsNullOrWhiteSpace(feedKind) ? "Game" : feedKind.Trim();

                for (var i = 1; i < lines.Length; i++)
                {
                    var cols = lines[i].Split('\t');
                    if (cols.Length <= nameIdx)
                    {
                        continue;
                    }

                    var sha256 = sha256Idx >= 0 && sha256Idx < cols.Length ? cols[sha256Idx]?.Trim()?.ToLowerInvariant() : null;
                    if (string.IsNullOrWhiteSpace(sha256) || sha256.Length != 64)
                    {
                        continue;
                    }

                    var rawName = cols[nameIdx]?.Trim();
                    if (string.IsNullOrWhiteSpace(rawName) ||
                        !IsValidGameTitle(rawName))
                    {
                        continue;
                    }

                    if (normalizedKind.Equals("Demo", StringComparison.OrdinalIgnoreCase))
                    {
                        rawName = Regex.Replace(rawName, @"\s*(?:\(\s*DEMO\s*\)|\bDEMO\b)\s*$", string.Empty, RegexOptions.IgnoreCase).Trim();
                        if (string.IsNullOrWhiteSpace(rawName) || !IsValidGameTitle(rawName))
                        {
                            continue;
                        }
                    }

                    var titleId = titleIdIdx >= 0 && titleIdIdx < cols.Length ? cols[titleIdIdx]?.Trim() : null;
                    var rawRegion = regionIdx >= 0 && regionIdx < cols.Length ? cols[regionIdx]?.Trim() : null;
                    var normalizedRegion = NormalizeDigitalStoreRegion(rawRegion);
                    var formattedName = string.IsNullOrWhiteSpace(normalizedRegion) || rawName.Contains($"({normalizedRegion})", StringComparison.OrdinalIgnoreCase)
                        ? rawName
                        : $"{rawName} ({normalizedRegion})";

                    var updateVer = updateVerIdx >= 0 && updateVerIdx < cols.Length ? cols[updateVerIdx]?.Trim() : null;
                    if (normalizedKind.Equals("Update", StringComparison.OrdinalIgnoreCase))
                    {
                        if (!string.IsNullOrWhiteSpace(updateVer) &&
                            !formattedName.Contains($"v{updateVer}", StringComparison.OrdinalIgnoreCase) &&
                            !formattedName.Contains(updateVer, StringComparison.OrdinalIgnoreCase))
                        {
                            formattedName = $"{formattedName} (v{updateVer.TrimStart('v', 'V')})";
                        }

                        if (!PatchUpdateTagRegex.IsMatch(formattedName))
                        {
                            formattedName = $"{formattedName} (Update)";
                        }
                    }
                    else if (normalizedKind.Equals("DLC", StringComparison.OrdinalIgnoreCase) &&
                             !UpdateTagRegex.IsMatch(formattedName))
                    {
                        formattedName = $"{formattedName} (DLC)";
                    }
                    else if (normalizedKind.Equals("Theme", StringComparison.OrdinalIgnoreCase) &&
                             !formattedName.Contains("(Theme)", StringComparison.OrdinalIgnoreCase))
                    {
                        formattedName = $"{formattedName} (Theme)";
                    }
                    else if (normalizedKind.Equals("Avatar", StringComparison.OrdinalIgnoreCase) &&
                             !formattedName.Contains("(Avatar)", StringComparison.OrdinalIgnoreCase))
                    {
                        formattedName = $"{formattedName} (Avatar)";
                    }
                    else if (normalizedKind.Equals("Demo", StringComparison.OrdinalIgnoreCase) &&
                             !formattedName.Contains("(Demo", StringComparison.OrdinalIgnoreCase))
                    {
                        formattedName = $"{formattedName} (Demo)";
                    }

                    var fileSize = sizeIdx >= 0 && sizeIdx < cols.Length && long.TryParse(cols[sizeIdx]?.Trim(), out var parsedSize)
                        ? parsedSize
                        : 0;

                    if (seenHashes != null && !seenHashes.Add("sha256:" + sha256))
                    {
                        continue;
                    }

                    datEntries.Add(new DatEntry
                    {
                        GameName = formattedName,
                        RomName = formattedName + ".pkg",
                        Size = fileSize,
                        Sha256 = sha256,
                        Region = normalizedRegion
                    });

                    var normKey = formattedName.ToUpperInvariant();
                    if (seenNames != null && !seenNames.Add(normKey))
                    {
                        continue;
                    }

                    var entry = CreateCatalogEntryFromNoIntroName(platform, formattedName, platform.ReleaseYear, "NoPayStation");
                    if (entry == null)
                    {
                        continue;
                    }

                    entry.ExpectedSha256 = sha256;
                    entry.TitleId = !string.IsNullOrWhiteSpace(titleId) ? titleId : null;
                    results.Add(entry);
                }

                if (sharedDatEntries == null && datEntries.Count > 0 && _datCacheService != null)
                {
                    var catalogName = $"{platform.Name} (NoPayStation)";
                    var existing = _datCacheService.GetAllDatFiles();
                    if (forceRefresh || existing == null || !existing.Any(d => string.Equals(d.Name, catalogName, StringComparison.OrdinalIgnoreCase)))
                    {
                        _datCacheService.Insert(
                            new DatFile
                            {
                                Name = catalogName,
                                Description = platform.Slug,
                                Category = "NoPayStation",
                                CreatedAt = DateTime.UtcNow
                            },
                            datEntries);
                    }
                }
            }
            catch (Exception ex)
            {
                _logger?.Debug(ex, "Unable to parse NoPayStation TSV for {0}", platform.Name);
            }

            return results;
        }

        private static string NormalizeDigitalStoreRegion(string rawRegion)
        {
            if (string.IsNullOrWhiteSpace(rawRegion))
            {
                return null;
            }

            return rawRegion.Trim().ToUpperInvariant() switch
            {
                "US" or "USA" => "USA",
                "EU" or "EUR" or "EUROPE" => "Europe",
                "JP" or "JPN" or "JAPAN" => "Japan",
                "ASIA" or "AS" => "Asia",
                "INT" or "WORLD" or "ALL" => "World",
                _ => rawRegion.Trim()
            };
        }

        public static string GetGameTdbUrl(string slug)
        {
            return slug?.ToLowerInvariant() switch
            {
                "switch" or "switcheshop" => "https://www.gametdb.com/switchtdb.zip",
                "wiiu" or "wiiueshop" or "wiiuvc" => "https://www.gametdb.com/wiiutdb.zip",
                "wii" or "gamecube" or "wiiware" or "wiivc" => "https://www.gametdb.com/wiitdb.zip",
                "nds" or "dsiware" => "https://www.gametdb.com/dstdb.zip",
                "3ds" or "3dseshop" or "3dsvc" => "https://www.gametdb.com/3dstdb.zip",
                "ps3" or "ps3psn" => "https://www.gametdb.com/ps3tdb.zip",
                _ => null
            };
        }

        public List<GameCatalogEntry> ParseGameTdbZipContent(
            PlatformCatalogEntry platform,
            byte[] zipBytes,
            HashSet<string> seenNames,
            bool forceRefresh = false,
            HashSet<string> seenHashes = null)
        {
            try
            {
                using var memStream = new MemoryStream(zipBytes);
                using var archive = new ZipArchive(memStream, ZipArchiveMode.Read);
                var xmlEntry = archive.Entries.FirstOrDefault(e => e.Name.EndsWith(".xml", StringComparison.OrdinalIgnoreCase));
                if (xmlEntry == null)
                {
                    return new List<GameCatalogEntry>();
                }

                using var entryStream = xmlEntry.Open();
                return ParseGameTdbXmlStream(platform, entryStream, seenNames, forceRefresh, seenHashes);
            }
            catch (Exception ex)
            {
                _logger?.Debug(ex, "Failed to unpack GameTDB archive for {0}", platform.Name);
                return new List<GameCatalogEntry>();
            }
        }

        public List<GameCatalogEntry> ParseGameTdbXmlStream(
            PlatformCatalogEntry platform,
            Stream stream,
            HashSet<string> seenNames,
            bool forceRefresh = false,
            HashSet<string> seenHashes = null)
        {
            if (stream == null)
            {
                return new List<GameCatalogEntry>();
            }

            using var xmlReader = XmlReader.Create(stream, new XmlReaderSettings
            {
                IgnoreWhitespace = true,
                DtdProcessing = DtdProcessing.Ignore
            });

            return ParseGameTdbXmlReader(platform, xmlReader, seenNames, forceRefresh, seenHashes);
        }

        public List<GameCatalogEntry> ParseGameTdbXmlContent(
            PlatformCatalogEntry platform,
            string xmlContent,
            HashSet<string> seenNames,
            bool forceRefresh = false,
            HashSet<string> seenHashes = null)
        {
            if (string.IsNullOrWhiteSpace(xmlContent))
            {
                return new List<GameCatalogEntry>();
            }

            using var textReader = new StringReader(xmlContent);
            using var xmlReader = XmlReader.Create(textReader, new XmlReaderSettings
            {
                IgnoreWhitespace = true,
                DtdProcessing = DtdProcessing.Ignore
            });

            return ParseGameTdbXmlReader(platform, xmlReader, seenNames, forceRefresh, seenHashes);
        }

        private List<GameCatalogEntry> ParseGameTdbXmlReader(
            PlatformCatalogEntry platform,
            XmlReader xmlReader,
            HashSet<string> seenNames,
            bool forceRefresh = false,
            HashSet<string> seenHashes = null)
        {
            var results = new List<GameCatalogEntry>();
            var datEntries = new List<DatEntry>();
            var seenCacheHashes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            try
            {
                while (!xmlReader.EOF)
                {
                    if (xmlReader.NodeType == XmlNodeType.Element && xmlReader.LocalName == "game")
                    {
                        if (XNode.ReadFrom(xmlReader) is not XElement gameEl)
                        {
                            xmlReader.Read();
                            continue;
                        }

                        try
                        {
                            var rawName = gameEl.Attribute("name")?.Value?.Trim();
                            var localeEn = gameEl.Elements("locale").FirstOrDefault(l => string.Equals((string)l.Attribute("lang"), "EN", StringComparison.OrdinalIgnoreCase)) ??
                                           gameEl.Elements("locale").FirstOrDefault();
                            var localeTitle = localeEn?.Element("title")?.Value?.Trim();
                            var synopsis = localeEn?.Element("synopsis")?.Value?.Trim();

                            var id = gameEl.Element("id")?.Value?.Trim();
                            var gameType = gameEl.Element("type")?.Value?.Trim();
                            var region = gameEl.Element("region")?.Value?.Trim();
                            var languages = gameEl.Element("languages")?.Value?.Trim();

                            if (!string.IsNullOrWhiteSpace(gameType) &&
                                gameType.Equals("System", StringComparison.OrdinalIgnoreCase))
                            {
                                continue;
                            }

                            if (!string.IsNullOrWhiteSpace(id) &&
                                (id.StartsWith("00050010", StringComparison.OrdinalIgnoreCase) ||
                                 id.StartsWith("0005001B", StringComparison.OrdinalIgnoreCase)))
                            {
                                continue;
                            }

                            var romElements = gameEl.Elements("rom").ToList();
                            var firstRomName = (string)romElements.FirstOrDefault()?.Attribute("name");
                            var firstRomExt = !string.IsNullOrWhiteSpace(firstRomName)
                                ? Path.GetExtension(firstRomName).ToLowerInvariant()
                                : string.Empty;

                            var targetSlug = platform?.Slug?.ToLowerInvariant();
                            var isChannel = string.Equals(gameType, "Channel", StringComparison.OrdinalIgnoreCase);
                            var isUpdate = string.Equals(gameType, "Update", StringComparison.OrdinalIgnoreCase) ||
                                           (!string.IsNullOrWhiteSpace(id) && id.StartsWith("0005000E", StringComparison.OrdinalIgnoreCase));
                            var isDlc = string.Equals(gameType, "DLC", StringComparison.OrdinalIgnoreCase) ||
                                        (!string.IsNullOrWhiteSpace(id) && id.StartsWith("0005000C", StringComparison.OrdinalIgnoreCase));
                            var isHomebrew = string.Equals(gameType, "Homebrew", StringComparison.OrdinalIgnoreCase);
                            var isCustom = string.Equals(gameType, "CUSTOM", StringComparison.OrdinalIgnoreCase);
                            var isDigitalType = string.Equals(gameType, "eShop", StringComparison.OrdinalIgnoreCase) ||
                                                string.Equals(gameType, "3DSWare", StringComparison.OrdinalIgnoreCase) ||
                                                string.Equals(gameType, "New3DSWare", StringComparison.OrdinalIgnoreCase) ||
                                                string.Equals(gameType, "SEN", StringComparison.OrdinalIgnoreCase);
                            var isEshopPlatform = targetSlug is "wiiueshop" or "switcheshop" or "3dseshop" or "ps3psn";
                            var isVcPlatform = targetSlug is "wiivc" or "wiiuvc" or "3dsvc";
                            var isVcType = !string.IsNullOrWhiteSpace(gameType) &&
                                           gameType.StartsWith("VC-", StringComparison.OrdinalIgnoreCase);

                            if (isChannel)
                            {
                                if (targetSlug is not ("wiiware" or "wiiueshop" or "3dseshop" or "dsiware" or "switcheshop" or "ps3psn"))
                                {
                                    continue;
                                }
                            }
                            else if (isHomebrew || isCustom)
                            {
                                if (isVcPlatform)
                                {
                                    continue;
                                }

                                var expectedSpecialSlug = targetSlug switch
                                {
                                    "gamecube" or "wii" or "wiiware" =>
                                        firstRomExt == ".wad" || (!string.IsNullOrWhiteSpace(id) && id.Length == 4)
                                            ? "wiiware"
                                            : (!string.IsNullOrWhiteSpace(id) && id.Length == 6 && id[0] is 'G' or 'g' or 'D' or 'd' or 'P' or 'p' or 'U' or 'u' && firstRomExt != ".wad"
                                                ? "gamecube"
                                                : "wii"),
                                    "3ds" or "3dseshop" => firstRomExt == ".cia" ? "3dseshop" : "3ds",
                                    "nds" or "dsiware" => firstRomExt == ".dsi" || (!string.IsNullOrWhiteSpace(id) && id.Length == 4 && id[0] is 'K' or 'k') ? "dsiware" : "nds",
                                    "wiiu" or "wiiueshop" => firstRomExt is ".wud" or ".wux" or ".iso" ? "wiiu" : "wiiueshop",
                                    "switch" or "switcheshop" => firstRomExt is ".nsp" or ".nsz" ? "switcheshop" : "switch",
                                    "ps3" or "ps3psn" => firstRomExt == ".pkg" ? "ps3psn" : "ps3",
                                    _ => targetSlug
                                };

                                if (!string.Equals(targetSlug, expectedSpecialSlug, StringComparison.OrdinalIgnoreCase))
                                {
                                    continue;
                                }
                            }
                            else if (isUpdate || isDlc)
                            {
                                if (targetSlug is "gamecube" or "wiivc" or "wiiuvc" or "3dsvc" or "dsiware" or "nds")
                                {
                                    continue;
                                }

                                var isExplicitRetailType = gameType != null &&
                                                           (gameType.Equals("WiiU", StringComparison.OrdinalIgnoreCase) ||
                                                            gameType.Equals("Wii", StringComparison.OrdinalIgnoreCase) ||
                                                            gameType.Equals("3DS", StringComparison.OrdinalIgnoreCase) ||
                                                            gameType.Equals("New3DS", StringComparison.OrdinalIgnoreCase) ||
                                                            gameType.Equals("Switch", StringComparison.OrdinalIgnoreCase) ||
                                                            gameType.Equals("PS3", StringComparison.OrdinalIgnoreCase));
                                var isExplicitDigitalType = isDigitalType ||
                                                            (gameType != null && gameType.Equals("WiiWare", StringComparison.OrdinalIgnoreCase));

                                if (isExplicitRetailType && targetSlug is "wiiueshop" or "wiiware" or "3dseshop" or "switcheshop" or "ps3psn")
                                {
                                    continue;
                                }

                                if (isExplicitDigitalType && targetSlug is "wiiu" or "wii" or "3ds" or "switch" or "ps3")
                                {
                                    continue;
                                }
                            }
                            else
                            {
                                if (isEshopPlatform && !isDigitalType)
                                {
                                    continue;
                                }

                                if (!isEshopPlatform && isDigitalType)
                                {
                                    continue;
                                }

                                if (targetSlug == "gamecube" &&
                                    !string.Equals(gameType, "GameCube", StringComparison.OrdinalIgnoreCase))
                                {
                                    continue;
                                }

                                if (isVcPlatform && !isVcType)
                                {
                                    continue;
                                }

                                if (!isVcPlatform && isVcType)
                                {
                                    continue;
                                }

                                if (targetSlug == "wii" &&
                                    !string.IsNullOrWhiteSpace(gameType) &&
                                    (string.Equals(gameType, "GameCube", StringComparison.OrdinalIgnoreCase) ||
                                     string.Equals(gameType, "WiiWare", StringComparison.OrdinalIgnoreCase)))
                                {
                                    continue;
                                }

                                if (targetSlug == "wiiware" &&
                                    (string.IsNullOrWhiteSpace(gameType) ||
                                     !string.Equals(gameType, "WiiWare", StringComparison.OrdinalIgnoreCase)))
                                {
                                    continue;
                                }

                                if (targetSlug == "dsiware" &&
                                    !string.Equals(gameType, "DSiWare", StringComparison.OrdinalIgnoreCase))
                                {
                                    continue;
                                }

                                if (targetSlug == "nds" &&
                                    string.Equals(gameType, "DSiWare", StringComparison.OrdinalIgnoreCase))
                                {
                                    continue;
                                }
                            }

                            var title = !string.IsNullOrWhiteSpace(localeTitle) && IsValidGameTitle(localeTitle)
                                ? localeTitle
                                : (!string.IsNullOrWhiteSpace(rawName) && IsValidGameTitle(rawName) ? rawName : null);

                            if (string.IsNullOrWhiteSpace(title))
                            {
                                var altLocale = gameEl.Elements("locale")
                                    .Select(l => l.Element("title")?.Value?.Trim())
                                    .FirstOrDefault(t => !string.IsNullOrWhiteSpace(t) && IsValidGameTitle(t));
                                if (!string.IsNullOrWhiteSpace(altLocale))
                                {
                                    title = altLocale;
                                }
                                else
                                {
                                    var cleanedRom = CleanSceneReleaseTitle(firstRomName);
                                    if (!string.IsNullOrWhiteSpace(cleanedRom) && IsValidGameTitle(cleanedRom))
                                    {
                                        title = cleanedRom;
                                    }
                                }
                            }

                            if (string.IsNullOrWhiteSpace(title) || !IsValidGameTitle(title))
                            {
                                continue;
                            }

                            var nameForTag = rawName;
                            if (isUpdate)
                            {
                                title = Regex.Replace(title, @"\s+Update\s*$", string.Empty, RegexOptions.IgnoreCase).Trim();
                                if (!string.IsNullOrWhiteSpace(nameForTag))
                                {
                                    nameForTag = Regex.Replace(nameForTag, @"\s+Update(?=\s*\(|$)", string.Empty, RegexOptions.IgnoreCase).Trim();
                                }
                            }

                            var explicitXmlRegion = string.IsNullOrWhiteSpace(region) ? null : region;
                            var regionLabel = ResolveCatalogRegionLabel(region, languages, id, nameForTag);
                            var formattedName = EnsureGeographicRegionTag(nameForTag, title, string.IsNullOrWhiteSpace(explicitXmlRegion) ? null : regionLabel);

                            if (isUpdate && !PatchUpdateTagRegex.IsMatch(formattedName))
                            {
                                formattedName = $"{formattedName} (Update)";
                            }
                            else if (isDlc && !UpdateTagRegex.IsMatch(formattedName))
                            {
                                formattedName = $"{formattedName} (DLC)";
                            }
                            else if (isChannel && !formattedName.Contains("(Channel)", StringComparison.OrdinalIgnoreCase))
                            {
                                formattedName = $"{formattedName} (Channel)";
                            }

                            var releaseYear = platform.ReleaseYear;
                            var dateEl = gameEl.Element("date");
                            if (dateEl != null && int.TryParse((string)dateEl.Attribute("year"), out var parsedYear) && parsedYear >= 1970 && parsedYear <= 2035)
                            {
                                releaseYear = parsedYear;
                            }

                            string primaryCrc = null;
                            string primarySha1 = null;
                            string primaryMd5 = null;

                            if (romElements.Count > 0)
                            {
                                foreach (var romEl in romElements)
                                {
                                    var romName = (string)romEl.Attribute("name");
                                    var rawCrc = (string)romEl.Attribute("crc");
                                    var rawMd5 = (string)romEl.Attribute("md5");
                                    var rawSha1 = (string)romEl.Attribute("sha1");
                                    var crc = DatEntryHashHelper.NormalizeHash(rawCrc, isCrc32: true);
                                    var md5 = DatEntryHashHelper.NormalizeHash(rawMd5);
                                    var sha1 = DatEntryHashHelper.NormalizeHash(rawSha1);
                                    var sizeStr = (string)romEl.Attribute("size");
                                    long.TryParse(sizeStr, out var size);

                                    if (string.IsNullOrWhiteSpace(romName))
                                    {
                                        var defaultExt = platform.Extensions?.FirstOrDefault() ?? ".bin";
                                        romName = $"{formattedName}{defaultExt}";
                                    }

                                    if (primaryCrc == null && primarySha1 == null && primaryMd5 == null &&
                                        (!string.IsNullOrWhiteSpace(rawCrc) || !string.IsNullOrWhiteSpace(rawSha1) || !string.IsNullOrWhiteSpace(rawMd5)))
                                    {
                                        primaryCrc = rawCrc;
                                        primarySha1 = rawSha1;
                                        primaryMd5 = rawMd5;
                                    }

                                    if ((crc != null || sha1 != null || md5 != null) &&
                                        !HasSeenHash(seenCacheHashes, null, sha1, md5, crc))
                                    {
                                        RegisterHashes(seenCacheHashes, null, sha1, md5, crc);
                                        datEntries.Add(new DatEntry
                                        {
                                            GameName = formattedName,
                                            RomName = romName,
                                            Crc32 = crc,
                                            Md5 = md5,
                                            Sha1 = sha1,
                                            Size = size > 0 ? size : 0,
                                            Region = regionLabel
                                        });
                                    }
                                }
                            }

                            if ((string.IsNullOrWhiteSpace(primarySha1) && string.IsNullOrWhiteSpace(primaryMd5) && !IsValidCrc32(primaryCrc)) ||
                                HasSeenHash(seenHashes, null, primarySha1, primaryMd5, primaryCrc) ||
                                !seenNames.Add(formattedName))
                            {
                                continue;
                            }

                            RegisterHashes(seenHashes, null, primarySha1, primaryMd5, primaryCrc);

                            var gameTdbSource = isChannel
                                ? $"GameTDB {platform.Name} Channel"
                                : isHomebrew
                                    ? $"GameTDB {platform.Name} Homebrew"
                                    : isCustom
                                        ? $"GameTDB {platform.Name} ROM Hacks"
                                        : $"GameTDB {platform.Name}";

                            var entry = CreateCatalogEntryFromNoIntroName(
                                platform,
                                formattedName,
                                releaseYear,
                                gameTdbSource,
                                explicitDatRegion: explicitXmlRegion);
                            if (entry != null)
                            {
                                if (!string.IsNullOrWhiteSpace(synopsis))
                                {
                                    entry.Overview = synopsis;
                                }

                                entry.TitleId = id;
                                entry.ExpectedCrc32 = primaryCrc;
                                entry.ExpectedSha1 = primarySha1;
                                entry.ExpectedMd5 = primaryMd5;
                                results.Add(entry);
                            }
                        }
                        catch (Exception ex)
                        {
                            _logger?.Trace(ex, "Skipping malformed GameTDB entry for {0}", platform?.Name);
                        }
                    }
                    else
                    {
                        xmlReader.Read();
                    }
                }

                if (datEntries.Count > 0 && _datCacheService != null)
                {
                    var catalogName = $"{platform.Name} (GameTDB)";
                    var existing = _datCacheService.GetAllDatFiles();
                    var existingFile = existing?.FirstOrDefault(d => string.Equals(d.Name, catalogName, StringComparison.OrdinalIgnoreCase));
                    if (forceRefresh || existingFile == null || !string.Equals(existingFile.Version, "v3", StringComparison.OrdinalIgnoreCase))
                    {
                        _datCacheService.Insert(
                            new DatFile
                            {
                                Name = catalogName,
                                Description = platform.Slug,
                                Version = "v3",
                                Category = "GameTDB",
                                CreatedAt = DateTime.UtcNow
                            },
                            datEntries);
                    }
                }
            }
            catch (Exception ex)
            {
                _logger?.Warn(ex, "Unable to parse GameTDB XML catalog for {0}", platform.Name);
            }

            return results;
        }

        private static ReleaseDateInfo ResolveReleaseDateInfo(
            Dictionary<string, ReleaseDateInfo> releaseYearLookup,
            string crc32,
            params string[] candidateNames)
        {
            if (releaseYearLookup == null || releaseYearLookup.Count == 0)
            {
                return null;
            }

            if (!string.IsNullOrWhiteSpace(crc32) &&
                releaseYearLookup.TryGetValue($"crc:{crc32.ToUpperInvariant()}", out var crcDateInfo))
            {
                return crcDateInfo;
            }

            if (candidateNames != null)
            {
                foreach (var candidate in candidateNames)
                {
                    if (string.IsNullOrWhiteSpace(candidate))
                    {
                        continue;
                    }

                    if (releaseYearLookup.TryGetValue(candidate, out var directMatch))
                    {
                        return directMatch;
                    }

                    var cleaned = RomParser.CleanIndexPrefix(candidate);
                    if (!string.IsNullOrWhiteSpace(cleaned) && releaseYearLookup.TryGetValue(cleaned, out var cleanedMatch))
                    {
                        return cleanedMatch;
                    }

                    var normalizedTitle = RomParser.ParseRomName(cleaned)?.GameTitle;
                    if (!string.IsNullOrWhiteSpace(normalizedTitle) && releaseYearLookup.TryGetValue(normalizedTitle, out var titleMatch))
                    {
                        return titleMatch;
                    }
                }
            }

            return null;
        }

        private Dictionary<string, ReleaseDateInfo> FetchReleaseYearLookup(string escapedSystem, bool forceRefresh = false)
        {
            if (string.IsNullOrWhiteSpace(escapedSystem))
            {
                return new Dictionary<string, ReleaseDateInfo>(StringComparer.OrdinalIgnoreCase);
            }

            if (!forceRefresh && ReleaseYearLookupCache.TryGetValue(escapedSystem, out var cachedLookup))
            {
                return cachedLookup;
            }

            var lookup = new Dictionary<string, ReleaseDateInfo>(StringComparer.OrdinalIgnoreCase);
            try
            {
                var url = $"https://raw.githubusercontent.com/libretro/libretro-database/master/metadat/releaseyear/{escapedSystem}.dat";
                var request = new HttpRequest(url)
                {
                    SuppressHttpError = true,
                    RequestTimeout = TimeSpan.FromSeconds(10)
                };

                var response = _httpClient.Execute(request);
                if (response != null && !response.HasHttpError && !string.IsNullOrWhiteSpace(response.Content))
                {
                    foreach (Match match in DatReleaseYearBlockRegex.Matches(response.Content))
                    {
                        var body = match.Groups["body"].Value;
                        var yearMatch = DatReleaseYearRegex.Match(body);
                        if (!yearMatch.Success ||
                            !int.TryParse(yearMatch.Groups["year"].Value, out var year) ||
                            year < 1970 ||
                            year > 2035)
                        {
                            continue;
                        }

                        var releaseDate = $"{year:D4}";
                        var monthMatch = DatReleaseMonthRegex.Match(body);
                        if (monthMatch.Success &&
                            int.TryParse(monthMatch.Groups["month"].Value, out var month) &&
                            month >= 1 && month <= 12)
                        {
                            var dayMatch = DatReleaseDayRegex.Match(body);
                            if (dayMatch.Success &&
                                int.TryParse(dayMatch.Groups["day"].Value, out var day) &&
                                day >= 1 && day <= 31)
                            {
                                releaseDate = $"{year:D4}-{month:D2}-{day:D2}";
                            }
                            else
                            {
                                releaseDate = $"{year:D4}-{month:D2}";
                            }
                        }

                        var dateInfo = new ReleaseDateInfo { Year = year, ReleaseDate = releaseDate };

                        var nameMatch = DatNameOrCommentRegex.Match(body);
                        if (nameMatch.Success)
                        {
                            var name = nameMatch.Groups["name"].Value.Trim();
                            if (!string.IsNullOrWhiteSpace(name))
                            {
                                lookup[name] = dateInfo;
                                var cleanName = RomParser.CleanIndexPrefix(name);
                                lookup[cleanName] = dateInfo;
                                var normalized = RomParser.ParseRomName(cleanName)?.GameTitle;
                                if (!string.IsNullOrWhiteSpace(normalized))
                                {
                                    lookup[normalized] = dateInfo;
                                }
                            }
                        }

                        var crcMatch = DatCrcRegex.Match(body);
                        if (crcMatch.Success)
                        {
                            lookup[$"crc:{crcMatch.Groups[1].Value.ToUpperInvariant()}"] = dateInfo;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                _logger?.Trace(ex, "Unable to fetch releaseyear DAT metadata for {0}", escapedSystem);
            }

            if (lookup.Count > 0)
            {
                lock (SyncedCacheLock)
                {
                    if (!ReleaseYearLookupCache.ContainsKey(escapedSystem))
                    {
                        ReleaseYearEvictionOrder.Enqueue(escapedSystem);
                    }

                    ReleaseYearLookupCache[escapedSystem] = lookup;

                    while (ReleaseYearLookupCache.Count > MaxReleaseYearLookupCacheEntries && ReleaseYearEvictionOrder.Count > 0)
                    {
                        var oldestSystem = ReleaseYearEvictionOrder.Dequeue();
                        if (!string.Equals(oldestSystem, escapedSystem, StringComparison.OrdinalIgnoreCase))
                        {
                            ReleaseYearLookupCache.TryRemove(oldestSystem, out _);
                        }
                    }
                }
            }

            return lookup;
        }

        private bool ShouldCacheRemoteDatContent(PlatformCatalogEntry platform, string sourceLabel, bool forceRefresh = false)
        {
            if (_datCacheService == null || platform == null)
            {
                return false;
            }

            if (forceRefresh)
            {
                return true;
            }

            try
            {
                var catalogName = $"{platform.Name} ({sourceLabel})";
                var existing = _datCacheService.GetAllDatFiles();
                return existing == null || !existing.Any(d => string.Equals(d.Name, catalogName, StringComparison.OrdinalIgnoreCase));
            }
            catch (Exception ex)
            {
                _logger?.Trace(ex, "Unable to check remote DAT hash cache for {0}", platform?.Name);
                return false;
            }
        }

        private void TryCacheRemoteDatContent(
            PlatformCatalogEntry platform,
            string sourceLabel,
            string datContent,
            bool forceRefresh = false,
            List<DatEntry> preParsedEntries = null)
        {
            if (_datCacheService == null || (preParsedEntries == null && (_datParserService == null || string.IsNullOrWhiteSpace(datContent))))
            {
                return;
            }

            try
            {
                var catalogName = $"{platform.Name} ({sourceLabel})";
                if (preParsedEntries == null)
                {
                    var existing = _datCacheService.GetAllDatFiles();
                    if (!forceRefresh && existing != null && existing.Any(d => string.Equals(d.Name, catalogName, StringComparison.OrdinalIgnoreCase)))
                    {
                        return;
                    }
                }

                DatFile datFile;
                List<DatEntry> entries;
                if (preParsedEntries != null)
                {
                    datFile = new DatFile
                    {
                        Name = catalogName,
                        Description = platform.Slug,
                        Category = sourceLabel,
                        CreatedAt = DateTime.UtcNow
                    };
                    entries = preParsedEntries;
                }
                else
                {
                    (datFile, entries) = _datParserService.Parse(datContent);
                }

                if (entries != null && entries.Count > 0)
                {
                    entries = FilterAddonEntriesFromRemoteDatCache(platform.Slug, sourceLabel, entries);
                }

                if (entries != null && entries.Count > 0)
                {
                    datFile.Name = catalogName;
                    datFile.Description = platform.Slug;
                    datFile.Category = sourceLabel;
                    _datCacheService.Insert(datFile, entries);
                }
            }
            catch (Exception ex)
            {
                _logger?.Trace(ex, "Unable to persist remote DAT hash cache for {0}", platform?.Name);
            }
        }

        internal static List<DatEntry> FilterAddonEntriesFromRemoteDatCache(string platformSlug, string sourceLabel, List<DatEntry> entries)
        {
            if (entries == null || entries.Count == 0 || string.IsNullOrWhiteSpace(platformSlug))
            {
                return entries;
            }

            var slug = platformSlug.Trim().ToLowerInvariant();
            switch (slug)
            {
                case "dsiware":
                    return entries
                        .Where(e => !string.IsNullOrWhiteSpace(e?.RomName) && !e.RomName.EndsWith(".nds", StringComparison.OrdinalIgnoreCase))
                        .ToList();
                case "nds":
                    if (sourceLabel != null && sourceLabel.Contains("DSi", StringComparison.OrdinalIgnoreCase))
                    {
                        return entries
                            .Where(e => !string.IsNullOrWhiteSpace(e?.RomName) && e.RomName.EndsWith(".nds", StringComparison.OrdinalIgnoreCase))
                            .ToList();
                    }

                    return entries;
                case "snes":
                    return entries.Where(e =>
                    {
                        if (e == null)
                        {
                            return false;
                        }

                        var rom = e.RomName ?? string.Empty;
                        var game = e.GameName ?? string.Empty;
                        if (rom.EndsWith(".bs", StringComparison.OrdinalIgnoreCase) ||
                            rom.EndsWith(".st", StringComparison.OrdinalIgnoreCase) ||
                            IsSatellaviewEntry(game, null, rom, e.SmdbPath) ||
                            game.Contains("Sufami Turbo", StringComparison.OrdinalIgnoreCase) ||
                            rom.Contains("Sufami Turbo", StringComparison.OrdinalIgnoreCase))
                        {
                            return false;
                        }

                        return true;
                    }).ToList();
                case "n64":
                    return entries.Where(e =>
                    {
                        if (e == null)
                        {
                            return false;
                        }

                        var rom = e.RomName ?? string.Empty;
                        var game = e.GameName ?? string.Empty;
                        return !rom.EndsWith(".ndd", StringComparison.OrdinalIgnoreCase) &&
                               !game.Contains("64DD", StringComparison.OrdinalIgnoreCase) &&
                               !rom.Contains("64DD", StringComparison.OrdinalIgnoreCase);
                    }).ToList();
                case "nes":
                    return entries.Where(e =>
                    {
                        if (e == null)
                        {
                            return false;
                        }

                        var rom = e.RomName ?? string.Empty;
                        var game = e.GameName ?? string.Empty;
                        return !rom.EndsWith(".fds", StringComparison.OrdinalIgnoreCase) &&
                               !game.Contains("Famicom Disk System", StringComparison.OrdinalIgnoreCase) &&
                               !rom.Contains("Famicom Disk System", StringComparison.OrdinalIgnoreCase);
                    }).ToList();
                case "genesis":
                    return entries.Where(e =>
                    {
                        if (e == null)
                        {
                            return false;
                        }

                        var rom = e.RomName ?? string.Empty;
                        var game = e.GameName ?? string.Empty;
                        return !rom.EndsWith(".32x", StringComparison.OrdinalIgnoreCase) &&
                               !game.Contains("32X", StringComparison.OrdinalIgnoreCase) &&
                               !rom.Contains("32X", StringComparison.OrdinalIgnoreCase) &&
                               !game.Contains("Sega CD", StringComparison.OrdinalIgnoreCase) &&
                               !rom.Contains("Sega CD", StringComparison.OrdinalIgnoreCase) &&
                               !game.Contains("Mega-CD", StringComparison.OrdinalIgnoreCase) &&
                               !rom.Contains("Mega-CD", StringComparison.OrdinalIgnoreCase);
                    }).ToList();
                case "tg16":
                    return entries.Where(e =>
                    {
                        if (e == null)
                        {
                            return false;
                        }

                        var rom = e.RomName ?? string.Empty;
                        var game = e.GameName ?? string.Empty;
                        return !rom.EndsWith(".sgx", StringComparison.OrdinalIgnoreCase) &&
                               !IsSuperGrafxEntry(game, null, rom, e.SmdbPath);
                    }).ToList();
                case "wiivc":
                case "wiiuvc":
                case "3dsvc":
                    return entries.Where(e =>
                    {
                        if (e == null)
                        {
                            return false;
                        }

                        var game = e.GameName ?? string.Empty;
                        var rom = e.RomName ?? string.Empty;
                        return VirtualConsoleTagRegex.IsMatch(game) || VirtualConsoleTagRegex.IsMatch(rom);
                    }).ToList();
                case "wiiware":
                case "wiiueshop":
                case "3dseshop":
                    return entries.Where(e =>
                    {
                        if (e == null)
                        {
                            return false;
                        }

                        var game = e.GameName ?? string.Empty;
                        var rom = e.RomName ?? string.Empty;
                        return !VirtualConsoleTagRegex.IsMatch(game) && !VirtualConsoleTagRegex.IsMatch(rom);
                    }).ToList();
                default:
                    return entries;
            }
        }

        private static List<GameCatalogEntry> ParseLibretroDatContent(
            PlatformCatalogEntry platform,
            string datContent,
            string sourceLabel,
            Dictionary<string, ReleaseDateInfo> releaseYearLookup,
            HashSet<string> seenNames,
            HashSet<string> seenHashes = null)
        {
            return ParseLibretroDatContentCore(platform, datContent, sourceLabel, releaseYearLookup, seenNames, seenHashes, null);
        }

        private static List<GameCatalogEntry> ParseLibretroDatContentCore(
            PlatformCatalogEntry platform,
            string datContent,
            string sourceLabel,
            Dictionary<string, ReleaseDateInfo> releaseYearLookup,
            HashSet<string> seenNames,
            HashSet<string> seenHashes,
            List<DatEntry> collectedDatEntries,
            HashSet<string> existingSeenNames = null,
            HashSet<string> existingSeenHashes = null)
        {
            var results = new List<GameCatalogEntry>();
            var matches = DatGameBlockRegex.Matches(datContent);

            foreach (Match match in matches)
            {
                var blockName = match.Groups["name"].Value.Trim();
                var body = match.Groups["body"].Value;

                if (DatIsBiosRegex.IsMatch(body))
                {
                    continue;
                }

                var romBlockMatches = DatRomBlockRegex.Matches(body);
                var preferredRomBody = body;
                string romFileName = null;

                foreach (Match rb in romBlockMatches)
                {
                    var romBody = rb.Groups["rombody"].Value;
                    var rm = DatRomNameRegex.Match("rom ( " + romBody);
                    var candidateName = rm.Success ? rm.Groups["rom"].Value.Trim() : null;
                    if (romFileName == null && candidateName != null)
                    {
                        romFileName = candidateName;
                    }

                    if (!string.IsNullOrWhiteSpace(candidateName) &&
                        candidateName.EndsWith(".unh", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    var hasHashInRom = DatSha256Regex.IsMatch(romBody) ||
                                       DatSha1Regex.IsMatch(romBody) ||
                                       DatMd5Regex.IsMatch(romBody) ||
                                       DatCrcRegex.IsMatch(romBody);
                    if (!hasHashInRom)
                    {
                        continue;
                    }

                    var isSheet = !string.IsNullOrWhiteSpace(candidateName) &&
                                  (candidateName.EndsWith(".cue", StringComparison.OrdinalIgnoreCase) ||
                                   candidateName.EndsWith(".gdi", StringComparison.OrdinalIgnoreCase) ||
                                   candidateName.EndsWith(".ccd", StringComparison.OrdinalIgnoreCase));
                    if (!isSheet)
                    {
                        preferredRomBody = romBody;
                        if (candidateName != null)
                        {
                            romFileName = candidateName;
                        }

                        break;
                    }

                    if (preferredRomBody == body)
                    {
                        preferredRomBody = romBody;
                    }
                }

                var isHackOrHomebrewFeed =
                    sourceLabel != null &&
                    (sourceLabel.Contains("ROM Hacks", StringComparison.OrdinalIgnoreCase) ||
                     sourceLabel.Contains("Translation", StringComparison.OrdinalIgnoreCase) ||
                     sourceLabel.Contains("Hacks", StringComparison.OrdinalIgnoreCase) ||
                     sourceLabel.Contains("Homebrew", StringComparison.OrdinalIgnoreCase) ||
                     sourceLabel.Contains("Aftermarket", StringComparison.OrdinalIgnoreCase));

                if (!TryNormalizeDatEntryTitle(
                    platform,
                    blockName,
                    romFileName,
                    smdbPath: null,
                    explicitRegion: null,
                    sourceLabel: sourceLabel,
                    isHackOrHomebrewFeed: isHackOrHomebrewFeed,
                    allowProseOverride: false,
                    rejectSecondaryTracks: false,
                    appendEncryptedTag: true,
                    out var rawName))
                {
                    continue;
                }

                var slugForVcFilter = platform?.Slug?.ToLowerInvariant();
                if (slugForVcFilter is "wiivc" or "wiiuvc" or "3dsvc")
                {
                    if (!VirtualConsoleTagRegex.IsMatch(rawName))
                    {
                        continue;
                    }
                }
                else if (slugForVcFilter is "wiiware" or "wiiueshop" or "3dseshop" or "wii" or "wiiu" or "3ds")
                {
                    if (VirtualConsoleTagRegex.IsMatch(rawName))
                    {
                        continue;
                    }
                }

                blockName = StripTrackOne(blockName);

                var crcMatch = DatCrcRegex.Match(preferredRomBody);
                var crc32 = crcMatch.Success ? DatEntryHashHelper.NormalizeHash(crcMatch.Groups[1].Value, isCrc32: true) : null;
                var md5Match = DatMd5Regex.Match(preferredRomBody);
                var md5 = md5Match.Success ? md5Match.Groups[1].Value.ToLowerInvariant() : null;
                var sha1Match = DatSha1Regex.Match(preferredRomBody);
                var sha1 = sha1Match.Success ? sha1Match.Groups[1].Value.ToLowerInvariant() : null;
                var sha256Match = DatSha256Regex.Match(preferredRomBody);
                var sha256 = sha256Match.Success ? sha256Match.Groups[1].Value.ToLowerInvariant() : null;

                if ((existingSeenHashes != null && HasSeenHash(existingSeenHashes, sha256, sha1, md5, crc32)) ||
                    HasSeenHash(seenHashes, sha256, sha1, md5, crc32) ||
                    (existingSeenNames != null && existingSeenNames.Contains(rawName)) ||
                    !seenNames.Add(rawName))
                {
                    continue;
                }

                RegisterHashes(seenHashes, sha256, sha1, md5, crc32);

                if (collectedDatEntries != null &&
                    (!string.IsNullOrWhiteSpace(sha256) || !string.IsNullOrWhiteSpace(sha1) || !string.IsNullOrWhiteSpace(md5) || !string.IsNullOrWhiteSpace(crc32)))
                {
                    collectedDatEntries.Add(new DatEntry
                    {
                        GameName = rawName,
                        RomName = romFileName ?? rawName,
                        Crc32 = crc32,
                        Md5 = md5,
                        Sha1 = sha1,
                        Sha256 = sha256
                    });
                }

                var year = platform.ReleaseYear;
                string releaseDate = null;
                var mappedDateInfo = ResolveReleaseDateInfo(releaseYearLookup, crc32, rawName, blockName);
                if (mappedDateInfo != null)
                {
                    year = mappedDateInfo.Year;
                    releaseDate = mappedDateInfo.ReleaseDate;
                }
                else
                {
                    var yearMatch = DatReleaseYearRegex.Match(body);
                    if (yearMatch.Success && int.TryParse(yearMatch.Groups["year"].Value, out var parsedYear) && parsedYear >= 1970 && parsedYear <= 2030)
                    {
                        year = parsedYear;
                        releaseDate = $"{parsedYear:D4}";
                        var monthMatch = DatReleaseMonthRegex.Match(body);
                        if (monthMatch.Success && int.TryParse(monthMatch.Groups["month"].Value, out var month) && month >= 1 && month <= 12)
                        {
                            var dayMatch = DatReleaseDayRegex.Match(body);
                            if (dayMatch.Success && int.TryParse(dayMatch.Groups["day"].Value, out var day) && day >= 1 && day <= 31)
                            {
                                releaseDate = $"{parsedYear:D4}-{month:D2}-{day:D2}";
                            }
                            else
                            {
                                releaseDate = $"{parsedYear:D4}-{month:D2}";
                            }
                        }
                    }
                }

                var entry = CreateCatalogEntryFromNoIntroName(platform, rawName, year, sourceLabel, customReleaseDate: releaseDate);
                if (entry != null)
                {
                    if (!string.IsNullOrWhiteSpace(crc32))
                    {
                        entry.ExpectedCrc32 = crc32;
                    }

                    if (!string.IsNullOrWhiteSpace(md5))
                    {
                        entry.ExpectedMd5 = md5;
                    }

                    if (!string.IsNullOrWhiteSpace(sha1))
                    {
                        entry.ExpectedSha1 = sha1;
                    }

                    if (!string.IsNullOrWhiteSpace(sha256))
                    {
                        entry.ExpectedSha256 = sha256;
                    }

                    results.Add(entry);
                }
            }

            return results;
        }

        private static bool TryNormalizeDatEntryTitle(
            PlatformCatalogEntry platform,
            string blockOrGameName,
            string romName,
            string smdbPath,
            string explicitRegion,
            string sourceLabel,
            bool isHackOrHomebrewFeed,
            bool allowProseOverride,
            bool rejectSecondaryTracks,
            bool appendEncryptedTag,
            out string rawName,
            bool allowBadDumpTags = false)
        {
            rawName = null;
            var slug = platform?.Slug;

            if (!string.IsNullOrWhiteSpace(romName))
            {
                var romFileName = Path.GetFileName(romName.Replace('\\', '/'));
                var romExt = Path.GetExtension(romFileName);

                if (!isHackOrHomebrewFeed)
                {
                    if (romName.EndsWith(".unh", StringComparison.OrdinalIgnoreCase))
                    {
                        return false;
                    }

                    if (string.Equals(slug, "dsiware", StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(romExt, ".nds", StringComparison.OrdinalIgnoreCase))
                    {
                        return false;
                    }

                    if (string.Equals(slug, "nds", StringComparison.OrdinalIgnoreCase) &&
                        sourceLabel != null &&
                        sourceLabel.Contains("DSi", StringComparison.OrdinalIgnoreCase) &&
                        !string.Equals(romExt, ".nds", StringComparison.OrdinalIgnoreCase))
                    {
                        return false;
                    }
                }

                if (allowProseOverride || rejectSecondaryTracks)
                {
                    if (!string.IsNullOrWhiteSpace(romExt) && NonRomOrAudioExtensions.Contains(romExt))
                    {
                        return false;
                    }
                }

                if (rejectSecondaryTracks && SecondaryTrackRegex.IsMatch(romFileName))
                {
                    return false;
                }
            }

            if (allowProseOverride)
            {
                rawName = blockOrGameName;
                if (!string.IsNullOrWhiteSpace(romName))
                {
                    var romClean = StripKnownRomExtension(Path.GetFileName(romName.Replace('\\', '/')));
                    var romHasExtraTag =
                        !string.IsNullOrWhiteSpace(rawName) &&
                        ((romClean.Contains("(Aftermarket)", StringComparison.OrdinalIgnoreCase) && !rawName.Contains("(Aftermarket)", StringComparison.OrdinalIgnoreCase)) ||
                         (romClean.Contains("(Unl)", StringComparison.OrdinalIgnoreCase) && !rawName.Contains("(Unl)", StringComparison.OrdinalIgnoreCase)) ||
                         (romClean.Contains("(Pirate)", StringComparison.OrdinalIgnoreCase) && !rawName.Contains("(Pirate)", StringComparison.OrdinalIgnoreCase)) ||
                         (romClean.Contains("(Homebrew)", StringComparison.OrdinalIgnoreCase) && !rawName.Contains("(Homebrew)", StringComparison.OrdinalIgnoreCase)));
                    if (string.IsNullOrWhiteSpace(rawName) ||
                        DatParserService.LooksLikeProseDescription(rawName) ||
                        (romHasExtraTag && (rejectSecondaryTracks || !SecondaryTrackRegex.IsMatch(romClean))))
                    {
                        rawName = romClean;
                    }
                }

                if (!string.IsNullOrWhiteSpace(rawName))
                {
                    rawName = StripKnownRomExtension(Path.GetFileName(rawName.Replace('\\', '/')));
                }
            }
            else if (rejectSecondaryTracks)
            {
                rawName = StripKnownRomExtension(romName);
            }
            else
            {
                rawName = blockOrGameName;
                if (!isHackOrHomebrewFeed && !string.IsNullOrWhiteSpace(romName))
                {
                    var strippedRomName = StripKnownRomExtension(romName);
                    if (!string.IsNullOrWhiteSpace(strippedRomName) &&
                        !string.IsNullOrWhiteSpace(blockOrGameName) &&
                        strippedRomName.Length >= blockOrGameName.Length &&
                        (strippedRomName.Contains(' ') || strippedRomName.Contains('(')) &&
                        IsValidGameTitle(strippedRomName) &&
                        !strippedRomName.Contains("(Track", StringComparison.OrdinalIgnoreCase) &&
                        !strippedRomName.Contains("[Track", StringComparison.OrdinalIgnoreCase))
                    {
                        rawName = strippedRomName;
                    }
                }
            }

            if (string.IsNullOrWhiteSpace(rawName))
            {
                return false;
            }

            rawName = StripTrackOne(rawName);
            if (rawName.EndsWith("_pad", StringComparison.OrdinalIgnoreCase))
            {
                rawName = rawName.Substring(0, rawName.Length - 4).TrimEnd();
            }

            rawName = RomParser.CleanIndexPrefix(rawName);

            if (!string.IsNullOrWhiteSpace(explicitRegion))
            {
                var resolvedDatRegion = ResolveCatalogRegionLabel(explicitRegion, null, null, rawName);
                rawName = EnsureGeographicRegionTag(rawName, rawName, resolvedDatRegion);
            }

            var blockClean = !string.IsNullOrWhiteSpace(blockOrGameName) ? StripTrackOne(blockOrGameName) : null;

            if (string.IsNullOrWhiteSpace(rawName) ||
                rawName.StartsWith("[BIOS]", StringComparison.OrdinalIgnoreCase) ||
                RegionHelper.IsBios(rawName) ||
                !IsValidGameTitle(rawName, allowBadDumpTags))
            {
                return false;
            }

            if (allowProseOverride && DatParserService.LooksLikeProseDescription(rawName))
            {
                return false;
            }

            if (!string.IsNullOrWhiteSpace(blockClean))
            {
                if (blockClean.StartsWith("[BIOS]", StringComparison.OrdinalIgnoreCase) ||
                    RegionHelper.IsBios(blockOrGameName))
                {
                    return false;
                }

                if ((!allowProseOverride || !DatParserService.LooksLikeProseDescription(blockOrGameName)) &&
                    !IsValidGameTitle(blockClean, allowBadDumpTags))
                {
                    return false;
                }
            }

            if (!string.IsNullOrWhiteSpace(romName) &&
                (RegionHelper.IsBios(romName) || (rejectSecondaryTracks && !IsValidGameTitle(romName, allowBadDumpTags))))
            {
                return false;
            }

            if (!string.IsNullOrWhiteSpace(smdbPath) &&
                (RegionHelper.IsBios(smdbPath) || (rejectSecondaryTracks && !IsValidGameTitle(smdbPath, allowBadDumpTags))))
            {
                return false;
            }

            if (appendEncryptedTag &&
                sourceLabel != null &&
                sourceLabel.Contains("(Encrypted)", StringComparison.OrdinalIgnoreCase) &&
                !rawName.Contains("(Encrypted)", StringComparison.OrdinalIgnoreCase))
            {
                rawName = $"{rawName} (Encrypted)";
            }

            return true;
        }
    }
}
