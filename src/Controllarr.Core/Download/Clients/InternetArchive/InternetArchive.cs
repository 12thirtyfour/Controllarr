using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Controllarr.Common.Disk;
using Controllarr.Common.EnvironmentInfo;
using Controllarr.Common.Extensions;
using Controllarr.Common.Http;
using Controllarr.Core.Configuration;
using Controllarr.Core.Download.History;
using Controllarr.Core.Indexers;
using Controllarr.Core.Indexers.InternetArchive;
using Controllarr.Core.Localization;
using Controllarr.Core.Messaging.Commands;
using Controllarr.Core.RemotePathMappings;
using FluentValidation.Results;
using NLog;

namespace Controllarr.Core.Download.Clients.InternetArchive
{
    public partial class InternetArchive : DownloadClientBase<InternetArchiveSettings>
    {
        private sealed class InternetArchiveDownloadState
        {
            public string DownloadId { get; set; }
            public string Title { get; set; }
            public string SourceUrl { get; set; }
            public string OutputPath { get; set; }
            public long TotalSize { get; set; }
            public long DownloadedBytes { get; set; }
            public double SpeedBytesPerSec { get; set; }
            public DownloadItemStatus Status { get; set; }
            public string ErrorMessage { get; set; }
            public int? QueuePosition { get; set; }
        }

        private sealed class QueuedDownloadJob
        {
            public string DownloadId { get; init; }
            public InternetArchiveDownloadState State { get; init; }
            public Func<Task> ExecuteAsync { get; init; }
        }

        private sealed class DirectDownloadTarget
        {
            public string Url { get; init; }
            public string DisplayName { get; init; }
            public string DestinationPath { get; init; }
            public long DeclaredSize { get; init; }
        }

        private const int DefaultMaxConcurrentDownloads = 2;
        private const int MaxAllowedConcurrentDownloads = 6;
        private static readonly TimeSpan IndexerSettingsCacheTtl = TimeSpan.FromSeconds(60);

        private static readonly Logger StaticLogger = LogManager.GetCurrentClassLogger();

        private static readonly ConcurrentDictionary<string, InternetArchiveDownloadState> TrackedItems =
            new ConcurrentDictionary<string, InternetArchiveDownloadState>(StringComparer.OrdinalIgnoreCase);

        private static readonly SemaphoreSlim SyncConcurrencySemaphore = new SemaphoreSlim(MaxAllowedConcurrentDownloads, MaxAllowedConcurrentDownloads);

        private static readonly System.Net.Http.HttpClient SharedHttpClient = CreateSharedHttpClient();

        private static readonly JsonSerializerOptions ManifestJsonOptions = new JsonSerializerOptions { WriteIndented = true };

        private static readonly object PersistenceLock = new object();

        private static readonly object QueueLock = new object();

        private static readonly object EnqueueDuplicateLock = new object();

        private static readonly List<QueuedDownloadJob> PendingQueue = new List<QueuedDownloadJob>();

        private static Timer _persistDebounceTimer;

        private static string _pendingManifestPath;

        private static string _lastPersistedManifestJson;

        private static int _activeBackgroundDownloads;

        private static int _configuredMaxConcurrentDownloads = DefaultMaxConcurrentDownloads;

        private static volatile bool _initializedFromDisk;

        private readonly IHttpClient _httpClient;
        private readonly IManageCommandQueue _commandQueue;
        private readonly IAppFolderInfo _appFolderInfo;
        private readonly IIndexerFactory _indexerFactory;
        private readonly IDownloadHistoryService _downloadHistoryService;
        private readonly object _indexerSettingsCacheLock = new object();
        private InternetArchiveIndexerSettings _cachedIndexerSettings;
        private DateTime _cachedIndexerSettingsExpiresUtc = DateTime.MinValue;

        public override string Name => "InternetArchive";

        public override DownloadProtocol Protocol => DownloadProtocol.Http;

        public InternetArchive(IHttpClient httpClient,
                               IConfigService configService,
                               IDiskProvider diskProvider,
                               IRemotePathMappingService remotePathMappingService,
                               Logger logger,
                               ILocalizationService localizationService,
                               IManageCommandQueue commandQueue = null,
                               IAppFolderInfo appFolderInfo = null,
                               IIndexerFactory indexerFactory = null,
                               IDownloadHistoryService downloadHistoryService = null)
            : base(configService, diskProvider, remotePathMappingService, logger, localizationService)
        {
            _httpClient = httpClient;
            _commandQueue = commandQueue;
            _appFolderInfo = appFolderInfo;
            _indexerFactory = indexerFactory;
            _downloadHistoryService = downloadHistoryService;
        }

        private InternetArchiveIndexerSettings GetIndexerSettings()
        {
            if (_indexerFactory == null)
            {
                return null;
            }

            var now = DateTime.UtcNow;
            lock (_indexerSettingsCacheLock)
            {
                if (now < _cachedIndexerSettingsExpiresUtc)
                {
                    return _cachedIndexerSettings;
                }
            }

            try
            {
                var indexer = _indexerFactory.All()?.FirstOrDefault(i =>
                    i.Implementation == "InternetArchiveIndexer" ||
                    i.Settings is InternetArchiveIndexerSettings);

                var resolved = indexer?.Settings as InternetArchiveIndexerSettings;
                lock (_indexerSettingsCacheLock)
                {
                    _cachedIndexerSettings = resolved;
                    _cachedIndexerSettingsExpiresUtc = DateTime.UtcNow.Add(IndexerSettingsCacheTtl);
                }

                return resolved;
            }
            catch (Exception ex)
            {
                _logger.Trace(ex, "Unable to resolve Internet Archive indexer settings");
                return null;
            }
        }

