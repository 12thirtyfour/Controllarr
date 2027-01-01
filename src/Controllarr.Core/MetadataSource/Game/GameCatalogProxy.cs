using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Controllarr.Common.Http;
using Controllarr.Core.Dat;
using Controllarr.Core.Exceptions;
using Controllarr.Core.Games;
using Controllarr.Core.Games.RetroAchievements;
using Controllarr.Core.Languages;
using Controllarr.Core.MediaCover;
using Controllarr.Core.Parser;
using Controllarr.Core.Platforms;
using NLog;

namespace Controllarr.Core.MetadataSource.Game
{
    public partial class GameCatalogProxy : IGameCatalogService, IProvidePlatformInfo, ISearchForNewPlatforms
    {
        public const int RegionUnlicensed = 0;
        public const int RegionUsa = 1;
        public const int RegionEurope = 2;
        public const int RegionJapan = 3;
        public const int RegionOtherRegions = 4;
        public const int RegionAftermarketAndHomebrew = 5;
        public const int RegionRomHacks = 6;
        public const int RegionUtilities = 7;
        public const int RegionBooksMagazinesAndSamplers = 8;
        public const int RegionTranslations = 9;
        public const int RegionBios = 99;

        private const int MaxCachedPlatformCatalogs = 4;
        private const int MaxRemoteArchiveCacheEntries = 4;
        private const int MaxReleaseYearLookupCacheEntries = 8;

        private const string ExcludedReleaseEditionPattern =
            @"Retro-?Bit\s+Generations|Pixel[\s-]?Heart|Evercade|Capcom[\s-]?Town|Capcom\s+Classics\s+Mini\s+Mix|Namco\s+Museum\s+Archives(?:\s+Vol\.?\s*\d+)?|Namcot\s+Collection|Castlevania\s+(?:Anniversary|Advance|Dominus)\s+Collection|Contra\s+Anniversary\s+Collection|(?:The\s+)?Disney\s+Afternoon\s+Collection|SNK\s+40th\s+Anniversary\s+Collection|Super\s+Bomberman\s+Collection|Mega\s+Man\s+(?:X\s+|Battle\s+Network\s+)?Legacy\s+Collection(?:\s*\d+)?|Marvel\s+MaXimum\s+Collection|(?:TMNT\s+)?Cowabunga\s+Collection|Retro\s+Collection|Arcade\s+Archives|Collection\s+of\s+(?:Mana|SaGa)|Sega\s+(?:Genesis|Mega\s+Drive)\s+Classics|Sega\s+Ages|Sonic\s+(?:Origins|Mega\s+Collection|Gems\s+Collection)|Atari\s+(?:50|Flashback\s+Classics)|QUByte\s+Classics|Limited\s+Run(?:\s+Games)?|Strictly\s+Limited(?:\s+Games)?|iam8bit|CollectorVision|Konami\s+Collector's\s+Series|Blizzard\s+Arcade\s+Collection|Double\s+Dragon\s*&\s*Kunio-kun\s+Retro\s+Brawler\s+Bundle|My\s+Arcade|Super\s+Pocket";

        private static readonly Regex DatGameBlockRegex = new Regex(
            @"game\s*\(\s*name\s+""(?<name>[^""]+)""(?<body>.*?)\r?\n\)",
            RegexOptions.Compiled | RegexOptions.Singleline | RegexOptions.CultureInvariant);

