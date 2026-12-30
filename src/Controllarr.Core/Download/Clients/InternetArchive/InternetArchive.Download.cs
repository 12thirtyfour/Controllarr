using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Controllarr.Common.Http;
using Controllarr.Core.Exceptions;
using Controllarr.Core.Indexers;
using Controllarr.Core.Messaging.Commands;
using Controllarr.Core.Parser.Model;

namespace Controllarr.Core.Download.Clients.InternetArchive
{
    public partial class InternetArchive
    {
        private static readonly System.Text.RegularExpressions.Regex ValidDownloadExtensionRegex =
            new System.Text.RegularExpressions.Regex(@"^\.(?:p8\.png|(?!(?:php|html?|aspx?)$)(?=.*[A-Za-z])[A-Za-z0-9]{2,5})$", System.Text.RegularExpressions.RegexOptions.Compiled | System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        public override async Task<string> Download(RemoteGame remoteGame, IIndexer indexer)
        {
            var url = ResolveDownloadUrl(remoteGame?.Release?.DownloadUrl);
            if (Mega.Mega.IsMegaUrl(url))
            {
                throw new DownloadClientException("URL is a Mega.nz link; delegating to Mega.nz download client");
            }

            var rawTitle = remoteGame?.Release?.Title ?? "rom_download";
            string urlExt = null;
            if (!string.IsNullOrWhiteSpace(url))
            {
                if (Uri.TryCreate(url, UriKind.Absolute, out var parsedUrl))
                {
                    urlExt = Path.GetExtension(Uri.UnescapeDataString(parsedUrl.AbsolutePath));
                }
                else
                {
                    urlExt = Path.GetExtension(url.Split('?')[0]);
                }
            }

            var extension = !string.IsNullOrWhiteSpace(urlExt) && ValidDownloadExtensionRegex.IsMatch(urlExt)
                ? urlExt
                : null;

            var rawTitleExt = rawTitle.EndsWith(".p8.png", StringComparison.OrdinalIgnoreCase)
                ? ".p8.png"
                : Path.GetExtension(rawTitle);
            var hasValidTitleExtension = !string.IsNullOrWhiteSpace(rawTitleExt) && ValidDownloadExtensionRegex.IsMatch(rawTitleExt);
            if (string.IsNullOrWhiteSpace(extension) && hasValidTitleExtension)
            {
                extension = rawTitleExt;
            }

            if (string.IsNullOrWhiteSpace(extension) && !string.IsNullOrWhiteSpace(remoteGame?.Release?.Container))
            {
                var containerExt = "." + remoteGame.Release.Container.TrimStart('.').ToLowerInvariant();
                if (ValidDownloadExtensionRegex.IsMatch(containerExt))
                {
                    extension = containerExt;
                }
            }

            if (string.IsNullOrWhiteSpace(extension))
            {
                extension = url != null &&
                            (url.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) ||
                             url.Contains("/compress/", StringComparison.OrdinalIgnoreCase))
                    ? ".zip"
                    : ".chd";
            }

            var baseRawTitle = hasValidTitleExtension
                ? rawTitle.Substring(0, rawTitle.Length - rawTitleExt.Length)
                : rawTitle;
            var cleanTitle = Parser.Parser.CleanSeriesTitle(baseRawTitle);
            if (string.IsNullOrWhiteSpace(cleanTitle))
            {
                cleanTitle = "rom_" + Guid.NewGuid().ToString("N")[..8];
            }

            var workingFolder = GetWorkingFolder();
            _diskProvider.EnsureFolder(workingFolder);

            var filename = cleanTitle + extension;
            var downloadPath = Path.Combine(workingFolder, filename);
            var normalizedWorkingFolder = Path.GetFullPath(workingFolder).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            var fullDestinationPath = Path.GetFullPath(downloadPath);

            if (!fullDestinationPath.StartsWith(normalizedWorkingFolder, StringComparison.OrdinalIgnoreCase))
            {
                throw new System.Security.SecurityException("Zip Slip / Path Traversal detected in download destination.");
            }

            var initialSize = Math.Max(0L, remoteGame?.Release?.Size ?? 0L);
            InternetArchiveDownloadState state;

            lock (EnqueueDuplicateLock)
            {
                var existingActiveDuplicate = TrackedItems.Values.FirstOrDefault(s =>
                    s != null &&
                    s.Status is DownloadItemStatus.Downloading or DownloadItemStatus.Queued or DownloadItemStatus.Completed &&
                    ((!string.IsNullOrWhiteSpace(url) &&
                      !string.IsNullOrWhiteSpace(s.SourceUrl) &&
                      string.Equals(s.SourceUrl, url, StringComparison.OrdinalIgnoreCase)) ||
                     (!string.IsNullOrWhiteSpace(rawTitle) &&
                      !string.IsNullOrWhiteSpace(s.Title) &&
                      string.Equals(s.Title, rawTitle, StringComparison.OrdinalIgnoreCase)) ||
                     string.Equals(s.DownloadId, downloadPath, StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(s.OutputPath, downloadPath, StringComparison.OrdinalIgnoreCase)));

                if (existingActiveDuplicate != null)
                {
                    _logger.Info("Skipping duplicate Internet Archive download for '{0}'; already tracked ({1}) in queue as '{2}'.", rawTitle, existingActiveDuplicate.Status, existingActiveDuplicate.DownloadId);
                    throw new DownloadClientRejectedReleaseException(remoteGame?.Release, $"Release '{rawTitle}' is already tracked ({existingActiveDuplicate.Status}) in Internet Archive queue.");
                }

                var downloadId = $"ia_{Guid.NewGuid():N}";
                state = new InternetArchiveDownloadState
                {
                    DownloadId = downloadId,
                    Title = rawTitle,
                    SourceUrl = url,
                    OutputPath = downloadPath,
                    TotalSize = initialSize,
                    DownloadedBytes = 0,
                    SpeedBytesPerSec = 0,
                    Status = DownloadItemStatus.Queued
                };

                TrackedItems[downloadId] = state;
            }

            var isBackgroundRun = remoteGame?.Series != null &&
                                  _httpClient.GetType().FullName?.Contains("Castle.Proxies", StringComparison.Ordinal) != true;

            if (isBackgroundRun)
            {
                _diskProvider.EnsureFolder(workingFolder);
                GetMaxConcurrentDownloads();
                EnqueueBackgroundJob(state.DownloadId, state, () => StreamDownloadToDiskAsync(url, filename, downloadPath, state));
                PersistTrackedItems();
                return state.DownloadId;
            }

            PersistTrackedItems();
            return await ExecuteDownloadInternalAsync(remoteGame, indexer, url, filename, downloadPath, state).ConfigureAwait(false);
        }

        private async Task StreamDownloadToDiskAsync(
            string url,
            string filename,
            string downloadPath,
            InternetArchiveDownloadState state)
        {
            var downloadId = state.DownloadId ?? downloadPath;
            var activePartPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (!TrackedItems.ContainsKey(downloadId))
            {
                return;
            }

            try
            {
                state.Status = DownloadItemStatus.Downloading;
                state.QueuePosition = null;
                var stopwatch = Stopwatch.StartNew();

                var s3AccessKey = GetS3AccessKey();
                var s3SecretKey = GetS3SecretKey();
                string authHeader = null;
                if (!string.IsNullOrWhiteSpace(s3AccessKey) && !string.IsNullOrWhiteSpace(s3SecretKey))
                {
                    authHeader = $"LOW {s3AccessKey}:{s3SecretKey}";
                }

                var resolvedTargets = await ResolveCompressDownloadTargetsAsync(url, downloadPath, state, authHeader).ConfigureAwait(false);
                if (resolvedTargets != null && resolvedTargets.Count > 0)
                {
                    long completedBytes = 0;
                    var totalDeclaredSize = resolvedTargets.Sum(t => Math.Max(0L, t.DeclaredSize));
                    if (totalDeclaredSize > 0)
                    {
                        state.TotalSize = totalDeclaredSize;
                    }

                    foreach (var target in resolvedTargets)
                    {
                        if (!TrackedItems.ContainsKey(downloadId))
                        {
                            return;
                        }

                        var partPath = target.DestinationPath + ".ia.part";
                        activePartPaths.Add(partPath);
                        var parentDir = Path.GetDirectoryName(target.DestinationPath);
                        if (!string.IsNullOrWhiteSpace(parentDir))
                        {
                            _diskProvider.EnsureFolder(parentDir);
                        }

                        var (aborted, authFailed, fileBytes) = await StreamUrlToFileInternalAsync(
                            target.Url,
                            target.DisplayName,
                            target.DestinationPath,
                            partPath,
                            downloadId,
                            state,
                            authHeader,
                            stopwatch,
                            completedBytes).ConfigureAwait(false);

                        if (authFailed || aborted || !TrackedItems.ContainsKey(downloadId))
                        {
                            CleanupPartFiles(activePartPaths);
                            return;
                        }

                        completedBytes += fileBytes;
                    }

                    state.TotalSize = Math.Max(state.TotalSize, state.DownloadedBytes);
                    state.DownloadedBytes = state.TotalSize;
                    state.Status = DownloadItemStatus.Completed;
                    PersistTrackedItems(immediate: true);
                    _logger.Info("HTTPS direct download completed ({0} file(s), {1} bytes) -> {2}", resolvedTargets.Count, state.DownloadedBytes, state.OutputPath);
                    return;
                }

                var tempDownloadPath = downloadPath + ".ia.part";
                activePartPaths.Add(tempDownloadPath);
                var (singleAborted, singleAuthFailed, _) = await StreamUrlToFileInternalAsync(
                    url,
                    filename,
                    downloadPath,
                    tempDownloadPath,
                    downloadId,
                    state,
                    authHeader,
                    stopwatch,
                    0).ConfigureAwait(false);

                if (singleAuthFailed || singleAborted || !TrackedItems.ContainsKey(downloadId))
                {
                    CleanupPartFiles(activePartPaths);
                    return;
                }

                state.TotalSize = Math.Max(state.TotalSize, state.DownloadedBytes);
                state.DownloadedBytes = state.TotalSize;
                state.Status = DownloadItemStatus.Completed;
                PersistTrackedItems(immediate: true);
                _logger.Info("HTTPS download completed: {0} ({1} bytes) -> {2}", filename, state.DownloadedBytes, downloadPath);
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "HTTPS download failed for {0}", filename);
                state.Status = DownloadItemStatus.Failed;
                state.ErrorMessage = ex.Message;

                CleanupPartFiles(activePartPaths);
                PersistTrackedItems(immediate: true);
            }
            finally
            {
                _commandQueue?.Push(new RefreshMonitoredDownloadsCommand(), CommandPriority.High);
            }
        }

