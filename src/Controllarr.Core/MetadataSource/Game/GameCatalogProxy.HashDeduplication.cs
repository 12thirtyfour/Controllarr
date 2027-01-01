using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Controllarr.Core.Games;
using Controllarr.Core.Parser;

namespace Controllarr.Core.MetadataSource.Game
{
    public partial class GameCatalogProxy
    {
        internal static bool IsValidCrc32(string crc32)
        {
            var trimmed = crc32?.Trim();
            return !string.IsNullOrWhiteSpace(trimmed) &&
                   trimmed.Length == 8 &&
                   !string.Equals(trimmed, "00000000", StringComparison.OrdinalIgnoreCase);
        }

        internal static bool HasSeenHash(HashSet<string> seenHashes, string sha256, string sha1, string md5, string crc32)
        {
            if (seenHashes == null)
            {
                return false;
            }

            if (!string.IsNullOrWhiteSpace(sha256) && seenHashes.Contains($"sha256:{sha256.Trim().ToLowerInvariant()}"))
            {
                return true;
            }

            if (!string.IsNullOrWhiteSpace(sha1) && seenHashes.Contains($"sha1:{sha1.Trim().ToLowerInvariant()}"))
            {
                return true;
            }

            if (!string.IsNullOrWhiteSpace(md5) && seenHashes.Contains($"md5:{md5.Trim().ToLowerInvariant()}"))
            {
                return true;
            }

            if (IsValidCrc32(crc32) && seenHashes.Contains($"crc:{crc32.Trim().ToLowerInvariant()}"))
            {
                return true;
            }

            return false;
        }

        private static bool HasAnyHash(GameCatalogEntry entry)
        {
            return entry != null &&
                   (!string.IsNullOrWhiteSpace(entry.ExpectedSha256) ||
                    !string.IsNullOrWhiteSpace(entry.ExpectedSha1) ||
                    !string.IsNullOrWhiteSpace(entry.ExpectedMd5) ||
                    IsValidCrc32(entry.ExpectedCrc32));
        }

