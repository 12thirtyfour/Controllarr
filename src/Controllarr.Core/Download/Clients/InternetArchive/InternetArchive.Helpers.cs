using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Security;
using System.Security.Cryptography.X509Certificates;
using System.Threading.Tasks;
using Controllarr.Common.Http;
using Controllarr.Core.Indexers.InternetArchive;
using Controllarr.Core.MediaFiles;
using Controllarr.Core.MediaFiles.Archive;
using Controllarr.Core.MediaFiles.Disc;

namespace Controllarr.Core.Download.Clients.InternetArchive
{
    public partial class InternetArchive
    {
        internal static TimeSpan? RetryDelayOverrideForTests { get; set; }

        private static System.Net.Http.HttpClient CreateSharedHttpClient()
        {
            var handler = new System.Net.Http.SocketsHttpHandler
            {
                AllowAutoRedirect = false,
                AutomaticDecompression = System.Net.DecompressionMethods.GZip | System.Net.DecompressionMethods.Deflate,
                PooledConnectionLifetime = TimeSpan.FromMinutes(15),
                MaxConnectionsPerServer = 8,
                SslOptions = new SslClientAuthenticationOptions
                {
                    CertificateRevocationCheckMode = X509RevocationMode.NoCheck,
                    RemoteCertificateValidationCallback = static (sender, cert, chain, errors) =>
                    {
                        if (errors == SslPolicyErrors.None)
                        {
                            return true;
                        }

                        if (errors == SslPolicyErrors.RemoteCertificateChainErrors && chain?.ChainStatus != null)
                        {
                            return chain.ChainStatus.All(s =>
                                s.Status == X509ChainStatusFlags.NoError ||
                                s.Status == X509ChainStatusFlags.RevocationStatusUnknown ||
                                s.Status == X509ChainStatusFlags.OfflineRevocation);
                        }

                        return false;
                    }
                }
            };

            var client = new System.Net.Http.HttpClient(handler)
            {
                Timeout = TimeSpan.FromHours(2)
            };
            client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "Controllarr/10.0");
            return client;
        }

        private async Task<List<DirectDownloadTarget>> ResolveCompressDownloadTargetsAsync(
            string url,
            string downloadPath,
            InternetArchiveDownloadState state,
            string authHeader)
        {
            if (!TryExtractCompressIdentifier(url, out var iaBaseUrl, out var identifier))
            {
                return null;
            }

            var metadataUrl = $"{iaBaseUrl}/metadata/{Uri.EscapeDataString(identifier)}/files";
            try
            {
                var resp = await SendWithRedirectsAsync(SharedHttpClient, metadataUrl, authHeader).ConfigureAwait(false);
                if (resp != null && (resp.StatusCode == System.Net.HttpStatusCode.Unauthorized || resp.StatusCode == System.Net.HttpStatusCode.Forbidden) &&
                    !string.IsNullOrWhiteSpace(authHeader) && ShouldAllowAnonymousFallback())
                {
                    resp.Dispose();
                    resp = await SendWithRedirectsAsync(SharedHttpClient, metadataUrl, null).ConfigureAwait(false);
                }

                if (resp == null)
                {
                    return null;
                }

                using (resp)
                {
                    if (!resp.IsSuccessStatusCode)
                    {
                        _logger.Debug("InternetArchive metadata lookup returned HTTP {0} for '{1}'; falling back to /compress/.", (int)resp.StatusCode, identifier);
                        return null;
                    }

                    var json = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                    var metadata = Newtonsoft.Json.JsonConvert.DeserializeObject<InternetArchiveMetadataResponse>(json);
                    return BuildDirectTargetsFromMetadata(iaBaseUrl, identifier, metadata, downloadPath, state);
                }
            }
            catch (Exception ex)
            {
                _logger.Debug(ex, "Unable to resolve direct files for Internet Archive item '{0}'; falling back to /compress/.", identifier);
                return null;
            }
        }

