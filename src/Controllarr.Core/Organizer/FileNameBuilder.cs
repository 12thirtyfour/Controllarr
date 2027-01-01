using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Controllarr.Common.Cache;
using Controllarr.Common.Disk;
using Controllarr.Common.Extensions;
using Controllarr.Core.Games;
using Controllarr.Core.MediaFiles;
using Controllarr.Core.Parser.Model;
using Controllarr.Core.Platforms;
using Controllarr.Core.Qualities;
using NLog;

namespace Controllarr.Core.Organizer
{
    public interface IBuildFileNames
    {
        string BuildFileName(List<Game> episodes, Platform series, RomFile romFile, string extension = "", NamingConfig namingConfig = null);
        string BuildFilePath(List<Game> episodes, Platform series, RomFile romFile, string extension, NamingConfig namingConfig = null);
        string BuildSeasonPath(Platform series, int regionNumber);
        string GetSeriesFolder(Platform series, NamingConfig namingConfig = null);
        string GetSeriesFolder(Platform series, string title, NamingConfig namingConfig = null);
        string BuildPlatformRegionPath(string rootFolder, string platformNameOrSlug, string region = "US");
        string BuildRomFileName(ParsedRomInfo romInfo, string platformNameOrSlug = null, RomNamingPreset preset = RomNamingPreset.NoIntroStandard, string customFormat = null);
        string GetAlphabeticalBucket(string title);
        string GetRegionFolder(Platform series, int regionNumber, NamingConfig namingConfig = null);
        bool RequiresEpisodeTitle(Platform series, List<Game> episodes);
        bool RequiresAbsoluteEpisodeNumber();
    }

    public partial class FileNameBuilder : IBuildFileNames
    {
        private readonly INamingConfigService _namingConfigService;
        private readonly IQualityDefinitionService _qualityDefinitionService;
        private readonly ICached<GameFormat[]> _gameFormatCache;
        private readonly ICached<AbsoluteGameFormat[]> _absoluteGameFormatCache;
        private readonly ICached<bool> _requiresGameTitleCache;
        private readonly ICached<bool> _requiresAbsoluteGameNumberCache;
        private readonly ICached<bool> _patternHasGameIdentifierCache;
        private readonly IPlatformCatalogService _platformCatalogService;
        private readonly Logger _logger;