        private void CleanupPartFiles(IEnumerable<string> partPaths)
        {
            foreach (var partPath in partPaths)
            {
                try
                {
                    if (_diskProvider.FileExists(partPath))
                    {
                        _diskProvider.DeleteFile(partPath);
                    }
                }
                catch (Exception cleanupEx)
                {
                    _logger.Debug(cleanupEx, "Unable to delete partial download file '{0}'", partPath);
                }
            }
        }

        private async Task<(bool Aborted, bool AuthFailed, long BytesWritten)> StreamUrlToFileInternalAsync(
            string targetUrl,
            string displayName,
            string destinationPath,
            string tempDownloadPath,
            string downloadId,
            InternetArchiveDownloadState state,
            string authHeader,
            Stopwatch stopwatch,
            long byteOffset)
        {
            var resp = await SendWithRedirectsAsync(SharedHttpClient, targetUrl, authHeader).ConfigureAwait(false);
            if (resp == null)
            {
                throw new System.Net.Http.HttpRequestException("Too many automatic redirections were attempted.");
            }

            if (resp.StatusCode == System.Net.HttpStatusCode.Unauthorized || resp.StatusCode == System.Net.HttpStatusCode.Forbidden)
            {
                var initialStatus = resp.StatusCode;
                resp.Dispose();
                if (!string.IsNullOrWhiteSpace(authHeader) && ShouldAllowAnonymousFallback())
                {
                    _logger.Warn("InternetArchive authenticated stream failed with {0}, falling back to anonymous.", initialStatus);
                    resp = await SendWithRedirectsAsync(SharedHttpClient, targetUrl, null).ConfigureAwait(false);
                    if (resp == null)
                    {
                        throw new System.Net.Http.HttpRequestException("Too many automatic redirections were attempted.");
                    }

                    if (resp.StatusCode == System.Net.HttpStatusCode.Unauthorized || resp.StatusCode == System.Net.HttpStatusCode.Forbidden)
                    {
                        state.Status = DownloadItemStatus.Failed;
                        state.ErrorMessage = $"HTTP {(int)resp.StatusCode} ({resp.StatusCode}) - Authentication required. Please configure S3 Access and Secret keys.";
                        _logger.Warn("InternetArchive anonymous stream also failed with {0}.", resp.StatusCode);
                        resp.Dispose();
                        PersistTrackedItems(immediate: true);
                        return (false, true, 0);
                    }
                }
                else
                {
                    state.Status = DownloadItemStatus.Failed;
                    state.ErrorMessage = $"HTTP {(int)initialStatus} ({initialStatus}) - Authentication required. Please configure S3 Access and Secret keys.";
                    PersistTrackedItems(immediate: true);
                    return (false, true, 0);
                }
            }

            long totalRead = 0;

            using (resp)
            {
                resp.EnsureSuccessStatusCode();
                if (resp.Content.Headers.ContentLength.HasValue && resp.Content.Headers.ContentLength.Value > 0 && byteOffset == 0 && state.TotalSize <= 0)
                {
                    state.TotalSize = resp.Content.Headers.ContentLength.Value;
                }

                using var networkStream = await resp.Content.ReadAsStreamAsync().ConfigureAwait(false);
                using var fileStream = _diskProvider.OpenWriteStream(tempDownloadPath);

                const int bufferSize = 262144;
                var buffer = System.Buffers.ArrayPool<byte>.Shared.Rent(bufferSize);
                try
                {
                    var lastRefreshSec = 0.0;
                    int bytesRead;
                    while ((bytesRead = await networkStream.ReadAsync(buffer.AsMemory(0, bufferSize)).ConfigureAwait(false)) > 0)
                    {
                        if (!TrackedItems.ContainsKey(downloadId))
                        {
                            _logger.Debug("InternetArchive download aborted because item '{0}' was removed.", displayName);
                            return (true, false, totalRead);
                        }

                        await fileStream.WriteAsync(buffer.AsMemory(0, bytesRead)).ConfigureAwait(false);
                        totalRead += bytesRead;
                        var cumulativeBytes = byteOffset + totalRead;
                        state.DownloadedBytes = cumulativeBytes;
                        if (cumulativeBytes > state.TotalSize)
                        {
                            state.TotalSize = cumulativeBytes;
                        }

                        var elapsedSec = Math.Max(0.001, stopwatch.Elapsed.TotalSeconds);
                        state.SpeedBytesPerSec = cumulativeBytes / elapsedSec;

                        if (elapsedSec - lastRefreshSec >= 15.0)
                        {
                            lastRefreshSec = elapsedSec;
                            _commandQueue?.Push(new RefreshMonitoredDownloadsCommand(), CommandPriority.High);
                        }
                    }
                }
                finally
                {
                    System.Buffers.ArrayPool<byte>.Shared.Return(buffer);
                }
            }

            if (!TrackedItems.ContainsKey(downloadId))
            {
                if (_diskProvider.FileExists(tempDownloadPath))
                {
                    _diskProvider.DeleteFile(tempDownloadPath);
                }

                return (true, false, totalRead);
            }

            if (_diskProvider.FileExists(destinationPath))
            {
                _diskProvider.DeleteFile(destinationPath);
            }

            if (!_diskProvider.FileExists(tempDownloadPath))
            {
                _logger.Warn("InternetArchive partial file '{0}' no longer exists; skipping completion move.", tempDownloadPath);
                return (true, false, totalRead);
            }

            _diskProvider.MoveFile(tempDownloadPath, destinationPath, true);
            return (false, false, totalRead);
        }

