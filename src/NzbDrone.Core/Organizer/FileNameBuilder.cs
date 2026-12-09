using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NLog;
using NzbDrone.Common.Cache;
using NzbDrone.Common.Disk;
using NzbDrone.Common.EnsureThat;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.CustomFormats;
using NzbDrone.Core.Games;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.MediaFiles.MediaInfo;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Platforms;
using NzbDrone.Core.Qualities;

namespace NzbDrone.Core.Organizer
{
    public interface IBuildFileNames
    {
        string BuildFileName(List<Game> episodes, Platform series, RomFile episodeFile, string extension = "", NamingConfig namingConfig = null, List<CustomFormat> customFormats = null);
        string BuildFilePath(List<Game> episodes, Platform series, RomFile episodeFile, string extension, NamingConfig namingConfig = null, List<CustomFormat> customFormats = null);
        string BuildSeasonPath(Platform series, int seasonNumber);
        string GetSeriesFolder(Platform series, NamingConfig namingConfig = null);
        string GetSeriesFolder(Platform series, string title, NamingConfig namingConfig = null);
        string BuildPlatformRegionPath(string rootFolder, string platformNameOrSlug, string region = "US");
        string BuildRomFileName(ParsedRomInfo romInfo, string platformNameOrSlug = null, RomNamingPreset preset = RomNamingPreset.NoIntroStandard, string customFormat = null);
        string GetAlphabeticalBucket(string title);
        string GetSeasonFolder(Platform series, int seasonNumber, NamingConfig namingConfig = null);
        bool RequiresEpisodeTitle(Platform series, List<Game> episodes);
        bool RequiresAbsoluteEpisodeNumber();
    }

    public class FileNameBuilder : IBuildFileNames
    {
        private const string MediaInfoVideoDynamicRangeToken = "{MediaInfo VideoDynamicRange}";
        private const string MediaInfoVideoDynamicRangeTypeToken = "{MediaInfo VideoDynamicRangeType}";

        private readonly INamingConfigService _namingConfigService;
        private readonly IQualityDefinitionService _qualityDefinitionService;
        private readonly IUpdateMediaInfo _mediaInfoUpdater;
        private readonly ICustomFormatCalculationService _formatCalculator;
        private readonly ICached<GameFormat[]> _episodeFormatCache;
        private readonly ICached<AbsoluteGameFormat[]> _absoluteGameFormatCache;
        private readonly ICached<bool> _requiresEpisodeTitleCache;
        private readonly ICached<bool> _requiresAbsoluteEpisodeNumberCache;
        private readonly ICached<bool> _patternHasEpisodeIdentifierCache;
        private readonly IPlatformCatalogService _platformCatalogService;
        private readonly Logger _logger;

