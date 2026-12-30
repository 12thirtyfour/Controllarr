using System.Collections.Generic;

namespace Controllarr.Core.Dat
{
    public class DatFileEntryStats
    {
        public int DatFileId { get; set; }
        public int TotalEntries { get; set; }
        public int Crc32Count { get; set; }
        public int Md5Count { get; set; }
        public int Sha1Count { get; set; }
        public int Sha256Count { get; set; }
        public int ChdSha1Count { get; set; }
    }

    public class DatEntryWithPlatform
    {
        public DatEntry DatEntry { get; set; }
        public DatFile DatFile { get; set; }
        public string PlatformSlug { get; set; }
    }

    public interface IDatCacheService
    {
        DatFile Insert(DatFile datFile, List<DatEntry> datEntries);
        List<DatFile> InsertBatch(IReadOnlyList<(DatFile DatFile, List<DatEntry> Entries)> batch);
        int PruneEmptyDatFiles();
        int PruneRedundantDatFilesForPlatform(string platformSlug, bool removeRetiredGameTdb = false);
        int PruneRetiredCrossPlatformDatFiles();
        int NormalizeLegacyHtgdbDatLabels();
        List<DatFile> GetAllDatFiles();
        DatFile GetDatFileById(int id);
        List<DatFileEntryStats> GetDatFileEntryStats();
        List<DatEntry> SearchEntriesForDatFiles(IReadOnlyCollection<int> datFileIds, string query = null, int limit = 50);
        List<DatEntry> GetEntriesForDatFile(int datFileId);
        List<DatFile> GetDatFilesForPlatform(string platformSlug, string platformName = null, string libretroSystemName = null);
        List<DatEntry> GetEntriesForPlatform(string platformSlug, string platformName = null, string libretroSystemName = null);
        bool HasEntriesForPlatform(string platformSlug, string platformName = null, string libretroSystemName = null);

        DatEntry FindByCrc32(string crc32);
        DatEntry FindBySha1(string sha1);
        DatEntry FindByMd5(string md5);
        DatEntry FindBySha256(string sha256);
        DatEntry FindByChdSha1(string chdSha1, string platformSlug = null, string platformName = null);
        DatEntry FindBestMatch(string crc32, string md5 = null, string sha1 = null, string sha256 = null, string platformSlug = null, string platformName = null);
        DatEntryWithPlatform FindPlatformByHash(string crc32, string sha1 = null, string md5 = null, string sha256 = null, string preferredPlatformSlug = null);
        DatEntryWithPlatform FindPlatformByChdSha1(string chdSha1, string preferredPlatformSlug = null);
        void SaveChdSha1(int datEntryId, string chdSha1);
        List<DatEntry> SearchByName(string query, int limit = 50);
    }
}
