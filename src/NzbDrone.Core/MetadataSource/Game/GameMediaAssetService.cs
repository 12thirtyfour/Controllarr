using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Xml.Linq;
using NLog;
using NzbDrone.Common.Disk;
using NzbDrone.Common.EnvironmentInfo;
using NzbDrone.Common.Http;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.Dat;
using NzbDrone.Core.Games;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.MediaFiles.Events;
using NzbDrone.Core.Messaging.Events;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Tv;
using NzbDrone.Core.Tv.Events;

namespace NzbDrone.Core.MetadataSource.Game
{
    public class DatImportRequestModel
    {
        public string FilePath { get; set; } = string.Empty;
        public string FileName { get; set; } = string.Empty;
        public string Content { get; set; } = string.Empty;
        public string Format { get; set; } = string.Empty;
    }

    public class DatImportResultModel
    {
        public DatFile DatFile { get; set; }
        public int EntryCount { get; set; }
    }

    public class MetadataScraperConfigModel
    {
        public string Id { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public bool RequiresCredentials { get; set; }
        public bool Enabled { get; set; }
        public int Priority { get; set; } = 1;
        public string Username { get; set; } = string.Empty;
        public string Password { get; set; } = string.Empty;
        public string ClientId { get; set; } = string.Empty;
        public string ClientSecret { get; set; } = string.Empty;
        public string ApiKey { get; set; } = string.Empty;
        public bool PublishingMetadata { get; set; } = true;
        public bool BoxArt2d { get; set; } = true;
        public bool BoxArt3d { get; set; } = true;
        public bool Screenshots { get; set; } = true;
        public bool TitleScreens { get; set; } = true;
        public bool ClearLogos { get; set; } = true;
        public bool VideoPreviews { get; set; }
        public bool ManualsPdf { get; set; } = true;
        public int CooldownRemainingSeconds { get; set; }
        public string CooldownReason { get; set; } = string.Empty;
        public string QuotaSummary { get; set; } = string.Empty;
    }

    public class MetadataScraperTestResultModel
    {
        public bool Success { get; set; }
        public string Message { get; set; } = string.Empty;
        public string QuotaSummary { get; set; } = string.Empty;
    }

    public class UnifiedMetadataSettingsModel
    {
        public bool GenerateGamelistXml { get; set; } = true;
        public List<MetadataScraperConfigModel> Scrapers { get; set; } = new List<MetadataScraperConfigModel>();
    }

    public class MetadataSourceConfigModel
    {
        public bool EnableNoIntroLibretro { get; set; } = true;
        public bool EnableHtgdbSmdb { get; set; } = true;
        public bool EnableIgdb { get; set; }
        public string IgdbClientId { get; set; } = string.Empty;
        public string IgdbClientSecret { get; set; } = string.Empty;
        public bool EnableScreenScraper { get; set; }
        public string ScreenScraperUsername { get; set; } = string.Empty;
        public string ScreenScraperPassword { get; set; } = string.Empty;
        public bool EnableTheGamesDb { get; set; }
        public string TheGamesDbApiKey { get; set; } = string.Empty;
        public bool EnableLaunchBox { get; set; } = true;
    }

    public class GameMediaAssetSettingsModel
    {
        public bool BoxArt2d { get; set; } = true;
        public bool BoxArt3d { get; set; } = true;
        public bool TitleScreens { get; set; } = true;
        public bool Screenshots { get; set; } = true;
        public bool ClearLogos { get; set; } = true;
        public bool MediaScans { get; set; }
        public bool VideoPreviews { get; set; }
        public bool ManualsPdf { get; set; } = true;
        public bool PublishingMetadata { get; set; } = true;
        public bool GenerateGamelistXml { get; set; } = true;
    }

    public class GameMediaMetadataModel
    {
        public int GameId { get; set; }
        public int PlatformId { get; set; }
        public string Description { get; set; }
        public string ReleaseDate { get; set; }
        public string Developer { get; set; }
        public string Publisher { get; set; }
        public string Genre { get; set; }
        public string Players { get; set; }
        public string Rating { get; set; }
        public string Box2dUrl { get; set; }
        public string Box3dUrl { get; set; }
        public string MarqueeUrl { get; set; }
        public string ScreenshotUrl { get; set; }
        public string TitleScreenUrl { get; set; }
        public string VideoUrl { get; set; }
        public string ManualUrl { get; set; }
        public bool HasAnyAssets { get; set; }
    }

    public class DatDatabaseSummaryModel
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string SourceType { get; set; } = string.Empty;
        public string Category { get; set; } = string.Empty;
        public string Version { get; set; } = string.Empty;
        public int EntryCount { get; set; }
        public DateTime CreatedAt { get; set; }
    }

    public class DatVerificationMatrixRowModel
    {
        public string PlatformKey { get; set; } = string.Empty;
        public string PlatformSlug { get; set; } = string.Empty;
        public string PlatformName { get; set; } = string.Empty;
        public bool InLibrary { get; set; }
        public bool HasNoIntro { get; set; }
        public bool HasRedump { get; set; }
        public bool HasSmdb { get; set; }
        public bool HasTosec { get; set; }
        public List<string> SupplementalSources { get; set; } = new List<string>();
        public List<DatDatabaseSummaryModel> Databases { get; set; } = new List<DatDatabaseSummaryModel>();
        public int TotalEntries { get; set; }
        public int Crc32Count { get; set; }
        public int Md5Count { get; set; }
        public int Sha1Count { get; set; }
        public int Sha256Count { get; set; }
        public int ChdSha1Count { get; set; }
        public DateTime? LastUpdatedUtc { get; set; }
    }

    public class DatVerificationMatrixModel
    {
        public int CachedPlatformCount { get; set; }
        public int TotalDatabases { get; set; }
        public int TotalVerifiedEntries { get; set; }
        public int TotalCrc32 { get; set; }
        public int TotalMd5 { get; set; }
        public int TotalSha1 { get; set; }
        public int TotalSha256 { get; set; }
        public int TotalChdSha1 { get; set; }
        public List<DatVerificationMatrixRowModel> Rows { get; set; } = new List<DatVerificationMatrixRowModel>();
    }

    public class DatVerificationEntrySampleModel
    {
        public int Id { get; set; }
        public string GameName { get; set; } = string.Empty;
        public string RomName { get; set; } = string.Empty;
        public string Region { get; set; } = string.Empty;
        public long Size { get; set; }
        public string SourceDatabase { get; set; } = string.Empty;
        public string Crc32 { get; set; } = string.Empty;
        public string Md5 { get; set; } = string.Empty;
        public string Sha1 { get; set; } = string.Empty;
        public string Sha256 { get; set; } = string.Empty;
        public string ChdSha1 { get; set; } = string.Empty;
    }

    public interface IGameMediaAssetService
    {
        UnifiedMetadataSettingsModel GetUnifiedSettings();
        UnifiedMetadataSettingsModel SaveUnifiedSettings(UnifiedMetadataSettingsModel model);
        MetadataScraperTestResultModel TestScraperConnection(MetadataScraperConfigModel scraper);
        MetadataSourceConfigModel GetMetadataSources();
        MetadataSourceConfigModel SaveMetadataSources(MetadataSourceConfigModel config);
        GameMediaAssetSettingsModel GetMediaAssetSettings();
        GameMediaAssetSettingsModel SaveMediaAssetSettings(GameMediaAssetSettingsModel settings);
        string GeneratePlatformGamelistXml(Series platform);
        void ScrapeMediaAssetsForImportedRom(Series platform, EpisodeFile romFile, Episode game);
        void SyncAllPlatforms();
        List<DatFile> GetDatFiles();
        DatVerificationMatrixModel GetDatVerificationMatrix();
        List<DatVerificationEntrySampleModel> GetDatVerificationEntries(string platformKey, string query = null, int limit = 50);
        DatImportResultModel ImportDatOrSmdb(DatImportRequestModel request);
        GameMediaMetadataModel GetGameMediaMetadata(int gameId);
        string ResolveGameMediaAssetPath(int gameId, string assetType);
        Stream OpenGameMediaAssetStream(int gameId, string assetType, out string contentType);
    }