        private async Task<List<DirectDownloadTarget>> TryResolveCompressTargetsWithHttpClientAsync(
            string url,
            string downloadPath,
            InternetArchiveDownloadState state,
            string authHeader)
        {
            if (!TryExtractCompressIdentifier(url, out var iaBaseUrl, out var identifier))
            {
                return null;
            }

            var metadataUrl = $"{iaBaseUrl}/metadata/{Uri.EscapeDataString(identifier)}/files";
            try
            {
                var req = new HttpRequest(metadataUrl)
                {
                    AllowAutoRedirect = true,
                    SuppressHttpErrorStatusCodes = new[]
                    {
                        System.Net.HttpStatusCode.Unauthorized,
                        System.Net.HttpStatusCode.Forbidden,
                        System.Net.HttpStatusCode.NotFound
                    }
                };
                if (!string.IsNullOrWhiteSpace(authHeader))
                {
                    req.Headers.Add("Authorization", authHeader);
                }

                var response = await _httpClient.GetAsync(req).ConfigureAwait(false);
                if (response != null &&
                    (response.StatusCode == System.Net.HttpStatusCode.Unauthorized ||
                     response.StatusCode == System.Net.HttpStatusCode.Forbidden) &&
                    !string.IsNullOrWhiteSpace(authHeader) &&
                    ShouldAllowAnonymousFallback())
                {
                    req.Headers.Remove("Authorization");
                    response = await _httpClient.GetAsync(req).ConfigureAwait(false);
                }

                if (response == null || response.StatusCode != System.Net.HttpStatusCode.OK || string.IsNullOrWhiteSpace(response.Content))
                {
                    return null;
                }

                var metadata = Newtonsoft.Json.JsonConvert.DeserializeObject<InternetArchiveMetadataResponse>(response.Content);
                return BuildDirectTargetsFromMetadata(iaBaseUrl, identifier, metadata, downloadPath, state);
            }
            catch (Exception ex)
            {
                _logger.Debug(ex, "Unable to resolve direct files for Internet Archive item '{0}'; falling back to /compress/.", identifier);
                return null;
            }
        }

