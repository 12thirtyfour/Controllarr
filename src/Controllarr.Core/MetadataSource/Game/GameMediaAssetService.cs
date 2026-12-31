using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Controllarr.Common.Disk;
using Controllarr.Common.EnvironmentInfo;
using Controllarr.Common.Http;
using Controllarr.Core.Configuration;
using Controllarr.Core.Dat;
using Controllarr.Core.MediaFiles;
using Controllarr.Core.MediaFiles.Events;
using Controllarr.Core.Messaging.Commands;
using Controllarr.Core.Messaging.Events;
using Controllarr.Core.MetadataSource.Game.Commands;
using Controllarr.Core.Platforms;
using Controllarr.Core.Platforms.Events;
using NLog;

namespace Controllarr.Core.MetadataSource.Game
{
    public partial class GameMediaAssetService :
        IGameMediaAssetService,
        IExecute<SyncMissingMediaAssetsCommand>,
        IHandle<PlatformRefreshCompleteEvent>,
        IHandle<PlatformScannedEvent>,
        IHandle<PlatformRenamedEvent>,
        IHandle<RomFileDeletedEvent>,
        IHandleAsync<GameImportedEvent>
    {
        private static readonly Logger StaticLogger = LogManager.GetCurrentClassLogger();

        private static readonly Regex UnsupportedArcadeOrComputerPlatformRegex = new Regex(
            @"\b(?:mame\w*|fbneo|finalburn(?:\s+neo)?|arcade|naomi|atomiswave|cps[- ]?[123]|ms[- ]?dos|dosbox|commodore(?!\s*[-–]?\s*(?:amiga\s+)?cd32)|c(?:bm\s*)?(?:64|128)|vic[- ]?20|amiga\d*(?!\s*cd32)|amstrad(?!\s*[-–]?\s*gx4000)|atari\s*(?:st|400|800|xl|xe)|msx(?:\s*[2+]|\d*)|pc[- ]?(?:88|98)\w*|x68000|zx\s*spectrum(?:\s*next)?|apple\s*(?:ii|2)[egs]?|fm\s*towns|fmtowns|scummvm|trs[- ]?80|bbc\s*micro|cdtv|ibm\s*pc|microsoft\s*-?\s*windows)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

        private readonly ConcurrentDictionary<int, ConcurrentQueue<(RomFile ImportedFile, Platforms.Game FirstEpisode)>> _pendingScanImports =
            new ConcurrentDictionary<int, ConcurrentQueue<(RomFile ImportedFile, Platforms.Game FirstEpisode)>>();
        private readonly ConcurrentQueue<(Platform Series, RomFile ImportedFile, Platforms.Game FirstEpisode)> _pendingDownloadImports =
            new ConcurrentQueue<(Platform Series, RomFile ImportedFile, Platforms.Game FirstEpisode)>();
        private int _downloadImportWorkerActive;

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
        private readonly IPlatformService _seriesService;
        private readonly IGameService _episodeService;
        private readonly IMediaFileService _mediaFileService;
        private readonly IDiskProvider _diskProvider;
        private readonly IAppFolderInfo _appFolderInfo;
        private readonly IHttpClient _httpClient;
        private readonly IDatCacheService _datCacheService;
        private readonly IDatParserService _datParserService;
        private readonly ISmdbParserService _smdbParserService;
        private readonly IGameCatalogService _gameCatalogService;
        private readonly IProvidePlatformInfo _seriesInfo;
        private readonly IScraperRateLimitService _rateLimitService;
        private readonly Logger _logger;
        private readonly object _igdbTokenLock = new object();
        private string _cachedIgdbAccessToken;
        private string _cachedIgdbClientId;
        private string _cachedIgdbClientSecret;
        private DateTime _cachedIgdbTokenExpiresUtc;

        public GameMediaAssetService(
            IConfigService configService,
            IPlatformService seriesService = null,
            IGameService episodeService = null,
            IMediaFileService mediaFileService = null,
            IDiskProvider diskProvider = null,
            IAppFolderInfo appFolderInfo = null,
            IHttpClient httpClient = null,
            IDatCacheService datCacheService = null,
            IDatParserService datParserService = null,
            ISmdbParserService smdbParserService = null,
            IGameCatalogService gameCatalogService = null,
            IProvidePlatformInfo seriesInfo = null,
            IScraperRateLimitService rateLimitService = null,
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
            _rateLimitService = rateLimitService ?? ScraperRateLimitService.DefaultInstance;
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
                                def.DevId = !string.IsNullOrEmpty(match.DevId) ? match.DevId : def.DevId;
                                def.DevPassword = !string.IsNullOrEmpty(match.DevPassword) ? match.DevPassword : def.DevPassword;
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
                        _rateLimitService.PopulateScraperRuntimeStatus(ordered);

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
            _rateLimitService.PopulateScraperRuntimeStatus(defaultsOrdered);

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
                    _configService.ScreenScraperDevId = ss.DevId?.Trim() ?? string.Empty;
                    _configService.ScreenScraperDevPassword = ss.DevPassword?.Trim() ?? string.Empty;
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

                var mister = model.Scrapers.FirstOrDefault(s => string.Equals(s.Id, "mister_manuals_artwork", StringComparison.OrdinalIgnoreCase));
                if (mister != null)
                {
                    _configService.EnableMisterMedia = mister.Enabled;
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

            _rateLimitService.ClearCooldowns();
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

                    var (devId, devPass) = ResolveScreenScraperDevCredentials(scraper.DevId, scraper.DevPassword);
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

                    var trimmed = DecodeUtf8ResponseContent(resp).Trim();
                    if (!trimmed.StartsWith("{", StringComparison.Ordinal))
                    {
                        var singleLine = trimmed.Replace("\r", " ").Replace("\n", " ").Trim();
                        var message = string.IsNullOrWhiteSpace(singleLine) ? $"HTTP {(int)resp.StatusCode}" : singleLine;
                        if ((string.IsNullOrWhiteSpace(devId) || string.IsNullOrWhiteSpace(devPass)) &&
                            (singleLine.Contains("Erreur de login", StringComparison.OrdinalIgnoreCase) ||
                             singleLine.Contains("identifiants", StringComparison.OrdinalIgnoreCase)))
                        {
                            message += " (ScreenScraper API v2 requires a Developer ID and Developer Password in addition to your account credentials.)";
                        }

                        return new MetadataScraperTestResultModel
                        {
                            Success = false,
                            Message = message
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
                            QuotaSummary = _rateLimitService.GetQuotaSummary("screenscraper")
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
                            QuotaSummary = _rateLimitService.GetQuotaSummary("thegamesdb")
                        };
                    }

                    return new MetadataScraperTestResultModel
                    {
                        Success = false,
                        Message = resp != null ? $"TheGamesDB returned HTTP {(int)resp.StatusCode}." : "No response from TheGamesDB."
                    };
                }

                if (id == "mister_manuals_artwork")
                {
                    var req = new HttpRequest("https://raw.githubusercontent.com/ajgowans/manualsdb-nes/db/db.json.zip") { SuppressHttpError = true };
                    var resp = _httpClient.Execute(req);
                    var ok = resp != null && !resp.HasHttpError && resp.ResponseData != null && resp.ResponseData.Length > 0;
                    return new MetadataScraperTestResultModel
                    {
                        Success = ok,
                        Message = ok
                            ? "Connected to MiSTer Update_All ManualsDB & ArtworkDB (GitHub / Archive.org)."
                            : (resp != null ? $"MiSTer ManualsDB returned HTTP {(int)resp.StatusCode}." : "No response from MiSTer ManualsDB.")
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
                ScreenScraperDevId = _configService.ScreenScraperDevId ?? string.Empty,
                ScreenScraperDevPassword = _configService.ScreenScraperDevPassword ?? string.Empty,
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
            _configService.ScreenScraperDevId = config.ScreenScraperDevId?.Trim() ?? string.Empty;
            _configService.ScreenScraperDevPassword = config.ScreenScraperDevPassword?.Trim() ?? string.Empty;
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
                    ss.DevId = _configService.ScreenScraperDevId;
                    ss.DevPassword = _configService.ScreenScraperDevPassword;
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

            _rateLimitService.ClearCooldowns();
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
            return DatVerificationMatrixBuilder.BuildMatrix(_datCacheService, _seriesService, _gameCatalogService);
        }

        public List<DatVerificationEntrySampleModel> GetDatVerificationEntries(string platformKey, string query = null, int limit = 50)
        {
            return DatVerificationMatrixBuilder.GetEntries(_datCacheService, _gameCatalogService, platformKey, query, limit);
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
                _gameCatalogService?.InvalidatePlatformCache(matchedPlatform?.CatalogId);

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

        public void Execute(SyncMissingMediaAssetsCommand message)
        {
            SyncMissingMediaAssets(message?.PlatformId);
        }

        public void SyncMissingMediaAssets(int? platformId = null, CancellationToken cancellationToken = default)
        {
            if (_seriesService == null || _mediaFileService == null || _httpClient == null)
            {
                return;
            }

            var settings = GetUnifiedSettings();
            var enabledScrapers = (settings.Scrapers ?? new List<MetadataScraperConfigModel>())
                .Where(s => s.Enabled)
                .OrderBy(s => s.Priority)
                .ToList();

            if (enabledScrapers.Count == 0)
            {
                return;
            }

            var platforms = platformId.HasValue
                ? new List<Platform> { _seriesService.GetSeries(platformId.Value) }.Where(p => p != null).ToList()
                : (_seriesService.GetAllSeries() ?? new List<Platform>());

            foreach (var platform in platforms)
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (platform == null || string.IsNullOrWhiteSpace(platform.Path) || !Directory.Exists(platform.Path))
                {
                    continue;
                }

                var romFiles = _mediaFileService.GetFilesBySeries(platform.Id) ?? new List<RomFile>();
                if (romFiles.Count == 0)
                {
                    continue;
                }

                var gamesById = (_episodeService?.GetEpisodeBySeries(platform.Id) ?? new List<Platforms.Game>())
                    .GroupBy(g => g.Id)
                    .ToDictionary(g => g.Key, g => g.First());

                var mediaRoot = Path.Combine(platform.Path, "media");
                var platformUpdated = false;

                foreach (var romFile in romFiles)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    if (romFile == null || string.IsNullOrWhiteSpace(romFile.RelativePath))
                    {
                        continue;
                    }

                    var availableScrapers = enabledScrapers
                        .Where(s => _rateLimitService.GetRemainingCooldown(s.Id) == null)
                        .ToList();

                    if (availableScrapers.Count == 0)
                    {
                        _logger?.Info("All enabled metadata scrapers are currently on cooldown; pausing missing media asset backfill until next scheduled cycle.");
                        if (platformUpdated)
                        {
                            GeneratePlatformGamelistXml(platform);
                        }

                        return;
                    }

                    var cleanFileStem = Path.GetFileNameWithoutExtension(romFile.RelativePath);
                    if (!NeedsAnyAssetFromScrapers(mediaRoot, cleanFileStem, availableScrapers))
                    {
                        continue;
                    }

                    Platforms.Game matchedGame = null;
                    if (romFile.Games?.Value != null && romFile.Games.Value.Count > 0)
                    {
                        matchedGame = romFile.Games.Value[0];
                    }
                    else if (gamesById.Count > 0)
                    {
                        matchedGame = gamesById.Values.FirstOrDefault(g => g.RomFileId == romFile.Id);
                    }

                    ScrapeMediaAssetsForImportedRom(platform, romFile, matchedGame);
                    platformUpdated = true;
                }

                if (platformUpdated)
                {
                    try
                    {
                        GeneratePlatformGamelistXml(platform);
                    }
                    catch (Exception ex)
                    {
                        _logger?.Warn(ex, "Unable to update gamelist.xml after media backfill for {0}", platform.Title);
                    }
                }
            }
        }

        private bool NeedsAnyAssetFromScrapers(
            string mediaRoot,
            string cleanFileStem,
            List<MetadataScraperConfigModel> scrapers)
        {
            foreach (var scraper in scrapers)
            {
                if ((scraper.BoxArt2d && !AssetExists(mediaRoot, "box2d", cleanFileStem, ".png")) ||
                    (scraper.BoxArt3d && !AssetExists(mediaRoot, "box3d", cleanFileStem, ".png")) ||
                    (scraper.Screenshots && !AssetExists(mediaRoot, "screenshots", cleanFileStem, ".png")) ||
                    (scraper.TitleScreens && !AssetExists(mediaRoot, "titlescreens", cleanFileStem, ".png")) ||
                    (scraper.ClearLogos && !AssetExists(mediaRoot, "marquee", cleanFileStem, ".png")) ||
                    (scraper.VideoPreviews && !AssetExists(mediaRoot, "videos", cleanFileStem, ".mp4")) ||
                    (scraper.ManualsPdf && !AssetExists(mediaRoot, "manuals", cleanFileStem, ".pdf")))
                {
                    return true;
                }
            }

            return false;
        }

        public void ScrapeMediaAssetsForImportedRom(Platform platform, RomFile romFile, Platforms.Game game)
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
            _gameCatalogService?.TryGetPlatformEntry(platform.CatalogId, out platformEntry);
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

                if (!_rateLimitService.TryAcquireRateLimitSlot(scraper.Id))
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
                    _rateLimitService.RegisterScraperCooldown(scraper.Id, TimeSpan.FromSeconds(15));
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

                var catalogPlatforms = GameCatalogProxy.GetBuiltInPlatforms();
                var catalogEntry = (platform.CatalogId > 0
                        ? catalogPlatforms.FirstOrDefault(p => p.CatalogId == platform.CatalogId)
                        : null)
                    ?? (!string.IsNullOrWhiteSpace(platform.TitleSlug)
                        ? catalogPlatforms.FirstOrDefault(p => string.Equals(p.Slug, platform.TitleSlug, StringComparison.OrdinalIgnoreCase))
                        : null)
                    ?? (!string.IsNullOrWhiteSpace(platform.Title)
                        ? catalogPlatforms.FirstOrDefault(p => string.Equals(p.Name, platform.Title, StringComparison.OrdinalIgnoreCase))
                        : null);

                var platformManufacturer = catalogEntry?.Manufacturer?.Trim();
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

            var allPlatforms = _seriesService.GetAllSeries() ?? new List<Platform>();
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

        public string GeneratePlatformGamelistXml(Platform platform)
        {
            return GamelistXmlGenerator.GeneratePlatformGamelistXml(
                platform,
                _configService,
                _diskProvider,
                _mediaFileService,
                _episodeService);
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

            var series = message.RomFile?.Platform?.Value ??
                         (message.RomFile != null ? _seriesService?.GetSeries(message.RomFile.PlatformId) : null);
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

        public void HandleAsync(GameImportedEvent message)
        {
            if (message?.EpisodeInfo?.Series == null)
            {
                return;
            }

            var firstEpisode = message.EpisodeInfo.Episodes?.FirstOrDefault();
            if (!message.NewDownload)
            {
                var queue = _pendingScanImports.GetOrAdd(
                    message.EpisodeInfo.Series.Id,
                    _ => new ConcurrentQueue<(RomFile ImportedFile, Platforms.Game FirstEpisode)>());
                queue.Enqueue((message.ImportedEpisode, firstEpisode));
                return;
            }

            _pendingDownloadImports.Enqueue((message.EpisodeInfo.Series, message.ImportedEpisode, firstEpisode));
            EnsureDownloadImportWorkerRunning();
        }

        private void EnsureDownloadImportWorkerRunning()
        {
            if (Interlocked.CompareExchange(ref _downloadImportWorkerActive, 1, 0) != 0)
            {
                return;
            }

            Task.Run(ProcessDownloadImportQueue);
        }

        private void ProcessDownloadImportQueue()
        {
            try
            {
                var dirtyPlatforms = new Dictionary<int, Platform>();
                while (_pendingDownloadImports.TryDequeue(out var item))
                {
                    try
                    {
                        ScrapeMediaAssetsForImportedRom(item.Series, item.ImportedFile, item.FirstEpisode);
                    }
                    catch (Exception ex)
                    {
                        _logger?.Warn(ex, "Unable to scrape metadata assets after ROM import for {0}", item.Series?.Title);
                    }

                    if (item.Series != null)
                    {
                        dirtyPlatforms[item.Series.Id] = item.Series;
                    }
                }

                foreach (var platform in dirtyPlatforms.Values)
                {
                    try
                    {
                        GeneratePlatformGamelistXml(platform);
                    }
                    catch (Exception ex)
                    {
                        _logger?.Warn(ex, "Unable to update gamelist.xml after ROM import for {0}", platform?.Title);
                    }
                }
            }
            finally
            {
                Interlocked.Exchange(ref _downloadImportWorkerActive, 0);
                if (!_pendingDownloadImports.IsEmpty)
                {
                    EnsureDownloadImportWorkerRunning();
                }
            }
        }

        private (string DevId, string DevPassword) ResolveScreenScraperDevCredentials(string overrideDevId = null, string overrideDevPassword = null)
        {
            var devId = !string.IsNullOrWhiteSpace(overrideDevId)
                ? overrideDevId.Trim()
                : (!string.IsNullOrWhiteSpace(_configService?.ScreenScraperDevId)
                    ? _configService.ScreenScraperDevId.Trim()
                    : Environment.GetEnvironmentVariable("CONTROLLARR_SCREENSCRAPER_DEVID")?.Trim());
            var devPass = !string.IsNullOrWhiteSpace(overrideDevPassword)
                ? overrideDevPassword.Trim()
                : (!string.IsNullOrWhiteSpace(_configService?.ScreenScraperDevPassword)
                    ? _configService.ScreenScraperDevPassword.Trim()
                    : Environment.GetEnvironmentVariable("CONTROLLARR_SCREENSCRAPER_DEVPASSWORD")?.Trim());
            return (devId, devPass);
        }

        private List<MetadataScraperConfigModel> BuildDefaultScrapers()
        {
            return new List<MetadataScraperConfigModel>
            {
                new MetadataScraperConfigModel
                {
                    Id = "mister_manuals_artwork",
                    Name = "MiSTer Update_All (ManualsDB & ArtworkDB)",
                    Description = "Keyless community PDF manuals (ajgowans / Moondandy on Archive.org) and 2D/3D box art, screenshots, and title screens (chipster6502)",
                    RequiresCredentials = false,
                    Enabled = _configService.EnableMisterMedia,
                    Priority = 1,
                    PublishingMetadata = false,
                    BoxArt2d = true,
                    BoxArt3d = true,
                    Screenshots = true,
                    TitleScreens = true,
                    ClearLogos = false,
                    VideoPreviews = false,
                    ManualsPdf = true
                },
                new MetadataScraperConfigModel
                {
                    Id = "screenscraper",
                    Name = "ScreenScraper.fr",
                    Description = "Comprehensive retro artwork, 3D box renders, clear logos, gameplay video snaps (.mp4), and PDF manuals",
                    RequiresCredentials = true,
                    Enabled = _configService.EnableScreenScraper,
                    Priority = 2,
                    Username = _configService.ScreenScraperUsername ?? string.Empty,
                    Password = _configService.ScreenScraperPassword ?? string.Empty,
                    DevId = _configService.ScreenScraperDevId ?? string.Empty,
                    DevPassword = _configService.ScreenScraperDevPassword ?? string.Empty,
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
                    Priority = 3,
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
                    Priority = 4,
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
                    Priority = 5,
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
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException)
            {
                _logger?.Trace(ex, "Unable to resolve metadata_scrapers.json path");
                return null;
            }
        }

        private bool AssetExists(string mediaRoot, string subFolder, string fileStem, string extension)
        {
            var extensions = AllowedAssetExtensionsByType.TryGetValue(subFolder, out var allowed)
                ? allowed
                : new[] { extension };

            foreach (var ext in extensions)
            {
                var path = Path.Combine(mediaRoot, subFolder, $"{fileStem}{ext}");
                if (_diskProvider != null && _diskProvider.FileExists(path))
                {
                    return true;
                }

                if (File.Exists(path) && new FileInfo(path).Length > 0)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