    public class GameMediaAssetService :
        IGameMediaAssetService,
        IHandle<PlatformRefreshCompleteEvent>,
        IHandle<PlatformScannedEvent>,
        IHandle<PlatformRenamedEvent>,
        IHandle<RomFileDeletedEvent>,
        IHandle<GameImportedEvent>
    {
        private static readonly Regex UnsupportedArcadeOrComputerPlatformRegex = new Regex(
            @"\b(?:mame\w*|fbneo|finalburn(?:\s+neo)?|arcade|naomi|atomiswave|cps[- ]?[123]|ms[- ]?dos|dosbox|commodore(?!\s*[-–]?\s*(?:amiga\s+)?cd32)|c(?:bm\s*)?(?:64|128)|vic[- ]?20|amiga\d*(?!\s*cd32)|amstrad(?!\s*[-–]?\s*gx4000)|atari\s*(?:st|400|800|xl|xe)|msx(?:\s*[2+]|\d*)|pc[- ]?(?:88|98)\w*|x68000|zx\s*spectrum(?:\s*next)?|apple\s*(?:ii|2)[egs]?|fm\s*towns|fmtowns|scummvm|trs[- ]?80|bbc\s*micro|cdtv|ibm\s*pc|microsoft\s*-?\s*windows)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

        private static readonly ConcurrentDictionary<string, Queue<DateTime>> ScraperRequestWindows =
            new ConcurrentDictionary<string, Queue<DateTime>>(StringComparer.OrdinalIgnoreCase);

        private static readonly ConcurrentDictionary<string, DateTime> ScraperCooldownUntil =
            new ConcurrentDictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);

        private static readonly ConcurrentDictionary<string, string> ScraperCooldownReason =
            new ConcurrentDictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        private static readonly ConcurrentDictionary<string, string> ScraperQuotaSummary =
            new ConcurrentDictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        private static readonly ConcurrentDictionary<string, int> DynamicRequestsPerMinute =
            new ConcurrentDictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        private static readonly ConcurrentDictionary<string, object> GamelistWriteLocks =
            new ConcurrentDictionary<string, object>(StringComparer.OrdinalIgnoreCase);

        private readonly ConcurrentDictionary<int, ConcurrentQueue<(EpisodeFile ImportedFile, Episode FirstEpisode)>> _pendingScanImports =
            new ConcurrentDictionary<int, ConcurrentQueue<(EpisodeFile ImportedFile, Episode FirstEpisode)>>();

        private static readonly Dictionary<string, string[]> AllowedAssetExtensionsByType =
            new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
            {
                ["box2d"] = [".png", ".jpg", ".jpeg", ".webp"],
                ["box3d"] = [".png", ".jpg", ".jpeg", ".webp"],
                ["marquee"] = [".png", ".jpg", ".jpeg", ".webp"],
                ["screenshots"] = [".png", ".jpg", ".jpeg", ".webp"],
                ["titlescreens"] = [".png", ".jpg", ".jpeg", ".webp"],
                ["videos"] = [".mp4", ".webm"],
                ["manuals"] = [".pdf"]
            };

        private static readonly Regex DiscSuffixStripRegex = new Regex(
            @"\s*\(\s*(?:Disc|Disk|CD|Side|GD-ROM)\s*(?:\d+(?:\s*of\s*\d+)?|[A-Z])\s*\)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex TrailingParenTagsRegex = new Regex(
            @"(?:\s*(?:\([^)]+\)|\[[^\]]+\]))+\s*$",
            RegexOptions.Compiled);

        private readonly IConfigService _configService;
        private readonly ISeriesService _seriesService;
        private readonly IEpisodeService _episodeService;
        private readonly IMediaFileService _mediaFileService;
        private readonly IDiskProvider _diskProvider;
        private readonly IAppFolderInfo _appFolderInfo;
        private readonly IHttpClient _httpClient;
        private readonly IDatCacheService _datCacheService;
        private readonly IDatParserService _datParserService;
        private readonly ISmdbParserService _smdbParserService;
        private readonly IGameCatalogService _gameCatalogService;
        private readonly IProvidePlatformInfo _seriesInfo;
        private readonly Logger _logger;
        private readonly object _igdbTokenLock = new object();
        private string _cachedIgdbAccessToken;
        private string _cachedIgdbClientId;
        private string _cachedIgdbClientSecret;
        private DateTime _cachedIgdbTokenExpiresUtc;

        public GameMediaAssetService(
            IConfigService configService,
            ISeriesService seriesService = null,
            IEpisodeService episodeService = null,
            IMediaFileService mediaFileService = null,
            IDiskProvider diskProvider = null,
            IAppFolderInfo appFolderInfo = null,
            IHttpClient httpClient = null,
            IDatCacheService datCacheService = null,
            IDatParserService datParserService = null,
            ISmdbParserService smdbParserService = null,
            IGameCatalogService gameCatalogService = null,
            IProvidePlatformInfo seriesInfo = null,
            Logger logger = null)
        {
            _configService = configService;
            _seriesService = seriesService;
            _episodeService = episodeService;
            _mediaFileService = mediaFileService;
            _diskProvider = diskProvider;
            _appFolderInfo = appFolderInfo;
            _httpClient = httpClient;
            _datCacheService = datCacheService;
            _datParserService = datParserService;
            _smdbParserService = smdbParserService;
            _gameCatalogService = gameCatalogService;
            _seriesInfo = seriesInfo;
            _logger = logger;
        }

        public UnifiedMetadataSettingsModel GetUnifiedSettings()
        {
            var defaultScrapers = BuildDefaultScrapers();
            var settingsPath = GetSettingsFilePath();

            if (!string.IsNullOrWhiteSpace(settingsPath) && File.Exists(settingsPath))
            {
                try
                {
                    var json = File.ReadAllText(settingsPath);
                    var loaded = JsonSerializer.Deserialize<UnifiedMetadataSettingsModel>(
                        json,
                        new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

                    if (loaded?.Scrapers != null && loaded.Scrapers.Count > 0)
                    {
                        foreach (var def in defaultScrapers)
                        {
                            var match = loaded.Scrapers.FirstOrDefault(s => string.Equals(s.Id, def.Id, StringComparison.OrdinalIgnoreCase));
                            if (match != null)
                            {
                                def.Enabled = match.Enabled;
                                def.Priority = match.Priority > 0 ? match.Priority : def.Priority;
                                def.Username = match.Username ?? def.Username;
                                def.Password = match.Password ?? def.Password;
                                def.ClientId = match.ClientId ?? def.ClientId;
                                def.ClientSecret = match.ClientSecret ?? def.ClientSecret;
                                def.ApiKey = match.ApiKey ?? def.ApiKey;
                                def.PublishingMetadata = match.PublishingMetadata;
                                def.BoxArt2d = match.BoxArt2d;
                                def.BoxArt3d = match.BoxArt3d;
                                def.Screenshots = match.Screenshots;
                                def.TitleScreens = match.TitleScreens;
                                def.ClearLogos = match.ClearLogos;
                                def.VideoPreviews = match.VideoPreviews;
                                def.ManualsPdf = match.ManualsPdf;
                            }
                        }

                        var ordered = defaultScrapers.OrderBy(s => s.Priority).ToList();
                        PopulateScraperRuntimeStatus(ordered);

                        return new UnifiedMetadataSettingsModel
                        {
                            GenerateGamelistXml = loaded.GenerateGamelistXml,
                            Scrapers = ordered
                        };
                    }
                }
                catch (Exception ex)
                {
                    _logger?.Debug(ex, "Unable to read metadata_scrapers.json; using defaults.");
                }
            }

            var defaultsOrdered = defaultScrapers.OrderBy(s => s.Priority).ToList();
            PopulateScraperRuntimeStatus(defaultsOrdered);

            return new UnifiedMetadataSettingsModel
            {
                GenerateGamelistXml = _configService.MetadataGenerateGamelistXml,
                Scrapers = defaultsOrdered
            };
        }

        public UnifiedMetadataSettingsModel SaveUnifiedSettings(UnifiedMetadataSettingsModel model)
        {
            if (model == null)
            {
                return GetUnifiedSettings();
            }

            _configService.MetadataGenerateGamelistXml = model.GenerateGamelistXml;

            if (model.Scrapers != null)
            {
                var ss = model.Scrapers.FirstOrDefault(s => string.Equals(s.Id, "screenscraper", StringComparison.OrdinalIgnoreCase));
                if (ss != null)
                {
                    _configService.EnableScreenScraper = ss.Enabled;
                    _configService.ScreenScraperUsername = ss.Username?.Trim() ?? string.Empty;
                    _configService.ScreenScraperPassword = ss.Password?.Trim() ?? string.Empty;
                }

                var igdb = model.Scrapers.FirstOrDefault(s => string.Equals(s.Id, "igdb", StringComparison.OrdinalIgnoreCase));
                if (igdb != null)
                {
                    _configService.EnableIgdb = igdb.Enabled;
                    _configService.IgdbClientId = igdb.ClientId?.Trim() ?? string.Empty;
                    _configService.IgdbClientSecret = igdb.ClientSecret?.Trim() ?? string.Empty;
                }

                var tgdb = model.Scrapers.FirstOrDefault(s => string.Equals(s.Id, "thegamesdb", StringComparison.OrdinalIgnoreCase));
                if (tgdb != null)
                {
                    _configService.EnableTheGamesDb = tgdb.Enabled;
                    _configService.TheGamesDbApiKey = tgdb.ApiKey?.Trim() ?? string.Empty;
                }

                var libretro = model.Scrapers.FirstOrDefault(s => string.Equals(s.Id, "libretro_launchbox", StringComparison.OrdinalIgnoreCase));
                if (libretro != null)
                {
                    _configService.EnableLaunchBox = libretro.Enabled;
                }

                _configService.MetadataPublishingMetadata = model.Scrapers.Any(s => s.Enabled && s.PublishingMetadata);
                _configService.MetadataBoxArt2d = model.Scrapers.Any(s => s.Enabled && s.BoxArt2d);
                _configService.MetadataBoxArt3d = model.Scrapers.Any(s => s.Enabled && s.BoxArt3d);
                _configService.MetadataScreenshots = model.Scrapers.Any(s => s.Enabled && s.Screenshots);
                _configService.MetadataTitleScreens = model.Scrapers.Any(s => s.Enabled && s.TitleScreens);
                _configService.MetadataClearLogos = model.Scrapers.Any(s => s.Enabled && s.ClearLogos);
                _configService.MetadataVideoPreviews = model.Scrapers.Any(s => s.Enabled && s.VideoPreviews);
                _configService.MetadataManualsPdf = model.Scrapers.Any(s => s.Enabled && s.ManualsPdf);
            }

            PersistUnifiedSettings(model);

            ScraperCooldownUntil.Clear();
            ScraperCooldownReason.Clear();
            Igdb.IgdbMetadataProxy.ResetScreenScraperCooldown();

            Task.Run(() =>
            {
                try
                {
                    SyncAllPlatforms();
                }
                catch (Exception ex)
                {
                    _logger?.Warn(ex, "Background platform metadata sync failed after saving settings");
                }
            });

            return GetUnifiedSettings();
        }

        public MetadataScraperTestResultModel TestScraperConnection(MetadataScraperConfigModel scraper)
        {
            if (scraper == null || string.IsNullOrWhiteSpace(scraper.Id))
            {
                return new MetadataScraperTestResultModel
                {
                    Success = false,
                    Message = "Scraper configuration is required."
                };
            }

            if (_httpClient == null)
            {
                return new MetadataScraperTestResultModel
                {
                    Success = false,
                    Message = "HTTP client is unavailable."
                };
            }

            var id = scraper.Id.Trim().ToLowerInvariant();
            try
            {
                if (id == "screenscraper")
                {
                    if (string.IsNullOrWhiteSpace(scraper.Username) || string.IsNullOrWhiteSpace(scraper.Password))
                    {
                        return new MetadataScraperTestResultModel
                        {
                            Success = false,
                            Message = "ScreenScraper username and password are required."
                        };
                    }

                    var devId = Environment.GetEnvironmentVariable("CONTROLLARR_SCREENSCRAPER_DEVID")?.Trim();
                    var devPass = Environment.GetEnvironmentVariable("CONTROLLARR_SCREENSCRAPER_DEVPASSWORD")?.Trim();
                    var devParams = !string.IsNullOrWhiteSpace(devId) && !string.IsNullOrWhiteSpace(devPass)
                        ? $"&devid={Uri.EscapeDataString(devId)}&devpassword={Uri.EscapeDataString(devPass)}"
                        : string.Empty;

                    var url = $"https://api.screenscraper.fr/api2/ssuserInfos.php?output=json{devParams}&ssid={Uri.EscapeDataString(scraper.Username)}&sspassword={Uri.EscapeDataString(scraper.Password)}&softname=Controllarr";
                    var req = new HttpRequest(url) { SuppressHttpError = true };
                    var resp = _httpClient.Execute(req);
                    if (resp == null)
                    {
                        return new MetadataScraperTestResultModel { Success = false, Message = "No response from ScreenScraper.fr." };
                    }

                    var trimmed = (resp.Content ?? string.Empty).Trim();
                    if (!trimmed.StartsWith("{", StringComparison.Ordinal))
                    {
                        var singleLine = trimmed.Replace("\r", " ").Replace("\n", " ").Trim();
                        return new MetadataScraperTestResultModel
                        {
                            Success = false,
                            Message = string.IsNullOrWhiteSpace(singleLine) ? $"HTTP {(int)resp.StatusCode}" : singleLine
                        };
                    }

                    using var doc = JsonDocument.Parse(trimmed);
                    if (doc.RootElement.TryGetProperty("response", out var respEl) &&
                        respEl.TryGetProperty("ssuser", out _))
                    {
                        UpdateScreenScraperUserLimits(respEl);
                        return new MetadataScraperTestResultModel
                        {
                            Success = true,
                            Message = "Connected to ScreenScraper.fr.",
                            QuotaSummary = ScraperQuotaSummary.TryGetValue("screenscraper", out var quota) ? quota : string.Empty
                        };
                    }

                    return new MetadataScraperTestResultModel
                    {
                        Success = false,
                        Message = $"Unexpected response from ScreenScraper.fr (HTTP {(int)resp.StatusCode})."
                    };
                }

                if (id == "igdb")
                {
                    if (string.IsNullOrWhiteSpace(scraper.ClientId) || string.IsNullOrWhiteSpace(scraper.ClientSecret))
                    {
                        return new MetadataScraperTestResultModel
                        {
                            Success = false,
                            Message = "Twitch / IGDB Client ID and Client Secret are required."
                        };
                    }

                    var tokenUrl = $"https://id.twitch.tv/oauth2/token?client_id={Uri.EscapeDataString(scraper.ClientId)}&client_secret={Uri.EscapeDataString(scraper.ClientSecret)}&grant_type=client_credentials";
                    var req = new HttpRequest(tokenUrl) { Method = HttpMethod.Post, SuppressHttpError = true };
                    var resp = _httpClient.Execute(req);
                    if (resp != null && !resp.HasHttpError && !string.IsNullOrWhiteSpace(resp.Content))
                    {
                        using var doc = JsonDocument.Parse(resp.Content);
                        if (doc.RootElement.TryGetProperty("access_token", out _))
                        {
                            return new MetadataScraperTestResultModel
                            {
                                Success = true,
                                Message = "Connected to Twitch / IGDB API."
                            };
                        }
                    }

                    return new MetadataScraperTestResultModel
                    {
                        Success = false,
                        Message = resp != null ? $"Twitch / IGDB auth failed (HTTP {(int)resp.StatusCode})." : "No response from Twitch / IGDB."
                    };
                }

                if (id == "thegamesdb")
                {
                    if (string.IsNullOrWhiteSpace(scraper.ApiKey))
                    {
                        return new MetadataScraperTestResultModel
                        {
                            Success = false,
                            Message = "TheGamesDB API Key is required."
                        };
                    }

                    var url = $"https://api.thegamesdb.net/v1/Platforms?apikey={Uri.EscapeDataString(scraper.ApiKey)}";
                    var req = new HttpRequest(url) { SuppressHttpError = true };
                    var resp = _httpClient.Execute(req);
                    if (resp != null && !resp.HasHttpError && !string.IsNullOrWhiteSpace(resp.Content))
                    {
                        using var doc = JsonDocument.Parse(resp.Content);
                        UpdateTheGamesDbMonthlyAllowance(doc.RootElement);
                        return new MetadataScraperTestResultModel
                        {
                            Success = true,
                            Message = "Connected to TheGamesDB.",
                            QuotaSummary = ScraperQuotaSummary.TryGetValue("thegamesdb", out var quota) ? quota : string.Empty
                        };
                    }

                    return new MetadataScraperTestResultModel
                    {
                        Success = false,
                        Message = resp != null ? $"TheGamesDB returned HTTP {(int)resp.StatusCode}." : "No response from TheGamesDB."
                    };
                }

                if (id == "libretro_launchbox")
                {
                    var req = new HttpRequest("https://thumbnails.libretro.com/") { SuppressHttpError = true };
                    var resp = _httpClient.Execute(req);
                    var ok = resp != null && !resp.HasHttpError;
                    return new MetadataScraperTestResultModel
                    {
                        Success = ok,
                        Message = ok
                            ? "Connected to Libretro Thumbnails CDN."
                            : (resp != null ? $"Libretro CDN returned HTTP {(int)resp.StatusCode}." : "No response from Libretro CDN.")
                    };
                }

                return new MetadataScraperTestResultModel
                {
                    Success = false,
                    Message = $"Unknown scraper '{scraper.Id}'."
                };
            }
            catch (Exception ex)
            {
                return new MetadataScraperTestResultModel
                {
                    Success = false,
                    Message = ex.Message
                };
            }
        }

        private void PersistUnifiedSettings(UnifiedMetadataSettingsModel model)
        {
            var settingsPath = GetSettingsFilePath();
            if (string.IsNullOrWhiteSpace(settingsPath) || model == null)
            {
                return;
            }

            try
            {
                var dir = Path.GetDirectoryName(settingsPath);
                if (!string.IsNullOrWhiteSpace(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                var json = JsonSerializer.Serialize(model, new JsonSerializerOptions { WriteIndented = true });
                File.WriteAllText(settingsPath, json);
            }
            catch (Exception ex)
            {
                _logger?.Warn(ex, "Unable to persist metadata_scrapers.json");
            }
        }

        public MetadataSourceConfigModel GetMetadataSources()
        {
            return new MetadataSourceConfigModel
            {
                EnableNoIntroLibretro = true,
                EnableHtgdbSmdb = true,
                EnableLaunchBox = _configService.EnableLaunchBox,
                EnableIgdb = _configService.EnableIgdb,
                IgdbClientId = _configService.IgdbClientId ?? string.Empty,
                IgdbClientSecret = _configService.IgdbClientSecret ?? string.Empty,
                EnableScreenScraper = _configService.EnableScreenScraper,
                ScreenScraperUsername = _configService.ScreenScraperUsername ?? string.Empty,
                ScreenScraperPassword = _configService.ScreenScraperPassword ?? string.Empty,
                EnableTheGamesDb = _configService.EnableTheGamesDb,
                TheGamesDbApiKey = _configService.TheGamesDbApiKey ?? string.Empty
            };
        }

        public MetadataSourceConfigModel SaveMetadataSources(MetadataSourceConfigModel config)
        {
            if (config == null)
            {
                return GetMetadataSources();
            }

            _configService.EnableLaunchBox = config.EnableLaunchBox;
            _configService.EnableIgdb = config.EnableIgdb;
            _configService.IgdbClientId = config.IgdbClientId?.Trim() ?? string.Empty;
            _configService.IgdbClientSecret = config.IgdbClientSecret?.Trim() ?? string.Empty;
            _configService.EnableScreenScraper = config.EnableScreenScraper;
            _configService.ScreenScraperUsername = config.ScreenScraperUsername?.Trim() ?? string.Empty;
            _configService.ScreenScraperPassword = config.ScreenScraperPassword?.Trim() ?? string.Empty;
            _configService.EnableTheGamesDb = config.EnableTheGamesDb;
            _configService.TheGamesDbApiKey = config.TheGamesDbApiKey?.Trim() ?? string.Empty;

            var unified = GetUnifiedSettings();
            if (unified.Scrapers != null)
            {
                var ss = unified.Scrapers.FirstOrDefault(s => string.Equals(s.Id, "screenscraper", StringComparison.OrdinalIgnoreCase));
                if (ss != null)
                {
                    ss.Enabled = _configService.EnableScreenScraper;
                    ss.Username = _configService.ScreenScraperUsername;
                    ss.Password = _configService.ScreenScraperPassword;
                }

                var igdb = unified.Scrapers.FirstOrDefault(s => string.Equals(s.Id, "igdb", StringComparison.OrdinalIgnoreCase));
                if (igdb != null)
                {
                    igdb.Enabled = _configService.EnableIgdb;
                    igdb.ClientId = _configService.IgdbClientId;
                    igdb.ClientSecret = _configService.IgdbClientSecret;
                }

                var tgdb = unified.Scrapers.FirstOrDefault(s => string.Equals(s.Id, "thegamesdb", StringComparison.OrdinalIgnoreCase));
                if (tgdb != null)
                {
                    tgdb.Enabled = _configService.EnableTheGamesDb;
                    tgdb.ApiKey = _configService.TheGamesDbApiKey;
                }

                var libretro = unified.Scrapers.FirstOrDefault(s => string.Equals(s.Id, "libretro_launchbox", StringComparison.OrdinalIgnoreCase));
                if (libretro != null)
                {
                    libretro.Enabled = _configService.EnableLaunchBox;
                }

                PersistUnifiedSettings(unified);
            }

            ScraperCooldownUntil.Clear();
            ScraperCooldownReason.Clear();
            Igdb.IgdbMetadataProxy.ResetScreenScraperCooldown();

            return GetMetadataSources();
        }

        public GameMediaAssetSettingsModel GetMediaAssetSettings()
        {
            return new GameMediaAssetSettingsModel
            {
                BoxArt2d = _configService.MetadataBoxArt2d,
                BoxArt3d = _configService.MetadataBoxArt3d,
                TitleScreens = _configService.MetadataTitleScreens,
                Screenshots = _configService.MetadataScreenshots,
                ClearLogos = _configService.MetadataClearLogos,
                MediaScans = _configService.MetadataMediaScans,
                VideoPreviews = _configService.MetadataVideoPreviews,
                ManualsPdf = _configService.MetadataManualsPdf,
                PublishingMetadata = _configService.MetadataPublishingMetadata,
                GenerateGamelistXml = _configService.MetadataGenerateGamelistXml
            };
        }

        public GameMediaAssetSettingsModel SaveMediaAssetSettings(GameMediaAssetSettingsModel settings)
        {
            if (settings == null)
            {
                return GetMediaAssetSettings();
            }

            _configService.MetadataBoxArt2d = settings.BoxArt2d;
            _configService.MetadataBoxArt3d = settings.BoxArt3d;
            _configService.MetadataTitleScreens = settings.TitleScreens;
            _configService.MetadataScreenshots = settings.Screenshots;
            _configService.MetadataClearLogos = settings.ClearLogos;
            _configService.MetadataMediaScans = settings.MediaScans;
            _configService.MetadataVideoPreviews = settings.VideoPreviews;
            _configService.MetadataManualsPdf = settings.ManualsPdf;
            _configService.MetadataPublishingMetadata = settings.PublishingMetadata;
            _configService.MetadataGenerateGamelistXml = settings.GenerateGamelistXml;

            var unified = GetUnifiedSettings();
            unified.GenerateGamelistXml = settings.GenerateGamelistXml;
            if (unified.Scrapers != null)
            {
                foreach (var scraper in unified.Scrapers)
                {
                    scraper.BoxArt2d = settings.BoxArt2d;
                    scraper.BoxArt3d = settings.BoxArt3d;
                    scraper.TitleScreens = settings.TitleScreens;
                    scraper.Screenshots = settings.Screenshots;
                    scraper.ClearLogos = settings.ClearLogos;
                    scraper.VideoPreviews = settings.VideoPreviews;
                    scraper.ManualsPdf = settings.ManualsPdf;
                    scraper.PublishingMetadata = settings.PublishingMetadata;
                }

                PersistUnifiedSettings(unified);
            }

            SyncAllPlatforms();

            return GetMediaAssetSettings();
        }

        public List<DatFile> GetDatFiles()
        {
            return _datCacheService?.GetAllDatFiles() ?? new List<DatFile>();
        }

        public DatVerificationMatrixModel GetDatVerificationMatrix()
        {
            var result = new DatVerificationMatrixModel();
            var datFiles = _datCacheService?.GetAllDatFiles() ?? new List<DatFile>();
            var entryStats = (_datCacheService?.GetDatFileEntryStats() ?? new List<DatFileEntryStats>())
                .ToDictionary(s => s.DatFileId);
            var librarySeries = _seriesService?.GetAllSeries() ?? new List<Series>();

            var librarySlugs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var rowsByKey = new Dictionary<string, DatVerificationMatrixRowModel>(StringComparer.OrdinalIgnoreCase);

            foreach (var series in librarySeries)
            {
                if (series == null)
                {
                    continue;
                }

                var normalizedSlug = PlatformCompatibilityValidator.NormalizePlatformSlug(series.TitleSlug, series.Title);
                var platformKey = !string.IsNullOrWhiteSpace(normalizedSlug) ? normalizedSlug : $"series:{series.Id}";
                librarySlugs.Add(platformKey);

                if (!rowsByKey.ContainsKey(platformKey))
                {
                    var canonicalName = !string.IsNullOrWhiteSpace(normalizedSlug) &&
                                        PlatformCatalogService.CanonicalPlatformNames.TryGetValue(normalizedSlug, out var knownName)
                        ? knownName
                        : series.Title;

                    rowsByKey[platformKey] = new DatVerificationMatrixRowModel
                    {
                        PlatformKey = platformKey,
                        PlatformSlug = normalizedSlug ?? string.Empty,
                        PlatformName = !string.IsNullOrWhiteSpace(canonicalName) ? canonicalName : series.Title,
                        InLibrary = true
                    };
                }
            }

            foreach (var datFile in datFiles)
            {
                if (datFile == null)
                {
                    continue;
                }

                entryStats.TryGetValue(datFile.Id, out var stats);
                var count = stats?.TotalEntries ?? 0;
                if (count == 0)
                {
                    continue;
                }

                var (platformKey, platformSlug, platformName) = ResolveDatPlatformIdentity(datFile);

                if (!rowsByKey.TryGetValue(platformKey, out var row))
                {
                    row = new DatVerificationMatrixRowModel
                    {
                        PlatformKey = platformKey,
                        PlatformSlug = platformSlug ?? string.Empty,
                        PlatformName = platformName,
                        InLibrary = !string.IsNullOrWhiteSpace(platformSlug) && librarySlugs.Contains(platformSlug)
                    };
                    rowsByKey[platformKey] = row;
                }
                else if (string.IsNullOrWhiteSpace(row.PlatformSlug) && !string.IsNullOrWhiteSpace(platformSlug))
                {
                    row.PlatformSlug = platformSlug;
                }

                var sourceType = ClassifyDatSource(datFile);
                switch (sourceType)
                {
                    case "No-Intro":
                        row.HasNoIntro = true;
                        break;
                    case "Redump":
                        row.HasRedump = true;
                        break;
                    case "HTGDB / SMDB":
                        row.HasSmdb = true;
                        break;
                    case "TOSEC":
                        row.HasTosec = true;
                        break;
                    default:
                        if (!string.IsNullOrWhiteSpace(sourceType) &&
                            !row.SupplementalSources.Contains(sourceType, StringComparer.OrdinalIgnoreCase))
                        {
                            row.SupplementalSources.Add(sourceType);
                        }

                        break;
                }

                row.Databases.Add(new DatDatabaseSummaryModel
                {
                    Id = datFile.Id,
                    Name = datFile.Name ?? string.Empty,
                    SourceType = sourceType,
                    Category = datFile.Category ?? string.Empty,
                    Version = datFile.Version ?? string.Empty,
                    EntryCount = count,
                    CreatedAt = datFile.CreatedAt
                });

                row.TotalEntries += count;
                row.Crc32Count += stats?.Crc32Count ?? 0;
                row.Md5Count += stats?.Md5Count ?? 0;
                row.Sha1Count += stats?.Sha1Count ?? 0;
                row.Sha256Count += stats?.Sha256Count ?? 0;
                row.ChdSha1Count += stats?.ChdSha1Count ?? 0;

                if (datFile.CreatedAt > DateTime.MinValue &&
                    (!row.LastUpdatedUtc.HasValue || datFile.CreatedAt > row.LastUpdatedUtc.Value))
                {
                    row.LastUpdatedUtc = datFile.CreatedAt;
                }
            }

            result.Rows = rowsByKey.Values
                .OrderByDescending(r => r.InLibrary)
                .ThenByDescending(r => r.Databases.Count > 0)
                .ThenBy(r => r.PlatformName, StringComparer.OrdinalIgnoreCase)
                .ToList();

            foreach (var row in result.Rows)
            {
                row.Databases = row.Databases
                    .OrderByDescending(d => d.EntryCount)
                    .ThenBy(d => d.Name, StringComparer.OrdinalIgnoreCase)
                    .ToList();

                row.SupplementalSources.Sort(StringComparer.OrdinalIgnoreCase);

                if (row.Databases.Count > 0)
                {
                    result.CachedPlatformCount++;
                }

                result.TotalDatabases += row.Databases.Count;
                result.TotalVerifiedEntries += row.TotalEntries;
                result.TotalCrc32 += row.Crc32Count;
                result.TotalMd5 += row.Md5Count;
                result.TotalSha1 += row.Sha1Count;
                result.TotalSha256 += row.Sha256Count;
                result.TotalChdSha1 += row.ChdSha1Count;
            }

            return result;
        }

        public List<DatVerificationEntrySampleModel> GetDatVerificationEntries(string platformKey, string query = null, int limit = 50)
        {
            if (string.IsNullOrWhiteSpace(platformKey) || _datCacheService == null)
            {
                return new List<DatVerificationEntrySampleModel>();
            }

            var datFiles = _datCacheService.GetAllDatFiles() ?? new List<DatFile>();
            var matchingFiles = new Dictionary<int, string>();

            foreach (var datFile in datFiles)
            {
                if (datFile == null)
                {
                    continue;
                }

                var (resolvedKey, _, _) = ResolveDatPlatformIdentity(datFile);
                if (string.Equals(resolvedKey, platformKey.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    matchingFiles[datFile.Id] = datFile.Name ?? string.Empty;
                }
            }

            if (matchingFiles.Count == 0)
            {
                return new List<DatVerificationEntrySampleModel>();
            }

            var entries = _datCacheService.SearchEntriesForDatFiles(matchingFiles.Keys.ToList(), query, limit) ?? new List<DatEntry>();

            return entries.Select(e => new DatVerificationEntrySampleModel
            {
                Id = e.Id,
                GameName = e.GameName ?? string.Empty,
                RomName = e.RomName ?? string.Empty,
                Region = e.Region ?? string.Empty,
                Size = e.Size,
                SourceDatabase = matchingFiles.TryGetValue(e.DatFileId, out var dbName) ? dbName : string.Empty,
                Crc32 = !string.IsNullOrWhiteSpace(e.Crc32) && !string.Equals(e.Crc32.Trim(), "00000000", StringComparison.OrdinalIgnoreCase)
                    ? e.Crc32.Trim().ToLowerInvariant()
                    : string.Empty,
                Md5 = e.Md5?.Trim().ToLowerInvariant() ?? string.Empty,
                Sha1 = e.Sha1?.Trim().ToLowerInvariant() ?? string.Empty,
                Sha256 = e.Sha256?.Trim().ToLowerInvariant() ?? string.Empty,
                ChdSha1 = e.ChdSha1?.Trim().ToLowerInvariant() ?? string.Empty
            }).ToList();
        }

        private (string PlatformKey, string PlatformSlug, string PlatformName) ResolveDatPlatformIdentity(DatFile datFile)
        {
            var desc = (datFile.Description ?? string.Empty).Trim();
            var name = (datFile.Name ?? string.Empty).Trim();

            if (!string.IsNullOrWhiteSpace(desc) && PlatformCatalogService.KnownPlatformSlugs.Contains(desc))
            {
                var slug = desc.ToLowerInvariant();
                var platformName = ResolvePlatformDisplayName(slug, desc);
                return (slug, slug, platformName);
            }

            var inferred = _gameCatalogService?.InferPlatformForText($"{name} {desc}");
            if (inferred != null && !string.IsNullOrWhiteSpace(inferred.Slug))
            {
                var slug = inferred.Slug.Trim().ToLowerInvariant();
                var platformName = !string.IsNullOrWhiteSpace(inferred.Name)
                    ? inferred.Name
                    : ResolvePlatformDisplayName(slug, name);
                return (slug, slug, platformName);
            }

            var normalizedSlug = PlatformCompatibilityValidator.NormalizePlatformSlug(desc, name);
            if (!string.IsNullOrWhiteSpace(normalizedSlug) &&
                (PlatformCatalogService.KnownPlatformSlugs.Contains(normalizedSlug) ||
                 PlatformCatalogService.CanonicalPlatformNames.ContainsKey(normalizedSlug)))
            {
                return (normalizedSlug, normalizedSlug, ResolvePlatformDisplayName(normalizedSlug, name));
            }

            var fallbackName = !string.IsNullOrWhiteSpace(desc) &&
                               !desc.Equals("Hardware Target Game Database (SMDB)", StringComparison.OrdinalIgnoreCase)
                ? desc
                : (!string.IsNullOrWhiteSpace(name) ? name : $"Database #{datFile.Id}");

            return ($"dat:{datFile.Id}", string.Empty, fallbackName);
        }

        private string ResolvePlatformDisplayName(string slug, string fallback)
        {
            if (PlatformCatalogService.CanonicalPlatformNames.TryGetValue(slug, out var canonical) &&
                !string.IsNullOrWhiteSpace(canonical))
            {
                return canonical;
            }

            if (_gameCatalogService != null &&
                _gameCatalogService.TryGetPlatformEntryBySlug(slug, out var entry) &&
                !string.IsNullOrWhiteSpace(entry?.Name))
            {
                return entry.Name;
            }

            return !string.IsNullOrWhiteSpace(fallback) ? fallback : slug;
        }

        private static string ClassifyDatSource(DatFile datFile)
        {
            var category = (datFile.Category ?? string.Empty).Trim();
            var name = (datFile.Name ?? string.Empty).Trim();
            var author = (datFile.Author ?? string.Empty).Trim();

            return ClassifySourceText($"{category} {name}") ??
                   ClassifySourceText(author) ??
                   (!string.IsNullOrWhiteSpace(category) ? category : "Custom DAT");
        }

        private static string ClassifySourceText(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return null;
            }

            if (text.Contains("No-Intro", StringComparison.OrdinalIgnoreCase))
            {
                return "No-Intro";
            }

            if (text.Contains("Redump", StringComparison.OrdinalIgnoreCase))
            {
                return "Redump";
            }

            if (text.Contains("SMDB", StringComparison.OrdinalIgnoreCase) ||
                text.Contains("SmokeMonster", StringComparison.OrdinalIgnoreCase) ||
                text.Contains("HTGDB", StringComparison.OrdinalIgnoreCase))
            {
                return "HTGDB / SMDB";
            }

            if (text.Contains("TOSEC", StringComparison.OrdinalIgnoreCase))
            {
                return "TOSEC";
            }

            if (text.Contains("NSWDB", StringComparison.OrdinalIgnoreCase))
            {
                return "NSWDB";
            }

            if (text.Contains("GameTDB", StringComparison.OrdinalIgnoreCase))
            {
                return "GameTDB";
            }

            if (text.Contains("FBNeo", StringComparison.OrdinalIgnoreCase))
            {
                return "FBNeo";
            }

            if (text.Contains("Homebrew", StringComparison.OrdinalIgnoreCase) ||
                text.Contains("Aftermarket", StringComparison.OrdinalIgnoreCase))
            {
                return "Homebrew";
            }

            if (text.Contains("Hacks", StringComparison.OrdinalIgnoreCase))
            {
                return "ROM Hacks";
            }

            if (text.Contains("Libretro", StringComparison.OrdinalIgnoreCase))
            {
                return "Libretro";
            }

            return null;
        }

        public DatImportResultModel ImportDatOrSmdb(DatImportRequestModel request)
        {
            if (request == null || _datCacheService == null)
            {
                return new DatImportResultModel { EntryCount = 0 };
            }

            var content = request.Content;
            var effectiveName = !string.IsNullOrWhiteSpace(request.FileName)
                ? request.FileName.Trim()
                : (!string.IsNullOrWhiteSpace(request.FilePath) ? Path.GetFileName(request.FilePath.Trim()) : "Imported Catalog");

            if (string.IsNullOrWhiteSpace(content) && !string.IsNullOrWhiteSpace(request.FilePath))
            {
                var path = request.FilePath.Trim();
                if (_diskProvider != null && _diskProvider.FileExists(path))
                {
                    content = _diskProvider.ReadAllText(path);
                }
                else if (File.Exists(path))
                {
                    content = File.ReadAllText(path);
                }
            }

            if (string.IsNullOrWhiteSpace(content))
            {
                return new DatImportResultModel { EntryCount = 0 };
            }

            var isSmdb = string.Equals(request.Format, "smdb", StringComparison.OrdinalIgnoreCase) ||
                         effectiveName.EndsWith(".txt", StringComparison.OrdinalIgnoreCase) ||
                         effectiveName.EndsWith(".smdb", StringComparison.OrdinalIgnoreCase) ||
                         (!content.TrimStart().StartsWith("<", StringComparison.Ordinal) &&
                          !content.Contains("clrmamepro", StringComparison.OrdinalIgnoreCase) &&
                          content.Contains('\t'));

            using (var stream = new MemoryStream(Encoding.UTF8.GetBytes(content)))
            {
                var (datFile, entries) = isSmdb && _smdbParserService != null
                    ? _smdbParserService.Parse(stream, Path.GetFileNameWithoutExtension(effectiveName))
                    : (_datParserService != null ? _datParserService.Parse(stream) : (new DatFile { CreatedAt = DateTime.UtcNow }, new List<DatEntry>()));

                if (string.IsNullOrWhiteSpace(datFile.Name))
                {
                    datFile.Name = Path.GetFileNameWithoutExtension(effectiveName);
                }

                var metadataText = $"{datFile.Name} {datFile.Description} {effectiveName}";
                var matchedPlatform = _gameCatalogService?.InferPlatformForText(metadataText);
                if (matchedPlatform == null && IsUnsupportedArcadeOrComputerPlatform(metadataText))
                {
                    _logger?.Warn("Skipping manual DAT/SMDB import '{0}': arcade and computer platforms are not supported.", effectiveName);
                    return new DatImportResultModel { EntryCount = 0 };
                }

                if (matchedPlatform != null)
                {
                    datFile.Description = matchedPlatform.Slug;
                }

                var inserted = _datCacheService.Insert(datFile, entries);
                _gameCatalogService?.InvalidatePlatformCache(matchedPlatform?.TvdbId);

                return new DatImportResultModel
                {
                    DatFile = inserted,
                    EntryCount = entries.Count
                };
            }
        }

        public static bool IsUnsupportedArcadeOrComputerPlatform(string text)
        {
            return !string.IsNullOrWhiteSpace(text) && UnsupportedArcadeOrComputerPlatformRegex.IsMatch(text);
        }

        public void ScrapeMediaAssetsForImportedRom(Series platform, EpisodeFile romFile, Episode game)
        {
            if (platform == null || string.IsNullOrWhiteSpace(platform.Path) || romFile == null || string.IsNullOrWhiteSpace(romFile.RelativePath))
            {
                return;
            }

            var cleanFileStem = Path.GetFileNameWithoutExtension(romFile.RelativePath);
            var gameTitle = game?.Title ?? cleanFileStem;
            var settings = GetUnifiedSettings();
            var enabledScrapers = (settings.Scrapers ?? new List<MetadataScraperConfigModel>())
                .Where(s => s.Enabled)
                .OrderBy(s => s.Priority)
                .ToList();

            if (enabledScrapers.Count == 0 || _httpClient == null)
            {
                return;
            }

            PlatformCatalogEntry platformEntry = null;
            _gameCatalogService?.TryGetPlatformEntry(platform.TvdbId, out platformEntry);
            if (platformEntry == null && !string.IsNullOrWhiteSpace(platform.TitleSlug))
            {
                _gameCatalogService?.TryGetPlatformEntryBySlug(platform.TitleSlug, out platformEntry);
            }

            var mediaRoot = Path.Combine(platform.Path, "media");

            foreach (var scraper in enabledScrapers)
            {
                var needBox2d = scraper.BoxArt2d && !AssetExists(mediaRoot, "box2d", cleanFileStem, ".png");
                var needBox3d = scraper.BoxArt3d && !AssetExists(mediaRoot, "box3d", cleanFileStem, ".png");
                var needScreenshots = scraper.Screenshots && !AssetExists(mediaRoot, "screenshots", cleanFileStem, ".png");
                var needTitleScreens = scraper.TitleScreens && !AssetExists(mediaRoot, "titlescreens", cleanFileStem, ".png");
                var needMarquee = scraper.ClearLogos && !AssetExists(mediaRoot, "marquee", cleanFileStem, ".png");
                var needVideo = scraper.VideoPreviews && !AssetExists(mediaRoot, "videos", cleanFileStem, ".mp4");
                var needManual = scraper.ManualsPdf && !AssetExists(mediaRoot, "manuals", cleanFileStem, ".pdf");

                if (!needBox2d && !needBox3d && !needScreenshots && !needTitleScreens && !needMarquee && !needVideo && !needManual)
                {
                    break;
                }

                if (!TryAcquireRateLimitSlot(scraper.Id))
                {
                    _logger?.Debug("Rate-limit or cooldown active for {0}; cascading to next priority scraper.", scraper.Name);
                    continue;
                }

                try
                {
                    var assetUrls = ResolveScraperAssetUrls(scraper, platformEntry, gameTitle, cleanFileStem);

                    if (needBox2d && assetUrls.TryGetValue("box2d", out var box2dUrl))
                    {
                        DownloadAssetToDisk(scraper.Id, box2dUrl, Path.Combine(mediaRoot, "box2d", $"{cleanFileStem}.png"));
                    }

                    if (needBox3d && assetUrls.TryGetValue("box3d", out var box3dUrl))
                    {
                        DownloadAssetToDisk(scraper.Id, box3dUrl, Path.Combine(mediaRoot, "box3d", $"{cleanFileStem}.png"));
                    }

                    if (needScreenshots && assetUrls.TryGetValue("screenshots", out var ssUrl))
                    {
                        DownloadAssetToDisk(scraper.Id, ssUrl, Path.Combine(mediaRoot, "screenshots", $"{cleanFileStem}.png"));
                    }

                    if (needTitleScreens && assetUrls.TryGetValue("titlescreens", out var titleUrl))
                    {
                        DownloadAssetToDisk(scraper.Id, titleUrl, Path.Combine(mediaRoot, "titlescreens", $"{cleanFileStem}.png"));
                    }

                    if (needMarquee && assetUrls.TryGetValue("marquee", out var marqueeUrl))
                    {
                        DownloadAssetToDisk(scraper.Id, marqueeUrl, Path.Combine(mediaRoot, "marquee", $"{cleanFileStem}.png"));
                    }

                    if (needVideo && assetUrls.TryGetValue("videos", out var videoUrl))
                    {
                        DownloadAssetToDisk(scraper.Id, videoUrl, Path.Combine(mediaRoot, "videos", $"{cleanFileStem}.mp4"));
                    }

                    if (needManual && assetUrls.TryGetValue("manuals", out var manualUrl))
                    {
                        DownloadAssetToDisk(scraper.Id, manualUrl, Path.Combine(mediaRoot, "manuals", $"{cleanFileStem}.pdf"));
                    }
                }
                catch (Exception ex)
                {
                    _logger?.Debug(ex, "Scraper {0} failed while gathering assets for {1}; moving to next priority scraper.", scraper.Name, gameTitle);
                    RegisterScraperCooldown(scraper.Id, TimeSpan.FromSeconds(15));
                }
            }
        }

        public GameMediaMetadataModel GetGameMediaMetadata(int gameId)
        {
            var result = new GameMediaMetadataModel
            {
                GameId = gameId
            };

            if (!TryLoadGameMediaContext(gameId, out var game, out var platform, out var romFile))
            {
                return result;
            }

            result.PlatformId = platform.Id;

            var gamelistEntry = FindMatchingGamelistEntry(platform, game, romFile);
            if (gamelistEntry != null)
            {
                result.Description = gamelistEntry.Description;
                result.ReleaseDate = FormatGamelistReleaseDate(gamelistEntry.ReleaseDate);
                result.Genre = gamelistEntry.Genre;
                result.Players = gamelistEntry.Players;
                result.Rating = gamelistEntry.Rating;

                var platformManufacturer = platform.Network?.Replace(" (Platform)", string.Empty).Trim();
                var isSyntheticDeveloper =
                    !string.IsNullOrWhiteSpace(gamelistEntry.Developer) &&
                    !string.IsNullOrWhiteSpace(gamelistEntry.Publisher) &&
                    string.Equals(gamelistEntry.Developer, gamelistEntry.Publisher, StringComparison.OrdinalIgnoreCase) &&
                    ((!string.IsNullOrWhiteSpace(platformManufacturer) &&
                      string.Equals(gamelistEntry.Developer, platformManufacturer, StringComparison.OrdinalIgnoreCase)) ||
                     (!string.IsNullOrWhiteSpace(platform.Title) &&
                      string.Equals(gamelistEntry.Developer, platform.Title, StringComparison.OrdinalIgnoreCase)));

                if (!isSyntheticDeveloper)
                {
                    result.Developer = gamelistEntry.Developer;
                    result.Publisher = gamelistEntry.Publisher;
                }
            }

            result.Box2dUrl = BuildAssetEndpointUrl(gameId, "box2d", ResolveGameMediaAssetPathInternal(platform, game, romFile, gamelistEntry, "box2d"));
            result.Box3dUrl = BuildAssetEndpointUrl(gameId, "box3d", ResolveGameMediaAssetPathInternal(platform, game, romFile, gamelistEntry, "box3d"));
            result.MarqueeUrl = BuildAssetEndpointUrl(gameId, "marquee", ResolveGameMediaAssetPathInternal(platform, game, romFile, gamelistEntry, "marquee"));
            result.ScreenshotUrl = BuildAssetEndpointUrl(gameId, "screenshots", ResolveGameMediaAssetPathInternal(platform, game, romFile, gamelistEntry, "screenshots"));
            result.TitleScreenUrl = BuildAssetEndpointUrl(gameId, "titlescreens", ResolveGameMediaAssetPathInternal(platform, game, romFile, gamelistEntry, "titlescreens"));
            result.VideoUrl = BuildAssetEndpointUrl(gameId, "videos", ResolveGameMediaAssetPathInternal(platform, game, romFile, gamelistEntry, "videos"));
            result.ManualUrl = BuildAssetEndpointUrl(gameId, "manuals", ResolveGameMediaAssetPathInternal(platform, game, romFile, gamelistEntry, "manuals"));

            result.HasAnyAssets =
                result.Box2dUrl != null ||
                result.Box3dUrl != null ||
                result.MarqueeUrl != null ||
                result.ScreenshotUrl != null ||
                result.TitleScreenUrl != null ||
                result.VideoUrl != null ||
                result.ManualUrl != null;

            return result;
        }

        public string ResolveGameMediaAssetPath(int gameId, string assetType)
        {
            if (string.IsNullOrWhiteSpace(assetType) ||
                !TryLoadGameMediaContext(gameId, out var game, out var platform, out var romFile))
            {
                return null;
            }

            var gamelistEntry = FindMatchingGamelistEntry(platform, game, romFile);
            return ResolveGameMediaAssetPathInternal(platform, game, romFile, gamelistEntry, assetType);
        }

        public Stream OpenGameMediaAssetStream(int gameId, string assetType, out string contentType)
        {
            contentType = "application/octet-stream";

            var assetPath = ResolveGameMediaAssetPath(gameId, assetType);
            if (string.IsNullOrWhiteSpace(assetPath) || !File.Exists(assetPath))
            {
                return null;
            }

            contentType = Path.GetExtension(assetPath)?.ToLowerInvariant() switch
            {
                ".png" => "image/png",
                ".jpg" => "image/jpeg",
                ".jpeg" => "image/jpeg",
                ".webp" => "image/webp",
                ".mp4" => "video/mp4",
                ".webm" => "video/webm",
                ".pdf" => "application/pdf",
                _ => "application/octet-stream"
            };

            return new FileStream(assetPath, FileMode.Open, FileAccess.Read, FileShare.Read);
        }

        public void SyncAllPlatforms()
        {
            if (_seriesService == null || !_configService.MetadataGenerateGamelistXml)
            {
                return;
            }

            var allPlatforms = _seriesService.GetAllSeries() ?? new List<Series>();
            foreach (var platform in allPlatforms)
            {
                try
                {
                    GeneratePlatformGamelistXml(platform);
                }
                catch (Exception ex)
                {
                    _logger?.Warn(ex, "Unable to generate gamelist.xml for platform {0}", platform?.Title);
                }
            }
        }

        public string GeneratePlatformGamelistXml(Series platform)
        {
            if (platform == null || string.IsNullOrWhiteSpace(platform.Path) || !_configService.MetadataGenerateGamelistXml)
            {
                return null;
            }

            if (_diskProvider != null && !_diskProvider.FolderExists(platform.Path))
            {
                return null;
            }

            var romFiles = _mediaFileService?.GetFilesBySeries(platform.Id) ?? new List<EpisodeFile>();
            var games = _episodeService?.GetEpisodeBySeries(platform.Id) ?? new List<Episode>();
            var gamesByFileId = games
                .Where(g => g.EpisodeFileId > 0)
                .GroupBy(g => g.EpisodeFileId)
                .ToDictionary(grp => grp.Key, grp => grp.First());

            var gameListEl = new XElement("gameList");

            foreach (var romFile in romFiles.OrderBy(f => f.RelativePath, StringComparer.OrdinalIgnoreCase))
            {
                if (string.IsNullOrWhiteSpace(romFile.RelativePath))
                {
                    continue;
                }

                gamesByFileId.TryGetValue(romFile.Id, out var matchedGame);
                var displayName = matchedGame?.Title ?? Path.GetFileNameWithoutExtension(romFile.RelativePath);
                var relativeUnixPath = "./" + romFile.RelativePath.Replace('\\', '/').TrimStart('/');
                var cleanFileStem = Path.GetFileNameWithoutExtension(romFile.RelativePath);

                var gameEl = new XElement(
                    "game",
                    new XElement("path", relativeUnixPath),
                    new XElement("name", displayName));

                if (_configService.MetadataPublishingMetadata)
                {
                    if (!string.IsNullOrWhiteSpace(matchedGame?.Overview))
                    {
                        gameEl.Add(new XElement("desc", matchedGame.Overview));
                    }

                    if (matchedGame?.AirDateUtc.HasValue == true)
                    {
                        gameEl.Add(new XElement("releasedate", matchedGame.AirDateUtc.Value.ToString("yyyyMMddT000000")));
                    }

                    var manufacturer = !string.IsNullOrWhiteSpace(platform.Network)
                        ? platform.Network.Replace(" (Platform)", string.Empty).Trim()
                        : platform.Title;
                    if (!string.IsNullOrWhiteSpace(manufacturer))
                    {
                        gameEl.Add(new XElement("developer", manufacturer));
                        gameEl.Add(new XElement("publisher", manufacturer));
                    }
                }

                if (_configService.MetadataBoxArt2d || _configService.MetadataBoxArt3d)
                {
                    gameEl.Add(new XElement("image", $"./media/box2d/{cleanFileStem}.png"));
                }

                if (_configService.MetadataClearLogos)
                {
                    gameEl.Add(new XElement("marquee", $"./media/marquee/{cleanFileStem}.png"));
                }

                if (_configService.MetadataVideoPreviews)
                {
                    gameEl.Add(new XElement("video", $"./media/videos/{cleanFileStem}.mp4"));
                }

                if (_configService.MetadataManualsPdf)
                {
                    gameEl.Add(new XElement("manual", $"./media/manuals/{cleanFileStem}.pdf"));
                }

                gameListEl.Add(gameEl);
            }

            var doc = new XDocument(new XDeclaration("1.0", "utf-8", "yes"), gameListEl);
            var xmlContent = doc.Declaration + Environment.NewLine + doc.ToString();

            var gamelistPath = Path.Combine(platform.Path, "gamelist.xml");
            if (_diskProvider != null)
            {
                var lockKey = gamelistPath;
                try
                {
                    lockKey = Path.GetFullPath(gamelistPath);
                }
                catch
                {
                    // Fall back to raw path if platform.Path is non-standard in tests
                }

                var writeLock = GamelistWriteLocks.GetOrAdd(lockKey, _ => new object());
                lock (writeLock)
                {
                    var tempPath = gamelistPath + ".tmp";
                    _diskProvider.WriteAllText(tempPath, xmlContent);
                    if (_diskProvider.FileExists(tempPath))
                    {
                        _diskProvider.MoveFile(tempPath, gamelistPath, true);
                    }
                    else
                    {
                        _diskProvider.WriteAllText(gamelistPath, xmlContent);
                    }
                }
            }

            return xmlContent;
        }

        public void Handle(PlatformRefreshCompleteEvent message)
        {
            SyncAllPlatforms();
        }

        public void Handle(PlatformScannedEvent message)
        {
            if (message?.Series == null)
            {
                return;
            }

            if (_pendingScanImports.TryRemove(message.Series.Id, out var pendingQueue))
            {
                while (pendingQueue.TryDequeue(out var item))
                {
                    try
                    {
                        ScrapeMediaAssetsForImportedRom(message.Series, item.ImportedFile, item.FirstEpisode);
                    }
                    catch (Exception ex)
                    {
                        _logger?.Warn(ex, "Unable to scrape metadata assets after platform scan for {0}", message.Series.Title);
                    }
                }
            }

            try
            {
                GeneratePlatformGamelistXml(message.Series);
            }
            catch (Exception ex)
            {
                _logger?.Warn(ex, "Unable to update gamelist.xml after platform scan for {0}", message.Series.Title);
            }
        }

        public void Handle(PlatformRenamedEvent message)
        {
            if (message?.Series == null)
            {
                return;
            }

            try
            {
                GeneratePlatformGamelistXml(message.Series);
            }
            catch (Exception ex)
            {
                _logger?.Warn(ex, "Unable to update gamelist.xml after platform rename for {0}", message.Series.Title);
            }
        }

        public void Handle(RomFileDeletedEvent message)
        {
            // During disk scans / table cleanup, hundreds or thousands of MissingFromDisk / NoLinkedEpisodes
            // deletions can fire in sequence; DiskScanService publishes PlatformScannedEvent once cleanup finishes.
            if (message == null ||
                message.Reason == DeleteMediaFileReason.MissingFromDisk ||
                message.Reason == DeleteMediaFileReason.NoLinkedEpisodes)
            {
                return;
            }

            var series = message.EpisodeFile?.Series?.Value ??
                         (message.EpisodeFile != null ? _seriesService?.GetSeries(message.EpisodeFile.SeriesId) : null);
            if (series == null)
            {
                return;
            }

            try
            {
                GeneratePlatformGamelistXml(series);
            }
            catch (Exception ex)
            {
                _logger?.Warn(ex, "Unable to update gamelist.xml after ROM deletion for {0}", series.Title);
            }
        }

        public void Handle(GameImportedEvent message)
        {
            if (message?.EpisodeInfo?.Series != null)
            {
                var firstEpisode = message.EpisodeInfo.Episodes?.FirstOrDefault();
                if (!message.NewDownload)
                {
                    var queue = _pendingScanImports.GetOrAdd(
                        message.EpisodeInfo.Series.Id,
                        _ => new ConcurrentQueue<(EpisodeFile ImportedFile, Episode FirstEpisode)>());
                    queue.Enqueue((message.ImportedEpisode, firstEpisode));
                    return;
                }

                try
                {
                    ScrapeMediaAssetsForImportedRom(message.EpisodeInfo.Series, message.ImportedEpisode, firstEpisode);
                    GeneratePlatformGamelistXml(message.EpisodeInfo.Series);
                }
                catch (Exception ex)
                {
                    _logger?.Warn(ex, "Unable to post-process metadata assets after ROM import for {0}", message.EpisodeInfo.Series.Title);
                }
            }
        }

        private List<MetadataScraperConfigModel> BuildDefaultScrapers()
        {
            return new List<MetadataScraperConfigModel>
            {
                new MetadataScraperConfigModel
                {
                    Id = "screenscraper",
                    Name = "ScreenScraper.fr",
                    Description = "Comprehensive retro artwork, 3D box renders, clear logos, gameplay video snaps (.mp4), and PDF manuals",
                    RequiresCredentials = true,
                    Enabled = _configService.EnableScreenScraper,
                    Priority = 1,
                    Username = _configService.ScreenScraperUsername ?? string.Empty,
                    Password = _configService.ScreenScraperPassword ?? string.Empty,
                    PublishingMetadata = true,
                    BoxArt2d = true,
                    BoxArt3d = true,
                    Screenshots = true,
                    TitleScreens = true,
                    ClearLogos = true,
                    VideoPreviews = true,
                    ManualsPdf = true
                },
                new MetadataScraperConfigModel
                {
                    Id = "igdb",
                    Name = "IGDB (Twitch Developer API)",
                    Description = "Rich game synopses, release dates, developer/publisher credits, cover art, and screenshots",
                    RequiresCredentials = true,
                    Enabled = _configService.EnableIgdb,
                    Priority = 2,
                    ClientId = _configService.IgdbClientId ?? string.Empty,
                    ClientSecret = _configService.IgdbClientSecret ?? string.Empty,
                    PublishingMetadata = true,
                    BoxArt2d = true,
                    BoxArt3d = false,
                    Screenshots = true,
                    TitleScreens = true,
                    ClearLogos = false,
                    VideoPreviews = false,
                    ManualsPdf = false
                },
                new MetadataScraperConfigModel
                {
                    Id = "thegamesdb",
                    Name = "TheGamesDB (TGDB)",
                    Description = "Community console box art, clear logos, screenshots, and release information",
                    RequiresCredentials = true,
                    Enabled = _configService.EnableTheGamesDb,
                    Priority = 3,
                    ApiKey = _configService.TheGamesDbApiKey ?? string.Empty,
                    PublishingMetadata = true,
                    BoxArt2d = true,
                    BoxArt3d = false,
                    Screenshots = true,
                    TitleScreens = true,
                    ClearLogos = true,
                    VideoPreviews = false,
                    ManualsPdf = false
                },
                new MetadataScraperConfigModel
                {
                    Id = "libretro_launchbox",
                    Name = "Libretro Thumbnails & LaunchBox Community DB",
                    Description = "Public CDN for 2D box art, in-game snaps, title screens, clear logos, and release years (no account required)",
                    RequiresCredentials = false,
                    Enabled = _configService.EnableLaunchBox,
                    Priority = 4,
                    PublishingMetadata = true,
                    BoxArt2d = true,
                    BoxArt3d = false,
                    Screenshots = true,
                    TitleScreens = true,
                    ClearLogos = true,
                    VideoPreviews = false,
                    ManualsPdf = false
                }
            };
        }

        private string GetSettingsFilePath()
        {
            if (_appFolderInfo == null)
            {
                return null;
            }

            try
            {
                var appData = _appFolderInfo.AppDataFolder;
                return !string.IsNullOrWhiteSpace(appData)
                    ? Path.Combine(appData, "metadata_scrapers.json")
                    : null;
            }
            catch
            {
                return null;
            }
        }

        private bool AssetExists(string mediaRoot, string subFolder, string fileStem, string extension)
        {
            var path = Path.Combine(mediaRoot, subFolder, $"{fileStem}{extension}");
            if (_diskProvider != null && _diskProvider.FileExists(path))
            {
                return true;
            }

            return File.Exists(path) && new FileInfo(path).Length > 0;
        }

        internal static int GetEffectiveMaxRequestsPerMinute(string scraperId)
        {
            if (!string.IsNullOrWhiteSpace(scraperId) &&
                DynamicRequestsPerMinute.TryGetValue(scraperId, out var dynamicCap) &&
                dynamicCap > 0)
            {
                return dynamicCap;
            }

            if (string.Equals(scraperId, "screenscraper", StringComparison.OrdinalIgnoreCase))
            {
                return 50;
            }

            if (string.Equals(scraperId, "igdb", StringComparison.OrdinalIgnoreCase))
            {
                return 240;
            }

            if (string.Equals(scraperId, "thegamesdb", StringComparison.OrdinalIgnoreCase))
            {
                return 120;
            }

            if (string.Equals(scraperId, "libretro_launchbox", StringComparison.OrdinalIgnoreCase))
            {
                return 300;
            }

            return 60;
        }

        internal static TimeSpan? GetRemainingCooldown(string scraperId)
        {
            if (string.IsNullOrWhiteSpace(scraperId) ||
                !ScraperCooldownUntil.TryGetValue(scraperId, out var cooldownUntil))
            {
                return null;
            }

            var remaining = cooldownUntil - DateTime.UtcNow;
            return remaining > TimeSpan.Zero ? remaining : null;
        }

        internal static TimeSpan GetDurationUntilNextParisMidnightUtc(DateTime utcNow)
        {
            TimeZoneInfo parisTz = null;
            foreach (var id in new[] { "Europe/Paris", "Romance Standard Time" })
            {
                try
                {
                    parisTz = TimeZoneInfo.FindSystemTimeZoneById(id);
                    break;
                }
                catch (TimeZoneNotFoundException)
                {
                }
                catch (InvalidTimeZoneException)
                {
                }
            }

            TimeSpan untilMidnight;
            if (parisTz != null)
            {
                var parisNow = TimeZoneInfo.ConvertTimeFromUtc(utcNow, parisTz);
                var nextMidnightParis = parisNow.Date.AddDays(1);
                var nextMidnightUtc = TimeZoneInfo.ConvertTimeToUtc(nextMidnightParis, parisTz);
                untilMidnight = nextMidnightUtc - utcNow;
            }
            else
            {
                var parisApproxNow = utcNow.AddHours(1);
                var nextMidnightUtc = parisApproxNow.Date.AddDays(1).AddHours(-1);
                untilMidnight = nextMidnightUtc - utcNow;
            }

            return untilMidnight < TimeSpan.FromMinutes(5)
                ? TimeSpan.FromMinutes(5)
                : untilMidnight;
        }

        private static bool TryAcquireRateLimitSlot(string scraperId)
        {
            var now = DateTime.UtcNow;
            if (ScraperCooldownUntil.TryGetValue(scraperId, out var cooldownUntil) && now < cooldownUntil)
            {
                return false;
            }

            var cap = Math.Max(5, GetEffectiveMaxRequestsPerMinute(scraperId));
            var queue = ScraperRequestWindows.GetOrAdd(scraperId, _ => new Queue<DateTime>());

            lock (queue)
            {
                while (queue.Count > 0 && (now - queue.Peek()).TotalSeconds >= 60)
                {
                    queue.Dequeue();
                }

                if (queue.Count >= cap)
                {
                    return false;
                }

                queue.Enqueue(now);
                return true;
            }
        }

        private static void PopulateScraperRuntimeStatus(List<MetadataScraperConfigModel> scrapers)
        {
            if (scrapers == null)
            {
                return;
            }

            foreach (var scraper in scrapers)
            {
                var remaining = GetRemainingCooldown(scraper.Id);
                if (remaining.HasValue && remaining.Value > TimeSpan.Zero)
                {
                    scraper.CooldownRemainingSeconds = (int)Math.Ceiling(remaining.Value.TotalSeconds);
                    scraper.CooldownReason = ScraperCooldownReason.TryGetValue(scraper.Id, out var reason)
                        ? reason
                        : string.Empty;
                }
                else
                {
                    scraper.CooldownRemainingSeconds = 0;
                    scraper.CooldownReason = string.Empty;
                }

                scraper.QuotaSummary = ScraperQuotaSummary.TryGetValue(scraper.Id, out var quota)
                    ? quota
                    : string.Empty;
            }
        }

        private static void RegisterScraperCooldown(string scraperId, TimeSpan duration, string reason = null)
        {
            ScraperCooldownUntil[scraperId] = DateTime.UtcNow.Add(duration);
            if (!string.IsNullOrWhiteSpace(reason))
            {
                ScraperCooldownReason[scraperId] = reason;
            }
        }

        internal static void ResetScraperCooldownsForTests()
        {
            ScraperCooldownUntil.Clear();
            ScraperCooldownReason.Clear();
            ScraperQuotaSummary.Clear();
            ScraperRequestWindows.Clear();
            DynamicRequestsPerMinute.Clear();
        }

        private Dictionary<string, string> ResolveScraperAssetUrls(
            MetadataScraperConfigModel scraper,
            PlatformCatalogEntry platformEntry,
            string gameTitle,
            string cleanFileStem)
        {
            var urls = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            if (string.Equals(scraper.Id, "libretro_launchbox", StringComparison.OrdinalIgnoreCase))
            {
                var sys = platformEntry?.LibretroSystemName;
                if (!string.IsNullOrWhiteSpace(sys))
                {
                    var sanitizedName = cleanFileStem
                        .Replace('&', '_')
                        .Replace('*', '_')
                        .Replace('/', '_')
                        .Replace(':', '_')
                        .Replace('`', '_')
                        .Replace('<', '_')
                        .Replace('>', '_')
                        .Replace('?', '_')
                        .Replace('\\', '_')
                        .Replace('|', '_');

                    var escapedSys = Uri.EscapeDataString(sys);
                    var escapedFile = Uri.EscapeDataString($"{sanitizedName}.png");

                    urls["box2d"] = $"https://thumbnails.libretro.com/{escapedSys}/Named_Boxarts/{escapedFile}";
                    urls["screenshots"] = $"https://thumbnails.libretro.com/{escapedSys}/Named_Snaps/{escapedFile}";
                    urls["titlescreens"] = $"https://thumbnails.libretro.com/{escapedSys}/Named_Titles/{escapedFile}";
                    urls["marquee"] = $"https://thumbnails.libretro.com/{escapedSys}/Named_Logos/{escapedFile}";
                }
            }
            else if (string.Equals(scraper.Id, "screenscraper", StringComparison.OrdinalIgnoreCase) &&
                     !string.IsNullOrWhiteSpace(scraper.Username) &&
                     !string.IsNullOrWhiteSpace(scraper.Password))
            {
                var devId = Environment.GetEnvironmentVariable("CONTROLLARR_SCREENSCRAPER_DEVID")?.Trim();
                var devPass = Environment.GetEnvironmentVariable("CONTROLLARR_SCREENSCRAPER_DEVPASSWORD")?.Trim();
                var devParams = !string.IsNullOrWhiteSpace(devId) && !string.IsNullOrWhiteSpace(devPass)
                    ? $"&devid={Uri.EscapeDataString(devId)}&devpassword={Uri.EscapeDataString(devPass)}"
                    : string.Empty;

                var url = $"https://api.screenscraper.fr/api2/jeuRecherche.php?output=json{devParams}&ssid={Uri.EscapeDataString(scraper.Username)}&sspassword={Uri.EscapeDataString(scraper.Password)}&softname=Controllarr&recherche={Uri.EscapeDataString(gameTitle)}";
                var response = ExecuteRateLimitedRequest(scraper.Id, url);
                if (response != null && TryParseScraperJson(scraper.Id, scraper.Name, response.Content, out var doc))
                {
                    using (doc)
                    {
                        if (doc.RootElement.TryGetProperty("response", out var respEl))
                        {
                            UpdateScreenScraperUserLimits(respEl);

                            if (respEl.TryGetProperty("jeux", out var jeuxEl) &&
                                jeuxEl.ValueKind == JsonValueKind.Array)
                            {
                                var firstGame = jeuxEl.EnumerateArray().FirstOrDefault();
                                if (firstGame.ValueKind == JsonValueKind.Object &&
                                    firstGame.TryGetProperty("medias", out var mediasEl) &&
                                    mediasEl.ValueKind == JsonValueKind.Array)
                                {
                                    foreach (var media in mediasEl.EnumerateArray())
                                    {
                                        var mediaType = media.TryGetProperty("type", out var tEl) ? tEl.GetString() : null;
                                        var mediaUrl = media.TryGetProperty("url", out var uEl) ? uEl.GetString() : null;
                                        if (string.IsNullOrWhiteSpace(mediaType) || string.IsNullOrWhiteSpace(mediaUrl))
                                        {
                                            continue;
                                        }

                                        if (mediaType.StartsWith("box-2D", StringComparison.OrdinalIgnoreCase) && !urls.ContainsKey("box2d"))
                                        {
                                            urls["box2d"] = mediaUrl;
                                        }
                                        else if (mediaType.StartsWith("box-3D", StringComparison.OrdinalIgnoreCase) && !urls.ContainsKey("box3d"))
                                        {
                                            urls["box3d"] = mediaUrl;
                                        }
                                        else if (string.Equals(mediaType, "ss", StringComparison.OrdinalIgnoreCase) && !urls.ContainsKey("screenshots"))
                                        {
                                            urls["screenshots"] = mediaUrl;
                                        }
                                        else if (string.Equals(mediaType, "sstitle", StringComparison.OrdinalIgnoreCase) && !urls.ContainsKey("titlescreens"))
                                        {
                                            urls["titlescreens"] = mediaUrl;
                                        }
                                        else if ((string.Equals(mediaType, "wheel", StringComparison.OrdinalIgnoreCase) ||
                                                  string.Equals(mediaType, "wheel-hd", StringComparison.OrdinalIgnoreCase)) &&
                                                 !urls.ContainsKey("marquee"))
                                        {
                                            urls["marquee"] = mediaUrl;
                                        }
                                        else if (mediaType.StartsWith("video", StringComparison.OrdinalIgnoreCase) && !urls.ContainsKey("videos"))
                                        {
                                            urls["videos"] = mediaUrl;
                                        }
                                        else if (string.Equals(mediaType, "manuel", StringComparison.OrdinalIgnoreCase) && !urls.ContainsKey("manuals"))
                                        {
                                            urls["manuals"] = mediaUrl;
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
            }
            else if (string.Equals(scraper.Id, "thegamesdb", StringComparison.OrdinalIgnoreCase) &&
                     !string.IsNullOrWhiteSpace(scraper.ApiKey))
            {
                var url = $"https://api.thegamesdb.net/v1/Games/ByGameName?apikey={Uri.EscapeDataString(scraper.ApiKey)}&name={Uri.EscapeDataString(gameTitle)}&include=boxart";
                var response = ExecuteRateLimitedRequest(scraper.Id, url);
                if (response != null && TryParseScraperJson(scraper.Id, scraper.Name, response.Content, out var doc))
                {
                    using (doc)
                    {
                        UpdateTheGamesDbMonthlyAllowance(doc.RootElement);

                        if (doc.RootElement.TryGetProperty("include", out var incEl) &&
                            incEl.TryGetProperty("boxart", out var boxartEl))
                        {
                            var baseUrl = boxartEl.TryGetProperty("base_url", out var baseEl) &&
                                          baseEl.TryGetProperty("original", out var origEl)
                                ? origEl.GetString()
                                : null;

                            if (!string.IsNullOrWhiteSpace(baseUrl) &&
                                boxartEl.TryGetProperty("data", out var dataEl) &&
                                dataEl.ValueKind == JsonValueKind.Object)
                            {
                                var firstProp = dataEl.EnumerateObject().FirstOrDefault();
                                if (firstProp.Value.ValueKind == JsonValueKind.Array)
                                {
                                    foreach (var img in firstProp.Value.EnumerateArray())
                                    {
                                        var type = img.TryGetProperty("type", out var tEl) ? tEl.GetString() : null;
                                        var side = img.TryGetProperty("side", out var sEl) ? sEl.GetString() : null;
                                        var filename = img.TryGetProperty("filename", out var fEl) ? fEl.GetString() : null;
                                        if (string.IsNullOrWhiteSpace(filename))
                                        {
                                            continue;
                                        }

                                        var fullUrl = $"{baseUrl.TrimEnd('/')}/{filename.TrimStart('/')}";
                                        if (string.Equals(type, "boxart", StringComparison.OrdinalIgnoreCase) &&
                                            (string.IsNullOrWhiteSpace(side) || string.Equals(side, "front", StringComparison.OrdinalIgnoreCase)) &&
                                            !urls.ContainsKey("box2d"))
                                        {
                                            urls["box2d"] = fullUrl;
                                        }
                                        else if (string.Equals(type, "screenshot", StringComparison.OrdinalIgnoreCase) && !urls.ContainsKey("screenshots"))
                                        {
                                            urls["screenshots"] = fullUrl;
                                        }
                                        else if (string.Equals(type, "titlescreen", StringComparison.OrdinalIgnoreCase) && !urls.ContainsKey("titlescreens"))
                                        {
                                            urls["titlescreens"] = fullUrl;
                                        }
                                        else if (string.Equals(type, "clearlogo", StringComparison.OrdinalIgnoreCase) && !urls.ContainsKey("marquee"))
                                        {
                                            urls["marquee"] = fullUrl;
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
            }
            else if (string.Equals(scraper.Id, "igdb", StringComparison.OrdinalIgnoreCase) &&
                     !string.IsNullOrWhiteSpace(scraper.ClientId) &&
                     !string.IsNullOrWhiteSpace(scraper.ClientSecret))
            {
                var accessToken = GetOrRefreshIgdbAccessToken(scraper.ClientId, scraper.ClientSecret);

                if (!string.IsNullOrWhiteSpace(accessToken))
                {
                    var safeQuery = gameTitle.Replace("\"", string.Empty).Trim();
                    var igdbReq = new HttpRequest("https://api.igdb.com/v4/games")
                    {
                        Method = HttpMethod.Post,
                        SuppressHttpError = true,
                        RequestTimeout = TimeSpan.FromSeconds(10),
                        RateLimit = TimeSpan.FromMilliseconds(250),
                        RateLimitKey = "igdb"
                    };
                    igdbReq.Headers.Set("Client-ID", scraper.ClientId);
                    igdbReq.Headers.Set("Authorization", $"Bearer {accessToken}");
                    igdbReq.SetContent($"search \"{safeQuery}\"; fields name,cover.image_id,screenshots.image_id,artworks.image_id; limit 1;");

                    var igdbResp = _httpClient?.Execute(igdbReq);
                    if (igdbResp != null && igdbResp.HasHttpError)
                    {
                        if (igdbResp.StatusCode == HttpStatusCode.Unauthorized)
                        {
                            lock (_igdbTokenLock)
                            {
                                _cachedIgdbAccessToken = null;
                            }
                        }

                        var cooldown = ComputeApiErrorCooldown("igdb", igdbResp);
                        if (cooldown.HasValue)
                        {
                            RegisterScraperCooldown("igdb", cooldown.Value);
                        }
                    }
                    else if (igdbResp != null && !igdbResp.HasHttpError && TryParseScraperJson(scraper.Id, scraper.Name, igdbResp.Content, out var igdbDoc))
                    {
                        using (igdbDoc)
                        {
                            if (igdbDoc.RootElement.ValueKind == JsonValueKind.Array)
                            {
                                var first = igdbDoc.RootElement.EnumerateArray().FirstOrDefault();
                                if (first.ValueKind == JsonValueKind.Object)
                                {
                                    if (first.TryGetProperty("cover", out var coverEl) &&
                                        coverEl.ValueKind == JsonValueKind.Object &&
                                        coverEl.TryGetProperty("image_id", out var covId) &&
                                        !string.IsNullOrWhiteSpace(covId.GetString()))
                                    {
                                        urls["box2d"] = $"https://images.igdb.com/igdb/image/upload/t_cover_big/{covId.GetString()}.png";
                                    }

                                    if (first.TryGetProperty("screenshots", out var ssArr) &&
                                        ssArr.ValueKind == JsonValueKind.Array)
                                    {
                                        var firstSs = ssArr.EnumerateArray().FirstOrDefault();
                                        if (firstSs.ValueKind == JsonValueKind.Object &&
                                            firstSs.TryGetProperty("image_id", out var ssId) &&
                                            !string.IsNullOrWhiteSpace(ssId.GetString()))
                                        {
                                            urls["screenshots"] = $"https://images.igdb.com/igdb/image/upload/t_screenshot_big/{ssId.GetString()}.png";
                                        }
                                    }

                                    if (first.TryGetProperty("artworks", out var artArr) &&
                                        artArr.ValueKind == JsonValueKind.Array)
                                    {
                                        var firstArt = artArr.EnumerateArray().FirstOrDefault();
                                        if (firstArt.ValueKind == JsonValueKind.Object &&
                                            firstArt.TryGetProperty("image_id", out var artId) &&
                                            !string.IsNullOrWhiteSpace(artId.GetString()))
                                        {
                                            urls["titlescreens"] = $"https://images.igdb.com/igdb/image/upload/t_screenshot_big/{artId.GetString()}.png";
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
            }

            return urls;
        }

        private string GetOrRefreshIgdbAccessToken(string clientId, string clientSecret)
        {
            if (string.IsNullOrWhiteSpace(clientId) || string.IsNullOrWhiteSpace(clientSecret) || _httpClient == null)
            {
                return null;
            }

            lock (_igdbTokenLock)
            {
                var now = DateTime.UtcNow;
                if (!string.IsNullOrWhiteSpace(_cachedIgdbAccessToken) &&
                    string.Equals(_cachedIgdbClientId, clientId, StringComparison.Ordinal) &&
                    string.Equals(_cachedIgdbClientSecret, clientSecret, StringComparison.Ordinal) &&
                    now < _cachedIgdbTokenExpiresUtc)
                {
                    return _cachedIgdbAccessToken;
                }

                var tokenUrl = $"https://id.twitch.tv/oauth2/token?client_id={Uri.EscapeDataString(clientId)}&client_secret={Uri.EscapeDataString(clientSecret)}&grant_type=client_credentials";
                var tokenReq = new HttpRequest(tokenUrl)
                {
                    Method = HttpMethod.Post,
                    SuppressHttpError = true,
                    RequestTimeout = TimeSpan.FromSeconds(10)
                };

                var tokenResp = _httpClient.Execute(tokenReq);
                if (tokenResp == null || tokenResp.HasHttpError || !TryParseScraperJson("igdb", "IGDB (Twitch Developer API)", tokenResp.Content, out var tokenDoc))
                {
                    return null;
                }

                string accessToken = null;
                var expiresInSeconds = 3600;

                using (tokenDoc)
                {
                    if (tokenDoc.RootElement.TryGetProperty("access_token", out var atEl))
                    {
                        accessToken = atEl.GetString();
                    }

                    if (tokenDoc.RootElement.TryGetProperty("expires_in", out var expEl) &&
                        expEl.TryGetInt32(out var parsedExp) &&
                        parsedExp > 0)
                    {
                        expiresInSeconds = parsedExp;
                    }
                }

                if (string.IsNullOrWhiteSpace(accessToken))
                {
                    return null;
                }

                var ttlSeconds = expiresInSeconds > 300
                    ? expiresInSeconds - 300
                    : Math.Max(1, expiresInSeconds / 2);

                _cachedIgdbAccessToken = accessToken;
                _cachedIgdbClientId = clientId;
                _cachedIgdbClientSecret = clientSecret;
                _cachedIgdbTokenExpiresUtc = now.AddSeconds(ttlSeconds);

                return accessToken;
            }
        }

        private bool TryParseScraperJson(string scraperId, string scraperName, string content, out JsonDocument document)
        {
            document = null;
            if (string.IsNullOrWhiteSpace(content))
            {
                return false;
            }

            var trimmed = content.Trim();
            if (!trimmed.StartsWith('{') && !trimmed.StartsWith('['))
            {
                var singleLine = Regex.Replace(trimmed, @"\s+", " ");
                if (singleLine.Length > 160)
                {
                    singleLine = string.Concat(singleLine.AsSpan(0, 160), "...");
                }

                if (singleLine.Contains("Erreur de login", StringComparison.OrdinalIgnoreCase) ||
                    singleLine.Contains("identifiants", StringComparison.OrdinalIgnoreCase))
                {
                    _logger?.Warn("Scraper {0} rejected login credentials ('{1}'); pausing for 6 hours and cascading to next priority scraper. ScreenScraper API v2 requires registered developer credentials (CONTROLLARR_SCREENSCRAPER_DEVID / CONTROLLARR_SCREENSCRAPER_DEVPASSWORD).", scraperName, singleLine);
                    RegisterScraperCooldown(scraperId, TimeSpan.FromHours(6), "Authentication failed — check credentials");
                    return false;
                }

                if (singleLine.Contains("fermée", StringComparison.OrdinalIgnoreCase) ||
                    singleLine.Contains("fermee", StringComparison.OrdinalIgnoreCase) ||
                    singleLine.Contains("closed", StringComparison.OrdinalIgnoreCase))
                {
                    _logger?.Debug("Scraper {0} API temporarily closed ('{1}'); pausing for 15 minutes and cascading to next priority scraper.", scraperName, singleLine);
                    RegisterScraperCooldown(scraperId, TimeSpan.FromMinutes(15), "Provider API temporarily closed");
                    return false;
                }

                _logger?.Debug("Scraper {0} returned non-JSON response ('{1}'); registering cooldown and cascading to next priority scraper.", scraperName, singleLine);
                RegisterScraperCooldown(scraperId, TimeSpan.FromMinutes(2), "Unexpected non-JSON response");
                return false;
            }

            try
            {
                document = JsonDocument.Parse(trimmed);
                return true;
            }
            catch (JsonException ex)
            {
                _logger?.Debug(ex, "Scraper {0} returned malformed JSON; registering cooldown.", scraperName);
                RegisterScraperCooldown(scraperId, TimeSpan.FromSeconds(30));
                return false;
            }
        }

        private HttpResponse ExecuteRateLimitedRequest(string scraperId, string url, bool isCdnDownload = false)
        {
            if (_httpClient == null)
            {
                return null;
            }

            var request = new HttpRequest(url)
            {
                SuppressHttpError = true,
                RequestTimeout = TimeSpan.FromSeconds(12)
            };

            if (!isCdnDownload)
            {
                if (string.Equals(scraperId, "igdb", StringComparison.OrdinalIgnoreCase))
                {
                    request.RateLimit = TimeSpan.FromMilliseconds(250);
                    request.RateLimitKey = "igdb";
                }
                else if (string.Equals(scraperId, "thegamesdb", StringComparison.OrdinalIgnoreCase))
                {
                    request.RateLimit = TimeSpan.FromMilliseconds(500);
                    request.RateLimitKey = "thegamesdb";
                }
            }

            var response = _httpClient.Execute(request);
            if (response != null && response.HasHttpError)
            {
                if (isCdnDownload)
                {
                    if (response.StatusCode == HttpStatusCode.TooManyRequests ||
                        response.StatusCode == HttpStatusCode.ServiceUnavailable)
                    {
                        var cdnCooldown = TryParseRetryAfter(response) ?? TimeSpan.FromSeconds(15);
                        RegisterScraperCooldown(scraperId, cdnCooldown);
                    }

                    return null;
                }

                var cooldown = ComputeApiErrorCooldown(scraperId, response);
                if (cooldown.HasValue)
                {
                    RegisterScraperCooldown(scraperId, cooldown.Value);
                }

                return null;
            }

            return response != null && !response.HasHttpError ? response : null;
        }

        private void DownloadAssetToDisk(string scraperId, string url, string destinationPath)
        {
            if (string.IsNullOrWhiteSpace(url) || string.IsNullOrWhiteSpace(destinationPath) || _httpClient == null)
            {
                return;
            }

            if (File.Exists(destinationPath) && new FileInfo(destinationPath).Length > 0)
            {
                return;
            }

            var response = ExecuteRateLimitedRequest(scraperId, url, isCdnDownload: true);
            if (response?.ResponseData == null || response.ResponseData.Length < 64)
            {
                return;
            }

            var folder = Path.GetDirectoryName(destinationPath);
            if (!string.IsNullOrWhiteSpace(folder) && !Directory.Exists(folder))
            {
                Directory.CreateDirectory(folder);
            }

            File.WriteAllBytes(destinationPath, response.ResponseData);
        }

        private static TimeSpan? ComputeApiErrorCooldown(string scraperId, HttpResponse response)
        {
            if (response == null)
            {
                return null;
            }

            var retryAfter = TryParseRetryAfter(response);
            var statusCode = (int)response.StatusCode;

            if (string.Equals(scraperId, "igdb", StringComparison.OrdinalIgnoreCase))
            {
                if (response.StatusCode == HttpStatusCode.TooManyRequests)
                {
                    return retryAfter ?? TimeSpan.FromSeconds(2);
                }

                if (response.StatusCode == HttpStatusCode.ServiceUnavailable)
                {
                    return retryAfter ?? TimeSpan.FromSeconds(30);
                }

                if (response.StatusCode == HttpStatusCode.Unauthorized)
                {
                    return TimeSpan.FromSeconds(10);
                }

                if (response.StatusCode == HttpStatusCode.Forbidden)
                {
                    return TimeSpan.FromMinutes(15);
                }

                return null;
            }

            if (string.Equals(scraperId, "screenscraper", StringComparison.OrdinalIgnoreCase))
            {
                if (response.StatusCode == HttpStatusCode.TooManyRequests)
                {
                    return retryAfter ?? TimeSpan.FromSeconds(15);
                }

                if (statusCode == 430 || statusCode == 431)
                {
                    return GetDurationUntilNextParisMidnightUtc(DateTime.UtcNow);
                }

                if (statusCode == 423 || statusCode == 432)
                {
                    return TimeSpan.FromMinutes(15);
                }

                if (response.StatusCode == HttpStatusCode.ServiceUnavailable)
                {
                    return retryAfter ?? TimeSpan.FromSeconds(30);
                }

                if (response.StatusCode == HttpStatusCode.Unauthorized ||
                    response.StatusCode == HttpStatusCode.Forbidden)
                {
                    return TimeSpan.FromHours(6);
                }

                return null;
            }

            if (string.Equals(scraperId, "thegamesdb", StringComparison.OrdinalIgnoreCase))
            {
                if (response.StatusCode == HttpStatusCode.TooManyRequests)
                {
                    return retryAfter ?? TimeSpan.FromSeconds(15);
                }

                if (response.StatusCode == HttpStatusCode.ServiceUnavailable)
                {
                    return retryAfter ?? TimeSpan.FromSeconds(30);
                }

                if (response.StatusCode == HttpStatusCode.Forbidden)
                {
                    return TryParseTheGamesDbRefreshCooldown(response.Content) ?? TimeSpan.FromHours(1);
                }

                if (response.StatusCode == HttpStatusCode.Unauthorized)
                {
                    return TimeSpan.FromHours(1);
                }

                return null;
            }

            if (response.StatusCode == HttpStatusCode.TooManyRequests ||
                response.StatusCode == HttpStatusCode.ServiceUnavailable)
            {
                return retryAfter ?? TimeSpan.FromSeconds(15);
            }

            return null;
        }

        private static TimeSpan? TryParseRetryAfter(HttpResponse response)
        {
            if (response?.Headers == null || !response.Headers.ContainsKey("Retry-After"))
            {
                return null;
            }

            var raw = response.Headers["Retry-After"]?.ToString();
            if (string.IsNullOrWhiteSpace(raw))
            {
                return null;
            }

            if (int.TryParse(raw.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var seconds) && seconds > 0)
            {
                return TimeSpan.FromSeconds(seconds);
            }

            if (DateTime.TryParse(raw.Trim(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var date))
            {
                var delta = date - DateTime.UtcNow;
                if (delta > TimeSpan.Zero)
                {
                    return delta;
                }
            }

            return null;
        }

        private static void UpdateScreenScraperUserLimits(JsonElement responseElement)
        {
            if (!responseElement.TryGetProperty("ssuser", out var ssUserEl) ||
                ssUserEl.ValueKind != JsonValueKind.Object)
            {
                return;
            }

            if (TryGetFlexibleInt(ssUserEl, "maxrequestspermin", out var maxPerMin) && maxPerMin > 0)
            {
                DynamicRequestsPerMinute["screenscraper"] = Math.Clamp(maxPerMin, 5, 1000);
            }

            if (TryGetFlexibleInt(ssUserEl, "requeststoday", out var requestsToday) &&
                TryGetFlexibleInt(ssUserEl, "maxrequestsperday", out var maxPerDay) &&
                maxPerDay > 0)
            {
                ScraperQuotaSummary["screenscraper"] = $"{requestsToday:N0} / {maxPerDay:N0} today";
                if (requestsToday >= maxPerDay)
                {
                    RegisterScraperCooldown("screenscraper", GetDurationUntilNextParisMidnightUtc(DateTime.UtcNow), "Daily quota reached");
                }
            }
        }

        private static void UpdateTheGamesDbMonthlyAllowance(JsonElement rootElement)
        {
            if (!TryGetFlexibleInt(rootElement, "remaining_monthly_allowance", out var remaining))
            {
                return;
            }

            TryGetFlexibleInt(rootElement, "extra_allowance", out var extra);
            var totalRemaining = Math.Max(0, remaining + extra);
            ScraperQuotaSummary["thegamesdb"] = $"{totalRemaining:N0} remaining this month";

            if (totalRemaining > 0)
            {
                return;
            }

            var cooldown = TimeSpan.FromHours(1);
            if (TryGetFlexibleInt(rootElement, "allowance_refresh_timer", out var refreshSeconds) && refreshSeconds > 0)
            {
                cooldown = ClampTheGamesDbRefreshTimer(refreshSeconds);
            }

            RegisterScraperCooldown("thegamesdb", cooldown, "Monthly allowance exhausted");
        }

        private static TimeSpan? TryParseTheGamesDbRefreshCooldown(string content)
        {
            if (string.IsNullOrWhiteSpace(content))
            {
                return null;
            }

            try
            {
                using var doc = JsonDocument.Parse(content);
                if (TryGetFlexibleInt(doc.RootElement, "allowance_refresh_timer", out var refreshSeconds) && refreshSeconds > 0)
                {
                    return ClampTheGamesDbRefreshTimer(refreshSeconds);
                }
            }
            catch
            {
            }

            return null;
        }

        private static TimeSpan ClampTheGamesDbRefreshTimer(int refreshSeconds)
        {
            var clamped = Math.Clamp(refreshSeconds, 60, 31 * 24 * 3600);
            return TimeSpan.FromSeconds(clamped);
        }

        private static bool TryGetFlexibleInt(JsonElement element, string propertyName, out int value)
        {
            value = 0;
            if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(propertyName, out var prop))
            {
                return false;
            }

            if (prop.ValueKind == JsonValueKind.Number && prop.TryGetInt32(out value))
            {
                return true;
            }

            if (prop.ValueKind == JsonValueKind.String &&
                int.TryParse(prop.GetString()?.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out value))
            {
                return true;
            }

            return false;
        }

        private static string BuildAssetEndpointUrl(int gameId, string assetType, string resolvedPath)
        {
            if (string.IsNullOrWhiteSpace(resolvedPath) || !File.Exists(resolvedPath))
            {
                return null;
            }

            var ticks = File.GetLastWriteTimeUtc(resolvedPath).Ticks;
            return $"/api/v5/gamemetadata/game/{gameId}/asset/{assetType}?v={ticks}";
        }

        private bool TryLoadGameMediaContext(int gameId, out Episode game, out Series platform, out EpisodeFile romFile)
        {
            game = null;
            platform = null;
            romFile = null;

            if (gameId <= 0 || _episodeService == null || _seriesService == null)
            {
                return false;
            }

            try
            {
                game = _episodeService.GetEpisode(gameId);
            }
            catch
            {
                return false;
            }

            if (game == null || game.SeriesId <= 0)
            {
                return false;
            }

            try
            {
                platform = _seriesService.GetSeries(game.SeriesId);
            }
            catch
            {
                return false;
            }

            if (platform == null || string.IsNullOrWhiteSpace(platform.Path))
            {
                return false;
            }

            if (game.EpisodeFileId > 0 && _mediaFileService != null)
            {
                try
                {
                    romFile = _mediaFileService.Get(game.EpisodeFileId);
                }
                catch
                {
                    romFile = null;
                }
            }

            return true;
        }

        private string ResolveGameMediaAssetPathInternal(
            Series platform,
            Episode game,
            EpisodeFile romFile,
            GamelistGameEntry gamelistEntry,
            string assetType)
        {
            if (platform == null || string.IsNullOrWhiteSpace(platform.Path) || string.IsNullOrWhiteSpace(assetType))
            {
                return null;
            }

            var normalizedType = assetType.Trim().ToLowerInvariant();
            if (!AllowedAssetExtensionsByType.TryGetValue(normalizedType, out var allowedExtensions))
            {
                return null;
            }

            var candidateStems = BuildCandidateAssetStems(game, romFile);
            var mediaTypeDir = Path.Combine(platform.Path, "media", normalizedType);

            foreach (var stem in candidateStems)
            {
                foreach (var ext in allowedExtensions)
                {
                    var candidate = Path.Combine(mediaTypeDir, $"{stem}{ext}");
                    if (IsNonEmptyFileWithinRoot(candidate, platform.Path))
                    {
                        return Path.GetFullPath(candidate);
                    }
                }
            }

            if (gamelistEntry != null)
            {
                var rawGamelistAsset = normalizedType switch
                {
                    "box2d" => gamelistEntry.Image,
                    "box3d" => gamelistEntry.Thumbnail,
                    "marquee" => gamelistEntry.Marquee,
                    "videos" => gamelistEntry.Video,
                    "manuals" => gamelistEntry.Manual,
                    _ => null
                };

                if (!string.IsNullOrWhiteSpace(rawGamelistAsset))
                {
                    var normalizedRel = rawGamelistAsset.Trim().Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar);
                    var candidate = Path.IsPathRooted(normalizedRel)
                        ? normalizedRel
                        : Path.Combine(platform.Path, normalizedRel);

                    var ext = Path.GetExtension(candidate);
                    if (!string.IsNullOrWhiteSpace(ext) &&
                        allowedExtensions.Contains(ext, StringComparer.OrdinalIgnoreCase) &&
                        IsNonEmptyFileWithinRoot(candidate, platform.Path))
                    {
                        return Path.GetFullPath(candidate);
                    }
                }
            }

            return null;
        }

        private static List<string> BuildCandidateAssetStems(Episode game, EpisodeFile romFile)
        {
            var stems = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            void AddStem(string raw)
            {
                if (string.IsNullOrWhiteSpace(raw))
                {
                    return;
                }

                var trimmed = raw.Trim();
                if (seen.Add(trimmed))
                {
                    stems.Add(trimmed);
                }

                var sanitized = SanitizeAssetFileStem(trimmed);
                if (!string.IsNullOrWhiteSpace(sanitized) && seen.Add(sanitized))
                {
                    stems.Add(sanitized);
                }
            }

            if (!string.IsNullOrWhiteSpace(romFile?.RelativePath))
            {
                var romStem = Path.GetFileNameWithoutExtension(romFile.RelativePath);
                AddStem(romStem);
                AddStem(StripDiscAndParentheticalSuffixes(romStem, stripAllParens: false));
                AddStem(StripDiscAndParentheticalSuffixes(romStem, stripAllParens: true));
            }

            if (!string.IsNullOrWhiteSpace(game?.Title))
            {
                AddStem(game.Title);
                AddStem(StripDiscAndParentheticalSuffixes(game.Title, stripAllParens: false));
                AddStem(StripDiscAndParentheticalSuffixes(game.Title, stripAllParens: true));
            }

            return stems;
        }

        private static string SanitizeAssetFileStem(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return string.Empty;
            }

            return name
                .Replace('&', '_')
                .Replace('*', '_')
                .Replace('/', '_')
                .Replace(':', '_')
                .Replace('`', '_')
                .Replace('<', '_')
                .Replace('>', '_')
                .Replace('?', '_')
                .Replace('\\', '_')
                .Replace('|', '_');
        }

        private static string StripDiscAndParentheticalSuffixes(string stem, bool stripAllParens)
        {
            if (string.IsNullOrWhiteSpace(stem))
            {
                return string.Empty;
            }

            var current = DiscSuffixStripRegex.Replace(stem, string.Empty);
            if (stripAllParens)
            {
                current = TrailingParenTagsRegex.Replace(current, string.Empty);
            }

            return Regex.Replace(current, @"\s{2,}", " ").Trim();
        }

        private static bool IsNonEmptyFileWithinRoot(string candidatePath, string platformRoot)
        {
            if (string.IsNullOrWhiteSpace(candidatePath) || string.IsNullOrWhiteSpace(platformRoot))
            {
                return false;
            }

            try
            {
                var fullRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(platformRoot)) + Path.DirectorySeparatorChar;
                var fullCandidate = Path.GetFullPath(candidatePath);

                if (!fullCandidate.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }

                return File.Exists(fullCandidate) && new FileInfo(fullCandidate).Length > 0;
            }
            catch
            {
                return false;
            }
        }

        private GamelistGameEntry FindMatchingGamelistEntry(Series platform, Episode game, EpisodeFile romFile)
        {
            if (platform == null || string.IsNullOrWhiteSpace(platform.Path))
            {
                return null;
            }

            var gamelistPath = Path.Combine(platform.Path, "gamelist.xml");
            if (!File.Exists(gamelistPath))
            {
                return null;
            }

            try
            {
                var doc = XDocument.Load(gamelistPath);
                var gameElements = doc.Root?.Elements("game");
                if (gameElements == null)
                {
                    return null;
                }

                var targetRelativeNorm = NormalizeGamelistPath(romFile?.RelativePath);
                var targetFileName = !string.IsNullOrWhiteSpace(targetRelativeNorm)
                    ? Path.GetFileName(targetRelativeNorm)
                    : null;

                XElement filenameMatch = null;
                XElement titleMatch = null;

                foreach (var el in gameElements)
                {
                    var elPath = NormalizeGamelistPath(el.Element("path")?.Value);
                    if (!string.IsNullOrWhiteSpace(targetRelativeNorm) && !string.IsNullOrWhiteSpace(elPath))
                    {
                        if (string.Equals(elPath, targetRelativeNorm, StringComparison.OrdinalIgnoreCase))
                        {
                            return ParseGamelistEntry(el);
                        }

                        if (filenameMatch == null &&
                            !string.IsNullOrWhiteSpace(targetFileName) &&
                            string.Equals(Path.GetFileName(elPath), targetFileName, StringComparison.OrdinalIgnoreCase))
                        {
                            filenameMatch = el;
                        }
                    }

                    if (titleMatch == null && !string.IsNullOrWhiteSpace(game?.Title))
                    {
                        var elName = el.Element("name")?.Value?.Trim();
                        if (!string.IsNullOrWhiteSpace(elName) &&
                            string.Equals(elName, game.Title.Trim(), StringComparison.OrdinalIgnoreCase))
                        {
                            titleMatch = el;
                        }
                    }
                }

                var bestMatch = filenameMatch ?? titleMatch;
                return bestMatch != null ? ParseGamelistEntry(bestMatch) : null;
            }
            catch (Exception ex)
            {
                _logger?.Debug(ex, "Unable to parse gamelist.xml for platform {0}", platform.Title);
                return null;
            }
        }

        private static string NormalizeGamelistPath(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return null;
            }

            var norm = path.Trim().Replace('\\', '/');
            if (norm.StartsWith("./", StringComparison.Ordinal))
            {
                norm = norm[2..];
            }

            return norm.TrimStart('/');
        }

        private static GamelistGameEntry ParseGamelistEntry(XElement el)
        {
            string ReadValue(string name)
            {
                var value = el.Element(name)?.Value?.Trim();
                return string.IsNullOrWhiteSpace(value) ? null : value;
            }

            return new GamelistGameEntry
            {
                Description = ReadValue("desc"),
                ReleaseDate = ReadValue("releasedate"),
                Developer = ReadValue("developer"),
                Publisher = ReadValue("publisher"),
                Genre = ReadValue("genre"),
                Players = ReadValue("players"),
                Rating = ReadValue("rating"),
                Image = ReadValue("image"),
                Thumbnail = ReadValue("thumbnail"),
                Marquee = ReadValue("marquee"),
                Video = ReadValue("video"),
                Manual = ReadValue("manual")
            };
        }

        private static string FormatGamelistReleaseDate(string rawDate)
        {
            if (string.IsNullOrWhiteSpace(rawDate))
            {
                return null;
            }

            var trimmed = rawDate.Trim();
            string[] formats = ["yyyyMMdd'T'HHmmss", "yyyyMMdd", "yyyy-MM-dd", "yyyy-MM-dd'T'HH:mm:ss"];
            if (DateTime.TryParseExact(trimmed, formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed) &&
                parsed.Year >= 1970)
            {
                return parsed.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            }

            return null;
        }

        private sealed class GamelistGameEntry
        {
            public string Description { get; set; }
            public string ReleaseDate { get; set; }
            public string Developer { get; set; }
            public string Publisher { get; set; }
            public string Genre { get; set; }
            public string Players { get; set; }
            public string Rating { get; set; }
            public string Image { get; set; }
            public string Thumbnail { get; set; }
            public string Marquee { get; set; }
            public string Video { get; set; }
            public string Manual { get; set; }
        }
    }
}
