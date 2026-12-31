using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Controllarr.Common.Http;

namespace Controllarr.Core.MetadataSource.Game
{
    public partial class GameMediaAssetService
    {
        private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

        internal static string DecodeUtf8ResponseContent(HttpResponse response)
        {
            if (response == null)
            {
                return string.Empty;
            }

            if (response.ResponseData != null && response.ResponseData.Length > 0)
            {
                try
                {
                    return StrictUtf8.GetString(response.ResponseData);
                }
                catch (DecoderFallbackException)
                {
                    // Fall back to HttpResponse.Content when bytes are non-UTF-8 (e.g., Latin-1)
                }
            }

            return response.Content ?? string.Empty;
        }

        internal static int GetEffectiveMaxRequestsPerMinute(string scraperId)
        {
            return ScraperRateLimitService.DefaultInstance.GetEffectiveMaxRequestsPerMinute(scraperId);
        }

        internal static TimeSpan? GetRemainingCooldown(string scraperId)
        {
            return ScraperRateLimitService.DefaultInstance.GetRemainingCooldown(scraperId);
        }

        internal static void ResetScraperCooldownsForTests()
        {
            ScraperRateLimitService.DefaultInstance.ResetAll();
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

        private Dictionary<string, string> ResolveScraperAssetUrls(
            MetadataScraperConfigModel scraper,
            PlatformCatalogEntry platformEntry,
            string gameTitle,
            string cleanFileStem)
        {
            var urls = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            if (string.Equals(scraper.Id, "mister_manuals_artwork", StringComparison.OrdinalIgnoreCase))
            {
                return ResolveMisterMediaAssetUrls(scraper, platformEntry, gameTitle, cleanFileStem);
            }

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
                var (devId, devPass) = ResolveScreenScraperDevCredentials(scraper.DevId, scraper.DevPassword);
                var devParams = !string.IsNullOrWhiteSpace(devId) && !string.IsNullOrWhiteSpace(devPass)
                    ? $"&devid={Uri.EscapeDataString(devId)}&devpassword={Uri.EscapeDataString(devPass)}"
                    : string.Empty;

                var url = $"https://api.screenscraper.fr/api2/jeuRecherche.php?output=json{devParams}&ssid={Uri.EscapeDataString(scraper.Username)}&sspassword={Uri.EscapeDataString(scraper.Password)}&softname=Controllarr&recherche={Uri.EscapeDataString(gameTitle)}";
                var response = ExecuteRateLimitedRequest(scraper.Id, url);
                if (response != null && TryParseScraperJson(scraper.Id, scraper.Name, DecodeUtf8ResponseContent(response), out var doc))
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
                if (response != null && TryParseScraperJson(scraper.Id, scraper.Name, DecodeUtf8ResponseContent(response), out var doc))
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
                            _rateLimitService.RegisterScraperCooldown("igdb", cooldown.Value);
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
                    _logger?.Warn("Scraper {0} rejected login credentials ('{1}'); pausing for 6 hours and cascading to next priority scraper. ScreenScraper API v2 requires registered developer credentials — configure Developer ID / Developer Password under Settings -> Metadata -> ScreenScraper.fr (or CONTROLLARR_SCREENSCRAPER_DEVID / CONTROLLARR_SCREENSCRAPER_DEVPASSWORD).", scraperName, singleLine);
                    _rateLimitService.RegisterScraperCooldown(scraperId, TimeSpan.FromHours(6), "Authentication failed — check credentials");
                    return false;
                }

                if (singleLine.Contains("fermée", StringComparison.OrdinalIgnoreCase) ||
                    singleLine.Contains("fermee", StringComparison.OrdinalIgnoreCase) ||
                    singleLine.Contains("closed", StringComparison.OrdinalIgnoreCase))
                {
                    _logger?.Debug("Scraper {0} API temporarily closed ('{1}'); pausing for 15 minutes and cascading to next priority scraper.", scraperName, singleLine);
                    _rateLimitService.RegisterScraperCooldown(scraperId, TimeSpan.FromMinutes(15), "Provider API temporarily closed");
                    return false;
                }

                _logger?.Debug("Scraper {0} returned non-JSON response ('{1}'); registering cooldown and cascading to next priority scraper.", scraperName, singleLine);
                _rateLimitService.RegisterScraperCooldown(scraperId, TimeSpan.FromMinutes(2), "Unexpected non-JSON response");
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
                _rateLimitService.RegisterScraperCooldown(scraperId, TimeSpan.FromSeconds(30));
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
                RequestTimeout = url.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)
                    ? TimeSpan.FromSeconds(45)
                    : TimeSpan.FromSeconds(15)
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
                        _rateLimitService.RegisterScraperCooldown(scraperId, cdnCooldown);
                    }