        internal static void DeduplicateCatalogEntriesByHash(List<GameCatalogEntry> entries)
        {
            if (entries == null || entries.Count <= 1)
            {
                return;
            }

            var seenByHash = new Dictionary<string, GameCatalogEntry>(StringComparer.OrdinalIgnoreCase);
            var kept = new List<GameCatalogEntry>(entries.Count);

            static void IndexHashes(Dictionary<string, GameCatalogEntry> map, GameCatalogEntry entry)
            {
                if (!string.IsNullOrWhiteSpace(entry.ExpectedSha256))
                {
                    map.TryAdd($"sha256:{entry.ExpectedSha256.Trim().ToLowerInvariant()}", entry);
                }

                if (!string.IsNullOrWhiteSpace(entry.ExpectedSha1))
                {
                    map.TryAdd($"sha1:{entry.ExpectedSha1.Trim().ToLowerInvariant()}", entry);
                }

                if (!string.IsNullOrWhiteSpace(entry.ExpectedMd5))
                {
                    map.TryAdd($"md5:{entry.ExpectedMd5.Trim().ToLowerInvariant()}", entry);
                }

                if (IsValidCrc32(entry.ExpectedCrc32))
                {
                    map.TryAdd($"crc:{entry.ExpectedCrc32.Trim().ToLowerInvariant()}", entry);
                }
            }

            static bool TryFindKeptByHash(Dictionary<string, GameCatalogEntry> map, GameCatalogEntry candidate, out GameCatalogEntry existing)
            {
                existing = null;
                if (!string.IsNullOrWhiteSpace(candidate.ExpectedSha256) &&
                    map.TryGetValue($"sha256:{candidate.ExpectedSha256.Trim().ToLowerInvariant()}", out var m256) &&
                    HasMatchingHash(m256, candidate))
                {
                    existing = m256;
                    return true;
                }

                if (!string.IsNullOrWhiteSpace(candidate.ExpectedSha1) &&
                    map.TryGetValue($"sha1:{candidate.ExpectedSha1.Trim().ToLowerInvariant()}", out var m1) &&
                    HasMatchingHash(m1, candidate))
                {
                    existing = m1;
                    return true;
                }

                if (!string.IsNullOrWhiteSpace(candidate.ExpectedMd5) &&
                    map.TryGetValue($"md5:{candidate.ExpectedMd5.Trim().ToLowerInvariant()}", out var m5) &&
                    HasMatchingHash(m5, candidate))
                {
                    existing = m5;
                    return true;
                }

                if (IsValidCrc32(candidate.ExpectedCrc32) &&
                    map.TryGetValue($"crc:{candidate.ExpectedCrc32.Trim().ToLowerInvariant()}", out var mcrc) &&
                    HasMatchingHash(mcrc, candidate))
                {
                    existing = mcrc;
                    return true;
                }

                return false;
            }

            foreach (var entry in entries)
            {
                if (entry == null)
                {
                    continue;
                }

                if (!HasAnyHash(entry))
                {
                    kept.Add(entry);
                    continue;
                }

                if (TryFindKeptByHash(seenByHash, entry, out var existing))
                {
                    if ((entry.RegionNumber == RegionBooksMagazinesAndSamplers ||
                         entry.RegionNumber == RegionUtilities ||
                         entry.RegionNumber == RegionAftermarketAndHomebrew ||
                         entry.RegionNumber == RegionUnlicensed ||
                         entry.RegionNumber == RegionTranslations ||
                         entry.RegionNumber == RegionRomHacks) &&
                        existing.RegionNumber is RegionUsa or RegionEurope or RegionJapan or RegionOtherRegions)
                    {
                        existing.RegionNumber = entry.RegionNumber;
                        existing.RegionName = entry.RegionName;
                        existing.HasExplicitRegion = true;
                    }
                    else if (!existing.HasExplicitRegion && entry.HasExplicitRegion)
                    {
                        existing.RegionNumber = entry.RegionNumber;
                        existing.RegionName = entry.RegionName;
                        existing.HasExplicitRegion = true;
                    }

                    if (string.IsNullOrWhiteSpace(existing.ExpectedSha256) && !string.IsNullOrWhiteSpace(entry.ExpectedSha256))
                    {
                        existing.ExpectedSha256 = entry.ExpectedSha256;
                    }

                    if (string.IsNullOrWhiteSpace(existing.ExpectedSha1) && !string.IsNullOrWhiteSpace(entry.ExpectedSha1))
                    {
                        existing.ExpectedSha1 = entry.ExpectedSha1;
                    }

                    if (string.IsNullOrWhiteSpace(existing.ExpectedMd5) && !string.IsNullOrWhiteSpace(entry.ExpectedMd5))
                    {
                        existing.ExpectedMd5 = entry.ExpectedMd5;
                    }

                    if (!IsValidCrc32(existing.ExpectedCrc32) && IsValidCrc32(entry.ExpectedCrc32))
                    {
                        existing.ExpectedCrc32 = entry.ExpectedCrc32;
                    }

                    IndexHashes(seenByHash, existing);
                    continue;
                }

                kept.Add(entry);
                IndexHashes(seenByHash, entry);
            }

            if (kept.Count != entries.Count)
            {
                entries.Clear();
                entries.AddRange(kept);
            }
        }

        private static bool HasMatchingHash(GameCatalogEntry a, GameCatalogEntry b)
        {
            if (a == null || b == null)
            {
                return false;
            }

            return HasMatchingHash(a.ExpectedSha256, a.ExpectedSha1, a.ExpectedMd5, a.ExpectedCrc32, b);
        }

        internal static bool HasMatchingHash(string sha256, string sha1, string md5, string crc32, GameCatalogEntry b)
        {
            if (b == null)
            {
                return false;
            }

            var aSha256 = sha256?.Trim();
            var bSha256 = b.ExpectedSha256?.Trim();
            if (!string.IsNullOrWhiteSpace(aSha256) && !string.IsNullOrWhiteSpace(bSha256))
            {
                return string.Equals(aSha256, bSha256, StringComparison.OrdinalIgnoreCase);
            }

            var aSha1 = sha1?.Trim();
            var bSha1 = b.ExpectedSha1?.Trim();
            if (!string.IsNullOrWhiteSpace(aSha1) && !string.IsNullOrWhiteSpace(bSha1))
            {
                return string.Equals(aSha1, bSha1, StringComparison.OrdinalIgnoreCase);
            }

            var aMd5 = md5?.Trim();
            var bMd5 = b.ExpectedMd5?.Trim();
            if (!string.IsNullOrWhiteSpace(aMd5) && !string.IsNullOrWhiteSpace(bMd5))
            {
                return string.Equals(aMd5, bMd5, StringComparison.OrdinalIgnoreCase);
            }

            var aCrc = crc32?.Trim();
            var bCrc = b.ExpectedCrc32?.Trim();
            return IsValidCrc32(aCrc) &&
                   IsValidCrc32(bCrc) &&
                   string.Equals(aCrc, bCrc, StringComparison.OrdinalIgnoreCase);
        }

