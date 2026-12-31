using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Controllarr.Common.Http;
using ICSharpCode.SharpZipLib.Zip;

namespace Controllarr.Core.MetadataSource.Game
{
    public partial class GameMediaAssetService
    {
        private static readonly TimeSpan MisterIndexCacheTtl = TimeSpan.FromHours(24);
        private static readonly Regex MisterNonAlphaNumRegex = new Regex(@"[^a-z0-9]+", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private sealed class MisterPlatformMapping
        {
            public string ManualsDbSystem { get; init; }
            public string ArtworkRepo { get; init; }
            public string ArtworkSystem { get; init; }
        }

        private sealed class MisterIndexBucket
        {
            public Dictionary<string, string> Exact { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            public Dictionary<string, string> Normalized { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }

        private sealed class MisterPlatformMediaIndex
        {
            public DateTime CachedAtUtc { get; init; }
            public Dictionary<string, MisterIndexBucket> Buckets { get; } = new Dictionary<string, MisterIndexBucket>(StringComparer.OrdinalIgnoreCase);
        }

        private static readonly Dictionary<string, MisterPlatformMapping> MisterPlatformMappings =
            new Dictionary<string, MisterPlatformMapping>(StringComparer.OrdinalIgnoreCase)
            {
                ["nes"] = new MisterPlatformMapping { ManualsDbSystem = "nes", ArtworkRepo = "artworkdb-nintendo-consoles", ArtworkSystem = "nes" },
                ["fds"] = new MisterPlatformMapping { ManualsDbSystem = "fds", ArtworkRepo = "artworkdb-nintendo-consoles", ArtworkSystem = "fds" },
                ["snes"] = new MisterPlatformMapping { ManualsDbSystem = "snes", ArtworkRepo = "artworkdb-nintendo-consoles", ArtworkSystem = "snes" },
                ["n64"] = new MisterPlatformMapping { ManualsDbSystem = "n64", ArtworkRepo = "artworkdb-nintendo-consoles", ArtworkSystem = "n64" },
                ["gameboy"] = new MisterPlatformMapping { ManualsDbSystem = "gameboy", ArtworkRepo = "artworkdb-nintendo-handhelds", ArtworkSystem = "gameboy" },
                ["gb"] = new MisterPlatformMapping { ManualsDbSystem = "gameboy", ArtworkRepo = "artworkdb-nintendo-handhelds", ArtworkSystem = "gameboy" },
                ["gbc"] = new MisterPlatformMapping { ManualsDbSystem = "gbc", ArtworkRepo = "artworkdb-nintendo-handhelds", ArtworkSystem = "gbc" },
                ["gba"] = new MisterPlatformMapping { ManualsDbSystem = "gba", ArtworkRepo = "artworkdb-nintendo-handhelds", ArtworkSystem = "gba" },
                ["virtualboy"] = new MisterPlatformMapping { ManualsDbSystem = "virtualboy", ArtworkRepo = "artworkdb-nintendo-handhelds", ArtworkSystem = "virtualboy" },
                ["pokemonmini"] = new MisterPlatformMapping { ManualsDbSystem = "pokemonmini", ArtworkRepo = "artworkdb-nintendo-handhelds", ArtworkSystem = "pokemonmini" },
                ["gameandwatch"] = new MisterPlatformMapping { ManualsDbSystem = "gameandwatch" },
                ["genesis"] = new MisterPlatformMapping { ManualsDbSystem = "megadrive", ArtworkRepo = "artworkdb-sega", ArtworkSystem = "genesis" },
                ["megadrive"] = new MisterPlatformMapping { ManualsDbSystem = "megadrive", ArtworkRepo = "artworkdb-sega", ArtworkSystem = "genesis" },
                ["segacd"] = new MisterPlatformMapping { ManualsDbSystem = "segacd", ArtworkRepo = "artworkdb-sega", ArtworkSystem = "megacd" },
                ["megacd"] = new MisterPlatformMapping { ManualsDbSystem = "segacd", ArtworkRepo = "artworkdb-sega", ArtworkSystem = "megacd" },
                ["sega32x"] = new MisterPlatformMapping { ManualsDbSystem = "sega32x", ArtworkRepo = "artworkdb-sega", ArtworkSystem = "sega32x" },
                ["sms"] = new MisterPlatformMapping { ManualsDbSystem = "sms", ArtworkRepo = "artworkdb-sega", ArtworkSystem = "sms" },
                ["gamegear"] = new MisterPlatformMapping { ManualsDbSystem = "gamegear", ArtworkRepo = "artworkdb-sega", ArtworkSystem = "gamegear" },
                ["sg1000"] = new MisterPlatformMapping { ManualsDbSystem = "sg1000", ArtworkRepo = "artworkdb-sega", ArtworkSystem = "sg1000" },
                ["saturn"] = new MisterPlatformMapping { ManualsDbSystem = "segasaturn", ArtworkRepo = "artworkdb-sega", ArtworkSystem = "saturn" },
                ["psx"] = new MisterPlatformMapping { ManualsDbSystem = "psx", ArtworkRepo = "artworkdb-sony", ArtworkSystem = "psx" },
                ["ps1"] = new MisterPlatformMapping { ManualsDbSystem = "psx", ArtworkRepo = "artworkdb-sony", ArtworkSystem = "psx" },
                ["pocketstation"] = new MisterPlatformMapping { ManualsDbSystem = "pocketstation" },
                ["tg16"] = new MisterPlatformMapping { ManualsDbSystem = "turbografx16", ArtworkRepo = "artworkdb-nec", ArtworkSystem = "tg16" },
                ["pce"] = new MisterPlatformMapping { ManualsDbSystem = "turbografx16", ArtworkRepo = "artworkdb-nec", ArtworkSystem = "tg16" },
                ["tgcd"] = new MisterPlatformMapping { ManualsDbSystem = "turbografxcd", ArtworkRepo = "artworkdb-nec", ArtworkSystem = "tgcd" },
                ["pcecd"] = new MisterPlatformMapping { ManualsDbSystem = "turbografxcd", ArtworkRepo = "artworkdb-nec", ArtworkSystem = "tgcd" },
                ["neogeo"] = new MisterPlatformMapping { ManualsDbSystem = "neogeoaes", ArtworkRepo = "artworkdb-snk", ArtworkSystem = "neogeo" },
                ["neogeocd"] = new MisterPlatformMapping { ManualsDbSystem = "neogeocd", ArtworkRepo = "artworkdb-snk", ArtworkSystem = "neogeo-cd" },
                ["ngp"] = new MisterPlatformMapping { ManualsDbSystem = "ngp", ArtworkRepo = "artworkdb-snk", ArtworkSystem = "neogeopocket" },
                ["ngpc"] = new MisterPlatformMapping { ManualsDbSystem = "ngpc", ArtworkRepo = "artworkdb-snk", ArtworkSystem = "neogeopocket-color" },
                ["atari2600"] = new MisterPlatformMapping { ManualsDbSystem = "atari2600", ArtworkRepo = "artworkdb-atari", ArtworkSystem = "atari2600" },
                ["atari5200"] = new MisterPlatformMapping { ManualsDbSystem = "atari5200", ArtworkRepo = "artworkdb-atari", ArtworkSystem = "atari5200" },
                ["atari7800"] = new MisterPlatformMapping { ManualsDbSystem = "atari7800", ArtworkRepo = "artworkdb-atari", ArtworkSystem = "atari7800" },
                ["atarilynx"] = new MisterPlatformMapping { ManualsDbSystem = "atarilynx", ArtworkRepo = "artworkdb-atari", ArtworkSystem = "atarilynx" },
                ["lynx"] = new MisterPlatformMapping { ManualsDbSystem = "atarilynx", ArtworkRepo = "artworkdb-atari", ArtworkSystem = "atarilynx" },
                ["jaguar"] = new MisterPlatformMapping { ManualsDbSystem = "jaguar", ArtworkRepo = "artworkdb-atari", ArtworkSystem = "jaguar" },
                ["jaguarcd"] = new MisterPlatformMapping { ManualsDbSystem = "jaguarcd" },
                ["3do"] = new MisterPlatformMapping { ManualsDbSystem = "3do", ArtworkRepo = "artworkdb-misc", ArtworkSystem = "3do" },
                ["cdi"] = new MisterPlatformMapping { ManualsDbSystem = "cdi", ArtworkRepo = "artworkdb-misc", ArtworkSystem = "cd-i" },
                ["colecovision"] = new MisterPlatformMapping { ManualsDbSystem = "colecovision", ArtworkRepo = "artworkdb-misc", ArtworkSystem = "coleco" },
                ["coleco"] = new MisterPlatformMapping { ManualsDbSystem = "colecovision", ArtworkRepo = "artworkdb-misc", ArtworkSystem = "coleco" },
                ["intellivision"] = new MisterPlatformMapping { ManualsDbSystem = "intellivision", ArtworkRepo = "artworkdb-misc", ArtworkSystem = "intellivision" },
                ["vectrex"] = new MisterPlatformMapping { ManualsDbSystem = "vectrex", ArtworkRepo = "artworkdb-misc", ArtworkSystem = "vectrex" },
                ["odyssey2"] = new MisterPlatformMapping { ManualsDbSystem = "odyssey2", ArtworkRepo = "artworkdb-misc", ArtworkSystem = "odyssey2" },
                ["channelf"] = new MisterPlatformMapping { ManualsDbSystem = "channelf" },
                ["wonderswan"] = new MisterPlatformMapping { ManualsDbSystem = "wonderswanc", ArtworkRepo = "artworkdb-bandai", ArtworkSystem = "wonderswan" },
                ["wonderswancolor"] = new MisterPlatformMapping { ManualsDbSystem = "wonderswanc", ArtworkRepo = "artworkdb-bandai", ArtworkSystem = "wonderswan-color" },
                ["amigacd32"] = new MisterPlatformMapping { ArtworkRepo = "artworkdb-misc", ArtworkSystem = "amigacd32" },
                ["superacan"] = new MisterPlatformMapping { ManualsDbSystem = "superacan" },
                ["supervision"] = new MisterPlatformMapping { ManualsDbSystem = "supervision" },
                ["gamecom"] = new MisterPlatformMapping { ManualsDbSystem = "gamedotcom" },
                ["arcadia2001"] = new MisterPlatformMapping { ManualsDbSystem = "arcadia2001" },
                ["astrocade"] = new MisterPlatformMapping { ManualsDbSystem = "ballyastrocade" },
                ["creativision"] = new MisterPlatformMapping { ManualsDbSystem = "creativision" },
                ["loopy"] = new MisterPlatformMapping { ManualsDbSystem = "loopy" }
            };

        private readonly ConcurrentDictionary<string, MisterPlatformMediaIndex> _misterIndexCache =
            new ConcurrentDictionary<string, MisterPlatformMediaIndex>(StringComparer.OrdinalIgnoreCase);

        private Dictionary<string, string> ResolveMisterMediaAssetUrls(
            MetadataScraperConfigModel scraper,
            PlatformCatalogEntry platformEntry,
            string gameTitle,
            string cleanFileStem)
        {
            var urls = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var slug = platformEntry?.Slug?.Trim();
            if (string.IsNullOrWhiteSpace(slug) || !MisterPlatformMappings.TryGetValue(slug, out var mapping))
            {
                return urls;
            }

            var index = GetOrLoadMisterPlatformIndex(slug, mapping);
            if (index == null)
            {
                return urls;
            }

            TryAddMisterAssetMatch(urls, index, "manuals", scraper.ManualsPdf, cleanFileStem, gameTitle);
            TryAddMisterAssetMatch(urls, index, "box2d", scraper.BoxArt2d, cleanFileStem, gameTitle);
            TryAddMisterAssetMatch(urls, index, "box3d", scraper.BoxArt3d, cleanFileStem, gameTitle);
            TryAddMisterAssetMatch(urls, index, "screenshots", scraper.Screenshots, cleanFileStem, gameTitle);
            TryAddMisterAssetMatch(urls, index, "titlescreens", scraper.TitleScreens, cleanFileStem, gameTitle);

            return urls;
        }

        private MisterPlatformMediaIndex GetOrLoadMisterPlatformIndex(string slug, MisterPlatformMapping mapping)
        {
            if (_misterIndexCache.TryGetValue(slug, out var cached) &&
                DateTime.UtcNow - cached.CachedAtUtc < MisterIndexCacheTtl)
            {
                return cached;
            }

            var index = new MisterPlatformMediaIndex { CachedAtUtc = DateTime.UtcNow };

            if (!string.IsNullOrWhiteSpace(mapping.ManualsDbSystem))
            {
                var manualsDbUrl = $"https://raw.githubusercontent.com/ajgowans/manualsdb-{mapping.ManualsDbSystem}/db/db.json.zip";
                var bucket = LoadMisterDownloaderDbBucket(manualsDbUrl);
                if (bucket != null)
                {
                    index.Buckets["manuals"] = bucket;
                }
            }

            if (!string.IsNullOrWhiteSpace(mapping.ArtworkRepo) && !string.IsNullOrWhiteSpace(mapping.ArtworkSystem))
            {
                var artworkSpecs = new (string AssetType, string Suffix)[]
                {
                    ("box2d", "box2d"),
                    ("box3d", "box3d"),
                    ("screenshots", "screenshots"),
                    ("titlescreens", "titles")
                };

                foreach (var (assetType, suffix) in artworkSpecs)
                {
                    var artUrl = $"https://raw.githubusercontent.com/chipster6502/{mapping.ArtworkRepo}/db/{mapping.ArtworkSystem}_{suffix}.json.zip";
                    var bucket = LoadMisterDownloaderDbBucket(artUrl);
                    if (bucket != null)
                    {
                        index.Buckets[assetType] = bucket;
                    }
                }
            }

            _misterIndexCache[slug] = index;
            return index;
        }

        private MisterIndexBucket LoadMisterDownloaderDbBucket(string dbZipUrl)
        {
            if (_httpClient == null || string.IsNullOrWhiteSpace(dbZipUrl))
            {
                return null;
            }

            try
            {
                var request = new HttpRequest(dbZipUrl)
                {
                    SuppressHttpError = true,
                    RequestTimeout = TimeSpan.FromSeconds(20)
                };

                var response = _httpClient.Execute(request);
                if (response == null || response.HasHttpError || response.StatusCode == HttpStatusCode.NotFound ||
                    response.ResponseData == null || response.ResponseData.Length == 0)
                {
                    return null;
                }

                using var jsonStream = ExtractDownloaderJsonStream(response.ResponseData);
                if (jsonStream == null)
                {
                    return null;
                }

                using var doc = JsonDocument.Parse(jsonStream);
                var root = doc.RootElement;
                if (root.ValueKind != JsonValueKind.Object ||
                    !root.TryGetProperty("files", out var filesEl) ||
                    filesEl.ValueKind != JsonValueKind.Object)
                {
                    return null;
                }

                var baseFilesUrl = root.TryGetProperty("base_files_url", out var baseEl) && baseEl.ValueKind == JsonValueKind.String
                    ? baseEl.GetString()?.TrimEnd('/')
                    : null;

                var bucket = new MisterIndexBucket();

                foreach (var fileProp in filesEl.EnumerateObject())
                {
                    var keyPath = fileProp.Name.TrimStart('|');
                    if (string.IsNullOrWhiteSpace(keyPath))
                    {
                        continue;
                    }

                    string resolvedUrl = null;
                    if (fileProp.Value.ValueKind == JsonValueKind.Object &&
                        fileProp.Value.TryGetProperty("url", out var urlEl) &&
                        urlEl.ValueKind == JsonValueKind.String)
                    {
                        resolvedUrl = urlEl.GetString();
                    }

                    if (string.IsNullOrWhiteSpace(resolvedUrl) && !string.IsNullOrWhiteSpace(baseFilesUrl))
                    {
                        var encodedSegments = Uri.EscapeDataString(keyPath)
                            .Replace("%2F", "/", StringComparison.Ordinal);
                        resolvedUrl = $"{baseFilesUrl}/{encodedSegments.TrimStart('/')}";
                    }

                    if (string.IsNullOrWhiteSpace(resolvedUrl))
                    {
                        continue;
                    }

                    var stem = Path.GetFileNameWithoutExtension(keyPath);
                    if (string.IsNullOrWhiteSpace(stem))
                    {
                        continue;
                    }

                    bucket.Exact.TryAdd(stem, resolvedUrl);

                    var normalized = NormalizeMisterLookupKey(stem);
                    if (!string.IsNullOrWhiteSpace(normalized))
                    {
                        bucket.Normalized.TryAdd(normalized, resolvedUrl);
                    }
                }

                return bucket;
            }
            catch (Exception ex)
            {
                _logger?.Debug(ex, "Unable to load MiSTer media database from {0}", dbZipUrl);
                return null;
            }
        }

        private static Stream ExtractDownloaderJsonStream(byte[] payload)
        {
            if (payload == null || payload.Length == 0)
            {
                return null;
            }

            if (payload.Length >= 2 && payload[0] == 0x50 && payload[1] == 0x4B)
            {
                var ms = new MemoryStream(payload, writable: false);
                using var zip = new ZipInputStream(ms);
                var entry = zip.GetNextEntry();
                if (entry != null)
                {
                    var extracted = new MemoryStream();
                    zip.CopyTo(extracted);
                    extracted.Position = 0;
                    return extracted;
                }

                ms.Dispose();
                return null;
            }

            return new MemoryStream(payload, writable: false);
        }

        private static void TryAddMisterAssetMatch(
            Dictionary<string, string> urls,
            MisterPlatformMediaIndex index,
            string assetType,
            bool enabledForAsset,
            string cleanFileStem,
            string gameTitle)
        {
            if (!enabledForAsset ||
                urls.ContainsKey(assetType) ||
                !index.Buckets.TryGetValue(assetType, out var bucket))
            {
                return;
            }

            if (!string.IsNullOrWhiteSpace(cleanFileStem) && bucket.Exact.TryGetValue(cleanFileStem, out var exactStemUrl))
            {
                urls[assetType] = exactStemUrl;
                return;
            }

            if (!string.IsNullOrWhiteSpace(gameTitle) && bucket.Exact.TryGetValue(gameTitle, out var exactTitleUrl))
            {
                urls[assetType] = exactTitleUrl;
                return;
            }

            var normStem = NormalizeMisterLookupKey(cleanFileStem);
            if (!string.IsNullOrWhiteSpace(normStem) && bucket.Normalized.TryGetValue(normStem, out var normStemUrl))
            {
                urls[assetType] = normStemUrl;
                return;
            }

            var normTitle = NormalizeMisterLookupKey(gameTitle);
            if (!string.IsNullOrWhiteSpace(normTitle) && bucket.Normalized.TryGetValue(normTitle, out var normTitleUrl))
            {
                urls[assetType] = normTitleUrl;
            }
        }

        private static string NormalizeMisterLookupKey(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return string.Empty;
            }

            var stripped = TrailingParenTagsRegex.Replace(value.Trim(), string.Empty);
            stripped = DiscSuffixStripRegex.Replace(stripped, string.Empty);
            stripped = MisterNonAlphaNumRegex.Replace(stripped, " ").Trim().ToLowerInvariant();
            return stripped;
        }
    }
}
