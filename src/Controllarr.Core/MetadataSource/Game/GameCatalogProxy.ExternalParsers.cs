using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Controllarr.Core.Dat;

namespace Controllarr.Core.MetadataSource.Game
{
    public partial class GameCatalogProxy
    {
        private List<GameCatalogEntry> ParseNswdbXmlContent(
            PlatformCatalogEntry platform,
            string xmlContent,
            HashSet<string> seenNames,
            bool forceRefresh = false,
            HashSet<string> seenHashes = null)
        {
            var results = new List<GameCatalogEntry>();
            var datEntries = new List<DatEntry>();
            var seenCacheHashes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            try
            {
                var doc = XDocument.Parse(xmlContent);
                foreach (var releaseEl in doc.Descendants("release"))
                {
                    var name = releaseEl.Element("name")?.Value?.Trim();
                    var releaseName = releaseEl.Element("releasename")?.Value?.Trim() ?? releaseEl.Element("filename")?.Value?.Trim();

                    if (string.IsNullOrWhiteSpace(name) || !IsValidGameTitle(name))
                    {
                        var resolvedTitle = CleanSceneReleaseTitle(releaseName);
                        if (!string.IsNullOrWhiteSpace(resolvedTitle) && IsValidGameTitle(resolvedTitle))
                        {
                            name = resolvedTitle;
                        }
                    }

                    if (string.IsNullOrWhiteSpace(name) || !IsValidGameTitle(name))
                    {
                        continue;
                    }

                    var region = releaseEl.Element("region")?.Value?.Trim();
                    var languages = releaseEl.Element("languages")?.Value?.Trim();
                    var serial = releaseEl.Element("serial")?.Value?.Trim();
                    var releaseType = releaseEl.Element("type")?.Value?.Trim();
                    var rawTitleId = releaseEl.Element("titleid")?.Value?.Trim();
                    var gameId = rawTitleId ?? serial;
                    var normalizedCrc = DatEntryHashHelper.NormalizeHash(releaseEl.Element("imgcrc")?.Value, isCrc32: true);
                    var revision = releaseEl.Element("revision")?.Value?.Trim();

                    var isDlc = string.Equals(releaseType, "3", StringComparison.OrdinalIgnoreCase);
                    var isUpdate = string.Equals(releaseType, "2", StringComparison.OrdinalIgnoreCase);

                    if (isDlc || isUpdate)
                    {
                        name = Regex.Replace(name, @"\s*(?:\*DLC\*|\[DLC\]|\*Update\*|\[Update\])\s*", " ", RegexOptions.IgnoreCase).Trim();
                    }

                    var isExplicitEshop = string.Equals(releaseType, "4", StringComparison.OrdinalIgnoreCase) ||
                                          (!string.IsNullOrWhiteSpace(serial) && serial.StartsWith("LA-N-", StringComparison.OrdinalIgnoreCase)) ||
                                          (!string.IsNullOrWhiteSpace(releaseName) && releaseName.Contains("eShop", StringComparison.OrdinalIgnoreCase));
                    var isExplicitCart = string.Equals(releaseType, "1", StringComparison.OrdinalIgnoreCase) ||
                                         (!string.IsNullOrWhiteSpace(serial) && serial.StartsWith("LA-H-", StringComparison.OrdinalIgnoreCase));

                    var isSwitchEshopPlatform = string.Equals(platform?.Slug, "switcheshop", StringComparison.OrdinalIgnoreCase);
                    if (isDlc || isUpdate)
                    {
                        if (isSwitchEshopPlatform && isExplicitCart)
                        {
                            continue;
                        }

                        if (!isSwitchEshopPlatform && isExplicitEshop)
                        {
                            continue;
                        }
                    }
                    else
                    {
                        if (isSwitchEshopPlatform && !isExplicitEshop)
                        {
                            continue;
                        }

                        if (!isSwitchEshopPlatform && isExplicitEshop)
                        {
                            continue;
                        }
                    }

                    var explicitXmlRegion = string.IsNullOrWhiteSpace(region) ? null : region;
                    var regionLabel = ResolveCatalogRegionLabel(region, languages, gameId, name);

                    var revSuffix = !string.IsNullOrWhiteSpace(revision) && revision != "0" && revision != "000"
                        ? $" (Rev {revision})"
                        : string.Empty;
                    var baseWithRegion = EnsureGeographicRegionTag(name, name, string.IsNullOrWhiteSpace(explicitXmlRegion) ? null : regionLabel);
                    var noIntroName = !string.IsNullOrEmpty(revSuffix) && !baseWithRegion.Contains("(Rev ", StringComparison.OrdinalIgnoreCase)
                        ? $"{baseWithRegion}{revSuffix}"
                        : baseWithRegion;

                    if (isDlc && !UpdateTagRegex.IsMatch(noIntroName))
                    {
                        noIntroName = $"{noIntroName} (DLC)";
                    }
                    else if (isUpdate && !PatchUpdateTagRegex.IsMatch(noIntroName))
                    {
                        noIntroName = $"{noIntroName} (Update)";
                    }

                    if (normalizedCrc != null && !HasSeenHash(seenCacheHashes, null, null, null, normalizedCrc))
                    {
                        RegisterHashes(seenCacheHashes, null, null, null, normalizedCrc);
                        datEntries.Add(new DatEntry
                        {
                            GameName = noIntroName,
                            RomName = isSwitchEshopPlatform ? $"{noIntroName}.nsp" : $"{noIntroName}.xci",
                            Crc32 = normalizedCrc,
                            Region = explicitXmlRegion ?? regionLabel
                        });
                    }

                    if (!IsValidCrc32(normalizedCrc) ||
                        HasSeenHash(seenHashes, null, null, null, normalizedCrc) ||
                        !seenNames.Add(noIntroName))
                    {
                        continue;
                    }

                    RegisterHashes(seenHashes, null, null, null, normalizedCrc);

                    var entry = CreateCatalogEntryFromNoIntroName(
                        platform,
                        noIntroName,
                        platform.ReleaseYear,
                        "NSWDB Switch Catalog",
                        explicitDatRegion: explicitXmlRegion);
                    if (entry != null)
                    {
                        entry.ExpectedCrc32 = normalizedCrc;
                        entry.TitleId = !string.IsNullOrWhiteSpace(rawTitleId) ? rawTitleId : gameId;
                        results.Add(entry);
                    }
                }

                if (datEntries.Count > 0 && _datCacheService != null)
                {
                    var catalogName = $"{platform.Name} (NSWDB)";
                    var existing = _datCacheService.GetAllDatFiles();
                    var existingFile = existing?.FirstOrDefault(d => string.Equals(d.Name, catalogName, StringComparison.OrdinalIgnoreCase));
                    if (forceRefresh || existingFile == null || !string.Equals(existingFile.Version, "v3", StringComparison.OrdinalIgnoreCase))
                    {
                        _datCacheService.Insert(
                            new DatFile
                            {
                                Name = catalogName,
                                Description = platform.Slug,
                                Version = "v3",
                                Category = "NSWDB",
                                CreatedAt = DateTime.UtcNow
                            },
                            datEntries);
                    }
                }
            }
            catch (Exception ex)
            {
                _logger?.Warn(ex, "Unable to parse NSWDB XML catalog for {0}", platform.Name);
            }

            return results;
        }