                    return null;
                }

                var cooldown = ComputeApiErrorCooldown(scraperId, response);
                if (cooldown.HasValue)
                {
                    _rateLimitService.RegisterScraperCooldown(scraperId, cooldown.Value);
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

            var resolvedDestPath = ResolveDestinationPathWithSourceExtension(url, destinationPath);

            if (File.Exists(resolvedDestPath) && new FileInfo(resolvedDestPath).Length > 0)
            {
                return;
            }

            var response = ExecuteRateLimitedRequest(scraperId, url, isCdnDownload: true);
            if (response?.ResponseData == null || response.ResponseData.Length < 64)
            {
                return;
            }

            var folder = Path.GetDirectoryName(resolvedDestPath);
            if (!string.IsNullOrWhiteSpace(folder) && !Directory.Exists(folder))
            {
                Directory.CreateDirectory(folder);
            }

            File.WriteAllBytes(resolvedDestPath, response.ResponseData);
        }

        private static string ResolveDestinationPathWithSourceExtension(string url, string destinationPath)
        {
            if (!destinationPath.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
            {
                return destinationPath;
            }

            var cleanUrl = url.Split('?', '#')[0];
            var sourceExt = Path.GetExtension(cleanUrl);
            if (string.Equals(sourceExt, ".jpg", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(sourceExt, ".jpeg", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(sourceExt, ".webp", StringComparison.OrdinalIgnoreCase))
            {
                return Path.ChangeExtension(destinationPath, sourceExt.ToLowerInvariant());
            }

            return destinationPath;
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

        private void UpdateScreenScraperUserLimits(JsonElement responseElement)
        {
            if (!responseElement.TryGetProperty("ssuser", out var ssUserEl) ||
                ssUserEl.ValueKind != JsonValueKind.Object)
            {
                return;
            }

            if (TryGetFlexibleInt(ssUserEl, "maxrequestspermin", out var maxPerMin) && maxPerMin > 0)
            {
                _rateLimitService.SetDynamicRequestsPerMinute("screenscraper", maxPerMin);
            }

            if (TryGetFlexibleInt(ssUserEl, "requeststoday", out var requestsToday) &&
                TryGetFlexibleInt(ssUserEl, "maxrequestsperday", out var maxPerDay) &&
                maxPerDay > 0)
            {
                _rateLimitService.SetQuotaSummary("screenscraper", $"{requestsToday:N0} / {maxPerDay:N0} today");
                if (requestsToday >= maxPerDay)
                {
                    _rateLimitService.RegisterScraperCooldown("screenscraper", GetDurationUntilNextParisMidnightUtc(DateTime.UtcNow), "Daily quota reached");
                }
            }
        }

        private void UpdateTheGamesDbMonthlyAllowance(JsonElement rootElement)
        {
            if (!TryGetFlexibleInt(rootElement, "remaining_monthly_allowance", out var remaining))
            {
                return;
            }

            TryGetFlexibleInt(rootElement, "extra_allowance", out var extra);
            var totalRemaining = Math.Max(0, remaining + extra);
            _rateLimitService.SetQuotaSummary("thegamesdb", $"{totalRemaining:N0} remaining this month");

            if (totalRemaining > 0)
            {
                return;
            }

            var cooldown = TimeSpan.FromHours(1);
            if (TryGetFlexibleInt(rootElement, "allowance_refresh_timer", out var refreshSeconds) && refreshSeconds > 0)
            {
                cooldown = ClampTheGamesDbRefreshTimer(refreshSeconds);
            }

            _rateLimitService.RegisterScraperCooldown("thegamesdb", cooldown, "Monthly allowance exhausted");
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
            catch (Exception ex)
            {
                StaticLogger.Trace(ex, "Unable to parse TheGamesDB cooldown JSON response");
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
    }
}
