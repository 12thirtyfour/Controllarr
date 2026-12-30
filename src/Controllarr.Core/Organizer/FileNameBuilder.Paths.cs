using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Controllarr.Common.Disk;
using Controllarr.Common.EnsureThat;
using Controllarr.Common.Extensions;
using Controllarr.Core.Games;
using Controllarr.Core.MediaFiles;
using Controllarr.Core.Parser.Model;
using Controllarr.Core.Platforms;

namespace Controllarr.Core.Organizer
{
    public partial class FileNameBuilder
    {
        public string BuildFilePath(List<Game> episodes, Platform series, RomFile romFile, string extension, NamingConfig namingConfig = null)
        {
            Ensure.That(extension, () => extension).IsNotNullOrWhiteSpace();

            var regionPath = BuildSeasonPath(series, episodes.First().RegionNumber);
            var firstGame = episodes.First();

            var remainingPathLength = LongPathSupport.MaxFilePathLength - regionPath.GetByteCount() - 1;
            var fileName = BuildFileName(episodes, series, romFile, extension, remainingPathLength, namingConfig);

            if (IsDiscBasedGame(series, extension, firstGame?.Title))
            {
                var hasSubfolder = fileName.Contains(Path.DirectorySeparatorChar) || fileName.Contains('/');
                if (!hasSubfolder)
                {
                    var discFolder = ResolveDiscGameFolder(firstGame?.Title, romFile?.RelativePath ?? firstGame?.Title);
                    regionPath = Path.Combine(regionPath, CleanFolderName(discFolder));
                }
            }

            return Path.Combine(regionPath, fileName);
        }

        public string BuildSeasonPath(Platform series, int regionNumber)
        {
            var path = series.Path;

            if (series.RegionFolder)
            {
                var regionFolder = GetRegionFolder(series, regionNumber);

                regionFolder = CleanFileName(regionFolder);

                path = Path.Combine(path, regionFolder);
            }

            return path;
        }

        public string GetSeriesFolder(Platform series, NamingConfig namingConfig = null)
        {
            return GetSeriesFolder(series, series.Title, namingConfig);
        }

        public string GetSeriesFolder(Platform series, string title, NamingConfig namingConfig = null)
        {
            if (namingConfig == null)
            {
                namingConfig = _namingConfigService != null ? _namingConfigService.GetConfig() : NamingConfig.Default;
            }

            if (namingConfig == null)
            {
                namingConfig = NamingConfig.Default;
            }

            var tokenHandlers = new Dictionary<string, Func<TokenMatch, string>>(FileNameBuilderTokenEqualityComparer.Instance);

            AddPlatformTokens(tokenHandlers, series, title);
            AddIdTokens(tokenHandlers, series);

            var format = namingConfig.SeriesFolderFormat ?? "{Manufacturer}/{Platform}";
            var folderName = ReplaceTokens(format, tokenHandlers, namingConfig);

            folderName = CleanFolderName(folderName);
            folderName = ReplaceReservedDeviceNames(folderName);
            folderName = folderName.Replace("{ellipsis}", "...");

            return folderName;
        }

        public string BuildPlatformRegionPath(string rootFolder, string platformNameOrSlug, string region = "US")
        {
            var regionKey = NormalizeRegionKey(region);
            var regionFolder = string.IsNullOrWhiteSpace(region) ? regionKey : region.Trim();

            if (_platformCatalogService != null && !string.IsNullOrWhiteSpace(platformNameOrSlug))
            {
                var allPlatforms = _platformCatalogService.GetAll() ?? new List<PlatformDefinition>();
                var matchedPlatform = allPlatforms.FirstOrDefault(p =>
                    p != null &&
                    ((p.Name != null && p.Name.Equals(platformNameOrSlug, StringComparison.OrdinalIgnoreCase)) ||
                     (p.Slug != null && p.Slug.Equals(platformNameOrSlug, StringComparison.OrdinalIgnoreCase))));

                if (matchedPlatform != null)
                {
                    var manufacturer = matchedPlatform.Manufacturer ?? string.Empty;
                    var consoleName = ResolveRegionalConsoleName(matchedPlatform, regionKey);
                    return Path.Combine(rootFolder ?? string.Empty, manufacturer, consoleName, regionFolder);
                }
            }

            return Path.Combine(rootFolder ?? string.Empty, platformNameOrSlug ?? string.Empty, regionFolder);
        }

