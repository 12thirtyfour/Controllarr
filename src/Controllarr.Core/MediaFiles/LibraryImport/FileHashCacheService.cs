using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using Controllarr.Common;
using Controllarr.Common.EnvironmentInfo;
using Controllarr.Core.Datastore;
using Dapper;
using Newtonsoft.Json;
using NLog;

namespace Controllarr.Core.MediaFiles.LibraryImport
{
    public class FileHashCacheService : IFileHashCacheService
    {
        private const int MaxInMemoryEntries = 50000;
        private const int FlushBatchSize = 50;

        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

        private readonly ConcurrentDictionary<string, FileHashCacheEntry> _memoryCache = new(PathEqualityComparer.Instance);
        private readonly ConcurrentDictionary<string, FileHashCacheEntry> _dirtyEntries = new(PathEqualityComparer.Instance);
        private readonly object _persistLock = new();

        private IMainDatabase _database;
        private string _legacyJsonPath;
        private bool _legacyJsonLoaded;
        private bool _legacyMigratedToDb;

        public FileHashCacheService(IMainDatabase database = null, IAppFolderInfo appFolderInfo = null)
        {
            _database = database;
            if (appFolderInfo != null && !string.IsNullOrWhiteSpace(appFolderInfo.AppDataFolder))
            {
                _legacyJsonPath = Path.GetFullPath(Path.Combine(appFolderInfo.AppDataFolder, "file_hash_cache.json"));
            }

            if (_database != null && !_legacyMigratedToDb && !string.IsNullOrWhiteSpace(_legacyJsonPath))
            {
                TryMigrateLegacyJsonToDatabase();
            }
        }

        internal void ConfigureDatabase(IMainDatabase database)
        {
            lock (_persistLock)
            {
                _database = database;
                if (_database != null && !_legacyMigratedToDb && !string.IsNullOrWhiteSpace(_legacyJsonPath))
                {
                    TryMigrateLegacyJsonToDatabase();
                }
            }
        }

        internal void ConfigureLegacyJsonPath(string cacheFilePath)
        {
            lock (_persistLock)
            {
                var normalized = string.IsNullOrWhiteSpace(cacheFilePath) ? null : Path.GetFullPath(cacheFilePath);
                if (!string.Equals(_legacyJsonPath, normalized, StringComparison.OrdinalIgnoreCase))
                {
                    _legacyJsonPath = normalized;
                    _legacyJsonLoaded = false;
                    _legacyMigratedToDb = false;
                }

                if (_database != null)
                {
                    TryMigrateLegacyJsonToDatabase();
                }
                else
                {
                    EnsureLegacyJsonLoaded();
                }
            }
        }

        public bool TryGet(
            string filePath,
            long fileLength,
            long lastWriteTicks,
            bool requireSha256,
            out Dictionary<string, string> hashes)
        {
            hashes = null;
            if (string.IsNullOrWhiteSpace(filePath))
            {
                return false;
            }

            if (_database == null)
            {
                EnsureLegacyJsonLoaded();
            }

            if (_memoryCache.TryGetValue(filePath, out var cached) &&
                cached.Length == fileLength &&
                cached.LastWriteTicks == lastWriteTicks &&
                (!requireSha256 || cached.IncludedSha256) &&
                cached.Hashes != null)
            {
                hashes = new Dictionary<string, string>(cached.Hashes, StringComparer.OrdinalIgnoreCase);
                return true;
            }

            var db = _database;
            if (db != null)
            {
                try
                {
                    using var connection = db.OpenConnection();
                    if (connection != null)
                    {
                        var row = connection.QueryFirstOrDefault<FileHashCacheDbRow>(
                            @"SELECT ""FileLength"", ""LastWriteTicks"", ""IncludedSha256"", ""HashesJson"" FROM ""FileHashCache"" WHERE ""FilePath"" = @FilePath",
                            new { FilePath = filePath });

                        if (row != null &&
                            row.FileLength == fileLength &&
                            row.LastWriteTicks == lastWriteTicks &&
                            (!requireSha256 || row.IncludedSha256) &&
                            !string.IsNullOrWhiteSpace(row.HashesJson))
                        {
                            var parsed = JsonConvert.DeserializeObject<Dictionary<string, string>>(row.HashesJson);
                            if (parsed != null && parsed.Count > 0)
                            {
                                var normalized = new Dictionary<string, string>(parsed, StringComparer.OrdinalIgnoreCase);
                                if (_memoryCache.Count >= MaxInMemoryEntries)
                                {
                                    _memoryCache.Clear();
                                }

                                _memoryCache[filePath] = new FileHashCacheEntry
                                {
                                    Length = row.FileLength,
                                    LastWriteTicks = row.LastWriteTicks,
                                    IncludedSha256 = row.IncludedSha256,
                                    Hashes = normalized
                                };

                                hashes = new Dictionary<string, string>(normalized, StringComparer.OrdinalIgnoreCase);
                                return true;
                            }
                        }

                        return false;
                    }
                }
                catch (Exception ex)
                {
                    Logger.Debug(ex, "FileHashCache database lookup failed for {0}", filePath);
                }
            }

            if (!string.IsNullOrWhiteSpace(_legacyJsonPath))
            {
                EnsureLegacyJsonLoaded();
                if (_memoryCache.TryGetValue(filePath, out var legacyCached) &&
                    legacyCached.Length == fileLength &&
                    legacyCached.LastWriteTicks == lastWriteTicks &&
                    (!requireSha256 || legacyCached.IncludedSha256) &&
                    legacyCached.Hashes != null)
                {
                    hashes = new Dictionary<string, string>(legacyCached.Hashes, StringComparer.OrdinalIgnoreCase);
                    return true;
                }
            }

            return false;
        }

