using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using NLog;
using NzbDrone.Common.EnvironmentInfo;
using NzbDrone.Core.Dat.Commands;
using NzbDrone.Core.Lifecycle;
using NzbDrone.Core.Messaging.Commands;
using NzbDrone.Core.Messaging.Events;

namespace NzbDrone.Core.Dat
{
    public class DatSeedEntry
    {
        [JsonPropertyName("g")]
        public string GameName { get; set; }

        [JsonPropertyName("r")]
        public string RomName { get; set; }

        [JsonPropertyName("s")]
        public long Size { get; set; }

        [JsonPropertyName("c")]
        public string Crc32 { get; set; }

        [JsonPropertyName("m")]
        public string Md5 { get; set; }

        [JsonPropertyName("h1")]
        public string Sha1 { get; set; }

        [JsonPropertyName("h256")]
        public string Sha256 { get; set; }

        [JsonPropertyName("chd")]
        public string ChdSha1 { get; set; }

        [JsonPropertyName("p")]
        public string SmdbPath { get; set; }

        [JsonPropertyName("reg")]
        public string Region { get; set; }
    }

    public class DatSeedFile
    {
        public string Name { get; set; }
        public string Description { get; set; }
        public string Category { get; set; }
        public string Version { get; set; }
        public string Author { get; set; }
        public string ContentHash { get; set; }
        public List<DatSeedEntry> Entries { get; set; } = new List<DatSeedEntry>();
    }

    public class DatSeedBundle
    {
        public int SeedVersion { get; set; } = 1;
        public DateTime CreatedAtUtc { get; set; }
        public List<DatSeedFile> Files { get; set; } = new List<DatSeedFile>();
    }

    public interface IDatSeedService
    {
        int ImportSeedBundleIfPresent(string explicitPath = null);
        int ExportSeedBundle(string outputPath);
    }

    public class DatSeedService : IDatSeedService, IHandle<ApplicationStartedEvent>
    {
        public const string SeedFileName = "dat-seed.json.gz";

        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
        };

        private readonly IDatCacheService _datCacheService;
        private readonly IAppFolderInfo _appFolderInfo;
        private readonly IManageCommandQueue _commandQueueManager;
        private readonly Logger _logger;

        public DatSeedService(
            IDatCacheService datCacheService,
            IAppFolderInfo appFolderInfo,
            IManageCommandQueue commandQueueManager,
            Logger logger)
        {
            _datCacheService = datCacheService;
            _appFolderInfo = appFolderInfo;
            _commandQueueManager = commandQueueManager;
            _logger = logger;
        }

        public void Handle(ApplicationStartedEvent message)
        {
            try
            {
                var existing = _datCacheService?.GetAllDatFiles();
                if (existing != null && existing.Count > 0)
                {
                    return;
                }

                var importedCount = ImportSeedBundleIfPresent();
                _logger.Info(
                    "First-run DAT index initialization: imported {0} pre-seeded DAT catalog(s); queuing background incremental DAT sync.",
                    importedCount);

                _commandQueueManager?.Push(new UpdateDatCatalogsCommand { AllPlatforms = true });
            }
            catch (Exception ex)
            {
                _logger.Warn(ex, "Unable to complete first-run DAT seed initialization");
            }
        }

