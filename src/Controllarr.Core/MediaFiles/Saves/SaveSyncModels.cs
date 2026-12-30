using System;
using System.Collections.Generic;

namespace Controllarr.Core.MediaFiles.Saves
{
    public enum SaveSyncDirection
    {
        Backup = 0,
        Restore = 1,
        Bidirectional = 2
    }

    public class SaveSyncPresetInfo
    {
        public string Key { get; set; }
        public string Name { get; set; }
        public string Description { get; set; }
        public string RelativeSavesRoot { get; set; }
    }

    public class SaveFileSyncItem
    {
        public string RelativePath { get; set; }
        public long Size { get; set; }
        public DateTime? SourceModifiedUtc { get; set; }
        public DateTime? BackupModifiedUtc { get; set; }
        public string Status { get; set; }
    }

    public class SaveSyncScanResult
    {
        public string SourceRoot { get; set; }
        public string BackupRoot { get; set; }
        public int TotalCount { get; set; }
        public int NewCount { get; set; }
        public int UpdatedCount { get; set; }
        public int InSyncCount { get; set; }
        public long TotalBytes { get; set; }
        public List<SaveFileSyncItem> Items { get; set; } = new List<SaveFileSyncItem>();
    }

    public class SaveSyncRequest
    {
        public string SourceMountPath { get; set; }
        public string BackupPath { get; set; }
        public string Preset { get; set; } = "generic";
        public SaveSyncDirection Direction { get; set; } = SaveSyncDirection.Backup;
        public bool KeepPreviousBackup { get; set; } = true;
    }

    public class SaveSyncResult
    {
        public int CopiedToBackupCount { get; set; }
        public int RestoredToDeviceCount { get; set; }
        public int SkippedCount { get; set; }
        public int BackedUpPreviousCount { get; set; }
        public long BytesTransferred { get; set; }
        public List<string> Errors { get; set; } = new List<string>();
    }
}
