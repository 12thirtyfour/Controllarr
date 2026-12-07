using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using Dapper;
using Newtonsoft.Json;
using NLog;
using NzbDrone.Common;
using NzbDrone.Core.Datastore;

namespace NzbDrone.Core.MediaFiles.LibraryImport
{
    internal sealed class FileHashCacheEntry
    {
        public long Length { get; set; }
        public long LastWriteTicks { get; set; }
        public bool IncludedSha256 { get; set; }
        public Dictionary<string, string> Hashes { get; set; }
    }

    internal static class FileHashCacheStore
    {
        private const int MaxInMemoryEntries = 50000;
        private const int FlushBatchSize = 50;

        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

        private static readonly ConcurrentDictionary<string, FileHashCacheEntry> MemoryCache = new(PathEqualityComparer.Instance);
        private static readonly ConcurrentDictionary<string, FileHashCacheEntry> DirtyEntries = new(PathEqualityComparer.Instance);
        private static readonly object PersistLock = new();

        private static IMainDatabase _database;
        private static string _legacyJsonPath;
        private static bool _legacyJsonLoaded;
        private static bool _legacyMigratedToDb;

        internal static void ConfigureDatabase(IMainDatabase database)
        {
            lock (PersistLock)
            {
                _database = database;
                if (_database != null && !_legacyMigratedToDb && !string.IsNullOrWhiteSpace(_legacyJsonPath))
                {
                    TryMigrateLegacyJsonToDatabase();
                }
            }
        }

        internal static void ConfigureLegacyJsonPath(string cacheFilePath)
        {
            lock (PersistLock)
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

        internal static bool TryGet(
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

            if (MemoryCache.TryGetValue(filePath, out var cached) &&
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
                                if (MemoryCache.Count >= MaxInMemoryEntries)
                                {
                                    MemoryCache.Clear();
                                }

                                MemoryCache[filePath] = new FileHashCacheEntry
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
                if (MemoryCache.TryGetValue(filePath, out var legacyCached) &&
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

        internal static void Set(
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

            if (MemoryCache.Count >= MaxInMemoryEntries)
            {
                MemoryCache.Clear();
            }

            var entry = new FileHashCacheEntry
            {
                Length = fileLength,
                LastWriteTicks = lastWriteTicks,
                IncludedSha256 = includedSha256,
                Hashes = new Dictionary<string, string>(hashes, StringComparer.OrdinalIgnoreCase)
            };

            MemoryCache[filePath] = entry;
            DirtyEntries[filePath] = entry;

            if (DirtyEntries.Count >= FlushBatchSize)
            {
                Flush();
            }
        }

        internal static void Flush()
        {
            lock (PersistLock)
            {
                var db = _database;
                if (db != null && FlushToDatabase(db))
                {
                    return;
                }

                FlushToLegacyJson();
            }
        }

        internal static void Remove(IEnumerable<string> filePaths)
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

            lock (PersistLock)
            {
                foreach (var path in pathsToRemove)
                {
                    MemoryCache.TryRemove(path, out _);
                    DirtyEntries.TryRemove(path, out _);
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

        internal static void Clear()
        {
            lock (PersistLock)
            {
                MemoryCache.Clear();
                DirtyEntries.Clear();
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

        internal static void ClearMemoryOnlyForTests()
        {
            lock (PersistLock)
            {
                MemoryCache.Clear();
                DirtyEntries.Clear();
                _legacyJsonLoaded = false;
            }
        }

        internal static void ReloadForTests()
        {
            lock (PersistLock)
            {
                MemoryCache.Clear();
                DirtyEntries.Clear();
                _legacyJsonLoaded = false;
                if (!string.IsNullOrWhiteSpace(_legacyJsonPath))
                {
                    EnsureLegacyJsonLoaded();
                }
            }
        }

        private static bool FlushToDatabase(IMainDatabase db)
        {
            try
            {
                using var connection = db?.OpenConnection();
                if (connection == null)
                {
                    return false;
                }

                if (DirtyEntries.IsEmpty)
                {
                    return true;
                }

                var batch = new List<KeyValuePair<string, FileHashCacheEntry>>();
                foreach (var kvp in DirtyEntries)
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
                    DirtyEntries.TryRemove(kvp.Key, out _);
                }

                return true;
            }
            catch (Exception ex)
            {
                Logger.Debug(ex, "FileHashCache database flush failed");
                return false;
            }
        }

        private static void FlushToLegacyJson()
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
                foreach (var kvp in MemoryCache)
                {
                    snapshot[kvp.Key] = kvp.Value;
                }

                var tempPath = _legacyJsonPath + ".tmp";
                File.WriteAllText(tempPath, JsonConvert.SerializeObject(snapshot));
                File.Move(tempPath, _legacyJsonPath, overwrite: true);
                DirtyEntries.Clear();
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException)
            {
                Logger.Debug(ex, "Unable to persist legacy FileHashCache JSON {0}", _legacyJsonPath);
            }
        }

        private static void EnsureLegacyJsonLoaded()
        {
            lock (PersistLock)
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
                            MemoryCache[kvp.Key] = new FileHashCacheEntry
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

        private static void TryMigrateLegacyJsonToDatabase()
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
