using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Controllarr.Common.Http;
using Controllarr.Core.Configuration;
using Controllarr.Core.Indexers.Newznab;
using Controllarr.Core.Indexers.Torznab;
using NLog;

namespace Controllarr.Core.Indexers.Prowlarr
{
    public interface IProwlarrSyncService
    {
        ProwlarrSettingsModel GetSettings();
        ProwlarrSettingsModel SaveSettings(ProwlarrSettingsModel model);
        ProwlarrTestResultModel TestConnection(string url, string apiKey);
        List<ProwlarrRemoteIndexerModel> GetRemoteIndexers(string url, string apiKey);
        ProwlarrSyncResultModel SyncIndexers(ProwlarrSyncRequestModel request);
    }

    public class ProwlarrSyncService : IProwlarrSyncService
    {
        private static readonly int[] DefaultConsoleCategories =
        {
            1000, 1010, 1020, 1030, 1040, 1050, 1060, 1070, 1080, 1090, 1110, 1120, 1130, 1140, 1180
        };

        private readonly IHttpClient _httpClient;
        private readonly IConfigService _configService;
        private readonly IIndexerRepository _indexerRepository;
        private readonly Logger _logger;

        public ProwlarrSyncService(
            IHttpClient httpClient,
            IConfigService configService,
            IIndexerRepository indexerRepository,
            Logger logger)
        {
            _httpClient = httpClient;
            _configService = configService;
            _indexerRepository = indexerRepository;
            _logger = logger;
        }

        public ProwlarrSettingsModel GetSettings()
        {
            return new ProwlarrSettingsModel
            {
                Url = _configService.ProwlarrUrl ?? string.Empty,
                ApiKey = _configService.ProwlarrApiKey ?? string.Empty,
                SyncUsenet = _configService.ProwlarrSyncUsenet,
                SyncTorrent = _configService.ProwlarrSyncTorrent,
                OnlyGameCategories = _configService.ProwlarrOnlyGameCategories,
                RemoveStaleIndexers = _configService.ProwlarrRemoveStaleIndexers
            };
        }

        public ProwlarrSettingsModel SaveSettings(ProwlarrSettingsModel model)
        {
            if (model == null)
            {
                return GetSettings();
            }

            _configService.ProwlarrUrl = NormalizeBaseUrl(model.Url, throwOnInvalid: false);
            _configService.ProwlarrApiKey = (model.ApiKey ?? string.Empty).Trim();
            _configService.ProwlarrSyncUsenet = model.SyncUsenet;
            _configService.ProwlarrSyncTorrent = model.SyncTorrent;
            _configService.ProwlarrOnlyGameCategories = model.OnlyGameCategories;
            _configService.ProwlarrRemoveStaleIndexers = model.RemoveStaleIndexers;

            return GetSettings();
        }

