using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading.Tasks;
using Controllarr.Common.Http;
using Controllarr.Core.Configuration;
using Controllarr.Core.Dat;
using Controllarr.Core.Localization;
using Controllarr.Core.MediaFiles;
using Controllarr.Core.MediaFiles.Disc;
using Controllarr.Core.MediaFiles.Intake;
using Controllarr.Core.Parser;
using Controllarr.Core.Parser.Model;
using FluentValidation.Results;
using Newtonsoft.Json;
using NLog;

namespace Controllarr.Core.Indexers.InternetArchive
{
    public class InternetArchiveIndexer : HttpIndexerBase<InternetArchiveIndexerSettings>
    {
        private const int MaxMetadataCacheEntries = 32;
        private static readonly TimeSpan MetadataCacheTtl = TimeSpan.FromMinutes(30);
        private static readonly ConcurrentDictionary<string, (DateTime ExpiresAtUtc, HttpResponse Response)> MetadataResponseCache =
            new ConcurrentDictionary<string, (DateTime, HttpResponse)>(StringComparer.OrdinalIgnoreCase);

        internal static void ClearMetadataCache()
        {
            MetadataResponseCache.Clear();
        }

        public override string Name => "InternetArchive";

        public override DownloadProtocol Protocol => DownloadProtocol.Http;
        public override bool SupportsRss => false;
        public override bool SupportsSearch => true;
        public override TimeSpan RateLimit => TimeSpan.FromMilliseconds(250);

        public override IEnumerable<FailDownloads> DefaultFailDownloads =>
            [FailDownloads.Executables, FailDownloads.PotentiallyDangerous, FailDownloads.UserDefinedExtensions];

        private readonly IDatCacheService _datCacheService;

        public InternetArchiveIndexer(
            IHttpClient httpClient,
            IIndexerStatusService indexerStatusService,
            IConfigService configService,
            IParsingService parsingService,
            Logger logger,
            ILocalizationService localizationService,
            IDatCacheService datCacheService = null)
            : base(httpClient, indexerStatusService, configService, parsingService, logger, localizationService)
        {
            _datCacheService = datCacheService;
        }

        public override IIndexerRequestGenerator GetRequestGenerator()
        {
            return new InternetArchiveRequestGenerator { Settings = Settings };
        }

        public override IParseIndexerResponse GetParser()
        {
            return new InternetArchiveParser(Settings, _datCacheService);
        }

        protected override async Task<IndexerResponse> FetchIndexerResponse(IndexerRequest request)
        {
            var rawUrl = request?.Url?.ToString();
            var cacheKey = TryGetMetadataFilesCacheKey(rawUrl);
            var now = DateTime.UtcNow;

            if (cacheKey != null &&
                MetadataResponseCache.TryGetValue(cacheKey, out var cached) &&
                cached.ExpiresAtUtc > now)
            {
                _logger.Trace("Serving Internet Archive metadata manifest from cache for {0}", cacheKey);
                return new IndexerResponse(request, cached.Response);
            }

            var response = await base.FetchIndexerResponse(request);

            if (cacheKey != null &&
                response?.HttpResponse != null &&
                response.HttpResponse.StatusCode == HttpStatusCode.OK &&
                !string.IsNullOrWhiteSpace(response.Content))
            {
                if (MetadataResponseCache.Count >= MaxMetadataCacheEntries)
                {
                    foreach (var key in MetadataResponseCache.Where(kv => kv.Value.ExpiresAtUtc <= now).Select(kv => kv.Key).ToList())
                    {
                        MetadataResponseCache.TryRemove(key, out _);
                    }

                    if (MetadataResponseCache.Count >= MaxMetadataCacheEntries)
                    {
                        var oldestKey = MetadataResponseCache.OrderBy(kv => kv.Value.ExpiresAtUtc).Select(kv => kv.Key).FirstOrDefault();
                        if (oldestKey != null)
                        {
                            MetadataResponseCache.TryRemove(oldestKey, out _);
                        }
                    }
                }

                MetadataResponseCache[cacheKey] = (now.Add(MetadataCacheTtl), response.HttpResponse);
            }

            return response;
        }