        private static readonly ConcurrentDictionary<int, PlatformHashIndex> PlatformHashIndexCache = new ConcurrentDictionary<int, PlatformHashIndex>();

        private sealed class PlatformHashIndex
        {
            private readonly Dictionary<string, List<GameCatalogEntry>> _bySha256 = new Dictionary<string, List<GameCatalogEntry>>(StringComparer.OrdinalIgnoreCase);
            private readonly Dictionary<string, List<GameCatalogEntry>> _bySha1 = new Dictionary<string, List<GameCatalogEntry>>(StringComparer.OrdinalIgnoreCase);
            private readonly Dictionary<string, List<GameCatalogEntry>> _byMd5 = new Dictionary<string, List<GameCatalogEntry>>(StringComparer.OrdinalIgnoreCase);
            private readonly Dictionary<string, List<GameCatalogEntry>> _byCrc32 = new Dictionary<string, List<GameCatalogEntry>>(StringComparer.OrdinalIgnoreCase);

            public void Add(GameCatalogEntry entry)
            {
                if (entry == null)
                {
                    return;
                }

                if (!string.IsNullOrWhiteSpace(entry.ExpectedSha256))
                {
                    AddToBucket(_bySha256, entry.ExpectedSha256.Trim(), entry);
                }

                if (!string.IsNullOrWhiteSpace(entry.ExpectedSha1))
                {
                    AddToBucket(_bySha1, entry.ExpectedSha1.Trim(), entry);
                }

                if (!string.IsNullOrWhiteSpace(entry.ExpectedMd5))
                {
                    AddToBucket(_byMd5, entry.ExpectedMd5.Trim(), entry);
                }

                if (IsValidCrc32(entry.ExpectedCrc32))
                {
                    AddToBucket(_byCrc32, entry.ExpectedCrc32.Trim(), entry);
                }
            }

            public bool TryFind(string sha256, string sha1, string md5, string crc32, out GameCatalogEntry entry)
            {
                if (TryFindInBucket(_bySha256, sha256, sha256, sha1, md5, crc32, out entry) ||
                    TryFindInBucket(_bySha1, sha1, sha256, sha1, md5, crc32, out entry) ||
                    TryFindInBucket(_byMd5, md5, sha256, sha1, md5, crc32, out entry) ||
                    (IsValidCrc32(crc32) && TryFindInBucket(_byCrc32, crc32, sha256, sha1, md5, crc32, out entry)))
                {
                    return true;
                }

                entry = null;
                return false;
            }

            private static void AddToBucket(Dictionary<string, List<GameCatalogEntry>> bucket, string key, GameCatalogEntry entry)
            {
                if (!bucket.TryGetValue(key, out var list))
                {
                    list = new List<GameCatalogEntry>(1);
                    bucket[key] = list;
                }

                list.Add(entry);
            }

            private static bool TryFindInBucket(
                Dictionary<string, List<GameCatalogEntry>> bucket,
                string rawKey,
                string sha256,
                string sha1,
                string md5,
                string crc32,
                out GameCatalogEntry entry)
            {
                var key = rawKey?.Trim();
                if (!string.IsNullOrWhiteSpace(key) && bucket.TryGetValue(key, out var candidates))
                {
                    foreach (var candidate in candidates)
                    {
                        if (HasMatchingHash(sha256, sha1, md5, crc32, candidate))
                        {
                            entry = candidate;
                            return true;
                        }
                    }
                }

                entry = null;
                return false;
            }
        }

        private static void InvalidatePlatformHashIndex(int? platformCatalogId = null)
        {
            if (platformCatalogId.HasValue)
            {
                PlatformHashIndexCache.TryRemove(platformCatalogId.Value, out _);
            }
            else
            {
                PlatformHashIndexCache.Clear();
            }
        }