        public ProwlarrTestResultModel TestConnection(string url, string apiKey)
        {
            var resolvedUrl = ResolveUrl(url);
            var resolvedKey = ResolveApiKey(apiKey);

            if (string.IsNullOrWhiteSpace(resolvedUrl))
            {
                return new ProwlarrTestResultModel
                {
                    Success = false,
                    Message = "Prowlarr URL is required."
                };
            }

            if (string.IsNullOrWhiteSpace(resolvedKey))
            {
                return new ProwlarrTestResultModel
                {
                    Success = false,
                    Message = "Prowlarr API Key is required."
                };
            }

            try
            {
                var statusRequest = BuildProwlarrRequest(resolvedUrl, "/api/v1/system/status", resolvedKey);
                var statusResponse = _httpClient.Get(statusRequest);
                if (statusResponse.HasHttpError)
                {
                    return new ProwlarrTestResultModel
                    {
                        Success = false,
                        Message = $"Prowlarr returned HTTP {(int)statusResponse.StatusCode}."
                    };
                }

                var appName = "Prowlarr";
                var version = string.Empty;

                using (var doc = JsonDocument.Parse(statusResponse.Content))
                {
                    if (doc.RootElement.TryGetProperty("appName", out var appNameProp) &&
                        appNameProp.ValueKind == JsonValueKind.String)
                    {
                        appName = appNameProp.GetString() ?? "Prowlarr";
                    }

                    if (doc.RootElement.TryGetProperty("version", out var versionProp) &&
                        versionProp.ValueKind == JsonValueKind.String)
                    {
                        version = versionProp.GetString() ?? string.Empty;
                    }
                }

                var indexerCount = 0;
                var indexersRequest = BuildProwlarrRequest(resolvedUrl, "/api/v1/indexer", resolvedKey);
                var indexersResponse = _httpClient.Get(indexersRequest);
                if (!indexersResponse.HasHttpError && !string.IsNullOrWhiteSpace(indexersResponse.Content))
                {
                    using var idxDoc = JsonDocument.Parse(indexersResponse.Content);
                    if (idxDoc.RootElement.ValueKind == JsonValueKind.Array)
                    {
                        indexerCount = idxDoc.RootElement.GetArrayLength();
                    }
                }

                return new ProwlarrTestResultModel
                {
                    Success = true,
                    Message = $"Connected to {appName} {version} ({indexerCount} indexer(s)).".Trim(),
                    AppName = appName,
                    Version = version,
                    IndexerCount = indexerCount
                };
            }
            catch (Exception ex)
            {
                _logger.Warn(ex, "Failed to test Prowlarr connection at {0}", resolvedUrl);
                return new ProwlarrTestResultModel
                {
                    Success = false,
                    Message = $"Connection failed: {ex.Message}"
                };
            }
        }

        public List<ProwlarrRemoteIndexerModel> GetRemoteIndexers(string url, string apiKey)
        {
            var resolvedUrl = ResolveUrl(url);
            var resolvedKey = ResolveApiKey(apiKey);

            if (string.IsNullOrWhiteSpace(resolvedUrl) || string.IsNullOrWhiteSpace(resolvedKey))
            {
                return new List<ProwlarrRemoteIndexerModel>();
            }

            var request = BuildProwlarrRequest(resolvedUrl, "/api/v1/indexer", resolvedKey);
            var response = _httpClient.Get(request);

            if (response.HasHttpError || string.IsNullOrWhiteSpace(response.Content))
            {
                throw new InvalidOperationException($"Failed to fetch Prowlarr indexers (HTTP {(int)response.StatusCode}).");
            }

            var existingIndexers = _indexerRepository.All().ToList();
            var result = new List<ProwlarrRemoteIndexerModel>();

            using var doc = JsonDocument.Parse(response.Content);
            if (doc.RootElement.ValueKind != JsonValueKind.Array)
            {
                return result;
            }

            foreach (var element in doc.RootElement.EnumerateArray())
            {
                var id = GetIntProperty(element, "id");
                var name = GetStringProperty(element, "name");
                var protocol = GetStringProperty(element, "protocol").ToLowerInvariant();
                if (id <= 0 || string.IsNullOrWhiteSpace(name) || (protocol != "usenet" && protocol != "torrent"))
                {
                    continue;
                }

                var consoleCategories = ExtractConsoleCategories(element);
                var targetBaseUrl = $"{resolvedUrl}/{id}";
                var matchedExisting = FindExistingSyncedIndexer(existingIndexers, targetBaseUrl, protocol);

                result.Add(new ProwlarrRemoteIndexerModel
                {
                    Id = id,
                    Name = name,
                    Protocol = protocol,
                    Enable = GetBoolProperty(element, "enable", defaultValue: true),
                    SupportsRss = GetBoolProperty(element, "supportsRss", defaultValue: true),
                    SupportsSearch = GetBoolProperty(element, "supportsSearch", defaultValue: true),
                    Priority = GetIntProperty(element, "priority", defaultValue: 25),
                    HasConsoleCategories = consoleCategories.Count > 0,
                    ConsoleCategories = consoleCategories,
                    AlreadySynced = matchedExisting != null,
                    SyncedIndexerId = matchedExisting?.Id
                });
            }

            return result;
        }