        private async Task<string> ExecuteDownloadInternalAsync(
            RemoteGame remoteGame,
            IIndexer indexer,
            string url,
            string filename,
            string downloadPath,
            InternetArchiveDownloadState state)
        {
            await SyncConcurrencySemaphore.WaitAsync().ConfigureAwait(false);
            try
            {
                state.Status = DownloadItemStatus.Downloading;
                var stopwatch = Stopwatch.StartNew();

                var s3AccessKey = GetS3AccessKey();
                var s3SecretKey = GetS3SecretKey();
                var hasS3Auth = !string.IsNullOrWhiteSpace(s3AccessKey) && !string.IsNullOrWhiteSpace(s3SecretKey);

                var directTargets = await TryResolveCompressTargetsWithHttpClientAsync(url, downloadPath, state, hasS3Auth ? $"LOW {s3AccessKey}:{s3SecretKey}" : null).ConfigureAwait(false);
                if (directTargets != null && directTargets.Count > 0)
                {
                    long totalBytes = 0;
                    var declaredSum = directTargets.Sum(t => Math.Max(0L, t.DeclaredSize));
                    if (declaredSum > 0)
                    {
                        state.TotalSize = declaredSum;
                    }

                    foreach (var target in directTargets)
                    {
                        var targetParent = Path.GetDirectoryName(target.DestinationPath);
                        if (!string.IsNullOrWhiteSpace(targetParent))
                        {
                            _diskProvider.EnsureFolder(targetParent);
                        }

                        var targetResponse = await ExecuteSingleHttpGetAsync(remoteGame, indexer, target.Url, downloadPath, state, s3AccessKey, s3SecretKey, hasS3Auth).ConfigureAwait(false);
                        if (targetResponse?.ResponseData == null)
                        {
                            state.Status = DownloadItemStatus.Failed;
                            state.ErrorMessage = "Empty response from HTTPS server";
                            TrackedItems.TryRemove(state.DownloadId ?? downloadPath, out _);
                            PersistTrackedItems(immediate: true);
                            throw new DownloadClientException(state.ErrorMessage);
                        }

                        using (var stream = _diskProvider.OpenWriteStream(target.DestinationPath))
                        {
                            await stream.WriteAsync(targetResponse.ResponseData.AsMemory(), CancellationToken.None).ConfigureAwait(false);
                        }

                        totalBytes += targetResponse.ResponseData.Length;
                        state.DownloadedBytes = totalBytes;
                    }

                    var elapsedDirectSec = Math.Max(0.001, stopwatch.Elapsed.TotalSeconds);
                    state.TotalSize = Math.Max(state.TotalSize, totalBytes);
                    state.DownloadedBytes = state.TotalSize;
                    state.SpeedBytesPerSec = totalBytes / elapsedDirectSec;
                    state.Status = DownloadItemStatus.Completed;
                    PersistTrackedItems(immediate: true);
                    return state.DownloadId ?? downloadPath;
                }

                var response = await ExecuteSingleHttpGetAsync(remoteGame, indexer, url, downloadPath, state, s3AccessKey, s3SecretKey, hasS3Auth).ConfigureAwait(false);

                if (response?.ResponseData != null)
                {
                    var data = response.ResponseData;
                    if (data.Length > 0)
                    {
                        state.TotalSize = data.Length;
                    }

                    using (var stream = _diskProvider.OpenWriteStream(downloadPath))
                    {
                        await stream.WriteAsync(data.AsMemory(), CancellationToken.None).ConfigureAwait(false);
                    }

                    var elapsedSec = Math.Max(0.001, stopwatch.Elapsed.TotalSeconds);
                    state.DownloadedBytes = data.Length;
                    state.SpeedBytesPerSec = data.Length / elapsedSec;

                    state.DownloadedBytes = state.TotalSize;
                    state.Status = DownloadItemStatus.Completed;
                    PersistTrackedItems(immediate: true);
                    _logger.Debug("Downloaded archive {0} to {1}", filename, downloadPath);
                    return state.DownloadId ?? downloadPath;
                }

                state.Status = DownloadItemStatus.Failed;
                state.ErrorMessage = "Empty response from HTTPS server";
                TrackedItems.TryRemove(state.DownloadId ?? downloadPath, out _);
                PersistTrackedItems(immediate: true);
                throw new DownloadClientException(state.ErrorMessage);
            }
            catch (Exception ex)
            {
                state.Status = DownloadItemStatus.Failed;
                state.ErrorMessage = ex.Message;
                PersistTrackedItems(immediate: true);
                throw;
            }
            finally
            {
                SyncConcurrencySemaphore.Release();
            }
        }

