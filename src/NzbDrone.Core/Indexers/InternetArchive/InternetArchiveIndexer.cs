using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Threading.Tasks;
using FluentValidation.Results;
using NLog;
using NzbDrone.Common.Http;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.Localization;
using NzbDrone.Core.Parser;

namespace NzbDrone.Core.Indexers.InternetArchive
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
        public override bool SupportsRss => true;
        public override bool SupportsSearch => true;
        public override TimeSpan RateLimit => TimeSpan.FromMilliseconds(250);

        public override IEnumerable<FailDownloads> DefaultFailDownloads =>
            [FailDownloads.Executables, FailDownloads.PotentiallyDangerous, FailDownloads.UserDefinedExtensions];

        public InternetArchiveIndexer(
            IHttpClient httpClient,
            IIndexerStatusService indexerStatusService,
            IConfigService configService,
            IParsingService parsingService,
            Logger logger,
            ILocalizationService localizationService)
            : base(httpClient, indexerStatusService, configService, parsingService, logger, localizationService)
        {
        }

        public override IIndexerRequestGenerator GetRequestGenerator()
        {
            return new InternetArchiveRequestGenerator { Settings = Settings };
        }

        public override IParseIndexerResponse GetParser()
        {
            return new InternetArchiveParser(Settings);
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
