using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Controllarr.Common.Http;
using Controllarr.Core.Games;
using Controllarr.Core.MetadataSource.Game;
using Controllarr.Core.Platforms;
using Controllarr.Core.RootFolders;
using Newtonsoft.Json;

namespace Controllarr.Core.Bios
{
    public partial class BiosService
    {
        private void PopulatePlatformBiosStatus(List<BiosFile> catalog, string requestedPlatformSlug = null)
        {
            var preloadedSeries = _seriesService?.GetAllSeries() ?? new List<Platform>();
            var preloadedRootFolders = _rootFolderService?.All();
            var resolvedDirByPlatform = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            foreach (var entry in catalog)
            {
                entry.PlatformTitle = PlatformDisplayNames.TryGetValue(entry.GamePlatform, out var display)
                    ? display
                    : (!string.IsNullOrWhiteSpace(entry.PlatformTitle) ? entry.PlatformTitle : entry.GamePlatform.ToUpperInvariant());
                entry.DownloadUrl = BuildCandidateDownloadUrls(entry).FirstOrDefault();

                if (!resolvedDirByPlatform.TryGetValue(entry.GamePlatform, out var biosDir))
                {
                    biosDir = ResolveTargetBiosDirectory(entry.GamePlatform, requestedPlatformSlug, preloadedSeries, preloadedRootFolders);
                    resolvedDirByPlatform[entry.GamePlatform] = biosDir;
                }

                if (!string.IsNullOrWhiteSpace(biosDir))
                {
                    var candidatePath = Path.Combine(biosDir, entry.FileName);
                    var foundPath = candidatePath;
                    var exists = File.Exists(candidatePath);

                    if (!exists)
                    {
                        var lowercaseDir = biosDir.EndsWith("BIOS", StringComparison.Ordinal)
                            ? string.Concat(biosDir.AsSpan(0, biosDir.Length - 4), "bios")
                            : biosDir;
                        var lowercaseCandidate = Path.Combine(lowercaseDir, entry.FileName);
                        if (File.Exists(lowercaseCandidate))
                        {
                            foundPath = lowercaseCandidate;
                            exists = true;
                        }
                    }

                    entry.FullPath = foundPath;
                    entry.ResolvedPath = FormatDisplayPath(foundPath, preloadedRootFolders);
                    if (exists)
                    {
                        var valid = VerifyBios(foundPath, entry.ExpectedMd5, entry.ExpectedSha1);
                        if (!valid && IsCompressedArchive(foundPath) && !entry.FileName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                        {
                            var targetRawPath = Path.Combine(Path.GetDirectoryName(foundPath) ?? biosDir, entry.FileName);
                            valid = TryExtractBiosFromArchive(foundPath, targetRawPath, entry);
                            if (valid)
                            {
                                entry.FullPath = targetRawPath;
                                entry.ResolvedPath = FormatDisplayPath(targetRawPath, preloadedRootFolders);
                            }
                        }

                        if (valid)
                        {
                            entry.IsVerified = true;
                            entry.Status = 1;
                        }
                        else
                        {
                            _logger.Debug("BIOS file {0} at {1} failed hash verification; marking as mismatched.", entry.FileName, foundPath);
                            entry.IsVerified = false;
                            entry.Status = 2;
                        }
                    }
                }
            }
        }

        private Platform FindMatchingSeries(string gamePlatform, string requestedPlatformSlug = null, IReadOnlyList<Platform> preloadedSeries = null)
        {
            var allSeries = preloadedSeries ?? _seriesService?.GetAllSeries();
            if (allSeries == null || allSeries.Count == 0)
            {
                return null;
            }

            if (!string.IsNullOrWhiteSpace(requestedPlatformSlug))
            {
                var directMatch = allSeries.FirstOrDefault(s =>
                    string.Equals(s.TitleSlug, requestedPlatformSlug.Trim(), StringComparison.OrdinalIgnoreCase));
                if (directMatch != null)
                {
                    return directMatch;
                }
            }

            return allSeries.FirstOrDefault(s =>
                !string.IsNullOrWhiteSpace(s.TitleSlug) &&
                string.Equals(ResolveBiosGroupKey(s.TitleSlug), gamePlatform, StringComparison.OrdinalIgnoreCase));
        }

        private string ResolveTargetBiosDirectory(
            string gamePlatform,
            string requestedPlatformSlug = null,
            IReadOnlyList<Platform> preloadedSeries = null,
            IReadOnlyList<RootFolder> preloadedRootFolders = null)
        {
            try
            {
                var matchedSeries = FindMatchingSeries(gamePlatform, requestedPlatformSlug, preloadedSeries);
                if (matchedSeries != null && !string.IsNullOrWhiteSpace(matchedSeries.Path) &&
                    string.Equals(ResolveBiosGroupKey(matchedSeries.TitleSlug ?? string.Empty), gamePlatform, StringComparison.OrdinalIgnoreCase))
                {
                    return Path.Combine(matchedSeries.Path, "BIOS");
                }

                var rootFolders = preloadedRootFolders ?? _rootFolderService?.All();
                if (rootFolders != null)
                {
                    var firstRoot = rootFolders.FirstOrDefault(r => !string.IsNullOrWhiteSpace(r.Path));
                    if (firstRoot != null)
                    {
                        var folderName = PlatformDisplayNames.TryGetValue(gamePlatform, out var title)
                            ? title.Split('(')[0].Replace("/", "-").Trim()
                            : gamePlatform;
                        return Path.Combine(firstRoot.Path, folderName, "BIOS");
                    }
                }

                if (_appFolderInfo != null && !string.IsNullOrWhiteSpace(_appFolderInfo.AppDataFolder))
                {
                    return Path.Combine(_appFolderInfo.AppDataFolder, "bios", gamePlatform);
                }
            }
            catch (Exception ex)
            {
                _logger.Debug(ex, "Could not resolve platform BIOS folder for {0}", gamePlatform);
            }

            return null;
        }

        private string FormatDisplayPath(string fullPath, IReadOnlyList<RootFolder> preloadedRootFolders = null)
        {
            if (string.IsNullOrWhiteSpace(fullPath))
            {
                return string.Empty;
            }

            try
            {
                var rootFolders = preloadedRootFolders ?? _rootFolderService?.All();
                if (rootFolders != null)
                {
                    var matchingRoot = rootFolders.FirstOrDefault(r =>
                        !string.IsNullOrWhiteSpace(r.Path) &&
                        fullPath.StartsWith(r.Path, StringComparison.OrdinalIgnoreCase));

                    if (matchingRoot != null)
                    {
                        var rootDirName = Path.GetFileName(matchingRoot.Path.TrimEnd('/', '\\'));
                        var relPart = fullPath.Substring(matchingRoot.Path.Length).TrimStart('/', '\\');
                        return Path.Combine(rootDirName, relPart).Replace('\\', '/');
                    }
                }
            }
            catch (ArgumentException ex)
            {
                _logger?.Trace(ex, "Unable to format relative BIOS display path for {0}", fullPath);

                // Fallback to fullPath
            }

            return fullPath.Replace('\\', '/');
        }

        public int SyncFirmwareUpdates(IEnumerable<string> platformSlugs = null)
        {
            if (_httpClient == null)
            {
                return 0;
            }

            var requestedGroups = platformSlugs?
                .Where(s => !string.IsNullOrWhiteSpace(s))
                .Select(ResolveBiosGroupKey)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            var targetSources = DarthsternieFirmwareArchive.SourceUrlsByPlatform
                .Where(kvp => requestedGroups == null || requestedGroups.Count == 0 || requestedGroups.Contains(kvp.Key))
                .ToList();

            if (targetSources.Count == 0)
            {
                return 0;
            }

            EnsureDarthsternieCacheLoaded();
            var discoveredByPlatform = new Dictionary<string, List<DarthsternieFirmwareEntry>>(StringComparer.OrdinalIgnoreCase);
            var totalSynced = 0;

            foreach (var (platformKey, sourceUrl) in targetSources)
            {
                try
                {
                    var request = new HttpRequest(sourceUrl)
                    {
                        AllowAutoRedirect = true,
                        RequestTimeout = TimeSpan.FromSeconds(30)
                    };
                    var response = _httpClient.Get(request);
                    if (response != null && !response.HasHttpError && !string.IsNullOrWhiteSpace(response.Content))
                    {
                        var parsed = DarthsternieFirmwareArchive.ParseFirmwareRows(platformKey, response.Content);
                        discoveredByPlatform[platformKey] = parsed;
                        totalSynced += parsed.Count;
                    }
                }
                catch (Exception ex)
                {
                    _logger?.Warn(ex, "Failed to check Darthsternie firmware archive for {0} at {1}", platformKey, sourceUrl);
                }
            }

            if (discoveredByPlatform.Count > 0)
            {
                lock (_firmwareSyncLock)
                {
                    var merged = _syncedFirmwareEntries
                        .Where(e => !discoveredByPlatform.ContainsKey(e.GamePlatform))
                        .ToList();
                    foreach (var entries in discoveredByPlatform.Values)
                    {
                        merged.AddRange(entries);
                    }

                    _syncedFirmwareEntries = merged;
                    _firmwareCacheLoaded = true;
                    SaveDarthsternieCache(merged);
                }
            }

            return totalSynced;
        }

        private void AppendDatDiscoveredBiosEntries(List<BiosFile> catalog, string platformSlug)
        {
            if (catalog == null || _datCacheService == null || string.IsNullOrWhiteSpace(platformSlug))
            {
                return;
            }

            try
            {
                var trimmedSlug = platformSlug.Trim();
                PlatformCatalogEntry platformEntry = null;
                _gameCatalogService?.TryGetPlatformEntryBySlug(trimmedSlug, out platformEntry);

                var datEntries = _datCacheService.GetEntriesForPlatform(
                    trimmedSlug,
                    platformEntry?.Name,
                    platformEntry?.LibretroSystemName);

                if (datEntries == null || datEntries.Count == 0)
                {
                    return;
                }

                var biosGroupKey = ResolveBiosGroupKey(trimmedSlug);
                var existingMd5s = new HashSet<string>(
                    catalog.Where(b => !string.IsNullOrWhiteSpace(b.ExpectedMd5))
                           .Select(b => b.ExpectedMd5.Trim().ToLowerInvariant()),
                    StringComparer.OrdinalIgnoreCase);
                var existingSha1s = new HashSet<string>(
                    catalog.Where(b => !string.IsNullOrWhiteSpace(b.ExpectedSha1))
                           .Select(b => b.ExpectedSha1.Trim().ToLowerInvariant()),
                    StringComparer.OrdinalIgnoreCase);
                var existingFileNames = new HashSet<string>(
                    catalog.Where(b => !string.IsNullOrWhiteSpace(b.FileName))
                           .Select(b => Path.GetFileName(b.FileName.Replace('\\', '/'))),
                    StringComparer.OrdinalIgnoreCase);

                foreach (var entry in datEntries)
                {
                    if (entry == null || !RegionHelper.IsBios(entry.GameName, entry.RomName, null, entry.SmdbPath))
                    {
                        continue;
                    }

                    var rawFileName = !string.IsNullOrWhiteSpace(entry.RomName) ? entry.RomName : entry.GameName;
                    var cleanFileName = !string.IsNullOrWhiteSpace(rawFileName)
                        ? Path.GetFileName(rawFileName.Replace('\\', '/').Trim())
                        : null;

                    if (string.IsNullOrWhiteSpace(cleanFileName))
                    {
                        continue;
                    }

                    var md5 = entry.Md5?.Trim().ToLowerInvariant() ?? string.Empty;
                    var sha1 = entry.Sha1?.Trim().ToLowerInvariant() ?? string.Empty;

                    if ((!string.IsNullOrEmpty(md5) && existingMd5s.Contains(md5)) ||
                        (!string.IsNullOrEmpty(sha1) && existingSha1s.Contains(sha1)) ||
                        existingFileNames.Contains(cleanFileName))
                    {
                        continue;
                    }

                    if (!string.IsNullOrEmpty(md5))
                    {
                        existingMd5s.Add(md5);
                    }

                    if (!string.IsNullOrEmpty(sha1))
                    {
                        existingSha1s.Add(sha1);
                    }

                    existingFileNames.Add(cleanFileName);

                    catalog.Add(new BiosFile
                    {
                        GamePlatform = biosGroupKey,
                        PlatformTitle = platformEntry?.Name ?? trimmedSlug,
                        FileName = cleanFileName,
                        ExpectedMd5 = md5,
                        ExpectedSha1 = sha1,
                        Description = !string.IsNullOrWhiteSpace(entry.GameName) ? entry.GameName : "System BIOS / Firmware",
                        IsRequired = false
                    });
                }
            }
            catch (Exception ex)
            {
                _logger?.Debug(ex, "Unable to append DAT-discovered BIOS entries for {0}", platformSlug);
            }
        }

        private IEnumerable<BiosFile> GetEffectiveCatalogEntries()
        {
            EnsureDarthsternieCacheLoaded();
            var result = CanonicalBiosCatalog.Select(CloneBiosFile).ToList();

            List<DarthsternieFirmwareEntry> snapshot;
            lock (_firmwareSyncLock)
            {
                snapshot = _syncedFirmwareEntries.ToList();
            }

            if (snapshot.Count == 0)
            {
                return result;
            }

            foreach (var firmware in snapshot)
            {
                var existing = result.FirstOrDefault(b =>
                    string.Equals(b.GamePlatform, firmware.GamePlatform, StringComparison.OrdinalIgnoreCase) &&
                    (string.Equals(b.FileName, firmware.FileName, StringComparison.OrdinalIgnoreCase) ||
                     (!string.IsNullOrWhiteSpace(b.ExpectedMd5) &&
                      string.Equals(b.ExpectedMd5, firmware.ExpectedMd5, StringComparison.OrdinalIgnoreCase))));

                if (existing != null)
                {
                    if (string.IsNullOrWhiteSpace(existing.DownloadUrl) && firmware.DownloadUrls.Count > 0)
                    {
                        existing.DownloadUrl = firmware.DownloadUrls[0];
                    }

                    continue;
                }

                // Single-filename platforms (PS3/PS Vita) accept all versions as alternate hashes on the canonical entry.
                if (string.Equals(firmware.GamePlatform, "ps3", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(firmware.GamePlatform, "psvita", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                result.Add(new BiosFile
                {
                    GamePlatform = firmware.GamePlatform,
                    FileName = firmware.FileName,
                    ExpectedMd5 = firmware.ExpectedMd5,
                    ExpectedSha1 = string.Empty,
                    Description = firmware.Description,
                    IsRequired = false,
                    DownloadUrl = firmware.DownloadUrls.FirstOrDefault()
                });
            }

            return result;
        }

        private List<string> GetDynamicFirmwareDownloadUrls(BiosFile entry)
        {
            var urls = new List<string>();
            if (entry == null)
            {
                return urls;
            }

            EnsureDarthsternieCacheLoaded();
            lock (_firmwareSyncLock)
            {
                var platformMatches = _syncedFirmwareEntries
                    .Where(f => string.Equals(f.GamePlatform, entry.GamePlatform, StringComparison.OrdinalIgnoreCase))
                    .ToList();

                List<DarthsternieFirmwareEntry> matchedEntries = null;
                if (!string.IsNullOrWhiteSpace(entry.ExpectedMd5))
                {
                    matchedEntries = platformMatches
                        .Where(f => string.Equals(f.ExpectedMd5, entry.ExpectedMd5, StringComparison.OrdinalIgnoreCase))
                        .ToList();
                }

                if (matchedEntries == null || matchedEntries.Count == 0)
                {
                    matchedEntries = platformMatches
                        .Where(f => string.Equals(f.FileName, entry.FileName, StringComparison.OrdinalIgnoreCase))
                        .ToList();
                }

                foreach (var firmware in matchedEntries)
                {
                    foreach (var url in firmware.DownloadUrls)
                    {
                        if (!string.IsNullOrWhiteSpace(url) && !urls.Contains(url, StringComparer.OrdinalIgnoreCase))
                        {
                            urls.Add(url);
                        }
                    }
                }
            }

            return urls;
        }

        private string GetDarthsternieCachePath()
        {
            if (string.IsNullOrWhiteSpace(_appFolderInfo?.AppDataFolder))
            {
                return null;
            }

            return Path.Combine(_appFolderInfo.AppDataFolder, "darthsternie-firmwares.json");
        }

        private void EnsureDarthsternieCacheLoaded()
        {
            lock (_firmwareSyncLock)
            {
                if (_firmwareCacheLoaded)
                {
                    return;
                }

                _firmwareCacheLoaded = true;
                var cachePath = GetDarthsternieCachePath();
                if (string.IsNullOrWhiteSpace(cachePath) || !File.Exists(cachePath))
                {
                    return;
                }

                try
                {
                    var json = File.ReadAllText(cachePath);
                    var parsed = JsonConvert.DeserializeObject<List<DarthsternieFirmwareEntry>>(json);
                    if (parsed != null)
                    {
                        _syncedFirmwareEntries = parsed;
                    }
                }
                catch (Exception ex)
                {
                    _logger?.Warn(ex, "Failed to load cached Darthsternie firmware list from {0}", cachePath);
                }
            }
        }

        private void SaveDarthsternieCache(List<DarthsternieFirmwareEntry> entries)
        {
            var cachePath = GetDarthsternieCachePath();
            if (string.IsNullOrWhiteSpace(cachePath))
            {
                return;
            }

            try
            {
                var dir = Path.GetDirectoryName(cachePath);
                if (!string.IsNullOrWhiteSpace(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                var json = JsonConvert.SerializeObject(entries, Formatting.Indented);
                File.WriteAllText(cachePath, json);
            }
            catch (Exception ex)
            {
                _logger?.Warn(ex, "Failed to persist Darthsternie firmware cache to {0}", cachePath);
            }
        }

        private static BiosFile CloneBiosFile(BiosFile source)
        {
            return new BiosFile
            {
                GamePlatform = source.GamePlatform,
                PlatformTitle = source.PlatformTitle,
                FileName = source.FileName,
                ExpectedMd5 = source.ExpectedMd5,
                ExpectedSha1 = source.ExpectedSha1,
                Description = source.Description,
                IsRequired = source.IsRequired,
                IsVerified = source.IsVerified,
                Status = source.Status,
                ResolvedPath = source.ResolvedPath,
                FullPath = source.FullPath,
                DownloadUrl = source.DownloadUrl
            };
        }
    }
}
