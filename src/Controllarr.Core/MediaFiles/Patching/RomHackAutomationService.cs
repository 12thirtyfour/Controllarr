using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using Controllarr.Common.EnvironmentInfo;
using Controllarr.Common.Http;
using Controllarr.Core.Configuration;
using Controllarr.Core.Dat;
using Controllarr.Core.Download;
using Controllarr.Core.Games;
using Controllarr.Core.History;
using Controllarr.Core.Indexers;
using Controllarr.Core.Messaging.Commands;
using Controllarr.Core.Parser;
using Controllarr.Core.Platforms;
using NLog;

namespace Controllarr.Core.MediaFiles.Patching
{
    public class RomHackSearchResult
    {
        public string Title { get; set; }
        public string PlatformSlug { get; set; }
        public string PlatformHint { get; set; }
        public string BaseGameTitle { get; set; }
        public string BaseRomCrc32 { get; set; }
        public string BaseRomMd5 { get; set; }
        public string BaseRomSha1 { get; set; }
        public string SourceName { get; set; }
        public string DownloadUrl { get; set; }
        public string PageUrl { get; set; }
        public string PatchFormat { get; set; }
        public bool HasDirectDownload { get; set; }
        public long? FileSize { get; set; }
        public int RelevanceScore { get; set; }
        public bool IsHomebrew { get; set; }
    }

    public class RomHackAcquireRequest
    {
        public int PlatformId { get; set; }
        public int? TargetEpisodeId { get; set; }
        public int? BaseEpisodeFileId { get; set; }
        public string BaseRomPath { get; set; }
        public string Title { get; set; }
        public string DownloadUrl { get; set; }
        public string PageUrl { get; set; }
        public string BaseGameTitle { get; set; }
        public string BaseRomCrc32 { get; set; }
        public string BaseRomMd5 { get; set; }
        public string BaseRomSha1 { get; set; }
        public bool IsHomebrew { get; set; }
        public bool SearchMissingBaseRom { get; set; } = true;
        public string PatchSource { get; set; }
    }

    public class RomHackAcquireResult
    {
        public bool Success { get; set; }
        public bool BaseRomMissing { get; set; }
        public bool BaseRomSearchQueued { get; set; }
        public string OutputRomPath { get; set; }
        public string PatchFormat { get; set; }
        public string PatchSource { get; set; }
        public string PatchDownloadUrl { get; set; }
        public string BaseRomName { get; set; }
        public string BaseRomCrc32 { get; set; }
        public string OutputCrc32 { get; set; }
        public string OutputSha1 { get; set; }
        public int? GameId { get; set; }
        public int? RomFileId { get; set; }
        public string Message { get; set; }
    }

    public interface IRomHackAutomationService
    {
        List<RomHackSearchResult> SearchCommunitySources(string query, string platformSlug = null, bool includeHomebrew = true);
        RomHackAcquireResult AcquireAndCreate(RomHackAcquireRequest request);
        RomHackAcquireResult TryAcquirePatchForGame(Platform series, Game episode, bool searchMissingBaseRom = true);
    }

    public partial class RomHackAutomationService : IRomHackAutomationService
    {
        private const long MaxAutoPatchDownloadBytes = 50L * 1024 * 1024;
        private static readonly object GitHubRateLimitLock = new object();

        private static readonly Logger StaticLogger = LogManager.GetCurrentClassLogger();

        private static readonly HashSet<string> PatchAndArchiveExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".bps",
            ".ips",
            ".xdelta",
            ".vcdiff",
            ".zip",
            ".7z",
            ".rar"
        };

