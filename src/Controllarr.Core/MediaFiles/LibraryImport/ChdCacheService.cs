using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Controllarr.Common;
using Controllarr.Common.EnvironmentInfo;
using Controllarr.Core.Dat;
using Controllarr.Core.MediaFiles.Disc;
using Newtonsoft.Json;
using NLog;

namespace Controllarr.Core.MediaFiles.LibraryImport
{
    public class ChdCacheService : IChdCacheService
    {
        private const int UnverifiedChdCacheSchemaVersion = 2;

        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

        private readonly ConcurrentDictionary<string, (long Length, long LastWriteTicks)> _unverifiedChdCache =
            new(PathEqualityComparer.Instance);
        private readonly ConcurrentDictionary<string, VerifiedChdCacheEntry> _verifiedChdCache =
            new(StringComparer.OrdinalIgnoreCase);
        private readonly object _unverifiedChdCachePersistLock = new();
        private readonly object _verifiedChdCachePersistLock = new();
        private readonly IFileHashCacheService _fileHashCacheService;

        private string _unverifiedChdCacheFilePath;
        private bool _unverifiedChdCacheLoaded;
        private string _verifiedChdCacheFilePath;
        private bool _verifiedChdCacheLoaded;

        public ChdCacheService(
            IAppFolderInfo appFolderInfo = null,
            IFileHashCacheService fileHashCacheService = null)
        {
            _fileHashCacheService = fileHashCacheService ?? FileHashCacheStore.DefaultInstance;

            if (appFolderInfo != null && !string.IsNullOrWhiteSpace(appFolderInfo.AppDataFolder))
            {
                ConfigureUnverifiedChdCachePath(Path.Combine(appFolderInfo.AppDataFolder, "unverified_chd_cache.json"));
                ConfigureVerifiedChdCachePath(Path.Combine(appFolderInfo.AppDataFolder, "verified_chd_cache.json"));
            }
        }

        public void ClearUnverifiedChdCache()
        {
            List<string> unverifiedPaths;
            lock (_unverifiedChdCachePersistLock)
            {
                unverifiedPaths = _unverifiedChdCache.Keys.ToList();
                _unverifiedChdCache.Clear();
                _unverifiedChdCacheLoaded = false;

                if (!string.IsNullOrWhiteSpace(_unverifiedChdCacheFilePath))
                {
                    try
                    {
                        if (File.Exists(_unverifiedChdCacheFilePath))
                        {
                            File.Delete(_unverifiedChdCacheFilePath);
                        }
                    }
                    catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException)
                    {
                        Logger.Trace(ex, "Unable to delete unverified CHD cache {0}", _unverifiedChdCacheFilePath);
                    }
                }
            }

            if (unverifiedPaths.Count > 0)
            {
                _fileHashCacheService.Remove(unverifiedPaths);
            }
        }