        public string BuildRomFileName(ParsedRomInfo romInfo, string platformNameOrSlug = null, RomNamingPreset preset = RomNamingPreset.NoIntroStandard, string customFormat = null)
        {
            if (romInfo == null)
            {
                return string.Empty;
            }

            var template = preset switch
            {
                RomNamingPreset.SmokeMonsterHtgdb => "{Region}/{Alphabetical Bucket}/{Game Title} ({Region}) ({Revision})",
                RomNamingPreset.FlatConsole => "{Manufacturer}/{Console}/{Game Title} ({Region})",
                RomNamingPreset.Custom when !string.IsNullOrWhiteSpace(customFormat) => customFormat,
                _ => "{Game Title} ({Region}) ({Revision})"
            };

            var gameTitle = romInfo.GameTitle ?? string.Empty;
            var cleanTitle = Parser.Parser.CleanSeriesTitle(gameTitle);
            var primaryRegion = romInfo.Regions?.FirstOrDefault() ?? "USA";
            var regionKey = NormalizeRegionKey(primaryRegion);
            var revisionTag = !string.IsNullOrWhiteSpace(romInfo.Revision)
                ? $"Rev {romInfo.Revision}"
                : (!string.IsNullOrWhiteSpace(romInfo.Version) ? $"v{romInfo.Version}" : string.Empty);

            PlatformDefinition matchedPlatform = null;
            if (_platformCatalogService != null && !string.IsNullOrWhiteSpace(platformNameOrSlug))
            {
                var allPlatforms = _platformCatalogService.GetAll() ?? new List<PlatformDefinition>();
                matchedPlatform = allPlatforms.FirstOrDefault(p =>
                    p != null &&
                    ((p.Name != null && p.Name.Equals(platformNameOrSlug, StringComparison.OrdinalIgnoreCase)) ||
                     (p.Slug != null && p.Slug.Equals(platformNameOrSlug, StringComparison.OrdinalIgnoreCase))));
            }

            var manufacturer = matchedPlatform?.Manufacturer ?? string.Empty;
            var consoleName = matchedPlatform != null ? ResolveRegionalConsoleName(matchedPlatform, regionKey) : (platformNameOrSlug ?? string.Empty);
            var bucket = GetAlphabeticalBucket(gameTitle);
            var qualityFull = romInfo.Quality?.Quality?.Name ?? string.Empty;

            var rendered = template
                .Replace("{Game Title}", gameTitle, StringComparison.OrdinalIgnoreCase)
                .Replace("{Game CleanTitle}", cleanTitle, StringComparison.OrdinalIgnoreCase)
                .Replace("{Region}", primaryRegion, StringComparison.OrdinalIgnoreCase)
                .Replace("{Revision}", revisionTag, StringComparison.OrdinalIgnoreCase)
                .Replace("{Console}", consoleName, StringComparison.OrdinalIgnoreCase)
                .Replace("{Platform}", consoleName, StringComparison.OrdinalIgnoreCase)
                .Replace("{Manufacturer}", manufacturer, StringComparison.OrdinalIgnoreCase)
                .Replace("{Alphabetical Bucket}", bucket, StringComparison.OrdinalIgnoreCase)
                .Replace("{Quality Full}", qualityFull, StringComparison.OrdinalIgnoreCase);

            rendered = Regex.Replace(rendered, @"\(\s*\)|\[\s*\]", string.Empty);
            rendered = Regex.Replace(rendered, @"\s{2,}", " ").Trim();

            var extension = !string.IsNullOrWhiteSpace(romInfo.Format)
                ? "." + romInfo.Format.TrimStart('.')
                : string.Empty;

            return rendered + extension;
        }

        public string GetAlphabeticalBucket(string title)
        {
            if (string.IsNullOrWhiteSpace(title))
            {
                return "#";
            }

            var firstChar = char.ToUpperInvariant(title.Trim()[0]);
            if (!char.IsLetter(firstChar))
            {
                return "#";
            }

            if (firstChar >= 'A' && firstChar <= 'F')
            {
                return "A-F";
            }

            if (firstChar >= 'G' && firstChar <= 'M')
            {
                return "G-M";
            }

            if (firstChar >= 'N' && firstChar <= 'S')
            {
                return "N-S";
            }

            return "T-Z";
        }

        private static string NormalizeRegionKey(string region)
        {
            if (string.IsNullOrWhiteSpace(region))
            {
                return "US";
            }

            var normalized = region.Trim().ToUpperInvariant();
            if (normalized == "USA" || normalized == "US")
            {
                return "US";
            }

            if (normalized == "JAPAN" || normalized == "JP" || normalized == "JPN")
            {
                return "JP";
            }

            if (normalized == "EUROPE" || normalized == "EU" || normalized == "EUR" || normalized == "UK")
            {
                return "EU";
            }

            return normalized;
        }

