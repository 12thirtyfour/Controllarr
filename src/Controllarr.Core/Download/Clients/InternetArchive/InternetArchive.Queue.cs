using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Controllarr.Common.Disk;
using Controllarr.Core.Download.History;
using Controllarr.Core.Indexers;

namespace Controllarr.Core.Download.Clients.InternetArchive
{
    public partial class InternetArchive
    {
        public static void ClearTrackedItems()
        {
            lock (QueueLock)
            {
                PendingQueue.Clear();
                _activeBackgroundDownloads = 0;
            }

            lock (PersistenceLock)
            {
                _persistDebounceTimer?.Dispose();
                _persistDebounceTimer = null;
                _pendingManifestPath = null;
                _lastPersistedManifestJson = null;
            }

            TrackedItems.Clear();
            _initializedFromDisk = false;
        }

        public static void EnqueueBackgroundDownloadForTest(string downloadId, string title, Func<Task> executeAsync)
        {
            if (string.IsNullOrWhiteSpace(downloadId) || executeAsync == null)
            {
                return;
            }

            var state = new InternetArchiveDownloadState
            {
                DownloadId = downloadId,
                Title = title ?? Path.GetFileName(downloadId),
                OutputPath = downloadId,
                TotalSize = 0,
                DownloadedBytes = 0,
                SpeedBytesPerSec = 0,
                Status = DownloadItemStatus.Queued
            };

            TrackedItems[downloadId] = state;
            EnqueueBackgroundJob(downloadId, state, executeAsync);
        }

        public static Dictionary<string, int?> ReorderQueuedDownloads(IReadOnlyList<string> downloadIds, QueueReorderAction action)
        {
            lock (QueueLock)
            {
                if (downloadIds != null && downloadIds.Count > 0 && PendingQueue.Count > 1)
                {
                    var idSet = new HashSet<string>(downloadIds, StringComparer.OrdinalIgnoreCase);

                    switch (action)
                    {
                        case QueueReorderAction.Top:
                        {
                            var selected = PendingQueue.Where(j => idSet.Contains(j.DownloadId)).ToList();
                            var others = PendingQueue.Where(j => !idSet.Contains(j.DownloadId)).ToList();
                            PendingQueue.Clear();
                            PendingQueue.AddRange(selected);
                            PendingQueue.AddRange(others);
                            break;
                        }

                        case QueueReorderAction.Bottom:
                        {
                            var selected = PendingQueue.Where(j => idSet.Contains(j.DownloadId)).ToList();
                            var others = PendingQueue.Where(j => !idSet.Contains(j.DownloadId)).ToList();
                            PendingQueue.Clear();
                            PendingQueue.AddRange(others);
                            PendingQueue.AddRange(selected);
                            break;
                        }

                        case QueueReorderAction.Up:
                        {
                            for (var i = 1; i < PendingQueue.Count; i++)
                            {
                                if (idSet.Contains(PendingQueue[i].DownloadId) &&
                                    !idSet.Contains(PendingQueue[i - 1].DownloadId))
                                {
                                    (PendingQueue[i - 1], PendingQueue[i]) = (PendingQueue[i], PendingQueue[i - 1]);
                                }
                            }

                            break;
                        }

                        case QueueReorderAction.Down:
                        {
                            for (var i = PendingQueue.Count - 2; i >= 0; i--)
                            {
                                if (idSet.Contains(PendingQueue[i].DownloadId) &&
                                    !idSet.Contains(PendingQueue[i + 1].DownloadId))
                                {
                                    (PendingQueue[i], PendingQueue[i + 1]) = (PendingQueue[i + 1], PendingQueue[i]);
                                }
                            }

                            break;
                        }
                    }
                }

                RefreshPendingQueuePositionsLocked();

                var positions = new Dictionary<string, int?>(StringComparer.OrdinalIgnoreCase);
                foreach (var kvp in TrackedItems)
                {
                    positions[kvp.Key] = kvp.Value.Status == DownloadItemStatus.Queued
                        ? kvp.Value.QueuePosition
                        : null;
                }

                return positions;
            }
        }

        private static void EnqueueBackgroundJob(string downloadId, InternetArchiveDownloadState state, Func<Task> executeAsync)
        {
            var job = new QueuedDownloadJob
            {
                DownloadId = downloadId,
                State = state,
                ExecuteAsync = executeAsync
            };

            lock (QueueLock)
            {
                var maxConcurrent = Math.Clamp(Volatile.Read(ref _configuredMaxConcurrentDownloads), 1, MaxAllowedConcurrentDownloads);
                if (_activeBackgroundDownloads < maxConcurrent)
                {
                    _activeBackgroundDownloads++;
                    state.Status = DownloadItemStatus.Downloading;
                    state.QueuePosition = null;
                    _ = Task.Run(() => RunBackgroundJobAsync(job));
                }
                else
                {
                    state.Status = DownloadItemStatus.Queued;
                    PendingQueue.Add(job);
                    RefreshPendingQueuePositionsLocked();
                }
            }
        }

