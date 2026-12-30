using System.Collections.Generic;

namespace Controllarr.Core.Indexers.Prowlarr
{
    public class ProwlarrSettingsModel
    {
        public string Url { get; set; } = string.Empty;
        public string ApiKey { get; set; } = string.Empty;
        public bool SyncUsenet { get; set; } = true;
        public bool SyncTorrent { get; set; } = true;
        public bool OnlyGameCategories { get; set; }
        public bool RemoveStaleIndexers { get; set; }
    }

    public class ProwlarrConnectionRequestModel
    {
        public string Url { get; set; } = string.Empty;
        public string ApiKey { get; set; } = string.Empty;
    }

    public class ProwlarrTestResultModel
    {
        public bool Success { get; set; }
        public string Message { get; set; } = string.Empty;
        public string AppName { get; set; } = string.Empty;
        public string Version { get; set; } = string.Empty;
        public int IndexerCount { get; set; }
    }

    public class ProwlarrRemoteIndexerModel
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Protocol { get; set; } = string.Empty;
        public bool Enable { get; set; }
        public bool SupportsRss { get; set; }
        public bool SupportsSearch { get; set; }
        public int Priority { get; set; } = 25;
        public bool HasConsoleCategories { get; set; }
        public List<int> ConsoleCategories { get; set; } = new List<int>();
        public bool AlreadySynced { get; set; }
        public int? SyncedIndexerId { get; set; }
    }

    public class ProwlarrSyncRequestModel
    {
        public string Url { get; set; } = string.Empty;
        public string ApiKey { get; set; } = string.Empty;
        public bool SyncUsenet { get; set; } = true;
        public bool SyncTorrent { get; set; } = true;
        public bool OnlyGameCategories { get; set; }
        public bool RemoveStaleIndexers { get; set; }
        public List<int> SelectedIndexerIds { get; set; } = new List<int>();
    }

    public class ProwlarrSyncResultModel
    {
        public bool Success { get; set; }
        public string Message { get; set; } = string.Empty;
        public int AddedCount { get; set; }
        public int UpdatedCount { get; set; }
        public int RemovedCount { get; set; }
        public int SkippedCount { get; set; }
        public List<string> Warnings { get; set; } = new List<string>();
    }
}