        public static string GetIndieHandheldCatalogUrl(string slug)
        {
            return slug?.ToLowerInvariant() switch
            {
                "arduboy" => "https://arduboy.ried.cl/repo.json",
                _ => null
            };
        }

        public List<GameCatalogEntry> ParseArduboyRepoJsonContent(
            PlatformCatalogEntry platform,
            string jsonContent,
            HashSet<string> seenNames)
        {
            var results = new List<GameCatalogEntry>();

            if (platform == null || string.IsNullOrWhiteSpace(jsonContent))
            {
                return results;
            }

            try
            {
                var root = Newtonsoft.Json.Linq.JObject.Parse(jsonContent);
                if (root["items"] is not Newtonsoft.Json.Linq.JArray items)
                {
                    return results;
                }

                foreach (var item in items.OfType<Newtonsoft.Json.Linq.JObject>())
                {
                    var title = ((string)item["title"])?.Trim();
                    if (string.IsNullOrWhiteSpace(title) || !IsValidGameTitle(title))
                    {
                        continue;
                    }

                    var formattedName = title.Contains('(') ? title : $"{title} (World)";
                    if (seenNames != null && !seenNames.Add(formattedName))
                    {
                        continue;
                    }

                    var releaseYear = platform.ReleaseYear;
                    var dateString = ((string)item["date"])?.Trim();
                    if (!string.IsNullOrWhiteSpace(dateString) &&
                        DateTime.TryParse(dateString, out var parsedDate) &&
                        parsedDate.Year >= 2010 &&
                        parsedDate.Year <= 2035)
                    {
                        releaseYear = parsedDate.Year;
                    }

                    var entry = CreateCatalogEntryFromNoIntroName(platform, formattedName, releaseYear, "Arduboy Community Repo");
                    if (entry == null)
                    {
                        continue;
                    }

                    var description = ((string)item["description"])?.Trim();
                    if (!string.IsNullOrWhiteSpace(description))
                    {
                        entry.Overview = description;
                    }

                    var banner = ((string)item["banner"])?.Trim();
                    if (!string.IsNullOrWhiteSpace(banner) &&
                        banner.StartsWith("https://", StringComparison.OrdinalIgnoreCase) &&
                        string.IsNullOrWhiteSpace(entry.PosterUrl))
                    {
                        entry.PosterUrl = banner;
                    }

                    results.Add(entry);
                }
            }
            catch (Exception ex)
            {
                _logger?.Debug(ex, "Failed to parse Arduboy repository JSON for {0}", platform.Name);
            }

            return results;
        }

        private static string BuildTitleRegionVersionKey(GameCatalogEntry entry)
        {
            var cleanTitle = Parser.Parser.CleanSeriesTitle(entry?.Title ?? string.Empty);
            var version = string.IsNullOrWhiteSpace(entry?.RevisionTag) ? "Retail (v1.0)" : entry.RevisionTag.Trim();
            return $"{cleanTitle}|{entry?.RegionNumber ?? 0}|{version}";
        }

