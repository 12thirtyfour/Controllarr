namespace Controllarr.Api.V5.System;

public class ToolchainStatusResource
{
    public List<ToolchainToolResource> Tools { get; set; } = new();
    public DatCatalogSummaryResource DatCatalog { get; set; } = new();
    public StoragePathSpaceResource AppDataSpace { get; set; } = new();
    public StoragePathSpaceResource TempSpace { get; set; } = new();
}

public class ToolchainToolResource
{
    public string Name { get; set; } = string.Empty;
    public string Executable { get; set; } = string.Empty;
    public bool Available { get; set; }
    public string? Version { get; set; }
}

public class DatCatalogSummaryResource
{
    public int DatFileCount { get; set; }
    public int TotalEntryCount { get; set; }
    public int Crc32Count { get; set; }
    public int Md5Count { get; set; }
    public int Sha1Count { get; set; }
    public int ChdSha1Count { get; set; }
    public DateTime? LastUpdatedUtc { get; set; }
}

public class StoragePathSpaceResource
{
    public string Path { get; set; } = string.Empty;
    public long? FreeSpace { get; set; }
    public long? TotalSpace { get; set; }
}