        public int ImportSeedBundleIfPresent(string explicitPath = null)
        {
            if (_datCacheService == null)
            {
                return 0;
            }

            var candidatePaths = new List<string>();
            if (!string.IsNullOrWhiteSpace(explicitPath))
            {
                candidatePaths.Add(explicitPath);
            }
            else
            {
                if (!string.IsNullOrWhiteSpace(_appFolderInfo?.StartUpFolder))
                {
                    candidatePaths.Add(Path.Combine(_appFolderInfo.StartUpFolder, SeedFileName));
                }

                candidatePaths.Add(Path.Combine(AppContext.BaseDirectory, SeedFileName));
                if (!string.IsNullOrWhiteSpace(_appFolderInfo?.AppDataFolder))
                {
                    candidatePaths.Add(Path.Combine(_appFolderInfo.AppDataFolder, SeedFileName));
                }
            }

            var seedPath = candidatePaths.FirstOrDefault(File.Exists);
            if (string.IsNullOrWhiteSpace(seedPath))
            {
                return 0;
            }

            using var fileStream = File.OpenRead(seedPath);
            using var gzipStream = new GZipStream(fileStream, CompressionMode.Decompress);
            var bundle = JsonSerializer.Deserialize<DatSeedBundle>(gzipStream, JsonOptions);
            if (bundle?.Files == null || bundle.Files.Count == 0)
            {
                return 0;
            }

            var batch = new List<(DatFile DatFile, List<DatEntry> Entries)>(bundle.Files.Count);
            foreach (var seedFile in bundle.Files)
            {
                if (seedFile == null || string.IsNullOrWhiteSpace(seedFile.Name) || seedFile.Entries == null || seedFile.Entries.Count == 0)
                {
                    continue;
                }

                var datFile = new DatFile
                {
                    Name = seedFile.Name,
                    Description = seedFile.Description,
                    Category = seedFile.Category,
                    Version = seedFile.Version,
                    Author = seedFile.Author,
                    ContentHash = seedFile.ContentHash,
                    CreatedAt = bundle.CreatedAtUtc == default ? DateTime.UtcNow : bundle.CreatedAtUtc
                };

                var entries = seedFile.Entries.Select(e => new DatEntry
                {
                    GameName = e.GameName,
                    RomName = e.RomName,
                    Size = e.Size,
                    Crc32 = e.Crc32,
                    Md5 = e.Md5,
                    Sha1 = e.Sha1,
                    Sha256 = e.Sha256,
                    ChdSha1 = e.ChdSha1,
                    SmdbPath = e.SmdbPath,
                    Region = e.Region,
                    Status = "verified"
                }).ToList();

                batch.Add((datFile, entries));
            }

            if (batch.Count == 0)
            {
                return 0;
            }

            var inserted = _datCacheService.InsertBatch(batch);
            return inserted?.Count ?? 0;
        }

        public int ExportSeedBundle(string outputPath)
        {
            if (_datCacheService == null || string.IsNullOrWhiteSpace(outputPath))
            {
                return 0;
            }

            var allFiles = _datCacheService.GetAllDatFiles() ?? new List<DatFile>();
            var bundle = new DatSeedBundle
            {
                SeedVersion = 1,
                CreatedAtUtc = DateTime.UtcNow
            };

            foreach (var file in allFiles)
            {
                if (file == null || file.Id <= 0)
                {
                    continue;
                }

                var entries = _datCacheService.GetEntriesForDatFile(file.Id);
                if (entries == null || entries.Count == 0)
                {
                    continue;
                }

                bundle.Files.Add(new DatSeedFile
                {
                    Name = file.Name,
                    Description = file.Description,
                    Category = file.Category,
                    Version = file.Version,
                    Author = file.Author,
                    ContentHash = file.ContentHash,
                    Entries = entries.Select(e => new DatSeedEntry
                    {
                        GameName = e.GameName,
                        RomName = e.RomName,
                        Size = e.Size,
                        Crc32 = e.Crc32,
                        Md5 = e.Md5,
                        Sha1 = e.Sha1,
                        Sha256 = e.Sha256,
                        ChdSha1 = e.ChdSha1,
                        SmdbPath = e.SmdbPath,
                        Region = e.Region
                    }).ToList()
                });
            }

            var dir = Path.GetDirectoryName(outputPath);
            if (!string.IsNullOrWhiteSpace(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

            using var fileStream = File.Create(outputPath);
            using var gzipStream = new GZipStream(fileStream, CompressionLevel.Optimal);
            JsonSerializer.Serialize(gzipStream, bundle, JsonOptions);
            return bundle.Files.Count;
        }
    }
}