        public ProwlarrSyncResultModel SyncIndexers(ProwlarrSyncRequestModel request)
        {
            if (request == null)
            {
                return new ProwlarrSyncResultModel
                {
                    Success = false,
                    Message = "Sync request cannot be empty."
                };
            }

            var resolvedUrl = ResolveUrl(request.Url);
            var resolvedKey = ResolveApiKey(request.ApiKey);

            if (string.IsNullOrWhiteSpace(resolvedUrl) || string.IsNullOrWhiteSpace(resolvedKey))
            {
                return new ProwlarrSyncResultModel
                {
                    Success = false,
                    Message = "Prowlarr URL and API Key are required."
                };
            }

            SaveSettings(new ProwlarrSettingsModel
            {
                Url = resolvedUrl,
                ApiKey = resolvedKey,
                SyncUsenet = request.SyncUsenet,
                SyncTorrent = request.SyncTorrent,
                OnlyGameCategories = request.OnlyGameCategories,
                RemoveStaleIndexers = request.RemoveStaleIndexers
            });

            List<ProwlarrRemoteIndexerModel> remoteIndexers;
            try
            {
                remoteIndexers = GetRemoteIndexers(resolvedUrl, resolvedKey);
            }
            catch (Exception ex)
            {
                _logger.Warn(ex, "Prowlarr sync failed while fetching remote indexers from {0}", resolvedUrl);
                return new ProwlarrSyncResultModel
                {
                    Success = false,
                    Message = ex.Message
                };
            }

            var selectedIds = request.SelectedIndexerIds != null && request.SelectedIndexerIds.Count > 0
                ? new HashSet<int>(request.SelectedIndexerIds)
                : null;

            var existingIndexers = _indexerRepository.All().ToList();
            var remoteUrls = remoteIndexers
                .Select(r => $"{resolvedUrl}/{r.Id}")
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            var addedCount = 0;
            var updatedCount = 0;
            var skippedCount = 0;
            var removedCount = 0;
            var warnings = new List<string>();

            foreach (var remote in remoteIndexers)
            {
                if (selectedIds != null && !selectedIds.Contains(remote.Id))
                {
                    skippedCount++;
                    continue;
                }

                if (selectedIds == null && !remote.Enable)
                {
                    skippedCount++;
                    continue;
                }

                if ((remote.Protocol == "usenet" && !request.SyncUsenet) ||
                    (remote.Protocol == "torrent" && !request.SyncTorrent))
                {
                    skippedCount++;
                    continue;
                }

                if (request.OnlyGameCategories && !remote.HasConsoleCategories)
                {
                    skippedCount++;
                    continue;
                }

                var targetBaseUrl = $"{resolvedUrl}/{remote.Id}";

                var categories = remote.HasConsoleCategories
                    ? remote.ConsoleCategories.ToArray()
                    : DefaultConsoleCategories;

                var existing = FindExistingSyncedIndexer(existingIndexers, targetBaseUrl, remote.Protocol);
                var priority = remote.Priority > 0 ? Math.Clamp(remote.Priority, 1, 50) : 25;
                var displayName = $"{remote.Name} (Prowlarr)";

                if (remote.Protocol == "usenet")
                {
                    var settings = existing?.Settings as NewznabSettings ?? new NewznabSettings
                    {
                        FilterNonGameCategories = true
                    };
                    settings.BaseUrl = targetBaseUrl;
                    settings.ApiPath = "/api";
                    settings.ApiKey = resolvedKey;
                    settings.Categories = categories;

                    if (existing != null)
                    {
                        existing.Name = displayName;
                        existing.Enable = true;
                        existing.EnableRss = remote.SupportsRss;
                        existing.EnableAutomaticSearch = remote.SupportsSearch;
                        existing.EnableInteractiveSearch = remote.SupportsSearch;
                        existing.SupportsRss = remote.SupportsRss;
                        existing.SupportsSearch = remote.SupportsSearch;
                        existing.Priority = priority;
                        existing.Settings = settings;
                        _indexerRepository.Update(existing);
                        updatedCount++;
                    }
                    else
                    {
                        var definition = new IndexerDefinition
                        {
                            Name = displayName,
                            Implementation = "Newznab",
                            ConfigContract = nameof(NewznabSettings),
                            Protocol = DownloadProtocol.Usenet,
                            Enable = true,
                            EnableRss = remote.SupportsRss,
                            EnableAutomaticSearch = remote.SupportsSearch,
                            EnableInteractiveSearch = remote.SupportsSearch,
                            SupportsRss = remote.SupportsRss,
                            SupportsSearch = remote.SupportsSearch,
                            Priority = priority,
                            Settings = settings
                        };
                        _indexerRepository.Insert(definition);
                        addedCount++;
                    }
                }
                else
                {
                    var settings = existing?.Settings as TorznabSettings ?? new TorznabSettings
                    {
                        FilterNonGameCategories = true,
                        MinimumSeeders = IndexerDefaults.MINIMUM_SEEDERS
                    };
                    settings.BaseUrl = targetBaseUrl;
                    settings.ApiPath = "/api";
                    settings.ApiKey = resolvedKey;
                    settings.Categories = categories;

                    if (existing != null)
                    {
                        existing.Name = displayName;
                        existing.Enable = true;
                        existing.EnableRss = remote.SupportsRss;
                        existing.EnableAutomaticSearch = remote.SupportsSearch;
                        existing.EnableInteractiveSearch = remote.SupportsSearch;
                        existing.SupportsRss = remote.SupportsRss;
                        existing.SupportsSearch = remote.SupportsSearch;
                        existing.Priority = priority;
                        existing.Settings = settings;
                        _indexerRepository.Update(existing);
                        updatedCount++;
                    }
                    else
                    {
                        var definition = new IndexerDefinition
                        {
                            Name = displayName,
                            Implementation = "Torznab",
                            ConfigContract = nameof(TorznabSettings),
                            Protocol = DownloadProtocol.Torrent,
                            Enable = true,
                            EnableRss = remote.SupportsRss,
                            EnableAutomaticSearch = remote.SupportsSearch,
                            EnableInteractiveSearch = remote.SupportsSearch,
                            SupportsRss = remote.SupportsRss,
                            SupportsSearch = remote.SupportsSearch,
                            Priority = priority,
                            Settings = settings
                        };
                        _indexerRepository.Insert(definition);
                        addedCount++;
                    }
                }
            }

            if (request.RemoveStaleIndexers)
            {
                var prefix = $"{resolvedUrl}/";
                foreach (var existing in existingIndexers)
                {
                    var baseUrl = GetIndexerBaseUrl(existing);
                    if (!string.IsNullOrWhiteSpace(baseUrl) &&
                        baseUrl.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) &&
                        !remoteUrls.Contains(baseUrl))
                    {
                        _indexerRepository.Delete(existing.Id);
                        removedCount++;
                    }
                }
            }