        private static async Task RunBackgroundJobAsync(QueuedDownloadJob job)
        {
            try
            {
                await job.ExecuteAsync().ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                // ExecuteAsync handles persistence and error state on normal downloads
                StaticLogger.Debug(ex, "Background Internet Archive download job failed");
            }
            finally
            {
                lock (QueueLock)
                {
                    _activeBackgroundDownloads = Math.Max(0, _activeBackgroundDownloads - 1);
                    StartNextQueuedDownloadsLocked();
                }
            }
        }

        private static void StartNextQueuedDownloadsLocked()
        {
            var maxConcurrent = Math.Clamp(Volatile.Read(ref _configuredMaxConcurrentDownloads), 1, MaxAllowedConcurrentDownloads);
            while (_activeBackgroundDownloads < maxConcurrent && PendingQueue.Count > 0)
            {
                var nextJob = PendingQueue[0];
                PendingQueue.RemoveAt(0);

                if (!TrackedItems.ContainsKey(nextJob.DownloadId))
                {
                    continue;
                }

                _activeBackgroundDownloads++;
                nextJob.State.Status = DownloadItemStatus.Downloading;
                nextJob.State.QueuePosition = null;
                _ = Task.Run(() => RunBackgroundJobAsync(nextJob));
            }

            RefreshPendingQueuePositionsLocked();
        }

        private static void RefreshPendingQueuePositionsLocked()
        {
            for (var i = 0; i < PendingQueue.Count; i++)
            {
                PendingQueue[i].State.QueuePosition = i + 1;
            }
        }

        public static void TrackTransferState(
            string downloadId,
            string title,
            string outputPath,
            long totalSize,
            long downloadedBytes,
            double speedBytesPerSec,
            DownloadItemStatus status,
            string errorMessage = null)
        {
            if (string.IsNullOrWhiteSpace(downloadId))
            {
                return;
            }

            TrackedItems[downloadId] = new InternetArchiveDownloadState
            {
                DownloadId = downloadId,
                Title = title ?? Path.GetFileName(outputPath),
                OutputPath = outputPath ?? downloadId,
                TotalSize = Math.Max(0L, totalSize),
                DownloadedBytes = Math.Max(0L, downloadedBytes),
                SpeedBytesPerSec = Math.Max(0d, speedBytesPerSec),
                Status = status,
                ErrorMessage = errorMessage
            };
        }

        public static void RemoveTrackedTransfer(string downloadId)
        {
            if (!string.IsNullOrWhiteSpace(downloadId))
            {
                TrackedItems.TryRemove(downloadId, out _);
            }
        }

        public override IEnumerable<DownloadClientItem> GetItems()
        {
            EnsureInitializedFromDisk();

            var clientInfo = DownloadClientItemClientInfo.FromDownloadClient(this, false);
            var items = new List<DownloadClientItem>();

            foreach (var state in TrackedItems.Values)
            {
                var remaining = state.Status == DownloadItemStatus.Completed
                    ? 0L
                    : Math.Max(0L, state.TotalSize - state.DownloadedBytes);

                TimeSpan? remainingTime = null;
                if (state.Status == DownloadItemStatus.Downloading && state.SpeedBytesPerSec > 0 && remaining > 0)
                {
                    remainingTime = TimeSpan.FromSeconds(Math.Max(1.0, remaining / state.SpeedBytesPerSec));
                }
                else if (state.Status == DownloadItemStatus.Completed)
                {
                    remainingTime = TimeSpan.Zero;
                }

                items.Add(new DownloadClientItem
                {
                    DownloadClientInfo = clientInfo,
                    DownloadId = state.DownloadId,
                    Title = state.Title,
                    TotalSize = state.TotalSize,
                    RemainingSize = remaining,
                    RemainingTime = remainingTime,
                    OutputPath = new OsPath(state.OutputPath),
                    Status = state.Status,
                    Message = state.ErrorMessage,
                    CanMoveFiles = state.Status == DownloadItemStatus.Completed,
                    CanBeRemoved = true,
                    QueuePosition = state.Status == DownloadItemStatus.Queued ? state.QueuePosition : null,
                    CanReorder = state.Status == DownloadItemStatus.Queued
                });
            }

            return items;
        }