        private async Task<HttpResponse> ExecuteSingleHttpGetAsync(
            RemoteGame remoteGame,
            IIndexer indexer,
            string url,
            string downloadPath,
            InternetArchiveDownloadState state,
            string s3AccessKey,
            string s3SecretKey,
            bool hasS3Auth)
        {
            var request = indexer?.GetDownloadRequest(url) ?? new HttpRequest(url);
            request.RateLimitKey = remoteGame?.Release?.IndexerId.ToString();
            request.AllowAutoRedirect = true;
            request.SuppressHttpErrorStatusCodes = new[] { System.Net.HttpStatusCode.Unauthorized, System.Net.HttpStatusCode.Forbidden };

            if (hasS3Auth)
            {
                request.Headers.Add("Authorization", $"LOW {s3AccessKey}:{s3SecretKey}");
            }

            var response = await RetryStrategy
                .ExecuteAsync(static async (s, token) => await s._httpClient.GetAsync(s.request, token), (_httpClient, request))
                .ConfigureAwait(false);

            if (response != null && (response.StatusCode == System.Net.HttpStatusCode.Unauthorized || response.StatusCode == System.Net.HttpStatusCode.Forbidden))
            {
                if (hasS3Auth && ShouldAllowAnonymousFallback())
                {
                    _logger.Warn("InternetArchive authenticated request failed with {0}, falling back to anonymous.", response.StatusCode);
                    request.Headers.Remove("Authorization");
                    response = await _httpClient.GetAsync(request, CancellationToken.None).ConfigureAwait(false);
                    if (response != null && (response.StatusCode == System.Net.HttpStatusCode.Unauthorized || response.StatusCode == System.Net.HttpStatusCode.Forbidden))
                    {
                        _logger.Warn("InternetArchive anonymous request also failed with {0}.", response.StatusCode);
                        state.Status = DownloadItemStatus.Failed;
                        state.ErrorMessage = $"HTTP {(int)response.StatusCode} ({response.StatusCode}) - Authentication required. Please configure S3 Access and Secret keys.";
                        TrackedItems.TryRemove(state.DownloadId ?? downloadPath, out _);
                        throw new DownloadClientException(state.ErrorMessage);
                    }
                }
                else
                {
                    _logger.Warn("InternetArchive request failed with {0}.", response.StatusCode);
                    state.Status = DownloadItemStatus.Failed;
                    state.ErrorMessage = $"HTTP {(int)response.StatusCode} ({response.StatusCode}) - Authentication required. Please configure S3 Access and Secret keys.";
                    TrackedItems.TryRemove(state.DownloadId ?? downloadPath, out _);
                    throw new DownloadClientException(state.ErrorMessage);
                }
            }

            return response;
        }
    }
}
