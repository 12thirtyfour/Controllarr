using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Controllarr.Core.Games
{
    public static class RegionHelper
    {
        public static readonly IReadOnlyDictionary<string, string> LegacyRegionFolderMappings =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                { "USA", "US" },
                { "Europe", "EUR" },
                { "Japan", "JPN" },
                { "World", "Other Regions" },
                { "Homebrew", "Aftermarket & Homebrew" },
                { "Aftermarket", "Aftermarket & Homebrew" },
                { "Test & Utilities", "Utilities" },
                { "Magazines & Books", "Miscellaneous" },
                { "Books, Magazines, and Samplers", "Miscellaneous" }
            };

        private static readonly string[] TranslationTokens = new[]
        {
            "[T+", "[T-", "(T+", "(T-", "(Translation)", "[Translation]", "Translation Hack", "Fan Translation",
            "(Translated)", "[Translated]", "(Retranslation)", "[Retranslation]"
        };

        private static readonly Regex TranslationRegex = new(
            @"\[tr\s+[^\]]+\]|\[(?:Eng|En|Spa|Fre|Ger|Ita|Por|Rus|Chi|Kor)\]|\bT[+-](?:Eng|En|Spa|Fre|Ger|Ita|Por|Rus|Chi|Kor)\b|\((?:english|french|spanish|german|italian|portuguese|russian|chinese|korean|polish|dutch)\s+translation\)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly string[] RomHackTokens = new[]
        {
            "(Hack", "[Hack", "Hack)", "Hack]", "Hack by", "[h]", "[h1]", "[h2]", "[h3]", "[h4]", "[h5]",
            "(Kaizo)", "[Kaizo]", "Kaizo Mario", "(Randomizer)", "[Randomizer]", "(Redux)", "[Redux]", "Redux Hack",
            "(Rebalance)", "[Rebalance]", "Rebalance Hack", "Romhack", "ROM Hack",
            "(Mod)", "[Mod]", "Modded", "(Improvement)", "[Improvement]", "(Restoration)", "[Restoration]",
            "(Uncensored)", "[Uncensored]", "(Colorized)", "[Colorized]", "(Colourized)", "[Colourized]",
            "(Color)", "[Color]", "(Color ", "Color Hack", "Color Edition",
            "(Enhancement)", "[Enhancement]", "(Enhancements)", "[Enhancements]", "(Enhanced)", "[Enhanced]",
            "(Fix)", "[Fix]", "(Fixes)", "[Fixes]", "(Bugfix)", "(Bug Fix)",
            "(Patch)", "[Patch]", "(Patches)", "[Patches]", "(Patched)",
            "(FastROM)", "[FastROM]", "(MSU-1)", "[MSU-1]", "(MSU1)", "MSU-1", "MSU1Edition",
            "(MD+)", "[MD+]", " MD+",
            "(DX)", "[DX]"
        };

        private static readonly Regex GoodToolsOrTosecHackRegex = new(
            @"\[(?:h(?:\d+|I)?(?:\s+[^\]]*)?|t\d*(?:\s+[^\]]*)?|f\d*(?:\s+[^\]]*)?)\]",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex PirateTagRegex = new(
            @"\[p\d*(?:\s+[^\]]*)?\]",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public static string GetRegionName(int regionNumber)
        {
            return regionNumber switch
            {
                0 => "Unlicensed",
                1 => "US",
                2 => "EUR",
                3 => "JPN",
                4 => "Other Regions",
                5 => "Aftermarket & Homebrew",
                6 => "ROM Hacks",
                7 => "Utilities",
                8 => "Miscellaneous",
                9 => "Translations",
                99 => "BIOS",
                _ => $"Region {regionNumber}"
            };
        }

        public static int GetRegionNumber(string region)
        {
            if (string.IsNullOrWhiteSpace(region))
            {
                return 4;
            }

            var r = region.Trim().ToLowerInvariant();
            return r switch
            {
                "unlicensed" => 0,
                "usa" or "us" or "u" or "north america" or "na" or "world" or "global" or "w" or "wld" or "jue" or "uej" => 1,
                "europe" or "eu" or "eur" or "e" or "pal" or "uk" or "united kingdom" or "germany" or "france" or "spain" or "italy" or "netherlands" or "belgium" or "austria" or "switzerland" or "sweden" or "denmark" or "finland" or "norway" or "portugal" or "russia" or "poland" or "greece" or "scandinavia" => 2,
                "japan" or "jp" or "ja" or "jpn" or "j" or "ntsc-j" => 3,
                "other regions" or "other" or "australia" or "aus" or "brazil" or "bra" or "canada" or "can" or "mexico" or "mex" or "latin america" or "asia" or "korea" or "kor" or "ntsc-k" or "china" or "chn" or "taiwan" or "twn" or "hong kong" or "hkg" or "unknown" => 4,
                "homebrew" or "aftermarket" or "aftermarket & homebrew" or "aftermarket and homebrew" => 5,
                "rom hacks" or "rom hack" => 6,
                "utilities" or "utility" or "tools" or "diagnostic" or "diagnostics" => 7,
                "miscellaneous" or "misc" or "books, magazines, and samplers" or "books, magazines & samplers" or "magazines" or "magazine" or "books" or "book" or "samplers" or "sampler" => 8,
                "translation" or "translations" => 9,
                "bios" or "firmware" => 99,
                _ => 4
            };
        }

        public static bool IsTranslation(string title, string releaseTitle = null, IEnumerable<string> dumpTags = null, string verificationSource = null)
        {
            if (!string.IsNullOrWhiteSpace(verificationSource) &&
                verificationSource.Contains("Translation", StringComparison.OrdinalIgnoreCase) &&
                !verificationSource.Contains("Hack", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (dumpTags != null && dumpTags.Any(t =>
                t.StartsWith("T+", StringComparison.OrdinalIgnoreCase) ||
                t.StartsWith("T-", StringComparison.OrdinalIgnoreCase) ||
                t.Equals("Translation", StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }

            var texts = new[] { title, releaseTitle };
            foreach (var text in texts)
            {
                if (string.IsNullOrWhiteSpace(text))
                {
                    continue;
                }

                if (TranslationTokens.Any(token => text.Contains(token, StringComparison.OrdinalIgnoreCase)) ||
                    TranslationRegex.IsMatch(text))
                {
                    return true;
                }

                if (text.Contains("/Translations/", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("\\Translations\\", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("/English Translations/", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("\\English Translations\\", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("/Fan Translations/", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("\\Fan Translations\\", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        public static bool IsRomHackOrTranslation(string title, string releaseTitle = null, IEnumerable<string> dumpTags = null, string verificationSource = null)
        {
            if (IsTranslation(title, releaseTitle, dumpTags, verificationSource))
            {
                return true;
            }

            if (!string.IsNullOrWhiteSpace(verificationSource) && (
                verificationSource.Contains("ROM Hacks", StringComparison.OrdinalIgnoreCase) ||
                verificationSource.Contains("Translation", StringComparison.OrdinalIgnoreCase) ||
                verificationSource.Contains("Hacks", StringComparison.OrdinalIgnoreCase) ||
                verificationSource.Contains("Enhancement", StringComparison.OrdinalIgnoreCase) ||
                verificationSource.Contains("Color Hack", StringComparison.OrdinalIgnoreCase) ||
                verificationSource.Contains("MSU-1", StringComparison.OrdinalIgnoreCase) ||
                verificationSource.Contains("MD+", StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }

            if (dumpTags != null && dumpTags.Any(t =>
                t.StartsWith("T+", StringComparison.OrdinalIgnoreCase) ||
                t.StartsWith("T-", StringComparison.OrdinalIgnoreCase) ||
                t.Equals("h", StringComparison.OrdinalIgnoreCase) ||
                t.Equals("t", StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }

            var texts = new[] { title, releaseTitle };
            foreach (var text in texts)
            {
                if (string.IsNullOrWhiteSpace(text))
                {
                    continue;
                }

                if (RomHackTokens.Any(token => text.Contains(token, StringComparison.OrdinalIgnoreCase)) ||
                    GoodToolsOrTosecHackRegex.IsMatch(text))
                {
                    return true;
                }

                if (text.Contains("/Hacks/", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("\\Hacks\\", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("/Translations & Hacks/", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("\\Translations & Hacks\\", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        private static readonly Regex TestOrUtilityRegex = new Regex(
            @"\((?:Test(?:\s*\d+)?|Sprite\s+Test|Sound\s+Test|YM\s+Sound\s+Test|Ice\s+Stress\s+Test|Font\s+Test|POKEY\s+Utility|Service\s+Test|Utility|Utilities|Diagnostic|Diagnostics)\)|\[(?:Test|Utility|Utilities|Diagnostic)\]|240p\s+(?:Test\s+Suite|Suite|MegaCD)|240p[_-]|\b(?:Font\s+Test|Font\s+Check|Utility\s+Cart(?:ridge)?|Diagnostic\s+Test|Diagnostic\s+Cart(?:ridge)?|Diagnostic\s+Program|Diagnostic\s+Dis[ck]|(?:Input|Hardware|System)\s+Diagnostics?|Service\s+Test|Service\s+Cart(?:ridge)?|Service\s+Program|Service\s+Dis[ck]|Test\s+Cart(?:ridge)?|Test\s+Cassette|Test\s+Program|Test\s+Suite|Test\s+ROM|Test\s+Dis[ck]|Test\s+Station|Control\s+Deck\s+Test(?:er)?|Soft\s+Checker|Check\s+Program|Development\s+Card|Controller\s+Test|(?:Gesture|Joypad|Gamepad|Button)\s+Test|Sound\s*Test(?:er)?|Audio\s+Test|Video\s+Test|Display\s+Test|Interlace\s+Test|DMA\s+Test|(?<!Photographic\s+)Memory\s+Test(?!\s+with\b)|Hardware\s+Test|System\s+Test|Port\s+Test|NTF\s*2|Burn[- ]In(?:\s+(?:Test|Cart(?:ridge)?))?|Aging\s+(?:Test|Cart(?:ridge)?|Program|Ver\.?(?:\s*[\d.]+)?)|Palette\s+Tool\s+Test|Sprite\s+Engine\s+Test|Graphics\s+Modes\s+Test|Randomization\s+Test|Stress\s+Test|Charge\s+Check|Save\s+Dev\s+Test|Paddle\s+Test|Keypad\s+Delay\s+Test|POKEY\s+Test|AtariVox(?:\s+Speech)?\s+Test|Color\s+Bar|Action\s+Replay(?:\s+MAX)?|Pro\s+Action\s+Replay|GameShark|Game\s+Shark|Game\s+Genie|Code\s*Breaker(?!\s*(?:Puzzle|Game)\b)|Xploder|Xterminator|Gold\s+Finger|Swap\s+Magic|FreeLoader|Save\s+Manager|Memory\s+Card\s+Manager|Backup\s+Utility|Format\s+Utility|Transfer\s+Utility|Dis[ck]\s+Utility|System\s+Utility|Setup\s+Utility|Adjustment\s+Dis[ck]|Demonstration\s+Dis[ck]|Network\s+Access\s+Disc|Network\s+Startup\s+Disc|Broadband\s+Navigator)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public static bool IsTestOrUtility(string title, string releaseTitle = null, IEnumerable<string> dumpTags = null, string verificationSource = null)
        {
            if (!string.IsNullOrWhiteSpace(verificationSource) && (
                verificationSource.Contains("Tools & Service", StringComparison.OrdinalIgnoreCase) ||
                verificationSource.Contains("Tools & Test", StringComparison.OrdinalIgnoreCase) ||
                verificationSource.Contains("Service Test", StringComparison.OrdinalIgnoreCase) ||
                verificationSource.Contains("Test Carts", StringComparison.OrdinalIgnoreCase) ||
                verificationSource.Contains("Utilities", StringComparison.OrdinalIgnoreCase) ||
                verificationSource.Contains("Diagnostic", StringComparison.OrdinalIgnoreCase) ||
                verificationSource.EndsWith(" Channel", StringComparison.OrdinalIgnoreCase) ||
                verificationSource.EndsWith("| Channel", StringComparison.OrdinalIgnoreCase) ||
                verificationSource.Contains("| Channel|", StringComparison.OrdinalIgnoreCase) ||
                verificationSource.Contains("| Channels", StringComparison.OrdinalIgnoreCase) ||
                verificationSource.Contains("/Channels/", StringComparison.OrdinalIgnoreCase) ||
                verificationSource.Contains("\\Channels\\", StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }

            if (dumpTags != null && dumpTags.Any(t =>
                t.Equals("Test", StringComparison.OrdinalIgnoreCase) ||
                t.Equals("Utility", StringComparison.OrdinalIgnoreCase) ||
                t.Equals("Utilities", StringComparison.OrdinalIgnoreCase) ||
                t.Equals("Diagnostic", StringComparison.OrdinalIgnoreCase) ||
                t.Equals("Channel", StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }

            var texts = new[] { title, releaseTitle };
            foreach (var text in texts)
            {
                if (string.IsNullOrWhiteSpace(text))
                {
                    continue;
                }

                if (text.Contains("/Tools & Service", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("\\Tools & Service", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("/Tools & Test", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("\\Tools & Test", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("/Utilities/", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("\\Utilities\\", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("/Diagnostics/", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("\\Diagnostics\\", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("(Channel)", StringComparison.OrdinalIgnoreCase) ||
                    TestOrUtilityRegex.IsMatch(text))
                {
                    return true;
                }
            }

            return false;
        }

        private static readonly Regex FamitsuWaveRegex = new(
            @"^Famitsu\s+Wave(?:\s+DVD)?(?:\s*[-:,–—]\s*|\s+)(?<rest>.+)$",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex MagazineVolIssueRegex = new(
            @"^(?<base>.+?)(?:\s*[-:,–—]\s*|\s+)(?:Vol(?:ume)?\.?\s*(?<vol>[A-Za-z0-9]+(?:\.\d+)?))(?:\s*[-:,–—]\s*|\s+)(?:Issue|Iss\.?|No\.?|Number|Nr\.?|#)\s*#?(?<issue>[A-Za-z0-9]+(?:\.[A-Za-z0-9]+)?)(?:\s*[-:,–—]\s*(?<date>(?:Jan(?:uary)?|Feb(?:ruary)?|Mar(?:ch)?|Apr(?:il)?|May|Jun(?:e)?|Jul(?:y)?|Aug(?:ust)?|Sep(?:tember)?|Sept|Oct(?:ober)?|Nov(?:ember)?|Dec(?:ember)?)\s+\d{4}))?(?:\s+.*)?$",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex MagazineExplicitIssueRegex = new(
            @"^(?<base>.+?)(?:\s*[-:,–—]\s*|\s+)(?:Issue|Iss\.?|No\.?|Number|Nr\.?|#)\s*#?(?<issue>[A-Za-z0-9]+(?:\.[A-Za-z0-9]+)?)(?:\s*[-:,–—]\s*(?<date>(?:Jan(?:uary)?|Feb(?:ruary)?|Mar(?:ch)?|Apr(?:il)?|May|Jun(?:e)?|Jul(?:y)?|Aug(?:ust)?|Sep(?:tember)?|Sept|Oct(?:ober)?|Nov(?:ember)?|Dec(?:ember)?)\s+\d{4}))?(?:\s*\((?<parenDate>[^)]+)\))?$",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex MagazineDiscOrVolRegex = new(
            @"^(?<base>.+?)(?:\s*[-:,–—]\s*|\s+)(?:Cover\s*Dis[ck]|Companion\s*Dis[ck]|Sampler\s*Dis[ck]|Demo\s*Dis[ck]|Demo|Vol(?:ume)?\.?|v(?=\d))\s*#?(?<issue>\d+(?:\.\d+)?)(?:\s*[-:,–—]\s*(?<extra>.+))?$|^(?<base2>.+?)\s+D(?<issue2>\d{1,3})$",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex MagazineDateIssueRegex = new(
            @"^(?<base>.+?)(?:\s*[-:,–—]\s*|\s+)(?<date>(?:(?:Jampack|Vol(?:ume)?\.?)\s+)?(?:Jan(?:uary)?|Feb(?:ruary)?|Mar(?:ch)?|Apr(?:il)?|May|Jun(?:e)?|Jul(?:y)?|Aug(?:ust)?|Sep(?:tember)?|Sept|Oct(?:ober)?|Nov(?:ember)?|Dec(?:ember)?|Spring|Summer|Fall|Autumn|Winter)(?:\s*[-/]?\s*(?:'?\d{2,4}))|\d{4}[-\s]?nen(?:\s*\d{1,2}[-\s]?gatsugou)?|\d{4}[-.\s]\d{1,2}(?:[-.]\d{1,2})?|\d{2}[-.]\d{4})$",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex LeadingIssuePrefixRegex = new(
            @"^(?:Issue|Iss\.?|No\.?|Number|Nr\.?|#)\s*#?",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex MagazineKnownExtRegex = new(
            @"\.(?:zip|7z|rar|tar|gz|bz2|chd|rvz|cue|bin|iso|gdi|cdi|ccd|img|mds|mdf|m3u|nes|unf|fds|sfc|smc|gba|gbc|gb|nds|dsi|3ds|cia|cci|n64|z64|v64|md|gen|smd|32x|pce|sgx|sms|gg|a26|a52|a78|lnx|j64|jag|ngp|ngc|ws|wsc|vb|col|int|vec|rom|pbp|cso|nsp|xci|nsz)$",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex TrailingParenOrBracketRegex = new(
            @"\s*(?:\([^()]*\)|\[[^\[\]]*\])\s*$",
            RegexOptions.Compiled);

        public static bool TryExtractMagazineIssueLabel(string title, out string baseTitle, out string issueLabel)
        {
            baseTitle = null;
            issueLabel = null;

            if (string.IsNullOrWhiteSpace(title))
            {
                return false;
            }

            var trimmed = title.Trim();
            var cleaned = MagazineKnownExtRegex.Replace(trimmed, string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(cleaned))
            {
                cleaned = trimmed;
            }

            while (TrailingParenOrBracketRegex.IsMatch(cleaned))
            {
                var next = TrailingParenOrBracketRegex.Replace(cleaned, string.Empty).Trim();
                if (string.IsNullOrWhiteSpace(next) || next.Length == cleaned.Length)
                {
                    break;
                }

                cleaned = next;
            }

            var famitsuMatch = FamitsuWaveRegex.Match(cleaned);
            if (famitsuMatch.Success)
            {
                baseTitle = "Famitsu Wave";
                var rest = LeadingIssuePrefixRegex.Replace(famitsuMatch.Groups["rest"].Value.Trim(), string.Empty).Trim(' ', '-', ':', ',', '–', '—');
                issueLabel = string.IsNullOrWhiteSpace(rest) ? "Issue" : $"Issue {rest}";
                return true;
            }

            var volIssue = MagazineVolIssueRegex.Match(cleaned);
            if (volIssue.Success)
            {
                baseTitle = volIssue.Groups["base"].Value.Trim(' ', '-', ':', ',', '–', '—');
                var vol = volIssue.Groups["vol"].Value.Trim();
                var iss = volIssue.Groups["issue"].Value.Trim();
                var date = volIssue.Groups["date"].Value.Trim();
                issueLabel = string.IsNullOrWhiteSpace(date)
                    ? $"Issue {iss} (Vol. {vol})"
                    : $"Issue {iss} (Vol. {vol}, {date})";
                return !string.IsNullOrWhiteSpace(baseTitle);
            }

            var explicitIssue = MagazineExplicitIssueRegex.Match(cleaned);
            if (explicitIssue.Success)
            {
                baseTitle = explicitIssue.Groups["base"].Value.Trim(' ', '-', ':', ',', '–', '—');
                var iss = explicitIssue.Groups["issue"].Value.Trim();
                var date = !string.IsNullOrWhiteSpace(explicitIssue.Groups["date"].Value)
                    ? explicitIssue.Groups["date"].Value.Trim()
                    : explicitIssue.Groups["parenDate"].Value.Trim();
                issueLabel = string.IsNullOrWhiteSpace(date)
                    ? $"Issue {iss}"
                    : $"Issue {iss} ({date})";
                return !string.IsNullOrWhiteSpace(baseTitle);
            }

            var discOrVol = MagazineDiscOrVolRegex.Match(cleaned);
            if (discOrVol.Success)
            {
                var rawBase = !string.IsNullOrWhiteSpace(discOrVol.Groups["base"].Value)
                    ? discOrVol.Groups["base"].Value
                    : discOrVol.Groups["base2"].Value;
                var rawIssue = !string.IsNullOrWhiteSpace(discOrVol.Groups["issue"].Value)
                    ? discOrVol.Groups["issue"].Value
                    : discOrVol.Groups["issue2"].Value;

                baseTitle = rawBase.Trim(' ', '-', ':', ',', '–', '—');
                var iss = rawIssue.Trim();
                var extra = discOrVol.Groups["extra"].Value.Trim();
                issueLabel = string.IsNullOrWhiteSpace(extra)
                    ? $"Issue {iss}"
                    : $"Issue {iss} ({extra})";
                return !string.IsNullOrWhiteSpace(baseTitle);
            }

            var dateMatch = MagazineDateIssueRegex.Match(cleaned);
            if (dateMatch.Success)
            {
                baseTitle = dateMatch.Groups["base"].Value.Trim(' ', '-', ':', ',', '–', '—');
                var dateStr = dateMatch.Groups["date"].Value.Trim();
                issueLabel = $"Issue {dateStr}";
                return !string.IsNullOrWhiteSpace(baseTitle);
            }

            return false;
        }

        private static readonly Regex MagazineOrBookRegex = new(
            @"\(\s*GBA\s+Video\s*\)|\b(?:Magazine|Magazin|Digital\s+Magazine|Interactive\s+Magazine|Cover\s*Dis[ck]|Companion\s+Dis[ck]|Issue\s*#?\s*\d+|Volume\s+\d+\s*-\s*Issue|(?:Magazine|CD-i|Issue).*Vol\.\s*\d+|Vol\.\s*\d+\s*[-:]\s*(?:Issue|Magazine)|CD-?Online|CD-?I\s+World|Accent\s+Health|(?:Music|Electronic\s+Comic|Comic|Story)\s+Book|Songbook|(?:United\s+States|World)\s+Atlas|Time[-\s]+Life(?:\s+Presents)?|(?:Interactive\s+CD\s+Samplers?|CD\s+Samplers?|Demo\s+Samplers?|Game\s+Samplers?|Title\s+Samplers?|Sampler\s+Dis[ck]|Samplers?|Jampack)|Electronic\s+Directory|CD-?Interactive\s+Catalog(?:ue)?|Product\s+Preview|Official\s+(?:PlayStation|Dreamcast|Xbox|Nintendo|Sega|Saturn)\s+Magazine|OPM\s+Issue|OXM\s+(?:Demo\s+)?Dis[ck]|Famitsu\s+(?:Wave(?:\s+DVD)?|Dis[ck]|CD|DVD)|Dengeki\s+PlayStation\s+D|PlayStation\s+Underground)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex DedicatedGameDemoRegex = new(
            @"\((?:Demo(?:\s*[^)]*)?|Kiosk,\s*Demo[^)]*)\)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public static bool IsDedicatedGameDemo(string title, string releaseTitle = null)
        {
            var texts = new[] { title, releaseTitle };
            foreach (var text in texts)
            {
                if (string.IsNullOrWhiteSpace(text))
                {
                    continue;
                }

                if (!MagazineOrBookRegex.IsMatch(text) && DedicatedGameDemoRegex.IsMatch(text))
                {
                    return true;
                }
            }

            return false;
        }

        public static bool IsMagazineOrBook(string title, string releaseTitle = null, IEnumerable<string> dumpTags = null, string verificationSource = null)
        {
            if (IsDedicatedGameDemo(title, releaseTitle))
            {
                return false;
            }

            var isSmdbSource = !string.IsNullOrWhiteSpace(verificationSource) &&
                               (verificationSource.Contains("SMDB", StringComparison.OrdinalIgnoreCase) ||
                                verificationSource.Contains("HTGDB", StringComparison.OrdinalIgnoreCase));

            if (isSmdbSource)
            {
                return (verificationSource.Contains("4 Beta", StringComparison.OrdinalIgnoreCase) &&
                        (verificationSource.Contains("Sample", StringComparison.OrdinalIgnoreCase) ||
                         verificationSource.Contains("Sampler", StringComparison.OrdinalIgnoreCase))) ||
                       verificationSource.Contains("Miscellaneous", StringComparison.OrdinalIgnoreCase) ||
                verificationSource.Contains("Books, Magazines, and Samplers", StringComparison.OrdinalIgnoreCase) ||
                       verificationSource.Contains("/Magazines/", StringComparison.OrdinalIgnoreCase);
            }

            if (!string.IsNullOrWhiteSpace(verificationSource) && (
                verificationSource.Contains("Miscellaneous", StringComparison.OrdinalIgnoreCase) ||
                verificationSource.Contains("Books, Magazines, and Samplers", StringComparison.OrdinalIgnoreCase) ||
                verificationSource.Contains("Magazines", StringComparison.OrdinalIgnoreCase) ||
                verificationSource.Contains("Digital Magazine", StringComparison.OrdinalIgnoreCase) ||
                verificationSource.Contains("Cover Disc", StringComparison.OrdinalIgnoreCase) ||
                verificationSource.Contains("Cover Disk", StringComparison.OrdinalIgnoreCase) ||
                verificationSource.Contains("Samplers", StringComparison.OrdinalIgnoreCase) ||
                verificationSource.Contains("Sampler", StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }

            if (dumpTags != null && dumpTags.Any(t =>
                t.Equals("Magazine", StringComparison.OrdinalIgnoreCase) ||
                t.Equals("Book", StringComparison.OrdinalIgnoreCase) ||
                t.Equals("Sampler", StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }

            var texts = new[] { title, releaseTitle };
            foreach (var text in texts)
            {
                if (string.IsNullOrWhiteSpace(text))
                {
                    continue;
                }

                if (text.Contains("/Miscellaneous/", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("\\Miscellaneous\\", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("/Books, Magazines, and Samplers/", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("\\Books, Magazines, and Samplers\\", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("/Samplers/", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("\\Samplers\\", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("/Magazines/", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("\\Magazines\\", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("/Books/", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("\\Books\\", StringComparison.OrdinalIgnoreCase) ||
                    MagazineOrBookRegex.IsMatch(text))
                {
                    return true;
                }
            }

            return false;
        }

        private static string ExtractVerificationCategoryPrefix(string verificationSource)
        {
            if (string.IsNullOrWhiteSpace(verificationSource))
            {
                return verificationSource;
            }

            var pipeIndex = verificationSource.IndexOf('|');
            return pipeIndex >= 0 ? verificationSource.Substring(0, pipeIndex).Trim() : verificationSource.Trim();
        }

        private static bool IsGenericHtgdbCategoryPrefix(string verificationSource)
        {
            if (string.IsNullOrWhiteSpace(verificationSource) || verificationSource.IndexOf('|') < 0)
            {
                return false;
            }

            var prefix = ExtractVerificationCategoryPrefix(verificationSource);
            return string.Equals(prefix, "HTGDB", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(prefix, "SMDB", StringComparison.OrdinalIgnoreCase) ||
                   prefix.StartsWith("SmokeMonster", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsSufamiTurboBundledBiosGame(string value)
        {
            return !string.IsNullOrWhiteSpace(value) &&
                   value.Contains("+ ST BIOS", StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsAftermarket(string title, string releaseTitle = null, IEnumerable<string> dumpTags = null, string verificationSource = null)
        {
            if (dumpTags != null && dumpTags.Any(t => t.Equals("Aftermarket", StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }

            var texts = new[] { title, releaseTitle };
            foreach (var text in texts)
            {
                if (string.IsNullOrWhiteSpace(text))
                {
                    continue;
                }

                if (text.Contains("Aftermarket", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("/Aftermarket/", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("\\Aftermarket\\", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("RetroUSB", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("8-Bit Xmas", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("8 BIT XMAS", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            if (IsDedicatedGameDemo(title, releaseTitle) && IsGenericHtgdbCategoryPrefix(verificationSource))
            {
                return false;
            }

            if (!string.IsNullOrWhiteSpace(verificationSource) &&
                verificationSource.Contains("Aftermarket", StringComparison.OrdinalIgnoreCase) &&
                !verificationSource.Contains("Homebrew", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            return false;
        }

        public static bool IsHomebrew(string title, string releaseTitle = null, IEnumerable<string> dumpTags = null, string verificationSource = null)
        {
            var texts = new[] { title, releaseTitle };
            foreach (var text in texts)
            {
                if (string.IsNullOrWhiteSpace(text))
                {
                    continue;
                }

                if (text.Contains("Homebrew", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("Byte-Off", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("NESDev", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("(PD)", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("[PD]", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("Public Domain", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("(GD)", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("[GD]", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("GameDrive", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("(HB)", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("[HB]", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("/Homebrew/", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("\\Homebrew\\", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("/4 Homebrew/", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("\\4 Homebrew\\", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("(Atari ST)", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("(AMIGA)", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            if (IsDedicatedGameDemo(title, releaseTitle) && IsGenericHtgdbCategoryPrefix(verificationSource))
            {
                return false;
            }

            if (!string.IsNullOrWhiteSpace(verificationSource) && (
                verificationSource.Contains("Homebrew", StringComparison.OrdinalIgnoreCase) ||
                verificationSource.Contains("Public Domain", StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }

            return false;
        }

        public static bool IsHomebrewOrAftermarket(string title, string releaseTitle = null, IEnumerable<string> dumpTags = null, string verificationSource = null)
        {
            return IsAftermarket(title, releaseTitle, dumpTags, verificationSource) ||
                   IsHomebrew(title, releaseTitle, dumpTags, verificationSource);
        }

        public static bool IsUnlicensed(string title, string releaseTitle = null, IEnumerable<string> dumpTags = null, string verificationSource = null)
        {
            var texts = new[] { title, releaseTitle };
            foreach (var text in texts)
            {
                if (string.IsNullOrWhiteSpace(text))
                {
                    continue;
                }

                if (text.Contains("(Unl", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("[Unl", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("Unlicensed", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("(Pirate", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("[Pirate", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("Pirate Cart", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("Pirate Multicart", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("/Pirate/", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("\\Pirate\\", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("(Bootleg", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("[Bootleg", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("/Bootleg/", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("\\Bootleg\\", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("Bootleg Cart", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("Bootleg Multicart", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("(Demake", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("[Demake", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("/Unlicensed/", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("\\Unlicensed\\", StringComparison.OrdinalIgnoreCase) ||
                    PirateTagRegex.IsMatch(text))
                {
                    return true;
                }
            }

            if (IsDedicatedGameDemo(title, releaseTitle) && IsGenericHtgdbCategoryPrefix(verificationSource))
            {
                return false;
            }

            if (!string.IsNullOrWhiteSpace(verificationSource) && (
                verificationSource.Contains("Unlicensed", StringComparison.OrdinalIgnoreCase) ||
                verificationSource.Contains("Pirate", StringComparison.OrdinalIgnoreCase) ||
                verificationSource.Contains("Bootleg", StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }

            return false;
        }

        private static readonly Regex BiosTitleRegex = new(
            @"(?:\bBIOS\b|\bFirmware\b|\bBoot[\s_-]?ROMs?\b|\bBoot[\s_-]?Image\b|\bBoot[\s_-]?Strap\b|\bBootstrap\b|\bBoot[\s_-]?Loader\b|\bBootloader\b|\bBoot[\s_-]?Dis[ck]\b|\bBoot[\s_-]?CD\b|\bBoot[\s_-]?Cart(?:ridge)?\b|\b(?:64DD|GameCube|GC|Nintendo|System|Boot)\s+IPL\b|\bIPL\s*(?:ROM|v?\d|Rev\b|\(|\[)|\bSystem\s+(?:ROM|Software|Menu|Update|BIOS|Firmware)\b|\b(?:Super\s+)?CD-ROM2?\s+System\b|\bSuper\s+System\s+Card\b|\bSystem\s+Card\s*(?:v?\d|\(|\[)|\bGames\s+Express\s+CD\s+Card\b|\bExecutive\s+ROM\b|\bKickstart\s*(?:v?\d|ROM|\()|\bCD32\s+Extended\s+ROM\b|\bExtended\s+ROM\b|\b(?:OS|Kernel|Monitor)\s+ROM\b|\bUniverse\s+BIOS\b|\bUniBIOS\b)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex PlayStationBiosFileRegex = new(
            @"^scph\d{4,5}(?:\.[a-z0-9]+)?$",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public static bool IsBios(string title, string releaseTitle = null, IEnumerable<string> dumpTags = null, string verificationSource = null)
        {
            if (!string.IsNullOrWhiteSpace(verificationSource))
            {
                var sourceForCheck = IsSufamiTurboBundledBiosGame(verificationSource) &&
                                     !verificationSource.Contains("/BIOS/", StringComparison.OrdinalIgnoreCase) &&
                                     !verificationSource.Contains("\\BIOS\\", StringComparison.OrdinalIgnoreCase)
                    ? verificationSource.Replace("+ ST BIOS", string.Empty, StringComparison.OrdinalIgnoreCase)
                    : verificationSource;

                if (sourceForCheck.Contains("BIOS", StringComparison.OrdinalIgnoreCase) ||
                    sourceForCheck.Contains("Firmware", StringComparison.OrdinalIgnoreCase) ||
                    sourceForCheck.Contains("Boot ROM", StringComparison.OrdinalIgnoreCase) ||
                    sourceForCheck.Contains("BootROM", StringComparison.OrdinalIgnoreCase) ||
                    sourceForCheck.Contains("Boot Image", StringComparison.OrdinalIgnoreCase) ||
                    sourceForCheck.Contains("System ROM", StringComparison.OrdinalIgnoreCase) ||
                    sourceForCheck.Contains("System Software", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            if (dumpTags != null && dumpTags.Any(t =>
                t.Equals("BIOS", StringComparison.OrdinalIgnoreCase) ||
                t.Equals("Firmware", StringComparison.OrdinalIgnoreCase) ||
                t.Equals("Boot ROM", StringComparison.OrdinalIgnoreCase) ||
                t.Equals("BootROM", StringComparison.OrdinalIgnoreCase) ||
                t.Equals("IPL", StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }

            var texts = new[] { title, releaseTitle };
            foreach (var rawText in texts)
            {
                if (string.IsNullOrWhiteSpace(rawText))
                {
                    continue;
                }

                var text = IsSufamiTurboBundledBiosGame(rawText) &&
                           !rawText.Contains("/BIOS/", StringComparison.OrdinalIgnoreCase) &&
                           !rawText.Contains("\\BIOS\\", StringComparison.OrdinalIgnoreCase)
                    ? rawText.Replace("+ ST BIOS", string.Empty, StringComparison.OrdinalIgnoreCase)
                    : rawText;

                if (text.StartsWith("[BIOS]", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("(BIOS)", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("[BIOS]", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("(Firmware)", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("[Firmware]", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("Boot ROM", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("System BIOS", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("Neo Geo BIOS", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("NeoGeo BIOS", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("/BIOS/", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("\\BIOS\\", StringComparison.OrdinalIgnoreCase) ||
                    text.EndsWith("/BIOS", StringComparison.OrdinalIgnoreCase) ||
                    text.EndsWith("\\BIOS", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("/Firmware/", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("\\Firmware\\", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("/Boot ROM/", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("\\Boot ROM\\", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("/BootROM/", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("\\BootROM\\", StringComparison.OrdinalIgnoreCase) ||
                    text.StartsWith("bios_", StringComparison.OrdinalIgnoreCase) ||
                    text.StartsWith("uni-bios", StringComparison.OrdinalIgnoreCase) ||
                    text.StartsWith("unibios", StringComparison.OrdinalIgnoreCase) ||
                    text.EndsWith(".ipl", StringComparison.OrdinalIgnoreCase) ||
                    BiosTitleRegex.IsMatch(text) ||
                    IsKnownBiosFileName(text) ||
                    text.Equals("disksys.rom", StringComparison.OrdinalIgnoreCase) ||
                    text.Equals("cd_bios.rom", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        private static readonly HashSet<string> KnownConsoleBiosFileNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "gb_bios.bin",
            "gb_bios",
            "gbc_bios.bin",
            "gbc_bios",
            "gba_bios.bin",
            "gba_bios",
            "sgb_bios.bin",
            "sgb_bios",
            "sgb2_bios.bin",
            "sgb2_bios",
            "dmg_boot.bin",
            "dmg_boot",
            "cgb_boot.bin",
            "cgb_boot",
            "agb_boot.bin",
            "agb_boot",
            "sgb_boot.bin",
            "sgb_boot",
            "bios7.bin",
            "bios9.bin",
            "bios7i.bin",
            "bios9i.bin",
            "firmware.bin",
            "boot9.bin",
            "boot11.bin",
            "dc_boot.bin",
            "dc_boot",
            "dc_flash.bin",
            "dc_flash",
            "sega_101.bin",
            "mpr-17933.bin",
            "syscard1.pce",
            "syscard1",
            "syscard2.pce",
            "syscard2",
            "syscard3.pce",
            "syscard3",
            "gexpress.pce",
            "pcfx.rom",
            "pcfxga.rom",
            "lynxboot.img",
            "lynxboot",
            "jagboot.rom",
            "jagboot",
            "jagcd.rom",
            "jagcd",
            "5200.rom",
            "coleco.rom",
            "exec.bin",
            "grom.bin",
            "ecs.bin",
            "o2rom.bin",
            "o2rom",
            "fastboot.vec",
            "sl31253.bin",
            "sl31254.bin",
            "sl90025.bin",
            "panafz1.bin",
            "panafz1",
            "panafz10.bin",
            "panafz10",
            "goldstar.bin",
            "sanyotry.bin",
            "cdimono1.zip",
            "cdimono1",
            "cdimono2.zip",
            "cdimono2",
            "cdibios.zip",
            "cdibios",
            "kick40060.cd32",
            "kick40060.cd32.ext",
            "cd32.rom",
            "psxonpsp660.bin",
            "psxonpsp660",
            "ps3updat.pup",
            "psp2updat.pup",
            "bios.min",
            "bios.gg",
            "bioscv.rom",
            "bioscv",
            "ipl.bin",
            "64dd_ipl.bin",
            "64dd_ipl",
            "bs-x.bin",
            "disksys.rom",
            "cd_bios.rom"
        };

        private static readonly HashSet<string> NeoGeoBiosNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "neogeo",
            "neogeo.zip",
            "neocdz.zip",
            "neocd.bin",
            "neocd_f.rom",
            "neocd_sf.rom",
            "neocd_t.rom",
            "neocd_st.rom",
            "neocd_z.rom",
            "neocd_sz.rom",
            "front-sp1.bin",
            "top-sp1.bin",
            "sp-s2.sp1",
            "sp-s3.sp1",
            "sp-e.sp1",
            "sp-j2.sp1",
            "sp-j3.rom",
            "sp-1v1_3db8c",
            "sp-1v1_3db8c.bin",
            "sp-45",
            "sp-45.sp1",
            "sp-u2",
            "sp-u2.sp1",
            "sp1-j3",
            "sp1-j3.bin",
            "sp1-j3.rom",
            "sp1-u3",
            "sp1-u3.bin",
            "sp1-u3.rom",
            "sp1-u4",
            "sp1-u4.bin",
            "sp1-u4.rom",
            "sp1.jipan.1024",
            "asia-s3",
            "asia-s3.rom",
            "vs-bios",
            "vs-bios.rom",
            "aes-bios",
            "aes-bios.bin",
            "japan-j3",
            "japan-j3.bin",
            "usa_2slt",
            "usa_2slt.bin",
            "000-lo",
            "000-lo.lo",
            "ng-lo",
            "ng-lo.rom",
            "ng-sfix",
            "ng-sfix.rom",
            "ng-sm1",
            "ng-sm1.rom",
            "sfix",
            "sfix.sfix",
            "sm1",
            "sm1.sm1",
            "srom",
            "srom.bin",
            "srom.rom",
            "neopen.bios"
        };

        private static bool IsKnownBiosFileName(string text)
        {
            var trimmed = text.Trim();
            var normalizedPath = trimmed.Replace('\\', '/');
            var fileName = Path.GetFileName(normalizedPath);
            var fileNameNoExt = Path.GetFileNameWithoutExtension(normalizedPath);
            return NeoGeoBiosNames.Contains(fileName) ||
                   NeoGeoBiosNames.Contains(fileNameNoExt) ||
                   NeoGeoBiosNames.Contains(trimmed) ||
                   KnownConsoleBiosFileNames.Contains(fileName) ||
                   KnownConsoleBiosFileNames.Contains(fileNameNoExt) ||
                   KnownConsoleBiosFileNames.Contains(trimmed) ||
                   PlayStationBiosFileRegex.IsMatch(fileName) ||
                   PlayStationBiosFileRegex.IsMatch(fileNameNoExt);
        }
    }
}
