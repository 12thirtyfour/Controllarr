using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Controllarr.Common.Extensions;
using Controllarr.Core.Games;
using Controllarr.Core.MediaFiles;
using Controllarr.Core.Platforms;
using Controllarr.Core.Qualities;

namespace Controllarr.Core.Organizer
{
    public partial class FileNameBuilder
    {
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

        private void AddPlatformTokens(Dictionary<string, Func<TokenMatch, string>> tokenHandlers, Platform platform, string title)
        {
            PlatformDefinition matchedPlatform = null;
            if (_platformCatalogService != null && !string.IsNullOrWhiteSpace(title))
            {
                var allPlatforms = _platformCatalogService.GetAll() ?? new List<PlatformDefinition>();
                matchedPlatform = allPlatforms.FirstOrDefault(p =>
                    p != null &&
                    ((p.Name != null && p.Name.Equals(title, StringComparison.OrdinalIgnoreCase)) ||
                     (p.Slug != null && p.Slug.Equals(title, StringComparison.OrdinalIgnoreCase)) ||
                     (platform?.TitleSlug != null && p.Slug != null && p.Slug.Equals(platform.TitleSlug, StringComparison.OrdinalIgnoreCase))));
            }

            var platformTitle = matchedPlatform != null
                ? ResolveRegionalConsoleName(matchedPlatform, NormalizeRegionKey(platform?.OriginalCountry))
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
            var platformYear = platform?.Year ?? 0;

            tokenHandlers["{Series Title}"] = m => Truncate(title, m.CustomFormat);
            tokenHandlers["{Series CleanTitle}"] = m => Truncate(CleanTitle(title), m.CustomFormat);
            tokenHandlers["{Series TitleYear}"] = m => Truncate(TitleYear(title, platformYear), m.CustomFormat);
            tokenHandlers["{Series CleanTitleYear}"] = m => Truncate(CleanTitle(TitleYear(title, platformYear)), m.CustomFormat);
            tokenHandlers["{Series TitleWithoutYear}"] = m => Truncate(TitleWithoutYear(title), m.CustomFormat);
            tokenHandlers["{Series CleanTitleWithoutYear}"] = m => Truncate(CleanTitle(TitleWithoutYear(title)), m.CustomFormat);
            tokenHandlers["{Series TitleThe}"] = m => Truncate(TitleThe(title), m.CustomFormat);
            tokenHandlers["{Series CleanTitleThe}"] = m => Truncate(CleanTitleThe(title), m.CustomFormat);
            tokenHandlers["{Series TitleTheYear}"] = m => Truncate(TitleYear(TitleThe(title), platformYear), m.CustomFormat);
            tokenHandlers["{Series CleanTitleTheYear}"] = m => Truncate(CleanTitleTheYear(title, platformYear), m.CustomFormat);
            tokenHandlers["{Series TitleTheWithoutYear}"] = m => Truncate(TitleWithoutYear(TitleThe(title)), m.CustomFormat);
            tokenHandlers["{Series CleanTitleTheWithoutYear}"] = m => Truncate(CleanTitleThe(TitleWithoutYear(title)), m.CustomFormat);
            tokenHandlers["{Series TitleFirstCharacter}"] = m => Truncate(TitleFirstCharacter(TitleThe(title)), m.CustomFormat);
            tokenHandlers["{Series Year}"] = m => platformYear.ToString();

            tokenHandlers["{Platform}"] = m => Truncate(platformTitle, m.CustomFormat);
            tokenHandlers["{Platform Short}"] = m => Truncate(platformShort, m.CustomFormat);
            tokenHandlers["{Manufacturer}"] = m => Truncate(manufacturer, m.CustomFormat);
            tokenHandlers["{Publisher}"] = m => Truncate(manufacturer, m.CustomFormat);
            tokenHandlers["{Platform Year}"] = m => platformYear.ToString();
        }

