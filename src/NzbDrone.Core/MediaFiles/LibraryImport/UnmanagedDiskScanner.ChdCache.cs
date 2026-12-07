using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using NzbDrone.Common;
using NzbDrone.Core.Dat;
using NzbDrone.Core.MediaFiles.Disc;

namespace NzbDrone.Core.MediaFiles.LibraryImport
{
    public partial class UnmanagedDiskScanner
    {
        internal static void ClearUnverifiedChdCache()
        {
            List<string> unverifiedPaths;
            lock (UnverifiedChdCachePersistLock)
            {
                unverifiedPaths = UnverifiedChdCache.Keys.ToList();
                UnverifiedChdCache.Clear();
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
                        StaticLogger.Trace(ex, "Unable to delete unverified CHD cache {0}", _unverifiedChdCacheFilePath);
                    }
                }
            }

            if (unverifiedPaths.Count > 0)
            {
                FileHashCacheStore.Remove(unverifiedPaths);
            }
        }

        internal static void ConfigureUnverifiedChdCachePath(string cacheFilePath)
        {
            lock (UnverifiedChdCachePersistLock)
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

        internal static void ReloadUnverifiedChdCacheForTests()
        {
            lock (UnverifiedChdCachePersistLock)
            {
                UnverifiedChdCache.Clear();
                _unverifiedChdCacheLoaded = false;
                EnsureUnverifiedChdCacheLoaded();
            }
        }

        private static void EnsureUnverifiedChdCacheLoaded()
        {
            lock (UnverifiedChdCachePersistLock)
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
                        UnverifiedChdCache.Clear();
                        PersistUnverifiedChdCache();
                        return;
                    }

                    foreach (var kvp in document.Entries)
                    {
                        if (!string.IsNullOrWhiteSpace(kvp.Key) && kvp.Value != null)
                        {
                            UnverifiedChdCache[kvp.Key] = (kvp.Value.Length, kvp.Value.LastWriteTicks);
                        }
                    }
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is JsonException || ex is ArgumentException)
                {
                    StaticLogger.Debug(ex, "Unable to load unverified CHD cache {0}", _unverifiedChdCacheFilePath);
                }
            }
        }

        private static void PersistUnverifiedChdCache()
        {
            lock (UnverifiedChdCachePersistLock)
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
                    foreach (var kvp in UnverifiedChdCache)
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
                    StaticLogger.Debug(ex, "Unable to persist unverified CHD cache {0}", _unverifiedChdCacheFilePath);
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

        internal static void ClearVerifiedChdCache()
        {
            lock (VerifiedChdCachePersistLock)
            {
                VerifiedChdCache.Clear();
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
                        StaticLogger.Trace(ex, "Unable to delete verified CHD cache {0}", _verifiedChdCacheFilePath);
                    }
                }
            }
        }

        internal static void ConfigureVerifiedChdCachePath(string cacheFilePath)
        {
            lock (VerifiedChdCachePersistLock)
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

        internal static void ReloadVerifiedChdCacheForTests()
        {
            lock (VerifiedChdCachePersistLock)
            {
                VerifiedChdCache.Clear();
                _verifiedChdCacheLoaded = false;
                EnsureVerifiedChdCacheLoaded();
            }
        }

        private static void EnsureVerifiedChdCacheLoaded()
        {
            lock (VerifiedChdCachePersistLock)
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
                            VerifiedChdCache[kvp.Key.Trim().ToLowerInvariant()] = kvp.Value;
                        }
                    }
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is JsonException || ex is ArgumentException)
                {
                    StaticLogger.Debug(ex, "Unable to load verified CHD cache {0}", _verifiedChdCacheFilePath);
                }
            }
        }

        private static void PersistVerifiedChdCache()
        {
            lock (VerifiedChdCachePersistLock)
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
                    foreach (var kvp in VerifiedChdCache)
                    {
                        snapshot[kvp.Key] = kvp.Value;
                    }

                    var tempPath = _verifiedChdCacheFilePath + ".tmp";
                    File.WriteAllText(tempPath, JsonConvert.SerializeObject(snapshot));
                    File.Move(tempPath, _verifiedChdCacheFilePath, overwrite: true);
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException)
                {
                    StaticLogger.Debug(ex, "Unable to persist verified CHD cache {0}", _verifiedChdCacheFilePath);
                }
            }
        }

        internal static void RecordVerifiedChdHashes(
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
            if (VerifiedChdCache.Count > 16384)
            {
                VerifiedChdCache.Clear();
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
                VerifiedChdCache[dataSha1] = entry;
            }

            if (!string.IsNullOrWhiteSpace(rawSha1) &&
                !string.Equals(rawSha1, dataSha1, StringComparison.OrdinalIgnoreCase))
            {
                VerifiedChdCache[rawSha1] = entry;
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
                    StaticLogger.Debug(ex, "Unable to persist CHD-SHA1 {0}", primaryChdSha1);
                }
            }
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
