using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Controllarr.Common.Instrumentation.Extensions;
using Controllarr.Core.Bios;
using Controllarr.Core.Dat.Commands;
using Controllarr.Core.Lifecycle;
using Controllarr.Core.MediaFiles.LibraryImport;
using Controllarr.Core.Messaging.Commands;
using Controllarr.Core.Messaging.Events;
using Controllarr.Core.MetadataSource.Game;
using Controllarr.Core.Platforms;
using Controllarr.Core.Platforms.Commands;
using NLog;

namespace Controllarr.Core.Dat
{
    public class DatCatalogSyncResultModel
    {
        public int PlatformsSynced { get; set; }
        public int TotalEntriesSynced { get; set; }
        public List<string> SyncedPlatformNames { get; set; } = new List<string>();
    }

    public interface IDatCatalogUpdateService
    {
        DatCatalogSyncResultModel SyncLibraryDatCatalogs(List<int> platformCatalogIds = null, bool allPlatforms = false, bool isInitialLaunch = false);
    }

    public class DatCatalogUpdateService : IDatCatalogUpdateService, IExecute<UpdateDatCatalogsCommand>, IHandle<ApplicationStartedEvent>
    {
        private static int _activeDatUpdates;

        private readonly IPlatformService _seriesService;
        private readonly IGameCatalogService _gameCatalogService;
        private readonly IManageCommandQueue _commandQueueManager;
        private readonly IBiosService _biosService;
        private readonly IChdCacheService _chdCacheService;
        private readonly IFileHashCacheService _fileHashCacheService;
        private readonly IDatCacheService _datCacheService;
        private readonly Logger _logger;

        public DatCatalogUpdateService(
            IPlatformService seriesService,
            IGameCatalogService gameCatalogService,
            IManageCommandQueue commandQueueManager,
            Logger logger,
            IBiosService biosService = null,
            IChdCacheService chdCacheService = null,
            IDatCacheService datCacheService = null,
            IFileHashCacheService fileHashCacheService = null)
        {
            _seriesService = seriesService;
            _gameCatalogService = gameCatalogService;
            _commandQueueManager = commandQueueManager;
            _logger = logger;
            _biosService = biosService;
            _chdCacheService = chdCacheService ?? UnmanagedDiskScanner.DefaultChdCache;
            _fileHashCacheService = fileHashCacheService ?? FileHashCacheStore.DefaultInstance;
            _datCacheService = datCacheService;
        }

        public static bool IsUpdating => Volatile.Read(ref _activeDatUpdates) > 0;

        internal static IDisposable BeginDatUpdateScope()
        {
            Interlocked.Increment(ref _activeDatUpdates);
            return new DatUpdateScope();
        }

        private sealed class DatUpdateScope : IDisposable
        {
            private int _disposed;

            public void Dispose()
            {
                if (Interlocked.Exchange(ref _disposed, 1) == 0)
                {
                    Interlocked.Decrement(ref _activeDatUpdates);
                }
            }
        }