            return new ProwlarrSyncResultModel
            {
                Success = true,
                Message = $"Prowlarr sync complete: {addedCount} added, {updatedCount} updated, {removedCount} removed, {skippedCount} skipped.",
                AddedCount = addedCount,
                UpdatedCount = updatedCount,
                RemovedCount = removedCount,
                SkippedCount = skippedCount,
                Warnings = warnings
            };
        }

        private string ResolveUrl(string url)
        {
            var candidate = string.IsNullOrWhiteSpace(url) ? _configService.ProwlarrUrl : url;
            return NormalizeBaseUrl(candidate, throwOnInvalid: false);
        }

        private string ResolveApiKey(string apiKey)
        {
            var candidate = string.IsNullOrWhiteSpace(apiKey) ? _configService.ProwlarrApiKey : apiKey;
            return (candidate ?? string.Empty).Trim();
        }

        private static string NormalizeBaseUrl(string url, bool throwOnInvalid = true)
        {
            var trimmed = (url ?? string.Empty).Trim().TrimEnd('/');
            if (string.IsNullOrWhiteSpace(trimmed))
            {
                return string.Empty;
            }

            if (!trimmed.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                !trimmed.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                if (throwOnInvalid)
                {
                    throw new ArgumentException("Prowlarr URL must start with http:// or https://", nameof(url));
                }

                return string.Empty;
            }

            return trimmed;
        }