        private static PlatformHashIndex GetOrBuildPlatformHashIndex(int platformCatalogId)
        {
            if (PlatformHashIndexCache.TryGetValue(platformCatalogId, out var cached))
            {
                return cached;
            }

            var index = new PlatformHashIndex();
            var seen = new HashSet<GameCatalogEntry>(ReferenceEqualityComparer.Instance);

            foreach (var candidate in DynamicGames.Values)
            {
                if (candidate != null && candidate.PlatformCatalogId == platformCatalogId && seen.Add(candidate))
                {
                    index.Add(candidate);
                }
            }

            lock (SyncedCacheLock)
            {
                var prefix = $"{platformCatalogId}:";
                foreach (var kvp in SyncedPlatformGamesCache)
                {
                    if (kvp.Key != null && kvp.Key.StartsWith(prefix, StringComparison.Ordinal) && kvp.Value != null)
                    {
                        foreach (var candidate in kvp.Value)
                        {
                            if (candidate != null && seen.Add(candidate))
                            {
                                index.Add(candidate);
                            }
                        }
                    }
                }
            }

            PlatformHashIndexCache[platformCatalogId] = index;
            return index;
        }

        public bool TryFindGameByHash(int platformCatalogId, string sha256, string sha1, string md5, string crc32, out GameCatalogEntry entry)
        {
            entry = null;
            if (string.IsNullOrWhiteSpace(sha256) &&
                string.IsNullOrWhiteSpace(sha1) &&
                string.IsNullOrWhiteSpace(md5) &&
                !IsValidCrc32(crc32))
            {
                return false;
            }

            return GetOrBuildPlatformHashIndex(platformCatalogId).TryFind(sha256, sha1, md5, crc32, out entry);
        }

        internal static void RegisterHashes(HashSet<string> seenHashes, string sha256, string sha1, string md5, string crc32)
        {
            if (seenHashes == null)
            {
                return;
            }

            if (!string.IsNullOrWhiteSpace(sha256))
            {
                seenHashes.Add($"sha256:{sha256.Trim().ToLowerInvariant()}");
            }

            if (!string.IsNullOrWhiteSpace(sha1))
            {
                seenHashes.Add($"sha1:{sha1.Trim().ToLowerInvariant()}");
            }

            if (!string.IsNullOrWhiteSpace(md5))
            {
                seenHashes.Add($"md5:{md5.Trim().ToLowerInvariant()}");
            }

            if (IsValidCrc32(crc32))
            {
                seenHashes.Add($"crc:{crc32.Trim().ToLowerInvariant()}");
            }
        }

        private static bool HasUnseenHash(HashSet<string> seenHashes, string sha256, string sha1, string md5, string crc32)
        {
            if (seenHashes == null)
            {
                return false;
            }

            if (!string.IsNullOrWhiteSpace(sha256) && !seenHashes.Contains($"sha256:{sha256.Trim().ToLowerInvariant()}"))
            {
                return true;
            }

            if (!string.IsNullOrWhiteSpace(sha1) && !seenHashes.Contains($"sha1:{sha1.Trim().ToLowerInvariant()}"))
            {
                return true;
            }

            if (!string.IsNullOrWhiteSpace(md5) && !seenHashes.Contains($"md5:{md5.Trim().ToLowerInvariant()}"))
            {
                return true;
            }

            if (IsValidCrc32(crc32) && !seenHashes.Contains($"crc:{crc32.Trim().ToLowerInvariant()}"))
            {
                return true;
            }

            return false;
        }