        public void ClearVerifiedChdCache()
        {
            lock (_verifiedChdCachePersistLock)
            {
                _verifiedChdCache.Clear();
                _verifiedChdCacheLoaded = false;

                if (!string.IsNullOrWhiteSpace(_verifiedChdCacheFilePath))
                {
                    try
                    {
                        if (File.Exists(_verifiedChdCacheFilePath))
                        {
                            File.Delete(_verifiedChdCacheFilePath);
                        }
                    }
                    catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException)
                    {
                        Logger.Trace(ex, "Unable to delete verified CHD cache {0}", _verifiedChdCacheFilePath);
                    }
                }
            }
        }

        public bool IsUnverifiedChdUnchanged(string chdPath, long length, long lastWriteTicks)
        {
            if (string.IsNullOrWhiteSpace(chdPath))
            {
                return false;
            }

            EnsureUnverifiedChdCacheLoaded();
            return _unverifiedChdCache.TryGetValue(chdPath, out var cachedStamp) &&
                   cachedStamp.Length == length &&
                   cachedStamp.LastWriteTicks == lastWriteTicks;
        }

        public void MarkUnverifiedChd(string chdPath, long length, long lastWriteTicks)
        {
            if (string.IsNullOrWhiteSpace(chdPath))
            {
                return;
            }

            EnsureUnverifiedChdCacheLoaded();
            if (_unverifiedChdCache.Count > 4096)
            {
                _unverifiedChdCache.Clear();
            }

            _unverifiedChdCache[chdPath] = (length, lastWriteTicks);
            PersistUnverifiedChdCache();
        }

        public void RemoveUnverifiedChd(string chdPath)
        {
            if (string.IsNullOrWhiteSpace(chdPath))
            {
                return;
            }

            if (_unverifiedChdCache.TryRemove(chdPath, out _))
            {
                PersistUnverifiedChdCache();
            }
        }

        public bool TryGetVerifiedChdHashes(string chdSha1, out Dictionary<string, string> hashes)
        {
            hashes = null;
            if (string.IsNullOrWhiteSpace(chdSha1))
            {
                return false;
            }

            EnsureVerifiedChdCacheLoaded();
            if (!_verifiedChdCache.TryGetValue(chdSha1, out var cachedVerified))
            {
                return false;
            }

            var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (!string.IsNullOrWhiteSpace(cachedVerified.Crc32))
            {
                result["CRC32"] = cachedVerified.Crc32;
            }

            if (!string.IsNullOrWhiteSpace(cachedVerified.Md5))
            {
                result["MD5"] = cachedVerified.Md5;
            }

            if (!string.IsNullOrWhiteSpace(cachedVerified.Sha1))
            {
                result["SHA-1"] = cachedVerified.Sha1;
            }

            if (!string.IsNullOrWhiteSpace(cachedVerified.Sha256))
            {
                result["SHA-256"] = cachedVerified.Sha256;
            }

            if (result.Count == 0)
            {
                return false;
            }

            hashes = result;
            return true;
        }

        public void RecordVerifiedChdHashes(
            string chdPath,
            IDictionary<string, string> verifiedHashes,
            IDatCacheService datCacheService = null)
        {
            if (string.IsNullOrWhiteSpace(chdPath) || verifiedHashes == null || verifiedHashes.Count == 0)
            {
                return;
            }

            if (!ChdHeaderReader.TryReadV5Sha1Hashes(chdPath, out var rawSha1, out var dataSha1))
            {
                return;
            }

            var primaryChdSha1 = !string.IsNullOrWhiteSpace(dataSha1) ? dataSha1 : rawSha1;
            if (string.IsNullOrWhiteSpace(primaryChdSha1))
            {
                return;
            }

            verifiedHashes.TryGetValue("CRC32", out var crc32);
            verifiedHashes.TryGetValue("MD5", out var md5);
            verifiedHashes.TryGetValue("SHA-1", out var sha1);
            verifiedHashes.TryGetValue("SHA-256", out var sha256);
            verifiedHashes.TryGetValue("ROM_NAME", out var romName);

            if (string.IsNullOrWhiteSpace(crc32) &&
                string.IsNullOrWhiteSpace(md5) &&
                string.IsNullOrWhiteSpace(sha1) &&
                string.IsNullOrWhiteSpace(sha256))
            {
                return;
            }

            EnsureVerifiedChdCacheLoaded();
            if (_verifiedChdCache.Count > 16384)
            {
                _verifiedChdCache.Clear();
            }

            var entry = new VerifiedChdCacheEntry
            {
                ChdDataSha1 = dataSha1,
                ChdRawSha1 = rawSha1,
                Crc32 = crc32?.Trim().ToLowerInvariant(),
                Md5 = md5?.Trim().ToLowerInvariant(),
                Sha1 = sha1?.Trim().ToLowerInvariant(),
                Sha256 = sha256?.Trim().ToLowerInvariant(),
                RomName = !string.IsNullOrWhiteSpace(romName) ? romName : Path.GetFileName(chdPath)
            };

            if (!string.IsNullOrWhiteSpace(dataSha1))
            {
                _verifiedChdCache[dataSha1] = entry;
            }

            if (!string.IsNullOrWhiteSpace(rawSha1) &&
                !string.Equals(rawSha1, dataSha1, StringComparison.OrdinalIgnoreCase))
            {
                _verifiedChdCache[rawSha1] = entry;
            }

            PersistVerifiedChdCache();

            if (datCacheService != null)
            {
                try
                {
                    var datMatch = datCacheService.FindBestMatch(crc32, md5, sha1, sha256);
                    if (datMatch != null && datMatch.Id > 0 && string.IsNullOrWhiteSpace(datMatch.ChdSha1))
                    {
                        datCacheService.SaveChdSha1(datMatch.Id, primaryChdSha1);
                    }
                }
                catch (Exception ex)
                {
                    Logger.Debug(ex, "Unable to persist CHD-SHA1 {0}", primaryChdSha1);
                }
            }
        }

        internal void ConfigureUnverifiedChdCachePath(string cacheFilePath)
        {
            lock (_unverifiedChdCachePersistLock)
            {
                var normalized = string.IsNullOrWhiteSpace(cacheFilePath) ? null : cacheFilePath;
                if (!string.Equals(_unverifiedChdCacheFilePath, normalized, StringComparison.OrdinalIgnoreCase))
                {
                    _unverifiedChdCacheFilePath = normalized;
                    _unverifiedChdCacheLoaded = false;
                }

                EnsureUnverifiedChdCacheLoaded();
            }
        }

        internal void ReloadUnverifiedChdCacheForTests()
        {
            lock (_unverifiedChdCachePersistLock)
            {
                _unverifiedChdCache.Clear();
                _unverifiedChdCacheLoaded = false;
                EnsureUnverifiedChdCacheLoaded();
            }
        }

        internal void ConfigureVerifiedChdCachePath(string cacheFilePath)
        {
            lock (_verifiedChdCachePersistLock)
            {
                var normalized = string.IsNullOrWhiteSpace(cacheFilePath) ? null : cacheFilePath;
                if (!string.Equals(_verifiedChdCacheFilePath, normalized, StringComparison.OrdinalIgnoreCase))
                {
                    _verifiedChdCacheFilePath = normalized;
                    _verifiedChdCacheLoaded = false;
                }

                EnsureVerifiedChdCacheLoaded();
            }
        }

        internal void ReloadVerifiedChdCacheForTests()
        {
            lock (_verifiedChdCachePersistLock)
            {
                _verifiedChdCache.Clear();
                _verifiedChdCacheLoaded = false;
                EnsureVerifiedChdCacheLoaded();
            }
        }

        private void EnsureUnverifiedChdCacheLoaded()
        {
            lock (_unverifiedChdCachePersistLock)
            {
                if (_unverifiedChdCacheLoaded)
                {
                    return;
                }

                _unverifiedChdCacheLoaded = true;
                if (string.IsNullOrWhiteSpace(_unverifiedChdCacheFilePath) || !File.Exists(_unverifiedChdCacheFilePath))
                {
                    return;
                }

                try
                {
                    var json = File.ReadAllText(_unverifiedChdCacheFilePath);
                    var document = JsonConvert.DeserializeObject<UnverifiedChdCacheDocument>(json);
                    if (document == null ||
                        document.SchemaVersion != UnverifiedChdCacheSchemaVersion ||
                        document.Entries == null)
                    {
                        _unverifiedChdCache.Clear();
                        PersistUnverifiedChdCache();
                        return;
                    }

                    foreach (var kvp in document.Entries)
                    {
                        if (!string.IsNullOrWhiteSpace(kvp.Key) && kvp.Value != null)
                        {
                            _unverifiedChdCache[kvp.Key] = (kvp.Value.Length, kvp.Value.LastWriteTicks);
                        }
                    }
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is JsonException || ex is ArgumentException)
                {
                    Logger.Debug(ex, "Unable to load unverified CHD cache {0}", _unverifiedChdCacheFilePath);
                }
            }
        }

        private void PersistUnverifiedChdCache()
        {
            lock (_unverifiedChdCachePersistLock)
            {
                if (string.IsNullOrWhiteSpace(_unverifiedChdCacheFilePath))
                {
                    return;
                }

                try
                {
                    var dir = Path.GetDirectoryName(_unverifiedChdCacheFilePath);
                    if (!string.IsNullOrWhiteSpace(dir))
                    {
                        Directory.CreateDirectory(dir);
                    }

                    var snapshot = new Dictionary<string, UnverifiedChdStamp>(PathEqualityComparer.Instance);
                    foreach (var kvp in _unverifiedChdCache)
                    {
                        snapshot[kvp.Key] = new UnverifiedChdStamp
                        {
                            Length = kvp.Value.Length,
                            LastWriteTicks = kvp.Value.LastWriteTicks
                        };
                    }

                    var document = new UnverifiedChdCacheDocument
                    {
                        SchemaVersion = UnverifiedChdCacheSchemaVersion,
                        Entries = snapshot
                    };

                    var tempPath = _unverifiedChdCacheFilePath + ".tmp";
                    File.WriteAllText(tempPath, JsonConvert.SerializeObject(document));
                    File.Move(tempPath, _unverifiedChdCacheFilePath, overwrite: true);
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException)
                {
                    Logger.Debug(ex, "Unable to persist unverified CHD cache {0}", _unverifiedChdCacheFilePath);
                }
            }
        }

        private void EnsureVerifiedChdCacheLoaded()
        {
            lock (_verifiedChdCachePersistLock)
            {
                if (_verifiedChdCacheLoaded)
                {
                    return;
                }

                _verifiedChdCacheLoaded = true;
                if (string.IsNullOrWhiteSpace(_verifiedChdCacheFilePath) || !File.Exists(_verifiedChdCacheFilePath))
                {
                    return;
                }

                try
                {
                    var json = File.ReadAllText(_verifiedChdCacheFilePath);
                    var entries = JsonConvert.DeserializeObject<Dictionary<string, VerifiedChdCacheEntry>>(json);
                    if (entries == null)
                    {
                        return;
                    }

                    foreach (var kvp in entries)
                    {
                        if (!string.IsNullOrWhiteSpace(kvp.Key) && kvp.Value != null)
                        {
                            _verifiedChdCache[kvp.Key.Trim().ToLowerInvariant()] = kvp.Value;
                        }
                    }
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is JsonException || ex is ArgumentException)
                {
                    Logger.Debug(ex, "Unable to load verified CHD cache {0}", _verifiedChdCacheFilePath);
                }
            }
        }

        private void PersistVerifiedChdCache()
        {
            lock (_verifiedChdCachePersistLock)
            {
                if (string.IsNullOrWhiteSpace(_verifiedChdCacheFilePath))
                {
                    return;
                }

                try
                {
                    var dir = Path.GetDirectoryName(_verifiedChdCacheFilePath);
                    if (!string.IsNullOrWhiteSpace(dir))
                    {
                        Directory.CreateDirectory(dir);
                    }

                    var snapshot = new Dictionary<string, VerifiedChdCacheEntry>(StringComparer.OrdinalIgnoreCase);
                    foreach (var kvp in _verifiedChdCache)
                    {
                        snapshot[kvp.Key] = kvp.Value;
                    }

                    var tempPath = _verifiedChdCacheFilePath + ".tmp";
                    File.WriteAllText(tempPath, JsonConvert.SerializeObject(snapshot));
                    File.Move(tempPath, _verifiedChdCacheFilePath, overwrite: true);
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException)
                {
                    Logger.Debug(ex, "Unable to persist verified CHD cache {0}", _verifiedChdCacheFilePath);
                }
            }
        }

        private sealed class UnverifiedChdCacheDocument
        {
            public int SchemaVersion { get; set; }
            public Dictionary<string, UnverifiedChdStamp> Entries { get; set; }
        }

        private sealed class UnverifiedChdStamp
        {
            public long Length { get; set; }
            public long LastWriteTicks { get; set; }
        }

        private sealed class VerifiedChdCacheEntry
        {
            public string ChdDataSha1 { get; set; }
            public string ChdRawSha1 { get; set; }
            public string Crc32 { get; set; }
            public string Md5 { get; set; }
            public string Sha1 { get; set; }
            public string Sha256 { get; set; }
            public string RomName { get; set; }
        }
    }
}
