using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Controllarr.Common.Extensions;
using Controllarr.Core.Games;

namespace Controllarr.Core.MetadataSource.Game
{
    public partial class GameCatalogProxy
    {
        public static bool IsEncryptedVersion(string revisionTag, string noIntroNameOrTitle = null)
        {
            if (!string.IsNullOrWhiteSpace(revisionTag) &&
                revisionTag.Contains("Encrypted", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (!string.IsNullOrWhiteSpace(noIntroNameOrTitle) &&
                noIntroNameOrTitle.Contains("(Encrypted", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            return false;
        }

        public static bool IsUpdateVersion(string revisionTag, string noIntroNameOrTitle = null)
        {
            if (!string.IsNullOrWhiteSpace(revisionTag) && UpdateTagRegex.IsMatch(revisionTag))
            {
                return true;
            }

            if (!string.IsNullOrWhiteSpace(noIntroNameOrTitle) && UpdateTagRegex.IsMatch(noIntroNameOrTitle))
            {
                return true;
            }

            return false;
        }

        public static bool IsPatchUpdateVersion(string revisionTag, string noIntroNameOrTitle = null)
        {
            if (!string.IsNullOrWhiteSpace(revisionTag) && PatchUpdateTagRegex.IsMatch(revisionTag))
            {
                return true;
            }

            if (!string.IsNullOrWhiteSpace(noIntroNameOrTitle) && PatchUpdateTagRegex.IsMatch(noIntroNameOrTitle))
            {
                return true;
            }

            return false;
        }

        private static int? ExtractDiscNumber(string revisionTag, string noIntroName)
        {
            var match = DiscTagRegex.Match(noIntroName ?? string.Empty);
            if (!match.Success && !string.IsNullOrWhiteSpace(revisionTag))
            {
                match = DiscTagRegex.Match(revisionTag);
            }

            if (match.Success)
            {
                var numStr = match.Groups["num"].Value;
                if (int.TryParse(numStr, out var num))
                {
                    return num;
                }

                if (!string.IsNullOrWhiteSpace(numStr) && numStr.Length == 1 && char.IsLetter(numStr[0]))
                {
                    return char.ToUpperInvariant(numStr[0]) - 'A' + 1;
                }

                return 1;
            }

            return null;
        }

        internal static string ExtractVersionOnly(string revisionTag, string noIntroName = null)
        {
            var raw = revisionTag ?? string.Empty;
            var withoutDisc = DiscTagRegex.Replace(raw, string.Empty).Trim(' ', ',', '-', '•');
            if (string.IsNullOrWhiteSpace(withoutDisc))
            {
                if (!string.IsNullOrWhiteSpace(noIntroName))
                {
                    var cleanNoIntro = DiscTagRegex.Replace(noIntroName, string.Empty);
                    var updMatch = UpdateTagRegex.Match(cleanNoIntro);
                    if (updMatch.Success)
                    {
                        return updMatch.Groups["upd"].Value.Trim();
                    }

                    var revMatch = RevisionTagRegex.Match(cleanNoIntro);
                    if (revMatch.Success)
                    {
                        return revMatch.Groups["rev"].Value.Trim();
                    }
                }

                return "Retail (v1.0)";
            }

            return withoutDisc;
        }

        private static HashSet<int> GetDefaultMonitoredGameIds(
            List<GameCatalogEntry> games,
            Games.EncryptionPreference encryptionPreference)
        {
            var monitoredIds = new HashSet<int>();

            foreach (var group in games.GroupBy(g => $"{g.RegionNumber}:{DiscTagRegex.Replace(g.BaseTitle ?? g.Title, string.Empty).Trim(' ', '-', ':').ToLowerInvariant()}"))
            {
                var retailItems = group
                    .Where(i => !IsPreReleaseVersion(i.RevisionTag, i.NoIntroName))
                    .ToList();

                if (retailItems.Count == 0)
                {
                    continue;
                }

                void MonitorPreferredVersion(List<GameCatalogEntry> items)
                {
                    if (items.Count == 0)
                    {
                        return;
                    }

                    var versionGroups = items
                        .GroupBy(i => ExtractVersionOnly(i.RevisionTag, i.NoIntroName))
                        .OrderBy(vg => GetRevisionSortOrder(vg.Key))
                        .ToList();

                    var preferredVersionItems = versionGroups.Last();
                    foreach (var game in preferredVersionItems)
                    {
                        monitoredIds.Add(game.CatalogId);
                    }
                }

                void ProcessPool(List<GameCatalogEntry> poolItems)
                {
                    if (poolItems.Count == 0)
                    {
                        return;
                    }

                    var unencryptedRetail = poolItems
                        .Where(i => !IsEncryptedVersion(i.RevisionTag, i.NoIntroName))
                        .ToList();
                    var encryptedRetail = poolItems
                        .Where(i => IsEncryptedVersion(i.RevisionTag, i.NoIntroName))
                        .ToList();

                    if (encryptionPreference == Games.EncryptionPreference.NotEncrypted ||
                        encryptionPreference == Games.EncryptionPreference.Both)
                    {
                        if (unencryptedRetail.Count > 0)
                        {
                            MonitorPreferredVersion(unencryptedRetail);
                        }
                        else if (encryptionPreference == Games.EncryptionPreference.NotEncrypted && encryptedRetail.Count > 0)
                        {
                            MonitorPreferredVersion(encryptedRetail);
                        }
                    }

                    if (encryptionPreference == Games.EncryptionPreference.Encrypted ||
                        encryptionPreference == Games.EncryptionPreference.Both)
                    {
                        if (encryptedRetail.Count > 0)
                        {
                            MonitorPreferredVersion(encryptedRetail);
                        }
                        else if (encryptionPreference == Games.EncryptionPreference.Encrypted && unencryptedRetail.Count > 0)
                        {
                            MonitorPreferredVersion(unencryptedRetail);
                        }
                    }
                }

                var baseGamePool = retailItems.Where(i => !IsUpdateVersion(i.RevisionTag, i.NoIntroName)).ToList();
                var patchUpdatePool = retailItems.Where(i => IsPatchUpdateVersion(i.RevisionTag, i.NoIntroName)).ToList();
                var dlcPool = retailItems.Where(i => IsUpdateVersion(i.RevisionTag, i.NoIntroName) && !IsPatchUpdateVersion(i.RevisionTag, i.NoIntroName)).ToList();

                if (baseGamePool.Count > 0)
                {
                    ProcessPool(baseGamePool);
                }
                else if (patchUpdatePool.Count == 0 && dlcPool.Count == 0)
                {
                    ProcessPool(retailItems);
                }

                if (patchUpdatePool.Count > 0)
                {
                    ProcessPool(patchUpdatePool);
                }

                if (dlcPool.Count > 0)
                {
                    ProcessPool(dlcPool);
                }
            }

            return monitoredIds;
        }

        public static bool IsPreReleaseVersion(string revisionTag, string noIntroName = null)
        {
            if (!string.IsNullOrWhiteSpace(revisionTag))
            {
                if (revisionTag.Contains("Proto", StringComparison.OrdinalIgnoreCase) ||
                    revisionTag.Contains("Beta", StringComparison.OrdinalIgnoreCase) ||
                    revisionTag.Contains("Sample", StringComparison.OrdinalIgnoreCase) ||
                    revisionTag.Contains("Demo", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            if (!string.IsNullOrWhiteSpace(noIntroName))
            {
                if (noIntroName.Contains("(Proto", StringComparison.OrdinalIgnoreCase) ||
                    noIntroName.Contains("(Beta", StringComparison.OrdinalIgnoreCase) ||
                    noIntroName.Contains("(Sample", StringComparison.OrdinalIgnoreCase) ||
                    noIntroName.Contains("(Demo", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsNonRetailSpecialRegion(int regionNumber) =>
            regionNumber is RegionRomHacks or RegionTranslations or RegionAftermarketAndHomebrew or RegionUtilities or RegionBooksMagazinesAndSamplers or RegionBios;

        internal static void PairDlcWithBaseGames(List<GameCatalogEntry> games)
        {
            if (games == null || games.Count == 0)
            {
                return;
            }

            var baseTitleByCanonicalKey = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var baseTitleByTitleId = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var baseBuckets = new Dictionary<string, List<(string Key, string Title)>>(StringComparer.OrdinalIgnoreCase);
            var baseRegionsByKey = new Dictionary<string, HashSet<int>>(StringComparer.OrdinalIgnoreCase);
            var primaryRegionByKey = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var game in games)
            {
                if (game == null || IsNonRetailSpecialRegion(game.RegionNumber) || IsUpdateVersion(game.RevisionTag, game.NoIntroName))
                {
                    continue;
                }

                var candidateTitle = (game.BaseTitle ?? game.Title)?.Trim();
                if (string.IsNullOrWhiteSpace(candidateTitle))
                {
                    continue;
                }

                var baseTids = ExtractPairingTitleIds(game);
                foreach (var baseTid in baseTids)
                {
                    if (!baseTitleByTitleId.ContainsKey(baseTid))
                    {
                        baseTitleByTitleId[baseTid] = candidateTitle;
                    }
                }

                var key = NormalizeCanonicalCrossRefTitle(candidateTitle);
                if (!string.IsNullOrWhiteSpace(key))
                {
                    if (!baseRegionsByKey.TryGetValue(key, out var regionSet))
                    {
                        regionSet = new HashSet<int>();
                        baseRegionsByKey[key] = regionSet;
                        primaryRegionByKey[key] = game.RegionNumber;
                    }
                    else if (GetRegionPriority(game.RegionNumber) < GetRegionPriority(primaryRegionByKey[key]))
                    {
                        primaryRegionByKey[key] = game.RegionNumber;
                    }

                    regionSet.Add(game.RegionNumber);

                    if (!baseTitleByCanonicalKey.ContainsKey(key))
                    {
                        baseTitleByCanonicalKey[key] = candidateTitle;
                        if (key.Length >= 4)
                        {
                            var bucketKey = key.Substring(0, 4);
                            if (!baseBuckets.TryGetValue(bucketKey, out var bucket))
                            {
                                bucket = new List<(string Key, string Title)>();
                                baseBuckets[bucketKey] = bucket;
                            }

                            bucket.Add((key, candidateTitle));
                        }
                    }
                }
            }

            static void AlignPairedRegion(
                GameCatalogEntry entry,
                string matchedBaseTitle,
                Dictionary<string, HashSet<int>> regionsByKey,
                Dictionary<string, int> primaryByKey)
            {
                var baseKey = NormalizeCanonicalCrossRefTitle(matchedBaseTitle);
                if (string.IsNullOrWhiteSpace(baseKey) ||
                    !regionsByKey.TryGetValue(baseKey, out var validRegions) ||
                    !primaryByKey.TryGetValue(baseKey, out var fallbackRegion))
                {
                    return;
                }

                if (!validRegions.Contains(entry.RegionNumber))
                {
                    entry.RegionNumber = fallbackRegion;
                    entry.RegionName = GetRegionDisplayName(fallbackRegion);
                }
            }

            var pairedEntries = new HashSet<GameCatalogEntry>(ReferenceEqualityComparer.Instance);

            foreach (var entry in games)
            {
                if (entry == null || IsNonRetailSpecialRegion(entry.RegionNumber) || !IsUpdateVersion(entry.RevisionTag, entry.NoIntroName))
                {
                    continue;
                }

                var currentTitle = (entry.BaseTitle ?? entry.Title)?.Trim();
                if (string.IsNullOrWhiteSpace(currentTitle))
                {
                    continue;
                }

                var currentKey = NormalizeCanonicalCrossRefTitle(currentTitle);
                if (!string.IsNullOrWhiteSpace(currentKey) && baseTitleByCanonicalKey.TryGetValue(currentKey, out var directBaseTitle))
                {
                    entry.Title = directBaseTitle;
                    entry.BaseTitle = directBaseTitle;
                    AlignPairedRegion(entry, directBaseTitle, baseRegionsByKey, primaryRegionByKey);
                    pairedEntries.Add(entry);
                    continue;
                }

                if (TryPairBySeparatorPrefix(entry, currentTitle, (prefix, prefixKey) =>
                    !string.IsNullOrWhiteSpace(prefixKey) && baseTitleByCanonicalKey.TryGetValue(prefixKey, out var exactTitle) ? exactTitle : null))
                {
                    AlignPairedRegion(entry, entry.BaseTitle ?? entry.Title, baseRegionsByKey, primaryRegionByKey);
                    pairedEntries.Add(entry);
                    continue;
                }

                if (TryPairBySeparatorPrefix(entry, currentTitle, (prefix, prefixKey) =>
                    FindFuzzyPrefixBaseTitle(prefix, prefixKey, baseBuckets)))
                {
                    AlignPairedRegion(entry, entry.BaseTitle ?? entry.Title, baseRegionsByKey, primaryRegionByKey);
                    pairedEntries.Add(entry);
                    continue;
                }

                if (!string.IsNullOrWhiteSpace(currentKey) && currentKey.Length >= 8)
                {
                    var fullMatch = FindContainedBaseTitle(currentKey, baseBuckets);
                    if (!string.IsNullOrWhiteSpace(fullMatch))
                    {
                        var containedSuffix = currentTitle.Length > fullMatch.Length &&
                                              currentTitle.StartsWith(fullMatch, StringComparison.OrdinalIgnoreCase)
                            ? currentTitle.Substring(fullMatch.Length).TrimStart(' ', '-', ':', '\u2013')
                            : string.Empty;

                        if (!string.IsNullOrWhiteSpace(containedSuffix))
                        {
                            ApplyPairedDlcMetadata(entry, fullMatch, containedSuffix);
                        }
                        else
                        {
                            entry.Title = fullMatch;
                            entry.BaseTitle = fullMatch;
                        }

                        AlignPairedRegion(entry, fullMatch, baseRegionsByKey, primaryRegionByKey);
                        pairedEntries.Add(entry);
                        continue;
                    }
                }

                string titleIdBaseTitle = null;
                foreach (var entryTid in ExtractPairingTitleIds(entry))
                {
                    if (baseTitleByTitleId.TryGetValue(entryTid, out titleIdBaseTitle))
                    {
                        break;
                    }
                }

                if (!string.IsNullOrWhiteSpace(titleIdBaseTitle))
                {
                    var suffix = currentTitle.StartsWith(titleIdBaseTitle, StringComparison.OrdinalIgnoreCase)
                        ? currentTitle.Substring(titleIdBaseTitle.Length).TrimStart(' ', '-', ':', '\u2013')
                        : currentTitle;
                    if (string.IsNullOrWhiteSpace(suffix))
                    {
                        suffix = currentTitle;
                    }

                    ApplyPairedDlcMetadata(entry, titleIdBaseTitle, suffix);
                    AlignPairedRegion(entry, titleIdBaseTitle, baseRegionsByKey, primaryRegionByKey);
                    pairedEntries.Add(entry);
                    continue;
                }

                if (TryClassifyStandaloneThemeOrAvatar(entry))
                {
                    pairedEntries.Add(entry);
                }
            }

            // Never leave standalone/orphaned Updates or DLC floating in the library without their base game
            games.RemoveAll(g => g != null && !IsNonRetailSpecialRegion(g.RegionNumber) && IsUpdateVersion(g.RevisionTag, g.NoIntroName) && !pairedEntries.Contains(g));
        }

        private static readonly Regex SonyTitleIdRegex = new Regex(
            @"\b(?:PCS[ABEFGH]|NP[A-Z]{2}|B[CL][A-Z]{2}|U[CL][A-Z]{2}|S[CL][A-Z]{2})\d{5}\b",
            RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private static readonly Regex WiiUTitleIdRegex = new Regex(
            @"\b0005000[02CE]([0-9A-Fa-f]{8})\b",
            RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private static readonly Regex SwitchTitleIdRegex = new Regex(
            @"\b(0100[0-9A-Fa-f]{12})\b",
            RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private static readonly Regex ThemeTagRegex = new Regex(
            @"\(\s*Theme\s*\)",
            RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private static readonly Regex AvatarTagRegex = new Regex(
            @"\(\s*Avatar\s*\)",
            RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private static readonly Regex NonThemeAddonTagRegex = new Regex(
            @"\(\s*(?:DLC|Add-?on|Unlock\s+Key|Additional\s+Content|Downloadable\s+Content|Season\s+Pass|Update|Title\s+Update|Patch|UPD)\b",
            RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private static bool TryClassifyStandaloneThemeOrAvatar(GameCatalogEntry entry)
        {
            if (entry == null)
            {
                return false;
            }

            var noIntro = entry.NoIntroName ?? string.Empty;
            var rev = entry.RevisionTag ?? string.Empty;
            if (NonThemeAddonTagRegex.IsMatch(noIntro) || NonThemeAddonTagRegex.IsMatch(rev))
            {
                return false;
            }

            var isTheme = ThemeTagRegex.IsMatch(noIntro) || string.Equals(rev.Trim(), "Theme", StringComparison.OrdinalIgnoreCase);
            var isAvatar = AvatarTagRegex.IsMatch(noIntro) || string.Equals(rev.Trim(), "Avatar", StringComparison.OrdinalIgnoreCase);
            if (!isTheme && !isAvatar)
            {
                return false;
            }

            entry.RegionNumber = RegionBooksMagazinesAndSamplers;
            entry.RegionName = GetRegionDisplayName(RegionBooksMagazinesAndSamplers);
            entry.RevisionTag = isTheme ? "Theme" : "Avatar";
            return true;
        }

        private static List<string> ExtractPairingTitleIds(GameCatalogEntry entry)
        {
            var ids = new List<string>();
            if (entry == null)
            {
                return ids;
            }

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            void AddId(string key)
            {
                if (!string.IsNullOrWhiteSpace(key) && seen.Add(key))
                {
                    ids.Add(key);
                }
            }

            foreach (var source in new[] { entry.TitleId, entry.NoIntroName })
            {
                if (string.IsNullOrWhiteSpace(source))
                {
                    continue;
                }

                var xboxTid = ExtractTitleIdTag(source);
                if (!string.IsNullOrWhiteSpace(xboxTid))
                {
                    AddId($"X360:{xboxTid}");
                }

                foreach (Match sonyMatch in SonyTitleIdRegex.Matches(source))
                {
                    if (sonyMatch.Success)
                    {
                        AddId($"SONY:{sonyMatch.Value.ToUpperInvariant()}");
                    }
                }

                foreach (Match wiiuMatch in WiiUTitleIdRegex.Matches(source))
                {
                    if (wiiuMatch.Success)
                    {
                        AddId($"WIIU:{wiiuMatch.Groups[1].Value.ToUpperInvariant()}");
                    }
                }

                foreach (Match switchMatch in SwitchTitleIdRegex.Matches(source))
                {
                    if (switchMatch.Success &&
                        ulong.TryParse(switchMatch.Groups[1].Value, System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out var switchTid))
                    {
                        var baseTid = switchTid & ~0x1FFFUL;
                        AddId($"NSW:{baseTid:X16}");
                    }
                }
            }

            return ids;
        }

        private static string ExtractTitleIdTag(string noIntroName)
        {
            if (string.IsNullOrWhiteSpace(noIntroName))
            {
                return null;
            }

            var match = TitleIdTagRegex.Match(noIntroName);
            return match.Success ? match.Groups["tid"].Value.ToUpperInvariant() : null;
        }

        private static bool TryPairBySeparatorPrefix(
            GameCatalogEntry entry,
            string currentTitle,
            Func<string, string, string> resolver)
        {
            var searchEnd = currentTitle.Length;
            while (searchEnd > 0)
            {
                var dashIdx = currentTitle.LastIndexOf(" - ", searchEnd - 1, StringComparison.Ordinal);
                var colonIdx = currentTitle.LastIndexOf(": ", searchEnd - 1, StringComparison.Ordinal);
                var sepIdx = Math.Max(dashIdx, colonIdx);
                if (sepIdx <= 0)
                {
                    break;
                }

                var sepLen = sepIdx == colonIdx ? 2 : 3;
                var prefix = currentTitle.Substring(0, sepIdx).Trim();
                var dlcSuffix = currentTitle.Substring(sepIdx + sepLen).Trim();
                var prefixKey = NormalizeCanonicalCrossRefTitle(prefix);

                if (!string.IsNullOrWhiteSpace(prefixKey) && !string.IsNullOrWhiteSpace(dlcSuffix))
                {
                    var matchedBaseTitle = resolver(prefix, prefixKey);
                    if (!string.IsNullOrWhiteSpace(matchedBaseTitle))
                    {
                        ApplyPairedDlcMetadata(entry, matchedBaseTitle, dlcSuffix);
                        return true;
                    }
                }

                searchEnd = sepIdx;
            }

            return false;
        }

        private static string FindFuzzyPrefixBaseTitle(
            string prefix,
            string prefixKey,
            Dictionary<string, List<(string Key, string Title)>> baseBuckets)
        {
            if (string.IsNullOrWhiteSpace(prefixKey) ||
                prefixKey.Length < 8 ||
                !baseBuckets.TryGetValue(prefixKey.Substring(0, 4), out var candidates))
            {
                return null;
            }

            string bestBaseStartsWithPrefix = null;
            var bestBaseStartsWithLen = int.MaxValue;
            string bestPrefixStartsWithBase = null;
            var bestPrefixStartsWithLen = 0;

            foreach (var (baseKey, baseTitle) in candidates)
            {
                if (baseKey.Length > prefixKey.Length &&
                    baseKey.StartsWith(prefixKey, StringComparison.Ordinal) &&
                    !IsSequelExtension(baseTitle, prefix) &&
                    baseKey.Length < bestBaseStartsWithLen)
                {
                    bestBaseStartsWithLen = baseKey.Length;
                    bestBaseStartsWithPrefix = baseTitle;
                }
                else if (baseKey.Length >= 8 &&
                         prefixKey.Length > baseKey.Length &&
                         prefixKey.StartsWith(baseKey, StringComparison.Ordinal) &&
                         baseKey.Length > bestPrefixStartsWithLen)
                {
                    bestPrefixStartsWithLen = baseKey.Length;
                    bestPrefixStartsWithBase = baseTitle;
                }
            }

            return bestPrefixStartsWithBase ?? bestBaseStartsWithPrefix;
        }

        private static string FindContainedBaseTitle(
            string fullKey,
            Dictionary<string, List<(string Key, string Title)>> baseBuckets)
        {
            if (!baseBuckets.TryGetValue(fullKey.Substring(0, 4), out var candidates))
            {
                return null;
            }

            string bestMatch = null;
            var bestLen = 0;
            foreach (var (baseKey, baseTitle) in candidates)
            {
                if (baseKey.Length >= 8 &&
                    fullKey.Length > baseKey.Length &&
                    fullKey.StartsWith(baseKey, StringComparison.Ordinal) &&
                    baseKey.Length > bestLen)
                {
                    bestLen = baseKey.Length;
                    bestMatch = baseTitle;
                }
            }

            return bestMatch;
        }

        private static bool IsSequelExtension(string baseTitle, string prefix)
        {
            if (string.IsNullOrWhiteSpace(baseTitle) || string.IsNullOrWhiteSpace(prefix))
            {
                return false;
            }

            if (baseTitle.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                var remainder = baseTitle.Substring(prefix.Length).TrimStart(' ', '-', ':');
                if (remainder.Length > 0 && char.IsDigit(remainder[0]))
                {
                    return true;
                }

                if (Regex.IsMatch(remainder, @"^(?:II|III|IV|V|VI)\b", RegexOptions.CultureInvariant))
                {
                    return true;
                }
            }

            return false;
        }

        private static void ApplyPairedDlcMetadata(GameCatalogEntry entry, string matchedBaseTitle, string dlcSuffix)
        {
            entry.Title = matchedBaseTitle;
            entry.BaseTitle = matchedBaseTitle;

            var isPatchUpdate = IsPatchUpdateVersion(entry.RevisionTag, entry.NoIntroName);
            if (isPatchUpdate)
            {
                if (string.IsNullOrWhiteSpace(entry.RevisionTag) ||
                    string.Equals(entry.RevisionTag, "Retail (v1.0)", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(entry.RevisionTag, "Update", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(entry.RevisionTag, "Title Update", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(entry.RevisionTag, "Patch", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(entry.RevisionTag, "UPD", StringComparison.OrdinalIgnoreCase))
                {
                    entry.RevisionTag = $"Update • {dlcSuffix}";
                }
                else if (!entry.RevisionTag.Contains(dlcSuffix, StringComparison.OrdinalIgnoreCase))
                {
                    entry.RevisionTag = entry.RevisionTag.Contains("Update", StringComparison.OrdinalIgnoreCase)
                        ? $"{entry.RevisionTag} • {dlcSuffix}"
                        : $"Update • {dlcSuffix} • {entry.RevisionTag}";
                }

                return;
            }

            if (string.IsNullOrWhiteSpace(entry.RevisionTag) ||
                string.Equals(entry.RevisionTag, "Retail (v1.0)", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(entry.RevisionTag, "DLC", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(entry.RevisionTag, "Add-on", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(entry.RevisionTag, "Addon", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(entry.RevisionTag, "Unlock Key", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(entry.RevisionTag, "Theme", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(entry.RevisionTag, "Avatar", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(entry.RevisionTag, "Soundtrack", StringComparison.OrdinalIgnoreCase))
            {
                entry.RevisionTag = $"DLC • {dlcSuffix}";
            }
            else if (!entry.RevisionTag.Contains(dlcSuffix, StringComparison.OrdinalIgnoreCase))
            {
                if (entry.RevisionTag.Contains("DLC", StringComparison.OrdinalIgnoreCase))
                {
                    entry.RevisionTag = Regex.Replace(
                        entry.RevisionTag,
                        @"\bDLC\b",
                        $"DLC • {dlcSuffix}",
                        RegexOptions.IgnoreCase);
                }
                else
                {
                    entry.RevisionTag = $"DLC • {dlcSuffix} • {entry.RevisionTag}";
                }
            }
        }

        private static void MarkLatestAndInitialRevisions(List<GameCatalogEntry> games)
        {
            foreach (var group in games.GroupBy(g => $"{g.RegionNumber}:{DiscTagRegex.Replace(g.BaseTitle ?? g.Title, string.Empty).Trim(' ', '-', ':').ToLowerInvariant()}"))
            {
                var items = group.ToList();

                // Prototypes, Betas, Encrypted variants, and Updates do not replace the primary unencrypted retail entry in search
                var retailItems = items
                    .Where(i => !IsPreReleaseVersion(i.RevisionTag, i.NoIntroName) &&
                                !IsEncryptedVersion(i.RevisionTag, i.NoIntroName) &&
                                !IsUpdateVersion(i.RevisionTag, i.NoIntroName))
                    .ToList();
                var nonPrimaryItems = items
                    .Where(i => IsPreReleaseVersion(i.RevisionTag, i.NoIntroName) ||
                                IsEncryptedVersion(i.RevisionTag, i.NoIntroName) ||
                                IsUpdateVersion(i.RevisionTag, i.NoIntroName))
                    .ToList();

                // Native-format re-releases & compilations (Switch Online, Classic Mini, Evercade, Arcade Archives, etc.)
                // never replace an official original retail release as the primary/1G1R version.
                var hasOfficialRetail = retailItems.Any(i => !IsCompilationOrReReleaseVersion(i.RevisionTag, i.NoIntroName));
                if (hasOfficialRetail)
                {
                    var reReleaseItems = retailItems
                        .Where(i => IsCompilationOrReReleaseVersion(i.RevisionTag, i.NoIntroName))
                        .ToList();
                    if (reReleaseItems.Count > 0)
                    {
                        nonPrimaryItems.AddRange(reReleaseItems);
                        retailItems = retailItems
                            .Where(i => !IsCompilationOrReReleaseVersion(i.RevisionTag, i.NoIntroName))
                            .ToList();
                    }
                }

                foreach (var nonPrimary in nonPrimaryItems)
                {
                    nonPrimary.IsInitialRelease = false;
                    nonPrimary.IsLatestRevision = false;
                }

                if (retailItems.Count == 0)
                {
                    continue;
                }

                if (retailItems.Count == 1)
                {
                    retailItems[0].IsInitialRelease = true;
                    retailItems[0].IsLatestRevision = true;
                    continue;
                }

                var versionGroups = retailItems
                    .GroupBy(i => ExtractVersionOnly(i.RevisionTag, i.NoIntroName))
                    .OrderBy(vg => GetRevisionSortOrder(vg.Key))
                    .ToList();

                for (var vIdx = 0; vIdx < versionGroups.Count; vIdx++)
                {
                    var isLatestVersion = vIdx == versionGroups.Count - 1;
                    var isInitialVersion = vIdx == 0;
                    var vItems = versionGroups[vIdx].ToList();

                    var orderedDiscs = vItems
                        .OrderBy(i => ExtractDiscNumber(i.RevisionTag, i.NoIntroName) ?? 1)
                        .ThenBy(i => i.NoIntroName, StringComparer.OrdinalIgnoreCase)
                        .ToList();

                    for (var dIdx = 0; dIdx < orderedDiscs.Count; dIdx++)
                    {
                        var isFirstDisc = dIdx == 0;
                        orderedDiscs[dIdx].IsLatestRevision = isLatestVersion && isFirstDisc;
                        orderedDiscs[dIdx].IsInitialRelease = isInitialVersion && isFirstDisc;
                    }
                }
            }
        }

        internal static bool IsCompilationOrReReleaseVersion(string revisionTag, string noIntroName = null)
        {
            if (IsExcludedReleaseEdition(noIntroName) || IsExcludedReleaseEditionLabel(revisionTag))
            {
                return true;
            }

            foreach (var text in new[] { revisionTag, noIntroName })
            {
                if (string.IsNullOrWhiteSpace(text))
                {
                    continue;
                }

                if (text.Contains("Switch Online", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("Classic Mini", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("NES Classic", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("SNES Classic", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("Re-Release", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        internal static int GetRevisionSortOrder(string revisionTag)
        {
            if (string.IsNullOrWhiteSpace(revisionTag))
            {
                return 0;
            }

            var clean = DiscTagRegex.Replace(revisionTag, string.Empty).Trim(' ', ',', '-', '•');
            if (string.IsNullOrWhiteSpace(clean) || clean == "Retail (v1.0)")
            {
                return 0;
            }

            if (IsPreReleaseVersion(clean) || IsCompilationOrReReleaseVersion(clean))
            {
                return -1;
            }

            var match = Regex.Match(clean, @"(?:Rev\.?\s*([A-Za-z0-9.]+)|Title\s+Update\s*#?\s*v?([0-9.]+)|TU\s*#?\s*([0-9.]+)|Update\s*#?\s*v?([0-9.]+)|Patch\s*#?\s*v?([0-9.]+)|DLC\s*#?\s*v?([0-9.]+)|(?:Version\s*|v)([0-9.]+))", RegexOptions.IgnoreCase);
            if (match.Success)
            {
                var isRev = match.Groups[1].Success;
                var val = match.Groups[1].Success ? match.Groups[1].Value :
                          match.Groups[2].Success ? match.Groups[2].Value :
                          match.Groups[3].Success ? match.Groups[3].Value :
                          match.Groups[4].Success ? match.Groups[4].Value :
                          match.Groups[5].Success ? match.Groups[5].Value :
                          match.Groups[6].Success ? match.Groups[6].Value :
                          match.Groups[7].Value;

                if (isRev)
                {
                    if (double.TryParse(val, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var revNum))
                    {
                        return 1000000 + (int)Math.Round(revNum * 10000);
                    }

                    if (val.Length == 1 && char.IsLetter(val[0]))
                    {
                        return 1000000 + ((char.ToUpperInvariant(val[0]) - 'A' + 1) * 10000);
                    }
                }

                if (Version.TryParse(val, out var semVer))
                {
                    return (semVer.Major * 1000000) + (Math.Max(0, semVer.Minor) * 10000) + (Math.Max(0, semVer.Build) * 100) + Math.Max(0, semVer.Revision);
                }

                if (int.TryParse(val, out var intMajor))
                {
                    return intMajor * 1000000;
                }

                if (double.TryParse(val, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var num))
                {
                    return (int)Math.Round(num * 1000000);
                }
            }

            if (clean.StartsWith("Rev ", StringComparison.OrdinalIgnoreCase) ||
                clean.StartsWith("v", StringComparison.OrdinalIgnoreCase) ||
                clean.StartsWith("Update", StringComparison.OrdinalIgnoreCase) ||
                clean.StartsWith("Patch", StringComparison.OrdinalIgnoreCase))
            {
                return 10 + clean.Length;
            }

            return 1;
        }

        internal static string NormalizeCanonicalCrossRefTitle(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return string.Empty;
            }

            var unaccented = value.RemoveDiacritics();
            var articleNormalized = NormalizeTitleArticle(StripParentheses(unaccented));
            articleNormalized = articleNormalized.Replace("&", " and ");
            articleNormalized = Regex.Replace(articleNormalized, @"\bjr\.?\b", "junior", RegexOptions.IgnoreCase);
            articleNormalized = Regex.Replace(articleNormalized, @"\bsr\.?\b", "senior", RegexOptions.IgnoreCase);
            articleNormalized = Regex.Replace(articleNormalized, @"\bdr\.?\b", "doctor", RegexOptions.IgnoreCase);
            articleNormalized = Regex.Replace(articleNormalized, @"\bmr\.?\b", "mister", RegexOptions.IgnoreCase);
            articleNormalized = Regex.Replace(articleNormalized, @"\bst\.?\b", "saint", RegexOptions.IgnoreCase);
            articleNormalized = Regex.Replace(articleNormalized, @"\bmt\.?\b", "mount", RegexOptions.IgnoreCase);
            articleNormalized = Regex.Replace(articleNormalized, @"\bvs\.?\b", "versus", RegexOptions.IgnoreCase);
            var sb = new System.Text.StringBuilder(articleNormalized.Length);
            foreach (var ch in articleNormalized)
            {
                if (char.IsLetterOrDigit(ch))
                {
                    sb.Append(char.ToLowerInvariant(ch));
                }
            }

            return sb.ToString();
        }

        internal static bool IsBaseV1Tag(string tag)
        {
            if (string.IsNullOrWhiteSpace(tag))
            {
                return false;
            }

            var trimmed = tag.Trim();
            return trimmed.Equals("v1.0", StringComparison.OrdinalIgnoreCase) ||
                   trimmed.Equals("v1.00", StringComparison.OrdinalIgnoreCase) ||
                   trimmed.Equals("v1.0.0", StringComparison.OrdinalIgnoreCase) ||
                   trimmed.Equals("Version 1.0", StringComparison.OrdinalIgnoreCase) ||
                   trimmed.Equals("Version 1.00", StringComparison.OrdinalIgnoreCase) ||
                   trimmed.Equals("Retail", StringComparison.OrdinalIgnoreCase) ||
                   trimmed.Equals("Retail (v1.0)", StringComparison.OrdinalIgnoreCase);
        }

        internal static string NormalizeCanonicalRevisionForKey(string revisionTag)
        {
            if (string.IsNullOrWhiteSpace(revisionTag))
            {
                return "Retail (v1.0)";
            }

            var trimmed = revisionTag.Trim();
            return IsBaseV1Tag(trimmed) ? "Retail (v1.0)" : trimmed;
        }

        private static List<string> ExtractParentheticalTokens(string noIntroName)
        {
            var tokens = new List<string>();
            if (string.IsNullOrWhiteSpace(noIntroName))
            {
                return tokens;
            }

            foreach (Match m in Regex.Matches(noIntroName, @"\((?<tok>[^()]+)\)"))
            {
                var val = m.Groups["tok"].Value.Trim();
                if (!string.IsNullOrWhiteSpace(val))
                {
                    tokens.Add(val);
                }
            }

            return tokens;
        }

        private static List<string> ExtractBracketAndParenTokens(string noIntroName)
        {
            var tokens = new List<string>();
            if (string.IsNullOrWhiteSpace(noIntroName))
            {
                return tokens;
            }

            foreach (Match m in Regex.Matches(noIntroName, @"(?:\((?<ptok>(?:[^()]|\([^()]*\))+)\)|\[(?<btok>[^\]]+)\])"))
            {
                var val = m.Groups["ptok"].Success ? m.Groups["ptok"].Value.Trim() : m.Groups["btok"].Value.Trim();
                if (!string.IsNullOrWhiteSpace(val))
                {
                    tokens.Add(val);
                }
            }

            return tokens;
        }

        private static readonly Regex GoodToolsShortRegionTokenRegex = new Regex(
            @"^(?:U|E|J|W|A|B|C|F|G|I|K|S|UK|EU|US|JP|JU|UE|JE|JUE|Gr|Sw|Ch|Hk|Tw|Nl|Pt|Ru|Pl|No|Dk|Fi|Unk|PD|h\d*|p\d*|t\d*|f\d*|b\d*|o\d*|a\d*)$",
            RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private static bool IsCatalogNoiseToken(string token)
        {
            if (string.IsNullOrWhiteSpace(token))
            {
                return true;
            }

            if (token.Equals("Encrypted", StringComparison.OrdinalIgnoreCase) ||
                token.StartsWith("Track ", StringComparison.OrdinalIgnoreCase) ||
                token.Equals("!", StringComparison.OrdinalIgnoreCase) ||
                token.Equals("S", StringComparison.OrdinalIgnoreCase) ||
                token.Equals("Hack", StringComparison.OrdinalIgnoreCase) ||
                token.Equals("ROM Hack", StringComparison.OrdinalIgnoreCase) ||
                token.Equals("Translation", StringComparison.OrdinalIgnoreCase) ||
                GoodToolsShortRegionTokenRegex.IsMatch(token))
            {
                return true;
            }

            var wrapped = $"({token})";
            return GeographicRegionTagRegex.IsMatch(wrapped);
        }

        internal static bool ShouldMergeIdenticalRetailHeaderVariant(GameCatalogEntry existingCanonical, GameCatalogEntry candidate)
        {
            if (existingCanonical == null || candidate == null)
            {
                return false;
            }

            if (existingCanonical.RegionNumber != candidate.RegionNumber ||
                existingCanonical.RegionNumber is not (RegionUsa or RegionOtherRegions or RegionEurope or RegionJapan))
            {
                return false;
            }

            if (!IsBaseV1Tag(existingCanonical.RevisionTag) || !IsBaseV1Tag(candidate.RevisionTag))
            {
                return false;
            }

            var existingSource = existingCanonical.VerificationSource?.Trim() ?? string.Empty;
            var candidateSource = candidate.VerificationSource?.Trim() ?? string.Empty;
            var isCrossSource = !string.Equals(existingSource, candidateSource, StringComparison.OrdinalIgnoreCase);
            if (!isCrossSource && !IsSmdbOrHtgdbSource(existingSource) && !IsSmdbOrHtgdbSource(candidateSource))
            {
                return false;
            }

            var existingCoreTokens = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var existingLangTokens = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var token in ExtractBracketAndParenTokens(existingCanonical.NoIntroName))
            {
                if (IsCatalogNoiseToken(token))
                {
                    continue;
                }

                if (TrailingLanguageTagRegex.IsMatch($"({token})"))
                {
                    existingLangTokens.Add(token);
                }
                else
                {
                    existingCoreTokens.Add(token);
                }
            }

            var candidateCoreTokens = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var candidateLangTokens = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var token in ExtractBracketAndParenTokens(candidate.NoIntroName))
            {
                if (IsCatalogNoiseToken(token))
                {
                    continue;
                }

                if (TrailingLanguageTagRegex.IsMatch($"({token})"))
                {
                    candidateLangTokens.Add(token);
                }
                else
                {
                    candidateCoreTokens.Add(token);
                }
            }

            if (!existingCoreTokens.SetEquals(candidateCoreTokens))
            {
                return false;
            }

            return existingLangTokens.Count == 0 ||
                   candidateLangTokens.Count == 0 ||
                   existingLangTokens.SetEquals(candidateLangTokens);
        }

        internal static void DisambiguateCollidingEntries(
            GameCatalogEntry existingCanonical,
            GameCatalogEntry candidate,
            List<GameCatalogEntry> platformGames,
            string canonicalTitle)
        {
            var existingTokens = ExtractBracketAndParenTokens(existingCanonical.NoIntroName);
            var candidateTokens = ExtractBracketAndParenTokens(candidate.NoIntroName);

            var existingSet = new HashSet<string>(existingTokens.Where(t => !IsCatalogNoiseToken(t)), StringComparer.OrdinalIgnoreCase);
            var candidateSet = new HashSet<string>(candidateTokens.Where(t => !IsCatalogNoiseToken(t)), StringComparer.OrdinalIgnoreCase);

            string PickDistinctToken(IEnumerable<string> own, HashSet<string> other) =>
                own.FirstOrDefault(t => !IsCatalogNoiseToken(t) && !other.Contains(t));

            var usedTags = new HashSet<string>(
                platformGames
                    .Where(g => g.RegionNumber == candidate.RegionNumber &&
                                string.Equals(NormalizeCanonicalCrossRefTitle(g.BaseTitle ?? g.Title), canonicalTitle, StringComparison.OrdinalIgnoreCase))
                    .Select(g => g.RevisionTag ?? string.Empty),
                StringComparer.OrdinalIgnoreCase);

            var candidateDiff = PickDistinctToken(candidateTokens, existingSet);
            var candidateUpdated = false;
            if (!string.IsNullOrWhiteSpace(candidateDiff))
            {
                var baseRev = NormalizeCanonicalRevisionForKey(candidate.RevisionTag);
                var updated = baseRev == "Retail (v1.0)"
                    ? $"Retail (v1.0) • {candidateDiff}"
                    : (!baseRev.Contains(candidateDiff, StringComparison.OrdinalIgnoreCase) ? $"{baseRev} • {candidateDiff}" : baseRev);

                if (!usedTags.Contains(updated))
                {
                    candidate.RevisionTag = updated;
                    candidateUpdated = true;
                }
            }

            var existingDiff = PickDistinctToken(existingTokens, candidateSet);
            if (!string.IsNullOrWhiteSpace(existingDiff) && IsBaseV1Tag(existingCanonical.RevisionTag))
            {
                var updatedExisting = $"Retail (v1.0) • {existingDiff}";
                if (!usedTags.Contains(updatedExisting) &&
                    !string.Equals(updatedExisting, candidate.RevisionTag, StringComparison.OrdinalIgnoreCase))
                {
                    existingCanonical.RevisionTag = updatedExisting;
                    usedTags.Add(updatedExisting);
                }
            }

            if (candidateUpdated)
            {
                if (string.Equals(
                        NormalizeCanonicalRevisionForKey(candidate.RevisionTag),
                        NormalizeCanonicalRevisionForKey(existingCanonical.RevisionTag),
                        StringComparison.OrdinalIgnoreCase))
                {
                    candidateUpdated = false;
                }
            }

            if (!candidateUpdated || usedTags.Contains(candidate.RevisionTag ?? string.Empty))
            {
                var baseRev = string.IsNullOrWhiteSpace(candidate.RevisionTag)
                    ? "Retail (v1.0)"
                    : candidate.RevisionTag.Trim();
                var altIndex = 2;
                string numbered;
                do
                {
                    numbered = baseRev == "Retail (v1.0)"
                        ? $"Retail (v1.0) • Alt {altIndex}"
                        : $"{baseRev} • Alt {altIndex}";
                    altIndex++;
                }
                while (usedTags.Contains(numbered) ||
                       string.Equals(numbered, existingCanonical.RevisionTag, StringComparison.OrdinalIgnoreCase));

                candidate.RevisionTag = numbered;
            }
        }

        internal static string ExtractRevisionTag(
            string noIntroName,
            Parser.Model.ParsedRomInfo parsed,
            int regionNumber,
            string verificationSource = null)
        {
            var parts = new List<string>();

            var discMatch = DiscTagRegex.Match(noIntroName);
            if (discMatch.Success)
            {
                parts.Add(discMatch.Groups["disc"].Value.Trim());
            }

            var preMatch = PreReleaseTagRegex.Match(noIntroName);
            if (preMatch.Success)
            {
                parts.Add(preMatch.Groups["pre"].Value.Trim());
            }

            var updMatch = UpdateTagRegex.Match(noIntroName);
            if (updMatch.Success)
            {
                parts.Add(updMatch.Groups["upd"].Value.Trim());
            }

            if (!string.IsNullOrWhiteSpace(parsed?.Revision))
            {
                if (parsed.Revision.StartsWith("Rev", StringComparison.OrdinalIgnoreCase) ||
                    IsUpdateVersion(parsed.Revision))
                {
                    parts.Add(parsed.Revision);
                }
                else
                {
                    parts.Add($"Rev {parsed.Revision}");
                }
            }
            else if (!string.IsNullOrWhiteSpace(parsed?.Version))
            {
                var normalizedVer = IsBaseV1Tag($"v{parsed.Version}") ? "v1.0" : $"v{parsed.Version}";
                parts.Add(normalizedVer);
            }
            else
            {
                var revMatch = RevisionTagRegex.Match(noIntroName);
                if (revMatch.Success)
                {
                    var revVal = revMatch.Groups["rev"].Value.Trim();
                    parts.Add(IsBaseV1Tag(revVal) ? "v1.0" : revVal);
                }
            }

            foreach (Match altMatch in AltVariantTagRegex.Matches(noIntroName))
            {
                var altVal = altMatch.Groups["alt"].Value.Trim();
                if (!string.IsNullOrWhiteSpace(altVal) &&
                    !parts.Any(p => p.Equals(altVal, StringComparison.OrdinalIgnoreCase)))
                {
                    parts.Add(altVal);
                }
            }

            foreach (Match edMatch in EditionVariantTagRegex.Matches(noIntroName))
            {
                var edVal = edMatch.Groups["ed"].Value.Trim();
                if (!string.IsNullOrWhiteSpace(edVal) &&
                    !parts.Any(p => p.Equals(edVal, StringComparison.OrdinalIgnoreCase)))
                {
                    parts.Add(edVal);
                }
            }

            if (VirtualConsoleTagRegex.IsMatch(noIntroName) &&
                !parts.Any(p => p.Contains("Virtual Console", StringComparison.OrdinalIgnoreCase)))
            {
                parts.Add("Virtual Console");
            }
            else if (ExcludedReleaseEditionTagRegex.Match(noIntroName) is { Success: true } reReleaseMatch)
            {
                var reReleaseTag = reReleaseMatch.Value.Trim('(', ')', ' ');
                if (!string.IsNullOrWhiteSpace(reReleaseTag) &&
                    !parts.Any(p => p.Equals(reReleaseTag, StringComparison.OrdinalIgnoreCase)))
                {
                    parts.Add(reReleaseTag);
                }
            }
            else if ((noIntroName.Contains("(Classic Mini)", StringComparison.OrdinalIgnoreCase) ||
                      noIntroName.Contains("(Switch Online)", StringComparison.OrdinalIgnoreCase)) &&
                     !parts.Any(p => p.Contains("Classic Mini", StringComparison.OrdinalIgnoreCase) ||
                                     p.Contains("Switch Online", StringComparison.OrdinalIgnoreCase)))
            {
                parts.Add("Re-Release");
            }

            if (noIntroName.Contains("(Encrypted)", StringComparison.OrdinalIgnoreCase) ||
                (!string.IsNullOrWhiteSpace(verificationSource) &&
                 verificationSource.Contains("(Encrypted)", StringComparison.OrdinalIgnoreCase)))
            {
                parts.Add("Encrypted");
            }

            if (regionNumber == RegionRomHacks || regionNumber == RegionTranslations)
            {
                foreach (var token in ExtractBracketAndParenTokens(noIntroName))
                {
                    if (token.Equals("Hack", StringComparison.OrdinalIgnoreCase) ||
                        token.Equals("ROM Hack", StringComparison.OrdinalIgnoreCase) ||
                        token.Equals("Translation", StringComparison.OrdinalIgnoreCase) ||
                        token.Equals("SGB Enhanced", StringComparison.OrdinalIgnoreCase) ||
                        token.Equals("!", StringComparison.OrdinalIgnoreCase) ||
                        token.Equals("S", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    if (DescriptiveHackTokenRegex.IsMatch(token) &&
                        !parts.Any(p => p.Equals(token, StringComparison.OrdinalIgnoreCase) ||
                                        p.Contains(token, StringComparison.OrdinalIgnoreCase)))
                    {
                        parts.RemoveAll(p =>
                            token.Contains(p, StringComparison.OrdinalIgnoreCase) &&
                            !p.Contains("Hack", StringComparison.OrdinalIgnoreCase) &&
                            !p.Contains("Translation", StringComparison.OrdinalIgnoreCase));
                        parts.Add(token);
                    }
                }
            }

            if (regionNumber == RegionBooksMagazinesAndSamplers &&
                RegionHelper.TryExtractMagazineIssueLabel(noIntroName, out _, out var magazineIssueLabel))
            {
                var discTags = parts.Where(p => p.Contains("Disc ", StringComparison.OrdinalIgnoreCase) ||
                                                p.Contains("Disk ", StringComparison.OrdinalIgnoreCase) ||
                                                p.Contains("Side ", StringComparison.OrdinalIgnoreCase))
                                    .ToList();
                discTags.Add(magazineIssueLabel);
                return string.Join(" • ", discTags.Distinct(StringComparer.OrdinalIgnoreCase));
            }

            if (parts.Count == 1 && IsBaseV1Tag(parts[0]) && regionNumber != RegionRomHacks && regionNumber != RegionTranslations && regionNumber != RegionAftermarketAndHomebrew)
            {
                return "Retail (v1.0)";
            }

            if (parts.Count > 0)
            {
                if (regionNumber == RegionRomHacks || regionNumber == RegionTranslations)
                {
                    var alreadyDescribed = parts.Any(p =>
                        p.Contains("Hack", StringComparison.OrdinalIgnoreCase) ||
                        p.Contains("Translation", StringComparison.OrdinalIgnoreCase) ||
                        p.Contains("T+", StringComparison.OrdinalIgnoreCase) ||
                        p.Contains("T-", StringComparison.OrdinalIgnoreCase) ||
                        p.StartsWith("tr ", StringComparison.OrdinalIgnoreCase));

                    if (!alreadyDescribed)
                    {
                        var isTranslation = regionNumber == RegionTranslations ||
                                            noIntroName.Contains("[T+", StringComparison.OrdinalIgnoreCase) ||
                                            noIntroName.Contains("[T-", StringComparison.OrdinalIgnoreCase) ||
                                            noIntroName.Contains("[tr ", StringComparison.OrdinalIgnoreCase) ||
                                            noIntroName.Contains("Translation", StringComparison.OrdinalIgnoreCase) ||
                                            noIntroName.Contains("Translated", StringComparison.OrdinalIgnoreCase);
                        parts.Add(isTranslation ? "Translation" : "ROM Hack");
                    }
                }

                return string.Join(" • ", parts.Distinct(StringComparer.OrdinalIgnoreCase));
            }

            if (regionNumber == RegionAftermarketAndHomebrew)
            {
                return RegionHelper.IsAftermarket(noIntroName, parsed?.ReleaseTitle, parsed?.DumpTags, verificationSource)
                    ? "Aftermarket"
                    : "Homebrew";
            }

            if (regionNumber == RegionTranslations)
            {
                return "Translation";
            }

            if (regionNumber == RegionRomHacks)
            {
                return "ROM Hack";
            }

            if (regionNumber == RegionUnlicensed)
            {
                return "Unlicensed";
            }

            if (regionNumber == RegionUtilities)
            {
                return "Utility";
            }

            if (regionNumber == RegionBooksMagazinesAndSamplers)
            {
                return noIntroName != null && noIntroName.Contains("GBA Video", StringComparison.OrdinalIgnoreCase)
                    ? "GBA Video"
                    : "Miscellaneous";
            }

            return "Retail (v1.0)";
        }
    }
}
