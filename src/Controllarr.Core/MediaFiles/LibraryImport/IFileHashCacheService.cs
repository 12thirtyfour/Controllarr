using System.Collections.Generic;

namespace Controllarr.Core.MediaFiles.LibraryImport
{
    public interface IFileHashCacheService
    {
        bool TryGet(
            string filePath,
            long fileLength,
            long lastWriteTicks,
            bool requireSha256,
            out Dictionary<string, string> hashes);

        void Set(
            string filePath,
            long fileLength,
            long lastWriteTicks,
            bool includedSha256,
            Dictionary<string, string> hashes);

        void Remove(IEnumerable<string> filePaths);
        void PurgeUnverifiedChdEntries();
        void Flush();
        void Clear();
    }
}