        public static string GetMameSoftwareListUrl(string slug)
        {
            return slug?.ToLowerInvariant() switch
            {
                "satellaview" => "https://raw.githubusercontent.com/mamedev/mame/master/hash/snes_bspack.xml",
                "sufamiturbo" => "https://raw.githubusercontent.com/mamedev/mame/master/hash/snes_strom.xml",
                "n64dd" => "https://raw.githubusercontent.com/mamedev/mame/master/hash/n64dd.xml",
                "ereader" => "https://raw.githubusercontent.com/mamedev/mame/master/hash/gba_ereader.xml",
                "pico" => "https://raw.githubusercontent.com/mamedev/mame/master/hash/pico.xml",
                "supergrafx" => "https://raw.githubusercontent.com/mamedev/mame/master/hash/sgx.xml",
                "gamecom" => "https://raw.githubusercontent.com/mamedev/mame/master/hash/gamecom.xml",
                "supervision" => "https://raw.githubusercontent.com/mamedev/mame/master/hash/svision.xml",
                "megaduck" => "https://raw.githubusercontent.com/mamedev/mame/master/hash/megaduck.xml",
                "gamate" => "https://raw.githubusercontent.com/mamedev/mame/master/hash/gamate.xml",
                "neogeo" => "https://raw.githubusercontent.com/mamedev/mame/master/hash/neogeo.xml",
                "gx4000" => "https://raw.githubusercontent.com/mamedev/mame/master/hash/gx4000.xml",
                "adventurevision" => "https://raw.githubusercontent.com/mamedev/mame/master/hash/advision.xml",
                "arcadia2001" => "https://raw.githubusercontent.com/mamedev/mame/master/hash/arcadia.xml",
                "atari2600" => "https://raw.githubusercontent.com/mamedev/mame/master/hash/a2600.xml",
                "atari5200" => "https://raw.githubusercontent.com/mamedev/mame/master/hash/a5200.xml",
                "atari7800" => "https://raw.githubusercontent.com/mamedev/mame/master/hash/a7800.xml",
                "cdi" => "https://raw.githubusercontent.com/mamedev/mame/master/hash/cdi.xml",
                "channelf" => "https://raw.githubusercontent.com/mamedev/mame/master/hash/channelf.xml",
                "colecovision" => "https://raw.githubusercontent.com/mamedev/mame/master/hash/coleco.xml",
                "creativision" => "https://raw.githubusercontent.com/mamedev/mame/master/hash/crvision.xml",
                "gamemaster" => "https://raw.githubusercontent.com/mamedev/mame/master/hash/gmaster.xml",
                "gg" => "https://raw.githubusercontent.com/mamedev/mame/master/hash/gamegear.xml",
                "gp32" => "https://raw.githubusercontent.com/mamedev/mame/master/hash/gp32.xml",
                "intellivision" => "https://raw.githubusercontent.com/mamedev/mame/master/hash/intv.xml",
                "jaguar" => "https://raw.githubusercontent.com/mamedev/mame/master/hash/jaguar.xml",
                "loopy" => "https://raw.githubusercontent.com/mamedev/mame/master/hash/casloopy.xml",
                "lynx" => "https://raw.githubusercontent.com/mamedev/mame/master/hash/lynx.xml",
                "ngp" => "https://raw.githubusercontent.com/mamedev/mame/master/hash/ngp.xml",
                "ngpc" => "https://raw.githubusercontent.com/mamedev/mame/master/hash/ngpc.xml",
                "pocketchallengev2" => "https://raw.githubusercontent.com/mamedev/mame/master/hash/pockchalv2.xml",
                "pokemonmini" => "https://raw.githubusercontent.com/mamedev/mame/master/hash/pokemini.xml",
                "pv1000" => "https://raw.githubusercontent.com/mamedev/mame/master/hash/pv1000.xml",
                "scv" => "https://raw.githubusercontent.com/mamedev/mame/master/hash/scv.xml",
                "sg1000" => "https://raw.githubusercontent.com/mamedev/mame/master/hash/sg1000.xml",
                "sms" => "https://raw.githubusercontent.com/mamedev/mame/master/hash/sms.xml",
                "studio2" => "https://raw.githubusercontent.com/mamedev/mame/master/hash/studio2.xml",
                "superacan" => "https://raw.githubusercontent.com/mamedev/mame/master/hash/supracan.xml",
                "tg16" => "https://raw.githubusercontent.com/mamedev/mame/master/hash/pce.xml",
                "vb" or "virtualboy" => "https://raw.githubusercontent.com/mamedev/mame/master/hash/vboy.xml",
                "vc4000" => "https://raw.githubusercontent.com/mamedev/mame/master/hash/vc4000.xml",
                "vectrex" => "https://raw.githubusercontent.com/mamedev/mame/master/hash/vectrex.xml",
                "videopacplus" => "https://raw.githubusercontent.com/mamedev/mame/master/hash/videopac.xml",
                "vsmile" => "https://raw.githubusercontent.com/mamedev/mame/master/hash/vsmile_cart.xml",
                "wonderswan" => "https://raw.githubusercontent.com/mamedev/mame/master/hash/wscolor.xml",
                "ws" => "https://raw.githubusercontent.com/mamedev/mame/master/hash/wswan.xml",
                _ => null
            };
        }