        public string GetS3AccessKey()
        {
            if (!string.IsNullOrWhiteSpace(Settings?.S3AccessKey))
            {
                return Settings.S3AccessKey.Trim();
            }

            return GetIndexerSettings()?.S3AccessKey?.Trim();
        }

        public string GetS3SecretKey()
        {
            if (!string.IsNullOrWhiteSpace(Settings?.S3SecretKey))
            {
                return Settings.S3SecretKey.Trim();
            }

            return GetIndexerSettings()?.S3SecretKey?.Trim();
        }

        public IEnumerable<string> GetPrimaryArchiveUrls()
        {
            if (Settings?.PrimaryArchiveUrls != null && Settings.PrimaryArchiveUrls.Any())
            {
                return Settings.PrimaryArchiveUrls;
            }

            return GetIndexerSettings()?.PrimaryArchiveUrls ?? Array.Empty<string>();
        }

        public string GetBaseUrl()
        {
            if (!string.IsNullOrWhiteSpace(Settings?.UrlBase))
            {
                return Settings.UrlBase.TrimEnd('/');
            }

            var indexerUrl = GetIndexerSettings()?.BaseUrl;
            if (!string.IsNullOrWhiteSpace(indexerUrl))
            {
                return indexerUrl.TrimEnd('/');
            }

            return "https://archive.org";
        }

        public bool ShouldAllowAnonymousFallback()
        {
            var indexerSettings = GetIndexerSettings();
            if (indexerSettings?.RequireCredentials == true)
            {
                return false;
            }

            return Settings?.AllowAnonymousFallback ?? true;
        }

        public string GetWorkingFolder()
        {
            if (!string.IsNullOrWhiteSpace(Settings?.DownloadPath))
            {
                return Settings.DownloadPath;
            }

            if (!string.IsNullOrWhiteSpace(_appFolderInfo?.AppDataFolder))
            {
                return Path.Combine(_appFolderInfo.AppDataFolder, "downloads");
            }

            return Path.Combine(Path.GetTempPath(), "Controllarr", "downloads");
        }

        private int GetMaxConcurrentDownloads()
        {
            var configured = Settings?.MaxConcurrentDownloads > 0
                ? Math.Clamp(Settings.MaxConcurrentDownloads, 1, MaxAllowedConcurrentDownloads)
                : DefaultMaxConcurrentDownloads;

            Volatile.Write(ref _configuredMaxConcurrentDownloads, configured);
            return configured;
        }

        public bool IsPreferredArchiveUrl(string downloadUrl)
        {
            if (string.IsNullOrWhiteSpace(downloadUrl))
            {
                return false;
            }

            var preferredList = GetPrimaryArchiveUrls()
                .Where(a => !string.IsNullOrWhiteSpace(a))
                .Select(InternetArchiveIndexerSettings.ExtractIdentifier)
                .Where(a => !string.IsNullOrWhiteSpace(a))
                .ToList();

            if (preferredList.Count == 0)
            {
                return false;
            }

            return preferredList.Any(archiveId =>
                downloadUrl.Contains($"/download/{archiveId}/", StringComparison.OrdinalIgnoreCase) ||
                downloadUrl.EndsWith($"/download/{archiveId}", StringComparison.OrdinalIgnoreCase));
        }

        public override DownloadClientInfo GetStatus()
        {
            return new DownloadClientInfo
            {
                IsLocalhost = true
            };
        }

        protected override void Test(List<ValidationFailure> failures)
        {
            var folder = GetWorkingFolder();
            try
            {
                _diskProvider.EnsureFolder(folder);
            }
            catch (Exception ex)
            {
                _logger.Warn(ex, "Failed to ensure folder '{0}' exists", folder);
            }

            failures.AddIfNotNull(TestFolder(folder, "DownloadPath"));
        }

        private string ResolveDownloadUrl(string downloadUrl)
        {
            if (string.IsNullOrWhiteSpace(downloadUrl))
            {
                return downloadUrl;
            }

            if (downloadUrl.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                downloadUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                return downloadUrl;
            }

            var preferredArchive = GetPrimaryArchiveUrls()?.FirstOrDefault(a => !string.IsNullOrWhiteSpace(a))?.Trim();
            if (!string.IsNullOrWhiteSpace(preferredArchive))
            {
                preferredArchive = InternetArchiveIndexerSettings.ExtractIdentifier(preferredArchive);
            }

            var baseUrl = GetBaseUrl();

            if (!string.IsNullOrWhiteSpace(preferredArchive))
            {
                return $"{baseUrl}/download/{preferredArchive}/{downloadUrl.TrimStart('/')}";
            }

            return $"{baseUrl}/download/{downloadUrl.TrimStart('/')}";
        }
    }
}