        private static void MergeMissingHashes(GameCatalogEntry target, GameCatalogEntry source, HashSet<string> seenHashes)
        {
            if (target == null || source == null || ReferenceEquals(target, source))
            {
                return;
            }

            if (HasAnyHash(target) && HasAnyHash(source) && !HasMatchingHash(target, source))
            {
                return;
            }

            if (string.IsNullOrWhiteSpace(target.ExpectedSha256) && !string.IsNullOrWhiteSpace(source.ExpectedSha256))
            {
                target.ExpectedSha256 = source.ExpectedSha256;
            }

            if (string.IsNullOrWhiteSpace(target.ExpectedSha1) && !string.IsNullOrWhiteSpace(source.ExpectedSha1))
            {
                target.ExpectedSha1 = source.ExpectedSha1;
            }

            if (string.IsNullOrWhiteSpace(target.ExpectedMd5) && !string.IsNullOrWhiteSpace(source.ExpectedMd5))
            {
                target.ExpectedMd5 = source.ExpectedMd5;
            }

            if (!IsValidCrc32(target.ExpectedCrc32) && IsValidCrc32(source.ExpectedCrc32))
            {
                target.ExpectedCrc32 = source.ExpectedCrc32;
            }

            RegisterHashes(seenHashes, target.ExpectedSha256, target.ExpectedSha1, target.ExpectedMd5, target.ExpectedCrc32);
        }

        internal static string StripKnownRomExtension(string fileName)
        {
            if (string.IsNullOrWhiteSpace(fileName))
            {
                return string.Empty;
            }

            var ext = Path.GetExtension(fileName);
            if (!string.IsNullOrWhiteSpace(ext) && KnownRomExtensions.Contains(ext))
            {
                return fileName.Substring(0, fileName.Length - ext.Length).Trim();
            }

            return fileName.Trim();
        }

        public static bool IsNonRomOrAudioExtension(string ext)
        {
            return !string.IsNullOrWhiteSpace(ext) && NonRomOrAudioExtensions.Contains(ext);
        }

        public static bool IsSecondaryDiscTrack(string title)
        {
            return !string.IsNullOrWhiteSpace(title) && SecondaryTrackRegex.IsMatch(title);
        }

        public static string StripTrackOne(string title)
        {
            if (string.IsNullOrWhiteSpace(title))
            {
                return string.Empty;
            }

            return TrackOneRegex.Replace(title, string.Empty).Trim();
        }

        internal static bool IsExcludedReleaseEdition(params string[] values)
        {
            if (values == null || values.Length == 0)
            {
                return false;
            }

            foreach (var value in values)
            {
                if (!string.IsNullOrWhiteSpace(value) && ExcludedReleaseEditionTagRegex.IsMatch(value))
                {
                    return true;
                }
            }

            return false;
        }

        internal static bool IsExcludedReleaseEditionLabel(string label)
        {
            return !string.IsNullOrWhiteSpace(label) && ExcludedReleaseEditionLabelRegex.IsMatch(label);
        }

