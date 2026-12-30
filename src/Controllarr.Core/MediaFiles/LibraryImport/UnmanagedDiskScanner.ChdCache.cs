using System.Collections.Generic;
using Controllarr.Core.Dat;

namespace Controllarr.Core.MediaFiles.LibraryImport
{
    public partial class UnmanagedDiskScanner
    {
        internal static ChdCacheService DefaultChdCache { get; } = new ChdCacheService(null, FileHashCacheStore.DefaultInstance);

        internal static void ClearUnverifiedChdCache() => DefaultChdCache.ClearUnverifiedChdCache();

        internal static void ConfigureUnverifiedChdCachePath(string cacheFilePath) => DefaultChdCache.ConfigureUnverifiedChdCachePath(cacheFilePath);

        internal static void ReloadUnverifiedChdCacheForTests() => DefaultChdCache.ReloadUnverifiedChdCacheForTests();

        internal static void ClearVerifiedChdCache() => DefaultChdCache.ClearVerifiedChdCache();

        internal static void ConfigureVerifiedChdCachePath(string cacheFilePath) => DefaultChdCache.ConfigureVerifiedChdCachePath(cacheFilePath);

        internal static void ReloadVerifiedChdCacheForTests() => DefaultChdCache.ReloadVerifiedChdCacheForTests();

        internal static void RecordVerifiedChdHashes(
            string chdPath,
            IDictionary<string, string> verifiedHashes,
            IDatCacheService datCacheService = null) =>
            DefaultChdCache.RecordVerifiedChdHashes(chdPath, verifiedHashes, datCacheService);
    }
}
