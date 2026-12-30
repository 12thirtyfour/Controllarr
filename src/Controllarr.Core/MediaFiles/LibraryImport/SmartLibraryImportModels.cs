using System;
using System.Collections.Generic;

namespace Controllarr.Core.MediaFiles.LibraryImport
{
    public enum SmartImportMode
    {
        Move = 0,
        Copy = 1,
        AdoptInPlace = 2
    }

    public enum SmartImportItemStatus
    {
        Verified = 0,
        Duplicate = 1,
        Unverified = 2
    }

    public enum SmartImportJobState
    {
        Queued = 0,
        Scanning = 1,
        Importing = 2,
        Completed = 3,
        Cancelled = 4,
        Failed = 5
    }

    public class SmartImportScanItem
    {
        public string FilePath { get; set; }
        public string FileName { get; set; }
        public long Size { get; set; }
        public SmartImportItemStatus Status { get; set; }
        public string PlatformSlug { get; set; }
        public string PlatformName { get; set; }
        public int? ExistingPlatformId { get; set; }
        public int PlatformCatalogId { get; set; }
        public string GameName { get; set; }
        public string RegionFolder { get; set; }
        public string Crc32 { get; set; }
        public string Sha1 { get; set; }
        public string ChdSha1 { get; set; }
        public string Reason { get; set; }
    }

    public class SmartImportPlatformGroup
    {
        public string PlatformSlug { get; set; }
        public string PlatformName { get; set; }
        public int PlatformCatalogId { get; set; }
        public int? ExistingPlatformId { get; set; }
        public bool IsNewPlatform => !ExistingPlatformId.HasValue;
        public int VerifiedCount { get; set; }
        public int DuplicateCount { get; set; }
        public long VerifiedBytes { get; set; }
        public List<SmartImportScanItem> Items { get; set; } = new List<SmartImportScanItem>();
    }

    public class SmartImportScanResult
    {
        public string ScanId { get; set; }
        public string FolderPath { get; set; }
        public int TotalFilesScanned { get; set; }
        public int VerifiedCount { get; set; }
        public int DuplicateCount { get; set; }
        public int UnverifiedCount { get; set; }
        public List<SmartImportPlatformGroup> Platforms { get; set; } = new List<SmartImportPlatformGroup>();
        public List<SmartImportScanItem> UnverifiedItems { get; set; } = new List<SmartImportScanItem>();
    }

    public class SmartImportExecuteRequest
    {
        public string FolderPath { get; set; }
        public string RootFolderPath { get; set; }
        public SmartImportMode Mode { get; set; } = SmartImportMode.Move;
        public bool AutoAddMissingPlatforms { get; set; } = true;
        public string ScanId { get; set; }
        public List<string> FilePaths { get; set; } = new List<string>();
    }

    public class SmartImportExecuteResult
    {
        public int ImportedCount { get; set; }
        public int SkippedDuplicateCount { get; set; }
        public int SkippedUnverifiedCount { get; set; }
        public int FailedCount { get; set; }
        public int PlatformsProvisionedCount { get; set; }
        public List<int> AffectedPlatformIds { get; set; } = new List<int>();
        public List<string> Errors { get; set; } = new List<string>();
    }

    public class SmartImportStartJobRequest
    {
        public string FolderPath { get; set; }
        public string RootFolderPath { get; set; }
        public SmartImportMode Mode { get; set; } = SmartImportMode.Move;
        public bool AutoAddMissingPlatforms { get; set; } = true;
        public bool DryRun { get; set; }
        public string ScanId { get; set; }
        public List<string> FilePaths { get; set; } = new List<string>();
    }

    public class SmartImportJobStatus
    {
        public string JobId { get; set; }
        public int CommandId { get; set; }
        public string FolderPath { get; set; }
        public string RootFolderPath { get; set; }
        public SmartImportMode Mode { get; set; }
        public bool AutoAddMissingPlatforms { get; set; }
        public bool DryRun { get; set; }
        public string ScanId { get; set; }
        public SmartImportJobState State { get; set; }
        public DateTime StartedAtUtc { get; set; }
        public DateTime? CompletedAtUtc { get; set; }
        public int TotalDiscoveredFiles { get; set; }
        public int ProcessedCount { get; set; }
        public int VerifiedCount { get; set; }
        public int ImportedCount { get; set; }
        public int SkippedDuplicateCount { get; set; }
        public int SkippedUnverifiedCount { get; set; }
        public int FailedCount { get; set; }
        public int PlatformsProvisionedCount { get; set; }
        public string CurrentFile { get; set; }
        public string Message { get; set; }
        public List<int> AffectedPlatformIds { get; set; } = new List<int>();
        public List<string> Errors { get; set; } = new List<string>();
        public SmartImportScanResult ScanResult { get; set; }
        public SmartImportExecuteResult ExecuteResult { get; set; }
    }
}