        public override void RemoveItem(DownloadClientItem item, bool deleteData)
        {
            InternetArchiveDownloadState removedState = null;
            if (item != null && !string.IsNullOrWhiteSpace(item.DownloadId))
            {
                lock (QueueLock)
                {
                    PendingQueue.RemoveAll(j => string.Equals(j.DownloadId, item.DownloadId, StringComparison.OrdinalIgnoreCase));
                    RefreshPendingQueuePositionsLocked();
                }

                TrackedItems.TryRemove(item.DownloadId, out removedState);
                PersistTrackedItems(immediate: true);
            }

            if (deleteData && item != null)
            {
                if (item.OutputPath.IsEmpty)
                {
                    var fallbackPath = !string.IsNullOrWhiteSpace(removedState?.OutputPath)
                        ? removedState.OutputPath
                        : (Path.IsPathRooted(item.DownloadId) ? item.DownloadId : null);

                    if (!string.IsNullOrWhiteSpace(fallbackPath))
                    {
                        DeleteItemData(new DownloadClientItem
                        {
                            DownloadId = item.DownloadId,
                            Title = item.Title ?? removedState?.Title ?? Path.GetFileName(fallbackPath),
                            OutputPath = new OsPath(fallbackPath)
                        });
                    }

                    return;
                }

                DeleteItemData(item);
            }
        }

        private string GetManifestFilePath()
        {
            if (string.IsNullOrWhiteSpace(_appFolderInfo?.AppDataFolder))
            {
                return null;
            }

            return Path.Combine(_appFolderInfo.AppDataFolder, "internet_archive_downloads.json");
        }

        private void PersistTrackedItems(bool immediate = false)
        {
            var manifestPath = GetManifestFilePath();
            if (string.IsNullOrWhiteSpace(manifestPath))
            {
                return;
            }

            if (!immediate)
            {
                lock (PersistenceLock)
                {
                    _pendingManifestPath = manifestPath;
                    if (_persistDebounceTimer == null)
                    {
                        _persistDebounceTimer = new Timer(OnPersistDebounceElapsed, null, 500, Timeout.Infinite);
                    }
                    else
                    {
                        _persistDebounceTimer.Change(500, Timeout.Infinite);
                    }
                }

                return;
            }

            lock (PersistenceLock)
            {
                _persistDebounceTimer?.Change(Timeout.Infinite, Timeout.Infinite);
                _pendingManifestPath = null;
                WriteManifestLocked(manifestPath);
            }
        }

        private static void OnPersistDebounceElapsed(object state)
        {
            lock (PersistenceLock)
            {
                var manifestPath = _pendingManifestPath;
                _pendingManifestPath = null;
                if (!string.IsNullOrWhiteSpace(manifestPath))
                {
                    WriteManifestLocked(manifestPath);
                }
            }
        }