        private static string TryGetMetadataFilesCacheKey(string url)
        {
            if (string.IsNullOrWhiteSpace(url) ||
                !url.Contains("/metadata/", StringComparison.OrdinalIgnoreCase) ||
                !url.Contains("/files", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            var cutIdx = url.IndexOfAny(new[] { '?', '#' });
            return cutIdx >= 0 ? url[..cutIdx] : url;
        }

        protected override async Task<IList<ReleaseInfo>> FetchPage(IndexerRequest request, IParseIndexerResponse parser)
        {
            var releases = await base.FetchPage(request, parser);
            var requestUrl = request?.Url?.ToString();

            if (string.IsNullOrWhiteSpace(requestUrl) ||
                !requestUrl.Contains("/advancedsearch.php", StringComparison.OrdinalIgnoreCase) ||
                releases == null ||
                releases.Count == 0)
            {
                return releases;
            }

            var isCollectionSearch = requestUrl.Contains("_collection=true", StringComparison.OrdinalIgnoreCase);
            var searchTerm = ExtractFragmentParam(requestUrl, "_searchTerm");
            var platformSlug = ExtractFragmentParam(requestUrl, "_platform");
            var platformName = ExtractFragmentParam(requestUrl, "_platformName");
            var baseUrl = Settings?.BaseUrl?.TrimEnd('/') ?? "https://archive.org";
            var filtered = new List<ReleaseInfo>(releases.Count);
            var inspected = 0;

            foreach (var release in releases)
            {
                if (release == null)
                {
                    continue;
                }

                if (inspected >= 10 ||
                    string.IsNullOrWhiteSpace(release.DownloadUrl) ||
                    !release.DownloadUrl.Contains("/compress/", StringComparison.OrdinalIgnoreCase))
                {
                    filtered.Add(release);
                    continue;
                }

                inspected++;
                var identifier = InternetArchiveIndexerSettings.ExtractIdentifier(release.DownloadUrl);
                if (string.IsNullOrWhiteSpace(identifier))
                {
                    filtered.Add(release);
                    continue;
                }

                try
                {
                    var manifestUrl = $"{baseUrl}/metadata/{Uri.EscapeDataString(identifier)}/files";
                    var manifestRequest = new IndexerRequest(new HttpRequest(manifestUrl, HttpAccept.Json));
                    var manifestResponse = await FetchIndexerResponse(manifestRequest);

                    if (manifestResponse?.HttpResponse?.StatusCode != HttpStatusCode.OK ||
                        string.IsNullOrWhiteSpace(manifestResponse.Content))
                    {
                        filtered.Add(release);
                        continue;
                    }

                    var parsed = JsonConvert.DeserializeObject<InternetArchiveMetadataResponse>(manifestResponse.Content);
                    var files = parsed?.Result;
                    if (files == null || files.Count == 0)
                    {
                        filtered.Add(release);
                        continue;
                    }

                    var candidateArchives = new List<(InternetArchiveFileItem File, long Size, bool IsDatVerified, bool MatchesTerm)>();
                    var compatiblePayloadFiles = new List<(InternetArchiveFileItem File, long Size, bool IsDatVerified)>();
                    var hasAnyPayloadFile = false;
                    var hasAnyCompatibleFile = false;
                    var hasDiscSheet = files.Any(f =>
                        !string.IsNullOrWhiteSpace(f?.Name) &&
                        !f.IsPrivate() &&
                        DiscSheetHelper.IsDiscSheetExtension(Path.GetExtension(f.Name)));
                    var looseTrackCount = files.Count(f =>
                        !string.IsNullOrWhiteSpace(f?.Name) &&
                        !f.IsPrivate() &&
                        InternetArchiveParser.LooseDiscTrackExtensions.Contains(Path.GetExtension(f.Name)));

                    foreach (var file in files)
                    {
                        if (string.IsNullOrWhiteSpace(file?.Name) || file.IsPrivate())
                        {
                            continue;
                        }

                        var ext = Path.GetExtension(file.Name);
                        if (file.Name.EndsWith("_jp2.zip", StringComparison.OrdinalIgnoreCase) ||
                            file.Name.EndsWith("_images.zip", StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }

                        var isDiscSheet = DiscSheetHelper.IsDiscSheetExtension(ext);
                        var isNonRomExt = string.IsNullOrWhiteSpace(ext) ||
                                          (!isDiscSheet && InternetArchiveParser.IgnoredArchiveExtensions.Contains(ext));
                        if (isNonRomExt)
                        {
                            continue;
                        }

                        hasAnyPayloadFile = true;

                        if (isDiscSheet)
                        {
                            // Keep /compress/ rather than resolving directly to a standalone disc sheet.
                            hasAnyCompatibleFile = true;
                            continue;
                        }

                        var compatible = string.IsNullOrWhiteSpace(platformSlug) ||
                                         PlatformCompatibilityValidator.IsCompatible(file.Name, platformSlug, platformName, file.Format, identifier);

                        if (!compatible)
                        {
                            continue;
                        }

                        hasAnyCompatibleFile = true;

                        var isArchive = ext.Equals(".zip", StringComparison.OrdinalIgnoreCase) ||
                                        ext.Equals(".7z", StringComparison.OrdinalIgnoreCase) ||
                                        ext.Equals(".rar", StringComparison.OrdinalIgnoreCase);

                        if (isCollectionSearch)
                        {
                            if (isArchive)
                            {
                                var fileSize = long.TryParse(file.Size, out var parsedSize) ? parsedSize : 0;
                                candidateArchives.Add((file, fileSize, false, true));
                            }

                            continue;
                        }

                        var isEligibleDirectFile = isArchive ||
                                                   ArchiveIntakeExtractor.IsExtractableArchiveFile(file.Name) ||
                                                   MediaFileExtensions.RomExtensions.Contains(ext);
                        if (!isEligibleDirectFile)
                        {
                            continue;
                        }

                        var singleSize = long.TryParse(file.Size, out var parsedSingleSize) ? parsedSingleSize : 0;
                        if (singleSize > 0 && singleSize < 1024)
                        {
                            continue;
                        }

                        if (InternetArchiveParser.LooseDiscTrackExtensions.Contains(ext) &&
                            (hasDiscSheet || looseTrackCount > 1 || InternetArchiveParser.IsLooseDiscTrackFileName(file.Name)))
                        {
                            // Keep /compress/ so loose disc tracks remain bundled with their disc sheet/tracks.
                            continue;
                        }

                        var isCompressed = InternetArchiveParser.CompressedArchiveExtensions.Contains(ext);
                        var isDatVerified = _datCacheService != null &&
                                            !isCompressed &&
                                            InternetArchiveParser.MatchesDatCache(_datCacheService, file.Sha1, file.Crc32, file.Md5);

                        compatiblePayloadFiles.Add((file, singleSize, isDatVerified));

                        var fileNameOnly = Path.GetFileName(file.Name);
                        var matchesTerm = string.IsNullOrWhiteSpace(searchTerm) ||
                                          InternetArchiveParser.MatchesSearchTerm(fileNameOnly, file.Name, searchTerm);
                        if (!matchesTerm)
                        {
                            continue;
                        }

                        candidateArchives.Add((file, singleSize, isDatVerified, true));
                    }

                    if (!string.IsNullOrWhiteSpace(platformSlug) && !hasAnyCompatibleFile && (isCollectionSearch || hasAnyPayloadFile))
                    {
                        _logger.Debug("Skipping Internet Archive item '{0}' ({1}): manifest contains no files compatible with '{2}'.", release.Title, identifier, platformSlug);
                        continue;
                    }

                    var bestArchive = isCollectionSearch
                        ? candidateArchives.OrderByDescending(c => c.Size).FirstOrDefault()
                        : candidateArchives
                            .OrderByDescending(c => c.IsDatVerified)
                            .ThenByDescending(c => c.Size > 0)
                            .ThenBy(c => c.Size)
                            .FirstOrDefault();

                    if (bestArchive.File == null && !isCollectionSearch && compatiblePayloadFiles.Count == 1)
                    {
                        var soleFile = compatiblePayloadFiles[0];
                        bestArchive = (soleFile.File, soleFile.Size, soleFile.IsDatVerified, false);
                    }

                    if (bestArchive.File != null)
                    {
                        var encodedPath = string.Join("/", bestArchive.File.Name.Split('/').Select(Uri.EscapeDataString));
                        release.DownloadUrl = $"{baseUrl}/download/{Uri.EscapeDataString(identifier)}/{encodedPath}";
                        if (bestArchive.Size > 0)
                        {
                            release.Size = bestArchive.Size;
                        }

                        if (bestArchive.IsDatVerified)
                        {
                            release.IsDatVerifiedHash = true;
                        }

                        var bestExt = Path.GetExtension(bestArchive.File.Name);
                        var isBestCompressed = !string.IsNullOrWhiteSpace(bestExt) &&
                                               InternetArchiveParser.CompressedArchiveExtensions.Contains(bestExt);
                        if (!isCollectionSearch && !isBestCompressed)
                        {
                            release.ManifestSha1 = bestArchive.File.Sha1;
                            release.ManifestCrc32 = bestArchive.File.Crc32;
                            release.ManifestMd5 = bestArchive.File.Md5;
                            if (string.IsNullOrWhiteSpace(release.Origin))
                            {
                                release.Origin = bestArchive.File.Name;
                            }
                        }

                        _logger.Debug("Resolved Internet Archive item '{0}' to direct file '{1}' (bypassing /compress/).", identifier, bestArchive.File.Name);
                    }
                }
                catch (Exception ex)
                {
                    _logger.Debug(ex, "Unable to inspect Internet Archive collection manifest for '{0}'; keeping /compress/ URL.", identifier);
                }

                filtered.Add(release);
            }

            return filtered;
        }

        private static string ExtractFragmentParam(string url, string paramName)
        {
            var token = $"{paramName}=";
            var idx = url.IndexOf(token, StringComparison.OrdinalIgnoreCase);
            if (idx < 0)
            {
                return null;
            }

            var start = idx + token.Length;
            var end = url.IndexOfAny(new[] { '&', '#' }, start);
            var raw = end >= 0 ? url[start..end] : url[start..];
            return Uri.UnescapeDataString(raw);
        }

        protected override async Task<ValidationFailure> TestConnection()
        {
            try
            {
                var baseUrl = Settings?.BaseUrl?.TrimEnd('/') ?? "https://archive.org";
                var primaryIds = Settings?.PrimaryArchiveUrls?
                    .Select(InternetArchiveIndexerSettings.ExtractIdentifier)
                    .Where(id => !string.IsNullOrWhiteSpace(id))
                    .ToList();

                HttpRequest request;
                if (primaryIds != null && primaryIds.Any())
                {
                    request = new HttpRequest($"{baseUrl}/metadata/{primaryIds.First()}", HttpAccept.Json);
                }
                else
                {
                    request = new HttpRequest($"{baseUrl}/advancedsearch.php?q=mediatype%3Asoftware&rows=1&output=json", HttpAccept.Json);
                }

                if (!string.IsNullOrWhiteSpace(Settings?.S3AccessKey) && !string.IsNullOrWhiteSpace(Settings?.S3SecretKey))
                {
                    request.Headers.Add("Authorization", $"LOW {Settings.S3AccessKey.Trim()}:{Settings.S3SecretKey.Trim()}");
                }

                var response = await _httpClient.ExecuteAsync(request);

                if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized || response.StatusCode == System.Net.HttpStatusCode.Forbidden)
                {
                    return new ValidationFailure(string.Empty, "Internet Archive authentication failed. Please verify your S3 Access and Secret keys.");
                }

                if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
                {
                    return new ValidationFailure(string.Empty, "Internet Archive returned 404 Not Found. Please verify your primary archive URL or identifier.");
                }

                if (response.StatusCode != System.Net.HttpStatusCode.OK)
                {
                    return new ValidationFailure(string.Empty, $"Failed to connect to Internet Archive: HTTP {(int)response.StatusCode} ({response.StatusCode})");
                }

                return null;
            }
            catch (Exception ex)
            {
                _logger.Warn(ex, "Internet Archive test connection failed");
                return new ValidationFailure(string.Empty, $"Unable to connect to Internet Archive: {ex.Message}");
            }
        }
    }
}