        private List<DirectDownloadTarget> BuildDirectTargetsFromMetadata(
            string iaBaseUrl,
            string identifier,
            InternetArchiveMetadataResponse metadata,
            string downloadPath,
            InternetArchiveDownloadState state)
        {
            var selectedFiles = SelectDirectDownloadFiles(metadata?.Result);
            if (selectedFiles.Count == 0 || selectedFiles.Count > 100)
            {
                return null;
            }

            var workingFolder = GetWorkingFolder();
            var normalizedWorkingFolder = Path.GetFullPath(workingFolder).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;

            if (selectedFiles.Count == 1)
            {
                var file = selectedFiles[0];
                var directFileName = SanitizeFileNameForDestination(Path.GetFileName(file.Name.Replace('\\', '/')));
                if (string.IsNullOrWhiteSpace(directFileName))
                {
                    return null;
                }

                var directPath = Path.Combine(workingFolder, directFileName);
                var collision = TrackedItems.Values.Any(s =>
                    !string.Equals(s.DownloadId, state.DownloadId, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(s.OutputPath, directPath, StringComparison.OrdinalIgnoreCase) &&
                    s.Status is DownloadItemStatus.Downloading or DownloadItemStatus.Queued);

                if (collision)
                {
                    var stem = Path.GetFileNameWithoutExtension(directFileName);
                    var ext = Path.GetExtension(directFileName);
                    directPath = Path.Combine(workingFolder, $"{stem}_{Guid.NewGuid().ToString("N")[..6]}{ext}");
                }

                var fullDirectPath = Path.GetFullPath(directPath);
                if (!fullDirectPath.StartsWith(normalizedWorkingFolder, StringComparison.OrdinalIgnoreCase))
                {
                    return null;
                }

                state.OutputPath = directPath;
                var declaredSize = long.TryParse(file.Size, out var parsedSize) ? Math.Max(0L, parsedSize) : 0L;
                _logger.Info("Resolved Internet Archive item '{0}' directly to '{1}' (bypassing /compress/)", identifier, directFileName);

                return new List<DirectDownloadTarget>
                {
                    new DirectDownloadTarget
                    {
                        Url = BuildDirectDownloadUrl(iaBaseUrl, identifier, file.Name),
                        DisplayName = directFileName,
                        DestinationPath = directPath,
                        DeclaredSize = declaredSize
                    }
                };
            }

            var folderBaseName = Path.GetFileNameWithoutExtension(downloadPath);
            if (string.IsNullOrWhiteSpace(folderBaseName))
            {
                folderBaseName = "rom_" + Guid.NewGuid().ToString("N")[..8];
            }

            var targetFolder = Path.Combine(workingFolder, folderBaseName);
            var folderCollision = TrackedItems.Values.Any(s =>
                !string.Equals(s.DownloadId, state.DownloadId, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(s.OutputPath, targetFolder, StringComparison.OrdinalIgnoreCase) &&
                s.Status is DownloadItemStatus.Downloading or DownloadItemStatus.Queued);

            if (folderCollision)
            {
                targetFolder = Path.Combine(workingFolder, $"{folderBaseName}_{Guid.NewGuid().ToString("N")[..6]}");
            }

            var normalizedTargetFolder = Path.GetFullPath(targetFolder).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            if (!normalizedTargetFolder.StartsWith(normalizedWorkingFolder, StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            var targets = new List<DirectDownloadTarget>(selectedFiles.Count);
            foreach (var file in selectedFiles)
            {
                var relPath = file.Name.Replace('\\', '/').TrimStart('/').Replace('/', Path.DirectorySeparatorChar);
                var destPath = Path.GetFullPath(Path.Combine(normalizedTargetFolder, relPath));
                if (!destPath.StartsWith(normalizedTargetFolder, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var declaredSize = long.TryParse(file.Size, out var parsedSize) ? Math.Max(0L, parsedSize) : 0L;
                targets.Add(new DirectDownloadTarget
                {
                    Url = BuildDirectDownloadUrl(iaBaseUrl, identifier, file.Name),
                    DisplayName = Path.GetFileName(relPath),
                    DestinationPath = destPath,
                    DeclaredSize = declaredSize
                });
            }

            if (targets.Count == 0)
            {
                return null;
            }

            _diskProvider.EnsureFolder(targetFolder);
            state.OutputPath = targetFolder;
            _logger.Info("Resolved Internet Archive item '{0}' directly to folder '{1}' ({2} files, bypassing /compress/)", identifier, targetFolder, targets.Count);
            return targets;
        }

        internal static bool TryExtractCompressIdentifier(string url, out string baseUrl, out string identifier)
        {
            baseUrl = null;
            identifier = null;

            if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url, UriKind.Absolute, out var uri))
            {
                return false;
            }

            if (!string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            var path = uri.AbsolutePath ?? string.Empty;
            const string compressPrefix = "/compress/";
            if (!path.StartsWith(compressPrefix, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            var remainder = path[compressPrefix.Length..].Trim('/');
            if (string.IsNullOrWhiteSpace(remainder))
            {
                return false;
            }

            var slashIdx = remainder.IndexOf('/');
            var rawId = slashIdx >= 0 ? remainder[..slashIdx] : remainder;
            var decoded = Uri.UnescapeDataString(rawId).Trim();
            if (string.IsNullOrWhiteSpace(decoded))
            {
                return false;
            }

            baseUrl = uri.GetLeftPart(UriPartial.Authority).TrimEnd('/');
            identifier = decoded;
            return true;
        }

        internal static List<InternetArchiveFileItem> SelectDirectDownloadFiles(IEnumerable<InternetArchiveFileItem> files)
        {
            if (files == null)
            {
                return new List<InternetArchiveFileItem>();
            }

            var candidates = new List<InternetArchiveFileItem>();
            var seenNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var file in files)
            {
                if (file == null || string.IsNullOrWhiteSpace(file.Name))
                {
                    continue;
                }

                var normalized = file.Name.Replace('\\', '/').TrimStart('/');
                if (string.IsNullOrWhiteSpace(normalized) || normalized.EndsWith("/", StringComparison.Ordinal))
                {
                    continue;
                }

                var fileName = Path.GetFileName(normalized);
                if (string.IsNullOrWhiteSpace(fileName) ||
                    ArchiveRepackService.IsJunkEntry(normalized, fileName) ||
                    ArchiveRepackService.IsNonRomArchiveJunkFile(normalized))
                {
                    continue;
                }

                var ext = Path.GetExtension(fileName);
                if (FileExtensions.DangerousExtensions.Contains(ext) ||
                    FileExtensions.ExecutableExtensions.Contains(ext))
                {
                    continue;
                }

                var isTarCompound = fileName.EndsWith(".tar.gz", StringComparison.OrdinalIgnoreCase) ||
                                    fileName.EndsWith(".tar.bz2", StringComparison.OrdinalIgnoreCase);

                var isEligible = isTarCompound ||
                                 (!string.IsNullOrWhiteSpace(ext) &&
                                  (MediaFileExtensions.RomExtensions.Contains(ext) ||
                                   FileExtensions.ArchiveExtensions.Contains(ext) ||
                                   DiscSheetHelper.IsDiscSheetExtension(ext) ||
                                   DiscSheetHelper.IsCompanionTrackExtension(ext)));

                if (!isEligible || !seenNames.Add(normalized))
                {
                    continue;
                }

                candidates.Add(file);
            }

            var hasDiscSheet = candidates.Any(f => DiscSheetHelper.IsDiscSheetExtension(Path.GetExtension(f.Name)));
            if (!hasDiscSheet)
            {
                candidates = candidates
                    .Where(f => !string.Equals(Path.GetExtension(f.Name), ".wav", StringComparison.OrdinalIgnoreCase))
                    .ToList();
            }

            return candidates
                .OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        private static string BuildDirectDownloadUrl(string baseUrl, string identifier, string fileName)
        {
            var normalized = (fileName ?? string.Empty).Replace('\\', '/').TrimStart('/');
            var escapedPath = string.Join(
                "/",
                normalized.Split('/', StringSplitOptions.RemoveEmptyEntries).Select(Uri.EscapeDataString));

            return $"{baseUrl.TrimEnd('/')}/download/{Uri.EscapeDataString(identifier)}/{escapedPath}";
        }

        private static string SanitizeFileNameForDestination(string fileName)
        {
            if (string.IsNullOrWhiteSpace(fileName))
            {
                return string.Empty;
            }

            var invalid = Path.GetInvalidFileNameChars();
            var chars = fileName.Select(c => invalid.Contains(c) ? '_' : c).ToArray();
            return new string(chars).Trim();
        }

        internal static async Task<System.Net.Http.HttpResponseMessage> SendWithRedirectsAsync(
            System.Net.Http.HttpClient httpClient,
            string requestUrl,
            string auth)
        {
            var initialHost = Uri.TryCreate(requestUrl, UriKind.Absolute, out var initialUri)
                ? initialUri.Host
                : null;
            const int maxTransientRetries = 3;
            const int maxRedirects = 10;

            for (var attempt = 0; attempt <= maxTransientRetries; attempt++)
            {
                var currentUrl = requestUrl;
                System.Net.Http.HttpResponseMessage response = null;

                for (var i = 0; i < maxRedirects; i++)
                {
                    using var req = new System.Net.Http.HttpRequestMessage(System.Net.Http.HttpMethod.Get, currentUrl);
                    if (!string.IsNullOrWhiteSpace(auth) && ShouldSendAuthHeader(currentUrl, initialHost))
                    {
                        req.Headers.TryAddWithoutValidation("Authorization", auth);
                    }

                    response = await httpClient.SendAsync(req, System.Net.Http.HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false);
                    var status = (int)response.StatusCode;
                    if (status is 301 or 302 or 303 or 307 or 308)
                    {
                        var location = response.Headers.Location;
                        response.Dispose();
                        response = null;
                        if (location == null)
                        {
                            throw new System.Net.Http.HttpRequestException("Redirect response did not include a Location header.");
                        }

                        if (!location.IsAbsoluteUri)
                        {
                            location = new Uri(new Uri(currentUrl), location);
                        }

                        currentUrl = location.ToString();
                        continue;
                    }

                    if (attempt < maxTransientRetries && status is 429 or 502 or 503 or 504)
                    {
                        var delay = ResolveRetryDelay(response, attempt);
                        response.Dispose();
                        response = null;
                        await Task.Delay(delay).ConfigureAwait(false);
                        break;
                    }

                    return response;
                }

                if (response == null && attempt == maxTransientRetries)
                {
                    return null;
                }
            }

            return null;
        }

        private static TimeSpan ResolveRetryDelay(System.Net.Http.HttpResponseMessage response, int attempt)
        {
            if (RetryDelayOverrideForTests.HasValue)
            {
                return RetryDelayOverrideForTests.Value;
            }

            var retryAfter = response?.Headers?.RetryAfter;
            if (retryAfter?.Delta != null)
            {
                var delta = retryAfter.Delta.Value;
                return delta < TimeSpan.FromSeconds(1)
                    ? TimeSpan.FromSeconds(1)
                    : (delta > TimeSpan.FromSeconds(30) ? TimeSpan.FromSeconds(30) : delta);
            }

            if (retryAfter?.Date != null)
            {
                var delta = retryAfter.Date.Value - DateTimeOffset.UtcNow;
                return delta < TimeSpan.FromSeconds(1)
                    ? TimeSpan.FromSeconds(1)
                    : (delta > TimeSpan.FromSeconds(30) ? TimeSpan.FromSeconds(30) : delta);
            }

            return TimeSpan.FromSeconds(Math.Pow(2, attempt + 1));
        }

        private static bool ShouldSendAuthHeader(string targetUrl, string initialHost)
        {
            if (!Uri.TryCreate(targetUrl, UriKind.Absolute, out var targetUri) || string.IsNullOrWhiteSpace(targetUri.Host))
            {
                return false;
            }

            if (!string.IsNullOrWhiteSpace(initialHost) &&
                string.Equals(targetUri.Host, initialHost, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            return string.Equals(targetUri.Host, "archive.org", StringComparison.OrdinalIgnoreCase) ||
                   targetUri.Host.EndsWith(".archive.org", StringComparison.OrdinalIgnoreCase);
        }
    }
}