        public static bool IsValidGameTitle(string title, bool allowBadDumpTags = false)
        {
            if (string.IsNullOrWhiteSpace(title))
            {
                return false;
            }

            var trimmed = title.Trim();
            if (trimmed.StartsWith("@", StringComparison.OrdinalIgnoreCase) ||
                trimmed.StartsWith("_", StringComparison.OrdinalIgnoreCase) ||
                trimmed.StartsWith("[BIOS]", StringComparison.OrdinalIgnoreCase) ||
                RegionHelper.IsBios(trimmed))
            {
                return false;
            }

            if (trimmed.IndexOf("Pack Here", StringComparison.OrdinalIgnoreCase) >= 0 ||
                (trimmed.IndexOf("Place ", StringComparison.OrdinalIgnoreCase) >= 0 && trimmed.IndexOf(" Here", StringComparison.OrdinalIgnoreCase) >= 0))
            {
                return false;
            }

            if (trimmed.IndexOf("(loop)", StringComparison.OrdinalIgnoreCase) >= 0 ||
                trimmed.IndexOf("(noloopneeded)", StringComparison.OrdinalIgnoreCase) >= 0 ||
                trimmed.IndexOf("(loopneeded)", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return false;
            }

            var ext = Path.GetExtension(trimmed);
            if (!string.IsNullOrWhiteSpace(ext) && NonRomOrAudioExtensions.Contains(ext))
            {
                return false;
            }

            // Reject disc/console bootstrap executables, Wii U NUS content files, and raw machine/title/content IDs
            var lowerTrimmed = trimmed.ToLowerInvariant();
            if (lowerTrimmed is "eboot" or "eboot.bin" or "eboot.pbp" or "1st_read" or "1st_read.bin" or "ip.bin" or "boot.bin" or "boot.dol" or "default.xex" or "default.xbe" or "title.tmd" or "title.tik" or "title.cert" or "nxeart" or "systemupdate" or "$systemupdate")
            {
                return false;
            }

            if (ext.Equals(".app", StringComparison.OrdinalIgnoreCase) ||
                ext.Equals(".tmd", StringComparison.OrdinalIgnoreCase) ||
                ext.Equals(".tik", StringComparison.OrdinalIgnoreCase) ||
                ext.Equals(".cert", StringComparison.OrdinalIgnoreCase) ||
                ext.Equals(".h3", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            if (ArtifactTitleIdRegex.IsMatch(trimmed) || OpaqueTokenTitleRegex.IsMatch(trimmed))
            {
                return false;
            }

            if (SecondaryTrackRegex.IsMatch(trimmed))
            {
                return false;
            }

            if (StandaloneTrackRegex.IsMatch(trimmed))
            {
                return false;
            }

            if (AudioStemRegex.IsMatch(trimmed) || (!allowBadDumpTags && BadDumpTagRegex.IsMatch(trimmed)))
            {
                return false;
            }

            var textOutsideBrackets = BracketedTextRegex.Replace(trimmed, " ").Trim();
            if (string.IsNullOrWhiteSpace(textOutsideBrackets) || !textOutsideBrackets.Any(char.IsLetterOrDigit))
            {
                return false;
            }

            if (StandaloneRegionOrRevTagRegex.IsMatch(trimmed))
            {
                return false;
            }

            return true;
        }

        private static GameCatalogEntry CloneGameCatalogEntry(GameCatalogEntry source)
        {
            if (source == null)
            {
                return null;
            }

            return new GameCatalogEntry
            {
                CatalogId = source.CatalogId,
                Title = source.Title,
                BaseTitle = source.BaseTitle,
                RevisionTag = source.RevisionTag,
                IsLatestRevision = source.IsLatestRevision,
                IsInitialRelease = source.IsInitialRelease,
                NoIntroName = source.NoIntroName,
                PlatformCatalogId = source.PlatformCatalogId,
                PlatformSlug = source.PlatformSlug,
                PlatformName = source.PlatformName,
                PlatformShortName = source.PlatformShortName,
                Manufacturer = source.Manufacturer,
                RegionNumber = source.RegionNumber,
                RegionName = source.RegionName,
                HasExplicitRegion = source.HasExplicitRegion,
                GameNumber = source.GameNumber,
                AbsoluteGameNumber = source.AbsoluteGameNumber,
                ReleaseYear = source.ReleaseYear,
                ReleaseDateString = source.ReleaseDateString,
                ReleaseDate = source.ReleaseDate,
                Overview = source.Overview,
                PosterUrl = source.PosterUrl,
                VerificationSource = source.VerificationSource,
                TitleId = source.TitleId,
                ExpectedCrc32 = source.ExpectedCrc32,
                ExpectedMd5 = source.ExpectedMd5,
                ExpectedSha1 = source.ExpectedSha1,
                ExpectedSha256 = source.ExpectedSha256
            };
        }

        internal static GameCatalogEntry CreateCatalogEntryFromNoIntroName(
            PlatformCatalogEntry platform,
            string noIntroName,
            int year,
            string verificationSource,
            string customSummary = null,
            string customReleaseDate = null,
            string explicitDatRegion = null,
            bool allowBadDumpTags = false)
        {
            var effectiveAllowBadDumpTags = allowBadDumpTags || IsSmdbOrHtgdbSource(verificationSource);
            if (!IsValidGameTitle(noIntroName, effectiveAllowBadDumpTags))
            {
                return null;
            }

            if (platform?.Slug != null &&
                !platform.Slug.Equals("wiivc", StringComparison.OrdinalIgnoreCase) &&
                !platform.Slug.Equals("wiiuvc", StringComparison.OrdinalIgnoreCase) &&
                !platform.Slug.Equals("3dsvc", StringComparison.OrdinalIgnoreCase) &&
                VirtualConsoleTagRegex.IsMatch(noIntroName))
            {
                return null;
            }

            var cleanNoIntroForParse = RomParser.CleanIndexPrefix(noIntroName.Replace(" (Encrypted)", string.Empty, StringComparison.OrdinalIgnoreCase).Trim());
            if (!IsValidGameTitle(cleanNoIntroForParse, effectiveAllowBadDumpTags))
            {
                return null;
            }

            var parsed = RomParser.ParseRomName(cleanNoIntroForParse);
            var baseTitle = !string.IsNullOrWhiteSpace(parsed?.GameTitle)
                ? NormalizeTitleArticle(parsed.GameTitle)
                : NormalizeTitleArticle(StripParentheses(cleanNoIntroForParse));

            baseTitle = RomParser.CleanIndexPrefix(baseTitle);
            baseTitle = CleanResidualRevisions(baseTitle);

            if (!IsValidGameTitle(baseTitle, effectiveAllowBadDumpTags))
            {
                return null;
            }

            var allowMagazinesAndBooks = platform?.Slug is not ("switch" or "switcheshop");
            var regionNumber = ClassifyRegionAndCategoryDetailed(cleanNoIntroForParse, parsed, verificationSource, allowMagazinesAndBooks, explicitDatRegion, out var hasExplicitRegion, platform?.Slug);
            if (regionNumber == RegionBooksMagazinesAndSamplers &&
                RegionHelper.TryExtractMagazineIssueLabel(cleanNoIntroForParse, out var magazineBaseTitle, out _))
            {
                baseTitle = NormalizeTitleArticle(magazineBaseTitle);
            }

            var revisionTag = ExtractRevisionTag(noIntroName, parsed, regionNumber, verificationSource);

            var catalogId = ComputeDeterministicGameId(platform.Slug, noIntroName);
            var regionName = GetRegionDisplayName(regionNumber);
            var isPreRelease = regionNumber != RegionBooksMagazinesAndSamplers &&
                               (IsPreReleaseVersion(revisionTag, noIntroName) || BadDumpTagRegex.IsMatch(noIntroName));
            var isEncrypted = IsEncryptedVersion(revisionTag, noIntroName);
            var isValidYear = year >= 1970 && year <= 2035;
            var effectiveYear = isValidYear ? year : platform.ReleaseYear;
            var releaseDateString = !string.IsNullOrWhiteSpace(customReleaseDate)
                ? customReleaseDate
                : (isValidYear ? year.ToString() : (platform.ReleaseYear >= 1970 ? platform.ReleaseYear.ToString() : null));

            DateTime firstReleased;
            if (!string.IsNullOrWhiteSpace(releaseDateString) && DateTime.TryParse(releaseDateString, out var parsedDate))
            {
                firstReleased = new DateTime(parsedDate.Year, parsedDate.Month, parsedDate.Day, 12, 0, 0, DateTimeKind.Utc);
            }
            else if (isValidYear)
            {
                firstReleased = new DateTime(year, 1, 1, 12, 0, 0, DateTimeKind.Utc);
            }
            else if (platform.ReleaseYear >= 1970)
            {
                firstReleased = new DateTime(platform.ReleaseYear, 1, 1, 12, 0, 0, DateTimeKind.Utc);
            }
            else
            {
                firstReleased = DateTime.MinValue;
            }

            return new GameCatalogEntry
            {
                CatalogId = catalogId,
                Title = baseTitle,
                BaseTitle = baseTitle,
                RevisionTag = revisionTag,
                IsLatestRevision = !isPreRelease && !isEncrypted,
                IsInitialRelease = !isPreRelease && !isEncrypted && revisionTag == "Retail (v1.0)",
                NoIntroName = noIntroName,
                PlatformCatalogId = platform.CatalogId,
                PlatformSlug = platform.Slug,
                PlatformName = platform.Name,
                PlatformShortName = platform.ShortName,
                Manufacturer = platform.Manufacturer,
                RegionNumber = regionNumber,
                RegionName = regionName,
                HasExplicitRegion = hasExplicitRegion,
                GameNumber = 1,
                ReleaseYear = effectiveYear,
                ReleaseDateString = releaseDateString,
                ReleaseDate = firstReleased,
                Overview = !string.IsNullOrWhiteSpace(customSummary)
                    ? $"{customSummary} ({verificationSource}: {noIntroName})"
                    : $"Verified {platform.Name} release ({noIntroName}) [{regionName} • {revisionTag}].",
                PosterUrl = BuildLibretroBoxartUrl(platform.LibretroSystemName, cleanNoIntroForParse),
                VerificationSource = verificationSource
            };
        }
    }
}
