using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Controllarr.Common.Http;
using Controllarr.Core.Download.Clients.InternetArchive;
using Controllarr.Core.Indexers.InternetArchive;
using Controllarr.Core.Parser;

namespace Controllarr.Core.MediaFiles.Patching
{
    public partial class RomHackAutomationService
    {
        private static bool IsInternetArchiveUrl(string url)
        {
            if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri))
            {
                return false;
            }

            var host = uri.Host ?? string.Empty;
            return host.Equals("archive.org", StringComparison.OrdinalIgnoreCase) ||
                   host.EndsWith(".archive.org", StringComparison.OrdinalIgnoreCase);
        }

        private string GetInternetArchiveAuthHeader()
        {
            try
            {
                var indexers = _indexerFactory?.All();
                if (indexers != null)
                {
                    foreach (var def in indexers)
                    {
                        if (def?.Settings is InternetArchiveIndexerSettings iaSettings &&
                            !string.IsNullOrWhiteSpace(iaSettings.S3AccessKey) &&
                            !string.IsNullOrWhiteSpace(iaSettings.S3SecretKey))
                        {
                            return $"LOW {iaSettings.S3AccessKey.Trim()}:{iaSettings.S3SecretKey.Trim()}";
                        }
                    }
                }

                var clients = _downloadClientFactory?.All();
                if (clients != null)
                {
                    foreach (var def in clients)
                    {
                        if (def?.Settings is InternetArchiveSettings clientSettings &&
                            !string.IsNullOrWhiteSpace(clientSettings.S3AccessKey) &&
                            !string.IsNullOrWhiteSpace(clientSettings.S3SecretKey))
                        {
                            return $"LOW {clientSettings.S3AccessKey.Trim()}:{clientSettings.S3SecretKey.Trim()}";
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                _logger?.Trace(ex, "Unable to resolve Internet Archive S3 credentials");
            }

            return null;
        }

        private HttpRequest BuildHttpRequest(string url, HttpAccept accept = null)
        {
            var request = accept != null ? new HttpRequest(url, accept) : new HttpRequest(url);
            if (IsInternetArchiveUrl(url))
            {
                var s3AuthHeader = GetInternetArchiveAuthHeader();
                if (!string.IsNullOrWhiteSpace(s3AuthHeader))
                {
                    request.Headers["Authorization"] = s3AuthHeader;
                }
            }

            return request;
        }

        private void DownloadArtifact(string url, string destinationPath)
        {
            if (IsInternetArchiveUrl(url))
            {
                var s3AuthHeader = GetInternetArchiveAuthHeader();
                if (!string.IsNullOrWhiteSpace(s3AuthHeader))
                {
                    var request = new HttpRequest(url)
                    {
                        AllowAutoRedirect = true,
                        RequestTimeout = TimeSpan.FromSeconds(180)
                    };
                    request.Headers["Authorization"] = s3AuthHeader;

                    var response = _httpClient.Get(request);
                    if (response?.ResponseData == null || response.ResponseData.Length == 0)
                    {
                        throw new InvalidOperationException($"Empty response received from {url}");
                    }

                    File.WriteAllBytes(destinationPath, response.ResponseData);
                    return;
                }
            }

            _httpClient.DownloadFile(url, destinationPath);
        }

        private static string ResolvePatchSourceName(string explicitSource, string downloadUrl)
        {
            if (!string.IsNullOrWhiteSpace(explicitSource))
            {
                return explicitSource.Trim();
            }

            if (!string.IsNullOrWhiteSpace(downloadUrl) && Uri.TryCreate(downloadUrl, UriKind.Absolute, out var uri))
            {
                var host = uri.Host ?? string.Empty;
                if (host.EndsWith("romhackplaza.org", StringComparison.OrdinalIgnoreCase))
                {
                    return "Romhack Plaza";
                }

                if (host.EndsWith("archive.org", StringComparison.OrdinalIgnoreCase))
                {
                    return "Internet Archive";
                }

                if (host.EndsWith("github.com", StringComparison.OrdinalIgnoreCase) ||
                    host.EndsWith("githubusercontent.com", StringComparison.OrdinalIgnoreCase))
                {
                    return "GitHub";
                }
            }

            return "ROM Patcher";
        }

        private List<RomHackSearchResult> QueryRomhackPlaza(string query, string platformSlug)
        {
            var results = new List<RomHackSearchResult>();
            try
            {
                var url = $"https://romhackplaza.org/?s={Uri.EscapeDataString(query)}";
                var response = _httpClient.Get(new HttpRequest(url));
                if (response == null || response.StatusCode != HttpStatusCode.OK || string.IsNullOrWhiteSpace(response.Content))
                {
                    return results;
                }

                var candidates = new List<(string Url, string Title, int Score)>();
                foreach (Match match in AnchorTagRegex.Matches(response.Content))
                {
                    var href = WebUtility.HtmlDecode(match.Groups["url"].Value).Trim();
                    var title = CleanHtmlText(match.Groups["text"].Value);
                    if (string.IsNullOrWhiteSpace(title) || !IsValidRomhackPlazaCandidateUrl(href))
                    {
                        continue;
                    }

                    var score = ComputeRelevanceScore(query, title);
                    if (score < 30)
                    {
                        continue;
                    }

                    candidates.Add((href, title, score));
                }

                var topCandidates = candidates
                    .GroupBy(c => c.Url, StringComparer.OrdinalIgnoreCase)
                    .Select(g => g.First())
                    .OrderByDescending(c => c.Score)
                    .Take(5)
                    .ToList();

                foreach (var candidate in topCandidates)
                {
                    var resolved = TryResolveRomhackPlazaDetailPage(candidate.Url, candidate.Title, platformSlug);
                    if (resolved != null)
                    {
                        resolved.RelevanceScore = Math.Max(resolved.RelevanceScore, ComputeRelevanceScore(query, resolved.Title));
                        results.Add(resolved);
                    }
                    else
                    {
                        results.Add(new RomHackSearchResult
                        {
                            Title = candidate.Title,
                            PlatformSlug = platformSlug,
                            BaseGameTitle = query,
                            SourceName = "Romhack Plaza",
                            DownloadUrl = candidate.Url,
                            PageUrl = candidate.Url,
                            PatchFormat = "Patch",
                            HasDirectDownload = false,
                            RelevanceScore = candidate.Score
                        });
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.Debug(ex, "Romhack Plaza query failed for '{0}'", query);
            }

            return results;
        }

        private RomHackSearchResult TryResolveRomhackPlazaDetailPage(string detailUrl, string fallbackTitle, string platformSlug)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(detailUrl) ||
                    !detailUrl.Contains("romhackplaza.org", StringComparison.OrdinalIgnoreCase))
                {
                    return null;
                }

                var detailResponse = _httpClient.Get(new HttpRequest(detailUrl));
                if (detailResponse == null || detailResponse.StatusCode != HttpStatusCode.OK || string.IsNullOrWhiteSpace(detailResponse.Content))
                {
                    return null;
                }

                var html = detailResponse.Content;
                var plainText = CleanHtmlMultiline(html);

                var baseRomMatch = BaseRomLabelRegex.Match(plainText);
                var baseGameTitle = baseRomMatch.Success ? baseRomMatch.Groups["val"].Value.Trim() : null;
                var crcMatch = Crc32Regex.Match(plainText);
                var md5Match = Md5Regex.Match(plainText);
                var sha1Match = Sha1Regex.Match(plainText);
                var platformMatch = PlatformLabelRegex.Match(plainText);

                var downloadLinks = new List<(string Url, string Format, int Priority)>();
                foreach (Match link in AnchorTagRegex.Matches(html))
                {
                    var href = WebUtility.HtmlDecode(link.Groups["url"].Value).Trim();
                    if (string.IsNullOrWhiteSpace(href) || href.StartsWith("#", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    var resolvedUrl = ResolveAbsoluteUrl(detailUrl, href);
                    if (string.IsNullOrWhiteSpace(resolvedUrl))
                    {
                        continue;
                    }

                    var linkText = CleanHtmlText(link.Groups["text"].Value);
                    var format = DetectPatchFormatFromUrlOrText(resolvedUrl, linkText);
                    var isDownloadEndpoint = IsDirectPatchOrArchiveUrl(resolvedUrl) ||
                                             resolvedUrl.Contains("/download", StringComparison.OrdinalIgnoreCase) ||
                                             (linkText.Contains("download", StringComparison.OrdinalIgnoreCase) &&
                                              !resolvedUrl.Equals(detailUrl, StringComparison.OrdinalIgnoreCase));

                    if (!isDownloadEndpoint)
                    {
                        continue;
                    }

                    downloadLinks.Add((resolvedUrl, format, GetFormatPriorityScore(format)));
                }

                var bestLink = downloadLinks
                    .OrderByDescending(l => l.Priority)
                    .FirstOrDefault();

                var hasDirect = !string.IsNullOrWhiteSpace(bestLink.Url);

                return new RomHackSearchResult
                {
                    Title = fallbackTitle ?? detailUrl,
                    PlatformSlug = platformSlug,
                    PlatformHint = platformMatch.Success ? platformMatch.Groups["val"].Value.Trim() : null,
                    BaseGameTitle = baseGameTitle,
                    BaseRomCrc32 = crcMatch.Success ? crcMatch.Groups["hex"].Value.ToLowerInvariant() : null,
                    BaseRomMd5 = md5Match.Success ? md5Match.Groups["hex"].Value.ToLowerInvariant() : null,
                    BaseRomSha1 = sha1Match.Success ? sha1Match.Groups["hex"].Value.ToLowerInvariant() : null,
                    SourceName = "Romhack Plaza",
                    DownloadUrl = hasDirect ? bestLink.Url : detailUrl,
                    PageUrl = detailUrl,
                    PatchFormat = hasDirect ? bestLink.Format : "Patch",
                    HasDirectDownload = hasDirect,
                    RelevanceScore = ComputeRelevanceScore(fallbackTitle ?? string.Empty, fallbackTitle ?? string.Empty)
                };
            }
            catch (Exception ex)
            {
                _logger.Debug(ex, "Unable to parse Romhack Plaza detail page '{0}'", detailUrl);
                return null;
            }
        }

        private List<RomHackSearchResult> QueryInternetArchivePatches(string query, string platformSlug)
        {
            var results = new List<RomHackSearchResult>();
            try
            {
                var lucene = $"({query}) AND (romhack OR \"rom hack\" OR \"ips patch\" OR \"bps patch\" OR xdelta OR translation OR \"english patch\" OR homebrew) AND mediatype:(software OR data) -mediatype:texts";
                var url = $"https://archive.org/advancedsearch.php?q={Uri.EscapeDataString(lucene)}&fl[]=identifier,title&rows=15&page=1&output=json";
                var response = _httpClient.Get(BuildHttpRequest(url, HttpAccept.Json));
                if (response == null || response.StatusCode != HttpStatusCode.OK || string.IsNullOrWhiteSpace(response.Content))
                {
                    return results;
                }

                using var doc = JsonDocument.Parse(response.Content);
                if (!doc.RootElement.TryGetProperty("response", out var resp) ||
                    !resp.TryGetProperty("docs", out var docs))
                {
                    return results;
                }

                var items = new List<(string Id, string Title, int Score)>();
                foreach (var item in docs.EnumerateArray())
                {
                    var id = item.TryGetProperty("identifier", out var idProp) ? idProp.GetString() : null;
                    var title = item.TryGetProperty("title", out var titleProp) ? titleProp.GetString() : id;
                    if (string.IsNullOrWhiteSpace(id) ||
                        id.StartsWith("isbn_", StringComparison.OrdinalIgnoreCase) ||
                        id.StartsWith("cia-readingroom", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    items.Add((id, title ?? id, ComputeRelevanceScore(query, title ?? id)));
                }

                var orderedItems = items.OrderByDescending(i => i.Score).ToList();
                for (var idx = 0; idx < orderedItems.Count; idx++)
                {
                    var (id, title, itemScore) = orderedItems[idx];
                    var addedDirect = false;

                    if (idx < 5)
                    {
                        addedDirect = TryAppendArchivePatchFiles(id, title, query, platformSlug, results);
                    }

                    if (!addedDirect && itemScore >= 40)
                    {
                        var normalizedTargetPlatform = PlatformCompatibilityValidator.NormalizePlatformSlug(platformSlug, platformSlug);
                        results.Add(new RomHackSearchResult
                        {
                            Title = title,
                            PlatformSlug = platformSlug,
                            PlatformHint = ExtractPlatformHint($"{id} {title}", normalizedTargetPlatform),
                            BaseGameTitle = query,
                            SourceName = "Internet Archive (ROMhacking/Community)",
                            DownloadUrl = $"https://archive.org/download/{id}",
                            PageUrl = $"https://archive.org/details/{id}",
                            PatchFormat = "Archive",
                            HasDirectDownload = false,
                            RelevanceScore = itemScore,
                            IsHomebrew = title.Contains("homebrew", StringComparison.OrdinalIgnoreCase)
                        });
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.Debug(ex, "Internet Archive patch query failed for '{0}'", query);
            }

            return results;
        }

        private List<RomHackSearchResult> QueryRomhackingNetArchive(string query, string platformSlug, bool includeHomebrew)
        {
            var results = new List<RomHackSearchResult>();
            try
            {
                // ROMHacking.net entered read-only archive mode in Aug 2024 and blocks automated HTTP requests (403).
                // Query the public Internet Archive RHDN mirrors strictly for hacks, translations, homebrew, and utilities (never retail).
                var lucene = $"({query}) AND (title:(\"romhacking.net\" OR \"romhacking\" OR \"rhdn\") OR identifier:(romhacking*)) AND (hack OR translation OR patch OR homebrew OR utility OR utilities) AND mediatype:(software OR data) -mediatype:texts";
                var url = $"https://archive.org/advancedsearch.php?q={Uri.EscapeDataString(lucene)}&fl[]=identifier,title&rows=10&page=1&output=json";
                var response = _httpClient.Get(BuildHttpRequest(url, HttpAccept.Json));
                if (response != null && response.StatusCode == HttpStatusCode.OK && !string.IsNullOrWhiteSpace(response.Content))
                {
                    using var doc = JsonDocument.Parse(response.Content);
                    if (doc.RootElement.TryGetProperty("response", out var resp) &&
                        resp.TryGetProperty("docs", out var docs))
                    {
                        var items = new List<(string Id, string Title, int Score)>();
                        foreach (var item in docs.EnumerateArray())
                        {
                            var id = item.TryGetProperty("identifier", out var idProp) ? idProp.GetString() : null;
                            var title = item.TryGetProperty("title", out var titleProp) ? titleProp.GetString() : id;
                            if (string.IsNullOrWhiteSpace(id) ||
                                id.StartsWith("isbn_", StringComparison.OrdinalIgnoreCase) ||
                                id.StartsWith("cia-readingroom", StringComparison.OrdinalIgnoreCase))
                            {
                                continue;
                            }

                            var combined = $"{id} {title}";
                            if (!combined.Contains("romhacking", StringComparison.OrdinalIgnoreCase) &&
                                !combined.Contains("rhdn", StringComparison.OrdinalIgnoreCase))
                            {
                                continue;
                            }

                            items.Add((id, title ?? id, ComputeRelevanceScore(query, title ?? id)));
                        }

                        var orderedItems = items.OrderByDescending(i => i.Score).ToList();
                        for (var idx = 0; idx < orderedItems.Count; idx++)
                        {
                            var (id, title, itemScore) = orderedItems[idx];
                            var addedDirect = false;

                            if (idx < 4)
                            {
                                addedDirect = TryAppendArchivePatchFiles(
                                    id,
                                    title,
                                    query,
                                    platformSlug,
                                    results,
                                    sourceName: "ROMhacking.net (Archive)");
                            }

                            if (!addedDirect && itemScore >= 40)
                            {
                                var normalizedTargetPlatform = PlatformCompatibilityValidator.NormalizePlatformSlug(platformSlug, platformSlug);
                                results.Add(new RomHackSearchResult
                                {
                                    Title = title,
                                    PlatformSlug = platformSlug,
                                    PlatformHint = ExtractPlatformHint($"{id} {title}", normalizedTargetPlatform),
                                    BaseGameTitle = query,
                                    SourceName = "ROMhacking.net (Archive)",
                                    DownloadUrl = $"https://archive.org/download/{id}",
                                    PageUrl = $"https://archive.org/details/{id}",
                                    PatchFormat = "Archive",
                                    HasDirectDownload = false,
                                    RelevanceScore = itemScore,
                                    IsHomebrew = title.Contains("homebrew", StringComparison.OrdinalIgnoreCase)
                                });
                            }
                        }
                    }
                }

                if (includeHomebrew)
                {
                    var normalizedPlatform = PlatformCompatibilityValidator.NormalizePlatformSlug(platformSlug, platformSlug);
                    var homebrewArchives = new List<string> { "romhacking.net-homebrew-dump" };
                    if (string.Equals(normalizedPlatform, "nes", StringComparison.OrdinalIgnoreCase))
                    {
                        homebrewArchives.Add("nes-romhacking.net-homebrew");
                    }
                    else if (string.Equals(normalizedPlatform, "fds", StringComparison.OrdinalIgnoreCase))
                    {
                        homebrewArchives.Add("fds-romhacking.net-homebrew");
                    }

                    foreach (var archiveId in homebrewArchives)
                    {
                        TryAppendArchivePatchFiles(
                            archiveId,
                            "ROMHacking.net Homebrew Archive",
                            query,
                            platformSlug,
                            results,
                            sourceName: "ROMhacking.net (Archive)",
                            forceHomebrew: true);
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.Debug(ex, "ROMHacking.net archive query failed for '{0}'", query);
            }

            return results;
        }

        private bool TryAppendArchivePatchFiles(
            string identifier,
            string itemTitle,
            string query,
            string platformSlug,
            List<RomHackSearchResult> results,
            string sourceName = "Internet Archive (ROMhacking/Community)",
            bool forceHomebrew = false)
        {
            try
            {
                var metadataUrl = $"https://archive.org/metadata/{Uri.EscapeDataString(identifier)}";
                var metaResponse = _httpClient.Get(BuildHttpRequest(metadataUrl, HttpAccept.Json));
                if (metaResponse == null || metaResponse.StatusCode != HttpStatusCode.OK || string.IsNullOrWhiteSpace(metaResponse.Content))
                {
                    return false;
                }

                using var metaDoc = JsonDocument.Parse(metaResponse.Content);
                if (!metaDoc.RootElement.TryGetProperty("files", out var files) || files.ValueKind != JsonValueKind.Array)
                {
                    return false;
                }

                var candidates = new List<(string Name, string Format, long? Size, int Score)>();
                foreach (var file in files.EnumerateArray())
                {
                    var name = file.TryGetProperty("name", out var nameProp) ? nameProp.GetString() : null;
                    if (string.IsNullOrWhiteSpace(name) || IsIgnoredArchiveMetadataFile(name))
                    {
                        continue;
                    }

                    var ext = Path.GetExtension(name);
                    if (!PatchAndArchiveExtensions.Contains(ext))
                    {
                        continue;
                    }

                    long? size = null;
                    if (file.TryGetProperty("size", out var sizeProp))
                    {
                        if (sizeProp.ValueKind == JsonValueKind.Number && sizeProp.TryGetInt64(out var numSize))
                        {
                            size = numSize;
                        }
                        else if (sizeProp.ValueKind == JsonValueKind.String && long.TryParse(sizeProp.GetString(), out var strSize))
                        {
                            size = strSize;
                        }
                    }

                    if (size.HasValue && size.Value > MaxAutoPatchDownloadBytes)
                    {
                        continue;
                    }

                    var format = ext.TrimStart('.').ToUpperInvariant();
                    var score = ComputeRelevanceScore(query, $"{itemTitle} {Path.GetFileNameWithoutExtension(name)}");
                    candidates.Add((name, format, size, score));
                }

                var selected = candidates
                    .Where(c => c.Score >= 40)
                    .OrderByDescending(c => c.Score)
                    .ThenByDescending(c => GetFormatPriorityScore(c.Format))
                    .Take(2)
                    .ToList();

                if (!selected.Any())
                {
                    return false;
                }

                var normalizedTargetPlatform = PlatformCompatibilityValidator.NormalizePlatformSlug(platformSlug, platformSlug);
                foreach (var file in selected)
                {
                    var encodedPath = string.Join("/", file.Name.Split('/').Select(Uri.EscapeDataString));
                    var displayName = Path.GetFileNameWithoutExtension(file.Name);

                    results.Add(new RomHackSearchResult
                    {
                        Title = string.IsNullOrWhiteSpace(displayName) ? itemTitle : displayName,
                        PlatformSlug = platformSlug,
                        PlatformHint = ExtractPlatformHint($"{identifier} {itemTitle} {file.Name}", normalizedTargetPlatform),
                        BaseGameTitle = query,
                        SourceName = sourceName,
                        DownloadUrl = $"https://archive.org/download/{identifier}/{encodedPath}",
                        PageUrl = $"https://archive.org/details/{identifier}",
                        PatchFormat = file.Format,
                        HasDirectDownload = true,
                        FileSize = file.Size,
                        RelevanceScore = file.Score,
                        IsHomebrew = forceHomebrew || itemTitle.Contains("homebrew", StringComparison.OrdinalIgnoreCase)
                    });
                }

                return true;
            }
            catch (Exception ex)
            {
                _logger.Debug(ex, "Unable to inspect Internet Archive metadata for item '{0}'", identifier);
                return false;
            }
        }

        private List<RomHackSearchResult> QueryGitHubPatches(string query, string platformSlug)
        {
            var results = new List<RomHackSearchResult>();
            if (IsGitHubRateLimited())
            {
                return results;
            }

            try
            {
                var q = string.IsNullOrWhiteSpace(platformSlug)
                    ? $"\"{query}\" (romhack OR \"rom hack\" OR translation OR \"english patch\" OR \"ips patch\" OR \"bps patch\" OR xdelta)"
                    : $"\"{query}\" {platformSlug} (romhack OR \"rom hack\" OR translation OR ips OR bps OR xdelta)";
                var url = $"https://api.github.com/search/repositories?q={Uri.EscapeDataString(q)}&per_page=5";
                var request = new HttpRequest(url, HttpAccept.Json)
                {
                    SuppressHttpError = true
                };
                request.Headers.Add("User-Agent", "Controllarr");
                AttachGitHubAuthHeader(request);

                var response = _httpClient.Get(request);
                RecordGitHubRateLimitIfNeeded(response);
                if (response == null || response.StatusCode != HttpStatusCode.OK || string.IsNullOrWhiteSpace(response.Content))
                {
                    return results;
                }

                using var doc = JsonDocument.Parse(response.Content);
                if (!doc.RootElement.TryGetProperty("items", out var items))
                {
                    return results;
                }

                foreach (var repo in items.EnumerateArray().Take(3))
                {
                    var fullName = repo.TryGetProperty("full_name", out var nameProp) ? nameProp.GetString() : null;
                    var htmlUrl = repo.TryGetProperty("html_url", out var urlProp) ? urlProp.GetString() : null;
                    if (string.IsNullOrWhiteSpace(fullName) || string.IsNullOrWhiteSpace(htmlUrl))
                    {
                        continue;
                    }

                    var description = repo.TryGetProperty("description", out var descProp) ? descProp.GetString() : null;
                    if (ComputeRelevanceScore(query, $"{fullName} {description}") < 30)
                    {
                        continue;
                    }

                    var releaseUrl = $"https://api.github.com/repos/{fullName}/releases/latest";
                    var relRequest = new HttpRequest(releaseUrl, HttpAccept.Json)
                    {
                        SuppressHttpError = true
                    };
                    relRequest.Headers.Add("User-Agent", "Controllarr");
                    AttachGitHubAuthHeader(relRequest);

                    var relResponse = _httpClient.Get(relRequest);
                    RecordGitHubRateLimitIfNeeded(relResponse);
                    if (relResponse == null || relResponse.StatusCode != HttpStatusCode.OK || string.IsNullOrWhiteSpace(relResponse.Content))
                    {
                        continue;
                    }

                    using var relDoc = JsonDocument.Parse(relResponse.Content);
                    if (!relDoc.RootElement.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array)
                    {
                        continue;
                    }

                    var patchAssets = new List<(string Name, string Url, string Format, long? Size)>();
                    foreach (var asset in assets.EnumerateArray())
                    {
                        var assetName = asset.TryGetProperty("name", out var assetNameProp) ? assetNameProp.GetString() : null;
                        var downloadUrl = asset.TryGetProperty("browser_download_url", out var dlProp) ? dlProp.GetString() : null;
                        if (string.IsNullOrWhiteSpace(assetName) || string.IsNullOrWhiteSpace(downloadUrl))
                        {
                            continue;
                        }

                        var ext = Path.GetExtension(assetName);
                        if (!PatchAndArchiveExtensions.Contains(ext))
                        {
                            continue;
                        }

                        long? size = asset.TryGetProperty("size", out var sizeProp) && sizeProp.TryGetInt64(out var parsedSize)
                            ? parsedSize
                            : null;

                        patchAssets.Add((assetName, downloadUrl, ext.TrimStart('.').ToUpperInvariant(), size));
                    }

                    foreach (var asset in patchAssets.OrderByDescending(a => GetFormatPriorityScore(a.Format)).Take(2))
                    {
                        var title = Path.GetFileNameWithoutExtension(asset.Name);
                        results.Add(new RomHackSearchResult
                        {
                            Title = string.IsNullOrWhiteSpace(title) ? fullName : title,
                            PlatformSlug = platformSlug,
                            BaseGameTitle = query,
                            SourceName = "GitHub Releases",
                            DownloadUrl = asset.Url,
                            PageUrl = htmlUrl,
                            PatchFormat = asset.Format,
                            HasDirectDownload = true,
                            FileSize = asset.Size,
                            RelevanceScore = ComputeRelevanceScore(query, $"{fullName} {asset.Name}"),
                            IsHomebrew = false
                        });
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.Debug(ex, "GitHub release patch query failed for '{0}'", query);
            }

            return results;
        }

        private List<RomHackSearchResult> QueryGitHubHomebrew(string query, string platformSlug)
        {
            var results = new List<RomHackSearchResult>();
            if (IsGitHubRateLimited())
            {
                return results;
            }

            try
            {
                var q = $"{query} homebrew rom";
                var url = $"https://api.github.com/search/repositories?q={Uri.EscapeDataString(q)}&per_page=10";
                var request = new HttpRequest(url, HttpAccept.Json)
                {
                    SuppressHttpError = true
                };
                request.Headers.Add("User-Agent", "Controllarr");
                AttachGitHubAuthHeader(request);

                var response = _httpClient.Get(request);
                RecordGitHubRateLimitIfNeeded(response);
                if (response == null || response.StatusCode != HttpStatusCode.OK || string.IsNullOrWhiteSpace(response.Content))
                {
                    return results;
                }

                using var doc = JsonDocument.Parse(response.Content);
                if (doc.RootElement.TryGetProperty("items", out var items))
                {
                    foreach (var repo in items.EnumerateArray())
                    {
                        var fullName = repo.TryGetProperty("full_name", out var nameProp) ? nameProp.GetString() : null;
                        var htmlUrl = repo.TryGetProperty("html_url", out var urlProp) ? urlProp.GetString() : null;
                        if (string.IsNullOrWhiteSpace(fullName) || string.IsNullOrWhiteSpace(htmlUrl))
                        {
                            continue;
                        }

                        results.Add(new RomHackSearchResult
                        {
                            Title = fullName,
                            PlatformSlug = platformSlug,
                            BaseGameTitle = query,
                            SourceName = "GitHub Homebrew",
                            DownloadUrl = htmlUrl,
                            PageUrl = htmlUrl,
                            PatchFormat = "Homebrew",
                            HasDirectDownload = false,
                            RelevanceScore = ComputeRelevanceScore(query, fullName),
                            IsHomebrew = true
                        });
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.Debug(ex, "GitHub homebrew query failed for '{0}'", query);
            }

            return results;
        }

        private static bool IsValidRomhackPlazaCandidateUrl(string url)
        {
            if (string.IsNullOrWhiteSpace(url) ||
                !Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
                !uri.Host.Contains("romhackplaza.org", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            var path = uri.AbsolutePath.Trim('/');
            if (string.IsNullOrWhiteSpace(path))
            {
                return false;
            }

            var segments = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (segments.Length < 2)
            {
                return false;
            }

            var lower = url.ToLowerInvariant();
            string[] ignoredSegments =
            {
                "/?s=", "/category/", "/tag/", "/author/", "/page/",
                "/news/", "/database", "/queue", "/guides/", "/tools/", "/community/",
                "/forum/", "/blog/", "/faq", "/login", "/register", "/account", "/discord",
                "/wp-login", "/wp-admin", "/feed", "#", "/about", "/contact", "/submit", "/privacy", "/terms"
            };

            return !ignoredSegments.Any(seg => lower.Contains(seg, StringComparison.Ordinal));
        }

        private static bool IsHtmlDetailPageUrl(string url)
        {
            return !string.IsNullOrWhiteSpace(url) &&
                   !IsDirectPatchOrArchiveUrl(url) &&
                   url.Contains("romhackplaza.org", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsDirectPatchOrArchiveUrl(string url)
        {
            if (string.IsNullOrWhiteSpace(url))
            {
                return false;
            }

            var pathOnly = url.Split('?')[0];
            var ext = Path.GetExtension(pathOnly);
            return !string.IsNullOrWhiteSpace(ext) && PatchAndArchiveExtensions.Contains(ext);
        }

        internal static void ResetGitHubRateLimitForTests()
        {
            lock (GitHubRateLimitLock)
            {
                _gitHubRateLimitedUntilUtc = DateTime.MinValue;
            }
        }

        private void AttachGitHubAuthHeader(HttpRequest request)
        {
            if (request == null)
            {
                return;
            }

            var token = _configService?.GitHubToken;
            if (string.IsNullOrWhiteSpace(token))
            {
                token = Environment.GetEnvironmentVariable("CONTROLLARR_GITHUB_TOKEN");
            }

            if (!string.IsNullOrWhiteSpace(token))
            {
                request.Headers.Add("Authorization", $"Bearer {token.Trim()}");
            }
        }

        private static bool IsGitHubRateLimited()
        {
            lock (GitHubRateLimitLock)
            {
                return DateTime.UtcNow < _gitHubRateLimitedUntilUtc;
            }
        }

        private void RecordGitHubRateLimitIfNeeded(HttpResponse response)
        {
            if (response == null ||
                (response.StatusCode != HttpStatusCode.Forbidden && (int)response.StatusCode != 429))
            {
                return;
            }

            var resetUtc = DateTime.UtcNow.AddMinutes(15);
            var resetHeader = response.Headers?.GetSingleValue("X-RateLimit-Reset");
            if (!string.IsNullOrWhiteSpace(resetHeader) &&
                long.TryParse(resetHeader, out var unixSeconds))
            {
                var parsedReset = DateTimeOffset.FromUnixTimeSeconds(unixSeconds).UtcDateTime;
                if (parsedReset > DateTime.UtcNow)
                {
                    resetUtc = parsedReset;
                }
            }

            lock (GitHubRateLimitLock)
            {
                if (resetUtc > _gitHubRateLimitedUntilUtc)
                {
                    _gitHubRateLimitedUntilUtc = resetUtc;
                    _logger?.Info("GitHub API rate limit reached (HTTP {0}); pausing GitHub patch/homebrew queries until {1:O}.", (int)response.StatusCode, resetUtc);
                }
            }
        }
    }
}