        private static void WriteManifestLocked(string manifestPath)
        {
            try
            {
                var snapshot = TrackedItems.Values.ToList();
                var json = JsonSerializer.Serialize(snapshot, ManifestJsonOptions);
                if (string.Equals(json, _lastPersistedManifestJson, StringComparison.Ordinal))
                {
                    return;
                }

                var dir = Path.GetDirectoryName(manifestPath);
                if (!string.IsNullOrWhiteSpace(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                File.WriteAllText(manifestPath, json);
                _lastPersistedManifestJson = json;
            }
            catch (Exception ex)
            {
                StaticLogger.Debug(ex, "Unable to persist Internet Archive download state to '{0}'", manifestPath);
            }
        }

        private void EnsureInitializedFromDisk()
        {
            if (_initializedFromDisk)
            {
                return;
            }

            lock (PersistenceLock)
            {
                if (_initializedFromDisk)
                {
                    return;
                }

                _initializedFromDisk = true;
                var changed = false;
                var manifestPath = GetManifestFilePath();

                if (!string.IsNullOrWhiteSpace(manifestPath) && File.Exists(manifestPath))
                {
                    try
                    {
                        var json = File.ReadAllText(manifestPath);
                        var persisted = JsonSerializer.Deserialize<List<InternetArchiveDownloadState>>(json);
                        if (persisted != null)
                        {
                            foreach (var entry in persisted)
                            {
                                if (entry == null || string.IsNullOrWhiteSpace(entry.DownloadId) || TrackedItems.ContainsKey(entry.DownloadId))
                                {
                                    continue;
                                }

                                if (entry.Status is DownloadItemStatus.Downloading or DownloadItemStatus.Queued)
                                {
                                    var partPath = (entry.OutputPath ?? string.Empty) + ".ia.part";
                                    if (!string.IsNullOrWhiteSpace(entry.OutputPath) && _diskProvider.FileExists(partPath))
                                    {
                                        _diskProvider.DeleteFile(partPath);
                                    }

                                    entry.Status = DownloadItemStatus.Failed;
                                    entry.ErrorMessage = "Download interrupted by application restart";
                                    TrackedItems[entry.DownloadId] = entry;
                                    changed = true;
                                }
                                else if (!string.IsNullOrWhiteSpace(entry.OutputPath) &&
                                         (_diskProvider.FileExists(entry.OutputPath) || _diskProvider.FolderExists(entry.OutputPath) || HasAnyExtractedFolder(entry.OutputPath)))
                                {
                                    if (_downloadHistoryService != null)
                                    {
                                        var latest = _downloadHistoryService.GetLatestDownloadHistoryItem(entry.DownloadId);
                                        if (latest != null && IsOwnedByInternetArchive(latest) && ShouldAutoDeleteByHistory(latest))
                                        {
                                            _logger.Info("Cleaning up leftover Internet Archive download data for '{0}' at '{1}'", entry.Title ?? entry.DownloadId, entry.OutputPath);
                                            DeleteItemData(new DownloadClientItem
                                            {
                                                DownloadId = entry.DownloadId,
                                                Title = entry.Title ?? Path.GetFileName(entry.OutputPath),
                                                OutputPath = new OsPath(entry.OutputPath)
                                            });
                                            changed = true;
                                            continue;
                                        }
                                    }

                                    TrackedItems[entry.DownloadId] = entry;
                                    changed = true;
                                }
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        _logger.Debug(ex, "Unable to read persisted Internet Archive download state from '{0}'", manifestPath);
                    }
                }

                if (ReconcileWorkingFolderWithHistory())
                {
                    changed = true;
                }

                if (changed)
                {
                    PersistTrackedItems(immediate: true);
                }
            }
        }

        private bool ReconcileWorkingFolderWithHistory()
        {
            var changed = false;
            var workingFolder = GetWorkingFolder();
            if (string.IsNullOrWhiteSpace(workingFolder) || !_diskProvider.FolderExists(workingFolder))
            {
                return false;
            }

            try
            {
                var files = _diskProvider.GetFiles(workingFolder, false) ?? Array.Empty<string>();
                foreach (var filePath in files)
                {
                    if (string.IsNullOrWhiteSpace(filePath))
                    {
                        continue;
                    }

                    if (filePath.EndsWith(".ia.part", StringComparison.OrdinalIgnoreCase))
                    {
                        var targetPath = filePath[..^8];
                        if (!TryGetTrackedByOutputPath(targetPath, out var activeState) ||
                            activeState.Status is not (DownloadItemStatus.Downloading or DownloadItemStatus.Queued))
                        {
                            _logger.Info("Deleting stale Internet Archive partial download '{0}'", filePath);
                            _diskProvider.DeleteFile(filePath);
                            changed = true;
                        }

                        continue;
                    }

                    if (TryGetTrackedByOutputPath(filePath, out _) || _downloadHistoryService == null)
                    {
                        continue;
                    }

                    var latest = _downloadHistoryService.GetLatestDownloadHistoryItem(filePath);
                    if (latest == null || !IsOwnedByInternetArchive(latest))
                    {
                        continue;
                    }

                    if (ShouldAutoDeleteByHistory(latest))
                    {
                        _logger.Info("Cleaning up orphaned Internet Archive download '{0}' (status: {1})", filePath, latest.EventType);
                        DeleteItemData(new DownloadClientItem
                        {
                            DownloadId = filePath,
                            Title = latest.SourceTitle ?? Path.GetFileName(filePath),
                            OutputPath = new OsPath(filePath)
                        });
                        changed = true;
                    }
                    else if (latest.EventType == DownloadHistoryEventType.DownloadGrabbed)
                    {
                        var size = Math.Max(0L, _diskProvider.GetFileSize(filePath));
                        TrackedItems[filePath] = new InternetArchiveDownloadState
                        {
                            DownloadId = filePath,
                            Title = latest.SourceTitle ?? Path.GetFileName(filePath),
                            OutputPath = filePath,
                            TotalSize = size,
                            DownloadedBytes = size,
                            SpeedBytesPerSec = 0,
                            Status = DownloadItemStatus.Completed
                        };
                        changed = true;
                    }
                }

                if (_downloadHistoryService != null)
                {
                    var dirs = _diskProvider.GetDirectories(workingFolder) ?? Array.Empty<string>();
                    string[] candidateExtensions = { ".7z", ".zip", ".rar", ".chd", ".iso" };
                    foreach (var dirPath in dirs)
                    {
                        if (string.IsNullOrWhiteSpace(dirPath) || !_diskProvider.FolderExists(dirPath))
                        {
                            continue;
                        }

                        var dirName = Path.GetFileName(dirPath);
                        if (string.IsNullOrWhiteSpace(dirName))
                        {
                            continue;
                        }

                        string baseName = null;
                        if (dirName.EndsWith("_extracted", StringComparison.OrdinalIgnoreCase))
                        {
                            baseName = dirName[..^"_extracted".Length];
                        }
                        else
                        {
                            var extractIdx = dirName.IndexOf("_extract_", StringComparison.OrdinalIgnoreCase);
                            if (extractIdx > 0)
                            {
                                baseName = dirName[..extractIdx];
                            }
                        }

                        if (string.IsNullOrWhiteSpace(baseName))
                        {
                            continue;
                        }

                        var isTrackedOrCleaned = false;
                        foreach (var ext in candidateExtensions)
                        {
                            var candidatePath = Path.Combine(workingFolder, baseName + ext);
                            if (TryGetTrackedByOutputPath(candidatePath, out _))
                            {
                                isTrackedOrCleaned = true;
                                break;
                            }

                            var latest = _downloadHistoryService.GetLatestDownloadHistoryItem(candidatePath);
                            if (latest != null && IsOwnedByInternetArchive(latest) && ShouldAutoDeleteByHistory(latest))
                            {
                                _logger.Info("Deleting orphaned Internet Archive extracted folder '{0}'", dirPath);
                                _diskProvider.DeleteFolder(dirPath, true);
                                changed = true;
                                isTrackedOrCleaned = true;
                                break;
                            }
                        }

                        if (isTrackedOrCleaned)
                        {
                            continue;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.Debug(ex, "Error while reconciling Internet Archive working folder '{0}'", workingFolder);
            }

            return changed;
        }

        private static bool TryGetTrackedByOutputPath(string path, out InternetArchiveDownloadState state)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                state = null;
                return false;
            }

            if (TrackedItems.TryGetValue(path, out state))
            {
                return true;
            }

            state = TrackedItems.Values.FirstOrDefault(s =>
                s != null &&
                !string.IsNullOrWhiteSpace(s.OutputPath) &&
                string.Equals(s.OutputPath, path, StringComparison.OrdinalIgnoreCase));

            return state != null;
        }

        private bool ShouldAutoDeleteByHistory(DownloadHistory history)
        {
            if (history == null)
            {
                return false;
            }

            var definition = Definition as DownloadClientDefinition;
            if (history.EventType == DownloadHistoryEventType.DownloadImported)
            {
                return definition is { RemoveCompletedDownloads: true };
            }

            if (history.EventType == DownloadHistoryEventType.DownloadFailed)
            {
                return definition is { RemoveFailedDownloads: true };
            }

            return false;
        }

        private static bool IsOwnedByInternetArchive(DownloadHistory history)
        {
            if (history == null)
            {
                return false;
            }

            if (history.Data != null &&
                history.Data.TryGetValue("DownloadClient", out var downloadClient) &&
                !string.IsNullOrWhiteSpace(downloadClient))
            {
                return string.Equals(downloadClient, "InternetArchive", StringComparison.OrdinalIgnoreCase) ||
                       string.Equals(downloadClient, "Internet Archive", StringComparison.OrdinalIgnoreCase);
            }

            return history.Protocol == DownloadProtocol.Http;
        }

        private bool HasAnyExtractedFolder(string outputPath)
        {
            var parentDir = Path.GetDirectoryName(outputPath);
            var baseName = Path.GetFileNameWithoutExtension(outputPath);
            if (string.IsNullOrWhiteSpace(parentDir) || string.IsNullOrWhiteSpace(baseName))
            {
                return false;
            }

            if (_diskProvider.FolderExists(Path.Combine(parentDir, baseName + "_extracted")))
            {
                return true;
            }

            if (!_diskProvider.FolderExists(parentDir))
            {
                return false;
            }

            var extractPrefix = baseName + "_extract_";
            var siblingDirs = _diskProvider.GetDirectories(parentDir) ?? Array.Empty<string>();
            return siblingDirs.Any(d =>
            {
                var name = Path.GetFileName(d);
                return !string.IsNullOrWhiteSpace(name) &&
                       name.StartsWith(extractPrefix, StringComparison.OrdinalIgnoreCase) &&
                       _diskProvider.FolderExists(d);
            });
        }
    }
}