        private static readonly HashSet<string> StopWords = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "the", "of", "and", "or", "for", "a", "an", "in", "to", "version", "edition", "hack", "patch", "rom", "translation", "english", "usa", "europe", "japan", "world"
        };

        private static readonly Regex AnchorTagRegex = new Regex(
            @"<a[^>]+href=""(?<url>[^""]+)""[^>]*>(?<text>.*?)</a>",
            RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.Compiled);

        private static readonly Regex HtmlTagRegex = new Regex(
            @"<[^>]+>",
            RegexOptions.Compiled);

        private static readonly Regex BaseRomLabelRegex = new Regex(
            @"(?:Base\s*ROM|Base\s*Game|Original\s*Game|Target\s*ROM|Requires\s*ROM|ROM\s*/\s*ISO)\s*[:\-]\s*(?<val>[^\r\n|<]{2,120})",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex PlatformLabelRegex = new Regex(
            @"(?:Platform|System|Console)\s*[:\-]\s*(?<val>[^\r\n|<]{2,60})",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex Crc32Regex = new Regex(
            @"(?:CRC\s*-?32|Source\s*CRC\s*-?32)\s*[:#\-]?\s*(?<hex>[0-9a-fA-F]{8})\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex Md5Regex = new Regex(
            @"MD5\s*[:#\-]?\s*(?<hex>[0-9a-fA-F]{32})\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex Sha1Regex = new Regex(
            @"SHA\s*-?1\s*[:#\-]?\s*(?<hex>[0-9a-fA-F]{40})\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex CleanQueryTagRegex = new Regex(
            @"(\([^)]*\)|\[[^\]]*\])",
            RegexOptions.Compiled);

        private static DateTime _gitHubRateLimitedUntilUtc = DateTime.MinValue;

        private readonly IHttpClient _httpClient;
        private readonly IRomPatchingService _romPatchingService;
        private readonly IDownloadedGamesImportService _downloadedGamesImportService;
        private readonly IPlatformService _platformService;
        private readonly IGameService _gameService;
        private readonly IManageCommandQueue _commandQueueManager;
        private readonly IDatCacheService _datCacheService;
        private readonly IHistoryRepository _historyRepository;
        private readonly IIndexerFactory _indexerFactory;
        private readonly IDownloadClientFactory _downloadClientFactory;
        private readonly IConfigService _configService;
        private readonly Logger _logger;

        public RomHackAutomationService(
            IHttpClient httpClient,
            IRomPatchingService romPatchingService,
            IPlatformService seriesService,
            IGameService episodeService,
            Logger logger,
            IDownloadedGamesImportService downloadedGamesImportService = null,
            IManageCommandQueue commandQueueManager = null,
            IDatCacheService datCacheService = null,
            IHistoryRepository historyRepository = null,
            IIndexerFactory indexerFactory = null,
            IDownloadClientFactory downloadClientFactory = null,
            IConfigService configService = null)
        {
            _httpClient = httpClient;
            _romPatchingService = romPatchingService;
            _platformService = seriesService;
            _gameService = episodeService;
            _downloadedGamesImportService = downloadedGamesImportService;
            _commandQueueManager = commandQueueManager;
            _datCacheService = datCacheService;
            _historyRepository = historyRepository;
            _indexerFactory = indexerFactory;
            _downloadClientFactory = downloadClientFactory;
            _configService = configService;
            _logger = logger;
        }

        public List<RomHackSearchResult> SearchCommunitySources(string query, string platformSlug = null, bool includeHomebrew = true)
        {
            var results = new List<RomHackSearchResult>();
            if (string.IsNullOrWhiteSpace(query))
            {
                return results;
            }

            results.AddRange(QueryRomhackPlaza(query, platformSlug));
            results.AddRange(QueryInternetArchivePatches(query, platformSlug));
            results.AddRange(QueryRomhackingNetArchive(query, platformSlug, includeHomebrew));
            results.AddRange(QueryGitHubPatches(query, platformSlug));

            if (includeHomebrew)
            {
                results.AddRange(QueryGitHubHomebrew(query, platformSlug));
            }

            var normalizedTargetPlatform = PlatformCompatibilityValidator.NormalizePlatformSlug(platformSlug, platformSlug);

            return results
                .Where(r => r != null && IsPlatformCompatible(normalizedTargetPlatform, r.PlatformHint))
                .GroupBy(r => r.DownloadUrl ?? r.PageUrl ?? r.Title, StringComparer.OrdinalIgnoreCase)
                .Select(g => g.First())
                .OrderByDescending(r => r.HasDirectDownload)
                .ThenByDescending(r => r.RelevanceScore)
                .ThenByDescending(r => GetFormatPriorityScore(r.PatchFormat))
                .ToList();
        }

        internal static bool IsSafeExternalHttpUrl(string url, out string reason)
        {
            reason = string.Empty;

            if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri))
            {
                reason = "URL is invalid.";
                return false;
            }

            if (!string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
            {
                reason = "Only http:// and https:// URLs are allowed.";
                return false;
            }

            var host = uri.DnsSafeHost?.Trim().TrimEnd('.');
            if (string.IsNullOrWhiteSpace(host))
            {
                reason = "URL host is empty.";
                return false;
            }

            if (string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase) ||
                host.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase) ||
                host.EndsWith(".local", StringComparison.OrdinalIgnoreCase) ||
                host.EndsWith(".internal", StringComparison.OrdinalIgnoreCase) ||
                host.EndsWith(".home.arpa", StringComparison.OrdinalIgnoreCase))
            {
                reason = "Local or internal hostnames are not permitted.";
                return false;
            }

            if (IPAddress.TryParse(host, out var literalIp))
            {
                if (IsBlockedIpAddress(literalIp))
                {
                    reason = "Private, loopback, or link-local IP addresses are not permitted.";
                    return false;
                }

                return true;
            }

            try
            {
                var addresses = Dns.GetHostAddresses(host);
                foreach (var addr in addresses)
                {
                    if (IsBlockedIpAddress(addr))
                    {
                        reason = "Host resolves to a private, loopback, or link-local IP address.";
                        return false;
                    }
                }
            }
            catch (SocketException)
            {
                // Allow offline mocked tests or transient DNS misses to reach the HTTP client layer
            }

            return true;
        }

        private static bool IsBlockedIpAddress(IPAddress address)
        {
            if (address == null)
            {
                return true;
            }

            if (address.IsIPv4MappedToIPv6)
            {
                address = address.MapToIPv4();
            }

            if (IPAddress.IsLoopback(address) ||
                address.Equals(IPAddress.Any) ||
                address.Equals(IPAddress.IPv6Any) ||
                address.Equals(IPAddress.IPv6Loopback))
            {
                return true;
            }

            if (address.AddressFamily == AddressFamily.InterNetwork)
            {
                var bytes = address.GetAddressBytes();
                if (bytes[0] == 0 ||
                    bytes[0] == 10 ||
                    bytes[0] == 127 ||
                    (bytes[0] == 169 && bytes[1] == 254) ||
                    (bytes[0] == 172 && bytes[1] >= 16 && bytes[1] <= 31) ||
                    (bytes[0] == 192 && bytes[1] == 168) ||
                    (bytes[0] == 100 && bytes[1] >= 64 && bytes[1] <= 127))
                {
                    return true;
                }

                return false;
            }

            if (address.AddressFamily == AddressFamily.InterNetworkV6)
            {
                if (address.IsIPv6LinkLocal || address.IsIPv6SiteLocal || address.IsIPv6Multicast)
                {
                    return true;
                }

                var bytes = address.GetAddressBytes();
                if ((bytes[0] & 0xFE) == 0xFC)
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsPathWithinDirectory(string candidatePath, string baseDirectory)
        {
            try
            {
                var fullCandidate = Path.GetFullPath(candidatePath);
                var normalizedBase = Path.TrimEndingDirectorySeparator(Path.GetFullPath(baseDirectory)) + Path.DirectorySeparatorChar;
                var comparison = OsInfo.IsWindows ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
                return fullCandidate.StartsWith(normalizedBase, comparison);
            }
            catch (Exception ex) when (ex is ArgumentException || ex is NotSupportedException || ex is PathTooLongException || ex is System.Security.SecurityException)
            {
                StaticLogger.Trace(ex, "Invalid path comparison between {0} and {1}", candidatePath, baseDirectory);
                return false;
            }
        }

        private static bool IsPreferredPatchType(RomHackSearchResult candidate, bool isTranslation)
        {
            if (candidate == null)
            {
                return false;
            }

            var pageUrl = candidate.PageUrl ?? string.Empty;
            var title = candidate.Title ?? string.Empty;
            var looksLikeTranslation = pageUrl.Contains("/translations/", StringComparison.OrdinalIgnoreCase) ||
                                       RegionHelper.IsTranslation(title, candidate.BaseGameTitle) ||
                                       title.Contains("translation", StringComparison.OrdinalIgnoreCase) ||
                                       title.Contains("english", StringComparison.OrdinalIgnoreCase) ||
                                       title.Contains("[t-en", StringComparison.OrdinalIgnoreCase);

            return isTranslation ? looksLikeTranslation : !looksLikeTranslation;
        }

        private static bool DetermineIfBaseRomMissing(RomPatchResultModel patchResult)
        {
            if (patchResult == null)
            {
                return true;
            }

            if (patchResult.BaseRomMissing || !string.IsNullOrWhiteSpace(patchResult.ExpectedBaseRomCrc32))
            {
                return true;
            }

            var msg = patchResult.Message ?? string.Empty;
            return msg.Contains("not found", StringComparison.OrdinalIgnoreCase) ||
                   msg.Contains("no matching retail", StringComparison.OrdinalIgnoreCase);
        }

        private static string DetectPatchFormatFromUrlOrText(string url, string linkText)
        {
            var pathOnly = (url ?? string.Empty).Split('?')[0];
            var ext = Path.GetExtension(pathOnly).ToLowerInvariant();
            if (ext == ".bps")
            {
                return "BPS";
            }

            if (ext == ".ips")
            {
                return "IPS";
            }

            if (ext == ".xdelta" || ext == ".vcdiff")
            {
                return "XDELTA";
            }

            if (ext == ".zip")
            {
                return "ZIP";
            }

            if (ext == ".7z")
            {
                return "7Z";
            }

            if (ext == ".rar")
            {
                return "RAR";
            }

            if (!string.IsNullOrWhiteSpace(linkText))
            {
                if (linkText.Contains("bps", StringComparison.OrdinalIgnoreCase))
                {
                    return "BPS";
                }

                if (linkText.Contains("ips", StringComparison.OrdinalIgnoreCase))
                {
                    return "IPS";
                }
            }

            return "Patch";
        }

        private static int GetFormatPriorityScore(string format)
        {
            return (format ?? string.Empty).Trim().ToUpperInvariant() switch
            {
                "BPS" => 5,
                "IPS" => 4,
                "XDELTA" => 3,
                "VCDIFF" => 3,
                "ZIP" => 2,
                "7Z" => 2,
                "RAR" => 1,
                _ => 0
            };
        }

        private static bool LooksLikeHtmlDocument(string filePath)
        {
            var buf = new byte[512];
            int read;
            using (var fs = File.OpenRead(filePath))
            {
                read = fs.Read(buf, 0, buf.Length);
            }

            if (read <= 0)
            {
                return false;
            }

            var header = System.Text.Encoding.UTF8.GetString(buf, 0, read).TrimStart();
            return header.StartsWith("<!DOCTYPE", StringComparison.OrdinalIgnoreCase) ||
                   header.StartsWith("<html", StringComparison.OrdinalIgnoreCase) ||
                   header.StartsWith("<head", StringComparison.OrdinalIgnoreCase) ||
                   header.StartsWith("<body", StringComparison.OrdinalIgnoreCase) ||
                   header.StartsWith("<script", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsIgnoredArchiveMetadataFile(string path)
        {
            var lower = path.ToLowerInvariant();
            return lower.EndsWith("_meta.xml", StringComparison.Ordinal) ||
                   lower.EndsWith("_files.xml", StringComparison.Ordinal) ||
                   lower.EndsWith("_archive.torrent", StringComparison.Ordinal) ||
                   lower.EndsWith("_meta.sqlite", StringComparison.Ordinal) ||
                   lower.EndsWith("_jp2.zip", StringComparison.Ordinal) ||
                   lower.EndsWith("_raw_jp2.zip", StringComparison.Ordinal) ||
                   lower.EndsWith("_images.zip", StringComparison.Ordinal) ||
                   lower.EndsWith("_scandata.zip", StringComparison.Ordinal) ||
                   lower.EndsWith("_hocr.zip", StringComparison.Ordinal) ||
                   lower.EndsWith("_djvu.zip", StringComparison.Ordinal) ||
                   lower.EndsWith("_pdf.zip", StringComparison.Ordinal) ||
                   lower.EndsWith("_abbyy.gz", StringComparison.Ordinal) ||
                   lower.EndsWith("_chocr.html.gz", StringComparison.Ordinal) ||
                   lower.Contains("__macosx/", StringComparison.Ordinal);
        }

        private static string ResolveAbsoluteUrl(string pageUrl, string href)
        {
            if (Uri.TryCreate(href, UriKind.Absolute, out var abs))
            {
                return abs.ToString();
            }

            if (Uri.TryCreate(pageUrl, UriKind.Absolute, out var baseUri) &&
                Uri.TryCreate(baseUri, href, out var combined))
            {
                return combined.ToString();
            }

            return null;
        }

        private static string ExtractPlatformHint(string text, string normalizedTargetPlatform)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return null;
            }

            var detected = PlatformCompatibilityValidator.DetectPlatforms(text);
            if (detected == null || detected.Count == 0)
            {
                return null;
            }

            if (!string.IsNullOrWhiteSpace(normalizedTargetPlatform) &&
                detected.Any(d => PlatformCompatibilityValidator.IsPlatformMatch(d, normalizedTargetPlatform)))
            {
                return normalizedTargetPlatform;
            }

            return detected.FirstOrDefault();
        }

        private static bool IsPlatformCompatible(string targetSlug, string hint)
        {
            if (string.IsNullOrWhiteSpace(targetSlug) || string.IsNullOrWhiteSpace(hint))
            {
                return true;
            }

            var normalizedHint = PlatformCompatibilityValidator.NormalizePlatformSlug(hint, hint);
            if (string.IsNullOrWhiteSpace(normalizedHint))
            {
                return true;
            }

            return string.Equals(targetSlug, normalizedHint, StringComparison.OrdinalIgnoreCase);
        }

        private static string BuildPatchSearchQuery(string title)
        {
            if (string.IsNullOrWhiteSpace(title))
            {
                return null;
            }

            var withoutExt = Path.GetFileNameWithoutExtension(title.Replace('\\', '/'));
            var stripped = CleanQueryTagRegex.Replace(withoutExt, " ");
            stripped = Regex.Replace(
                stripped,
                @"\s*[-–—]\s*(?:English\s+)?(?:Fan\s+)?Translation(?:\s+Patch)?(?:\s+v?\d+(?:\.\d+)*)?$",
                string.Empty,
                RegexOptions.IgnoreCase);
            stripped = Regex.Replace(stripped, @"\s+", " ").Trim(' ', '-', '_');

            return string.IsNullOrWhiteSpace(stripped) ? title.Trim() : stripped;
        }

        private static string CleanHtmlText(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                return string.Empty;
            }

            var decoded = WebUtility.HtmlDecode(raw);
            var stripped = HtmlTagRegex.Replace(decoded, " ");
            return Regex.Replace(stripped, @"\s+", " ").Trim();
        }

        private static string CleanHtmlMultiline(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                return string.Empty;
            }

            var decoded = WebUtility.HtmlDecode(raw);
            var withBreaks = Regex.Replace(
                decoded,
                @"</?(?:div|p|li|tr|td|th|dt|dd|h[1-6]|br|section|article|header|footer|a)\b[^>]*>",
                "\n",
                RegexOptions.IgnoreCase);
            var stripped = HtmlTagRegex.Replace(withBreaks, " ");
            var normalizedHorizontal = Regex.Replace(stripped, @"[ \t\f\v]+", " ");
            return Regex.Replace(normalizedHorizontal, @"\s*\n+\s*", "\n").Trim();
        }

        private static List<string> Tokenize(string input)
        {
            if (string.IsNullOrWhiteSpace(input))
            {
                return new List<string>();
            }

            return Regex.Split(input.ToLowerInvariant(), @"[^a-z0-9]+")
                .Where(t => (t.Length >= 2 || (t.Length == 1 && char.IsDigit(t[0]))) && !StopWords.Contains(t))
                .Distinct()
                .ToList();
        }

        internal static bool HasRequiredSequelTokens(string query, string candidateTitle)
        {
            if (string.IsNullOrWhiteSpace(query) || string.IsNullOrWhiteSpace(candidateTitle))
            {
                return true;
            }

            var cleanedQuery = Regex.Replace(query, @"\bv\d+(?:\.\d+)*\b", " ", RegexOptions.IgnoreCase);
            var querySequelNumbers = Regex.Matches(cleanedQuery, @"\b\d{1,2}\b")
                .Select(m => m.Value)
                .Distinct(StringComparer.Ordinal)
                .ToList();

            if (querySequelNumbers.Count == 0)
            {
                return true;
            }

            var cleanedCandidate = Regex.Replace(candidateTitle, @"\bv\d+(?:\.\d+)*\b", " ", RegexOptions.IgnoreCase);
            cleanedCandidate = Regex.Replace(cleanedCandidate, @"\b(?:19|20)\d{2}\b", " ");
            var candidateNumbers = Regex.Matches(cleanedCandidate, @"\b\d{1,2}\b")
                .Select(m => m.Value)
                .ToHashSet(StringComparer.Ordinal);

            return querySequelNumbers.All(candidateNumbers.Contains);
        }

        internal static bool IsSafeAutoPatchTitleMatch(string query, string candidateTitle, string patchFormat, string baseRomCrc32)
        {
            if (!HasRequiredSequelTokens(query, candidateTitle))
            {
                return false;
            }

            if (string.Equals(patchFormat, "BPS", StringComparison.OrdinalIgnoreCase) ||
                !string.IsNullOrWhiteSpace(baseRomCrc32))
            {
                return true;
            }

            var queryTokens = Tokenize(query)
                .Where(t => !Regex.IsMatch(t, @"^v?\d+$"))
                .ToList();
            var candidateTokens = Tokenize(candidateTitle)
                .Where(t => !Regex.IsMatch(t, @"^v?\d+$"))
                .ToList();

            if (queryTokens.Count == 0 || candidateTokens.Count == 0)
            {
                return true;
            }

            var querySet = queryTokens.ToHashSet();
            var matchedCount = queryTokens.Count(t => candidateTokens.Contains(t));
            if (matchedCount < queryTokens.Count)
            {
                return false;
            }

            var extraTokens = candidateTokens.Count(t => !querySet.Contains(t));
            return extraTokens <= Math.Max(3, queryTokens.Count * 2);
        }

        private static int ComputeRelevanceScore(string query, string candidateText)
        {
            if (string.IsNullOrWhiteSpace(query) || string.IsNullOrWhiteSpace(candidateText) ||
                !HasRequiredSequelTokens(query, candidateText))
            {
                return 0;
            }

            var qLower = query.Trim().ToLowerInvariant();
            var cLower = candidateText.Trim().ToLowerInvariant();

            if (cLower.Contains(qLower, StringComparison.Ordinal))
            {
                return 100;
            }

            var queryTokens = Tokenize(qLower);
            if (queryTokens.Count == 0)
            {
                return 0;
            }

            var candidateTokens = Tokenize(cLower).ToHashSet();
            var matched = queryTokens.Count(t => candidateTokens.Contains(t));
            return (int)Math.Round(matched * 80.0 / queryTokens.Count);
        }

        private static string SanitizeFileName(string name)
        {
            var invalid = Path.GetInvalidFileNameChars();
            return new string(name.Select(c => invalid.Contains(c) ? '_' : c).ToArray()).Trim();
        }
    }
}