        private static string ResolveRegionalConsoleName(PlatformDefinition platform, string regionKey)
        {
            if (platform?.RegionalConsoleNames != null)
            {
                if (platform.RegionalConsoleNames.TryGetValue(regionKey, out var regionalName) && !string.IsNullOrWhiteSpace(regionalName))
                {
                    return regionalName;
                }

                if (platform.RegionalConsoleNames.TryGetValue("US", out var usName) && !string.IsNullOrWhiteSpace(usName))
                {
                    return usName;
                }
            }

            return platform?.Name ?? string.Empty;
        }

        public string GetRegionFolder(Platform series, int regionNumber, NamingConfig namingConfig = null)
        {
            if (namingConfig == null)
            {
                namingConfig = _namingConfigService.GetConfig();
            }

            var title = series.Seasons.FirstOrDefault(r => r.RegionNumber == regionNumber)?.Title;
            var tokenHandlers = new Dictionary<string, Func<TokenMatch, string>>(FileNameBuilderTokenEqualityComparer.Instance);

            AddPlatformTokens(tokenHandlers, series, series.Title);
            AddIdTokens(tokenHandlers, series);
            AddRegionNumberToken(tokenHandlers, regionNumber);
            AddRegionTitleToken(tokenHandlers, title, regionNumber);

            var format = regionNumber == 0 ? namingConfig.SpecialsFolderFormat : namingConfig.RegionFolderFormat;
            var folderName = ReplaceTokens(format, tokenHandlers, namingConfig);

            folderName = CleanFolderName(folderName).Trim(' ', '.', '-', '_');
            folderName = ReplaceReservedDeviceNames(folderName);
            folderName = folderName.Replace("{ellipsis}", "...");

            return folderName;
        }

        public static string CleanTitle(string title)
        {
            title = title.Replace("&", "and");
            title = ScenifyReplaceChars.Replace(title, " ");
            title = ScenifyRemoveChars.Replace(title, string.Empty);

            return title.RemoveDiacritics();
        }

        public static string TitleThe(string title)
        {
            return TitlePrefixRegex.Replace(title, "$2, $1$3");
        }

        public static string CleanTitleThe(string title)
        {
            if (TitlePrefixRegex.IsMatch(title))
            {
                var splitResult = TitlePrefixRegex.Split(title);
                return $"{CleanTitle(splitResult[2]).Trim()}, {splitResult[1]}{CleanTitle(splitResult[3])}";
            }

            return CleanTitle(title);
        }

        public static string TitleYear(string title, int year)
        {
            // Don't use 0 for the year.
            if (year == 0)
            {
                return title;
            }

            // Regex match in case the year in the title doesn't match the year, for whatever reason.
            if (YearRegex.IsMatch(title))
            {
                return title;
            }

            return $"{title} ({year})";
        }

        public static string CleanTitleTheYear(string title, int year)
        {
            // Don't use 0 for the year.
            if (year == 0)
            {
                return CleanTitleThe(title);
            }

            // Regex match in case the year in the title doesn't match the year, for whatever reason.
            if (YearRegex.IsMatch(title))
            {
                var splitReturn = YearRegex.Split(title);
                var yearMatch = YearRegex.Match(title);
                return $"{CleanTitleThe(splitReturn[0].Trim())} {yearMatch.Value[1..5]}";
            }

            return $"{CleanTitleThe(title)} {year}";
        }

        public static string TitleWithoutYear(string title)
        {
            title = YearRegex.Replace(title, "");

            return title;
        }

        public static string TitleFirstCharacter(string title)
        {
            if (char.IsLetterOrDigit(title[0]))
            {
                return title.Substring(0, 1).ToUpper().RemoveDiacritics()[0].ToString();
            }

            // Try the second character if the first was non alphanumeric
            if (char.IsLetterOrDigit(title[1]))
            {
                return title.Substring(1, 1).ToUpper().RemoveDiacritics()[0].ToString();
            }

            // Default to "_" if no alphanumeric character can be found in the first 2 positions
            return "_";
        }

        public static string CleanFileName(string name)
        {
            return CleanFileName(name, NamingConfig.Default);
        }

        public static string CleanFolderName(string name)
        {
            name = FileNameCleanupRegex.Replace(name, match => match.Captures[0].Value[0].ToString());

            return name.Trim(' ', '.');
        }

        private string ReplaceReservedDeviceNames(string input)
        {
            // Replace reserved windows device names with an alternative
            return ReservedDeviceNamesRegex.Replace(input, match => match.Value.Replace(".", "_"));
        }

