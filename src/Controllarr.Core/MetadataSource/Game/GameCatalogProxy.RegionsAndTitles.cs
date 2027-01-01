using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Controllarr.Core.Games;
using Controllarr.Core.Parser;

namespace Controllarr.Core.MetadataSource.Game
{
    public partial class GameCatalogProxy
    {
        internal static int ClassifyRegionAndCategory(
            string noIntroName,
            Parser.Model.ParsedRomInfo parsed,
            string verificationSource = null,
            bool allowMagazinesAndBooks = true,
            string explicitDatRegion = null,
            string platformSlug = null)
        {
            return ClassifyRegionAndCategoryDetailed(noIntroName, parsed, verificationSource, allowMagazinesAndBooks, explicitDatRegion, out _, platformSlug);
        }

        internal static int ClassifyRegionAndCategoryDetailed(
            string noIntroName,
            Parser.Model.ParsedRomInfo parsed,
            string verificationSource,
            bool allowMagazinesAndBooks,
            string explicitDatRegion,
            out bool hasExplicitRegion,
            string platformSlug = null)
        {
            if (RegionHelper.IsBios(noIntroName, parsed?.ReleaseTitle, parsed?.DumpTags, verificationSource))
            {
                hasExplicitRegion = true;
                return RegionBios;
            }

            if (RegionHelper.IsTestOrUtility(noIntroName, parsed?.ReleaseTitle, parsed?.DumpTags, verificationSource))
            {
                hasExplicitRegion = true;
                return RegionUtilities;
            }

            if (allowMagazinesAndBooks && RegionHelper.IsMagazineOrBook(noIntroName, parsed?.ReleaseTitle, parsed?.DumpTags, verificationSource))
            {
                hasExplicitRegion = true;
                return RegionBooksMagazinesAndSamplers;
            }

            if (RegionHelper.IsTranslation(noIntroName, parsed?.ReleaseTitle, parsed?.DumpTags, verificationSource))
            {
                hasExplicitRegion = true;
                return RegionTranslations;
            }

            var isFantasyConsole = IsFantasyConsolePlatform(platformSlug);
            var hasExplicitTitleHackOrTranslation = isFantasyConsole
                ? HasExplicitFantasyConsoleHackTag(noIntroName, parsed?.ReleaseTitle)
                : RegionHelper.IsRomHackOrTranslation(noIntroName, parsed?.ReleaseTitle, parsed?.DumpTags);

            if (!hasExplicitTitleHackOrTranslation &&
                RegionHelper.IsHomebrewOrAftermarket(noIntroName, parsed?.ReleaseTitle, parsed?.DumpTags))
            {
                hasExplicitRegion = true;
                return RegionAftermarketAndHomebrew;
            }

            if (hasExplicitTitleHackOrTranslation ||
                (!isFantasyConsole && RegionHelper.IsRomHackOrTranslation(noIntroName, parsed?.ReleaseTitle, parsed?.DumpTags, verificationSource)))
            {
                hasExplicitRegion = true;
                return RegionRomHacks;
            }

            if (RegionHelper.IsHomebrewOrAftermarket(noIntroName, parsed?.ReleaseTitle, parsed?.DumpTags, verificationSource))
            {
                hasExplicitRegion = true;
                return RegionAftermarketAndHomebrew;
            }

            if (RegionHelper.IsUnlicensed(noIntroName, parsed?.ReleaseTitle, parsed?.DumpTags, verificationSource))
            {
                hasExplicitRegion = true;
                return RegionUnlicensed;
            }

            // Priority 1: Authoritative HTGDB / SMDB directory structure when verification comes from HTGDB/SMDB.
            if (IsSmdbOrHtgdbSource(verificationSource))
            {
                var pipeIndex = verificationSource.IndexOf('|');
                var smdbPathPart = pipeIndex >= 0 ? verificationSource.Substring(pipeIndex + 1).Trim() : verificationSource;
                if (!string.IsNullOrWhiteSpace(smdbPathPart) && TryClassifySmdbPathRegion(smdbPathPart, out var smdbRegion))
                {
                    hasExplicitRegion = true;
                    return smdbRegion;
                }
            }

            // Priority 2: Explicit Region column/attribute from the verification DAT/DB (e.g. No-Intro/Redump/NSWDB/GameTDB XML).
            if (allowMagazinesAndBooks &&
                string.Equals(explicitDatRegion?.Trim(), "Miscellaneous", StringComparison.OrdinalIgnoreCase))
            {
                hasExplicitRegion = true;
                return RegionBooksMagazinesAndSamplers;
            }

            if (!string.IsNullOrWhiteSpace(explicitDatRegion) &&
                TryResolveRetailRegionFromTokens(SplitRegionTokens(explicitDatRegion), out var datRegion))
            {
                hasExplicitRegion = true;
                return datRegion;
            }

            // Priority 3: Explicit parenthesized DAT region tags (Prototypes, Betas, Demos, Samples, and Revisions stay in their parent ROM's geographic region).
            if (parsed?.Regions != null && parsed.Regions.Count > 0 &&
                TryResolveRetailRegionFromTokens(parsed.Regions.SelectMany(SplitRegionTokens), out var parsedRegion))
            {
                hasExplicitRegion = true;
                return parsedRegion;
            }

            // Priority 3b: Explicit uppercase underscore DAT/scene region token (e.g. Sample_Game_EU, Sample_Game_JP).
            if (TryResolveUnderscoreRegionToken(noIntroName, out var underscoreRegion))
            {
                hasExplicitRegion = true;
                return underscoreRegion;
            }

            // Priority 4: Exact canonical region folder segment in verificationSource path (e.g. multi-game archive folder layout).
            if (!string.IsNullOrWhiteSpace(verificationSource) &&
                TryResolveCanonicalRegionFolderSegment(verificationSource, out var folderRegion))
            {
                hasExplicitRegion = true;
                return folderRegion;
            }

            // No guessing from language tags or game title substrings; single-region consoles default to their native region.
            hasExplicitRegion = false;
            if (TryGetSingleRegionPlatformDefault(platformSlug, out var platformDefaultRegion))
            {
                return platformDefaultRegion;
            }

            return RegionOtherRegions;
        }