        private static HttpRequest BuildProwlarrRequest(string baseUrl, string path, string apiKey)
        {
            var request = new HttpRequest($"{baseUrl}{path}", HttpAccept.Json);
            request.Headers.Add("X-Api-Key", apiKey);
            return request;
        }

        private static IndexerDefinition FindExistingSyncedIndexer(
            IEnumerable<IndexerDefinition> existingIndexers,
            string targetBaseUrl,
            string protocol)
        {
            var expectedImplementation = protocol == "usenet" ? "Newznab" : "Torznab";

            return existingIndexers.FirstOrDefault(existing =>
                string.Equals(existing.Implementation, expectedImplementation, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(GetIndexerBaseUrl(existing), targetBaseUrl, StringComparison.OrdinalIgnoreCase));
        }

        private static string GetIndexerBaseUrl(IndexerDefinition definition)
        {
            if (definition?.Settings is NewznabSettings newznabSettings)
            {
                return (newznabSettings.BaseUrl ?? string.Empty).Trim().TrimEnd('/');
            }

            return string.Empty;
        }

        private static List<int> ExtractConsoleCategories(JsonElement indexerElement)
        {
            var categories = new HashSet<int>();

            if (!indexerElement.TryGetProperty("capabilities", out var capabilities) ||
                capabilities.ValueKind != JsonValueKind.Object)
            {
                return new List<int>();
            }

            if (!capabilities.TryGetProperty("categories", out var catArray) ||
                catArray.ValueKind != JsonValueKind.Array)
            {
                return new List<int>();
            }

            foreach (var cat in catArray.EnumerateArray())
            {
                var catId = GetIntProperty(cat, "id");
                if (catId >= 1000 && catId < 2000)
                {
                    categories.Add(catId);
                }

                if (cat.TryGetProperty("subCategories", out var subCats) &&
                    subCats.ValueKind == JsonValueKind.Array)
                {
                    foreach (var sub in subCats.EnumerateArray())
                    {
                        var subId = GetIntProperty(sub, "id");
                        if (subId >= 1000 && subId < 2000)
                        {
                            categories.Add(subId);
                        }
                    }
                }
            }

            return categories.OrderBy(c => c).ToList();
        }

        private static string GetStringProperty(JsonElement element, string propertyName)
        {
            return element.TryGetProperty(propertyName, out var prop) && prop.ValueKind == JsonValueKind.String
                ? prop.GetString() ?? string.Empty
                : string.Empty;
        }

        private static int GetIntProperty(JsonElement element, string propertyName, int defaultValue = 0)
        {
            return element.TryGetProperty(propertyName, out var prop) && prop.TryGetInt32(out var value)
                ? value
                : defaultValue;
        }

        private static bool GetBoolProperty(JsonElement element, string propertyName, bool defaultValue = false)
        {
            if (!element.TryGetProperty(propertyName, out var prop))
            {
                return defaultValue;
            }

            if (prop.ValueKind == JsonValueKind.True)
            {
                return true;
            }

            if (prop.ValueKind == JsonValueKind.False)
            {
                return false;
            }

            return defaultValue;
        }
    }
}