        private static readonly Regex DatRomNameRegex = new Regex(
            @"rom\s*\(\s*name\s+""(?<rom>[^""]+)""",
            RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private static readonly Regex DatRomBlockRegex = new Regex(
            @"rom\s*\((?<rombody>(?:""[^""]*""|[^""\)])*)\)",
            RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private static readonly Regex DatReleaseYearBlockRegex = new Regex(
            @"game\s*\((?<body>[\s\S]*?)\n\)",
            RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private static readonly Regex DatNameOrCommentRegex = new Regex(
            @"(?:comment|name)\s+""(?<name>[^""]+)""",
            RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private static readonly Regex DatReleaseYearRegex = new Regex(
            @"releaseyear\s+""?(?<year>\d{4})""?",
            RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private static readonly Regex DatReleaseMonthRegex = new Regex(
            @"releasemonth\s+""?(?<month>\d{1,2})""?",
            RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private static readonly Regex DatReleaseDayRegex = new Regex(
            @"releaseday\s+""?(?<day>\d{1,2})""?",
            RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private static readonly Regex DatCrcRegex = new Regex(
            @"crc\s+""?([0-9a-fA-F]{8})""?",
            RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private static readonly Regex DatIsBiosRegex = new Regex(
            @"\bisbios\s+""?(?:yes|true|1)""?\b",
            RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private static readonly Regex DatMd5Regex = new Regex(
            @"\bmd5\s+""?([0-9a-fA-F]{32})""?",
            RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private static readonly Regex DatSha1Regex = new Regex(
            @"\bsha1\s+""?([0-9a-fA-F]{40})""?",
            RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private static readonly Regex DatSha256Regex = new Regex(
            @"\bsha256\s+""?([0-9a-fA-F]{64})""?",
            RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private static readonly Regex VirtualConsoleTagRegex = new Regex(
            @"\([^\)]*\b(?:(?:USA|Europe|Japan)\s+)?(?:(?:Wii U|Wii|3DS)\s+)?Virtual Console\b[^\)]*\)",
            RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private static readonly Regex ExcludedReleaseEditionTagRegex = new Regex(
            @"\([^\)]*\b(?:" + ExcludedReleaseEditionPattern + @")\b[^\)]*\)",
            RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private static readonly Regex ExcludedReleaseEditionLabelRegex = new Regex(
            @"\b(?:" + ExcludedReleaseEditionPattern + @")\b",
            RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private static readonly Regex ArtifactTitleIdRegex = new Regex(
            @"^(?:[0-9a-fA-F]{8,}|[0-9a-fA-F]{8}-[0-9a-fA-F]{8}|(?:[0-9a-fA-F]{4,})?TU_[A-Za-z0-9_.]+|(?:[0-9a-fA-F]{4,})?tu[0-9a-fA-F]{6,}(?:_[0-9a-fA-F]+)?|[0-9a-fA-F]{8}(?:00000001|00000002|000B0000|00007000|000D0000).+|(?:\$?su|SystemUpdate)[0-9a-fA-F_]+|[0-9a-fA-F]{8,}_[0-9A-Za-z_]+(?:\.[0-9A-Za-z]+)?)$|\.[0-9A-Za-z]{10,}$",
            RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private static readonly Regex BracketedTextRegex = new Regex(
            @"\([^\)]*\)|\[[^\]]*\]",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        private static readonly Regex StandaloneRegionOrRevTagRegex = new Regex(
            @"^[\(\[\s]*(?:EN|JA|FR|DE|ES|IT|ZH|KO|NL|RU|PT|USA|EUR|JPN|WORLD|ASIA|REV\s*\d+|V[\d.]+)+[\)\]\s]*$",
            RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private static readonly Regex ResidualRevisionRegex = new Regex(
            @"(?:\s*[\(\[]\s*(?:Rev\.?\s*[0-9A-Za-z\.]+|v\d+(?:\.\d+)*[A-Za-z]?|Version\s*[\d\.]+|Alt\s*\d+|PRG\d+|(?:(?:Title\s+Update|Update|Patch|DLC(?:\s+(?:Pack|Content))?|Add-?on|Unlock\s+Key|Additional\s+Content|Downloadable\s+Content|Season\s+Pass)(?:\s*#?\s*v?[\d.]+)?|TU\s*#?\s*\d+(?:\.\d+)*|v?[\d.]+\s*(?:Title\s+Update|Update|Patch)|UPD|Theme|Avatar|Soundtrack))\s*[\)\]]|\s+-\s+(?:Rev\.?\s*[0-9A-Za-z]+|v\d+(?:\.\d+)*[A-Za-z]?|(?:(?:Title\s+Update|Update|Patch|DLC(?:\s+(?:Pack|Content))?|Add-?on|Unlock\s+Key|Additional\s+Content|Downloadable\s+Content|Season\s+Pass)(?:\s*#?\s*v?[\d.]+)?|TU\s*#?\s*\d+(?:\.\d+)*|UPD))$)",
            RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        internal static readonly Regex RevisionTagRegex = new Regex(
            @"\((?<rev>Rev\s*[A-Z0-9\.]+|v\d+[\.\dA-Za-z]*|Version\s*[\d\.]+|Alt\s*\d*|Program\s*ROM\s*[^\)]+|PRG\d+)\)",
            RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private static readonly Regex AltVariantTagRegex = new Regex(
            @"\((?<alt>Alt(?:\s*\d+)?|PRG\s*\d+|Program\s*ROM\s*[^\)]+)\)",
            RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private static readonly Regex EditionVariantTagRegex = new Regex(
            @"\((?<ed>(?:SGB\s+Enhanced|GB\s+Compatible|Rumble\s+Version|No\s+EDC|EDC|Player's\s+Choice|Greatest\s+Hits|Platinum|Best\s+Price|The\s+Best|Collector's\s+Edition|GameCube\s+Edition|Shindou\s+Edition|Special\s+Edition|Limited\s+Edition|Competition\s+Cart|Not\s+for\s+Resale|NFR|Kiosk|Bonus\s+Disc|Save\s+Edition|Debug|NP|Made\s+in\s+Japan|512K|1M|2M|4M|8M|16M|Retro-Bit|Switch\s+Online|Classic\s+Mini|NES\s+Classic|SNES\s+Classic|Animal\s+Crossing|e-Reader(?:\s+Edition)?|FamicomBox)(?:,\s*Switch\s+Online)?)\)",
            RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        internal static readonly Regex UpdateTagRegex = new Regex(
            @"(?:\(|[\s\[])?\b(?<upd>(?:(?:Title\s+Update|Update|Patch|DLC(?:\s+(?:Pack|Content))?|Add-?on|Unlock\s+Key|Additional\s+Content|Downloadable\s+Content|Season\s+Pass)(?:\s*#?\s*v?[\d.]+)?|TU\s*#?\s*\d+(?:\.\d+)*|v?[\d.]+\s*(?:Title\s+Update|Update|Patch)|UPD))\b(?:\)|\])?|\(\s*(?<upd>Theme|Avatar|Soundtrack)\s*\)",
            RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        internal static readonly Regex PatchUpdateTagRegex = new Regex(
            @"(?:\(|[\s\[])?\b(?<upd>(?:(?:Title\s+Update|Update|Patch)(?:\s*#?\s*v?[\d.]+)?|TU\s*#?\s*\d+(?:\.\d+)*|v?[\d.]+\s*(?:Title\s+Update|Update|Patch)|UPD))\b(?:\)|\])?",
            RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        internal static readonly Regex DiscTagRegex = new Regex(
            @"(?:\(|\[)?\b(?<disc>Disc\s*(?<num>\d+(?:\s*of\s*\d+)?)|Disk\s*(?<num>[A-Z0-9]+(?:\s*of\s*\d+)?)|Side\s*(?<num>[A-Z0-9]+(?:\s*of\s*\d+)?))\b(?:\)|\])?",
            RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private static readonly Regex TitleIdTagRegex = new Regex(
            @"\((?<tid>[0-9A-Fa-f]{8})\)",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        private static readonly Regex PreReleaseTagRegex = new Regex(
            @"(?:\((?<pre>Proto[^\)]*|Beta[^\)]*|Sample[^\)]*|Demo[^\)]*)\)|~(?<pre>Proto[^~]*|Beta[^~]*|Sample[^~]*|Demo[^~]*)~)",
            RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private static readonly Regex GeographicRegionTagRegex = new Regex(
            @"\((?:USA|Europe|Japan|World|Asia|Australia|Austria|Belgium|Brazil|Canada|China|Denmark|Finland|France|Germany|Greece|Hong Kong|India|Italy|Korea|Latin America|Mexico|Netherlands|Norway|Poland|Portugal|Russia|Scandinavia|Spain|Sweden|Switzerland|Taiwan|UK|United Kingdom)(?:\s*,\s*(?:USA|Europe|Japan|World|Asia|Australia|Austria|Belgium|Brazil|Canada|China|Denmark|Finland|France|Germany|Greece|Hong Kong|India|Italy|Korea|Latin America|Mexico|Netherlands|Norway|Poland|Portugal|Russia|Scandinavia|Spain|Sweden|Switzerland|Taiwan|UK|United Kingdom))*\)",
            RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private static readonly Regex TrailingLanguageTagRegex = new Regex(
            @"\((?<langs>(?:En|Fr|De|Es|It|Nl|Pt|Sv|Se|No|Da|Dk|Fi|Ja|Jp|Ko|Kr|Zh|Zhcn|Zhtw|Zhhk|Ru|Pl|Ar|Tr|Cs|Hu|El|Ro|Th|Id|Ms|Vi|Hi|He)(?:\s*[,+]\s*(?:En|Fr|De|Es|It|Nl|Pt|Sv|Se|No|Da|Dk|Fi|Ja|Jp|Ko|Kr|Zh|Zhcn|Zhtw|Zhhk|Ru|Pl|Ar|Tr|Cs|Hu|El|Ro|Th|Id|Ms|Vi|Hi|He))*)\)",
            RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private static readonly Regex UnderscoreRegionTokenRegex = new Regex(
            @"(?<=_)(?<reg>US|USA|EU|EUR|JP|JPN)(?=_|$)",
            RegexOptions.Compiled);

        private static readonly Regex SecondaryTrackRegex = new Regex(
            @"(?:(?:^|[\s_\(\[-])Track[-\s_]*(?:0*[2-9]\d*|[1-9]\d+)(?:[\s_\)\]\.-]|$)|[\(\[]\s*Track\s*(?:0*[2-9]\d*|[1-9]\d+)\s*[\)\]])",
            RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private static readonly Regex TrackOneRegex = new Regex(
            @"\s*[\(\[]\s*Track\s*0*1\s*[\)\]]|\s*Track-0*1",
            RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private static readonly Regex StandaloneTrackRegex = new Regex(
            @"^(?:Track|Audio\s*Track|Data\s*Track)\s*\d+$",
            RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private static readonly Regex AudioStemRegex = new Regex(
            @"^(?:(?:\d{1,3}(?:,\s*\d{1,3})*\).+)|(?:0\d[A-Za-z].+))$",
            RegexOptions.Compiled);

        private static readonly Regex BadDumpTagRegex = new Regex(
            @"\[(?:b|o|u)\d*(?:\s+[^\]]*)?\]",
            RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private static readonly Regex DescriptiveHackTokenRegex = new Regex(
            @"(?:\bHack\b|\bTranslation\b|^T[+-]|^tr\s+|^(?:h|t|f)\d*$|^(?:h|t|f)\s+|\bDX\b|\bColor(?:ized|ization)?\b|\bImprovement\b|\bRestoration\b|\bEnhancement\b|\bBugfix\b|\bFix\b|\bPatch\b|\bRandomizer\b|\bRedux\b|\bRebalance\b|\bKaizo\b|\bFastROM\b|\bMSU-?1?\b|(?<![A-Za-z0-9])MD\+(?![A-Za-z0-9])|\bMD\s+Plus\b|\bUncensored\b)",
            RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private static readonly HashSet<string> NonRomOrAudioExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".wav", ".mp3", ".ogg", ".flac", ".ape", ".aac", ".m4a", ".wma",
            ".mid", ".midi", ".mod", ".s3m", ".xm", ".it",
            ".pcm", ".msu", ".bml",
            ".cue", ".sub", ".ccd", ".mds", ".m3u", ".m3u8", ".toc",
            ".txt", ".nfo", ".xml", ".json", ".sfv", ".sha",
            ".dll", ".ocx", ".exe", ".bat", ".cmd", ".ini", ".cfg", ".imp",
            ".ips", ".bps", ".ups", ".xdelta", ".ppf", ".pdf", ".htm", ".html"
        };

        private static readonly HashSet<string> UsaRegionTokens = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "U", "JU", "UE", "USA", "US", "NTSC-U", "NTSC"
        };

        private static readonly HashSet<string> EuropeRegionTokens = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "E", "EUR", "EU", "EUROPE", "PAL", "PAL-R", "GBR", "GB", "UK", "UKV", "UNITED KINGDOM",
            "AUT", "AT", "AUSTRIA", "BEL", "BE", "BELGIUM", "CHE", "CH", "SWITZERLAND",
            "GER", "DEU", "DE", "GERMANY", "FRA", "FR", "FRANCE", "SPA", "ESP", "ES", "SPAIN", "ITA", "IT", "ITALY",
            "HOL", "NLD", "NL", "NETHERLANDS", "RUS", "RUSSIA", "SWE", "SE", "SWEDEN", "NOR", "NO", "NORWAY",
            "DAN", "DEN", "DK", "DENMARK", "FIN", "FI", "FINLAND", "POL", "PL", "POLAND", "POR", "PRT", "PT", "PORTUGAL",
            "SCAN", "SCANDINAVIA", "GRE", "GR", "GREECE", "IE", "IRELAND"
        };

        private static readonly HashSet<string> JapanRegionTokens = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "J", "JPN", "JP", "JAPAN", "NTSC-J"
        };

        private static readonly HashSet<string> WorldRegionTokens = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "W", "WLD", "WORLD", "ALL", "FREE", "REGION FREE", "JUE", "UEJ"
        };

        private static readonly HashSet<string> OtherRegionTokens = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "AUS", "AUSTRALIA", "BRA", "BRAZIL", "CAN", "CANADA", "MEX", "MEXICO", "LATIN AMERICA",
            "KOR", "KR", "KOREA", "NTSC-K", "TWN", "TW", "TAIWAN", "NTSC-T",
            "CHN", "CN", "CHINA", "HKG", "HK", "HONG KONG", "ASI", "AS", "ASIA",
            "ARG", "ARGENTINA", "NZ", "NEW ZEALAND", "IND", "INDIA", "ISR", "ISRAEL",
            "ZAF", "SOUTH AFRICA", "UNK", "UNKNOWN"
        };

        private static readonly HashSet<string> KnownRomExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".nes", ".unh", ".unf", ".fds", ".sfc", ".smc", ".bs", ".z64", ".n64", ".v64", ".ndd",
            ".gb", ".gbc", ".gba", ".nds", ".dsi", ".3ds", ".cia", ".cci", ".nsp", ".xci", ".nsz",
            ".md", ".gen", ".smd", ".32x", ".sms", ".gg", ".sg", ".sf", ".sc", ".sf7", ".pce", ".sgx", ".st", ".raw",
            ".cue", ".bin", ".iso", ".chd", ".rvz", ".gcm", ".ciso", ".wbfs", ".wua", ".wux", ".wud", ".rpx", ".gdi", ".cdi",
            ".cso", ".pbp", ".pkg", ".edat", ".rap", ".vpk", ".xiso", ".xex", ".god", ".gpd", ".a26", ".a52", ".a78", ".lnx", ".j64",
            ".jag", ".neo", ".ngp", ".ngc", ".ws", ".wsc", ".vb", ".col", ".int", ".vec", ".min", ".o2", ".chf",
            ".st2", ".cpr", ".sv", ".tgc", ".fxe", ".gxb", ".hex", ".arduboy", ".pdx", ".p8", ".tic", ".pop", ".uze", ".wasm", ".mgw", ".pc2", ".ccd", ".rom", ".gam", ".zip", ".7z",
            ".wad", ".gnw", ".zso", ".xcz", ".xbe", ".nrg"
        };

        private static readonly Regex OpaqueTokenTitleRegex = new Regex(
            @"^[A-Za-z0-9_-]{24,}$",
            RegexOptions.Compiled);

        private static readonly List<PlatformCatalogEntry> BuiltInPlatforms = BuildPlatforms();
        private static readonly Regex SatellaviewEntryRegex = new Regex(
            @"\b(?:BS|BS-X|Satellaview|SateSupo)\b|St\.?\s*Giga|Digital\s+Magazine\s+Busters\s+BS",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex SuperGrafxEntryRegex = new Regex(
            @"\b(?:SGX|SuperGrafx)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex SufamiTurboEntryRegex = new Regex(
            @"\bSuFami\s*Turbo\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        internal static bool IsSatellaviewEntry(string rawName, string title = null, string romName = null, string smdbPath = null)
        {
            if (!string.IsNullOrWhiteSpace(romName) &&
                romName.Trim().EndsWith(".bs", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            return (!string.IsNullOrWhiteSpace(rawName) && SatellaviewEntryRegex.IsMatch(rawName)) ||
                   (!string.IsNullOrWhiteSpace(title) && SatellaviewEntryRegex.IsMatch(title)) ||
                   (!string.IsNullOrWhiteSpace(romName) && SatellaviewEntryRegex.IsMatch(romName)) ||
                   (!string.IsNullOrWhiteSpace(smdbPath) && SatellaviewEntryRegex.IsMatch(smdbPath));
        }

        internal static bool IsSuperGrafxEntry(string rawName, string title = null, string romName = null, string smdbPath = null)
        {
            if (!string.IsNullOrWhiteSpace(romName) &&
                romName.Trim().EndsWith(".sgx", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            return (!string.IsNullOrWhiteSpace(rawName) && SuperGrafxEntryRegex.IsMatch(rawName)) ||
                   (!string.IsNullOrWhiteSpace(title) && SuperGrafxEntryRegex.IsMatch(title)) ||
                   (!string.IsNullOrWhiteSpace(romName) && SuperGrafxEntryRegex.IsMatch(romName)) ||
                   (!string.IsNullOrWhiteSpace(smdbPath) && SuperGrafxEntryRegex.IsMatch(smdbPath));
        }

        internal static bool IsSufamiTurboEntry(string rawName, string title = null, string romName = null, string smdbPath = null)
        {
            if (!string.IsNullOrWhiteSpace(romName) &&
                romName.Trim().EndsWith(".st", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            return (!string.IsNullOrWhiteSpace(rawName) && SufamiTurboEntryRegex.IsMatch(rawName)) ||
                   (!string.IsNullOrWhiteSpace(title) && SufamiTurboEntryRegex.IsMatch(title)) ||
                   (!string.IsNullOrWhiteSpace(romName) && SufamiTurboEntryRegex.IsMatch(romName)) ||
                   (!string.IsNullOrWhiteSpace(smdbPath) && SufamiTurboEntryRegex.IsMatch(smdbPath));
        }

        private static readonly List<GameCatalogEntry> BuiltInGames = BuildGames();
        private static readonly ConcurrentDictionary<int, GameCatalogEntry> DynamicGames = new ConcurrentDictionary<int, GameCatalogEntry>();
        private static readonly ConcurrentDictionary<string, List<GameCatalogEntry>> SyncedPlatformGamesCache = new ConcurrentDictionary<string, List<GameCatalogEntry>>();
        private static readonly ConcurrentDictionary<string, Dictionary<string, ReleaseDateInfo>> ReleaseYearLookupCache = new ConcurrentDictionary<string, Dictionary<string, ReleaseDateInfo>>(StringComparer.OrdinalIgnoreCase);
        private static readonly ConcurrentDictionary<string, (byte[] Bytes, string Content, DateTime FetchedAtUtc)> RemoteArchiveCache = new ConcurrentDictionary<string, (byte[] Bytes, string Content, DateTime FetchedAtUtc)>(StringComparer.OrdinalIgnoreCase);
        private static readonly Queue<string> SyncedCacheEvictionOrder = new Queue<string>();
        private static readonly Queue<string> RemoteArchiveEvictionOrder = new Queue<string>();
        private static readonly Queue<string> ReleaseYearEvictionOrder = new Queue<string>();
        private static readonly object SyncedCacheLock = new object();
        private static readonly ConcurrentDictionary<int, HashSet<int>> PendingPlatformGameSelections = new ConcurrentDictionary<int, HashSet<int>>();

        private readonly IDatCacheService _datCacheService;
        private readonly IDatParserService _datParserService;
        private readonly IHttpClient _httpClient;
        private readonly IRetroAchievementsService _retroAchievementsService;
        private readonly Logger _logger;

        public GameCatalogProxy(
            IDatCacheService datCacheService,
            IHttpClient httpClient,
            Logger logger,
            IDatParserService datParserService = null,
            IRetroAchievementsService retroAchievementsService = null)
        {
            _datCacheService = datCacheService;
            _httpClient = httpClient;
            _logger = logger;
            _datParserService = datParserService;
            _retroAchievementsService = retroAchievementsService;
        }

        public bool IsGameCatalogId(int catalogId)
        {
            return catalogId >= 100000;
        }

        public bool TryGetGameEntry(int catalogId, out GameCatalogEntry entry)
        {
            entry = BuiltInGames.FirstOrDefault(g => g.CatalogId == catalogId);
            if (entry != null)
            {
                return true;
            }

            return DynamicGames.TryGetValue(catalogId, out entry);
        }

        public bool TryGetPlatformEntry(int catalogId, out PlatformCatalogEntry entry)
        {
            entry = BuiltInPlatforms.FirstOrDefault(p => p.CatalogId == catalogId);
            return entry != null;
        }

        public bool TryGetPlatformEntryBySlug(string slug, out PlatformCatalogEntry entry)
        {
            if (string.IsNullOrWhiteSpace(slug))
            {
                entry = null;
                return false;
            }

            var trimmed = slug.Trim();
            entry = BuiltInPlatforms.FirstOrDefault(p =>
                string.Equals(p.Slug, trimmed, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(p.Name, trimmed, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(p.ShortName, trimmed, StringComparison.OrdinalIgnoreCase) ||
                p.Aliases.Any(a => string.Equals(a, trimmed, StringComparison.OrdinalIgnoreCase)));

            return entry != null;
        }

        public static IReadOnlyList<PlatformCatalogEntry> GetBuiltInPlatforms() => BuiltInPlatforms;

        public static string GetConsoleImageUrl(PlatformCatalogEntry platform)
        {
            return $"/Content/Images/Consoles/{platform.Slug.ToLowerInvariant()}.png";
        }

        public static bool TryResolveBuiltInPlatform(int catalogId, string titleSlug, string title, out PlatformCatalogEntry entry)
        {
            if (catalogId > 0)
            {
                entry = BuiltInPlatforms.FirstOrDefault(p => p.CatalogId == catalogId);
                if (entry != null)
                {
                    return true;
                }
            }

            if (!string.IsNullOrWhiteSpace(titleSlug))
            {
                var trimmedSlug = titleSlug.Trim();
                entry = BuiltInPlatforms.FirstOrDefault(p =>
                    string.Equals(p.Slug, trimmedSlug, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(p.Name, trimmedSlug, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(p.ShortName, trimmedSlug, StringComparison.OrdinalIgnoreCase) ||
                    p.Aliases.Any(a => string.Equals(a, trimmedSlug, StringComparison.OrdinalIgnoreCase)));
                if (entry != null)
                {
                    return true;
                }
            }

            if (!string.IsNullOrWhiteSpace(title))
            {
                var trimmedTitle = title.Trim();
                entry = BuiltInPlatforms.FirstOrDefault(p =>
                    string.Equals(p.Slug, trimmedTitle, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(p.Name, trimmedTitle, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(p.ShortName, trimmedTitle, StringComparison.OrdinalIgnoreCase) ||
                    p.Aliases.Any(a => string.Equals(a, trimmedTitle, StringComparison.OrdinalIgnoreCase)));
                if (entry != null)
                {
                    return true;
                }

                entry = InferPlatformFromText(trimmedTitle);
                if (entry != null)
                {
                    return true;
                }
            }

            if (!string.IsNullOrWhiteSpace(titleSlug))
            {
                entry = InferPlatformFromText(titleSlug.Replace('-', ' ').Replace('_', ' '));
                if (entry != null)
                {
                    return true;
                }
            }

            entry = null;
            return false;
        }

        public static bool EnsureCanonicalPlatformImages(int catalogId, string titleSlug, string title, List<MediaCover.MediaCover> images)
        {
            if (images == null || !TryResolveBuiltInPlatform(catalogId, titleSlug, title, out var platform))
            {
                return false;
            }

            return EnsureCanonicalPlatformImages(platform, images);
        }

        private static bool EnsureCanonicalPlatformImages(PlatformCatalogEntry platform, List<MediaCover.MediaCover> images)
        {
            var canonicalUrl = GetConsoleImageUrl(platform);
            var changed = false;

            foreach (var coverType in new[] { MediaCoverTypes.Poster, MediaCoverTypes.Banner })
            {
                var existing = images.FirstOrDefault(i => i.CoverType == coverType);
                if (existing == null)
                {
                    images.Add(new MediaCover.MediaCover(coverType, canonicalUrl)
                    {
                        Url = canonicalUrl,
                        RemoteUrl = canonicalUrl
                    });
                    changed = true;
                }
                else
                {
                    if (!string.Equals(existing.Url, canonicalUrl, StringComparison.Ordinal) ||
                        !string.Equals(existing.RemoteUrl, canonicalUrl, StringComparison.Ordinal))
                    {
                        existing.Url = canonicalUrl;
                        existing.RemoteUrl = canonicalUrl;
                        changed = true;
                    }
                }
            }

            if (images.RemoveAll(i =>
                i.CoverType == MediaCoverTypes.Fanart &&
                (string.IsNullOrWhiteSpace(i.RemoteUrl) ||
                 !i.RemoteUrl.StartsWith("/Content/Images/", StringComparison.OrdinalIgnoreCase))) > 0)
            {
                changed = true;
            }

            return changed;
        }

        public void RegisterGameSelection(int gameCatalogId)
        {
            if (!TryGetGameEntry(gameCatalogId, out var game))
            {
                return;
            }

            var set = PendingPlatformGameSelections.GetOrAdd(game.PlatformCatalogId, _ => new HashSet<int>());
            lock (set)
            {
                set.Add(game.CatalogId);
            }
        }

        public bool HasPendingGameSelections(int platformCatalogId)
        {
            if (!PendingPlatformGameSelections.TryGetValue(platformCatalogId, out var set))
            {
                return false;
            }

            lock (set)
            {
                return set.Count > 0;
            }
        }

        public HashSet<int> GetSelectedGameIdsForPlatform(int platformCatalogId)
        {
            if (!PendingPlatformGameSelections.TryGetValue(platformCatalogId, out var set))
            {
                return new HashSet<int>();
            }

            lock (set)
            {
                return new HashSet<int>(set);
            }
        }

        public void ClearPendingPlatformSelections(int platformCatalogId)
        {
            PendingPlatformGameSelections.TryRemove(platformCatalogId, out _);
        }

        public void InvalidatePlatformCache(int? platformCatalogId = null)
        {
            if (platformCatalogId.HasValue)
            {
                var prefix = $"{platformCatalogId.Value}:";
                foreach (var key in SyncedPlatformGamesCache.Keys.Where(k => k.StartsWith(prefix)).ToList())
                {
                    SyncedPlatformGamesCache.TryRemove(key, out _);
                }

                foreach (var kvp in DynamicGames.Where(kv => kv.Value.PlatformCatalogId == platformCatalogId.Value).ToList())
                {
                    DynamicGames.TryRemove(kvp.Key, out _);
                }

                InvalidatePlatformHashIndex(platformCatalogId.Value);
            }
            else
            {
                SyncedPlatformGamesCache.Clear();
                DynamicGames.Clear();
                InvalidatePlatformHashIndex();
                RemoteArchiveCache.Clear();
                lock (SyncedCacheLock)
                {
                    SyncedCacheEvictionOrder.Clear();
                    RemoteArchiveEvictionOrder.Clear();
                    ReleaseYearLookupCache.Clear();
                    ReleaseYearEvictionOrder.Clear();
                }
            }
        }

        public int SyncPlatformDatCatalogs(int platformCatalogId, bool forceRefresh = false, string seasonType = null)
        {
            if (!TryGetPlatformEntry(platformCatalogId, out var platform))
            {
                return 0;
            }

            if (forceRefresh)
            {
                InvalidatePlatformCache(platformCatalogId);
            }

            var encryptionPref = ParseEncryptionPreference(seasonType);
            var synced = SyncOnlineCatalogForPlatform(
                platform,
                encryptionPref,
                forceRefresh);

            if (forceRefresh)
            {
                _datCacheService?.PruneEmptyDatFiles();
            }

            return synced?.Count ?? 0;
        }

        public Platforms.Game CreateEpisodeForGame(GameCatalogEntry game, int platformId, bool monitored)
        {
            var hasValidYear = game.ReleaseYear >= 1970 && game.ReleaseYear <= 2035 && game.ReleaseDate.Year >= 1970;
            var releaseDateString = !string.IsNullOrWhiteSpace(game.ReleaseDateString)
                ? game.ReleaseDateString
                : (hasValidYear ? game.ReleaseYear.ToString() : null);

            return new Platforms.Game
            {
                PlatformId = platformId,
                CatalogId = game.CatalogId,
                RegionNumber = game.RegionNumber,
                GameNumber = game.GameNumber,
                AbsoluteGameNumber = game.AbsoluteGameNumber > 0 ? game.AbsoluteGameNumber : game.GameNumber,
                Title = game.Title,
                FinaleType = !string.IsNullOrWhiteSpace(game.RevisionTag) ? game.RevisionTag : "Retail (v1.0)",
                Overview = game.Overview,
                ReleaseDate = releaseDateString,
                ReleaseDateUtc = hasValidYear ? game.ReleaseDate : null,
                Monitored = monitored,
                Ratings = new Ratings { Votes = 100, Value = 9.0m }
            };
        }

        public Tuple<Platform, List<Platforms.Game>> GetSeriesInfo(int catalogId, Language language, string seasonType)
        {
            var encryptionPreference = ParseEncryptionPreference(seasonType);

            if (TryGetGameEntry(catalogId, out var gameEntry) &&
                TryGetPlatformEntry(gameEntry.PlatformCatalogId, out var parentPlatform))
            {
                RegisterGameSelection(gameEntry.CatalogId);
                return BuildPlatformAndGames(parentPlatform, encryptionPreference);
            }

            if (TryGetPlatformEntry(catalogId, out var platformEntry))
            {
                return BuildPlatformAndGames(platformEntry, encryptionPreference);
            }

            if (TryCreateLegacyTestFallbackPlatformEntry(catalogId, out var fallbackPlatform))
            {
                return BuildPlatformAndGames(fallbackPlatform, encryptionPreference);
            }

            throw new SeriesNotFoundException(catalogId);
        }

        public static Games.EncryptionPreference ParseEncryptionPreference(string seasonType)
        {
            if (string.Equals(seasonType, "both", StringComparison.OrdinalIgnoreCase))
            {
                return Games.EncryptionPreference.Both;
            }

            if (string.Equals(seasonType, "encrypted", StringComparison.OrdinalIgnoreCase))
            {
                return Games.EncryptionPreference.Encrypted;
            }

            return Games.EncryptionPreference.NotEncrypted;
        }

        public List<Platform> GetAllPlatforms(Language language)
        {
            return BuiltInPlatforms.Select(MapPlatformToEntity).ToList();
        }

        private static List<Region> BuildDefaultRegions()
        {
            return new List<Region>
            {
                new Region { RegionNumber = RegionUsa, Title = "US", Monitored = true },
                new Region { RegionNumber = RegionEurope, Title = "EUR", Monitored = true },
                new Region { RegionNumber = RegionJapan, Title = "JPN", Monitored = true },
                new Region { RegionNumber = RegionOtherRegions, Title = "Other Regions", Monitored = true },
                new Region { RegionNumber = RegionUnlicensed, Title = "Unlicensed", Monitored = false },
                new Region { RegionNumber = RegionAftermarketAndHomebrew, Title = "Aftermarket & Homebrew", Monitored = false },
                new Region { RegionNumber = RegionTranslations, Title = "Translations", Monitored = false },
                new Region { RegionNumber = RegionRomHacks, Title = "ROM Hacks", Monitored = false },
                new Region { RegionNumber = RegionUtilities, Title = "Utilities", Monitored = false },
                new Region { RegionNumber = RegionBooksMagazinesAndSamplers, Title = "Miscellaneous", Monitored = false }
            };
        }

        private GameCatalogEntry ConvertDatEntryToGameCatalogEntry(DatEntry datEntry)
        {
            if (datEntry == null)
            {
                return null;
            }

            var rawName = !string.IsNullOrWhiteSpace(datEntry.GameName) ? datEntry.GameName : datEntry.RomName;
            if (string.IsNullOrWhiteSpace(rawName))
            {
                return null;
            }

            var platform = InferPlatformFromText($"{datEntry.SmdbPath} {datEntry.RomName}");
            if (platform == null)
            {
                return null;
            }

            var sourceLabel = "No-Intro / Redump DAT";
            if (!string.IsNullOrWhiteSpace(datEntry.SmdbPath))
            {
                var smdbParts = datEntry.SmdbPath.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
                if (smdbParts.Any(IsTranslationSmdbSegment))
                {
                    sourceLabel = "Translations";
                }
                else if (smdbParts.Any(IsRomHackSmdbSegment))
                {
                    sourceLabel = "ROM Hacks";
                }
                else if (smdbParts.Any(s => s.Contains("Aftermarket", StringComparison.OrdinalIgnoreCase)))
                {
                    sourceLabel = "Aftermarket";
                }
                else if (smdbParts.Any(s => s.Contains("Homebrew", StringComparison.OrdinalIgnoreCase)))
                {
                    sourceLabel = "Homebrew";
                }
                else if (smdbParts.Any(s => s.Contains("Unlicensed", StringComparison.OrdinalIgnoreCase) ||
                                           s.Contains("Pirate", StringComparison.OrdinalIgnoreCase) ||
                                           s.Contains("Bootleg", StringComparison.OrdinalIgnoreCase)))
                {
                    sourceLabel = "Unlicensed";
                }
            }

            var entry = CreateCatalogEntryFromNoIntroName(platform, rawName, platform.ReleaseYear, sourceLabel);
            if (entry != null)
            {
                entry.ExpectedCrc32 = datEntry.Crc32;
                entry.ExpectedMd5 = datEntry.Md5;
                entry.ExpectedSha1 = datEntry.Sha1;
                entry.ExpectedSha256 = datEntry.Sha256;
            }

            return entry;
        }

        public static string GetRegionDisplayName(int regionNumber)
        {
            return regionNumber switch
            {
                RegionUsa => "US",
                RegionEurope => "EUR",
                RegionJapan => "JPN",
                RegionOtherRegions => "Other Regions",
                RegionUnlicensed => "Unlicensed",
                RegionAftermarketAndHomebrew => "Aftermarket & Homebrew",
                RegionTranslations => "Translations",
                RegionRomHacks => "ROM Hacks",
                RegionUtilities => "Utilities",
                RegionBooksMagazinesAndSamplers => "Miscellaneous",
                _ => $"Region {regionNumber}"
            };
        }

        public static int GetRegionPriority(int regionNumber)
        {
            return regionNumber switch
            {
                RegionUsa => 1,
                RegionEurope => 2,
                RegionJapan => 3,
                RegionOtherRegions => 4,
                RegionUnlicensed => 5,
                RegionAftermarketAndHomebrew => 6,
                RegionTranslations => 7,
                RegionRomHacks => 8,
                RegionUtilities => 9,
                RegionBooksMagazinesAndSamplers => 10,
                _ => 20 + regionNumber
            };
        }

        private static int ComputeDeterministicGameId(string platformSlug, string title)
        {
            unchecked
            {
                var hash = 17;
                foreach (var ch in $"{platformSlug}:{title}".ToLowerInvariant())
                {
                    hash = (hash * 31) + ch;
                }

                var absHash = hash == int.MinValue ? 0 : Math.Abs(hash);
                return 200000 + (absHash % 700000);
            }
        }

        internal static int ComputeCollisionFallbackGameId(string platformSlug, string title, int attempt)
        {
            var input = $"{platformSlug}:{title}#{attempt}".ToLowerInvariant();
            var hashBytes = SHA256.HashData(Encoding.UTF8.GetBytes(input));
            var raw = BitConverter.ToInt32(hashBytes, 0) & 0x7FFFFFFF;
            return 1000000 + (raw % (int.MaxValue - 1000000));
        }

        private static string BuildLibretroBoxartUrl(string libretroSystem, string noIntroName)
        {
            if (string.IsNullOrWhiteSpace(libretroSystem) || string.IsNullOrWhiteSpace(noIntroName))
            {
                return null;
            }

            var safeName = noIntroName.Replace("&", "_").Replace("/", "_").Replace(":", "_");
            return $"https://thumbnails.libretro.com/{Uri.EscapeDataString(libretroSystem)}/Named_Boxarts/{Uri.EscapeDataString(safeName)}.png";
        }

        public static string GetRegionFolderName(int regionNumber)
        {
            return regionNumber switch
            {
                RegionUnlicensed => "Unlicensed",
                RegionUsa => "US",
                RegionEurope => "EUR",
                RegionJapan => "JPN",
                RegionOtherRegions => "Other Regions",
                RegionAftermarketAndHomebrew => "Aftermarket & Homebrew",
                RegionRomHacks => "ROM Hacks",
                RegionUtilities => "Utilities",
                RegionBooksMagazinesAndSamplers => "Miscellaneous",
                RegionTranslations => "Translations",
                RegionBios => "BIOS",
                _ => "Other Regions"
            };
        }

        public static string ResolveCanonicalRegionFolderForRom(string relativeOrFullPath, string fileName)
        {
            var effectiveFileName = !string.IsNullOrWhiteSpace(fileName)
                ? fileName
                : Path.GetFileName(relativeOrFullPath ?? string.Empty);

            if (!string.IsNullOrWhiteSpace(effectiveFileName) &&
                (effectiveFileName.StartsWith("[BIOS]", StringComparison.OrdinalIgnoreCase) ||
                 RegionHelper.IsBios(effectiveFileName, null, null, relativeOrFullPath)))
            {
                return "BIOS";
            }

            if (!string.IsNullOrWhiteSpace(relativeOrFullPath))
            {
                var segments = relativeOrFullPath
                    .Replace('\\', '/')
                    .Split('/', StringSplitOptions.RemoveEmptyEntries);

                if (segments.Any(s => s.Equals("BIOS", StringComparison.OrdinalIgnoreCase)))
                {
                    return "BIOS";
                }
            }

            var noIntroBase = Path.GetFileNameWithoutExtension(effectiveFileName ?? string.Empty);
            var parsed = RomParser.ParseRomName(effectiveFileName ?? string.Empty);
            var regionNumber = ClassifyRegionAndCategory(noIntroBase, parsed, relativeOrFullPath);

            return GetRegionFolderName(regionNumber);
        }
    }
}