        private string AddRegionGameNumberingTokens(string pattern, Dictionary<string, Func<TokenMatch, string>> tokenHandlers, List<Game> games, NamingConfig namingConfig)
        {
            var gameFormats = GetGameFormat(pattern).DistinctBy(v => v.SeasonEpisodePattern).ToList();

            var index = 1;
            foreach (var gameFormat in gameFormats)
            {
                var regionGamePattern = gameFormat.SeasonEpisodePattern;
                string formatPattern;

                switch ((MultiEpisodeStyle)namingConfig.MultiEpisodeStyle)
                {
                    case MultiEpisodeStyle.Duplicate:
                        formatPattern = gameFormat.Separator + gameFormat.SeasonEpisodePattern;
                        regionGamePattern = FormatNumberTokens(regionGamePattern, formatPattern, games);
                        break;

                    case MultiEpisodeStyle.Repeat:
                        formatPattern = gameFormat.EpisodeSeparator + gameFormat.EpisodePattern;
                        regionGamePattern = FormatNumberTokens(regionGamePattern, formatPattern, games);
                        break;

                    case MultiEpisodeStyle.Scene:
                        formatPattern = "-" + gameFormat.EpisodeSeparator + gameFormat.EpisodePattern;
                        regionGamePattern = FormatNumberTokens(regionGamePattern, formatPattern, games);
                        break;

                    case MultiEpisodeStyle.Range:
                        formatPattern = "-" + gameFormat.EpisodePattern;
                        regionGamePattern = FormatRangeNumberTokens(regionGamePattern, formatPattern, games);
                        break;

                    case MultiEpisodeStyle.PrefixedRange:
                        formatPattern = "-" + gameFormat.EpisodeSeparator + gameFormat.EpisodePattern;
                        regionGamePattern = FormatRangeNumberTokens(regionGamePattern, formatPattern, games);
                        break;

                    // MultiEpisodeStyle.Extend
                    default:
                        formatPattern = "-" + gameFormat.EpisodePattern;
                        regionGamePattern = FormatNumberTokens(regionGamePattern, formatPattern, games);
                        break;
                }

                var token = string.Format("{{Season Episode{0}}}", index++);
                pattern = pattern.Replace(gameFormat.SeasonEpisodePattern, token);
                tokenHandlers[token] = m => regionGamePattern;
            }

            AddRegionNumberToken(tokenHandlers, games.First().RegionNumber);

            if (games.Count > 1)
            {
                tokenHandlers["{Episode}"] = m => games.First().GameNumber.ToString(m.CustomFormat) + "-" + games.Last().GameNumber.ToString(m.CustomFormat);
            }
            else
            {
                tokenHandlers["{Episode}"] = m => games.First().GameNumber.ToString(m.CustomFormat);
            }

            return pattern;
        }