        private static bool IsFantasyConsolePlatform(string platformSlug)
        {
            if (string.IsNullOrWhiteSpace(platformSlug))
            {
                return false;
            }

            return platformSlug.ToLowerInvariant() is "tic80" or "uzebox" or "wasm4" or "arduboy";
        }

        private static bool HasExplicitFantasyConsoleHackTag(string title, string releaseTitle)
        {
            foreach (var text in new[] { title, releaseTitle })
            {
                if (string.IsNullOrWhiteSpace(text))
                {
                    continue;
                }

                if (text.Contains("(Hack", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("[Hack", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("hack by", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("ROM Hack", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("Romhack", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool TryGetSingleRegionPlatformDefault(string platformSlug, out int regionNumber)
        {
            if (!string.IsNullOrWhiteSpace(platformSlug))
            {
                switch (platformSlug.ToLowerInvariant())
                {
                    case "gx4000":
                    case "gamemaster":
                    case "vc4000":
                        regionNumber = RegionEurope;
                        return true;
                    case "loopy":
                    case "pv1000":
                    case "satellaview":
                    case "sufamiturbo":
                    case "64dd":
                    case "fds":
                    case "pcfx":
                    case "supergrafx":
                    case "beena":
                    case "picno":
                    case "pocketchallengev2":
                    case "scv":
                        regionNumber = RegionJapan;
                        return true;
                    case "channelf":
                    case "adventurevision":
                    case "gamecom":
                        regionNumber = RegionUsa;
                        return true;
                }
            }

            regionNumber = RegionOtherRegions;
            return false;
        }

        private static bool TryResolveUnderscoreRegionToken(string rawName, out int regionNumber)
        {
            if (!string.IsNullOrWhiteSpace(rawName))
            {
                var tokens = new List<string>();
                foreach (Match m in UnderscoreRegionTokenRegex.Matches(rawName))
                {
                    if (m.Success)
                    {
                        tokens.Add(m.Groups["reg"].Value);
                    }
                }

                if (tokens.Count > 0 && TryResolveRetailRegionFromTokens(tokens, out regionNumber))
                {
                    return true;
                }
            }

            regionNumber = RegionOtherRegions;
            return false;
        }

        private static bool IsSmdbOrHtgdbSource(string verificationSource)
        {
            return !string.IsNullOrWhiteSpace(verificationSource) &&
                   (verificationSource.Contains("SMDB", StringComparison.OrdinalIgnoreCase) ||
                    verificationSource.Contains("HTGDB", StringComparison.OrdinalIgnoreCase));
        }

        private static IEnumerable<string> SplitRegionTokens(string region)
        {
            if (string.IsNullOrWhiteSpace(region))
            {
                yield break;
            }

            foreach (var token in region.Split(new[] { ',', ';', '/' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var trimmed = token.Trim();
                if (!string.IsNullOrWhiteSpace(trimmed))
                {
                    yield return trimmed;
                }
            }
        }

        private static bool TryResolveRetailRegionFromTokens(IEnumerable<string> tokens, out int regionNumber)
        {
            var tokenList = tokens?.Where(t => !string.IsNullOrWhiteSpace(t)).ToList();
            if (tokenList == null || tokenList.Count == 0)
            {
                regionNumber = RegionOtherRegions;
                return false;
            }

            if (tokenList.Any(t => WorldRegionTokens.Contains(t) || UsaRegionTokens.Contains(t)))
            {
                regionNumber = RegionUsa;
                return true;
            }

            if (tokenList.Any(t => EuropeRegionTokens.Contains(t)))
            {
                regionNumber = RegionEurope;
                return true;
            }

            if (tokenList.Any(t => JapanRegionTokens.Contains(t)))
            {
                regionNumber = RegionJapan;
                return true;
            }

            if (tokenList.Any(t => OtherRegionTokens.Contains(t)))
            {
                regionNumber = RegionOtherRegions;
                return true;
            }

            regionNumber = RegionOtherRegions;
            return false;
        }

        private static bool TryClassifySmdbPathRegion(string smdbPath, out int regionNumber)
        {
            var pathSegments = smdbPath.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
            foreach (var segment in pathSegments)
            {
                if (segment.Contains("Other Regions", StringComparison.OrdinalIgnoreCase) ||
                    segment.Contains("Australia", StringComparison.OrdinalIgnoreCase) ||
                    segment.Contains("Brazil", StringComparison.OrdinalIgnoreCase) ||
                    segment.Contains("Canada", StringComparison.OrdinalIgnoreCase) ||
                    segment.Contains("Mexico", StringComparison.OrdinalIgnoreCase) ||
                    segment.Contains("Latin America", StringComparison.OrdinalIgnoreCase) ||
                    segment.Contains("Korea", StringComparison.OrdinalIgnoreCase) ||
                    segment.Contains("Asia", StringComparison.OrdinalIgnoreCase) ||
                    segment.Contains("Taiwan", StringComparison.OrdinalIgnoreCase) ||
                    segment.Contains("China", StringComparison.OrdinalIgnoreCase) ||
                    segment.Contains("Hong Kong", StringComparison.OrdinalIgnoreCase))
                {
                    regionNumber = RegionOtherRegions;
                    return true;
                }

                if (segment.Contains("Europe", StringComparison.OrdinalIgnoreCase) ||
                    segment.Equals("EUR", StringComparison.OrdinalIgnoreCase))
                {
                    regionNumber = RegionEurope;
                    return true;
                }

                if (segment.Contains("Japan", StringComparison.OrdinalIgnoreCase) ||
                    segment.Equals("JPN", StringComparison.OrdinalIgnoreCase))
                {
                    regionNumber = RegionJapan;
                    return true;
                }

                if (segment.Contains("USA", StringComparison.OrdinalIgnoreCase) ||
                    segment.Equals("US", StringComparison.OrdinalIgnoreCase) ||
                    segment.Contains("World", StringComparison.OrdinalIgnoreCase))
                {
                    regionNumber = RegionUsa;
                    return true;
                }
            }

            foreach (var segment in pathSegments)
            {
                if (segment.Contains("PC Engine", StringComparison.OrdinalIgnoreCase) ||
                    segment.Contains("SuperGrafx", StringComparison.OrdinalIgnoreCase) ||
                    segment.Contains("Famicom", StringComparison.OrdinalIgnoreCase))
                {
                    regionNumber = RegionJapan;
                    return true;
                }

                if (segment.Contains("TurboGrafx", StringComparison.OrdinalIgnoreCase))
                {
                    regionNumber = RegionUsa;
                    return true;
                }
            }

            regionNumber = RegionOtherRegions;
            return false;
        }

        private static bool TryResolveCanonicalRegionFolderSegment(string path, out int regionNumber)
        {
            var segments = path.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
            foreach (var segment in segments)
            {
                if (segment.Equals("Other Regions", StringComparison.OrdinalIgnoreCase) ||
                    segment.Equals("Other", StringComparison.OrdinalIgnoreCase) ||
                    OtherRegionTokens.Contains(segment))
                {
                    regionNumber = RegionOtherRegions;
                    return true;
                }

                if (EuropeRegionTokens.Contains(segment))
                {
                    regionNumber = RegionEurope;
                    return true;
                }

                if (JapanRegionTokens.Contains(segment))
                {
                    regionNumber = RegionJapan;
                    return true;
                }

                if (UsaRegionTokens.Contains(segment) || WorldRegionTokens.Contains(segment))
                {
                    regionNumber = RegionUsa;
                    return true;
                }
            }

            regionNumber = RegionOtherRegions;
            return false;
        }

        public static string ResolveCatalogRegionLabel(string region, string languages = null, string gameId = null, string rawName = null)
        {
            var tokens = SplitRegionTokens(region).ToArray();

            if (tokens.Any(t => WorldRegionTokens.Contains(t) || UsaRegionTokens.Contains(t)))
            {
                return "US";
            }

            if (tokens.Any(t => EuropeRegionTokens.Contains(t)))
            {
                return "EUR";
            }

            if (tokens.Any(t => JapanRegionTokens.Contains(t)))
            {
                return "JPN";
            }

            if (tokens.Any(t => OtherRegionTokens.Contains(t)))
            {
                return "Other Regions";
            }

            return "Other Regions";
        }

        public static string EnsureGeographicRegionTag(string rawName, string fallbackTitle, string regionLabel)
        {
            var candidate = !string.IsNullOrWhiteSpace(rawName) ? rawName.Trim() : fallbackTitle?.Trim();
            if (string.IsNullOrWhiteSpace(candidate))
            {
                return string.Empty;
            }

            if (string.IsNullOrWhiteSpace(regionLabel) || GeographicRegionTagRegex.IsMatch(candidate))
            {
                return candidate;
            }

            var effectiveRegion = regionLabel.Trim();
            var openParenIndex = candidate.IndexOf('(');
            if (openParenIndex > 0)
            {
                var prefix = candidate.Substring(0, openParenIndex).TrimEnd();
                var suffix = candidate.Substring(openParenIndex).TrimStart();
                return $"{prefix} ({effectiveRegion}) {suffix}";
            }

            return $"{candidate} ({effectiveRegion})";
        }

        private static string NormalizeTitleArticle(string title)
        {
            return RomParser.NormalizeTitleArticle(title);
        }

        public static string CleanSceneReleaseTitle(string releaseName)
        {
            if (string.IsNullOrWhiteSpace(releaseName))
            {
                return string.Empty;
            }

            var clean = releaseName.Trim();
            var ext = Path.GetExtension(clean);
            if (!string.IsNullOrWhiteSpace(ext) && Regex.IsMatch(ext, @"^\.[A-Za-z0-9]{1,5}$"))
            {
                clean = Path.GetFileNameWithoutExtension(clean);
            }

            clean = Regex.Replace(clean, @"-[A-Za-z0-9_]+$", string.Empty);
            clean = Regex.Replace(clean, @"[._-](?:NSW|SWITCH|NINTENDO[._-]SWITCH|INTERNAL)(?=[._-]|$)", string.Empty, RegexOptions.IgnoreCase);
            clean = clean.Replace('_', ' ').Replace('.', ' ');
            clean = Regex.Replace(clean, @"\b(?:USA|EUR|JPN|JAP|ASIA|WORLD|NSW|GLOBAL|MULTI\d*)\b", string.Empty, RegexOptions.IgnoreCase);
            clean = Regex.Replace(clean, @"\bv?\d+(?:\.\d+)+\b", string.Empty, RegexOptions.IgnoreCase);
            clean = Regex.Replace(clean, @"\([^\)]*\)|\[[^\]]*\]", " ");
            clean = Regex.Replace(clean, @"\s+", " ").Trim();

            return clean;
        }

        private static string StripParentheses(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return string.Empty;
            }

            var stripped = Regex.Replace(name, @"\([^\)]*\)|\[[^\]]*\]|~[^~]{1,40}~", " ").Trim();
            stripped = Regex.Replace(stripped, @"\s+", " ");
            stripped = Regex.Replace(stripped, @"^[\s\-:]+", string.Empty).Trim();
            return stripped;
        }

        public static string ExtractBaseTitle(string title, string finaleType = null)
        {
            if (string.IsNullOrWhiteSpace(title))
            {
                return string.Empty;
            }

            var clean = title;
            if (!string.IsNullOrWhiteSpace(finaleType) &&
                !string.Equals(finaleType, "Retail (v1.0)", StringComparison.OrdinalIgnoreCase) &&
                clean.EndsWith($"({finaleType})", StringComparison.OrdinalIgnoreCase))
            {
                clean = clean.Substring(0, clean.Length - finaleType.Length - 2).Trim();
            }

            var parenIdx = clean.IndexOf(" (", StringComparison.Ordinal);
            var bracketIdx = clean.IndexOf(" [", StringComparison.Ordinal);
            var cutIdx = -1;
            if (parenIdx > 0 && bracketIdx > 0)
            {
                cutIdx = Math.Min(parenIdx, bracketIdx);
            }
            else if (parenIdx > 0)
            {
                cutIdx = parenIdx;
            }
            else if (bracketIdx > 0)
            {
                cutIdx = bracketIdx;
            }

            if (cutIdx > 0)
            {
                clean = clean.Substring(0, cutIdx).Trim();
            }

            clean = DiscTagRegex.Replace(clean, string.Empty).Trim(' ', '-', ':');
            return clean;
        }

        private static string CleanResidualRevisions(string title)
        {
            if (string.IsNullOrWhiteSpace(title))
            {
                return string.Empty;
            }

            var cleaned = ResidualRevisionRegex.Replace(title, string.Empty).Trim();
            cleaned = RomParser.CleanIndexPrefix(cleaned);
            return cleaned.Trim().TrimStart('-', ':', '.', '\'', '"', '!');
        }

        private static string StripArticle(string title)
        {
            if (string.IsNullOrWhiteSpace(title))
            {
                return string.Empty;
            }

            var trimmed = title.Trim();
            if (trimmed.StartsWith("The ", StringComparison.OrdinalIgnoreCase))
            {
                return trimmed.Substring(4).Trim();
            }

            if (trimmed.StartsWith("A ", StringComparison.OrdinalIgnoreCase))
            {
                return trimmed.Substring(2).Trim();
            }

            if (trimmed.StartsWith("An ", StringComparison.OrdinalIgnoreCase))
            {
                return trimmed.Substring(3).Trim();
            }

            return trimmed;
        }
    }
}