        private static readonly Regex TitleRegex = new Regex(@"(?<escaped>\{\{|\}\})|\{(?<prefix>[- ._\[(]*)(?<token>(?:[a-z0-9]+)(?:(?<separator>[- ._]+)(?:[a-z0-9]+))?)(?::(?<customFormat>[ ,a-z0-9+-]+(?<![- ])))?(?<suffix>[- ._)\]]*)\}",
                                                             RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        public static readonly Regex EpisodeRegex = new Regex(@"(?<episode>\{episode(?:\:0+)?})",
                                                               RegexOptions.Compiled | RegexOptions.IgnoreCase);

        public static readonly Regex SeasonRegex = new Regex(@"(?<season>\{season(?:\:0+)?})",
                                                              RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Regex AbsoluteEpisodeRegex = new Regex(@"(?<absolute>\{absolute(?:\:0+)?})",
                                                               RegexOptions.Compiled | RegexOptions.IgnoreCase);

        public static readonly Regex SeasonEpisodePatternRegex = new Regex(@"(?<separator>(?<=})[- ._]+?)?(?<seasonEpisode>s?{season(?:\:0+)?}(?<episodeSeparator>[- ._]?[ex])(?<episode>{episode(?:\:0+)?}))(?<separator>[- ._]+?(?={))?",
                                                                            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        public static readonly Regex AbsoluteEpisodePatternRegex = new Regex(@"(?<separator>(?<=})[- ._]+?)?(?<absolute>{absolute(?:\:0+)?})(?<separator>[- ._]+?(?={))?",
                                                                    RegexOptions.Compiled | RegexOptions.IgnoreCase);

        public static readonly Regex AirDateRegex = new Regex(@"\{Air(\s|\W|_)Date\}", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        public static readonly Regex SeriesTitleRegex = new Regex(@"(?<token>\{(?:(?:Series)(?<separator>[- ._])(Clean)?Title(The)?(Without)?(Year)?|Platform(?:[- ._]Short)?|Manufacturer)(?::(?<customFormat>[0-9-]+))?\})",
                                                                            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Regex FileNameCleanupRegex = new Regex(@"([- ._])(\1)+", RegexOptions.Compiled);
        private static readonly Regex TrimSeparatorsRegex = new Regex(@"[- ._]+$", RegexOptions.Compiled);

        private static readonly Regex ScenifyRemoveChars = new Regex(@"(?<=\s)(,|<|>|\/|\\|;|:|'|""|\||`|’|~|!|\?|@|$|%|^|\*|-|_|=){1}(?=\s)|('|`|’|:|\?|,)(?=(?:(?:s|m|t|ve|ll|d|re)\s)|\s|$)|(\(|\)|\[|\]|\{|\})", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex ScenifyReplaceChars = new Regex(@"[\/]", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        // TODO: Support Written numbers (One, Two, etc) and Roman Numerals (I, II, III etc)
        private static readonly Regex MultiPartCleanupRegex = new Regex(@"(?:\:?\s?(?:\(\d+\)|(Part|Pt\.?)\s?\d+))$", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly char[] EpisodeTitleTrimCharacters = new[] { ' ', '.', '?' };

        private static readonly Regex TitlePrefixRegex = new Regex(@"^(The|An|A) (.*?)((?: *\([^)]+\))*)$", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Regex YearRegex = new Regex(@"\(\d{4}\)$", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Regex ReservedDeviceNamesRegex = new Regex(@"^(?:aux|com[1-9]|con|lpt[1-9]|nul|prn)\.", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Regex RomVariantTagRegex = new Regex(
            @"^(?:Proto(?:type)?(?:\s*\d+)?|Beta(?:\s*\d+)?|Alpha(?:\s*\d+)?|Demo(?:\s*\d+)?|Sample(?:\s*\d+)?|Preview(?:\s*\d+)?|Pre-?release(?:\s*\d+)?|Kiosk(?:\s*\d+)?|Promo(?:\s*\d+)?|Trial(?:\s*\d+)?|Debug(?:\s*\d+)?|Competition(?:\s*\d+)?|WIP(?:\s*\d+)?|Rev\.?\s*[A-Z0-9.]+|v\d+(?:\.\d+)*[a-z]?|PRG\d+|Alt(?:\s*\d+)?|Disc\s*[A-Z0-9]+|Disk\s*[A-Z0-9]+|Side\s*[A-Z0-9]+|Issue\s*#?\d+.*|Update(?:\s+v?\d+.*)?|Title\s+Update.*|TU\s*#?\d+.*|DLC(?:\s+.*)?|Encrypted|Decrypted|Virtual\s+Console|Re-Release|Unl|Unlicensed|Aftermarket|Homebrew|Pirate|PAL|NTSC|\d{4}-\d{2}(?:-\d{2})?|.*\b(?:Hack|Translation|Patched|Patch|Fix|Mode|Mod|Edition|Remix|Improvement|Colorization|Uncensored|Redux|Restored|Plus)\b.*|T-[A-Z]{2}\b.*)$",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Regex DiscVariantTagRegex = new Regex(
            @"^(?:Disc\s*[A-Z0-9]+|Disk\s*[A-Z0-9]+|Side\s*[A-Z0-9]+)$",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Regex VersionTokenRegex = new Regex(@"\{Version(?::[^}]*)?\}", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Regex DiscTokenRegex = new Regex(@"\{Disc(?::[^}]*)?\}", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Regex GameTitleTokenRegex = new Regex(@"\{(?:Game|Episode)(?:[- ._])(?:Clean)?Title(?::[^}]*)?\}", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        // generated from https://www.loc.gov/standards/iso639-2/ISO-639-2_utf-8.txt
        public static readonly ImmutableDictionary<string, string> Iso639BTMap = new Dictionary<string, string>
        {
            { "alb", "sqi" },
            { "arm", "hye" },
            { "baq", "eus" },
            { "bur", "mya" },
            { "chi", "zho" },
            { "cze", "ces" },
            { "dut", "nld" },
            { "fre", "fra" },
            { "geo", "kat" },
            { "ger", "deu" },
            { "gre", "ell" },
            { "gsw", "deu" },
            { "ice", "isl" },
            { "mac", "mkd" },
            { "mao", "mri" },
            { "may", "msa" },
            { "per", "fas" },
            { "rum", "ron" },
            { "slo", "slk" },
            { "tib", "bod" },
            { "wel", "cym" }
        }.ToImmutableDictionary();

        public static readonly ImmutableArray<string> BadCharacters = ImmutableArray.Create("\\", "/", "<", ">", "?", "*", "|", "\"");
        public static readonly ImmutableArray<string> GoodCharacters = ImmutableArray.Create("+", "+", "", "", "!", "-", "", "");

        public FileNameBuilder(INamingConfigService namingConfigService,
                               IQualityDefinitionService qualityDefinitionService,
                               ICacheManager cacheManager,
                               IUpdateMediaInfo mediaInfoUpdater,
                               ICustomFormatCalculationService formatCalculator,
                               IPlatformCatalogService platformCatalogService,
                               Logger logger)
        {
            _namingConfigService = namingConfigService;
            _qualityDefinitionService = qualityDefinitionService;
            _mediaInfoUpdater = mediaInfoUpdater;
            _formatCalculator = formatCalculator;
            _episodeFormatCache = cacheManager.GetCache<GameFormat[]>(GetType(), "episodeFormat");
            _absoluteGameFormatCache = cacheManager.GetCache<AbsoluteGameFormat[]>(GetType(), "absoluteGameFormat");
            _requiresEpisodeTitleCache = cacheManager.GetCache<bool>(GetType(), "requiresEpisodeTitle");
            _requiresAbsoluteEpisodeNumberCache = cacheManager.GetCache<bool>(GetType(), "requiresAbsoluteEpisodeNumber");
            _patternHasEpisodeIdentifierCache = cacheManager.GetCache<bool>(GetType(), "patternHasEpisodeIdentifier");
            _platformCatalogService = platformCatalogService;
            _logger = logger;
        }

        private string BuildFileName(List<Game> episodes, Platform series, RomFile episodeFile, string extension, int maxPath, NamingConfig namingConfig = null, List<CustomFormat> customFormats = null)
        {
            if (namingConfig == null)
            {
                namingConfig = _namingConfigService.GetConfig();
            }

            if (!namingConfig.RenameEpisodes)
            {
                return GetOriginalTitle(episodeFile, true) + extension;
            }

            if (namingConfig.StandardGameFormat.IsNullOrWhiteSpace() && series.SeriesType == SeriesTypes.Standard)
            {
                throw new NamingFormatException("Standard episode format cannot be empty");
            }

            if (namingConfig.DailyGameFormat.IsNullOrWhiteSpace() && series.SeriesType == SeriesTypes.Daily)
            {
                throw new NamingFormatException("Daily episode format cannot be empty");
            }

            if (namingConfig.AnimeGameFormat.IsNullOrWhiteSpace() && series.SeriesType == SeriesTypes.Anime)
            {
                throw new NamingFormatException("Anime episode format cannot be empty");
            }

            var pattern = namingConfig.StandardGameFormat;

            episodes = episodes.OrderBy(e => e.RegionNumber).ThenBy(e => e.GameNumber).ToList();

            if (series.SeriesType == SeriesTypes.Daily && episodes.First().RegionNumber > 0)
            {
                pattern = namingConfig.DailyGameFormat;
            }

            if (series.SeriesType == SeriesTypes.Anime &&
                (episodes.All(e => e.AbsoluteGameNumber.HasValue) ||
                !RequiresAbsoluteEpisodeNumber()))
            {
                pattern = namingConfig.AnimeGameFormat;
            }
            else if (series.SeriesType == SeriesTypes.Standard &&
                     IsDiscBasedGame(series, extension, episodes.FirstOrDefault()?.Title) &&
                     !namingConfig.DailyGameFormat.IsNullOrWhiteSpace() &&
                     !AirDateRegex.IsMatch(namingConfig.DailyGameFormat))
            {
                pattern = namingConfig.DailyGameFormat;
            }

            var splitPatterns = pattern.Split(new char[] { '\\', '/' }, StringSplitOptions.RemoveEmptyEntries);
            var components = new List<string>();

            for (var i = 0; i < splitPatterns.Length; i++)
            {
                var splitPattern = splitPatterns[i];
                var tokenHandlers = new Dictionary<string, Func<TokenMatch, string>>(FileNameBuilderTokenEqualityComparer.Instance);
                var patternHasEpisodeIdentifier = GetPatternHasEpisodeIdentifier(splitPattern);

                splitPattern = AddSeasonEpisodeNumberingTokens(splitPattern, tokenHandlers, episodes, namingConfig);
                splitPattern = AddAbsoluteNumberingTokens(splitPattern, tokenHandlers, series, episodes, namingConfig);
                splitPattern = splitPattern.Replace("...", "{{ellipsis}}");

                UpdateMediaInfoIfNeeded(splitPattern, episodeFile, series);

                AddSeriesTokens(tokenHandlers, series, series.Title);
                AddIdTokens(tokenHandlers, series);
                AddSeasonTitleToken(tokenHandlers, series.Seasons?.FirstOrDefault(s => s.SeasonNumber == episodes.First().RegionNumber)?.Title, episodes.First().RegionNumber);
                AddEpisodeTokens(tokenHandlers, episodes, series);
                AddEpisodeTitlePlaceholderTokens(tokenHandlers);
                AddEpisodeFileTokens(tokenHandlers, episodeFile, !patternHasEpisodeIdentifier || episodeFile.Id == 0);
                AddQualityTokens(tokenHandlers, series, episodeFile);
                AddMediaInfoTokens(tokenHandlers, episodeFile);
                AddCustomFormats(tokenHandlers, series, episodeFile, customFormats);

                var component = ReplaceTokens(splitPattern, tokenHandlers, namingConfig, true).Trim();
                var maxPathSegmentLength = Math.Min(LongPathSupport.MaxFileNameLength, maxPath);
                if (i == splitPatterns.Length - 1)
                {
                    maxPathSegmentLength -= extension.GetByteCount();
                }

                var maxEpisodeTitleLength = maxPathSegmentLength - GetLengthWithoutEpisodeTitle(component, namingConfig);
                var isFolderComponent = i < splitPatterns.Length - 1;

                AddEpisodeTitleTokens(tokenHandlers, episodes, maxEpisodeTitleLength, isFolderComponent);
                component = ReplaceTokens(component, tokenHandlers, namingConfig).Trim();

                if (!isFolderComponent && episodes.Count == 1 && GameTitleTokenRegex.IsMatch(splitPattern))
                {
                    var variantTags = ExtractVariantTagsFromFinaleType(episodes[0].FinaleType);
                    if (variantTags.Count > 0)
                    {
                        var hasVersionToken = VersionTokenRegex.IsMatch(splitPattern);
                        var hasDiscToken = DiscTokenRegex.IsMatch(splitPattern);

                        foreach (var tag in variantTags)
                        {
                            var isDiscTag = DiscVariantTagRegex.IsMatch(tag);
                            if ((isDiscTag && hasDiscToken) || (!isDiscTag && hasVersionToken))
                            {
                                continue;
                            }

                            if (component.Contains($"({tag})", StringComparison.OrdinalIgnoreCase) ||
                                component.Contains($"[{tag}]", StringComparison.OrdinalIgnoreCase))
                            {
                                continue;
                            }

                            var cleanTag = CleanFileName(tag, namingConfig)?.Trim();
                            if (!string.IsNullOrWhiteSpace(cleanTag) &&
                                component.GetByteCount() + cleanTag.GetByteCount() + 3 <= maxPathSegmentLength)
                            {
                                component += $" ({cleanTag})";
                            }
                        }
                    }
                }

                component = FileNameCleanupRegex.Replace(component, match => match.Captures[0].Value[0].ToString());
                component = TrimSeparatorsRegex.Replace(component, string.Empty);
                component = component.Replace("{ellipsis}", "...");
                component = ReplaceReservedDeviceNames(component);

                components.Add(component);
            }

            return string.Join(Path.DirectorySeparatorChar.ToString(), components) + extension;
        }

        public string BuildFileName(List<Game> episodes, Platform series, RomFile episodeFile, string extension = "", NamingConfig namingConfig = null, List<CustomFormat> customFormats = null)
        {
            return BuildFileName(episodes, series, episodeFile, extension, LongPathSupport.MaxFilePathLength, namingConfig, customFormats);
        }

        public string BuildFilePath(List<Game> episodes, Platform series, RomFile episodeFile, string extension, NamingConfig namingConfig = null, List<CustomFormat> customFormats = null)
        {
            Ensure.That(extension, () => extension).IsNotNullOrWhiteSpace();

            var seasonPath = BuildSeasonPath(series, episodes.First().RegionNumber);
            var firstEpisode = episodes.First();

            var remainingPathLength = LongPathSupport.MaxFilePathLength - seasonPath.GetByteCount() - 1;
            var fileName = BuildFileName(episodes, series, episodeFile, extension, remainingPathLength, namingConfig, customFormats);

            if (IsDiscBasedGame(series, extension, firstEpisode?.Title))
            {
                var hasSubfolder = fileName.Contains(Path.DirectorySeparatorChar) || fileName.Contains('/');
                if (!hasSubfolder)
                {
                    var discFolder = ResolveDiscGameFolder(firstEpisode?.Title, episodeFile?.RelativePath ?? firstEpisode?.Title);
                    seasonPath = Path.Combine(seasonPath, CleanFolderName(discFolder));
                }
            }

            return Path.Combine(seasonPath, fileName);
        }

        public string BuildSeasonPath(Platform series, int seasonNumber)
        {
            var path = series.Path;

            if (series.RegionFolder)
            {
                var seasonFolder = GetSeasonFolder(series, seasonNumber);

                seasonFolder = CleanFileName(seasonFolder);

                path = Path.Combine(path, seasonFolder);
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

            AddSeriesTokens(tokenHandlers, series, title);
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

        public string GetSeasonFolder(Platform series, int seasonNumber, NamingConfig namingConfig = null)
        {
            if (namingConfig == null)
            {
                namingConfig = _namingConfigService.GetConfig();
            }

            var title = series.Seasons.FirstOrDefault(s => s.SeasonNumber == seasonNumber)?.Title;
            var tokenHandlers = new Dictionary<string, Func<TokenMatch, string>>(FileNameBuilderTokenEqualityComparer.Instance);

            AddSeriesTokens(tokenHandlers, series, series.Title);
            AddIdTokens(tokenHandlers, series);
            AddSeasonNumberToken(tokenHandlers, seasonNumber);
            AddSeasonTitleToken(tokenHandlers, title, seasonNumber);

            var format = seasonNumber == 0 ? namingConfig.SpecialsFolderFormat : namingConfig.SeasonFolderFormat;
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

        public bool RequiresEpisodeTitle(Platform series, List<Game> episodes)
        {
            var namingConfig = _namingConfigService.GetConfig();
            var pattern = namingConfig.StandardGameFormat;

            if (!namingConfig.RenameEpisodes)
            {
                return false;
            }

            if (series.SeriesType == SeriesTypes.Daily)
            {
                pattern = namingConfig.DailyGameFormat;
            }

            if (series.SeriesType == SeriesTypes.Anime && episodes.All(e => e.AbsoluteGameNumber.HasValue))
            {
                pattern = namingConfig.AnimeGameFormat;
            }

            return _requiresEpisodeTitleCache.Get(pattern, () =>
            {
                var matches = TitleRegex.Matches(pattern);

                foreach (Match match in matches)
                {
                    var token = match.Groups["token"].Value;

                    if (FileNameBuilderTokenEqualityComparer.Instance.Equals(token, "{Episode Title}") ||
                        FileNameBuilderTokenEqualityComparer.Instance.Equals(token, "{Episode CleanTitle}") ||
                        FileNameBuilderTokenEqualityComparer.Instance.Equals(token, "{Game Title}") ||
                        FileNameBuilderTokenEqualityComparer.Instance.Equals(token, "{Game CleanTitle}"))
                    {
                        return true;
                    }
                }

                return false;
            });
        }

        public bool RequiresAbsoluteEpisodeNumber()
        {
            var namingConfig = _namingConfigService.GetConfig();
            var pattern = namingConfig.AnimeGameFormat;

            return _requiresAbsoluteEpisodeNumberCache.Get(pattern, () =>
            {
                var matches = AbsoluteEpisodeRegex.Matches(pattern);

                return matches.Count > 0;
            });
        }

        private void AddSeriesTokens(Dictionary<string, Func<TokenMatch, string>> tokenHandlers, Platform series, string title)
        {
            PlatformDefinition matchedPlatform = null;
            if (_platformCatalogService != null && !string.IsNullOrWhiteSpace(title))
            {
                var allPlatforms = _platformCatalogService.GetAll() ?? new List<PlatformDefinition>();
                matchedPlatform = allPlatforms.FirstOrDefault(p =>
                    p != null &&
                    ((p.Name != null && p.Name.Equals(title, StringComparison.OrdinalIgnoreCase)) ||
                     (p.Slug != null && p.Slug.Equals(title, StringComparison.OrdinalIgnoreCase)) ||
                     (series?.TitleSlug != null && p.Slug != null && p.Slug.Equals(series.TitleSlug, StringComparison.OrdinalIgnoreCase))));
            }

            var platformTitle = matchedPlatform != null
                ? ResolveRegionalConsoleName(matchedPlatform, NormalizeRegionKey(series?.OriginalCountry))
                : title;
            var platformShort = !string.IsNullOrWhiteSpace(matchedPlatform?.Slug)
                ? matchedPlatform.Slug.ToUpperInvariant()
                : title;
            var rawNetwork = string.Empty;
            if (rawNetwork.EndsWith(" (Platform)", StringComparison.OrdinalIgnoreCase))
            {
                rawNetwork = rawNetwork.Substring(0, rawNetwork.Length - " (Platform)".Length).Trim();
            }

            var manufacturer = !string.IsNullOrWhiteSpace(matchedPlatform?.Manufacturer)
                ? matchedPlatform.Manufacturer
                : (!string.IsNullOrWhiteSpace(rawNetwork) ? rawNetwork : "Nintendo");
            var seriesYear = series?.Year ?? 0;

            tokenHandlers["{Series Title}"] = m => Truncate(title, m.CustomFormat);
            tokenHandlers["{Series CleanTitle}"] = m => Truncate(CleanTitle(title), m.CustomFormat);
            tokenHandlers["{Series TitleYear}"] = m => Truncate(TitleYear(title, seriesYear), m.CustomFormat);
            tokenHandlers["{Series CleanTitleYear}"] = m => Truncate(CleanTitle(TitleYear(title, seriesYear)), m.CustomFormat);
            tokenHandlers["{Series TitleWithoutYear}"] = m => Truncate(TitleWithoutYear(title), m.CustomFormat);
            tokenHandlers["{Series CleanTitleWithoutYear}"] = m => Truncate(CleanTitle(TitleWithoutYear(title)), m.CustomFormat);
            tokenHandlers["{Series TitleThe}"] = m => Truncate(TitleThe(title), m.CustomFormat);
            tokenHandlers["{Series CleanTitleThe}"] = m => Truncate(CleanTitleThe(title), m.CustomFormat);
            tokenHandlers["{Series TitleTheYear}"] = m => Truncate(TitleYear(TitleThe(title), seriesYear), m.CustomFormat);
            tokenHandlers["{Series CleanTitleTheYear}"] = m => Truncate(CleanTitleTheYear(title, seriesYear), m.CustomFormat);
            tokenHandlers["{Series TitleTheWithoutYear}"] = m => Truncate(TitleWithoutYear(TitleThe(title)), m.CustomFormat);
            tokenHandlers["{Series CleanTitleTheWithoutYear}"] = m => Truncate(CleanTitleThe(TitleWithoutYear(title)), m.CustomFormat);
            tokenHandlers["{Series TitleFirstCharacter}"] = m => Truncate(TitleFirstCharacter(TitleThe(title)), m.CustomFormat);
            tokenHandlers["{Series Year}"] = m => seriesYear.ToString();

            tokenHandlers["{Platform}"] = m => Truncate(platformTitle, m.CustomFormat);
            tokenHandlers["{Platform Short}"] = m => Truncate(platformShort, m.CustomFormat);
            tokenHandlers["{Manufacturer}"] = m => Truncate(manufacturer, m.CustomFormat);
            tokenHandlers["{Publisher}"] = m => Truncate(manufacturer, m.CustomFormat);
            tokenHandlers["{Platform Year}"] = m => seriesYear.ToString();
        }

        private string AddSeasonEpisodeNumberingTokens(string pattern, Dictionary<string, Func<TokenMatch, string>> tokenHandlers, List<Game> episodes, NamingConfig namingConfig)
        {
            var episodeFormats = GetGameFormat(pattern).DistinctBy(v => v.SeasonEpisodePattern).ToList();

            var index = 1;
            foreach (var episodeFormat in episodeFormats)
            {
                var seasonEpisodePattern = episodeFormat.SeasonEpisodePattern;
                string formatPattern;

                switch ((MultiEpisodeStyle)namingConfig.MultiEpisodeStyle)
                {
                    case MultiEpisodeStyle.Duplicate:
                        formatPattern = episodeFormat.Separator + episodeFormat.SeasonEpisodePattern;
                        seasonEpisodePattern = FormatNumberTokens(seasonEpisodePattern, formatPattern, episodes);
                        break;

                    case MultiEpisodeStyle.Repeat:
                        formatPattern = episodeFormat.EpisodeSeparator + episodeFormat.EpisodePattern;
                        seasonEpisodePattern = FormatNumberTokens(seasonEpisodePattern, formatPattern, episodes);
                        break;

                    case MultiEpisodeStyle.Scene:
                        formatPattern = "-" + episodeFormat.EpisodeSeparator + episodeFormat.EpisodePattern;
                        seasonEpisodePattern = FormatNumberTokens(seasonEpisodePattern, formatPattern, episodes);
                        break;

                    case MultiEpisodeStyle.Range:
                        formatPattern = "-" + episodeFormat.EpisodePattern;
                        seasonEpisodePattern = FormatRangeNumberTokens(seasonEpisodePattern, formatPattern, episodes);
                        break;

                    case MultiEpisodeStyle.PrefixedRange:
                        formatPattern = "-" + episodeFormat.EpisodeSeparator + episodeFormat.EpisodePattern;
                        seasonEpisodePattern = FormatRangeNumberTokens(seasonEpisodePattern, formatPattern, episodes);
                        break;

                    // MultiEpisodeStyle.Extend
                    default:
                        formatPattern = "-" + episodeFormat.EpisodePattern;
                        seasonEpisodePattern = FormatNumberTokens(seasonEpisodePattern, formatPattern, episodes);
                        break;
                }

                var token = string.Format("{{Season Episode{0}}}", index++);
                pattern = pattern.Replace(episodeFormat.SeasonEpisodePattern, token);
                tokenHandlers[token] = m => seasonEpisodePattern;
            }

            AddSeasonNumberToken(tokenHandlers, episodes.First().RegionNumber);

            if (episodes.Count > 1)
            {
                tokenHandlers["{Episode}"] = m => episodes.First().GameNumber.ToString(m.CustomFormat) + "-" + episodes.Last().GameNumber.ToString(m.CustomFormat);
            }
            else
            {
                tokenHandlers["{Episode}"] = m => episodes.First().GameNumber.ToString(m.CustomFormat);
            }

            return pattern;
        }

        private string AddAbsoluteNumberingTokens(string pattern, Dictionary<string, Func<TokenMatch, string>> tokenHandlers, Platform series, List<Game> episodes, NamingConfig namingConfig)
        {
            var absoluteGameFormats = GetAbsoluteFormat(pattern).DistinctBy(v => v.AbsoluteEpisodePattern).ToList();

            var index = 1;
            foreach (var absoluteGameFormat in absoluteGameFormats)
            {
                if (series.SeriesType != SeriesTypes.Anime || episodes.Any(e => !e.AbsoluteGameNumber.HasValue))
                {
                    pattern = pattern.Replace(absoluteGameFormat.AbsoluteEpisodePattern, "");
                    continue;
                }

                var absoluteEpisodePattern = absoluteGameFormat.AbsoluteEpisodePattern;
                string formatPattern;

                switch ((MultiEpisodeStyle)namingConfig.MultiEpisodeStyle)
                {
                    case MultiEpisodeStyle.Duplicate:
                        formatPattern = absoluteGameFormat.Separator + absoluteGameFormat.AbsoluteEpisodePattern;
                        absoluteEpisodePattern = FormatAbsoluteNumberTokens(absoluteEpisodePattern, formatPattern, episodes);
                        break;

                    case MultiEpisodeStyle.Repeat:
                        var repeatSeparator = absoluteGameFormat.Separator.Trim().IsNullOrWhiteSpace() ? " " : absoluteGameFormat.Separator.Trim();

                        formatPattern = repeatSeparator + absoluteGameFormat.AbsoluteEpisodePattern;
                        absoluteEpisodePattern = FormatAbsoluteNumberTokens(absoluteEpisodePattern, formatPattern, episodes);
                        break;

                    case MultiEpisodeStyle.Scene:
                        formatPattern = "-" + absoluteGameFormat.AbsoluteEpisodePattern;
                        absoluteEpisodePattern = FormatAbsoluteNumberTokens(absoluteEpisodePattern, formatPattern, episodes);
                        break;

                    case MultiEpisodeStyle.Range:
                    case MultiEpisodeStyle.PrefixedRange:
                        formatPattern = "-" + absoluteGameFormat.AbsoluteEpisodePattern;
                        var eps = new List<Game> { episodes.First() };

                        if (episodes.Count > 1)
                        {
                            eps.Add(episodes.Last());
                        }

                        absoluteEpisodePattern = FormatAbsoluteNumberTokens(absoluteEpisodePattern, formatPattern, eps);
                        break;

                        // MultiEpisodeStyle.Extend
                    default:
                        formatPattern = "-" + absoluteGameFormat.AbsoluteEpisodePattern;
                        absoluteEpisodePattern = FormatAbsoluteNumberTokens(absoluteEpisodePattern, formatPattern, episodes);
                        break;
                }

                var token = string.Format("{{Absolute Pattern{0}}}", index++);
                pattern = pattern.Replace(absoluteGameFormat.AbsoluteEpisodePattern, token);
                tokenHandlers[token] = m => absoluteEpisodePattern;
            }

            return pattern;
        }

        private void AddSeasonNumberToken(Dictionary<string, Func<TokenMatch, string>> tokenHandlers, int seasonNumber)
        {
            tokenHandlers["{Season}"] = m => seasonNumber.ToString(m.CustomFormat);
        }

        private void AddSeasonTitleToken(Dictionary<string, Func<TokenMatch, string>> tokenHandlers, string title, int seasonNumber = 1)
        {
            var fallbackRegion = NzbDrone.Core.MetadataSource.Game.GameCatalogProxy.GetRegionFolderName(seasonNumber);

            var regionTitle = title.IsNullOrWhiteSpace() ? fallbackRegion : title;
            var regionCode = NormalizeRegionKey(regionTitle);

            tokenHandlers["{Season Title}"] = m => title.IsNullOrWhiteSpace() ? string.Empty : Truncate(title, m.CustomFormat);
            tokenHandlers["{Season CleanTitle}"] = m => title.IsNullOrWhiteSpace() ? string.Empty : Truncate(CleanTitle(title), m.CustomFormat);
            tokenHandlers["{Region}"] = m => Truncate(regionTitle, m.CustomFormat);
            tokenHandlers["{Region Code}"] = m => Truncate(regionCode, m.CustomFormat);
        }

        private void AddEpisodeTokens(Dictionary<string, Func<TokenMatch, string>> tokenHandlers, List<Game> episodes, Platform series = null)
        {
            var firstEpisode = episodes.First();
            if (!firstEpisode.ReleaseDate.IsNullOrWhiteSpace())
            {
                tokenHandlers["{Air Date}"] = m => firstEpisode.ReleaseDate.Replace('-', ' ');
                var releaseYear = firstEpisode.ReleaseDate.Length >= 4 ? firstEpisode.ReleaseDate.Substring(0, 4) : firstEpisode.ReleaseDate;
                tokenHandlers["{Release Year}"] = m => releaseYear;
            }
            else
            {
                tokenHandlers["{Air Date}"] = m => "Unknown";
                tokenHandlers["{Release Year}"] = m => (series?.Year ?? 0) > 0 ? series.Year.ToString() : "Unknown";
            }

            var variantTags = ExtractVariantTagsFromFinaleType(firstEpisode.FinaleType);
            var finaleVersionParts = variantTags.Where(t => !DiscVariantTagRegex.IsMatch(t)).ToList();
            var parsedRom = Parser.RomParser.ParseRomName(firstEpisode.Title ?? string.Empty);
            var versionTag = finaleVersionParts.Count > 0
                ? string.Join(" ", finaleVersionParts)
                : (!string.IsNullOrWhiteSpace(parsedRom?.Revision)
                    ? $"Rev {parsedRom.Revision}"
                    : (!string.IsNullOrWhiteSpace(parsedRom?.Version) ? $"v{parsedRom.Version}" : string.Empty));
            var discMatch = Regex.Match(firstEpisode.Title ?? string.Empty, @"\b(Disc\s*\d+|Disk\s*\d+|Side\s*[A-B])\b", RegexOptions.IgnoreCase);
            var discTag = discMatch.Success
                ? discMatch.Groups[1].Value
                : (variantTags.FirstOrDefault(t => DiscVariantTagRegex.IsMatch(t)) ?? string.Empty);

            tokenHandlers["{Version}"] = m => Truncate(versionTag, m.CustomFormat);
            tokenHandlers["{Disc}"] = m => Truncate(discTag, m.CustomFormat);
            tokenHandlers["{Game FirstLetter}"] = m => ResolveGameFirstLetter(firstEpisode.Title);
            tokenHandlers["{Language}"] = m => ResolveGameLanguageCode(firstEpisode);
            tokenHandlers["{Dump Tags}"] = m => ResolveDumpTags(firstEpisode.Title);
        }

        private static readonly HashSet<string> DefaultVariantLabels = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Retail (v1.0)",
            "Retail",
            "Standard",
            "v1.0",
            "v1.00",
            "v1.0.0",
            "PRG0",
            "Unknown",
            "Utility",
            "ROM Hack",
            "Hack"
        };

        private static List<string> ExtractVariantTagsFromFinaleType(string finaleType)
        {
            if (string.IsNullOrWhiteSpace(finaleType))
            {
                return new List<string>();
            }

            var result = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var rawPart in finaleType.Split('•', StringSplitOptions.RemoveEmptyEntries))
            {
                var part = rawPart.Trim().Trim('(', ')', ' ');
                if (string.IsNullOrWhiteSpace(part) || DefaultVariantLabels.Contains(part))
                {
                    continue;
                }

                if (RomVariantTagRegex.IsMatch(part) && seen.Add(part))
                {
                    result.Add(part);
                }
            }

            return result;
        }

        private static string ResolveGameFirstLetter(string title)
        {
            var cleaned = (title ?? string.Empty).Trim();
            if (cleaned.StartsWith("The ", StringComparison.OrdinalIgnoreCase))
            {
                cleaned = cleaned.Substring(4).TrimStart();
            }

            foreach (var ch in cleaned)
            {
                if (char.IsLetter(ch))
                {
                    return char.ToUpperInvariant(ch).ToString();
                }

                if (char.IsDigit(ch))
                {
                    return "0-9";
                }
            }

            return "#";
        }

        private static string ResolveGameLanguageCode(Game episode)
        {
            var title = episode?.Title ?? string.Empty;
            var langMatch = Regex.Match(title, @"\((En|Ja|Fr|De|Es|It|Pt|Nl|Sv|No|Da|Fi|Ko|Zh)\)", RegexOptions.IgnoreCase);
            if (langMatch.Success)
            {
                return langMatch.Groups[1].Value.ToLowerInvariant();
            }

            if (episode?.RegionNumber == 3 || title.Contains("(Japan", StringComparison.OrdinalIgnoreCase))
            {
                return "ja";
            }

            return "en";
        }

        private static string ResolveDumpTags(string title)
        {
            var matches = Regex.Matches(title ?? string.Empty, @"\[[^\]]+\]");
            if (matches.Count > 0)
            {
                return string.Join(" ", matches.Select(m => m.Value));
            }

            return "[!]";
        }

        private void AddEpisodeTitlePlaceholderTokens(Dictionary<string, Func<TokenMatch, string>> tokenHandlers)
        {
            tokenHandlers["{Episode Title}"] = m => null;
            tokenHandlers["{Episode CleanTitle}"] = m => null;
            tokenHandlers["{Game Title}"] = m => null;
            tokenHandlers["{Game CleanTitle}"] = m => null;
            tokenHandlers["{Game Folder}"] = m => null;
        }

        private void AddEpisodeTitleTokens(Dictionary<string, Func<TokenMatch, string>> tokenHandlers, List<Game> episodes, int maxLength, bool isFolderComponent = false)
        {
            tokenHandlers["{Episode Title}"] = m => GetEpisodeTitle(GetEpisodeTitles(episodes), "+", maxLength, m.CustomFormat);
            tokenHandlers["{Episode CleanTitle}"] = m => GetEpisodeTitle(GetEpisodeTitles(episodes).Select(CleanTitle).ToList(), "and", maxLength, m.CustomFormat);
            tokenHandlers["{Game Title}"] = m => isFolderComponent
                ? ResolveDiscGameFolder(GetEpisodeTitle(GetEpisodeTitles(episodes), "+", maxLength, m.CustomFormat))
                : GetEpisodeTitle(GetEpisodeTitles(episodes), "+", maxLength, m.CustomFormat);
            tokenHandlers["{Game CleanTitle}"] = m => isFolderComponent
                ? ResolveDiscGameFolder(GetEpisodeTitle(GetEpisodeTitles(episodes).Select(CleanTitle).ToList(), "and", maxLength, m.CustomFormat))
                : GetEpisodeTitle(GetEpisodeTitles(episodes).Select(CleanTitle).ToList(), "and", maxLength, m.CustomFormat);
            tokenHandlers["{Game Folder}"] = m => ResolveDiscGameFolder(GetEpisodeTitle(GetEpisodeTitles(episodes), "+", maxLength, m.CustomFormat));
        }

        private void AddEpisodeFileTokens(Dictionary<string, Func<TokenMatch, string>> tokenHandlers, RomFile episodeFile, bool useCurrentFilenameAsFallback)
        {
            tokenHandlers["{Original Title}"] = m => GetOriginalTitle(episodeFile, useCurrentFilenameAsFallback);
            tokenHandlers["{Original Filename}"] = m => GetOriginalFileName(episodeFile, useCurrentFilenameAsFallback);
            tokenHandlers["{Release Group}"] = m => episodeFile.ReleaseGroup.IsNullOrWhiteSpace() ? m.DefaultValue(string.Empty) : Truncate(episodeFile.ReleaseGroup, m.CustomFormat);
            tokenHandlers["{Release Hash}"] = m => episodeFile.ReleaseHash ?? string.Empty;
        }

        private void AddQualityTokens(Dictionary<string, Func<TokenMatch, string>> tokenHandlers, Platform series, RomFile episodeFile)
        {
            if (episodeFile?.Quality == null || _qualityDefinitionService == null)
            {
                tokenHandlers["{Quality Full}"] = m => string.Empty;
                tokenHandlers["{Quality Title}"] = m => string.Empty;
                tokenHandlers["{Quality Proper}"] = m => string.Empty;
                tokenHandlers["{Quality Real}"] = m => string.Empty;
                return;
            }

            var qualityTitle = _qualityDefinitionService.Get(episodeFile.Quality.Quality).Title;
            var qualityProper = GetQualityProper(series, episodeFile.Quality);
            var qualityReal = GetQualityReal(series, episodeFile.Quality);

            tokenHandlers["{Quality Full}"] = m => string.Format("{0} {1} {2}", qualityTitle, qualityProper, qualityReal);
            tokenHandlers["{Quality Title}"] = m => qualityTitle;
            tokenHandlers["{Quality Proper}"] = m => qualityProper;
            tokenHandlers["{Quality Real}"] = m => qualityReal;
        }

        private static readonly IReadOnlyDictionary<string, int> MinimumMediaInfoSchemaRevisions =
            new Dictionary<string, int>(FileNameBuilderTokenEqualityComparer.Instance)
        {
            { MediaInfoVideoDynamicRangeToken, 5 },
            { MediaInfoVideoDynamicRangeTypeToken, 11 }
        };

        private void AddMediaInfoTokens(Dictionary<string, Func<TokenMatch, string>> tokenHandlers, RomFile episodeFile)
        {
            if (episodeFile.MediaInfo == null)
            {
                _logger.Trace("Media info is unavailable for {0}", episodeFile);

                return;
            }

            var sceneName = episodeFile.GetSceneOrFileName();

            var videoCodec = MediaInfoFormatter.FormatVideoCodec(episodeFile.MediaInfo, sceneName);
            var audioCodec = MediaInfoFormatter.FormatAudioCodec(episodeFile.MediaInfo.PrimaryAudioStream, sceneName);
            var audioChannels = MediaInfoFormatter.FormatAudioChannels(episodeFile.MediaInfo.PrimaryAudioStream);
            var audioLanguages = episodeFile.MediaInfo.AudioStreams?.Select(l => l.Language).ToList() ?? [];
            var subtitles = episodeFile.MediaInfo.SubtitleStreams?.Select(l => l.Language).ToList() ?? [];

            var videoBitDepth = episodeFile.MediaInfo.VideoBitDepth > 0 ? episodeFile.MediaInfo.VideoBitDepth.ToString() : 8.ToString();
            var audioChannelsFormatted = audioChannels > 0 ?
                                audioChannels.ToString("F1", CultureInfo.InvariantCulture) :
                                string.Empty;

            tokenHandlers["{MediaInfo Video}"] = m => videoCodec;
            tokenHandlers["{MediaInfo VideoCodec}"] = m => videoCodec;
            tokenHandlers["{MediaInfo VideoBitDepth}"] = m => videoBitDepth;

            tokenHandlers["{MediaInfo Audio}"] = m => audioCodec;
            tokenHandlers["{MediaInfo AudioCodec}"] = m => audioCodec;
            tokenHandlers["{MediaInfo AudioChannels}"] = m => audioChannelsFormatted;
            tokenHandlers["{MediaInfo AudioLanguages}"] = m => GetLanguagesToken(audioLanguages, m.CustomFormat, true, true);
            tokenHandlers["{MediaInfo AudioLanguagesAll}"] = m => GetLanguagesToken(audioLanguages, m.CustomFormat, false, true);

            tokenHandlers["{MediaInfo SubtitleLanguages}"] = m => GetLanguagesToken(subtitles, m.CustomFormat, false, true);
            tokenHandlers["{MediaInfo SubtitleLanguagesAll}"] = m => GetLanguagesToken(subtitles, m.CustomFormat, false, true);

            tokenHandlers["{MediaInfo Simple}"] = m => $"{videoCodec} {audioCodec}";

            tokenHandlers["{MediaInfo Full}"] = m => $"{videoCodec} {audioCodec}{GetLanguagesToken(audioLanguages, m.CustomFormat, true, true)} {GetLanguagesToken(subtitles, m.CustomFormat, false, true)}";

            tokenHandlers[MediaInfoVideoDynamicRangeToken] =
                m => MediaInfoFormatter.FormatVideoDynamicRange(episodeFile.MediaInfo);
            tokenHandlers[MediaInfoVideoDynamicRangeTypeToken] =
                m => MediaInfoFormatter.FormatVideoDynamicRangeType(episodeFile.MediaInfo);
        }

        private void AddCustomFormats(Dictionary<string, Func<TokenMatch, string>> tokenHandlers, Platform series, RomFile episodeFile, List<CustomFormat> customFormats = null)
        {
            if (customFormats == null)
            {
                episodeFile.Platform = series;
                customFormats = _formatCalculator.ParseCustomFormat(episodeFile, series);
            }

            tokenHandlers["{Custom Formats}"] = m => GetCustomFormatsToken(customFormats, m.CustomFormat);
            tokenHandlers["{Custom Format}"] = m =>
            {
                if (m.CustomFormat.IsNullOrWhiteSpace())
                {
                    return string.Empty;
                }

                return customFormats.FirstOrDefault(x => x.IncludeCustomFormatWhenRenaming && x.Name == m.CustomFormat)?.ToString() ?? string.Empty;
            };
        }

        private void AddIdTokens(Dictionary<string, Func<TokenMatch, string>> tokenHandlers, Platform series)
        {
            tokenHandlers["{ImdbId}"] = m => string.Empty;
            tokenHandlers["{TvdbId}"] = m => series.CatalogId.ToString();
            tokenHandlers["{TvMazeId}"] = m => string.Empty;
            tokenHandlers["{TmdbId}"] = m => string.Empty;
        }

        private string GetCustomFormatsToken(List<CustomFormat> customFormats, string filter)
        {
            var tokens = customFormats.Where(x => x.IncludeCustomFormatWhenRenaming).ToList();

            var filteredTokens = tokens;

            if (filter.IsNotNullOrWhiteSpace())
            {
                if (filter.StartsWith("-"))
                {
                    var splitFilter = filter.Substring(1).Split(',');
                    filteredTokens = tokens.Where(c => !splitFilter.Contains(c.Name)).ToList();
                }
                else
                {
                    var splitFilter = filter.Split(',');
                    filteredTokens = tokens.Where(c => splitFilter.Contains(c.Name)).ToList();
                }
            }

            return string.Join(" ", filteredTokens);
        }

        private string GetLanguagesToken(List<string> mediaInfoLanguages, string filter, bool skipEnglishOnly, bool quoted)
        {
            var tokens = new List<string>();
            foreach (var item in mediaInfoLanguages)
            {
                if (!string.IsNullOrWhiteSpace(item) && item != "und")
                {
                    tokens.Add(item.Trim());
                }
            }

            for (var i = 0; i < tokens.Count; i++)
            {
                try
                {
                    var token = tokens[i].ToLowerInvariant();
                    if (Iso639BTMap.TryGetValue(token, out var mapped))
                    {
                        token = mapped;
                    }

                    var cultureInfo = new CultureInfo(token);
                    tokens[i] = cultureInfo.TwoLetterISOLanguageName.ToUpper();
                }
                catch
                {
                }
            }

            tokens = tokens.Distinct().ToList();

            var filteredTokens = tokens;

            // Exclude or filter
            if (filter.IsNotNullOrWhiteSpace())
            {
                if (filter.StartsWith("-"))
                {
                    filteredTokens = tokens.Except(filter.Split('-')).ToList();
                }
                else
                {
                    filteredTokens = filter.Split('+').Intersect(tokens).ToList();
                }
            }

            // Replace with wildcard (maybe too limited)
            if (filter.IsNotNullOrWhiteSpace() && filter.EndsWith("+") && filteredTokens.Count != tokens.Count)
            {
                filteredTokens.Add("--");
            }

            if (skipEnglishOnly && filteredTokens.Count == 1 && filteredTokens.First() == "EN")
            {
                return string.Empty;
            }

            var response = string.Join("+", filteredTokens);

            if (quoted && response.IsNotNullOrWhiteSpace())
            {
                return $"[{response}]";
            }
            else
            {
                return response;
            }
        }

        private void UpdateMediaInfoIfNeeded(string pattern, RomFile episodeFile, Platform series)
        {
            if (series.Path.IsNullOrWhiteSpace())
            {
                return;
            }

            var schemaRevision = episodeFile.MediaInfo != null ? episodeFile.MediaInfo.SchemaRevision : 0;
            var matches = TitleRegex.Matches(pattern);

            var shouldUpdateMediaInfo = matches.Cast<Match>()
                .Select(m => MinimumMediaInfoSchemaRevisions.GetValueOrDefault(m.Value, -1))
                .Any(r => schemaRevision < r);

            if (shouldUpdateMediaInfo)
            {
                _mediaInfoUpdater.Update(episodeFile, series);
            }
        }

        private string ReplaceTokens(string pattern, Dictionary<string, Func<TokenMatch, string>> tokenHandlers, NamingConfig namingConfig, bool escape = false)
        {
            return TitleRegex.Replace(pattern, match => ReplaceToken(match, tokenHandlers, namingConfig, escape));
        }

        private string ReplaceToken(Match match, Dictionary<string, Func<TokenMatch, string>> tokenHandlers, NamingConfig namingConfig, bool escape)
        {
            if (match.Groups["escaped"].Success)
            {
                if (escape)
                {
                    return match.Value;
                }
                else if (match.Value == "{{")
                {
                    return "{";
                }
                else if (match.Value == "}}")
                {
                    return "}";
                }
            }

            var tokenMatch = new TokenMatch
            {
                RegexMatch = match,
                Prefix = match.Groups["prefix"].Value,
                Separator = match.Groups["separator"].Value,
                Suffix = match.Groups["suffix"].Value,
                Token = match.Groups["token"].Value,
                CustomFormat = match.Groups["customFormat"].Value
            };

            if (tokenMatch.CustomFormat.IsNullOrWhiteSpace())
            {
                tokenMatch.CustomFormat = null;
            }

            var tokenHandler = tokenHandlers.GetValueOrDefault(tokenMatch.Token, m => string.Empty);

            var replacementText = tokenHandler(tokenMatch);

            if (replacementText == null)
            {
                // Preserve original token if handler returned null
                return match.Value;
            }

            replacementText = replacementText.Trim();

            if (tokenMatch.Token.All(t => !char.IsLetter(t) || char.IsLower(t)))
            {
                replacementText = replacementText.ToLower();
            }
            else if (tokenMatch.Token.All(t => !char.IsLetter(t) || char.IsUpper(t)))
            {
                replacementText = replacementText.ToUpper();
            }

            if (!tokenMatch.Separator.IsNullOrWhiteSpace())
            {
                replacementText = replacementText.Replace(" ", tokenMatch.Separator);
            }

            replacementText = CleanFileName(replacementText, namingConfig);

            if (!replacementText.IsNullOrWhiteSpace())
            {
                replacementText = tokenMatch.Prefix + replacementText + tokenMatch.Suffix;
            }

            if (escape)
            {
                replacementText = replacementText.Replace("{", "{{").Replace("}", "}}");
            }

            return replacementText;
        }

        private string FormatNumberTokens(string basePattern, string formatPattern, List<Game> episodes)
        {
            var pattern = string.Empty;

            for (var i = 0; i < episodes.Count; i++)
            {
                var patternToReplace = i == 0 ? basePattern : formatPattern;

                pattern += EpisodeRegex.Replace(patternToReplace, match => ReplaceNumberToken(match.Groups["episode"].Value, episodes[i].GameNumber));
            }

            return ReplaceSeasonTokens(pattern, episodes.First().RegionNumber);
        }

        private string FormatAbsoluteNumberTokens(string basePattern, string formatPattern, List<Game> episodes)
        {
            var pattern = string.Empty;

            for (var i = 0; i < episodes.Count; i++)
            {
                var patternToReplace = i == 0 ? basePattern : formatPattern;

                pattern += AbsoluteEpisodeRegex.Replace(patternToReplace, match => ReplaceNumberToken(match.Groups["absolute"].Value, episodes[i].AbsoluteGameNumber.Value));
            }

            return ReplaceSeasonTokens(pattern, episodes.First().RegionNumber);
        }

        private string FormatRangeNumberTokens(string seasonEpisodePattern, string formatPattern, List<Game> episodes)
        {
            var eps = new List<Game> { episodes.First() };

            if (episodes.Count > 1)
            {
                eps.Add(episodes.Last());
            }

            return FormatNumberTokens(seasonEpisodePattern, formatPattern, eps);
        }

        private string ReplaceSeasonTokens(string pattern, int seasonNumber)
        {
            return SeasonRegex.Replace(pattern, match => ReplaceNumberToken(match.Groups["season"].Value, seasonNumber));
        }

        private string ReplaceNumberToken(string token, int value)
        {
            var split = token.Trim('{', '}').Split(':');
            if (split.Length == 1)
            {
                return value.ToString("0");
            }

            return value.ToString(split[1]);
        }

        private GameFormat[] GetGameFormat(string pattern)
        {
            return _episodeFormatCache.Get(pattern, () => SeasonEpisodePatternRegex.Matches(pattern).OfType<Match>()
                .Select(match => new GameFormat
                {
                    EpisodeSeparator = match.Groups["episodeSeparator"].Value,
                    Separator = match.Groups["separator"].Value,
                    EpisodePattern = match.Groups["episode"].Value,
                    SeasonEpisodePattern = match.Groups["seasonEpisode"].Value,
                }).ToArray());
        }

        private AbsoluteGameFormat[] GetAbsoluteFormat(string pattern)
        {
            return _absoluteGameFormatCache.Get(pattern, () => AbsoluteEpisodePatternRegex.Matches(pattern).OfType<Match>()
                .Select(match => new AbsoluteGameFormat
                {
                    Separator = match.Groups["separator"].Value.IsNotNullOrWhiteSpace() ? match.Groups["separator"].Value : "-",
                    AbsoluteEpisodePattern = match.Groups["absolute"].Value
                }).ToArray());
        }

        private bool GetPatternHasEpisodeIdentifier(string pattern)
        {
            return _patternHasEpisodeIdentifierCache.Get(pattern, () =>
            {
                if (SeasonEpisodePatternRegex.IsMatch(pattern))
                {
                    return true;
                }

                if (AbsoluteEpisodePatternRegex.IsMatch(pattern))
                {
                    return true;
                }

                if (AirDateRegex.IsMatch(pattern))
                {
                    return true;
                }

                return false;
            });
        }

        private List<string> GetEpisodeTitles(List<Game> episodes)
        {
            if (episodes.Count == 1)
            {
                return new List<string>
                       {
                           episodes.First().Title.TrimEnd(EpisodeTitleTrimCharacters)
                       };
            }

            var titles = episodes.Select(c => c.Title.TrimEnd(EpisodeTitleTrimCharacters))
                                 .Select(CleanupEpisodeTitle)
                                 .Distinct()
                                 .ToList();

            if (titles.All(t => t.IsNullOrWhiteSpace()))
            {
                titles = episodes.Select(c => c.Title.TrimEnd(EpisodeTitleTrimCharacters))
                                 .Distinct()
                                 .ToList();
            }

            return titles;
        }

        private string GetEpisodeTitle(List<string> titles, string separator, int maxLength, string formatter)
        {
            var maxFormatterLength = GetMaxLengthFromFormatter(formatter);

            if (maxFormatterLength > 0)
            {
                maxLength = Math.Min(maxLength, maxFormatterLength);
            }

            separator = $" {separator.Trim()} ";

            var joined = string.Join(separator, titles);

            if (joined.GetByteCount() <= maxLength)
            {
                return joined;
            }

            var firstTitle = titles.First();
            var firstTitleLength = firstTitle.GetByteCount();

            if (titles.Count >= 2)
            {
                var lastTitle = titles.Last();
                var lastTitleLength = lastTitle.GetByteCount();
                if (firstTitleLength + lastTitleLength + 3 <= maxLength)
                {
                    return $"{firstTitle.TrimEnd(' ', '.')}{{ellipsis}}{lastTitle}";
                }
            }

            if (titles.Count > 1 && firstTitleLength + 3 <= maxLength)
            {
                return $"{firstTitle.TrimEnd(' ', '.')}{{ellipsis}}";
            }

            if (titles.Count == 1 && firstTitleLength <= maxLength)
            {
                return firstTitle;
            }

            return $"{firstTitle.Truncate(maxLength - 3).TrimEnd(' ', '.')}{{ellipsis}}";
        }

        private string CleanupEpisodeTitle(string title)
        {
            // this will remove (1),(2) from the end of multi part episodes.
            return MultiPartCleanupRegex.Replace(title, string.Empty).Trim();
        }

        private string GetQualityProper(Platform series, QualityModel quality)
        {
            if (quality.Revision.Version > 1)
            {
                if (series.SeriesType == SeriesTypes.Anime)
                {
                    return "v" + quality.Revision.Version;
                }

                return "Proper";
            }

            return string.Empty;
        }

        private string GetQualityReal(Platform series, QualityModel quality)
        {
            if (quality.Revision.Real > 0)
            {
                return "REAL";
            }

            return string.Empty;
        }

        private string GetOriginalTitle(RomFile episodeFile, bool useCurrentFilenameAsFallback)
        {
            if (episodeFile.SceneName.IsNullOrWhiteSpace())
            {
                return CleanFileName(GetOriginalFileName(episodeFile, useCurrentFilenameAsFallback));
            }

            return CleanFileName(episodeFile.SceneName);
        }

        private string GetOriginalFileName(RomFile episodeFile, bool useCurrentFilenameAsFallback)
        {
            if (!useCurrentFilenameAsFallback)
            {
                return string.Empty;
            }

            if (episodeFile.RelativePath.IsNullOrWhiteSpace())
            {
                return Path.GetFileNameWithoutExtension(episodeFile.Path);
            }

            return Path.GetFileNameWithoutExtension(episodeFile.RelativePath);
        }

        private int GetLengthWithoutEpisodeTitle(string pattern, NamingConfig namingConfig)
        {
            var tokenHandlers = new Dictionary<string, Func<TokenMatch, string>>(FileNameBuilderTokenEqualityComparer.Instance);
            tokenHandlers["{Episode Title}"] = m => string.Empty;
            tokenHandlers["{Episode CleanTitle}"] = m => string.Empty;
            tokenHandlers["{Game Title}"] = m => string.Empty;
            tokenHandlers["{Game CleanTitle}"] = m => string.Empty;
            tokenHandlers["{ellipsis}"] = m => "...";

            var result = ReplaceTokens(pattern, tokenHandlers, namingConfig);

            return result.GetByteCount();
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
                    ext == ".xiso" || ext == ".m3u")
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

            var seriesTitle = (series?.Title ?? string.Empty).Trim().ToLowerInvariant();
            if (seriesTitle.Contains("playstation") || seriesTitle.Contains("saturn") ||
                seriesTitle.Contains("dreamcast") || seriesTitle.Contains("sega cd") ||
                seriesTitle.Contains("mega cd") || seriesTitle.Contains("gamecube") ||
                seriesTitle.Contains("turbografx-cd") || seriesTitle.Contains("pc engine cd") ||
                seriesTitle.Contains("jaguar cd") || seriesTitle.Contains("xbox") ||
                seriesTitle.Contains("3do") || seriesTitle.Contains("pc-fx"))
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

    internal sealed class TokenMatch
    {
        public Match RegexMatch { get; set; }
        public string Prefix { get; set; }
        public string Separator { get; set; }
        public string Suffix { get; set; }
        public string Token { get; set; }
        public string CustomFormat { get; set; }

        public string DefaultValue(string defaultValue)
        {
            if (string.IsNullOrEmpty(Prefix) && string.IsNullOrEmpty(Suffix))
            {
                return defaultValue;
            }
            else
            {
                return string.Empty;
            }
        }
    }

    public enum MultiEpisodeStyle
    {
        Extend = 0,
        Duplicate = 1,
        Repeat = 2,
        Scene = 3,
        Range = 4,
        PrefixedRange = 5
    }

    public enum ColonReplacementFormat
    {
        Delete = 0,
        Dash = 1,
        SpaceDash = 2,
        SpaceDashSpace = 3,
        Smart = 4,
        Custom = 5
    }
}
