using System.Collections.Generic;
using Controllarr.Core.Datastore;

namespace Controllarr.Core.MediaFiles.LibraryImport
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
        internal static FileHashCacheService DefaultInstance { get; } = new FileHashCacheService();

        internal static void ConfigureDatabase(IMainDatabase database) => DefaultInstance.ConfigureDatabase(database);

        internal static void ConfigureLegacyJsonPath(string cacheFilePath) => DefaultInstance.ConfigureLegacyJsonPath(cacheFilePath);

        internal static bool TryGet(
            string filePath,
            long fileLength,
            long lastWriteTicks,
            bool requireSha256,
            out Dictionary<string, string> hashes) =>
            DefaultInstance.TryGet(filePath, fileLength, lastWriteTicks, requireSha256, out hashes);

        internal static void Set(
            string filePath,
            long fileLength,
            long lastWriteTicks,
            bool includedSha256,
            Dictionary<string, string> hashes) =>
            DefaultInstance.Set(filePath, fileLength, lastWriteTicks, includedSha256, hashes);

        internal static void Flush() => DefaultInstance.Flush();

        internal static void Remove(IEnumerable<string> filePaths) => DefaultInstance.Remove(filePaths);

        internal static void PurgeUnverifiedChdEntries() => DefaultInstance.PurgeUnverifiedChdEntries();

        internal static void Clear() => DefaultInstance.Clear();

        internal static void ClearMemoryOnlyForTests() => DefaultInstance.ClearMemoryOnlyForTests();

        internal static void ReloadForTests() => DefaultInstance.ReloadForTests();
    }
}