        private static string CleanFileName(string name, NamingConfig namingConfig)
        {
            var result = name;

            if (namingConfig.ReplaceIllegalCharacters)
            {
                // Smart replaces a colon followed by a space with space dash space for a better appearance
                if (namingConfig.ColonReplacementFormat == ColonReplacementFormat.Smart)
                {
                    result = result.Replace(": ", " - ");
                    result = result.Replace(":", "-");
                }
                else
                {
                    var replacement = string.Empty;

                    switch (namingConfig.ColonReplacementFormat)
                    {
                        case ColonReplacementFormat.Dash:
                            replacement = "-";
                            break;
                        case ColonReplacementFormat.SpaceDash:
                            replacement = " -";
                            break;
                        case ColonReplacementFormat.SpaceDashSpace:
                            replacement = " - ";
                            break;
                        case ColonReplacementFormat.Custom:
                            replacement = namingConfig.CustomColonReplacementFormat;
                            break;
                    }

                    result = result.Replace(":", replacement);
                }
            }
            else
            {
                result = result.Replace(":", string.Empty);
            }

            for (var i = 0; i < BadCharacters.Length; i++)
            {
                result = result.Replace(BadCharacters[i], namingConfig.ReplaceIllegalCharacters ? GoodCharacters[i] : string.Empty);
            }

            return result.TrimStart(' ', '.').TrimEnd(' ');
        }

        private string Truncate(string input, string formatter)
        {
            if (input.IsNullOrWhiteSpace())
            {
                return string.Empty;
            }

            var maxLength = GetMaxLengthFromFormatter(formatter);

            if (maxLength == 0 || input.Length <= Math.Abs(maxLength))
            {
                return input;
            }

            if (maxLength < 0)
            {
                return $"{{ellipsis}}{input.Reverse().Truncate(Math.Abs(maxLength) - 3).TrimEnd(' ', '.').Reverse()}";
            }

            return $"{input.Truncate(maxLength - 3).TrimEnd(' ', '.')}{{ellipsis}}";
        }

        private int GetMaxLengthFromFormatter(string formatter)
        {
            int.TryParse(formatter, out var maxCustomLength);

            return maxCustomLength;
        }

        public static bool IsDiscBasedGame(Platform series, string extension, string episodeTitle = null)
        {
            if (!string.IsNullOrWhiteSpace(extension))
            {
                var ext = extension.Trim().ToLowerInvariant();
                if (ext == ".chd" || ext == ".rvz" || ext == ".iso" || ext == ".cue" ||
                    ext == ".bin" || ext == ".gdi" || ext == ".cdi" || ext == ".gcm" ||
                    ext == ".ciso" || ext == ".wbfs" || ext == ".wua" || ext == ".wux" ||
                    ext == ".wud" || ext == ".cso" || ext == ".pbp" || ext == ".mdf" ||
                    ext == ".mds" || ext == ".nrg" || ext == ".ccd" || ext == ".img" ||
                    ext == ".xiso" || ext == ".xiso.iso" || ext == ".m3u")
                {
                    return true;
                }
            }

            var slug = (series?.TitleSlug ?? string.Empty).Trim().ToLowerInvariant();
            if (slug == "ps1" || slug == "ps2" || slug == "ps3" || slug == "psp" ||
                slug == "saturn" || slug == "dreamcast" || slug == "segacd" ||
                slug == "gamecube" || slug == "wii" || slug == "wiiu" ||
                slug == "tgcd" || slug == "jaguarcd" || slug == "xbox" || slug == "xbox360" ||
                slug == "3do" || slug == "neogeocd" || slug == "cdi" || slug == "pcfx")
            {
                return true;
            }

            var platformTitle = (series?.Title ?? string.Empty).Trim().ToLowerInvariant();
            if (platformTitle.Contains("playstation") || platformTitle.Contains("saturn") ||
                platformTitle.Contains("dreamcast") || platformTitle.Contains("sega cd") ||
                platformTitle.Contains("mega cd") || platformTitle.Contains("gamecube") ||
                platformTitle.Contains("turbografx-cd") || platformTitle.Contains("pc engine cd") ||
                platformTitle.Contains("jaguar cd") || platformTitle.Contains("xbox") ||
                platformTitle.Contains("3do") || platformTitle.Contains("pc-fx"))
            {
                return true;
            }

            if (!string.IsNullOrWhiteSpace(episodeTitle) &&
                Regex.IsMatch(episodeTitle, @"\b(?:Disc|Disk|Track)\s*\d+", RegexOptions.IgnoreCase))
            {
                return true;
            }

            return false;
        }

        public static string ResolveDiscGameFolder(string title, string fallback = null)
        {
            var raw = !string.IsNullOrWhiteSpace(title) ? title.Trim() : (fallback?.Trim() ?? string.Empty);
            var stripped = Regex.Replace(raw, @"\s*\((?:Disc|Disk|Side)\s*[A-Z0-9]+[^\)]*\)", "", RegexOptions.IgnoreCase).Trim();
            return string.IsNullOrWhiteSpace(stripped) ? raw : stripped;
        }
    }
}