        private static readonly Regex TitleRegex = new Regex(@"(?<escaped>\{\{|\}\})|\{(?<prefix>[- ._\[(]*)(?<token>(?:[a-z0-9]+)(?:(?<separator>[- ._]+)(?:[a-z0-9]+))?)(?::(?<customFormat>[ ,a-z0-9+-]+(?<![- ])))?(?<suffix>[- ._)\]]*)\}",
                                                             RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        public static readonly Regex EpisodeRegex = new Regex(@"(?<episode>\{episode(?:\:0+)?})",
                                                               RegexOptions.Compiled | RegexOptions.IgnoreCase);

        public static readonly Regex SeasonRegex = new Regex(@"(?<season>\{season(?:\:0+)?})",
                                                              RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Regex AbsoluteGameRegex = new Regex(@"(?<absolute>\{absolute(?:\:0+)?})",
                                                               RegexOptions.Compiled | RegexOptions.IgnoreCase);

        public static readonly Regex SeasonEpisodePatternRegex = new Regex(@"(?<separator>(?<=})[- ._]+?)?(?<seasonEpisode>s?{season(?:\:0+)?}(?<episodeSeparator>[- ._]?[ex])(?<episode>{episode(?:\:0+)?}))(?<separator>[- ._]+?(?={))?",
                                                                            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        public static readonly Regex AbsoluteEpisodePatternRegex = new Regex(@"(?<separator>(?<=})[- ._]+?)?(?<absolute>{absolute(?:\:0+)?})(?<separator>[- ._]+?(?={))?",
                                                                    RegexOptions.Compiled | RegexOptions.IgnoreCase);

        public static readonly Regex ReleaseDateRegex = new Regex(@"\{Release(\s|\W|_)Date\}", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        public static readonly Regex SeriesTitleRegex = new Regex(@"(?<token>\{(?:(?:Series)(?<separator>[- ._])(Clean)?Title(The)?(Without)?(Year)?|Platform(?:[- ._]Short)?|Manufacturer)(?::(?<customFormat>[0-9-]+))?\})",
                                                                            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Regex FileNameCleanupRegex = new Regex(@"([- ._])(\1)+", RegexOptions.Compiled);
        private static readonly Regex TrimSeparatorsRegex = new Regex(@"[- ._]+$", RegexOptions.Compiled);

        private static readonly Regex ScenifyRemoveChars = new Regex(@"(?<=\s)(,|<|>|\/|\\|;|:|'|""|\||`|’|~|!|\?|@|$|%|^|\*|-|_|=){1}(?=\s)|('|`|’|:|\?|,)(?=(?:(?:s|m|t|ve|ll|d|re)\s)|\s|$)|(\(|\)|\[|\]|\{|\})", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex ScenifyReplaceChars = new Regex(@"[\/]", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        // TODO: Support Written numbers (One, Two, etc) and Roman Numerals (I, II, III etc)
        private static readonly Regex MultiPartCleanupRegex = new Regex(@"(?:\:?\s?(?:\(\d+\)|(Part|Pt\.?)\s?\d+))$", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly char[] GameTitleTrimCharacters = new[] { ' ', '.', '?' };

        private static readonly Regex TitlePrefixRegex = new Regex(@"^(The|An|A) (.*?)((?: *\([^)]+\))*)$", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Regex YearRegex = new Regex(@"\(\d{4}\)$", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Regex ReservedDeviceNamesRegex = new Regex(@"^(?:aux|com[1-9]|con|lpt[1-9]|nul|prn)\.", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Regex RomVariantTagRegex = new Regex(
            @"^(?:Proto(?:type)?(?:\s*\d+)?|Beta(?:\s*\d+)?|Alpha(?:\s*\d+)?|Demo(?:\s*\d+)?|Sample(?:\s*\d+)?|Preview(?:\s*\d+)?|Pre-?release(?:\s*\d+)?|Kiosk(?:\s*\d+)?|Promo(?:\s*\d+)?|Trial(?:\s*\d+)?|Debug(?:\s*\d+)?|Competition(?:\s*\d+)?|WIP(?:\s*\d+)?|Rev\.?\s*[A-Z0-9.]+|v\d+(?:\.\d+)*[a-z]?|PRG\d+|Alt(?:\s*\d+)?|Disc\s*[A-Z0-9]+|Disk\s*[A-Z0-9]+|Side\s*[A-Z0-9]+|Issue\s*#?\d+.*|Update(?:\s+v?\d+.*)?|Title\s+Update.*|TU\s*#?\d+.*|DLC(?:\s+.*)?|Encrypted|Decrypted|Virtual\s+Console|Re-Release|Unl|Unlicensed|Aftermarket|Homebrew|Pirate|PAL|NTSC|\d{4}-\d{2}(?:-\d{2})?|.*\b(?:Hack|Translation|Patched|Patch|Fix|Mode|Mod|Edition|Remix|Improvement|Colorization|Uncensored|Redux|Restored|Plus)\b.*|T-[A-Z]{2}\b.*)$",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Regex DiscVariantTagRegex = new Regex(
            @"^(?:Disc\s*[A-Z0-9]+|Disk\s*[A-Z0-9]+|Side\s*[A-Z0-9]+)$",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Regex RevisionVariantTagRegex = new Regex(
            @"^(?:Rev\s*[A-Za-z0-9.]+|v\d+(?:\.\d+)*|Alt(?:\s*\d+)?|PRG\s*\d+)$",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Regex ParenTagRegex = new Regex(
            @"\(([^()]+)\)",
            RegexOptions.Compiled);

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
                               IPlatformCatalogService platformCatalogService,
                               Logger logger)
        {
            _namingConfigService = namingConfigService;
            _qualityDefinitionService = qualityDefinitionService;
            _gameFormatCache = cacheManager.GetCache<GameFormat[]>(GetType(), "episodeFormat");
            _absoluteGameFormatCache = cacheManager.GetCache<AbsoluteGameFormat[]>(GetType(), "absoluteGameFormat");
            _requiresGameTitleCache = cacheManager.GetCache<bool>(GetType(), "requiresEpisodeTitle");
            _requiresAbsoluteGameNumberCache = cacheManager.GetCache<bool>(GetType(), "requiresAbsoluteEpisodeNumber");
            _patternHasGameIdentifierCache = cacheManager.GetCache<bool>(GetType(), "patternHasEpisodeIdentifier");
            _platformCatalogService = platformCatalogService;
            _logger = logger;
        }

        private string BuildFileName(List<Game> games, Platform platform, RomFile romFile, string extension, int maxPath, NamingConfig namingConfig = null)
        {
            if (namingConfig == null)
            {
                namingConfig = _namingConfigService.GetConfig();
            }

            if (!namingConfig.RenameEpisodes)
            {
                return GetOriginalTitle(romFile, true) + extension;
            }

            if (namingConfig.StandardGameFormat.IsNullOrWhiteSpace() && platform.SeriesType == SeriesTypes.Standard)
            {
                throw new NamingFormatException("Standard episode format cannot be empty");
            }

            if (namingConfig.DailyGameFormat.IsNullOrWhiteSpace() && platform.SeriesType == SeriesTypes.Daily)
            {
                throw new NamingFormatException("Daily episode format cannot be empty");
            }

            if (namingConfig.AnimeGameFormat.IsNullOrWhiteSpace() && platform.SeriesType == SeriesTypes.Anime)
            {
                throw new NamingFormatException("Anime episode format cannot be empty");
            }

            var pattern = namingConfig.StandardGameFormat;

            games = games.OrderBy(g => g.RegionNumber).ThenBy(g => g.GameNumber).ToList();

            if (platform.SeriesType == SeriesTypes.Daily && games.First().RegionNumber > 0)
            {
                pattern = namingConfig.DailyGameFormat;
            }

            if (platform.SeriesType == SeriesTypes.Anime &&
                (games.All(g => g.AbsoluteGameNumber.HasValue) ||
                !RequiresAbsoluteEpisodeNumber()))
            {
                pattern = namingConfig.AnimeGameFormat;
            }
            else if (platform.SeriesType == SeriesTypes.Standard &&
                     IsDiscBasedGame(platform, extension, games.FirstOrDefault()?.Title) &&
                     !namingConfig.DailyGameFormat.IsNullOrWhiteSpace() &&
                     !ReleaseDateRegex.IsMatch(namingConfig.DailyGameFormat))
            {
                pattern = namingConfig.DailyGameFormat;
            }

            var splitPatterns = pattern.Split(new char[] { '\\', '/' }, StringSplitOptions.RemoveEmptyEntries);
            var components = new List<string>();

            for (var i = 0; i < splitPatterns.Length; i++)
            {
                var splitPattern = splitPatterns[i];
                var tokenHandlers = new Dictionary<string, Func<TokenMatch, string>>(FileNameBuilderTokenEqualityComparer.Instance);
                var patternHasGameIdentifier = GetPatternHasGameIdentifier(splitPattern);

                splitPattern = AddRegionGameNumberingTokens(splitPattern, tokenHandlers, games, namingConfig);
                splitPattern = AddAbsoluteNumberingTokens(splitPattern, tokenHandlers, platform, games, namingConfig);
                splitPattern = splitPattern.Replace("...", "{{ellipsis}}");

                AddPlatformTokens(tokenHandlers, platform, platform.Title);
                AddIdTokens(tokenHandlers, platform);
                AddRegionTitleToken(tokenHandlers, platform.Seasons?.FirstOrDefault(r => r.RegionNumber == games.First().RegionNumber)?.Title, games.First().RegionNumber);
                AddGameTokens(tokenHandlers, games, platform);
                AddGameTitlePlaceholderTokens(tokenHandlers);
                AddRomFileTokens(tokenHandlers, romFile, !patternHasGameIdentifier || romFile.Id == 0);
                AddQualityTokens(tokenHandlers, platform, romFile);

                var component = ReplaceTokens(splitPattern, tokenHandlers, namingConfig, true).Trim();
                var maxPathSegmentLength = Math.Min(LongPathSupport.MaxFileNameLength, maxPath);
                if (i == splitPatterns.Length - 1)
                {
                    maxPathSegmentLength -= extension.GetByteCount();
                }

                var maxGameTitleLength = maxPathSegmentLength - GetLengthWithoutGameTitle(component, namingConfig);
                var isFolderComponent = i < splitPatterns.Length - 1;

                AddGameTitleTokens(tokenHandlers, games, maxGameTitleLength, isFolderComponent);
                component = ReplaceTokens(component, tokenHandlers, namingConfig).Trim();

                if (!isFolderComponent && games.Count == 1 && GameTitleTokenRegex.IsMatch(splitPattern))
                {
                    var variantTags = ResolveEffectiveVariantTags(games[0].FinaleType, romFile);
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

        public string BuildFileName(List<Game> episodes, Platform series, RomFile romFile, string extension = "", NamingConfig namingConfig = null)
        {
            return BuildFileName(episodes, series, romFile, extension, LongPathSupport.MaxFilePathLength, namingConfig);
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

            if (series.SeriesType == SeriesTypes.Anime && episodes.All(g => g.AbsoluteGameNumber.HasValue))
            {
                pattern = namingConfig.AnimeGameFormat;
            }

            return _requiresGameTitleCache.Get(pattern, () =>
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

            return _requiresAbsoluteGameNumberCache.Get(pattern, () =>
            {
                var matches = AbsoluteGameRegex.Matches(pattern);

                return matches.Count > 0;
            });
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
