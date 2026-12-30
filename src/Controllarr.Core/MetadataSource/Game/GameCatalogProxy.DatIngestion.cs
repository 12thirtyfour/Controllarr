using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Controllarr.Common.Http;
using Controllarr.Core.Dat;
using Controllarr.Core.Games;
using Controllarr.Core.Parser;

namespace Controllarr.Core.MetadataSource.Game
{
    public partial class GameCatalogProxy
    {
        private static readonly Regex AnyTrackNumberRegex = new Regex(
            @"(?:[\(\[]\s*Track\s*(?<num>\d+)\s*[\)\]]|(?:^|[\s_\-])Track[-_\s]*(?<num>\d+)(?=\b|$))",
            RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

        private static readonly Regex StripTrackTagRegex = new Regex(
            @"\s*[\(\[]\s*Track\s*\d+\s*[\)\]]|\s*Track[-_\s]*\d+(?=\b|$)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

        private static readonly HashSet<string> RedumpExcludedCategories = new(StringComparer.OrdinalIgnoreCase)
        {
            "Audio"
        };

        internal static string GetRedumpOfficialDatUrl(string platformSlug)
        {
            if (string.IsNullOrWhiteSpace(platformSlug))
            {
                return null;
            }

            const string baseUrl = "http://redump.org/datfile/";

            return platformSlug.Trim().ToLowerInvariant() switch
            {
                "ps1" => baseUrl + "psx/",
                "ps2" => baseUrl + "ps2/",
                "ps3" => baseUrl + "ps3/",
                "psp" => baseUrl + "psp/",
                "saturn" => baseUrl + "ss/",
                "dreamcast" => baseUrl + "dc/",
                "segacd" => baseUrl + "mcd/",
                "tgcd" => baseUrl + "pce/",
                "pcfx" => baseUrl + "pc-fx/",
                "3do" => baseUrl + "3do/",
                "neogeocd" => baseUrl + "ngcd/",
                "cd32" => baseUrl + "cd32/",
                "cdi" => baseUrl + "cdi/",
                "jaguarcd" => baseUrl + "ajcd/",
                "gamecube" => baseUrl + "gc/",
                "wii" => baseUrl + "wii/",
                "xbox" => baseUrl + "xbox/",
                "xbox360" => baseUrl + "xbox360/",
                _ => null
            };
        }

        internal List<GameCatalogEntry> ParseRedumpXmlContent(
            PlatformCatalogEntry platform,
            string xmlContent,
            string sourceLabel,
            Dictionary<string, ReleaseDateInfo> releaseYearLookup,
            HashSet<string> seenNames,
            bool forceRefresh = false,
            HashSet<string> seenHashes = null)
        {
            var results = new List<GameCatalogEntry>();
            if (platform == null || string.IsNullOrWhiteSpace(xmlContent))
            {
                return results;
            }

            var datEntries = new List<DatEntry>();
            var seenCacheHashes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string headerVersion = null;
            var slug = (platform.Slug ?? string.Empty).Trim().ToLowerInvariant();
            var effectiveSourceLabel = string.IsNullOrWhiteSpace(sourceLabel) ? "Redump" : sourceLabel;

            var settings = new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Ignore,
                IgnoreWhitespace = true,
                IgnoreComments = true
            };

            using (var stringReader = new StringReader(xmlContent))
            using (var reader = XmlReader.Create(stringReader, settings))
            {
                if (!reader.ReadToFollowing("datafile"))
                {
                    return results;
                }

                reader.Read();
                while (!reader.EOF)
                {
                    if (reader.NodeType == XmlNodeType.Element && reader.Name == "header")
                    {
                        var headerEl = (XElement)XNode.ReadFrom(reader);
                        headerVersion = ((string)headerEl.Element("version"))?.Trim();
                        continue;
                    }

                    if (reader.NodeType != XmlNodeType.Element || (reader.Name != "game" && reader.Name != "machine"))
                    {
                        reader.Read();
                        continue;
                    }

                    var gameEl = (XElement)XNode.ReadFrom(reader);
                    var blockName = ((string)gameEl.Attribute("name"))?.Trim();
                    var category = ((string)gameEl.Element("category"))?.Trim();
                    var isBiosAttr = ((string)gameEl.Attribute("isbios"))?.Trim();

                    if (!string.IsNullOrWhiteSpace(category) && RedumpExcludedCategories.Contains(category))
                    {
                        continue;
                    }

                    var isBios = (!string.IsNullOrWhiteSpace(isBiosAttr) &&
                                  (isBiosAttr.Equals("yes", StringComparison.OrdinalIgnoreCase) ||
                                   isBiosAttr.Equals("true", StringComparison.OrdinalIgnoreCase) ||
                                   isBiosAttr.Equals("1", StringComparison.OrdinalIgnoreCase))) ||
                                 (!string.IsNullOrWhiteSpace(category) &&
                                  (category.Equals("BIOS", StringComparison.OrdinalIgnoreCase) ||
                                   category.Equals("Firmware", StringComparison.OrdinalIgnoreCase) ||
                                   category.Equals("Boot ROM", StringComparison.OrdinalIgnoreCase))) ||
                                 (!string.IsNullOrWhiteSpace(blockName) &&
                                  blockName.StartsWith("[BIOS]", StringComparison.OrdinalIgnoreCase));

                    if (isBios)
                    {
                        continue;
                    }

                    var romItems = new List<DatEntry>();
                    foreach (var rom in gameEl.Elements("rom"))
                    {
                        var romName = ((string)rom.Attribute("name"))?.Trim();
                        if (!string.IsNullOrWhiteSpace(romName) && romName.EndsWith(".unh", StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }

                        var romEntry = new DatEntry
                        {
                            RomName = romName,
                            Size = long.TryParse((string)rom.Attribute("size"), out var parsedSize) && parsedSize > 0 ? parsedSize : 0,
                            Crc32 = (string)rom.Attribute("crc"),
                            Md5 = (string)rom.Attribute("md5"),
                            Sha1 = (string)rom.Attribute("sha1"),
                            Sha256 = (string)rom.Attribute("sha256"),
                            Status = (string)rom.Attribute("status")
                        };
                        DatEntryHashHelper.NormalizeEntryHashes(romEntry);
                        if (DatEntryHashHelper.HasAnyHash(romEntry))
                        {
                            romItems.Add(romEntry);
                        }
                    }

                    if (romItems.Count == 0)
                    {
                        continue;
                    }

                    var preferredTrack = SelectPreferredUniqueRedumpTrack(slug, romItems, seenHashes);
                    if (!TryNormalizeDatEntryTitle(
                        platform,
                        blockName,
                        preferredTrack?.RomName,
                        smdbPath: null,
                        explicitRegion: null,
                        sourceLabel: effectiveSourceLabel,
                        isHackOrHomebrewFeed: false,
                        allowProseOverride: false,
                        rejectSecondaryTracks: false,
                        appendEncryptedTag: false,
                        out var rawName))
                    {
                        continue;
                    }

                    var isVideoCategory = string.Equals(category, "Video", StringComparison.OrdinalIgnoreCase);

                    foreach (var romItem in romItems)
                    {
                        if (!HasSeenHash(seenCacheHashes, romItem.Sha256, romItem.Sha1, romItem.Md5, romItem.Crc32))
                        {
                            RegisterHashes(seenCacheHashes, romItem.Sha256, romItem.Sha1, romItem.Md5, romItem.Crc32);
                            romItem.GameName = rawName;
                            romItem.Region = isVideoCategory ? "Miscellaneous" : ResolveCatalogRegionLabel(null, null, null, rawName);
                            datEntries.Add(romItem);
                        }
                    }

                    if (preferredTrack == null ||
                        HasSeenHash(seenHashes, preferredTrack.Sha256, preferredTrack.Sha1, preferredTrack.Md5, preferredTrack.Crc32) ||
                        !seenNames.Add(rawName))
                    {
                        continue;
                    }

                    RegisterHashes(seenHashes, preferredTrack.Sha256, preferredTrack.Sha1, preferredTrack.Md5, preferredTrack.Crc32);

                    var year = platform.ReleaseYear;
                    string releaseDate = null;
                    var mappedDateInfo = ResolveReleaseDateInfo(releaseYearLookup, preferredTrack.Crc32, rawName, blockName);
                    if (mappedDateInfo != null)
                    {
                        year = mappedDateInfo.Year;
                        releaseDate = mappedDateInfo.ReleaseDate;
                    }

                    var entrySourceLabel = isVideoCategory ? $"{effectiveSourceLabel} | Miscellaneous" : effectiveSourceLabel;
                    var entryExplicitRegion = isVideoCategory ? "Miscellaneous" : null;
                    var entry = CreateCatalogEntryFromNoIntroName(platform, rawName, year, entrySourceLabel, customReleaseDate: releaseDate, explicitDatRegion: entryExplicitRegion);
                    if (entry != null)
                    {
                        entry.ExpectedCrc32 = preferredTrack.Crc32;
                        entry.ExpectedMd5 = preferredTrack.Md5;
                        entry.ExpectedSha1 = preferredTrack.Sha1;
                        entry.ExpectedSha256 = preferredTrack.Sha256;
                        results.Add(entry);
                    }
                }
            }

            if (datEntries.Count > 0 && _datCacheService != null)
            {
                try
                {
                    var catalogName = !string.IsNullOrWhiteSpace(platform.LibretroSystemName)
                        ? $"{platform.LibretroSystemName} ({effectiveSourceLabel})"
                        : $"{platform.Name} ({effectiveSourceLabel})";
                    var existing = _datCacheService.GetAllDatFiles();
                    var existingFile = existing?.FirstOrDefault(d => string.Equals(d.Name, catalogName, StringComparison.OrdinalIgnoreCase));
                    if (forceRefresh || existingFile == null || !string.Equals(existingFile.Author, "redump.org", StringComparison.OrdinalIgnoreCase))
                    {
                        _datCacheService.Insert(
                            new DatFile
                            {
                                Name = catalogName,
                                Description = platform.Slug,
                                Version = headerVersion ?? string.Empty,
                                Author = "redump.org",
                                Category = effectiveSourceLabel,
                                CreatedAt = DateTime.UtcNow
                            },
                            datEntries);
                    }
                }
                catch (Exception ex)
                {
                    _logger?.Trace(ex, "Unable to cache official redump.org DAT entries for {0}", platform.Name);
                }
            }

            return results;
        }

        private static bool IsOpticalSheetFile(string romName)
        {
            if (string.IsNullOrWhiteSpace(romName))
            {
                return false;
            }

            var ext = Path.GetExtension(romName);
            return ext.Equals(".cue", StringComparison.OrdinalIgnoreCase) ||
                   ext.Equals(".gdi", StringComparison.OrdinalIgnoreCase) ||
                   ext.Equals(".ccd", StringComparison.OrdinalIgnoreCase) ||
                   ext.Equals(".sbi", StringComparison.OrdinalIgnoreCase);
        }

        private static int ParseOpticalTrackNumber(string romName)
        {
            if (string.IsNullOrWhiteSpace(romName))
            {
                return 0;
            }

            var m = AnyTrackNumberRegex.Match(romName);
            return m.Success && int.TryParse(m.Groups["num"].Value, out var n) ? n : 0;
        }

        private static DatEntry SelectPreferredUniqueRedumpTrack(string platformSlug, List<DatEntry> romItems, HashSet<string> seenHashes)
        {
            var preferred = SelectPreferredRedumpTrack(platformSlug, romItems);
            if (preferred == null ||
                seenHashes == null ||
                !HasSeenHash(seenHashes, preferred.Sha256, preferred.Sha1, preferred.Md5, preferred.Crc32))
            {
                return preferred;
            }

            var unseenNonSheet = romItems
                .Where(r => !IsOpticalSheetFile(r.RomName) &&
                            !HasSeenHash(seenHashes, r.Sha256, r.Sha1, r.Md5, r.Crc32))
                .ToList();

            if (unseenNonSheet.Count == 0)
            {
                return preferred;
            }

            return unseenNonSheet.FirstOrDefault(r => ParseOpticalTrackNumber(r.RomName) == 2)
                ?? unseenNonSheet.OrderBy(r => ParseOpticalTrackNumber(r.RomName) == 0 ? int.MaxValue : ParseOpticalTrackNumber(r.RomName)).First();
        }

        private static DatEntry SelectPreferredRedumpTrack(string platformSlug, List<DatEntry> romItems)
        {
            var nonSheet = romItems.Where(r => !IsOpticalSheetFile(r.RomName)).ToList();
            if (nonSheet.Count == 0)
            {
                return romItems[0];
            }

            if (platformSlug is "tgcd" or "pcfx")
            {
                return nonSheet.FirstOrDefault(r => ParseOpticalTrackNumber(r.RomName) == 2)
                    ?? nonSheet.FirstOrDefault(r => ParseOpticalTrackNumber(r.RomName) != 1)
                    ?? nonSheet[0];
            }

            if (platformSlug == "dreamcast")
            {
                return nonSheet.FirstOrDefault(r => ParseOpticalTrackNumber(r.RomName) == 3)
                    ?? nonSheet[0];
            }

            return nonSheet.FirstOrDefault(r => ParseOpticalTrackNumber(r.RomName) == 0)
                ?? nonSheet.FirstOrDefault(r => ParseOpticalTrackNumber(r.RomName) == 1)
                ?? nonSheet[0];
        }

        internal class ReleaseDateInfo
        {
            public int Year { get; set; }
            public string ReleaseDate { get; set; }
        }

        private static ReleaseDateInfo ResolveReleaseDateInfo(
            Dictionary<string, ReleaseDateInfo> releaseYearLookup,
            string crc32,
            params string[] candidateNames)
        {
            if (releaseYearLookup == null || releaseYearLookup.Count == 0)
            {
                return null;
            }

            if (!string.IsNullOrWhiteSpace(crc32) &&
                releaseYearLookup.TryGetValue($"crc:{crc32.ToUpperInvariant()}", out var crcDateInfo))
            {
                return crcDateInfo;
            }

            if (candidateNames != null)
            {
                foreach (var candidate in candidateNames)
                {
                    if (string.IsNullOrWhiteSpace(candidate))
                    {
                        continue;
                    }

                    if (releaseYearLookup.TryGetValue(candidate, out var directMatch))
                    {
                        return directMatch;
                    }

                    var cleaned = RomParser.CleanIndexPrefix(candidate);
                    if (!string.IsNullOrWhiteSpace(cleaned) && releaseYearLookup.TryGetValue(cleaned, out var cleanedMatch))
                    {
                        return cleanedMatch;
                    }

                    var normalizedTitle = RomParser.ParseRomName(cleaned)?.GameTitle;
                    if (!string.IsNullOrWhiteSpace(normalizedTitle) && releaseYearLookup.TryGetValue(normalizedTitle, out var titleMatch))
                    {
                        return titleMatch;
                    }
                }
            }

            return null;
        }

        private Dictionary<string, ReleaseDateInfo> FetchReleaseYearLookup(string escapedSystem, bool forceRefresh = false)
        {
            if (string.IsNullOrWhiteSpace(escapedSystem))
            {
                return new Dictionary<string, ReleaseDateInfo>(StringComparer.OrdinalIgnoreCase);
            }

            if (!forceRefresh && ReleaseYearLookupCache.TryGetValue(escapedSystem, out var cachedLookup))
            {
                return cachedLookup;
            }

            var lookup = new Dictionary<string, ReleaseDateInfo>(StringComparer.OrdinalIgnoreCase);
            try
            {
                var url = $"https://raw.githubusercontent.com/libretro/libretro-database/master/metadat/releaseyear/{escapedSystem}.dat";
                var request = new HttpRequest(url)
                {
                    SuppressHttpError = true,
                    RequestTimeout = TimeSpan.FromSeconds(10)
                };

                var response = _httpClient.Execute(request);
                if (response != null && !response.HasHttpError && !string.IsNullOrWhiteSpace(response.Content))
                {
                    foreach (Match match in DatReleaseYearBlockRegex.Matches(response.Content))
                    {
                        var body = match.Groups["body"].Value;
                        var yearMatch = DatReleaseYearRegex.Match(body);
                        if (!yearMatch.Success ||
                            !int.TryParse(yearMatch.Groups["year"].Value, out var year) ||
                            year < 1970 ||
                            year > 2035)
                        {
                            continue;
                        }

                        var releaseDate = $"{year:D4}";
                        var monthMatch = DatReleaseMonthRegex.Match(body);
                        if (monthMatch.Success &&
                            int.TryParse(monthMatch.Groups["month"].Value, out var month) &&
                            month >= 1 && month <= 12)
                        {
                            var dayMatch = DatReleaseDayRegex.Match(body);
                            if (dayMatch.Success &&
                                int.TryParse(dayMatch.Groups["day"].Value, out var day) &&
                                day >= 1 && day <= 31)
                            {
                                releaseDate = $"{year:D4}-{month:D2}-{day:D2}";
                            }
                            else
                            {
                                releaseDate = $"{year:D4}-{month:D2}";
                            }
                        }

                        var dateInfo = new ReleaseDateInfo { Year = year, ReleaseDate = releaseDate };

                        var nameMatch = DatNameOrCommentRegex.Match(body);
                        if (nameMatch.Success)
                        {
                            var name = nameMatch.Groups["name"].Value.Trim();
                            if (!string.IsNullOrWhiteSpace(name))
                            {
                                lookup[name] = dateInfo;
                                var cleanName = RomParser.CleanIndexPrefix(name);
                                lookup[cleanName] = dateInfo;
                                var normalized = RomParser.ParseRomName(cleanName)?.GameTitle;
                                if (!string.IsNullOrWhiteSpace(normalized))
                                {
                                    lookup[normalized] = dateInfo;
                                }
                            }
                        }

                        var crcMatch = DatCrcRegex.Match(body);
                        if (crcMatch.Success)
                        {
                            lookup[$"crc:{crcMatch.Groups[1].Value.ToUpperInvariant()}"] = dateInfo;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                _logger?.Trace(ex, "Unable to fetch releaseyear DAT metadata for {0}", escapedSystem);
            }

            if (lookup.Count > 0)
            {
                lock (SyncedCacheLock)
                {
                    if (!ReleaseYearLookupCache.ContainsKey(escapedSystem))
                    {
                        ReleaseYearEvictionOrder.Enqueue(escapedSystem);
                    }

                    ReleaseYearLookupCache[escapedSystem] = lookup;

                    while (ReleaseYearLookupCache.Count > MaxReleaseYearLookupCacheEntries && ReleaseYearEvictionOrder.Count > 0)
                    {
                        var oldestSystem = ReleaseYearEvictionOrder.Dequeue();
                        if (!string.Equals(oldestSystem, escapedSystem, StringComparison.OrdinalIgnoreCase))
                        {
                            ReleaseYearLookupCache.TryRemove(oldestSystem, out _);
                        }
                    }
                }
            }

            return lookup;
        }

        private bool ShouldCacheRemoteDatContent(PlatformCatalogEntry platform, string sourceLabel, bool forceRefresh = false)
        {
            if (_datCacheService == null || platform == null)
            {
                return false;
            }

            if (forceRefresh)
            {
                return true;
            }

            try
            {
                var catalogName = $"{platform.Name} ({sourceLabel})";
                var existing = _datCacheService.GetAllDatFiles();
                return existing == null || !existing.Any(d => string.Equals(d.Name, catalogName, StringComparison.OrdinalIgnoreCase));
            }
            catch (Exception ex)
            {
                _logger?.Trace(ex, "Unable to check remote DAT hash cache for {0}", platform?.Name);
                return false;
            }
        }

        private void TryCacheRemoteDatContent(
            PlatformCatalogEntry platform,
            string sourceLabel,
            string datContent,
            bool forceRefresh = false,
            List<DatEntry> preParsedEntries = null)
        {
            if (_datCacheService == null || (preParsedEntries == null && (_datParserService == null || string.IsNullOrWhiteSpace(datContent))))
            {
                return;
            }

            try
            {
                var catalogName = $"{platform.Name} ({sourceLabel})";
                if (preParsedEntries == null)
                {
                    var existing = _datCacheService.GetAllDatFiles();
                    if (!forceRefresh && existing != null && existing.Any(d => string.Equals(d.Name, catalogName, StringComparison.OrdinalIgnoreCase)))
                    {
                        return;
                    }
                }

                DatFile datFile;
                List<DatEntry> entries;
                if (preParsedEntries != null)
                {
                    datFile = new DatFile
                    {
                        Name = catalogName,
                        Description = platform.Slug,
                        Category = sourceLabel,
                        CreatedAt = DateTime.UtcNow
                    };
                    entries = preParsedEntries;
                }
                else
                {
                    (datFile, entries) = _datParserService.Parse(datContent);
                }

                if (entries != null && entries.Count > 0)
                {
                    entries = FilterAddonEntriesFromRemoteDatCache(platform.Slug, sourceLabel, entries);
                }

                if (entries != null && entries.Count > 0)
                {
                    datFile.Name = catalogName;
                    datFile.Description = platform.Slug;
                    datFile.Category = sourceLabel;
                    _datCacheService.Insert(datFile, entries);
                }
            }
            catch (Exception ex)
            {
                _logger?.Trace(ex, "Unable to persist remote DAT hash cache for {0}", platform?.Name);
            }
        }

        internal static List<DatEntry> FilterAddonEntriesFromRemoteDatCache(string platformSlug, string sourceLabel, List<DatEntry> entries)
        {
            if (entries == null || entries.Count == 0 || string.IsNullOrWhiteSpace(platformSlug))
            {
                return entries;
            }

            var slug = platformSlug.Trim().ToLowerInvariant();
            switch (slug)
            {
                case "dsiware":
                    return entries
                        .Where(e => !string.IsNullOrWhiteSpace(e?.RomName) && !e.RomName.EndsWith(".nds", StringComparison.OrdinalIgnoreCase))
                        .ToList();
                case "nds":
                    if (sourceLabel != null && sourceLabel.Contains("DSi", StringComparison.OrdinalIgnoreCase))
                    {
                        return entries
                            .Where(e => !string.IsNullOrWhiteSpace(e?.RomName) && e.RomName.EndsWith(".nds", StringComparison.OrdinalIgnoreCase))
                            .ToList();
                    }

                    return entries;
                case "snes":
                    return entries.Where(e =>
                    {
                        if (e == null)
                        {
                            return false;
                        }

                        var rom = e.RomName ?? string.Empty;
                        var game = e.GameName ?? string.Empty;
                        if (rom.EndsWith(".bs", StringComparison.OrdinalIgnoreCase) ||
                            rom.EndsWith(".st", StringComparison.OrdinalIgnoreCase) ||
                            IsSatellaviewEntry(game, null, rom, e.SmdbPath) ||
                            game.Contains("Sufami Turbo", StringComparison.OrdinalIgnoreCase) ||
                            rom.Contains("Sufami Turbo", StringComparison.OrdinalIgnoreCase))
                        {
                            return false;
                        }

                        return true;
                    }).ToList();
                case "n64":
                    return entries.Where(e =>
                    {
                        if (e == null)
                        {
                            return false;
                        }

                        var rom = e.RomName ?? string.Empty;
                        var game = e.GameName ?? string.Empty;
                        return !rom.EndsWith(".ndd", StringComparison.OrdinalIgnoreCase) &&
                               !game.Contains("64DD", StringComparison.OrdinalIgnoreCase) &&
                               !rom.Contains("64DD", StringComparison.OrdinalIgnoreCase);
                    }).ToList();
                case "nes":
                    return entries.Where(e =>
                    {
                        if (e == null)
                        {
                            return false;
                        }

                        var rom = e.RomName ?? string.Empty;
                        var game = e.GameName ?? string.Empty;
                        return !rom.EndsWith(".fds", StringComparison.OrdinalIgnoreCase) &&
                               !game.Contains("Famicom Disk System", StringComparison.OrdinalIgnoreCase) &&
                               !rom.Contains("Famicom Disk System", StringComparison.OrdinalIgnoreCase);
                    }).ToList();
                case "genesis":
                    return entries.Where(e =>
                    {
                        if (e == null)
                        {
                            return false;
                        }

                        var rom = e.RomName ?? string.Empty;
                        var game = e.GameName ?? string.Empty;
                        return !rom.EndsWith(".32x", StringComparison.OrdinalIgnoreCase) &&
                               !game.Contains("32X", StringComparison.OrdinalIgnoreCase) &&
                               !rom.Contains("32X", StringComparison.OrdinalIgnoreCase) &&
                               !game.Contains("Sega CD", StringComparison.OrdinalIgnoreCase) &&
                               !rom.Contains("Sega CD", StringComparison.OrdinalIgnoreCase) &&
                               !game.Contains("Mega-CD", StringComparison.OrdinalIgnoreCase) &&
                               !rom.Contains("Mega-CD", StringComparison.OrdinalIgnoreCase);
                    }).ToList();
                case "tg16":
                    return entries.Where(e =>
                    {
                        if (e == null)
                        {
                            return false;
                        }

                        var rom = e.RomName ?? string.Empty;
                        var game = e.GameName ?? string.Empty;
                        return !rom.EndsWith(".sgx", StringComparison.OrdinalIgnoreCase) &&
                               !IsSuperGrafxEntry(game, null, rom, e.SmdbPath);
                    }).ToList();
                case "wiivc":
                case "wiiuvc":
                case "3dsvc":
                    return entries.Where(e =>
                    {
                        if (e == null)
                        {
                            return false;
                        }

                        var game = e.GameName ?? string.Empty;
                        var rom = e.RomName ?? string.Empty;
                        return VirtualConsoleTagRegex.IsMatch(game) || VirtualConsoleTagRegex.IsMatch(rom);
                    }).ToList();
                case "wiiware":
                case "wiiueshop":
                case "3dseshop":
                    return entries.Where(e =>
                    {
                        if (e == null)
                        {
                            return false;
                        }

                        var game = e.GameName ?? string.Empty;
                        var rom = e.RomName ?? string.Empty;
                        return !VirtualConsoleTagRegex.IsMatch(game) && !VirtualConsoleTagRegex.IsMatch(rom);
                    }).ToList();
                default:
                    return entries;
            }
        }

        private static List<GameCatalogEntry> ParseLibretroDatContent(
            PlatformCatalogEntry platform,
            string datContent,
            string sourceLabel,
            Dictionary<string, ReleaseDateInfo> releaseYearLookup,
            HashSet<string> seenNames,
            HashSet<string> seenHashes = null)
        {
            return ParseLibretroDatContentCore(platform, datContent, sourceLabel, releaseYearLookup, seenNames, seenHashes, null);
        }

        private static List<GameCatalogEntry> ParseLibretroDatContentCore(
            PlatformCatalogEntry platform,
            string datContent,
            string sourceLabel,
            Dictionary<string, ReleaseDateInfo> releaseYearLookup,
            HashSet<string> seenNames,
            HashSet<string> seenHashes,
            List<DatEntry> collectedDatEntries,
            HashSet<string> existingSeenNames = null,
            HashSet<string> existingSeenHashes = null)
        {
            var results = new List<GameCatalogEntry>();
            var matches = DatGameBlockRegex.Matches(datContent);

            foreach (Match match in matches)
            {
                var blockName = match.Groups["name"].Value.Trim();
                var body = match.Groups["body"].Value;

                if (DatIsBiosRegex.IsMatch(body))
                {
                    continue;
                }

                var romBlockMatches = DatRomBlockRegex.Matches(body);
                var preferredRomBody = body;
                string romFileName = null;

                foreach (Match rb in romBlockMatches)
                {
                    var romBody = rb.Groups["rombody"].Value;
                    var rm = DatRomNameRegex.Match("rom ( " + romBody);
                    var candidateName = rm.Success ? rm.Groups["rom"].Value.Trim() : null;
                    if (romFileName == null && candidateName != null)
                    {
                        romFileName = candidateName;
                    }

                    if (!string.IsNullOrWhiteSpace(candidateName) &&
                        candidateName.EndsWith(".unh", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    var hasHashInRom = DatSha256Regex.IsMatch(romBody) ||
                                       DatSha1Regex.IsMatch(romBody) ||
                                       DatMd5Regex.IsMatch(romBody) ||
                                       DatCrcRegex.IsMatch(romBody);
                    if (!hasHashInRom)
                    {
                        continue;
                    }

                    var isSheet = !string.IsNullOrWhiteSpace(candidateName) &&
                                  (candidateName.EndsWith(".cue", StringComparison.OrdinalIgnoreCase) ||
                                   candidateName.EndsWith(".gdi", StringComparison.OrdinalIgnoreCase) ||
                                   candidateName.EndsWith(".ccd", StringComparison.OrdinalIgnoreCase));
                    if (!isSheet)
                    {
                        preferredRomBody = romBody;
                        if (candidateName != null)
                        {
                            romFileName = candidateName;
                        }

                        break;
                    }

                    if (preferredRomBody == body)
                    {
                        preferredRomBody = romBody;
                    }
                }

                var isHackOrHomebrewFeed =
                    sourceLabel != null &&
                    (sourceLabel.Contains("ROM Hacks", StringComparison.OrdinalIgnoreCase) ||
                     sourceLabel.Contains("Translation", StringComparison.OrdinalIgnoreCase) ||
                     sourceLabel.Contains("Hacks", StringComparison.OrdinalIgnoreCase) ||
                     sourceLabel.Contains("Homebrew", StringComparison.OrdinalIgnoreCase) ||
                     sourceLabel.Contains("Aftermarket", StringComparison.OrdinalIgnoreCase));

                if (!TryNormalizeDatEntryTitle(
                    platform,
                    blockName,
                    romFileName,
                    smdbPath: null,
                    explicitRegion: null,
                    sourceLabel: sourceLabel,
                    isHackOrHomebrewFeed: isHackOrHomebrewFeed,
                    allowProseOverride: false,
                    rejectSecondaryTracks: false,
                    appendEncryptedTag: true,
                    out var rawName))
                {
                    continue;
                }

                var slugForVcFilter = platform?.Slug?.ToLowerInvariant();
                if (slugForVcFilter is "wiivc" or "wiiuvc" or "3dsvc")
                {
                    if (!VirtualConsoleTagRegex.IsMatch(rawName))
                    {
                        continue;
                    }
                }
                else if (slugForVcFilter is "wiiware" or "wiiueshop" or "3dseshop" or "wii" or "wiiu" or "3ds")
                {
                    if (VirtualConsoleTagRegex.IsMatch(rawName))
                    {
                        continue;
                    }
                }

                blockName = StripTrackOne(blockName);

                var crcMatch = DatCrcRegex.Match(preferredRomBody);
                var crc32 = crcMatch.Success ? DatEntryHashHelper.NormalizeHash(crcMatch.Groups[1].Value, isCrc32: true) : null;
                var md5Match = DatMd5Regex.Match(preferredRomBody);
                var md5 = md5Match.Success ? md5Match.Groups[1].Value.ToLowerInvariant() : null;
                var sha1Match = DatSha1Regex.Match(preferredRomBody);
                var sha1 = sha1Match.Success ? sha1Match.Groups[1].Value.ToLowerInvariant() : null;
                var sha256Match = DatSha256Regex.Match(preferredRomBody);
                var sha256 = sha256Match.Success ? sha256Match.Groups[1].Value.ToLowerInvariant() : null;

                if ((existingSeenHashes != null && HasSeenHash(existingSeenHashes, sha256, sha1, md5, crc32)) ||
                    HasSeenHash(seenHashes, sha256, sha1, md5, crc32) ||
                    (existingSeenNames != null && existingSeenNames.Contains(rawName)) ||
                    !seenNames.Add(rawName))
                {
                    continue;
                }

                RegisterHashes(seenHashes, sha256, sha1, md5, crc32);

                if (collectedDatEntries != null &&
                    (!string.IsNullOrWhiteSpace(sha256) || !string.IsNullOrWhiteSpace(sha1) || !string.IsNullOrWhiteSpace(md5) || !string.IsNullOrWhiteSpace(crc32)))
                {
                    collectedDatEntries.Add(new DatEntry
                    {
                        GameName = rawName,
                        RomName = romFileName ?? rawName,
                        Crc32 = crc32,
                        Md5 = md5,
                        Sha1 = sha1,
                        Sha256 = sha256
                    });
                }

                var year = platform.ReleaseYear;
                string releaseDate = null;
                var mappedDateInfo = ResolveReleaseDateInfo(releaseYearLookup, crc32, rawName, blockName);
                if (mappedDateInfo != null)
                {
                    year = mappedDateInfo.Year;
                    releaseDate = mappedDateInfo.ReleaseDate;
                }
                else
                {
                    var yearMatch = DatReleaseYearRegex.Match(body);
                    if (yearMatch.Success && int.TryParse(yearMatch.Groups["year"].Value, out var parsedYear) && parsedYear >= 1970 && parsedYear <= 2030)
                    {
                        year = parsedYear;
                        releaseDate = $"{parsedYear:D4}";
                        var monthMatch = DatReleaseMonthRegex.Match(body);
                        if (monthMatch.Success && int.TryParse(monthMatch.Groups["month"].Value, out var month) && month >= 1 && month <= 12)
                        {
                            var dayMatch = DatReleaseDayRegex.Match(body);
                            if (dayMatch.Success && int.TryParse(dayMatch.Groups["day"].Value, out var day) && day >= 1 && day <= 31)
                            {
                                releaseDate = $"{parsedYear:D4}-{month:D2}-{day:D2}";
                            }
                            else
                            {
                                releaseDate = $"{parsedYear:D4}-{month:D2}";
                            }
                        }
                    }
                }

                var entry = CreateCatalogEntryFromNoIntroName(platform, rawName, year, sourceLabel, customReleaseDate: releaseDate);
                if (entry != null)
                {
                    if (!string.IsNullOrWhiteSpace(crc32))
                    {
                        entry.ExpectedCrc32 = crc32;
                    }

                    if (!string.IsNullOrWhiteSpace(md5))
                    {
                        entry.ExpectedMd5 = md5;
                    }

                    if (!string.IsNullOrWhiteSpace(sha1))
                    {
                        entry.ExpectedSha1 = sha1;
                    }

                    if (!string.IsNullOrWhiteSpace(sha256))
                    {
                        entry.ExpectedSha256 = sha256;
                    }

                    results.Add(entry);
                }
            }

            return results;
        }

        private static bool TryNormalizeDatEntryTitle(
            PlatformCatalogEntry platform,
            string blockOrGameName,
            string romName,
            string smdbPath,
            string explicitRegion,
            string sourceLabel,
            bool isHackOrHomebrewFeed,
            bool allowProseOverride,
            bool rejectSecondaryTracks,
            bool appendEncryptedTag,
            out string rawName,
            bool allowBadDumpTags = false)
        {
            rawName = null;
            var slug = platform?.Slug;

            if (!string.IsNullOrWhiteSpace(romName))
            {
                var romFileName = Path.GetFileName(romName.Replace('\\', '/'));
                var romExt = Path.GetExtension(romFileName);

                if (!isHackOrHomebrewFeed)
                {
                    if (romName.EndsWith(".unh", StringComparison.OrdinalIgnoreCase))
                    {
                        return false;
                    }

                    if (string.Equals(slug, "dsiware", StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(romExt, ".nds", StringComparison.OrdinalIgnoreCase))
                    {
                        return false;
                    }

                    if (string.Equals(slug, "nds", StringComparison.OrdinalIgnoreCase) &&
                        sourceLabel != null &&
                        sourceLabel.Contains("DSi", StringComparison.OrdinalIgnoreCase) &&
                        !string.Equals(romExt, ".nds", StringComparison.OrdinalIgnoreCase))
                    {
                        return false;
                    }
                }

                if (allowProseOverride || rejectSecondaryTracks)
                {
                    if (!string.IsNullOrWhiteSpace(romExt) && NonRomOrAudioExtensions.Contains(romExt))
                    {
                        return false;
                    }
                }

                if (rejectSecondaryTracks && SecondaryTrackRegex.IsMatch(romFileName))
                {
                    return false;
                }
            }

            if (allowProseOverride)
            {
                rawName = blockOrGameName;
                if (!string.IsNullOrWhiteSpace(romName))
                {
                    var romClean = StripKnownRomExtension(Path.GetFileName(romName.Replace('\\', '/')));
                    var romHasExtraTag =
                        !string.IsNullOrWhiteSpace(rawName) &&
                        ((romClean.Contains("(Aftermarket)", StringComparison.OrdinalIgnoreCase) && !rawName.Contains("(Aftermarket)", StringComparison.OrdinalIgnoreCase)) ||
                         (romClean.Contains("(Unl)", StringComparison.OrdinalIgnoreCase) && !rawName.Contains("(Unl)", StringComparison.OrdinalIgnoreCase)) ||
                         (romClean.Contains("(Pirate)", StringComparison.OrdinalIgnoreCase) && !rawName.Contains("(Pirate)", StringComparison.OrdinalIgnoreCase)) ||
                         (romClean.Contains("(Homebrew)", StringComparison.OrdinalIgnoreCase) && !rawName.Contains("(Homebrew)", StringComparison.OrdinalIgnoreCase)));
                    if (string.IsNullOrWhiteSpace(rawName) ||
                        DatParserService.LooksLikeProseDescription(rawName) ||
                        (romHasExtraTag && (rejectSecondaryTracks || !SecondaryTrackRegex.IsMatch(romClean))))
                    {
                        rawName = romClean;
                    }
                }

                if (!string.IsNullOrWhiteSpace(rawName))
                {
                    rawName = StripKnownRomExtension(Path.GetFileName(rawName.Replace('\\', '/')));
                }
            }
            else if (rejectSecondaryTracks)
            {
                rawName = StripKnownRomExtension(romName);
            }
            else
            {
                rawName = blockOrGameName;
                if (!isHackOrHomebrewFeed && !string.IsNullOrWhiteSpace(romName))
                {
                    var strippedRomName = StripKnownRomExtension(romName);
                    if (!string.IsNullOrWhiteSpace(strippedRomName) &&
                        !string.IsNullOrWhiteSpace(blockOrGameName) &&
                        strippedRomName.Length >= blockOrGameName.Length &&
                        (strippedRomName.Contains(' ') || strippedRomName.Contains('(')) &&
                        IsValidGameTitle(strippedRomName) &&
                        !strippedRomName.Contains("(Track", StringComparison.OrdinalIgnoreCase) &&
                        !strippedRomName.Contains("[Track", StringComparison.OrdinalIgnoreCase))
                    {
                        rawName = strippedRomName;
                    }
                }
            }

            if (string.IsNullOrWhiteSpace(rawName))
            {
                return false;
            }

            rawName = StripTrackOne(rawName);
            if (rawName.EndsWith("_pad", StringComparison.OrdinalIgnoreCase))
            {
                rawName = rawName.Substring(0, rawName.Length - 4).TrimEnd();
            }

            rawName = RomParser.CleanIndexPrefix(rawName);

            if (!string.IsNullOrWhiteSpace(explicitRegion))
            {
                var resolvedDatRegion = ResolveCatalogRegionLabel(explicitRegion, null, null, rawName);
                rawName = EnsureGeographicRegionTag(rawName, rawName, resolvedDatRegion);
            }

            var blockClean = !string.IsNullOrWhiteSpace(blockOrGameName) ? StripTrackOne(blockOrGameName) : null;

            if (string.IsNullOrWhiteSpace(rawName) ||
                rawName.StartsWith("[BIOS]", StringComparison.OrdinalIgnoreCase) ||
                RegionHelper.IsBios(rawName) ||
                !IsValidGameTitle(rawName, allowBadDumpTags))
            {
                return false;
            }

            if (allowProseOverride && DatParserService.LooksLikeProseDescription(rawName))
            {
                return false;
            }

            if (!string.IsNullOrWhiteSpace(blockClean))
            {
                if (blockClean.StartsWith("[BIOS]", StringComparison.OrdinalIgnoreCase) ||
                    RegionHelper.IsBios(blockOrGameName))
                {
                    return false;
                }

                if ((!allowProseOverride || !DatParserService.LooksLikeProseDescription(blockOrGameName)) &&
                    !IsValidGameTitle(blockClean, allowBadDumpTags))
                {
                    return false;
                }
            }

            if (!string.IsNullOrWhiteSpace(romName) &&
                (RegionHelper.IsBios(romName) || (rejectSecondaryTracks && !IsValidGameTitle(romName, allowBadDumpTags))))
            {
                return false;
            }

            if (!string.IsNullOrWhiteSpace(smdbPath) &&
                (RegionHelper.IsBios(smdbPath) || (rejectSecondaryTracks && !IsValidGameTitle(smdbPath, allowBadDumpTags))))
            {
                return false;
            }

            if (appendEncryptedTag &&
                sourceLabel != null &&
                sourceLabel.Contains("(Encrypted)", StringComparison.OrdinalIgnoreCase) &&
                !rawName.Contains("(Encrypted)", StringComparison.OrdinalIgnoreCase))
            {
                rawName = $"{rawName} (Encrypted)";
            }

            return true;
        }
    }
}
