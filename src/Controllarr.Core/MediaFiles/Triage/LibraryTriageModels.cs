using System.Collections.Generic;

namespace Controllarr.Core.MediaFiles.Triage
{
    public enum LibraryTriageCategory
    {
        Unverified = 0,
        Duplicate = 1,
        Misfiled = 2,
        Corrupt = 3,
        CompressionMismatch = 4
    }

    public class LibraryTriageItem
    {
        public string FilePath { get; set; }
        public string RelativePath { get; set; }
        public string FileName { get; set; }
        public long Size { get; set; }
        public LibraryTriageCategory Category { get; set; }
        public string Reason { get; set; }
        public string Crc32 { get; set; }
        public string Sha1 { get; set; }
        public string ChdSha1 { get; set; }
        public bool IsIgnored { get; set; }
        public int? DuplicateOfRomFileId { get; set; }
        public string DuplicateOfRelativePath { get; set; }
        public int? SuggestedPlatformId { get; set; }
        public string SuggestedPlatformName { get; set; }
        public string SuggestedPlatformSlug { get; set; }
        public int? SuggestedPlatformCatalogId { get; set; }
        public string SuggestedGameName { get; set; }
        public int? RomFileId { get; set; }
    }

    public class LibraryTriageScanResult
    {
        public int PlatformId { get; set; }
        public string PlatformTitle { get; set; }
        public string PlatformSlug { get; set; }
        public string PlatformPath { get; set; }
        public int TotalUnmappedCount { get; set; }
        public int DuplicateCount { get; set; }
        public int MisfiledCount { get; set; }
        public int UnverifiedCount { get; set; }
        public int CorruptCount { get; set; }
        public int CompressionMismatchCount { get; set; }
        public int IgnoredCount { get; set; }
        public long ReclaimableBytes { get; set; }
        public List<LibraryTriageItem> Items { get; set; } = new List<LibraryTriageItem>();
    }

    public class LibraryTriageActionResult
    {
        public int ProcessedCount { get; set; }
        public int SkippedCount { get; set; }
        public int FailedCount { get; set; }
        public long BytesReclaimed { get; set; }
        public List<string> Errors { get; set; } = new List<string>();
    }

    public class LibraryTriagePlatformSummary
    {
        public int PlatformId { get; set; }
        public string PlatformTitle { get; set; }
        public string PlatformSlug { get; set; }
        public int TotalUnmappedCount { get; set; }
        public int MisfiledCount { get; set; }
        public int DuplicateCount { get; set; }
        public int CorruptCount { get; set; }
        public int UnverifiedCount { get; set; }
        public int CompressionMismatchCount { get; set; }
        public long ReclaimableBytes { get; set; }
    }

    public class LibraryTriageGlobalSummary
    {
        public System.DateTime ScannedAtUtc { get; set; }
        public int ScannedPlatforms { get; set; }
        public int TotalUnmappedCount { get; set; }
        public int MisfiledCount { get; set; }
        public int DuplicateCount { get; set; }
        public int CorruptCount { get; set; }
        public int UnverifiedCount { get; set; }
        public int CompressionMismatchCount { get; set; }
        public long ReclaimableBytes { get; set; }
        public List<LibraryTriagePlatformSummary> Platforms { get; set; } = new List<LibraryTriagePlatformSummary>();
    }
}