        private string AddAbsoluteNumberingTokens(string pattern, Dictionary<string, Func<TokenMatch, string>> tokenHandlers, Platform platform, List<Game> games, NamingConfig namingConfig)
        {
            var absoluteGameFormats = GetAbsoluteFormat(pattern).DistinctBy(v => v.AbsoluteEpisodePattern).ToList();

            var index = 1;
            foreach (var absoluteGameFormat in absoluteGameFormats)
            {
                if (platform.SeriesType != SeriesTypes.Anime || games.Any(g => !g.AbsoluteGameNumber.HasValue))
                {
                    pattern = pattern.Replace(absoluteGameFormat.AbsoluteEpisodePattern, "");
                    continue;
                }

                var absoluteGamePattern = absoluteGameFormat.AbsoluteEpisodePattern;
                string formatPattern;

                switch ((MultiEpisodeStyle)namingConfig.MultiEpisodeStyle)
                {
                    case MultiEpisodeStyle.Duplicate:
                        formatPattern = absoluteGameFormat.Separator + absoluteGameFormat.AbsoluteEpisodePattern;
                        absoluteGamePattern = FormatAbsoluteNumberTokens(absoluteGamePattern, formatPattern, games);
                        break;

                    case MultiEpisodeStyle.Repeat:
                        var repeatSeparator = absoluteGameFormat.Separator.Trim().IsNullOrWhiteSpace() ? " " : absoluteGameFormat.Separator.Trim();

                        formatPattern = repeatSeparator + absoluteGameFormat.AbsoluteEpisodePattern;
                        absoluteGamePattern = FormatAbsoluteNumberTokens(absoluteGamePattern, formatPattern, games);
                        break;

                    case MultiEpisodeStyle.Scene:
                        formatPattern = "-" + absoluteGameFormat.AbsoluteEpisodePattern;
                        absoluteGamePattern = FormatAbsoluteNumberTokens(absoluteGamePattern, formatPattern, games);
                        break;

                    case MultiEpisodeStyle.Range:
                    case MultiEpisodeStyle.PrefixedRange:
                        formatPattern = "-" + absoluteGameFormat.AbsoluteEpisodePattern;
                        var rangeGames = new List<Game> { games.First() };

                        if (games.Count > 1)
                        {
                            rangeGames.Add(games.Last());
                        }

                        absoluteGamePattern = FormatAbsoluteNumberTokens(absoluteGamePattern, formatPattern, rangeGames);
                        break;

                        // MultiEpisodeStyle.Extend
                    default:
                        formatPattern = "-" + absoluteGameFormat.AbsoluteEpisodePattern;
                        absoluteGamePattern = FormatAbsoluteNumberTokens(absoluteGamePattern, formatPattern, games);
                        break;
                }

                var token = string.Format("{{Absolute Pattern{0}}}", index++);
                pattern = pattern.Replace(absoluteGameFormat.AbsoluteEpisodePattern, token);
                tokenHandlers[token] = m => absoluteGamePattern;
            }

            return pattern;
        }

        private void AddRegionNumberToken(Dictionary<string, Func<TokenMatch, string>> tokenHandlers, int regionNumber)
        {
            tokenHandlers["{Season}"] = m => regionNumber.ToString(m.CustomFormat);
        }

        private void AddRegionTitleToken(Dictionary<string, Func<TokenMatch, string>> tokenHandlers, string title, int regionNumber = 1)
        {
            var fallbackRegion = Controllarr.Core.MetadataSource.Game.GameCatalogProxy.GetRegionFolderName(regionNumber);

            var regionTitle = title.IsNullOrWhiteSpace() ? fallbackRegion : title;
            var regionCode = NormalizeRegionKey(regionTitle);

            tokenHandlers["{Season Title}"] = m => title.IsNullOrWhiteSpace() ? string.Empty : Truncate(title, m.CustomFormat);
            tokenHandlers["{Season CleanTitle}"] = m => title.IsNullOrWhiteSpace() ? string.Empty : Truncate(CleanTitle(title), m.CustomFormat);
            tokenHandlers["{Region}"] = m => Truncate(regionTitle, m.CustomFormat);
            tokenHandlers["{Region Code}"] = m => Truncate(regionCode, m.CustomFormat);
        }

        private void AddGameTokens(Dictionary<string, Func<TokenMatch, string>> tokenHandlers, List<Game> games, Platform platform = null)
        {
            var firstGame = games.First();
            if (!firstGame.ReleaseDate.IsNullOrWhiteSpace())
            {
                tokenHandlers["{Release Date}"] = m => firstGame.ReleaseDate.Replace('-', ' ');
                var releaseYear = firstGame.ReleaseDate.Length >= 4 ? firstGame.ReleaseDate.Substring(0, 4) : firstGame.ReleaseDate;
                tokenHandlers["{Release Year}"] = m => releaseYear;
            }
            else
            {
                tokenHandlers["{Release Date}"] = m => "Unknown";
                tokenHandlers["{Release Year}"] = m => (platform?.Year ?? 0) > 0 ? platform.Year.ToString() : "Unknown";
            }

            var variantTags = ExtractVariantTagsFromFinaleType(firstGame.FinaleType);
            var finaleVersionParts = variantTags.Where(t => !DiscVariantTagRegex.IsMatch(t)).ToList();
            var parsedRom = Parser.RomParser.ParseRomName(firstGame.Title ?? string.Empty);
            var versionTag = finaleVersionParts.Count > 0
                ? string.Join(" ", finaleVersionParts)
                : (!string.IsNullOrWhiteSpace(parsedRom?.Revision)
                    ? $"Rev {parsedRom.Revision}"
                    : (!string.IsNullOrWhiteSpace(parsedRom?.Version) ? $"v{parsedRom.Version}" : string.Empty));
            var discMatch = Regex.Match(firstGame.Title ?? string.Empty, @"\b(Disc\s*\d+|Disk\s*\d+|Side\s*[A-B])\b", RegexOptions.IgnoreCase);
            var discTag = discMatch.Success
                ? discMatch.Groups[1].Value
                : (variantTags.FirstOrDefault(t => DiscVariantTagRegex.IsMatch(t)) ?? string.Empty);

            tokenHandlers["{Version}"] = m => Truncate(versionTag, m.CustomFormat);
            tokenHandlers["{Disc}"] = m => Truncate(discTag, m.CustomFormat);
            tokenHandlers["{Game FirstLetter}"] = m => ResolveGameFirstLetter(firstGame.Title);
            tokenHandlers["{Language}"] = m => ResolveGameLanguageCode(firstGame);
            tokenHandlers["{Dump Tags}"] = m => ResolveDumpTags(firstGame.Title);
        }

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

