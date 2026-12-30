using System.Collections.Generic;
using Controllarr.Core.Dat;

namespace Controllarr.Core.MediaFiles.LibraryImport
{
    public interface IChdCacheService
    {
        void ClearUnverifiedChdCache();
        void ClearVerifiedChdCache();
        bool IsUnverifiedChdUnchanged(string chdPath, long length, long lastWriteTicks);
        void MarkUnverifiedChd(string chdPath, long length, long lastWriteTicks);
        void RemoveUnverifiedChd(string chdPath);
        bool TryGetVerifiedChdHashes(string chdSha1, out Dictionary<string, string> hashes);
        void RecordVerifiedChdHashes(
            string chdPath,
            IDictionary<string, string> verifiedHashes,
            IDatCacheService datCacheService = null);
    }
}