        public List<GameCatalogEntry> ParseMameSoftwareListXmlContent(
            PlatformCatalogEntry platform,
            string xmlContent,
            HashSet<string> seenNames,
            bool forceRefresh = false,
            HashSet<string> seenHashes = null,
            HashSet<string> existingSeenNames = null,
            HashSet<string> existingSeenHashes = null)
        {
            var results = new List<GameCatalogEntry>();
            if (platform == null || string.IsNullOrWhiteSpace(xmlContent))
            {
                return results;
            }

            try
            {
                var settings = new XmlReaderSettings
                {
                    DtdProcessing = DtdProcessing.Ignore,
                    IgnoreComments = true,
                    IgnoreWhitespace = true
                };

                var datEntries = new List<DatEntry>();
                using var stringReader = new StringReader(xmlContent);
                using var xmlReader = XmlReader.Create(stringReader, settings);

                while (xmlReader.Read())
                {
                    if (xmlReader.NodeType != XmlNodeType.Element ||
                        !string.Equals(xmlReader.Name, "software", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    using var subtree = xmlReader.ReadSubtree();
                    var softwareDoc = XDocument.Load(subtree);
                    var root = softwareDoc.Root;
                    if (root == null)
                    {
                        continue;
                    }

                    var description = root.Element("description")?.Value?.Trim();
                    if (string.IsNullOrWhiteSpace(description) ||
                        !IsValidGameTitle(description))
                    {
                        continue;
                    }

                    var yearStr = root.Element("year")?.Value?.Trim();
                    var releaseYear = int.TryParse(yearStr, out var parsedYear) && parsedYear >= 1970 && parsedYear <= 2035
                        ? parsedYear
                        : platform.ReleaseYear;

                    string primaryRomName = null;
                    string primaryCrc = null;
                    string primarySha1 = null;
                    long primarySize = 0;

                    foreach (var romElem in root.Descendants("rom"))
                    {
                        var romName = romElem.Attribute("name")?.Value?.Trim();
                        var crc = romElem.Attribute("crc")?.Value?.Trim()?.ToLowerInvariant();
                        var sha1 = romElem.Attribute("sha1")?.Value?.Trim()?.ToLowerInvariant();
                        var sizeStr = romElem.Attribute("size")?.Value?.Trim();
                        var size = long.TryParse(sizeStr, out var parsedSize) ? parsedSize : 0;

                        if (string.IsNullOrWhiteSpace(crc) && string.IsNullOrWhiteSpace(sha1))
                        {
                            continue;
                        }

                        if (primaryCrc == null && primarySha1 == null)
                        {
                            primaryRomName = romName;
                            primaryCrc = crc;
                            primarySha1 = sha1;
                            primarySize = size;
                        }

                        datEntries.Add(new DatEntry
                        {
                            GameName = description,
                            RomName = romName ?? description,
                            Size = size,
                            Crc32 = crc,
                            Sha1 = sha1
                        });
                    }

                    if ((existingSeenHashes != null &&
                         ((!string.IsNullOrWhiteSpace(primarySha1) && existingSeenHashes.Contains("sha1:" + primarySha1)) ||
                          (!string.IsNullOrWhiteSpace(primaryCrc) && existingSeenHashes.Contains("crc:" + primaryCrc)))) ||
                        (seenHashes != null &&
                         ((!string.IsNullOrWhiteSpace(primarySha1) && !seenHashes.Add("sha1:" + primarySha1)) ||
                          (!string.IsNullOrWhiteSpace(primaryCrc) && !seenHashes.Add("crc:" + primaryCrc)))))
                    {
                        continue;
                    }

                    var normKey = description.ToUpperInvariant();
                    if ((existingSeenNames != null && existingSeenNames.Contains(normKey)) ||
                        (seenNames != null && !seenNames.Add(normKey)))
                    {
                        continue;
                    }

                    var entry = CreateCatalogEntryFromNoIntroName(platform, description, releaseYear, "MAME Software List");
                    if (entry == null)
                    {
                        continue;
                    }

                    entry.ExpectedCrc32 = primaryCrc;
                    entry.ExpectedSha1 = primarySha1;
                    if (!string.IsNullOrWhiteSpace(primaryRomName))
                    {
                        entry.NoIntroName = Path.GetFileNameWithoutExtension(primaryRomName);
                    }

                    results.Add(entry);
                }

                if (datEntries.Count > 0 && _datCacheService != null)
                {
                    var catalogName = $"{platform.Name} (MAME Software List)";
                    var existing = _datCacheService.GetAllDatFiles();
                    if (forceRefresh || existing == null || !existing.Any(d => string.Equals(d.Name, catalogName, StringComparison.OrdinalIgnoreCase)))
                    {
                        _datCacheService.Insert(
                            new DatFile
                            {
                                Name = catalogName,
                                Description = platform.Slug,
                                Category = "MAME Software List",
                                CreatedAt = DateTime.UtcNow
                            },
                            datEntries);
                    }
                }
            }
            catch (Exception ex)
            {
                _logger?.Debug(ex, "Unable to parse MAME Software List XML for {0}", platform.Name);
            }

            return results;
        }

        public static string GetNoPayStationTsvUrl(string slug)
        {
            return slug?.ToLowerInvariant() switch
            {
                "psvita" => "https://nopaystation.com/tsv/PSV_GAMES.tsv",
                "ps3" or "ps3psn" => "https://nopaystation.com/tsv/PS3_GAMES.tsv",
                "psp" or "psppsn" => "https://nopaystation.com/tsv/PSP_GAMES.tsv",
                "ps1" => "https://nopaystation.com/tsv/PSX_GAMES.tsv",
                _ => null
            };
        }

        public static List<(string Url, string FeedKind)> GetNoPayStationTsvFeeds(string slug)
        {
            return slug?.ToLowerInvariant() switch
            {
                "psvita" => new List<(string, string)>
                {
                    ("https://nopaystation.com/tsv/PSV_GAMES.tsv", "Game"),
                    ("https://nopaystation.com/tsv/PSV_DLCS.tsv", "DLC"),
                    ("https://nopaystation.com/tsv/PSV_UPDATES.tsv", "Update"),
                    ("https://nopaystation.com/tsv/PSV_THEMES.tsv", "Theme"),
                    ("https://nopaystation.com/tsv/PSV_DEMOS.tsv", "Demo")
                },
                "psppsn" => new List<(string, string)>
                {
                    ("https://nopaystation.com/tsv/PSP_GAMES.tsv", "Game"),
                    ("https://nopaystation.com/tsv/PSP_DLCS.tsv", "DLC"),
                    ("https://nopaystation.com/tsv/PSP_UPDATES.tsv", "Update"),
                    ("https://nopaystation.com/tsv/PSP_THEMES.tsv", "Theme"),
                    ("https://nopaystation.com/tsv/PSP_DEMOS.tsv", "Demo")
                },
                "psp" => new List<(string, string)>
                {
                    ("https://nopaystation.com/tsv/PSP_DLCS.tsv", "DLC"),
                    ("https://nopaystation.com/tsv/PSP_UPDATES.tsv", "Update"),
                    ("https://nopaystation.com/tsv/PSP_THEMES.tsv", "Theme"),
                    ("https://nopaystation.com/tsv/PSP_DEMOS.tsv", "Demo")
                },
                "ps3psn" => new List<(string, string)>
                {
                    ("https://nopaystation.com/tsv/PS3_GAMES.tsv", "Game"),
                    ("https://nopaystation.com/tsv/PS3_DLCS.tsv", "DLC"),
                    ("https://nopaystation.com/tsv/PS3_UPDATES.tsv", "Update"),
                    ("https://nopaystation.com/tsv/PS3_THEMES.tsv", "Theme"),
                    ("https://nopaystation.com/tsv/PS3_AVATARS.tsv", "Avatar"),
                    ("https://nopaystation.com/tsv/PS3_DEMOS.tsv", "Demo")
                },
                "ps3" => new List<(string, string)>
                {
                    ("https://nopaystation.com/tsv/PS3_DLCS.tsv", "DLC"),
                    ("https://nopaystation.com/tsv/PS3_UPDATES.tsv", "Update"),
                    ("https://nopaystation.com/tsv/PS3_THEMES.tsv", "Theme"),
                    ("https://nopaystation.com/tsv/PS3_AVATARS.tsv", "Avatar"),
                    ("https://nopaystation.com/tsv/PS3_DEMOS.tsv", "Demo")
                },
                "ps1" => new List<(string, string)>
                {
                    ("https://nopaystation.com/tsv/PSX_GAMES.tsv", "Game")
                },
                _ => new List<(string, string)>()
            };
        }

        public List<GameCatalogEntry> ParseNoPayStationTsvContent(
            PlatformCatalogEntry platform,
            string tsvContent,
            HashSet<string> seenNames,
            bool forceRefresh = false,
            HashSet<string> seenHashes = null,
            string feedKind = "Game",
            List<DatEntry> sharedDatEntries = null)
        {
            var results = new List<GameCatalogEntry>();
            if (platform == null || string.IsNullOrWhiteSpace(tsvContent))
            {
                return results;
            }

            try
            {
                var lines = tsvContent.Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries);
                if (lines.Length < 2)
                {
                    return results;
                }

                var headers = lines[0].Split('\t');
                var titleIdIdx = Array.FindIndex(headers, h => string.Equals(h?.Trim(), "Title ID", StringComparison.OrdinalIgnoreCase));
                var nameIdx = Array.FindIndex(headers, h => string.Equals(h?.Trim(), "Name", StringComparison.OrdinalIgnoreCase));
                var regionIdx = Array.FindIndex(headers, h => string.Equals(h?.Trim(), "Region", StringComparison.OrdinalIgnoreCase));
                var updateVerIdx = Array.FindIndex(headers, h => string.Equals(h?.Trim(), "Update Version", StringComparison.OrdinalIgnoreCase));
                var sha256Idx = Array.FindIndex(headers, h => string.Equals(h?.Trim(), "SHA256", StringComparison.OrdinalIgnoreCase));
                var sizeIdx = Array.FindIndex(headers, h => string.Equals(h?.Trim(), "File Size", StringComparison.OrdinalIgnoreCase));

                if (nameIdx < 0)
                {
                    return results;
                }

                var datEntries = sharedDatEntries ?? new List<DatEntry>();
                var normalizedKind = string.IsNullOrWhiteSpace(feedKind) ? "Game" : feedKind.Trim();

                for (var i = 1; i < lines.Length; i++)
                {
                    var cols = lines[i].Split('\t');
                    if (cols.Length <= nameIdx)
                    {
                        continue;
                    }

                    var sha256 = sha256Idx >= 0 && sha256Idx < cols.Length ? cols[sha256Idx]?.Trim()?.ToLowerInvariant() : null;
                    if (string.IsNullOrWhiteSpace(sha256) || sha256.Length != 64)
                    {
                        continue;
                    }

                    var rawName = cols[nameIdx]?.Trim();
                    if (string.IsNullOrWhiteSpace(rawName) ||
                        !IsValidGameTitle(rawName))
                    {
                        continue;
                    }

                    if (normalizedKind.Equals("Demo", StringComparison.OrdinalIgnoreCase))
                    {
                        rawName = Regex.Replace(rawName, @"\s*(?:\(\s*DEMO\s*\)|\bDEMO\b)\s*$", string.Empty, RegexOptions.IgnoreCase).Trim();
                        if (string.IsNullOrWhiteSpace(rawName) || !IsValidGameTitle(rawName))
                        {
                            continue;
                        }
                    }

                    var titleId = titleIdIdx >= 0 && titleIdIdx < cols.Length ? cols[titleIdIdx]?.Trim() : null;
                    var rawRegion = regionIdx >= 0 && regionIdx < cols.Length ? cols[regionIdx]?.Trim() : null;
                    var normalizedRegion = NormalizeDigitalStoreRegion(rawRegion);
                    var formattedName = string.IsNullOrWhiteSpace(normalizedRegion) || rawName.Contains($"({normalizedRegion})", StringComparison.OrdinalIgnoreCase)
                        ? rawName
                        : $"{rawName} ({normalizedRegion})";

                    var updateVer = updateVerIdx >= 0 && updateVerIdx < cols.Length ? cols[updateVerIdx]?.Trim() : null;
                    if (normalizedKind.Equals("Update", StringComparison.OrdinalIgnoreCase))
                    {
                        if (!string.IsNullOrWhiteSpace(updateVer) &&
                            !formattedName.Contains($"v{updateVer}", StringComparison.OrdinalIgnoreCase) &&
                            !formattedName.Contains(updateVer, StringComparison.OrdinalIgnoreCase))
                        {
                            formattedName = $"{formattedName} (v{updateVer.TrimStart('v', 'V')})";
                        }

                        if (!PatchUpdateTagRegex.IsMatch(formattedName))
                        {
                            formattedName = $"{formattedName} (Update)";
                        }
                    }
                    else if (normalizedKind.Equals("DLC", StringComparison.OrdinalIgnoreCase) &&
                             !UpdateTagRegex.IsMatch(formattedName))
                    {
                        formattedName = $"{formattedName} (DLC)";
                    }
                    else if (normalizedKind.Equals("Theme", StringComparison.OrdinalIgnoreCase) &&
                             !formattedName.Contains("(Theme)", StringComparison.OrdinalIgnoreCase))
                    {
                        formattedName = $"{formattedName} (Theme)";
                    }
                    else if (normalizedKind.Equals("Avatar", StringComparison.OrdinalIgnoreCase) &&
                             !formattedName.Contains("(Avatar)", StringComparison.OrdinalIgnoreCase))
                    {
                        formattedName = $"{formattedName} (Avatar)";
                    }
                    else if (normalizedKind.Equals("Demo", StringComparison.OrdinalIgnoreCase) &&
                             !formattedName.Contains("(Demo", StringComparison.OrdinalIgnoreCase))
                    {
                        formattedName = $"{formattedName} (Demo)";
                    }

                    var fileSize = sizeIdx >= 0 && sizeIdx < cols.Length && long.TryParse(cols[sizeIdx]?.Trim(), out var parsedSize)
                        ? parsedSize
                        : 0;

                    if (seenHashes != null && !seenHashes.Add("sha256:" + sha256))
                    {
                        continue;
                    }

                    datEntries.Add(new DatEntry
                    {
                        GameName = formattedName,
                        RomName = formattedName + ".pkg",
                        Size = fileSize,
                        Sha256 = sha256,
                        Region = normalizedRegion
                    });

                    var normKey = formattedName.ToUpperInvariant();
                    if (seenNames != null && !seenNames.Add(normKey))
                    {
                        continue;
                    }

                    var entry = CreateCatalogEntryFromNoIntroName(platform, formattedName, platform.ReleaseYear, "NoPayStation");
                    if (entry == null)
                    {
                        continue;
                    }

                    entry.ExpectedSha256 = sha256;
                    entry.TitleId = !string.IsNullOrWhiteSpace(titleId) ? titleId : null;
                    results.Add(entry);
                }

                if (sharedDatEntries == null && datEntries.Count > 0 && _datCacheService != null)
                {
                    var catalogName = $"{platform.Name} (NoPayStation)";
                    var existing = _datCacheService.GetAllDatFiles();
                    if (forceRefresh || existing == null || !existing.Any(d => string.Equals(d.Name, catalogName, StringComparison.OrdinalIgnoreCase)))
                    {
                        _datCacheService.Insert(
                            new DatFile
                            {
                                Name = catalogName,
                                Description = platform.Slug,
                                Category = "NoPayStation",
                                CreatedAt = DateTime.UtcNow
                            },
                            datEntries);
                    }
                }
            }
            catch (Exception ex)
            {
                _logger?.Debug(ex, "Unable to parse NoPayStation TSV for {0}", platform.Name);
            }

            return results;
        }

        private static string NormalizeDigitalStoreRegion(string rawRegion)
        {
            if (string.IsNullOrWhiteSpace(rawRegion))
            {
                return null;
            }

            return rawRegion.Trim().ToUpperInvariant() switch
            {
                "US" or "USA" => "USA",
                "EU" or "EUR" or "EUROPE" => "Europe",
                "JP" or "JPN" or "JAPAN" => "Japan",
                "ASIA" or "AS" => "Asia",
                "INT" or "WORLD" or "ALL" => "World",
                _ => rawRegion.Trim()
            };
        }

        public static string GetGameTdbUrl(string slug)
        {
            return slug?.ToLowerInvariant() switch
            {
                "switch" or "switcheshop" => "https://www.gametdb.com/switchtdb.zip",
                "wiiu" or "wiiueshop" or "wiiuvc" => "https://www.gametdb.com/wiiutdb.zip",
                "wii" or "gamecube" or "wiiware" or "wiivc" => "https://www.gametdb.com/wiitdb.zip",
                "nds" or "dsiware" => "https://www.gametdb.com/dstdb.zip",
                "3ds" or "3dseshop" or "3dsvc" => "https://www.gametdb.com/3dstdb.zip",
                "ps3" or "ps3psn" => "https://www.gametdb.com/ps3tdb.zip",
                _ => null
            };
        }

        public List<GameCatalogEntry> ParseGameTdbZipContent(
            PlatformCatalogEntry platform,
            byte[] zipBytes,
            HashSet<string> seenNames,
            bool forceRefresh = false,
            HashSet<string> seenHashes = null)
        {
            try
            {
                using var memStream = new MemoryStream(zipBytes);
                using var archive = new ZipArchive(memStream, ZipArchiveMode.Read);
                var xmlEntry = archive.Entries.FirstOrDefault(e => e.Name.EndsWith(".xml", StringComparison.OrdinalIgnoreCase));
                if (xmlEntry == null)
                {
                    return new List<GameCatalogEntry>();
                }

                using var entryStream = xmlEntry.Open();
                return ParseGameTdbXmlStream(platform, entryStream, seenNames, forceRefresh, seenHashes);
            }
            catch (Exception ex)
            {
                _logger?.Debug(ex, "Failed to unpack GameTDB archive for {0}", platform.Name);
                return new List<GameCatalogEntry>();
            }
        }

        public List<GameCatalogEntry> ParseGameTdbXmlStream(
            PlatformCatalogEntry platform,
            Stream stream,
            HashSet<string> seenNames,
            bool forceRefresh = false,
            HashSet<string> seenHashes = null)
        {
            if (stream == null)
            {
                return new List<GameCatalogEntry>();
            }

            using var xmlReader = XmlReader.Create(stream, new XmlReaderSettings
            {
                IgnoreWhitespace = true,
                DtdProcessing = DtdProcessing.Ignore
            });

            return ParseGameTdbXmlReader(platform, xmlReader, seenNames, forceRefresh, seenHashes);
        }

        public List<GameCatalogEntry> ParseGameTdbXmlContent(
            PlatformCatalogEntry platform,
            string xmlContent,
            HashSet<string> seenNames,
            bool forceRefresh = false,
            HashSet<string> seenHashes = null)
        {
            if (string.IsNullOrWhiteSpace(xmlContent))
            {
                return new List<GameCatalogEntry>();
            }

            using var textReader = new StringReader(xmlContent);
            using var xmlReader = XmlReader.Create(textReader, new XmlReaderSettings
            {
                IgnoreWhitespace = true,
                DtdProcessing = DtdProcessing.Ignore
            });

            return ParseGameTdbXmlReader(platform, xmlReader, seenNames, forceRefresh, seenHashes);
        }

        private List<GameCatalogEntry> ParseGameTdbXmlReader(
            PlatformCatalogEntry platform,
            XmlReader xmlReader,
            HashSet<string> seenNames,
            bool forceRefresh = false,
            HashSet<string> seenHashes = null)
        {
            var results = new List<GameCatalogEntry>();
            var datEntries = new List<DatEntry>();
            var seenCacheHashes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            try
            {
                while (!xmlReader.EOF)
                {
                    if (xmlReader.NodeType == XmlNodeType.Element && xmlReader.LocalName == "game")
                    {
                        if (XNode.ReadFrom(xmlReader) is not XElement gameEl)
                        {
                            xmlReader.Read();
                            continue;
                        }

                        try
                        {
                            var rawName = gameEl.Attribute("name")?.Value?.Trim();
                            var localeEn = gameEl.Elements("locale").FirstOrDefault(l => string.Equals((string)l.Attribute("lang"), "EN", StringComparison.OrdinalIgnoreCase)) ??
                                           gameEl.Elements("locale").FirstOrDefault();
                            var localeTitle = localeEn?.Element("title")?.Value?.Trim();
                            var synopsis = localeEn?.Element("synopsis")?.Value?.Trim();

                            var id = gameEl.Element("id")?.Value?.Trim();
                            var gameType = gameEl.Element("type")?.Value?.Trim();
                            var region = gameEl.Element("region")?.Value?.Trim();
                            var languages = gameEl.Element("languages")?.Value?.Trim();

                            if (!string.IsNullOrWhiteSpace(gameType) &&
                                gameType.Equals("System", StringComparison.OrdinalIgnoreCase))
                            {
                                continue;
                            }

                            if (!string.IsNullOrWhiteSpace(id) &&
                                (id.StartsWith("00050010", StringComparison.OrdinalIgnoreCase) ||
                                 id.StartsWith("0005001B", StringComparison.OrdinalIgnoreCase)))
                            {
                                continue;
                            }

                            var romElements = gameEl.Elements("rom").ToList();
                            var firstRomName = (string)romElements.FirstOrDefault()?.Attribute("name");
                            var firstRomExt = !string.IsNullOrWhiteSpace(firstRomName)
                                ? Path.GetExtension(firstRomName).ToLowerInvariant()
                                : string.Empty;

                            var targetSlug = platform?.Slug?.ToLowerInvariant();
                            var isChannel = string.Equals(gameType, "Channel", StringComparison.OrdinalIgnoreCase);
                            var isUpdate = string.Equals(gameType, "Update", StringComparison.OrdinalIgnoreCase) ||
                                           (!string.IsNullOrWhiteSpace(id) && id.StartsWith("0005000E", StringComparison.OrdinalIgnoreCase));
                            var isDlc = string.Equals(gameType, "DLC", StringComparison.OrdinalIgnoreCase) ||
                                        (!string.IsNullOrWhiteSpace(id) && id.StartsWith("0005000C", StringComparison.OrdinalIgnoreCase));
                            var isHomebrew = string.Equals(gameType, "Homebrew", StringComparison.OrdinalIgnoreCase);
                            var isCustom = string.Equals(gameType, "CUSTOM", StringComparison.OrdinalIgnoreCase);
                            var isDigitalType = string.Equals(gameType, "eShop", StringComparison.OrdinalIgnoreCase) ||
                                                string.Equals(gameType, "3DSWare", StringComparison.OrdinalIgnoreCase) ||
                                                string.Equals(gameType, "New3DSWare", StringComparison.OrdinalIgnoreCase) ||
                                                string.Equals(gameType, "SEN", StringComparison.OrdinalIgnoreCase);
                            var isEshopPlatform = targetSlug is "wiiueshop" or "switcheshop" or "3dseshop" or "ps3psn";
                            var isVcPlatform = targetSlug is "wiivc" or "wiiuvc" or "3dsvc";
                            var isVcType = !string.IsNullOrWhiteSpace(gameType) &&
                                           gameType.StartsWith("VC-", StringComparison.OrdinalIgnoreCase);

                            if (isChannel)
                            {
                                if (targetSlug is not ("wiiware" or "wiiueshop" or "3dseshop" or "dsiware" or "switcheshop" or "ps3psn"))
                                {
                                    continue;
                                }
                            }
                            else if (isHomebrew || isCustom)
                            {
                                if (isVcPlatform)
                                {
                                    continue;
                                }

                                var expectedSpecialSlug = targetSlug switch
                                {
                                    "gamecube" or "wii" or "wiiware" =>
                                        firstRomExt == ".wad" || (!string.IsNullOrWhiteSpace(id) && id.Length == 4)
                                            ? "wiiware"
                                            : (!string.IsNullOrWhiteSpace(id) && id.Length == 6 && id[0] is 'G' or 'g' or 'D' or 'd' or 'P' or 'p' or 'U' or 'u' && firstRomExt != ".wad"
                                                ? "gamecube"
                                                : "wii"),
                                    "3ds" or "3dseshop" => firstRomExt == ".cia" ? "3dseshop" : "3ds",
                                    "nds" or "dsiware" => firstRomExt == ".dsi" || (!string.IsNullOrWhiteSpace(id) && id.Length == 4 && id[0] is 'K' or 'k') ? "dsiware" : "nds",
                                    "wiiu" or "wiiueshop" => firstRomExt is ".wud" or ".wux" or ".iso" ? "wiiu" : "wiiueshop",
                                    "switch" or "switcheshop" => firstRomExt is ".nsp" or ".nsz" ? "switcheshop" : "switch",
                                    "ps3" or "ps3psn" => firstRomExt == ".pkg" ? "ps3psn" : "ps3",
                                    _ => targetSlug
                                };

                                if (!string.Equals(targetSlug, expectedSpecialSlug, StringComparison.OrdinalIgnoreCase))
                                {
                                    continue;
                                }
                            }
                            else if (isUpdate || isDlc)
                            {
                                if (targetSlug is "gamecube" or "wiivc" or "wiiuvc" or "3dsvc" or "dsiware" or "nds")
                                {
                                    continue;
                                }

                                var isExplicitRetailType = gameType != null &&
                                                           (gameType.Equals("WiiU", StringComparison.OrdinalIgnoreCase) ||
                                                            gameType.Equals("Wii", StringComparison.OrdinalIgnoreCase) ||
                                                            gameType.Equals("3DS", StringComparison.OrdinalIgnoreCase) ||
                                                            gameType.Equals("New3DS", StringComparison.OrdinalIgnoreCase) ||
                                                            gameType.Equals("Switch", StringComparison.OrdinalIgnoreCase) ||
                                                            gameType.Equals("PS3", StringComparison.OrdinalIgnoreCase));
                                var isExplicitDigitalType = isDigitalType ||
                                                            (gameType != null && gameType.Equals("WiiWare", StringComparison.OrdinalIgnoreCase));

                                if (isExplicitRetailType && targetSlug is "wiiueshop" or "wiiware" or "3dseshop" or "switcheshop" or "ps3psn")
                                {
                                    continue;
                                }

                                if (isExplicitDigitalType && targetSlug is "wiiu" or "wii" or "3ds" or "switch" or "ps3")
                                {
                                    continue;
                                }
                            }
                            else
                            {
                                if (isEshopPlatform && !isDigitalType)
                                {
                                    continue;
                                }

                                if (!isEshopPlatform && isDigitalType)
                                {
                                    continue;
                                }

                                if (targetSlug == "gamecube" &&
                                    !string.Equals(gameType, "GameCube", StringComparison.OrdinalIgnoreCase))
                                {
                                    continue;
                                }

                                if (isVcPlatform && !isVcType)
                                {
                                    continue;
                                }

                                if (!isVcPlatform && isVcType)
                                {
                                    continue;
                                }

                                if (targetSlug == "wii" &&
                                    !string.IsNullOrWhiteSpace(gameType) &&
                                    (string.Equals(gameType, "GameCube", StringComparison.OrdinalIgnoreCase) ||
                                     string.Equals(gameType, "WiiWare", StringComparison.OrdinalIgnoreCase)))
                                {
                                    continue;
                                }

                                if (targetSlug == "wiiware" &&
                                    (string.IsNullOrWhiteSpace(gameType) ||
                                     !string.Equals(gameType, "WiiWare", StringComparison.OrdinalIgnoreCase)))
                                {
                                    continue;
                                }

                                if (targetSlug == "dsiware" &&
                                    !string.Equals(gameType, "DSiWare", StringComparison.OrdinalIgnoreCase))
                                {
                                    continue;
                                }

                                if (targetSlug == "nds" &&
                                    string.Equals(gameType, "DSiWare", StringComparison.OrdinalIgnoreCase))
                                {
                                    continue;
                                }
                            }

                            var title = !string.IsNullOrWhiteSpace(localeTitle) && IsValidGameTitle(localeTitle)
                                ? localeTitle
                                : (!string.IsNullOrWhiteSpace(rawName) && IsValidGameTitle(rawName) ? rawName : null);

                            if (string.IsNullOrWhiteSpace(title))
                            {
                                var altLocale = gameEl.Elements("locale")
                                    .Select(l => l.Element("title")?.Value?.Trim())
                                    .FirstOrDefault(t => !string.IsNullOrWhiteSpace(t) && IsValidGameTitle(t));
                                if (!string.IsNullOrWhiteSpace(altLocale))
                                {
                                    title = altLocale;
                                }
                                else
                                {
                                    var cleanedRom = CleanSceneReleaseTitle(firstRomName);
                                    if (!string.IsNullOrWhiteSpace(cleanedRom) && IsValidGameTitle(cleanedRom))
                                    {
                                        title = cleanedRom;
                                    }
                                }
                            }

                            if (string.IsNullOrWhiteSpace(title) || !IsValidGameTitle(title))
                            {
                                continue;
                            }

                            var nameForTag = rawName;
                            if (isUpdate)
                            {
                                title = Regex.Replace(title, @"\s+Update\s*$", string.Empty, RegexOptions.IgnoreCase).Trim();
                                if (!string.IsNullOrWhiteSpace(nameForTag))
                                {
                                    nameForTag = Regex.Replace(nameForTag, @"\s+Update(?=\s*\(|$)", string.Empty, RegexOptions.IgnoreCase).Trim();
                                }
                            }

                            var explicitXmlRegion = string.IsNullOrWhiteSpace(region) ? null : region;
                            var regionLabel = ResolveCatalogRegionLabel(region, languages, id, nameForTag);
                            var formattedName = EnsureGeographicRegionTag(nameForTag, title, string.IsNullOrWhiteSpace(explicitXmlRegion) ? null : regionLabel);

                            if (isUpdate && !PatchUpdateTagRegex.IsMatch(formattedName))
                            {
                                formattedName = $"{formattedName} (Update)";
                            }
                            else if (isDlc && !UpdateTagRegex.IsMatch(formattedName))
                            {
                                formattedName = $"{formattedName} (DLC)";
                            }
                            else if (isChannel && !formattedName.Contains("(Channel)", StringComparison.OrdinalIgnoreCase))
                            {
                                formattedName = $"{formattedName} (Channel)";
                            }

                            var releaseYear = platform.ReleaseYear;
                            var dateEl = gameEl.Element("date");
                            if (dateEl != null && int.TryParse((string)dateEl.Attribute("year"), out var parsedYear) && parsedYear >= 1970 && parsedYear <= 2035)
                            {
                                releaseYear = parsedYear;
                            }

                            string primaryCrc = null;
                            string primarySha1 = null;
                            string primaryMd5 = null;

                            if (romElements.Count > 0)
                            {
                                foreach (var romEl in romElements)
                                {
                                    var romName = (string)romEl.Attribute("name");
                                    var rawCrc = (string)romEl.Attribute("crc");
                                    var rawMd5 = (string)romEl.Attribute("md5");
                                    var rawSha1 = (string)romEl.Attribute("sha1");
                                    var crc = DatEntryHashHelper.NormalizeHash(rawCrc, isCrc32: true);
                                    var md5 = DatEntryHashHelper.NormalizeHash(rawMd5);
                                    var sha1 = DatEntryHashHelper.NormalizeHash(rawSha1);
                                    var sizeStr = (string)romEl.Attribute("size");
                                    long.TryParse(sizeStr, out var size);

                                    if (string.IsNullOrWhiteSpace(romName))
                                    {
                                        var defaultExt = platform.Extensions?.FirstOrDefault() ?? ".bin";
                                        romName = $"{formattedName}{defaultExt}";
                                    }

                                    if (primaryCrc == null && primarySha1 == null && primaryMd5 == null &&
                                        (!string.IsNullOrWhiteSpace(rawCrc) || !string.IsNullOrWhiteSpace(rawSha1) || !string.IsNullOrWhiteSpace(rawMd5)))
                                    {
                                        primaryCrc = rawCrc;
                                        primarySha1 = rawSha1;
                                        primaryMd5 = rawMd5;
                                    }

                                    if ((crc != null || sha1 != null || md5 != null) &&
                                        !HasSeenHash(seenCacheHashes, null, sha1, md5, crc))
                                    {
                                        RegisterHashes(seenCacheHashes, null, sha1, md5, crc);
                                        datEntries.Add(new DatEntry
                                        {
                                            GameName = formattedName,
                                            RomName = romName,
                                            Crc32 = crc,
                                            Md5 = md5,
                                            Sha1 = sha1,
                                            Size = size > 0 ? size : 0,
                                            Region = regionLabel
                                        });
                                    }
                                }
                            }

                            if ((string.IsNullOrWhiteSpace(primarySha1) && string.IsNullOrWhiteSpace(primaryMd5) && !IsValidCrc32(primaryCrc)) ||
                                HasSeenHash(seenHashes, null, primarySha1, primaryMd5, primaryCrc) ||
                                !seenNames.Add(formattedName))
                            {
                                continue;
                            }

                            RegisterHashes(seenHashes, null, primarySha1, primaryMd5, primaryCrc);

                            var gameTdbSource = isChannel
                                ? $"GameTDB {platform.Name} Channel"
                                : isHomebrew
                                    ? $"GameTDB {platform.Name} Homebrew"
                                    : isCustom
                                        ? $"GameTDB {platform.Name} ROM Hacks"
                                        : $"GameTDB {platform.Name}";

                            var entry = CreateCatalogEntryFromNoIntroName(
                                platform,
                                formattedName,
                                releaseYear,
                                gameTdbSource,
                                explicitDatRegion: explicitXmlRegion);
                            if (entry != null)
                            {
                                if (!string.IsNullOrWhiteSpace(synopsis))
                                {
                                    entry.Overview = synopsis;
                                }

                                entry.TitleId = id;
                                entry.ExpectedCrc32 = primaryCrc;
                                entry.ExpectedSha1 = primarySha1;
                                entry.ExpectedMd5 = primaryMd5;
                                results.Add(entry);
                            }
                        }
                        catch (Exception ex)
                        {
                            _logger?.Trace(ex, "Skipping malformed GameTDB entry for {0}", platform?.Name);
                        }
                    }
                    else
                    {
                        xmlReader.Read();
                    }
                }

                if (datEntries.Count > 0 && _datCacheService != null)
                {
                    var catalogName = $"{platform.Name} (GameTDB)";
                    var existing = _datCacheService.GetAllDatFiles();
                    var existingFile = existing?.FirstOrDefault(d => string.Equals(d.Name, catalogName, StringComparison.OrdinalIgnoreCase));
                    if (forceRefresh || existingFile == null || !string.Equals(existingFile.Version, "v3", StringComparison.OrdinalIgnoreCase))
                    {
                        _datCacheService.Insert(
                            new DatFile
                            {
                                Name = catalogName,
                                Description = platform.Slug,
                                Version = "v3",
                                Category = "GameTDB",
                                CreatedAt = DateTime.UtcNow
                            },
                            datEntries);
                    }
                }
            }
            catch (Exception ex)
            {
                _logger?.Warn(ex, "Unable to parse GameTDB XML catalog for {0}", platform.Name);
            }

            return results;
        }
    }
}
