using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using Controllarr.Common.Http;
using Controllarr.Core.Dat;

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

        private static readonly ConcurrentDictionary<string, (int ConsecutiveFailures, DateTime OpenUntilUtc)> HostCircuitBreakers =
            new ConcurrentDictionary<string, (int ConsecutiveFailures, DateTime OpenUntilUtc)>(StringComparer.OrdinalIgnoreCase);

        private static readonly AsyncLocal<bool> InitialLaunchFastFailScope = new AsyncLocal<bool>();

        internal static IDisposable BeginInitialLaunchFastFailScope()
        {
            var previous = InitialLaunchFastFailScope.Value;
            InitialLaunchFastFailScope.Value = true;
            return new InitialLaunchFastFailScopeHandle(previous);
        }

        private sealed class InitialLaunchFastFailScopeHandle : IDisposable
        {
            private readonly bool _previous;
            private int _disposed;

            public InitialLaunchFastFailScopeHandle(bool previous)
            {
                _previous = previous;
            }

            public void Dispose()
            {
                if (Interlocked.Exchange(ref _disposed, 1) == 0)
                {
                    InitialLaunchFastFailScope.Value = _previous;
                }
            }
        }

        private static string GetHostCircuitKey(IHttpClient httpClient, string url)
        {
            if (Uri.TryCreate(url, UriKind.Absolute, out var uri) && !string.IsNullOrWhiteSpace(uri.Host))
            {
                return $"{RuntimeHelpers.GetHashCode(httpClient)}:{uri.Host}";
            }

            return null;
        }

        private static bool IsHostCircuitOpen(string hostKey)
        {
            if (string.IsNullOrWhiteSpace(hostKey) || !HostCircuitBreakers.TryGetValue(hostKey, out var state))
            {
                return false;
            }

            if (state.OpenUntilUtc > DateTime.UtcNow)
            {
                return true;
            }

            if (state.OpenUntilUtc != DateTime.MinValue)
            {
                HostCircuitBreakers.TryRemove(hostKey, out _);
            }

            return false;
        }

        private static void RecordHostSuccess(string hostKey)
        {
            if (!string.IsNullOrWhiteSpace(hostKey))
            {
                HostCircuitBreakers.TryRemove(hostKey, out _);
            }
        }

        private void RecordHostFailure(string hostKey, string hostName)
        {
            if (string.IsNullOrWhiteSpace(hostKey))
            {
                return;
            }

            var updated = HostCircuitBreakers.AddOrUpdate(
                hostKey,
                _ => (1, DateTime.MinValue),
                (_, prev) =>
                {
                    var count = prev.ConsecutiveFailures + 1;
                    var openUntil = count >= 2 ? DateTime.UtcNow.AddMinutes(5) : DateTime.MinValue;
                    return (count, openUntil);
                });

            if (updated.OpenUntilUtc > DateTime.UtcNow)
            {
                _logger?.Warn("Opening 5-minute circuit breaker for slow/unreachable DAT host '{0}' after {1} consecutive failures; remaining platforms will use fallback mirrors.", hostName, updated.ConsecutiveFailures);
            }
        }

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

            var fastFailEnabled = InitialLaunchFastFailScope.Value;
            var hostKey = GetHostCircuitKey(_httpClient, url);
            if (fastFailEnabled && IsHostCircuitOpen(hostKey))
            {
                _logger?.Debug("Skipping {0} for {1}: host circuit breaker is open.", url, platformName);
                return (null, null);
            }

            var isRedump = Uri.TryCreate(url, UriKind.Absolute, out var parsedUri) &&
                           parsedUri.Host.EndsWith("redump.org", StringComparison.OrdinalIgnoreCase);
            var effectiveTimeout = fastFailEnabled && isRedump && timeout > TimeSpan.FromSeconds(15)
                ? TimeSpan.FromSeconds(15)
                : timeout;
            var maxAttempts = fastFailEnabled && isRedump ? 2 : 3;
            Exception lastEx = null;
            var timedOutOrAborted = false;

            for (var attempt = 1; attempt <= maxAttempts; attempt++)
            {
                try
                {
                    var request = new HttpRequest(url)
                    {
                        SuppressHttpError = true,
                        RequestTimeout = effectiveTimeout
                    };

                    var response = _httpClient.Execute(request);
                    if (response != null && !response.HasHttpError &&
                        ((response.ResponseData != null && response.ResponseData.Length > 0) ||
                         !string.IsNullOrWhiteSpace(response.Content)))
                    {
                        RecordHostSuccess(hostKey);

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
                            RecordHostSuccess(hostKey);
                            break;
                        }
                    }
                }
                catch (Exception ex)
                {
                    lastEx = ex;
                    timedOutOrAborted = true;
                    _logger?.Warn(ex, "Catalog sync failed fetching {0} for {1} (attempt {2}/{3})", url, platformName, attempt, maxAttempts);
                }

                if (attempt < maxAttempts && RemoteFetchRetryBaseDelay > TimeSpan.Zero)
                {
                    System.Threading.Thread.Sleep(TimeSpan.FromMilliseconds(RemoteFetchRetryBaseDelay.TotalMilliseconds * attempt));
                }
            }

            if (fastFailEnabled && timedOutOrAborted)
            {
                RecordHostFailure(hostKey, parsedUri?.Host ?? url);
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
    }
}
