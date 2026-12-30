using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Controllarr.Core.Dat.Events;
using Controllarr.Core.Datastore;
using Controllarr.Core.Games;
using Controllarr.Core.Messaging.Events;
using Controllarr.Core.Parser;
using Dapper;

namespace Controllarr.Core.Dat
{
    public class DatCacheService : IDatCacheService
    {
        private static readonly Dictionary<string, string> AddonToParentPlatform = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "64dd", "n64" },
            { "satellaview", "snes" },
            { "sufamiturbo", "snes" },
            { "fds", "nes" },
            { "32x", "genesis" },
            { "segacd", "genesis" },
            { "supergrafx", "tg16" },
            { "tgcd", "tg16" },
            { "wiivc", "wii" },
            { "wiiware", "wii" },
            { "wiiuvc", "wiiu" },
            { "wiiueshop", "wiiu" },
            { "3dsvc", "3ds" },
            { "3dseshop", "3ds" },
            { "dsiware", "nds" },
            { "ereader", "gba" },
            { "switcheshop", "switch" },
            { "ps3psn", "ps3" },
            { "psppsn", "psp" },
            { "xbla", "xbox360" },
            { "jaguarcd", "jaguar" },
            { "neogeocd", "neogeo" }
        };

        private readonly IMainDatabase _database;
        private readonly IEventAggregator _eventAggregator;
        private readonly object _datFileMetadataCacheLock = new object();
        private List<DatFile> _cachedDatFileMetadata;

        public DatCacheService(IMainDatabase database, IEventAggregator eventAggregator = null)
        {
            _database = database;
            _eventAggregator = eventAggregator;
        }

        private List<DatFile> GetCachedDatFileMetadata(System.Data.IDbConnection connection)
        {
            lock (_datFileMetadataCacheLock)
            {
                if (_cachedDatFileMetadata != null)
                {
                    return _cachedDatFileMetadata;
                }

                _cachedDatFileMetadata = connection.Query<DatFile>(@"SELECT ""Id"", ""Name"", ""Description"", ""Category"" FROM ""DatFiles""").ToList();
                return _cachedDatFileMetadata;
            }
        }

        private void InvalidateDatFileMetadataCache()
        {
            lock (_datFileMetadataCacheLock)
            {
                _cachedDatFileMetadata = null;
            }
        }

        public DatFile Insert(DatFile datFile, List<DatEntry> datEntries)
        {
            if (datFile == null)
            {
                return null;
            }

            InsertBatch(new[] { (datFile, datEntries) });
            return datFile;
        }

        public List<DatFile> InsertBatch(IReadOnlyList<(DatFile DatFile, List<DatEntry> Entries)> batch)
        {
            var results = new List<DatFile>();
            if (batch == null || batch.Count == 0)
            {
                return results;
            }

            var validItems = batch.Where(item => item.DatFile != null).ToList();
            if (validItems.Count == 0)
            {
                return results;
            }

            var changedItems = new List<(DatFile DatFile, List<DatEntry> Entries)>(validItems.Count);
            using (var checkConnection = _database.OpenConnection())
            {
                foreach (var (datFile, datEntries) in validItems)
                {
                    var computedHash = ComputeContentHash(datFile, datEntries);
                    datFile.ContentHash = computedHash;

                    if (!string.IsNullOrWhiteSpace(datFile.Name))
                    {
                        var lowerName = datFile.Name.Trim().ToLowerInvariant();
                        var existingRows = checkConnection.Query<DatFile>(
                            @"SELECT ""Id"", ""ContentHash"" FROM ""DatFiles"" WHERE LOWER(""Name"") = @lowerName",
                            new { lowerName }).ToList();

                        if (existingRows.Count == 1 &&
                            !string.IsNullOrWhiteSpace(existingRows[0].ContentHash) &&
                            string.Equals(existingRows[0].ContentHash, computedHash, StringComparison.OrdinalIgnoreCase))
                        {
                            var hasEntries = checkConnection.ExecuteScalar<int?>(
                                @"SELECT 1 FROM ""DatEntries"" WHERE ""DatFileId"" = @id LIMIT 1",
                                new { id = existingRows[0].Id }).HasValue;

                            if (hasEntries)
                            {
                                datFile.Id = existingRows[0].Id;
                                results.Add(datFile);
                                continue;
                            }
                        }
                    }

                    changedItems.Add((datFile, datEntries));
                }
            }

            if (changedItems.Count == 0)
            {
                return results;
            }

            using (var connection = _database.OpenConnection())
            using (var transaction = connection.BeginTransaction())
            {
                var learnedChdByHash = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                var allSiblingDatFileIds = new HashSet<int>();

                foreach (var (datFile, _) in changedItems)
                {
                    if (!string.IsNullOrWhiteSpace(datFile.Name))
                    {
                        var lowerName = datFile.Name.Trim().ToLowerInvariant();
                        var existingIds = connection.Query<int>(
                            @"SELECT ""Id"" FROM ""DatFiles"" WHERE LOWER(""Name"") = @lowerName",
                            new { lowerName },
                            transaction).ToList();

                        foreach (var existingId in existingIds)
                        {
                            var existingChdEntries = connection.Query<DatEntry>(
                                @"SELECT ""Crc32"", ""Md5"", ""Sha1"", ""Sha256"", ""ChdSha1"" FROM ""DatEntries"" WHERE ""DatFileId"" = @existingId AND ""ChdSha1"" IS NOT NULL",
                                new { existingId },
                                transaction).ToList();

                            foreach (var prev in existingChdEntries)
                            {
                                var normChd = DatEntryHashHelper.NormalizeHash(prev.ChdSha1);
                                if (normChd == null)
                                {
                                    continue;
                                }

                                if (!string.IsNullOrWhiteSpace(prev.Sha256))
                                {
                                    learnedChdByHash.TryAdd("sha256:" + prev.Sha256.Trim().ToLowerInvariant(), normChd);
                                }

                                if (!string.IsNullOrWhiteSpace(prev.Sha1))
                                {
                                    learnedChdByHash.TryAdd("sha1:" + prev.Sha1.Trim().ToLowerInvariant(), normChd);
                                }

                                if (!string.IsNullOrWhiteSpace(prev.Md5))
                                {
                                    learnedChdByHash.TryAdd("md5:" + prev.Md5.Trim().ToLowerInvariant(), normChd);
                                }

                                if (!string.IsNullOrWhiteSpace(prev.Crc32))
                                {
                                    learnedChdByHash.TryAdd("crc:" + prev.Crc32.Trim().ToLowerInvariant(), normChd);
                                }
                            }

                            connection.Execute(
                                @"DELETE FROM ""DatEntries"" WHERE ""DatFileId"" = @existingId",
                                new { existingId },
                                transaction);
                            connection.Execute(
                                @"DELETE FROM ""DatFiles"" WHERE ""Id"" = @existingId",
                                new { existingId },
                                transaction);
                        }
                    }
                }

                foreach (var (datFile, _) in changedItems)
                {
                    foreach (var siblingId in GetSiblingPlatformDatFileIds(connection, transaction, datFile))
                    {
                        allSiblingDatFileIds.Add(siblingId);
                    }
                }

                var hashIndex = new Dictionary<string, DatEntry>(StringComparer.OrdinalIgnoreCase);
                var entriesToUpdate = new HashSet<DatEntry>();
                var duplicateIdsToDelete = new List<int>();

                if (allSiblingDatFileIds.Count > 0)
                {
                    var siblingIdList = string.Join(",", allSiblingDatFileIds);
                    var existingSiblingEntries = connection.Query<DatEntry>(
                        $@"SELECT ""Id"", ""DatFileId"", ""GameName"", ""RomName"", ""Size"", ""Crc32"", ""Md5"", ""Sha1"", ""Sha256"", ""ChdSha1"", ""SmdbPath"", ""Region"", ""Status"" FROM ""DatEntries"" WHERE ""DatFileId"" IN ({siblingIdList}) ORDER BY ""Id""",
                        transaction: transaction).ToList();

                    foreach (var siblingEntry in existingSiblingEntries)
                    {
                        DatEntryHashHelper.NormalizeEntryHashes(siblingEntry);
                        if (DatEntryHashHelper.HasAnyHash(siblingEntry) &&
                            DatEntryHashHelper.TryFindMatchingEntry(hashIndex, siblingEntry, out var canonicalSibling))
                        {
                            if (DatEntryHashHelper.MergeDatEntry(canonicalSibling, siblingEntry, hashIndex))
                            {
                                entriesToUpdate.Add(canonicalSibling);
                            }

                            duplicateIdsToDelete.Add(siblingEntry.Id);
                            continue;
                        }

                        DatEntryHashHelper.IndexEntryHashes(hashIndex, siblingEntry);
                    }
                }

                var batchedInserts = new List<(DatFile DatFile, List<DatEntry> EntriesToInsert)>(changedItems.Count);
                var totalInsertedCount = 0;

                foreach (var (datFile, datEntries) in changedItems)
                {
                    var entriesToInsert = new List<DatEntry>();
                    if (datEntries != null)
                    {
                        foreach (var entry in datEntries)
                        {
                            if (entry == null)
                            {
                                continue;
                            }

                            DatEntryHashHelper.NormalizeEntryHashes(entry);
                            if (string.IsNullOrWhiteSpace(entry.ChdSha1) && learnedChdByHash.Count > 0)
                            {
                                if (!string.IsNullOrWhiteSpace(entry.Sha256) && learnedChdByHash.TryGetValue("sha256:" + entry.Sha256, out var learned256))
                                {
                                    entry.ChdSha1 = learned256;
                                }
                                else if (!string.IsNullOrWhiteSpace(entry.Sha1) && learnedChdByHash.TryGetValue("sha1:" + entry.Sha1, out var learned1))
                                {
                                    entry.ChdSha1 = learned1;
                                }
                                else if (!string.IsNullOrWhiteSpace(entry.Md5) && learnedChdByHash.TryGetValue("md5:" + entry.Md5, out var learned5))
                                {
                                    entry.ChdSha1 = learned5;
                                }
                                else if (!string.IsNullOrWhiteSpace(entry.Crc32) && learnedChdByHash.TryGetValue("crc:" + entry.Crc32, out var learnedCrc))
                                {
                                    entry.ChdSha1 = learnedCrc;
                                }
                            }

                            if (!DatEntryHashHelper.HasAnyHash(entry))
                            {
                                continue;
                            }

                            if (DatEntryHashHelper.TryFindMatchingEntry(hashIndex, entry, out var existing))
                            {
                                if (DatEntryHashHelper.MergeDatEntry(existing, entry, hashIndex) && existing.Id > 0)
                                {
                                    entriesToUpdate.Add(existing);
                                }

                                continue;
                            }

                            entriesToInsert.Add(entry);
                            DatEntryHashHelper.IndexEntryHashes(hashIndex, entry);
                        }
                    }

                    batchedInserts.Add((datFile, entriesToInsert));
                    totalInsertedCount += entriesToInsert.Count;
                    results.Add(datFile);
                }

                if (duplicateIdsToDelete.Count > 0)
                {
                    foreach (var deleteBatch in duplicateIdsToDelete.Chunk(500))
                    {
                        var batchIdList = string.Join(",", deleteBatch);
                        connection.Execute(
                            $@"DELETE FROM ""DatEntries"" WHERE ""Id"" IN ({batchIdList})",
                            transaction: transaction);
                    }
                }

                if (entriesToUpdate.Count > 0)
                {
                    var updateSql = @"
                        UPDATE ""DatEntries""
                        SET ""GameName"" = @GameName,
                            ""RomName"" = @RomName,
                            ""Size"" = @Size,
                            ""Crc32"" = @Crc32,
                            ""Md5"" = @Md5,
                            ""Sha1"" = @Sha1,
                            ""Sha256"" = @Sha256,
                            ""ChdSha1"" = @ChdSha1,
                            ""SmdbPath"" = @SmdbPath,
                            ""Region"" = @Region,
                            ""Status"" = @Status
                        WHERE ""Id"" = @Id;";

                    connection.Execute(updateSql, entriesToUpdate.ToList(), transaction);
                }

                var primaryEventFile = changedItems[^1].DatFile;
                if (totalInsertedCount > 0)
                {
                    var datFileSql = _database.DatabaseType == DatabaseType.PostgreSQL
                        ? @"INSERT INTO ""DatFiles"" (""Name"", ""Description"", ""Version"", ""Author"", ""Category"", ""ContentHash"", ""CreatedAt"")
                            VALUES (@Name, @Description, @Version, @Author, @Category, @ContentHash, @CreatedAt)
                            RETURNING ""Id"";"
                        : @"INSERT INTO ""DatFiles"" (""Name"", ""Description"", ""Version"", ""Author"", ""Category"", ""ContentHash"", ""CreatedAt"")
                            VALUES (@Name, @Description, @Version, @Author, @Category, @ContentHash, @CreatedAt);
                            SELECT last_insert_rowid();";

                    var datEntrySql = @"
                        INSERT INTO ""DatEntries"" (""DatFileId"", ""GameName"", ""RomName"", ""Size"", ""Crc32"", ""Md5"", ""Sha1"", ""Sha256"", ""ChdSha1"", ""SmdbPath"", ""Region"", ""Status"")
                        VALUES (@DatFileId, @GameName, @RomName, @Size, @Crc32, @Md5, @Sha1, @Sha256, @ChdSha1, @SmdbPath, @Region, @Status);";

                    foreach (var (datFile, entriesToInsert) in batchedInserts)
                    {
                        if (entriesToInsert.Count == 0)
                        {
                            continue;
                        }

                        var datFileId = connection.ExecuteScalar<int>(datFileSql, datFile, transaction);
                        datFile.Id = datFileId;
                        primaryEventFile = datFile;

                        foreach (var entry in entriesToInsert)
                        {
                            entry.DatFileId = datFileId;
                        }

                        connection.Execute(datEntrySql, entriesToInsert, transaction);
                    }
                }

                var syncedEntryCount = totalInsertedCount + entriesToUpdate.Count;
                transaction.Commit();
                InvalidateDatFileMetadataCache();
                if (syncedEntryCount > 0)
                {
                    _eventAggregator?.PublishEvent(new DatDatabaseUpdatedEvent(primaryEventFile, syncedEntryCount));
                }
            }

            return results;
        }

        private static string ComputeContentHash(DatFile datFile, List<DatEntry> datEntries)
        {
            var sb = new StringBuilder();
            sb.Append(datFile?.Description?.Trim() ?? string.Empty).Append('|')
              .Append(datFile?.Version?.Trim() ?? string.Empty).Append('|')
              .Append(datFile?.Category?.Trim() ?? string.Empty).Append('\n');

            if (datEntries != null)
            {
                foreach (var entry in datEntries)
                {
                    if (entry == null)
                    {
                        continue;
                    }

                    sb.Append(entry.GameName?.Trim() ?? string.Empty).Append('|')
                      .Append(entry.RomName?.Trim() ?? string.Empty).Append('|')
                      .Append(entry.Size).Append('|')
                      .Append(DatEntryHashHelper.NormalizeHash(entry.Crc32) ?? string.Empty).Append('|')
                      .Append(DatEntryHashHelper.NormalizeHash(entry.Md5) ?? string.Empty).Append('|')
                      .Append(DatEntryHashHelper.NormalizeHash(entry.Sha1) ?? string.Empty).Append('|')
                      .Append(DatEntryHashHelper.NormalizeHash(entry.Sha256) ?? string.Empty).Append('|')
                      .Append(entry.SmdbPath?.Trim() ?? string.Empty).Append('|')
                      .Append(entry.Region?.Trim() ?? string.Empty).Append('|')
                      .Append(entry.Status?.Trim() ?? string.Empty).Append('\n');
                }
            }

            var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString()));
            return Convert.ToHexString(bytes).ToLowerInvariant();
        }

        public int PruneEmptyDatFiles()
        {
            const string sql = @"
                DELETE FROM ""DatFiles""
                WHERE NOT EXISTS (
                    SELECT 1 FROM ""DatEntries"" WHERE ""DatEntries"".""DatFileId"" = ""DatFiles"".""Id""
                );";

            using (var connection = _database.OpenConnection())
            {
                var deleted = connection.Execute(sql);
                if (deleted > 0)
                {
                    InvalidateDatFileMetadataCache();
                }

                return deleted;
            }
        }

        public int PruneRedundantDatFilesForPlatform(string platformSlug, bool removeRetiredGameTdb = false)
        {
            if (string.IsNullOrWhiteSpace(platformSlug))
            {
                return 0;
            }

            var targetSlug = platformSlug.Trim().ToLowerInvariant();
            using (var connection = _database.OpenConnection())
            {
                var allFiles = connection.Query<DatFile>(@"SELECT ""Id"", ""Name"", ""Description"", ""Category"" FROM ""DatFiles""").ToList();
                var platformFiles = allFiles
                    .Where(f => string.Equals(ResolveDatFilePlatformSlug(f), targetSlug, StringComparison.OrdinalIgnoreCase))
                    .ToList();

                if (platformFiles.Count == 0)
                {
                    return 0;
                }

                var retiredCrossPlatformIds = platformFiles
                    .Where(f => IsRetiredCrossPlatformDatFile(targetSlug, f))
                    .Select(f => f.Id)
                    .Where(id => id > 0)
                    .ToList();

                var activePlatformFiles = platformFiles
                    .Where(f => !IsRetiredCrossPlatformDatFile(targetSlug, f))
                    .ToList();

                var hasAuthoritativeRetail = activePlatformFiles.Any(f =>
                    (f.Category != null &&
                     (f.Category.StartsWith("No-Intro", StringComparison.OrdinalIgnoreCase) ||
                      f.Category.StartsWith("Redump", StringComparison.OrdinalIgnoreCase))) ||
                    (f.Name != null &&
                     (f.Name.Contains("(No-Intro", StringComparison.OrdinalIgnoreCase) ||
                      f.Name.Contains("(Redump", StringComparison.OrdinalIgnoreCase))));

                var redundantIds = new List<int>(retiredCrossPlatformIds);
                if (hasAuthoritativeRetail && removeRetiredGameTdb)
                {
                    redundantIds.AddRange(activePlatformFiles
                        .Where(f =>
                            string.Equals(f.Category, "GameTDB", StringComparison.OrdinalIgnoreCase) ||
                            f.Name?.EndsWith("(GameTDB)", StringComparison.OrdinalIgnoreCase) == true)
                        .Select(f => f.Id)
                        .Where(id => id > 0));
                }

                redundantIds = redundantIds.Distinct().ToList();
                if (redundantIds.Count == 0)
                {
                    return 0;
                }

                var idList = string.Join(",", redundantIds);
                using (var transaction = connection.BeginTransaction())
                {
                    connection.Execute($@"DELETE FROM ""DatEntries"" WHERE ""DatFileId"" IN ({idList})", transaction: transaction);
                    var deleted = connection.Execute($@"DELETE FROM ""DatFiles"" WHERE ""Id"" IN ({idList})", transaction: transaction);
                    transaction.Commit();
                    InvalidateDatFileMetadataCache();
                    return deleted;
                }
            }
        }

        public int PruneRetiredCrossPlatformDatFiles()
        {
            using (var connection = _database.OpenConnection())
            {
                var allFiles = connection.Query<DatFile>(@"SELECT ""Id"", ""Name"", ""Description"", ""Category"" FROM ""DatFiles""").ToList();
                var retiredIds = new List<int>();

                foreach (var file in allFiles)
                {
                    var slug = ResolveDatFilePlatformSlug(file);
                    if (!string.IsNullOrWhiteSpace(slug) && IsRetiredCrossPlatformDatFile(slug, file) && file.Id > 0)
                    {
                        retiredIds.Add(file.Id);
                    }
                }

                retiredIds = retiredIds.Distinct().ToList();
                if (retiredIds.Count == 0)
                {
                    return 0;
                }

                var idList = string.Join(",", retiredIds);
                using (var transaction = connection.BeginTransaction())
                {
                    connection.Execute($@"DELETE FROM ""DatEntries"" WHERE ""DatFileId"" IN ({idList})", transaction: transaction);
                    var deleted = connection.Execute($@"DELETE FROM ""DatFiles"" WHERE ""Id"" IN ({idList})", transaction: transaction);
                    transaction.Commit();
                    InvalidateDatFileMetadataCache();
                    return deleted;
                }
            }
        }

        public int NormalizeLegacyHtgdbDatLabels()
        {
            using (var connection = _database.OpenConnection())
            {
                var allFiles = connection.Query<DatFile>(@"SELECT ""Id"", ""Name"", ""Description"", ""Category"" FROM ""DatFiles""").ToList();
                if (allFiles.Count == 0)
                {
                    return 0;
                }

                var canonicalKeys = new HashSet<string>(
                    allFiles
                        .Where(f => !IsLegacyHtgdbLabel(f))
                        .Select(f => BuildDatIdentityKey(f.Name, f.Description)),
                    StringComparer.OrdinalIgnoreCase);

                var idsToDelete = new List<int>();
                var rowsToUpdate = new List<(int Id, string Name)>();

                foreach (var file in allFiles)
                {
                    if (!IsLegacyHtgdbLabel(file))
                    {
                        continue;
                    }

                    var normalizedName = file.Name ?? string.Empty;
                    var idx = normalizedName.IndexOf("(SmokeMonster SMDB)", StringComparison.OrdinalIgnoreCase);
                    if (idx >= 0)
                    {
                        normalizedName = normalizedName.Remove(idx, "(SmokeMonster SMDB)".Length).Insert(idx, "(HTGDB)");
                    }

                    var targetKey = BuildDatIdentityKey(normalizedName, file.Description);
                    if (canonicalKeys.Contains(targetKey))
                    {
                        if (file.Id > 0)
                        {
                            idsToDelete.Add(file.Id);
                        }

                        continue;
                    }

                    canonicalKeys.Add(targetKey);
                    rowsToUpdate.Add((file.Id, normalizedName));
                }

                if (idsToDelete.Count == 0 && rowsToUpdate.Count == 0)
                {
                    return 0;
                }

                using (var transaction = connection.BeginTransaction())
                {
                    if (idsToDelete.Count > 0)
                    {
                        var idList = string.Join(",", idsToDelete.Distinct());
                        connection.Execute($@"DELETE FROM ""DatEntries"" WHERE ""DatFileId"" IN ({idList})", transaction: transaction);
                        connection.Execute($@"DELETE FROM ""DatFiles"" WHERE ""Id"" IN ({idList})", transaction: transaction);
                    }

                    foreach (var (id, name) in rowsToUpdate)
                    {
                        connection.Execute(
                            @"UPDATE ""DatFiles"" SET ""Name"" = @Name, ""Category"" = 'HTGDB' WHERE ""Id"" = @Id",
                            new { Id = id, Name = name },
                            transaction: transaction);
                    }

                    transaction.Commit();
                    InvalidateDatFileMetadataCache();
                }

                return idsToDelete.Count + rowsToUpdate.Count;
            }
        }

        private static bool IsLegacyHtgdbLabel(DatFile file)
        {
            if (file == null)
            {
                return false;
            }

            var category = file.Category?.Trim() ?? string.Empty;
            var name = file.Name ?? string.Empty;

            return string.Equals(category, "SmokeMonster SMDB", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(category, "SMDB", StringComparison.OrdinalIgnoreCase) ||
                   name.Contains("(SmokeMonster SMDB)", StringComparison.OrdinalIgnoreCase);
        }

        private static string BuildDatIdentityKey(string name, string description)
        {
            return $"{(name ?? string.Empty).Trim()}|{(description ?? string.Empty).Trim()}";
        }

        private static string ResolveDatFilePlatformSlug(DatFile file)
        {
            if (file == null)
            {
                return null;
            }

            var desc = file.Description?.Trim().ToLowerInvariant();
            if (!string.IsNullOrWhiteSpace(desc) && KnownPlatformSlugs.Contains(desc))
            {
                return desc;
            }

            return PlatformCompatibilityValidator.NormalizePlatformSlug(null, file.Name ?? file.Description);
        }

        internal static bool IsRetiredCrossPlatformDatFile(string platformSlug, DatFile file)
        {
            if (string.IsNullOrWhiteSpace(platformSlug) || file == null)
            {
                return false;
            }

            var slug = platformSlug.Trim().ToLowerInvariant();
            var name = file.Name?.Trim().ToLowerInvariant() ?? string.Empty;
            var category = file.Category?.Trim().ToLowerInvariant() ?? string.Empty;
            var combined = $"{name} {category}";

            switch (slug)
            {
                case "wonderswan":
                    return (category.Contains("no-intro wonderswan") && !category.Contains("color")) ||
                           (name.Contains("(no-intro wonderswan)") && !name.Contains("(no-intro wonderswan color)")) ||
                           combined.Contains("pocket challenge");
                case "ws":
                    return combined.Contains("wonderswan color") ||
                           combined.Contains("wsc") ||
                           combined.Contains("pocket challenge");
                case "ngpc":
                    return (category.Contains("no-intro neo geo pocket") && !category.Contains("color")) ||
                           (name.Contains("(no-intro neo geo pocket)") && !name.Contains("color"));
                case "ngp":
                    return combined.Contains("neo geo pocket color") ||
                           combined.Contains("ngpc");
                case "tg16":
                    return combined.Contains("supergrafx") ||
                           combined.Contains("turbografx-cd") ||
                           combined.Contains("pc engine cd") ||
                           combined.Contains("tgcd");
                case "neogeo":
                    return combined.Contains("neo geo cd") ||
                           combined.Contains("neo-geo cd") ||
                           combined.Contains("neogeocd") ||
                           combined.Contains("neo geo pocket");
                case "wii":
                    return combined.Contains("wiiware") ||
                           combined.Contains("virtual console") ||
                           combined.Contains("wii u") ||
                           combined.Contains("wiiu") ||
                           combined.Contains("wiivc");
                case "wiiware":
                    return combined.Contains("wiiware & vc") ||
                           combined.Contains("virtual console");
                case "wiiu":
                    return combined.Contains("wii u digital") ||
                           combined.Contains("eshop") ||
                           combined.Contains("virtual console") ||
                           combined.Contains("wiiuvc");
                case "3ds":
                    return combined.Contains("3ds digital") ||
                           combined.Contains("eshop") ||
                           combined.Contains("virtual console") ||
                           combined.Contains("3dsvc");
                case "nds":
                    return combined.Contains("dsiware") ||
                           combined.Contains("dsi shop") ||
                           combined.Contains("3ds");
                case "switch":
                    return combined.Contains("eshop") ||
                           combined.Contains("(digital)");
                case "snes":
                    return combined.Contains("satellaview") ||
                           combined.Contains("sufami turbo");
                case "n64":
                    return combined.Contains("64dd");
                case "gb":
                    return combined.Contains("game boy color") ||
                           combined.Contains("gbc") ||
                           combined.Contains("game boy advance") ||
                           combined.Contains("gba");
                case "gbc":
                    return (category.Contains("no-intro game boy") && !category.Contains("color") && !category.Contains("advance")) ||
                           combined.Contains("game boy advance") ||
                           combined.Contains("gba");
                case "genesis":
                    return combined.Contains("32x") ||
                           combined.Contains("sega cd") ||
                           combined.Contains("mega-cd") ||
                           combined.Contains("mega cd");
                default:
                    return false;
            }
        }

        private static List<int> GetSiblingPlatformDatFileIds(
            System.Data.IDbConnection connection,
            System.Data.IDbTransaction transaction,
            DatFile datFile)
        {
            var desc = (datFile?.Description ?? string.Empty).Trim();
            var name = (datFile?.Name ?? string.Empty).Trim();
            var slug = !string.IsNullOrWhiteSpace(desc) && KnownPlatformSlugs.Contains(desc)
                ? desc.ToLowerInvariant()
                : PlatformCompatibilityValidator.NormalizePlatformSlug(null, string.IsNullOrWhiteSpace(desc) ? name : $"{desc} {name}");

            var allFiles = connection.Query<DatFile>(
                @"SELECT ""Id"", ""Name"", ""Description"" FROM ""DatFiles""",
                transaction: transaction).ToList();

            if (!string.IsNullOrWhiteSpace(slug))
            {
                return allFiles
                    .Where(f => IsDatFilePlatformMatch(f, slug, slug, slug))
                    .Select(f => f.Id)
                    .ToList();
            }

            if (!string.IsNullOrWhiteSpace(desc))
            {
                return allFiles
                    .Where(f => string.Equals((f.Description ?? string.Empty).Trim(), desc, StringComparison.OrdinalIgnoreCase))
                    .Select(f => f.Id)
                    .ToList();
            }

            return new List<int>();
        }

        public List<DatFile> GetAllDatFiles()
        {
            var sql = @"SELECT * FROM ""DatFiles"" ORDER BY ""CreatedAt"" DESC, ""Id"" DESC";

            using (var connection = _database.OpenConnection())
            {
                return connection.Query<DatFile>(sql).ToList();
            }
        }

        private static readonly HashSet<string> KnownPlatformSlugs = PlatformCatalogService.KnownPlatformSlugs;

        public List<DatFile> GetDatFilesForPlatform(string platformSlug, string platformName = null, string libretroSystemName = null)
        {
            return FilterDatFilesForPlatform(GetAllDatFiles(), platformSlug, platformName, libretroSystemName);
        }

        public static List<DatFile> FilterDatFilesForPlatform(
            IEnumerable<DatFile> datFiles,
            string platformSlug,
            string platformName = null,
            string libretroSystemName = null)
        {
            if (datFiles == null)
            {
                return new List<DatFile>();
            }

            var slug = (platformSlug ?? string.Empty).Trim().ToLowerInvariant();
            var name = (platformName ?? slug).Trim().ToLowerInvariant();
            var sys = (libretroSystemName ?? name).Trim().ToLowerInvariant();

            if (string.IsNullOrWhiteSpace(slug) && string.IsNullOrWhiteSpace(name) && string.IsNullOrWhiteSpace(sys))
            {
                return new List<DatFile>();
            }

            return datFiles
                .Where(f => f != null && IsDatFilePlatformMatch(f, slug, name, sys))
                .ToList();
        }

        public List<DatEntry> GetEntriesForPlatform(string platformSlug, string platformName = null, string libretroSystemName = null)
        {
            using (var connection = _database.OpenConnection())
            {
                var matchedFileIds = GetMatchedDatFileIds(connection, platformSlug, platformName, libretroSystemName);
                if (matchedFileIds.Count == 0)
                {
                    return new List<DatEntry>();
                }

                var idList = string.Join(",", matchedFileIds);
                var sql = $@"
                    SELECT *
                    FROM ""DatEntries""
                    WHERE ""DatFileId"" IN ({idList})";

                return connection.Query<DatEntry>(sql).ToList();
            }
        }

        public bool HasEntriesForPlatform(string platformSlug, string platformName = null, string libretroSystemName = null)
        {
            using (var connection = _database.OpenConnection())
            {
                var matchedFileIds = GetMatchedDatFileIds(connection, platformSlug, platformName, libretroSystemName);
                if (matchedFileIds.Count == 0)
                {
                    return false;
                }

                var idList = string.Join(",", matchedFileIds);
                var sql = $@"
                    SELECT 1
                    FROM ""DatEntries""
                    WHERE ""DatFileId"" IN ({idList})
                    LIMIT 1";

                return connection.ExecuteScalar<int?>(sql).HasValue;
            }
        }

        private List<int> GetMatchedDatFileIds(System.Data.IDbConnection connection, string platformSlug, string platformName, string libretroSystemName)
        {
            var slug = (platformSlug ?? string.Empty).Trim().ToLowerInvariant();
            var name = (platformName ?? slug).Trim().ToLowerInvariant();
            var sys = (libretroSystemName ?? name).Trim().ToLowerInvariant();

            if (string.IsNullOrWhiteSpace(slug) && string.IsNullOrWhiteSpace(name) && string.IsNullOrWhiteSpace(sys))
            {
                return new List<int>();
            }

            var datFiles = GetCachedDatFileMetadata(connection);
            var matchedFileIds = new List<int>();

            foreach (var file in datFiles)
            {
                if (IsDatFilePlatformMatch(file, slug, name, sys))
                {
                    matchedFileIds.Add(file.Id);
                }
            }

            return matchedFileIds;
        }

        private static bool IsDatFilePlatformMatch(DatFile file, string slug, string name, string sys)
        {
            var desc = (file.Description ?? string.Empty).Trim().ToLowerInvariant();
            var fileName = (file.Name ?? string.Empty).Trim().ToLowerInvariant();

            if (IsRetiredCrossPlatformDatFile(slug, file))
            {
                return false;
            }

            if (!string.IsNullOrWhiteSpace(desc) && KnownPlatformSlugs.Contains(desc))
            {
                return desc == slug;
            }

            if (HasPlatformSubstringCollision(slug, fileName))
            {
                return false;
            }

            if (!string.IsNullOrWhiteSpace(slug) && (desc == slug || fileName == slug))
            {
                return true;
            }

            if (!string.IsNullOrWhiteSpace(name) && (fileName.Contains(name) || desc.Contains(name)))
            {
                return true;
            }

            if (!string.IsNullOrWhiteSpace(sys) && (fileName.Contains(sys) || desc.Contains(sys)))
            {
                return true;
            }

            if (!string.IsNullOrWhiteSpace(slug))
            {
                var aliases = PlatformCompatibilityValidator.GetAliasesForPlatform(slug);
                if (aliases.Any(a => a.Length >= 5 &&
                                     (fileName.Contains(a, StringComparison.OrdinalIgnoreCase) ||
                                      desc.Contains(a, StringComparison.OrdinalIgnoreCase))))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool HasPlatformSubstringCollision(string targetSlug, string datFileName)
        {
            if (string.IsNullOrWhiteSpace(datFileName))
            {
                return false;
            }

            switch (targetSlug)
            {
                case "nes":
                    return datFileName.Contains("super nintendo") || datFileName.Contains("snes") || datFileName.Contains("famicom disk system") || datFileName.Contains("fds");
                case "snes":
                    return datFileName.Contains("sufami turbo") || datFileName.Contains("satellaview");
                case "n64":
                    return datFileName.Contains("64dd") || datFileName.Contains("nintendo 64dd");
                case "gb":
                    return datFileName.Contains("game boy color") || datFileName.Contains("gbc") || datFileName.Contains("game boy advance") || datFileName.Contains("gba");
                case "gbc":
                    return datFileName.Contains("game boy advance") || datFileName.Contains("gba");
                case "gba":
                    return datFileName.Contains("e-reader") || datFileName.Contains("ereader");
                case "ps1":
                    return datFileName.Contains("playstation 2") || datFileName.Contains("ps2") ||
                           datFileName.Contains("playstation 3") || datFileName.Contains("ps3") ||
                           datFileName.Contains("psp") || datFileName.Contains("vita");
                case "ps2":
                    return datFileName.Contains("playstation 3") || datFileName.Contains("ps3");
                case "ps3":
                    return datFileName.Contains("(psn)") || datFileName.Contains("ps3 psn") || datFileName.Contains("playstation 3 psn");
                case "psp":
                    return datFileName.Contains("(psn)") || datFileName.Contains("psp psn") || datFileName.Contains("playstation portable psn");
                case "xbox":
                    return datFileName.Contains("360") || datFileName.Contains("one");
                case "xbox360":
                    return datFileName.Contains("(digital)") || datFileName.Contains("games on demand") || datFileName.Contains("title updates") || datFileName.Contains("xbla");
                case "wii":
                    return datFileName.Contains("wii u") || datFileName.Contains("wiiu") || datFileName.Contains("wiiware") || datFileName.Contains("wiivc") || datFileName.Contains("virtual console") || datFileName.Contains("(digital)");
                case "wiiu":
                    return datFileName.Contains("eshop") || datFileName.Contains("wiiuvc") || datFileName.Contains("virtual console") || datFileName.Contains("(digital)");
                case "genesis":
                    return datFileName.Contains("32x") || datFileName.Contains("sega cd") || datFileName.Contains("mega-cd") || datFileName.Contains("mega cd");
                case "sms":
                    return datFileName.Contains("genesis") || datFileName.Contains("mega drive") || datFileName.Contains("sega cd") || datFileName.Contains("game gear");
                case "pico":
                    return datFileName.Contains("beena");
                case "tg16":
                    return datFileName.Contains("tgcd") || datFileName.Contains("turbografx-cd") || datFileName.Contains("pc engine cd") || datFileName.Contains("supergrafx");
                case "jaguar":
                    return datFileName.Contains("jaguar cd") || datFileName.Contains("jaguarcd");
                case "neogeo":
                    return datFileName.Contains("pocket") || datFileName.Contains("ngp") || datFileName.Contains("neo geo cd") || datFileName.Contains("neo-geo cd") || datFileName.Contains("neogeocd");
                case "ngp":
                    return datFileName.Contains("color") || datFileName.Contains("ngpc");
                case "ws":
                    return datFileName.Contains("color") || datFileName.Contains("wsc") || datFileName.Contains("pocket challenge");
                case "wonderswan":
                    return (!datFileName.Contains("color") && !datFileName.Contains("wsc")) || datFileName.Contains("pocket challenge");
                case "odyssey2":
                    return datFileName.Contains("videopac+");
                case "cassettevision":
                    return datFileName.Contains("super cassette vision");
                case "nds":
                    return datFileName.Contains("3ds") || datFileName.Contains("dsiware") || datFileName.Contains("dsi shop") || datFileName.Contains("(digital)");
                case "3ds":
                    return datFileName.Contains("eshop") || datFileName.Contains("3dsware") || datFileName.Contains("3dsvc") || datFileName.Contains("virtual console") || datFileName.Contains("(digital)");
                case "switch":
                    return datFileName.Contains("eshop") || datFileName.Contains("(digital)");
                default:
                    return false;
            }
        }

        public DatEntry FindByCrc32(string crc32)
        {
            if (string.IsNullOrWhiteSpace(crc32) || string.Equals(crc32.Trim(), "00000000", System.StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            var sql = @"SELECT * FROM ""DatEntries"" WHERE ""Crc32"" = @crc32 LIMIT 1";

            using (var connection = _database.OpenConnection())
            {
                return connection.QueryFirstOrDefault<DatEntry>(sql, new { crc32 = crc32.Trim().ToLowerInvariant() });
            }
        }

        public DatEntry FindBySha1(string sha1)
        {
            if (string.IsNullOrWhiteSpace(sha1))
            {
                return null;
            }

            var sql = @"SELECT * FROM ""DatEntries"" WHERE ""Sha1"" = @sha1 LIMIT 1";

            using (var connection = _database.OpenConnection())
            {
                return connection.QueryFirstOrDefault<DatEntry>(sql, new { sha1 = sha1.ToLowerInvariant() });
            }
        }

        public DatEntry FindByMd5(string md5)
        {
            if (string.IsNullOrWhiteSpace(md5))
            {
                return null;
            }

            var sql = @"SELECT * FROM ""DatEntries"" WHERE ""Md5"" = @md5 LIMIT 1";

            using (var connection = _database.OpenConnection())
            {
                return connection.QueryFirstOrDefault<DatEntry>(sql, new { md5 = md5.ToLowerInvariant() });
            }
        }

        public DatEntry FindBySha256(string sha256)
        {
            if (string.IsNullOrWhiteSpace(sha256))
            {
                return null;
            }

            var sql = @"SELECT * FROM ""DatEntries"" WHERE ""Sha256"" = @sha256 LIMIT 1";

            using (var connection = _database.OpenConnection())
            {
                return connection.QueryFirstOrDefault<DatEntry>(sql, new { sha256 = sha256.ToLowerInvariant() });
            }
        }

        public DatEntry FindByChdSha1(string chdSha1, string platformSlug = null, string platformName = null)
        {
            var norm = DatEntryHashHelper.NormalizeHash(chdSha1);
            if (norm == null)
            {
                return null;
            }

            using (var connection = _database.OpenConnection())
            {
                return FindByChdSha1WithConnection(connection, norm, platformSlug, platformName);
            }
        }

        public DatEntryWithPlatform FindPlatformByChdSha1(string chdSha1, string preferredPlatformSlug = null)
        {
            var norm = DatEntryHashHelper.NormalizeHash(chdSha1);
            if (norm == null)
            {
                return null;
            }

            using (var connection = _database.OpenConnection())
            {
                var candidates = connection.Query<DatEntry>(
                    @"SELECT * FROM ""DatEntries"" WHERE ""ChdSha1"" = @hash LIMIT 100",
                    new { hash = norm }).ToList();

                return SelectBestPlatformMatch(connection, candidates, preferredPlatformSlug);
            }
        }

        public void SaveChdSha1(int datEntryId, string chdSha1)
        {
            var norm = DatEntryHashHelper.NormalizeHash(chdSha1);
            if (datEntryId <= 0 || norm == null)
            {
                return;
            }

            using (var connection = _database.OpenConnection())
            {
                connection.Execute(
                    @"UPDATE ""DatEntries"" SET ""ChdSha1"" = @chdSha1 WHERE ""Id"" = @id AND (""ChdSha1"" IS NULL OR ""ChdSha1"" = '')",
                    new { id = datEntryId, chdSha1 = norm });
            }
        }

        private DatEntry FindByChdSha1WithConnection(
            System.Data.IDbConnection connection,
            string normChdSha1,
            string platformSlug,
            string platformName)
        {
            var candidates = connection.Query<DatEntry>(
                @"SELECT * FROM ""DatEntries"" WHERE ""ChdSha1"" = @hash LIMIT 100",
                new { hash = normChdSha1 }).ToList();

            if (candidates.Count == 0)
            {
                return null;
            }

            if (candidates.Count == 1)
            {
                return candidates[0];
            }

            if (!string.IsNullOrWhiteSpace(platformSlug) || !string.IsNullOrWhiteSpace(platformName))
            {
                var ids = GetMatchedDatFileIds(connection, platformSlug, platformName, null);
                if (ids.Count > 0)
                {
                    var matchedFileIds = new HashSet<int>(ids);
                    return candidates
                        .OrderByDescending(c => matchedFileIds.Contains(c.DatFileId) ? 1 : 0)
                        .First();
                }
            }

            return candidates[0];
        }

        public DatFile GetDatFileById(int id)
        {
            var sql = @"SELECT * FROM ""DatFiles"" WHERE ""Id"" = @id LIMIT 1";

            using (var connection = _database.OpenConnection())
            {
                return connection.QueryFirstOrDefault<DatFile>(sql, new { id });
            }
        }

        public DatEntry FindBestMatch(string crc32, string md5 = null, string sha1 = null, string sha256 = null, string platformSlug = null, string platformName = null)
        {
            using (var connection = _database.OpenConnection())
            {
                return FindBestMatchWithConnection(connection, crc32, md5, sha1, sha256, platformSlug, platformName);
            }
        }

        public DatEntryWithPlatform FindPlatformByHash(string crc32, string sha1 = null, string md5 = null, string sha256 = null, string preferredPlatformSlug = null)
        {
            using (var connection = _database.OpenConnection())
            {
                var candidates = FindHashCandidatesWithConnection(connection, crc32, md5, sha1, sha256);
                return SelectBestPlatformMatch(connection, candidates, preferredPlatformSlug);
            }
        }

        private static DatEntryWithPlatform SelectBestPlatformMatch(
            System.Data.IDbConnection connection,
            List<DatEntry> candidates,
            string preferredPlatformSlug)
        {
            if (candidates == null || candidates.Count == 0)
            {
                return null;
            }

            var datFileIds = candidates.Select(c => c.DatFileId).Distinct().ToList();
            var idList = string.Join(",", datFileIds);
            var datFilesById = connection.Query<DatFile>($@"SELECT * FROM ""DatFiles"" WHERE ""Id"" IN ({idList})")
                .ToDictionary(d => d.Id);

            var resolved = new List<(DatEntry Entry, DatFile DatFile, string PlatformSlug)>(candidates.Count);
            foreach (var entry in candidates)
            {
                datFilesById.TryGetValue(entry.DatFileId, out var datFile);
                var desc = datFile?.Description?.Trim().ToLowerInvariant();
                var slug = !string.IsNullOrWhiteSpace(desc) && KnownPlatformSlugs.Contains(desc)
                    ? desc
                    : PlatformCompatibilityValidator.NormalizePlatformSlug(null, datFile?.Name ?? datFile?.Description);

                resolved.Add((entry, datFile, slug));
            }

            var nonRetired = resolved
                .Where(r => !IsRetiredCrossPlatformDatFile(r.PlatformSlug, r.DatFile))
                .ToList();
            if (nonRetired.Count > 0)
            {
                resolved = nonRetired;
            }

            var shadowedParents = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in resolved)
            {
                if (!string.IsNullOrWhiteSpace(item.PlatformSlug) &&
                    AddonToParentPlatform.TryGetValue(item.PlatformSlug, out var parentSlug))
                {
                    shadowedParents.Add(parentSlug);
                }
            }

            var filtered = resolved;
            if (shadowedParents.Count > 0)
            {
                var nonShadowed = resolved
                    .Where(r => string.IsNullOrWhiteSpace(r.PlatformSlug) || !shadowedParents.Contains(r.PlatformSlug))
                    .ToList();

                if (nonShadowed.Count > 0)
                {
                    filtered = nonShadowed;
                }
            }

            if (filtered.Count > 1)
            {
                var extCompatible = filtered
                    .Where(r => string.IsNullOrWhiteSpace(r.Entry?.RomName) ||
                                string.IsNullOrWhiteSpace(r.PlatformSlug) ||
                                PlatformCompatibilityValidator.IsLocalFileCompatible(r.Entry.RomName, r.PlatformSlug))
                    .ToList();

                if (extCompatible.Count > 0)
                {
                    filtered = extCompatible;
                }

                if (filtered.Count > 1)
                {
                    var extPreferred = filtered
                        .Where(r =>
                        {
                            var ext = !string.IsNullOrWhiteSpace(r.Entry?.RomName) ? Path.GetExtension(r.Entry.RomName) : null;
                            var inferredSlug = PlatformCompatibilityValidator.GetPlatformByExtension(ext);
                            return !string.IsNullOrWhiteSpace(inferredSlug) &&
                                   string.Equals(r.PlatformSlug, inferredSlug, StringComparison.OrdinalIgnoreCase);
                        })
                        .ToList();

                    if (extPreferred.Count > 0)
                    {
                        filtered = extPreferred;
                    }
                }
            }

            static bool IsPrimaryDat((DatEntry Entry, DatFile DatFile, string PlatformSlug) item)
            {
                return string.IsNullOrWhiteSpace(item.Entry?.SmdbPath) &&
                       (string.IsNullOrWhiteSpace(item.DatFile?.Category) ||
                        (!item.DatFile.Category.Contains("SMDB", StringComparison.OrdinalIgnoreCase) &&
                         !item.DatFile.Category.Contains("HTGDB", StringComparison.OrdinalIgnoreCase)));
            }

            var winnerPool = filtered;
            if (!string.IsNullOrWhiteSpace(preferredPlatformSlug))
            {
                var preferredMatches = filtered
                    .Where(r => string.Equals(r.PlatformSlug, preferredPlatformSlug, StringComparison.OrdinalIgnoreCase))
                    .ToList();

                if (preferredMatches.Count > 0)
                {
                    winnerPool = preferredMatches;
                }
            }

            var winner = winnerPool.FirstOrDefault(IsPrimaryDat);
            if (winner.Entry == null)
            {
                winner = winnerPool[0];
            }

            return new DatEntryWithPlatform
            {
                DatEntry = winner.Entry,
                DatFile = winner.DatFile,
                PlatformSlug = winner.PlatformSlug
            };
        }

        private static List<DatEntry> FindHashCandidatesWithConnection(
            System.Data.IDbConnection connection,
            string crc32,
            string md5,
            string sha1,
            string sha256)
        {
            var normSha256 = string.IsNullOrWhiteSpace(sha256) ? null : sha256.Trim().ToLowerInvariant();
            var normSha1 = string.IsNullOrWhiteSpace(sha1) ? null : sha1.Trim().ToLowerInvariant();
            var normMd5 = string.IsNullOrWhiteSpace(md5) ? null : md5.Trim().ToLowerInvariant();
            var normCrc32 = string.IsNullOrWhiteSpace(crc32) || string.Equals(crc32.Trim(), "00000000", System.StringComparison.OrdinalIgnoreCase)
                ? null
                : crc32.Trim().ToLowerInvariant();

            if (normSha256 == null && normSha1 == null && normMd5 == null && normCrc32 == null)
            {
                return null;
            }

            var conditions = new List<string>(4);
            var parameters = new DynamicParameters();

            if (normSha256 != null)
            {
                conditions.Add(@"""Sha256"" = @sha256");
                parameters.Add("sha256", normSha256);
            }

            if (normSha1 != null)
            {
                conditions.Add(@"""Sha1"" = @sha1");
                parameters.Add("sha1", normSha1);
            }

            if (normMd5 != null)
            {
                conditions.Add(@"""Md5"" = @md5");
                parameters.Add("md5", normMd5);
            }

            if (normCrc32 != null)
            {
                conditions.Add(@"""Crc32"" = @crc32");
                parameters.Add("crc32", normCrc32);
            }

            var sql = conditions.Count == 1
                ? $@"SELECT * FROM ""DatEntries"" WHERE {conditions[0]} LIMIT 100"
                : $@"SELECT * FROM ""DatEntries"" WHERE {string.Join(" OR ", conditions)} LIMIT 400";

            var allMatches = connection.Query<DatEntry>(sql, parameters).ToList();
            if (allMatches.Count == 0)
            {
                return null;
            }

            if (conditions.Count == 1)
            {
                return allMatches;
            }

            if (normSha256 != null)
            {
                var sha256Matches = allMatches
                    .Where(e => string.Equals(e.Sha256, normSha256, StringComparison.OrdinalIgnoreCase))
                    .Take(100)
                    .ToList();
                if (sha256Matches.Count > 0)
                {
                    return sha256Matches;
                }
            }

            if (normSha1 != null)
            {
                var sha1Matches = allMatches
                    .Where(e => string.Equals(e.Sha1, normSha1, StringComparison.OrdinalIgnoreCase))
                    .Take(100)
                    .ToList();
                if (sha1Matches.Count > 0)
                {
                    return sha1Matches;
                }
            }

            if (normMd5 != null)
            {
                var md5Matches = allMatches
                    .Where(e => string.Equals(e.Md5, normMd5, StringComparison.OrdinalIgnoreCase))
                    .Take(100)
                    .ToList();
                if (md5Matches.Count > 0)
                {
                    return md5Matches;
                }
            }

            if (normCrc32 != null)
            {
                var crc32Matches = allMatches
                    .Where(e => string.Equals(e.Crc32, normCrc32, StringComparison.OrdinalIgnoreCase))
                    .Take(100)
                    .ToList();
                if (crc32Matches.Count > 0)
                {
                    return crc32Matches;
                }
            }

            return null;
        }

        private DatEntry FindBestMatchWithConnection(
            System.Data.IDbConnection connection,
            string crc32,
            string md5,
            string sha1,
            string sha256,
            string platformSlug,
            string platformName)
        {
            var candidates = FindHashCandidatesWithConnection(connection, crc32, md5, sha1, sha256);

            if (candidates == null || candidates.Count == 0)
            {
                return null;
            }

            if (candidates.Count == 1)
            {
                return candidates[0];
            }

            HashSet<int> matchedFileIds = null;
            if (!string.IsNullOrWhiteSpace(platformSlug) || !string.IsNullOrWhiteSpace(platformName))
            {
                var ids = GetMatchedDatFileIds(connection, platformSlug, platformName, null);
                if (ids.Count > 0)
                {
                    matchedFileIds = new HashSet<int>(ids);
                }
            }

            if (matchedFileIds != null)
            {
                return candidates
                    .OrderByDescending(c => matchedFileIds.Contains(c.DatFileId) ? 1 : 0)
                    .First();
            }

            return candidates[0];
        }

        public List<DatFileEntryStats> GetDatFileEntryStats()
        {
            const string sql = @"
                SELECT
                    ""DatFileId"" AS DatFileId,
                    COUNT(*) AS TotalEntries,
                    COALESCE(SUM(CASE WHEN COALESCE(""Crc32"", '') != '' AND LOWER(TRIM(""Crc32"")) != '00000000' THEN 1 ELSE 0 END), 0) AS Crc32Count,
                    COALESCE(SUM(CASE WHEN COALESCE(""Md5"", '') != '' THEN 1 ELSE 0 END), 0) AS Md5Count,
                    COALESCE(SUM(CASE WHEN COALESCE(""Sha1"", '') != '' THEN 1 ELSE 0 END), 0) AS Sha1Count,
                    COALESCE(SUM(CASE WHEN COALESCE(""Sha256"", '') != '' THEN 1 ELSE 0 END), 0) AS Sha256Count,
                    COALESCE(SUM(CASE WHEN COALESCE(""ChdSha1"", '') != '' THEN 1 ELSE 0 END), 0) AS ChdSha1Count
                FROM ""DatEntries""
                GROUP BY ""DatFileId""";

            using (var connection = _database.OpenConnection())
            {
                return connection.Query<DatFileEntryStats>(sql).ToList();
            }
        }

        public List<DatEntry> GetEntriesForDatFile(int datFileId)
        {
            if (datFileId <= 0)
            {
                return new List<DatEntry>();
            }

            using (var connection = _database.OpenConnection())
            {
                return connection.Query<DatEntry>(
                    @"SELECT * FROM ""DatEntries"" WHERE ""DatFileId"" = @datFileId",
                    new { datFileId }).ToList();
            }
        }

        public List<DatEntry> SearchEntriesForDatFiles(IReadOnlyCollection<int> datFileIds, string query = null, int limit = 50)
        {
            if (datFileIds == null || datFileIds.Count == 0)
            {
                return new List<DatEntry>();
            }

            var validIds = datFileIds.Where(id => id > 0).Distinct().ToList();
            if (validIds.Count == 0)
            {
                return new List<DatEntry>();
            }

            var safeLimit = Math.Clamp(limit, 1, 200);
            var idList = string.Join(",", validIds);

            using (var connection = _database.OpenConnection())
            {
                if (string.IsNullOrWhiteSpace(query))
                {
                    var sql = $@"
                        SELECT *
                        FROM ""DatEntries""
                        WHERE ""DatFileId"" IN ({idList})
                        ORDER BY
                            CASE WHEN COALESCE(""ChdSha1"", '') != '' OR COALESCE(""Sha256"", '') != '' THEN 0 ELSE 1 END,
                            ""GameName"" ASC,
                            ""Id"" ASC
                        LIMIT @safeLimit";

                    return connection.Query<DatEntry>(sql, new { safeLimit }).ToList();
                }

                var pattern = $"%{query.Trim().ToLowerInvariant()}%";
                var searchSql = $@"
                    SELECT *
                    FROM ""DatEntries""
                    WHERE ""DatFileId"" IN ({idList})
                      AND (LOWER(COALESCE(""GameName"", '')) LIKE @pattern
                           OR LOWER(COALESCE(""RomName"", '')) LIKE @pattern
                           OR LOWER(COALESCE(""Crc32"", '')) LIKE @pattern
                           OR LOWER(COALESCE(""Md5"", '')) LIKE @pattern
                           OR LOWER(COALESCE(""Sha1"", '')) LIKE @pattern
                           OR LOWER(COALESCE(""Sha256"", '')) LIKE @pattern
                           OR LOWER(COALESCE(""ChdSha1"", '')) LIKE @pattern)
                    ORDER BY ""GameName"" ASC, ""Id"" ASC
                    LIMIT @safeLimit";

                return connection.Query<DatEntry>(searchSql, new { pattern, safeLimit }).ToList();
            }
        }

        public List<DatEntry> SearchByName(string query, int limit = 50)
        {
            if (string.IsNullOrWhiteSpace(query))
            {
                return new List<DatEntry>();
            }

            var pattern = $"%{query.Trim().ToLowerInvariant()}%";
            var sql = @"SELECT * FROM ""DatEntries"" WHERE LOWER(""GameName"") LIKE @pattern OR LOWER(""RomName"") LIKE @pattern LIMIT @limit";

            using (var connection = _database.OpenConnection())
            {
                return connection.Query<DatEntry>(sql, new { pattern, limit }).ToList();
            }
        }
    }
}