        public DatCatalogSyncResultModel SyncLibraryDatCatalogs(List<int> platformCatalogIds = null, bool allPlatforms = false, bool isInitialLaunch = false)
        {
            var result = new DatCatalogSyncResultModel();
            var refreshedSeriesIds = new List<int>();

            using (BeginDatUpdateScope())
            using (isInitialLaunch ? GameCatalogProxy.BeginInitialLaunchFastFailScope() : null)
            {
                PruneRetiredCrossPlatformDatsSafe();
                var allSeries = _seriesService?.GetAllSeries() ?? new List<Platform>();

                var targetSeries = platformCatalogIds != null && platformCatalogIds.Count > 0
                    ? allSeries.Where(s => platformCatalogIds.Contains(s.CatalogId)).ToList()
                    : allSeries;

                List<string> explicitPlatformSlugs = null;

                if (allPlatforms || targetSeries.Count == 0)
                {
                    var idsToSync = platformCatalogIds != null && platformCatalogIds.Count > 0
                        ? platformCatalogIds.Distinct().ToArray()
                        : GameCatalogProxy.GetBuiltInPlatforms()
                            .Select(p => p.CatalogId)
                            .Where(id => id > 0)
                            .Distinct()
                            .ToArray();

                    if (platformCatalogIds != null && platformCatalogIds.Count > 0)
                    {
                        explicitPlatformSlugs = new List<string>();
                    }

                    foreach (var catalogId in idsToSync)
                    {
                        ProgressMessaging.ProgressMessageContext.CancellationToken.ThrowIfCancellationRequested();
                        var count = _gameCatalogService?.SyncPlatformDatCatalogs(catalogId, true) ?? 0;
                        result.PlatformsSynced++;
                        result.TotalEntriesSynced += count;
                        if (_gameCatalogService != null && _gameCatalogService.TryGetPlatformEntry(catalogId, out var p))
                        {
                            result.SyncedPlatformNames.Add(p.Name);
                            if (explicitPlatformSlugs != null && !string.IsNullOrWhiteSpace(p.Slug))
                            {
                                explicitPlatformSlugs.Add(p.Slug);
                            }
                        }

                        var existingSeries = allSeries.FirstOrDefault(s => s.CatalogId == catalogId && s.Id > 0);
                        if (existingSeries != null)
                        {
                            refreshedSeriesIds.Add(existingSeries.Id);
                        }
                    }
                }
                else
                {
                    foreach (var series in targetSeries)
                    {
                        ProgressMessaging.ProgressMessageContext.CancellationToken.ThrowIfCancellationRequested();
                        var hasEncryptedCatalog = series.CatalogId == 1012 ||
                                                  series.CatalogId == 1013 ||
                                                  string.Equals(series.TitleSlug, "nds", StringComparison.OrdinalIgnoreCase) ||
                                                  string.Equals(series.TitleSlug, "3ds", StringComparison.OrdinalIgnoreCase);
                        var effectiveSeasonType = hasEncryptedCatalog
                            ? series.EncryptionPreference switch
                            {
                                Games.EncryptionPreference.Encrypted => "encrypted",
                                Games.EncryptionPreference.Both => "both",
                                _ => series.SeasonType
                            }
                            : series.SeasonType;

                        _logger?.ProgressInfo("Updating No-Intro / Redump / TOSEC / HTGDB DAT catalogs for {0}", series.Title);
                        var syncedCount = _gameCatalogService?.SyncPlatformDatCatalogs(series.CatalogId, true, effectiveSeasonType) ?? 0;
                        result.PlatformsSynced++;
                        result.TotalEntriesSynced += syncedCount;
                        result.SyncedPlatformNames.Add(series.Title);

                        if (series.Id > 0)
                        {
                            refreshedSeriesIds.Add(series.Id);
                        }
                    }

                    if (platformCatalogIds != null && platformCatalogIds.Count > 0)
                    {
                        explicitPlatformSlugs = targetSeries
                            .Select(s => s.TitleSlug)
                            .Where(s => !string.IsNullOrWhiteSpace(s))
                            .ToList();
                    }
                }

                if (_biosService != null)
                {
                    var syncedFirmwares = _biosService.SyncFirmwareUpdates(explicitPlatformSlugs);
                    if (syncedFirmwares > 0)
                    {
                        _logger?.ProgressInfo("Checked Darthsternie firmware archive ({0} firmware entries indexed).", syncedFirmwares);
                    }
                }
            }

            if (refreshedSeriesIds.Count > 0 && _commandQueueManager != null)
            {
                _chdCacheService.ClearUnverifiedChdCache();
                _fileHashCacheService?.PurgeUnverifiedChdEntries();
                _commandQueueManager.Push(new RefreshPlatformCommand(refreshedSeriesIds, false));
            }
            else
            {
                _chdCacheService.ClearUnverifiedChdCache();
                _fileHashCacheService?.PurgeUnverifiedChdEntries();
            }

            return result;
        }

        public void Execute(UpdateDatCatalogsCommand message)
        {
            var summary = SyncLibraryDatCatalogs(
                message?.PlatformCatalogIds,
                message?.AllPlatforms ?? false,
                message?.IsInitialLaunch ?? false);
            _logger?.ProgressInfo(
                "Completed scheduled DAT catalog update across {0} platform(s) ({1} verified entries synced).",
                summary.PlatformsSynced,
                summary.TotalEntriesSynced);
        }

        public void Handle(ApplicationStartedEvent message)
        {
            PruneRetiredCrossPlatformDatsSafe();
            _fileHashCacheService?.PurgeUnverifiedChdEntries();
        }

        private void PruneRetiredCrossPlatformDatsSafe()
        {
            if (_datCacheService == null)
            {
                return;
            }

            try
            {
                var pruned = _datCacheService.PruneRetiredCrossPlatformDatFiles();
                if (pruned > 0)
                {
                    _logger?.Info("Pruned {0} retired cross-platform DAT cache file(s).", pruned);
                }

                var normalized = _datCacheService.NormalizeLegacyHtgdbDatLabels();
                if (normalized > 0)
                {
                    _logger?.Info("Normalized {0} legacy SMDB/SmokeMonster DAT label(s) to HTGDB.", normalized);
                }
            }
            catch (Exception ex)
            {
                _logger?.Debug(ex, "Unable to prune retired cross-platform DAT cache files.");
            }
        }
    }
}