        private static List<string> ResolveEffectiveVariantTags(string finaleType, RomFile romFile)
        {
            var catalogTags = ExtractVariantTagsFromFinaleType(finaleType);
            var sourceName = romFile?.SceneName ?? romFile?.OriginalFilePath ?? romFile?.RelativePath ?? romFile?.Path;
            if (string.IsNullOrWhiteSpace(sourceName))
            {
                return catalogTags;
            }

            var fileNameWithoutExt = Path.GetFileNameWithoutExtension(sourceName);
            var sourceRevisionTags = new List<string>();
            var seenSourceRevs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (Match match in ParenTagRegex.Matches(fileNameWithoutExt))
            {
                var candidateTag = match.Groups[1].Value.Trim();
                if (RevisionVariantTagRegex.IsMatch(candidateTag) && seenSourceRevs.Add(candidateTag))
                {
                    sourceRevisionTags.Add(candidateTag);
                }
            }

            var result = new List<string>();
            var seenResult = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var hasCatalogRevision = catalogTags.Any(t => RevisionVariantTagRegex.IsMatch(t));

            foreach (var tag in catalogTags)
            {
                if (RevisionVariantTagRegex.IsMatch(tag))
                {
                    if (seenSourceRevs.Contains(tag) && seenResult.Add(tag))
                    {
                        result.Add(tag);
                    }

                    continue;
                }

                if (seenResult.Add(tag))
                {
                    result.Add(tag);
                }
            }

            if (sourceRevisionTags.Count > 0 && (!hasCatalogRevision || result.All(t => !RevisionVariantTagRegex.IsMatch(t))))
            {
                foreach (var srcTag in sourceRevisionTags)
                {
                    if (seenResult.Add(srcTag))
                    {
                        result.Add(srcTag);
                    }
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

        private static string ResolveGameLanguageCode(Game game)
        {
            var title = game?.Title ?? string.Empty;
            var langMatch = Regex.Match(title, @"\((En|Ja|Fr|De|Es|It|Pt|Nl|Sv|No|Da|Fi|Ko|Zh)\)", RegexOptions.IgnoreCase);
            if (langMatch.Success)
            {
                return langMatch.Groups[1].Value.ToLowerInvariant();
            }

            if (game?.RegionNumber == 3 || title.Contains("(Japan", StringComparison.OrdinalIgnoreCase))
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

        private void AddGameTitlePlaceholderTokens(Dictionary<string, Func<TokenMatch, string>> tokenHandlers)
        {
            tokenHandlers["{Episode Title}"] = m => null;
            tokenHandlers["{Episode CleanTitle}"] = m => null;
            tokenHandlers["{Game Title}"] = m => null;
            tokenHandlers["{Game CleanTitle}"] = m => null;
            tokenHandlers["{Game Folder}"] = m => null;
        }

        private void AddGameTitleTokens(Dictionary<string, Func<TokenMatch, string>> tokenHandlers, List<Game> games, int maxLength, bool isFolderComponent = false)
        {
            tokenHandlers["{Episode Title}"] = m => GetGameTitle(GetGameTitles(games), "+", maxLength, m.CustomFormat);
            tokenHandlers["{Episode CleanTitle}"] = m => GetGameTitle(GetGameTitles(games).Select(CleanTitle).ToList(), "and", maxLength, m.CustomFormat);
            tokenHandlers["{Game Title}"] = m => isFolderComponent
                ? ResolveDiscGameFolder(GetGameTitle(GetGameTitles(games), "+", maxLength, m.CustomFormat))
                : GetGameTitle(GetGameTitles(games), "+", maxLength, m.CustomFormat);
            tokenHandlers["{Game CleanTitle}"] = m => isFolderComponent
                ? ResolveDiscGameFolder(GetGameTitle(GetGameTitles(games).Select(CleanTitle).ToList(), "and", maxLength, m.CustomFormat))
                : GetGameTitle(GetGameTitles(games).Select(CleanTitle).ToList(), "and", maxLength, m.CustomFormat);
            tokenHandlers["{Game Folder}"] = m => ResolveDiscGameFolder(GetGameTitle(GetGameTitles(games), "+", maxLength, m.CustomFormat));
        }

        private void AddRomFileTokens(Dictionary<string, Func<TokenMatch, string>> tokenHandlers, RomFile romFile, bool useCurrentFilenameAsFallback)
        {
            tokenHandlers["{Original Title}"] = m => GetOriginalTitle(romFile, useCurrentFilenameAsFallback);
            tokenHandlers["{Original Filename}"] = m => GetOriginalFileName(romFile, useCurrentFilenameAsFallback);
            tokenHandlers["{Release Group}"] = m => romFile.ReleaseGroup.IsNullOrWhiteSpace() ? m.DefaultValue(string.Empty) : Truncate(romFile.ReleaseGroup, m.CustomFormat);
            tokenHandlers["{Release Hash}"] = m => romFile.ReleaseHash ?? string.Empty;
        }

        private void AddQualityTokens(Dictionary<string, Func<TokenMatch, string>> tokenHandlers, Platform platform, RomFile romFile)
        {
            if (romFile?.Quality == null || _qualityDefinitionService == null)
            {
                tokenHandlers["{Quality Full}"] = m => string.Empty;
                tokenHandlers["{Quality Title}"] = m => string.Empty;
                tokenHandlers["{Quality Proper}"] = m => string.Empty;
                tokenHandlers["{Quality Real}"] = m => string.Empty;
                return;
            }

            var qualityTitle = _qualityDefinitionService.Get(romFile.Quality.Quality).Title;
            var qualityProper = GetQualityProper(platform, romFile.Quality);
            var qualityReal = GetQualityReal(platform, romFile.Quality);

            tokenHandlers["{Quality Full}"] = m => string.Format("{0} {1} {2}", qualityTitle, qualityProper, qualityReal);
            tokenHandlers["{Quality Title}"] = m => qualityTitle;
            tokenHandlers["{Quality Proper}"] = m => qualityProper;
            tokenHandlers["{Quality Real}"] = m => qualityReal;
        }

        private void AddIdTokens(Dictionary<string, Func<TokenMatch, string>> tokenHandlers, Platform platform)
        {
            tokenHandlers["{CatalogId}"] = m => platform.CatalogId.ToString();
            tokenHandlers["{TmdbId}"] = m => string.Empty;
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

        private string FormatNumberTokens(string basePattern, string formatPattern, List<Game> games)
        {
            var pattern = string.Empty;

            for (var i = 0; i < games.Count; i++)
            {
                var patternToReplace = i == 0 ? basePattern : formatPattern;

                pattern += EpisodeRegex.Replace(patternToReplace, match => ReplaceNumberToken(match.Groups["episode"].Value, games[i].GameNumber));
            }

            return ReplaceRegionTokens(pattern, games.First().RegionNumber);
        }

        private string FormatAbsoluteNumberTokens(string basePattern, string formatPattern, List<Game> games)
        {
            var pattern = string.Empty;

            for (var i = 0; i < games.Count; i++)
            {
                var patternToReplace = i == 0 ? basePattern : formatPattern;

                pattern += AbsoluteGameRegex.Replace(patternToReplace, match => ReplaceNumberToken(match.Groups["absolute"].Value, games[i].AbsoluteGameNumber.Value));
            }

            return ReplaceRegionTokens(pattern, games.First().RegionNumber);
        }

        private string FormatRangeNumberTokens(string regionGamePattern, string formatPattern, List<Game> games)
        {
            var rangeGames = new List<Game> { games.First() };

            if (games.Count > 1)
            {
                rangeGames.Add(games.Last());
            }

            return FormatNumberTokens(regionGamePattern, formatPattern, rangeGames);
        }

        private string ReplaceRegionTokens(string pattern, int regionNumber)
        {
            return SeasonRegex.Replace(pattern, match => ReplaceNumberToken(match.Groups["season"].Value, regionNumber));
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
            return _gameFormatCache.Get(pattern, () => SeasonEpisodePatternRegex.Matches(pattern).OfType<Match>()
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

        private bool GetPatternHasGameIdentifier(string pattern)
        {
            return _patternHasGameIdentifierCache.Get(pattern, () =>
            {
                if (SeasonEpisodePatternRegex.IsMatch(pattern))
                {
                    return true;
                }

                if (AbsoluteEpisodePatternRegex.IsMatch(pattern))
                {
                    return true;
                }

                if (ReleaseDateRegex.IsMatch(pattern))
                {
                    return true;
                }

                return false;
            });
        }

        private List<string> GetGameTitles(List<Game> games)
        {
            if (games.Count == 1)
            {
                return new List<string>
                       {
                           games.First().Title.TrimEnd(GameTitleTrimCharacters)
                       };
            }

            var titles = games.Select(g => g.Title.TrimEnd(GameTitleTrimCharacters))
                              .Select(CleanupGameTitle)
                              .Distinct()
                              .ToList();

            if (titles.All(t => t.IsNullOrWhiteSpace()))
            {
                titles = games.Select(g => g.Title.TrimEnd(GameTitleTrimCharacters))
                              .Distinct()
                              .ToList();
            }

            return titles;
        }

        private string GetGameTitle(List<string> titles, string separator, int maxLength, string formatter)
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

        private string CleanupGameTitle(string title)
        {
            // this will remove (1),(2) from the end of multi part games.
            return MultiPartCleanupRegex.Replace(title, string.Empty).Trim();
        }

        private string GetQualityProper(Platform platform, QualityModel quality)
        {
            if (quality.Revision.Version > 1)
            {
                if (platform.SeriesType == SeriesTypes.Anime)
                {
                    return "v" + quality.Revision.Version;
                }

                return "Proper";
            }

            return string.Empty;
        }

        private string GetQualityReal(Platform platform, QualityModel quality)
        {
            if (quality.Revision.Real > 0)
            {
                return "REAL";
            }

            return string.Empty;
        }

        private string GetOriginalTitle(RomFile romFile, bool useCurrentFilenameAsFallback)
        {
            if (romFile.SceneName.IsNullOrWhiteSpace())
            {
                return CleanFileName(GetOriginalFileName(romFile, useCurrentFilenameAsFallback));
            }

            return CleanFileName(romFile.SceneName);
        }

        private string GetOriginalFileName(RomFile romFile, bool useCurrentFilenameAsFallback)
        {
            if (!useCurrentFilenameAsFallback)
            {
                return string.Empty;
            }

            if (romFile.RelativePath.IsNullOrWhiteSpace())
            {
                return Path.GetFileNameWithoutExtension(romFile.Path);
            }

            return Path.GetFileNameWithoutExtension(romFile.RelativePath);
        }

        private int GetLengthWithoutGameTitle(string pattern, NamingConfig namingConfig)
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
    }
}