        public void Set(
            string filePath,
            long fileLength,
            long lastWriteTicks,
            bool includedSha256,
            Dictionary<string, string> hashes)
        {
            if (string.IsNullOrWhiteSpace(filePath) || fileLength < 0 || hashes == null || hashes.Count == 0)
            {
                return;
            }

            if (_memoryCache.Count >= MaxInMemoryEntries)
            {
                _memoryCache.Clear();
            }

            var entry = new FileHashCacheEntry
            {
                Length = fileLength,
                LastWriteTicks = lastWriteTicks,
                IncludedSha256 = includedSha256,
                Hashes = new Dictionary<string, string>(hashes, StringComparer.OrdinalIgnoreCase)
            };

            _memoryCache[filePath] = entry;
            _dirtyEntries[filePath] = entry;

            if (_dirtyEntries.Count >= FlushBatchSize)
            {
                Flush();
            }
        }

        public void Flush()
        {
            lock (_persistLock)
            {
                var db = _database;
                if (db != null && FlushToDatabase(db))
                {
                    return;
                }

                FlushToLegacyJson();
            }
        }

        public void Remove(IEnumerable<string> filePaths)
        {
            if (filePaths == null)
            {
                return;
            }

            var pathsToRemove = new List<string>();
            foreach (var path in filePaths)
            {
                if (!string.IsNullOrWhiteSpace(path))
                {
                    pathsToRemove.Add(path);
                }
            }

            if (pathsToRemove.Count == 0)
            {
                return;
            }

            lock (_persistLock)
            {
                foreach (var path in pathsToRemove)
                {
                    _memoryCache.TryRemove(path, out _);
                    _dirtyEntries.TryRemove(path, out _);
                }

                var db = _database;
                if (db != null)
                {
                    try
                    {
                        using var connection = db.OpenConnection();
                        if (connection != null)
                        {
                            foreach (var path in pathsToRemove)
                            {
                                connection.Execute(
                                    @"DELETE FROM ""FileHashCache"" WHERE ""FilePath"" = @FilePath",
                                    new { FilePath = path });
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        Logger.Debug(ex, "FileHashCache database removal failed");
                    }
                }
                else if (!string.IsNullOrWhiteSpace(_legacyJsonPath) && _legacyJsonLoaded)
                {
                    FlushToLegacyJson();
                }
            }
        }

        public void PurgeUnverifiedChdEntries()
        {
            lock (_persistLock)
            {
                var keysToRemove = new List<string>();
                foreach (var kvp in _memoryCache)
                {
                    if (kvp.Key != null &&
                        kvp.Key.EndsWith(".chd", StringComparison.OrdinalIgnoreCase) &&
                        !HasTrackHash(kvp.Value?.Hashes))
                    {
                        keysToRemove.Add(kvp.Key);
                    }
                }

                foreach (var key in keysToRemove)
                {
                    _memoryCache.TryRemove(key, out _);
                }

                var dirtyKeysToRemove = new List<string>();
                foreach (var kvp in _dirtyEntries)
                {
                    if (kvp.Key != null &&
                        kvp.Key.EndsWith(".chd", StringComparison.OrdinalIgnoreCase) &&
                        !HasTrackHash(kvp.Value?.Hashes))
                    {
                        dirtyKeysToRemove.Add(kvp.Key);
                    }
                }

                foreach (var key in dirtyKeysToRemove)
                {
                    _dirtyEntries.TryRemove(key, out _);
                }

                var db = _database;
                if (db != null)
                {
                    try
                    {
                        using var connection = db.OpenConnection();
                        connection?.Execute(
                            @"DELETE FROM ""FileHashCache""
                              WHERE LOWER(""FilePath"") LIKE '%.chd'
                                AND ""HashesJson"" NOT LIKE '%""SHA-1""%'
                                AND ""HashesJson"" NOT LIKE '%""CRC32""%'
                                AND ""HashesJson"" NOT LIKE '%""MD5""%'
                                AND ""HashesJson"" NOT LIKE '%""SHA-256""%'");
                    }
                    catch (Exception ex)
                    {
                        Logger.Debug(ex, "FileHashCache unverified CHD purge failed");
                    }
                }
                else if (!string.IsNullOrWhiteSpace(_legacyJsonPath) && _legacyJsonLoaded)
                {
                    FlushToLegacyJson();
                }
            }
        }

        private static bool HasTrackHash(Dictionary<string, string> hashes)
        {
            if (hashes == null || hashes.Count == 0)
            {
                return false;
            }

            return (hashes.TryGetValue("CRC32", out var crc) && !string.IsNullOrWhiteSpace(crc)) ||
                   (hashes.TryGetValue("MD5", out var md5) && !string.IsNullOrWhiteSpace(md5)) ||
                   (hashes.TryGetValue("SHA-1", out var sha1) && !string.IsNullOrWhiteSpace(sha1)) ||
                   (hashes.TryGetValue("SHA-256", out var sha256) && !string.IsNullOrWhiteSpace(sha256));
        }

        public void Clear()
        {
            lock (_persistLock)
            {
                _memoryCache.Clear();
                _dirtyEntries.Clear();
                _legacyJsonLoaded = false;

                if (!string.IsNullOrWhiteSpace(_legacyJsonPath))
                {
                    try
                    {
                        if (File.Exists(_legacyJsonPath))
                        {
                            File.Delete(_legacyJsonPath);
                        }
                    }
                    catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException)
                    {
                        Logger.Trace(ex, "Unable to delete legacy FileHashCache JSON {0}", _legacyJsonPath);
                    }
                }

                var db = _database;
                if (db != null)
                {
                    try
                    {
                        using var connection = db.OpenConnection();
                        connection.Execute(@"DELETE FROM ""FileHashCache""");
                    }
                    catch (Exception ex)
                    {
                        Logger.Debug(ex, "FileHashCache database clear failed");
                    }
                }
            }
        }

        internal void ClearMemoryOnlyForTests()
        {
            lock (_persistLock)
            {
                _memoryCache.Clear();
                _dirtyEntries.Clear();
                _legacyJsonLoaded = false;
            }
        }

        internal void ReloadForTests()
        {
            lock (_persistLock)
            {
                _memoryCache.Clear();
                _dirtyEntries.Clear();
                _legacyJsonLoaded = false;
                if (!string.IsNullOrWhiteSpace(_legacyJsonPath))
                {
                    EnsureLegacyJsonLoaded();
                }
            }
        }

        private bool FlushToDatabase(IMainDatabase db)
        {
            try
            {
                using var connection = db?.OpenConnection();
                if (connection == null)
                {
                    return false;
                }

                if (_dirtyEntries.IsEmpty)
                {
                    return true;
                }

                var batch = new List<KeyValuePair<string, FileHashCacheEntry>>();
                foreach (var kvp in _dirtyEntries)
                {
                    batch.Add(kvp);
                }

                if (batch.Count == 0)
                {
                    return true;
                }

                var now = DateTime.UtcNow;
                using var transaction = connection.BeginTransaction();
                foreach (var kvp in batch)
                {
                    connection.Execute(
                        @"DELETE FROM ""FileHashCache"" WHERE ""FilePath"" = @FilePath",
                        new { FilePath = kvp.Key },
                        transaction);

                    connection.Execute(
                        @"INSERT INTO ""FileHashCache"" (""FilePath"", ""FileLength"", ""LastWriteTicks"", ""IncludedSha256"", ""HashesJson"", ""UpdatedAt"") VALUES (@FilePath, @FileLength, @LastWriteTicks, @IncludedSha256, @HashesJson, @UpdatedAt)",
                        new
                        {
                            FilePath = kvp.Key,
                            FileLength = kvp.Value.Length,
                            LastWriteTicks = kvp.Value.LastWriteTicks,
                            IncludedSha256 = kvp.Value.IncludedSha256,
                            HashesJson = JsonConvert.SerializeObject(kvp.Value.Hashes),
                            UpdatedAt = now
                        },
                        transaction);
                }

                transaction.Commit();

                foreach (var kvp in batch)
                {
                    _dirtyEntries.TryRemove(KeyValuePair.Create(kvp.Key, kvp.Value));
                }

                return true;
            }
            catch (Exception ex)
            {
                Logger.Debug(ex, "FileHashCache database flush failed");
                return false;
            }
        }

        private void FlushToLegacyJson()
        {
            if (string.IsNullOrWhiteSpace(_legacyJsonPath))
            {
                return;
            }

            try
            {
                var dir = Path.GetDirectoryName(_legacyJsonPath);
                if (!string.IsNullOrWhiteSpace(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                var snapshot = new Dictionary<string, FileHashCacheEntry>(PathEqualityComparer.Instance);
                foreach (var kvp in _memoryCache)
                {
                    snapshot[kvp.Key] = kvp.Value;
                }

                var tempPath = _legacyJsonPath + ".tmp";
                File.WriteAllText(tempPath, JsonConvert.SerializeObject(snapshot));
                File.Move(tempPath, _legacyJsonPath, overwrite: true);
                _dirtyEntries.Clear();
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException)
            {
                Logger.Debug(ex, "Unable to persist legacy FileHashCache JSON {0}", _legacyJsonPath);
            }
        }

        private void EnsureLegacyJsonLoaded()
        {
            lock (_persistLock)
            {
                if (_legacyJsonLoaded)
                {
                    return;
                }

                _legacyJsonLoaded = true;
                if (string.IsNullOrWhiteSpace(_legacyJsonPath) || !File.Exists(_legacyJsonPath))
                {
                    return;
                }

                try
                {
                    var json = File.ReadAllText(_legacyJsonPath);
                    var entries = JsonConvert.DeserializeObject<Dictionary<string, FileHashCacheEntry>>(json);
                    if (entries == null)
                    {
                        return;
                    }

                    foreach (var kvp in entries)
                    {
                        if (!string.IsNullOrWhiteSpace(kvp.Key) && kvp.Value?.Hashes != null && kvp.Value.Hashes.Count > 0)
                        {
                            _memoryCache[kvp.Key] = new FileHashCacheEntry
                            {
                                Length = kvp.Value.Length,
                                LastWriteTicks = kvp.Value.LastWriteTicks,
                                IncludedSha256 = kvp.Value.IncludedSha256,
                                Hashes = new Dictionary<string, string>(kvp.Value.Hashes, StringComparer.OrdinalIgnoreCase)
                            };
                        }
                    }
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is JsonException || ex is ArgumentException)
                {
                    Logger.Debug(ex, "Unable to load legacy FileHashCache JSON {0}", _legacyJsonPath);
                }
            }
        }

        private void TryMigrateLegacyJsonToDatabase()
        {
            if (_legacyMigratedToDb || _database == null || string.IsNullOrWhiteSpace(_legacyJsonPath) || !File.Exists(_legacyJsonPath))
            {
                return;
            }

            _legacyMigratedToDb = true;

            try
            {
                var json = File.ReadAllText(_legacyJsonPath);
                var entries = JsonConvert.DeserializeObject<Dictionary<string, FileHashCacheEntry>>(json);
                if (entries != null && entries.Count > 0)
                {
                    var now = DateTime.UtcNow;
                    using var connection = _database.OpenConnection();
                    using var transaction = connection.BeginTransaction();
                    foreach (var kvp in entries)
                    {
                        if (string.IsNullOrWhiteSpace(kvp.Key) || kvp.Value?.Hashes == null || kvp.Value.Hashes.Count == 0)
                        {
                            continue;
                        }

                        connection.Execute(
                            @"DELETE FROM ""FileHashCache"" WHERE ""FilePath"" = @FilePath",
                            new { FilePath = kvp.Key },
                            transaction);

                        connection.Execute(
                            @"INSERT INTO ""FileHashCache"" (""FilePath"", ""FileLength"", ""LastWriteTicks"", ""IncludedSha256"", ""HashesJson"", ""UpdatedAt"") VALUES (@FilePath, @FileLength, @LastWriteTicks, @IncludedSha256, @HashesJson, @UpdatedAt)",
                            new
                            {
                                FilePath = kvp.Key,
                                FileLength = kvp.Value.Length,
                                LastWriteTicks = kvp.Value.LastWriteTicks,
                                IncludedSha256 = kvp.Value.IncludedSha256,
                                HashesJson = JsonConvert.SerializeObject(kvp.Value.Hashes),
                                UpdatedAt = now
                            },
                            transaction);
                    }

                    transaction.Commit();
                }

                var migratedPath = _legacyJsonPath + ".migrated";
                File.Move(_legacyJsonPath, migratedPath, overwrite: true);
            }
            catch (Exception ex)
            {
                Logger.Debug(ex, "Unable to migrate legacy FileHashCache JSON to database");
            }
        }

        private sealed class FileHashCacheDbRow
        {
            public long FileLength { get; set; }
            public long LastWriteTicks { get; set; }
            public bool IncludedSha256 { get; set; }
            public string HashesJson { get; set; }
        }
    }
}
