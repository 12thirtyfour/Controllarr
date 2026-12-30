using System;
using System.Collections.Generic;
using System.Threading;
using Controllarr.Core.Dat;
using Controllarr.Core.MediaFiles.GameImport;
using Controllarr.Core.Parser;
using Controllarr.Core.Platforms;

namespace Controllarr.Core.MediaFiles.Intake
{
    public static class RomHashHelper
    {
        public static readonly string[] CryptographicHashKeys =
        {
            "CRC32",
            "SHA-1",
            "MD5",
            "SHA-256",
            "CHD-SHA1",
            "CHD-RAW-SHA1"
        };

        public static bool HasAnyComputedHash(Dictionary<string, string> hashes)
        {
            if (hashes == null || hashes.Count == 0 || hashes.ContainsKey("CORRUPT_ARCHIVE"))
            {
                return false;
            }

            foreach (var key in CryptographicHashKeys)
            {
                if (hashes.TryGetValue(key, out var val) && !string.IsNullOrWhiteSpace(val))
                {
                    return true;
                }
            }

            return false;
        }

        public static bool IsMeaningfulDatMatch(DatEntry datEntry)
        {
            return datEntry != null &&
                   (!string.IsNullOrWhiteSpace(datEntry.GameName) ||
                    !string.IsNullOrWhiteSpace(datEntry.RomName) ||
                    !string.IsNullOrWhiteSpace(datEntry.Sha1) ||
                    !string.IsNullOrWhiteSpace(datEntry.ChdSha1) ||
                    !string.IsNullOrWhiteSpace(datEntry.Md5) ||
                    !string.IsNullOrWhiteSpace(datEntry.Sha256) ||
                    !string.IsNullOrWhiteSpace(datEntry.Crc32));
        }

        public static HashSet<string> ExtractCryptographicHashes(
            Dictionary<string, string> hashes,
            string releaseHash = null,
            string chdHash = null)
        {
            var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            if (!string.IsNullOrWhiteSpace(releaseHash))
            {
                result.Add(releaseHash.Trim());
            }

            if (!string.IsNullOrWhiteSpace(chdHash))
            {
                result.Add(chdHash.Trim());
            }

            if (hashes != null && hashes.Count > 0 && !hashes.ContainsKey("CORRUPT_ARCHIVE"))
            {
                foreach (var key in CryptographicHashKeys)
                {
                    if (hashes.TryGetValue(key, out var val) && !string.IsNullOrWhiteSpace(val))
                    {
                        result.Add(val.Trim());
                    }
                }
            }

            return result;
        }

        public static bool MatchesHashSet(Dictionary<string, string> hashes, HashSet<string> existingHashes)
        {
            if (hashes == null || hashes.Count == 0 || existingHashes == null || existingHashes.Count == 0)
            {
                return false;
            }

            foreach (var key in CryptographicHashKeys)
            {
                if (hashes.TryGetValue(key, out var val) &&
                    !string.IsNullOrWhiteSpace(val) &&
                    existingHashes.Contains(val.Trim()))
                {
                    return true;
                }
            }

            return false;
        }

        public static void AddHashesToSet(Dictionary<string, string> hashes, HashSet<string> targetHashes)
        {
            if (hashes == null || targetHashes == null)
            {
                return;
            }

            foreach (var key in CryptographicHashKeys)
            {
                if (hashes.TryGetValue(key, out var val) && !string.IsNullOrWhiteSpace(val))
                {
                    targetHashes.Add(val.Trim());
                }
            }
        }

        public static bool HashesOverlap(Dictionary<string, string> left, Dictionary<string, string> right)
        {
            if (left == null || right == null)
            {
                return false;
            }

            foreach (var key in new[] { "SHA-256", "SHA-1", "MD5", "CRC32", "CHD-SHA1", "CHD-RAW-SHA1" })
            {
                if (left.TryGetValue(key, out var leftVal) &&
                    right.TryGetValue(key, out var rightVal) &&
                    !string.IsNullOrWhiteSpace(leftVal) &&
                    string.Equals(leftVal.Trim(), rightVal.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        public static HashSet<string> BuildPlatformHashSet(IEnumerable<RomFile> existingFiles, string excludeRelativePath = null)
        {
            var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (existingFiles == null)
            {
                return result;
            }

            foreach (var f in existingFiles)
            {
                if (f == null)
                {
                    continue;
                }

                if (!string.IsNullOrWhiteSpace(excludeRelativePath) &&
                    !string.IsNullOrWhiteSpace(f.RelativePath) &&
                    string.Equals(
                        NormalizeRelativePathForComparison(f.RelativePath),
                        NormalizeRelativePathForComparison(excludeRelativePath),
                        StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (!string.IsNullOrWhiteSpace(f.ReleaseHash))
                {
                    result.Add(f.ReleaseHash.Trim());
                }

                if (!string.IsNullOrWhiteSpace(f.ChdHash))
                {
                    result.Add(f.ChdHash.Trim());
                }
            }

            return result;
        }

        public static HashSet<string> GetExistingPlatformHashes(
            IMediaFileService mediaFileService,
            int platformId,
            Dictionary<int, HashSet<string>> cache,
            string excludeRelativePath = null)
        {
            if (mediaFileService == null || platformId <= 0)
            {
                return new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            }

            if (string.IsNullOrWhiteSpace(excludeRelativePath) && cache != null && cache.TryGetValue(platformId, out var cached))
            {
                return cached;
            }

            var files = mediaFileService.GetFilesBySeries(platformId) ?? new List<RomFile>();
            var set = BuildPlatformHashSet(files, excludeRelativePath);

            if (string.IsNullOrWhiteSpace(excludeRelativePath) && cache != null)
            {
                cache[platformId] = set;
            }

            return set;
        }

        private static string NormalizeRelativePathForComparison(string path)
        {
            return string.IsNullOrWhiteSpace(path)
                ? string.Empty
                : path.Trim().Replace('\\', '/').TrimStart('/');
        }
    }

    public enum RomIntakeStatus
    {
        Verified = 0,
        Duplicate = 1,
        Unverified = 2,
        Corrupt = 3,
        Bios = 4,
        HiddenRegion = 5
    }

    public enum RomIntakeCommitMode
    {
        Move = 0,
        Copy = 1,
        AdoptInPlace = 2
    }

    public class RomIntakeCandidate
    {
        public string FilePath { get; set; }
        public string SourceArchivePath { get; set; }
        public string ArchiveEntryPath { get; set; }
        public string PreExtractedFilePath { get; set; }
        public string FileName { get; set; }
        public long Size { get; set; }
        public RomIntakeStatus Status { get; set; }
        public Dictionary<string, string> Hashes { get; set; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public string Crc32 { get; set; }
        public string Sha1 { get; set; }
        public string Md5 { get; set; }
        public string Sha256 { get; set; }
        public string ChdSha1 { get; set; }
        public string PlatformSlug { get; set; }
        public string PlatformName { get; set; }
        public int PlatformCatalogId { get; set; }
        public Platform ExistingPlatform { get; set; }
        public Game MatchedGame { get; set; }
        public DatEntry DatEntry { get; set; }
        public string DatFileName { get; set; }
        public string GameName { get; set; }
        public int? RegionNumber { get; set; }
        public string RegionFolder { get; set; }
        public RomFile DuplicateLibraryFile { get; set; }
        public bool VerifiedViaDiscConversion { get; set; }
        public string Reason { get; set; }
    }

    public class RomIntakeContext
    {
        public Platform PreferredPlatform { get; set; }
        public Dictionary<string, string> PrecomputedHashes { get; set; }
        public bool CheckLibraryDuplicates { get; set; } = true;
        public bool AllowBackfillLibraryHash { get; set; }
        public bool AllowDiscConversionVerification { get; set; }
        public bool TreatNullDatCacheAsVerified { get; set; }
        public Dictionary<string, HashSet<string>> SeenBatchHashesBySlug { get; set; } = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<int, HashSet<string>> ExistingHashesByPlatform { get; set; } = new Dictionary<int, HashSet<string>>();
        public Dictionary<int, List<RomFile>> LibraryFilesByPlatformCache { get; set; } = new Dictionary<int, List<RomFile>>();
        public Dictionary<string, RomFile> LibraryFileByHashCache { get; set; }
        public Dictionary<string, Platform> PlatformsBySlugCache { get; set; }
        public Dictionary<int, List<Game>> GamesByPlatformCache { get; set; } = new Dictionary<int, List<Game>>();
        public Dictionary<int, PlatformGameIndex> GameIndexByPlatformCache { get; set; } = new Dictionary<int, PlatformGameIndex>();
        public Dictionary<int, DatFile> DatFileByIdCache { get; set; } = new Dictionary<int, DatFile>();
        public bool? AllNonChdDatEntriesHaveCrc32 { get; set; }
    }

    public sealed class PlatformGameIndex
    {
        private readonly Dictionary<int, Game> _byCatalogId = new Dictionary<int, Game>();
        private readonly Dictionary<int, Dictionary<string, List<Game>>> _byRegionAndTitle = new Dictionary<int, Dictionary<string, List<Game>>>();
        private readonly Dictionary<int, Dictionary<string, List<Game>>> _byRegionAndCleanTitle = new Dictionary<int, Dictionary<string, List<Game>>>();
        private readonly Dictionary<string, List<Game>> _byTitle = new Dictionary<string, List<Game>>(StringComparer.InvariantCultureIgnoreCase);
        private readonly Dictionary<string, List<Game>> _byCleanTitle = new Dictionary<string, List<Game>>(StringComparer.InvariantCultureIgnoreCase);
        private readonly Dictionary<int, List<(Game Game, string CleanTitle)>> _byRegionCleanEntries = new Dictionary<int, List<(Game, string)>>();
        private readonly Dictionary<string, Game> _byNormalizedTitle = new Dictionary<string, Game>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<int, List<(Game Game, string NormalizedTitle, string CleanNormalizedTitle)>> _byRegionSubstringEntries = new Dictionary<int, List<(Game, string, string)>>();

        private PlatformGameIndex(IReadOnlyList<Game> games)
        {
            Games = games ?? Array.Empty<Game>();
        }

        public IReadOnlyList<Game> Games { get; }

        public static PlatformGameIndex Build(IReadOnlyList<Game> games)
        {
            var index = new PlatformGameIndex(games);
            if (games == null || games.Count == 0)
            {
                return index;
            }

            foreach (var game in games)
            {
                if (game == null)
                {
                    continue;
                }

                if (game.CatalogId > 0)
                {
                    index._byCatalogId.TryAdd(game.CatalogId, game);
                }

                if (game.Title == null)
                {
                    continue;
                }

                var cleanTitle = game.Title.CleanSeriesTitle() ?? string.Empty;

                AddToBucket(index._byTitle, game.Title, game);
                if (!string.IsNullOrWhiteSpace(cleanTitle))
                {
                    AddToBucket(index._byCleanTitle, cleanTitle, game);
                }

                if (!index._byRegionAndTitle.TryGetValue(game.RegionNumber, out var regionByTitle))
                {
                    regionByTitle = new Dictionary<string, List<Game>>(StringComparer.InvariantCultureIgnoreCase);
                    index._byRegionAndTitle[game.RegionNumber] = regionByTitle;
                }

                AddToBucket(regionByTitle, game.Title, game);

                if (!string.IsNullOrWhiteSpace(cleanTitle))
                {
                    if (!index._byRegionAndCleanTitle.TryGetValue(game.RegionNumber, out var regionByClean))
                    {
                        regionByClean = new Dictionary<string, List<Game>>(StringComparer.InvariantCultureIgnoreCase);
                        index._byRegionAndCleanTitle[game.RegionNumber] = regionByClean;
                    }

                    AddToBucket(regionByClean, cleanTitle, game);
                }

                if (!index._byRegionCleanEntries.TryGetValue(game.RegionNumber, out var regionCleanList))
                {
                    regionCleanList = new List<(Game, string)>();
                    index._byRegionCleanEntries[game.RegionNumber] = regionCleanList;
                }

                regionCleanList.Add((game, cleanTitle));

                var normalizedTitle = RomIntakePipeline.CleanTitleForMatch(game.Title);
                if (!string.IsNullOrWhiteSpace(normalizedTitle))
                {
                    index._byNormalizedTitle.TryAdd(normalizedTitle, game);
                }
            }

            return index;
        }

        public bool TryGetByCatalogId(int catalogId, out Game game)
        {
            if (catalogId <= 0)
            {
                game = null;
                return false;
            }

            return _byCatalogId.TryGetValue(catalogId, out game);
        }

        public List<Game> FindRegionMatches(int regionNumber, IEnumerable<string> candidateTitles, IEnumerable<string> cleanCandidates)
        {
            _byRegionAndTitle.TryGetValue(regionNumber, out var byTitle);
            _byRegionAndCleanTitle.TryGetValue(regionNumber, out var byClean);
            return CollectMatches(byTitle, byClean, candidateTitles, cleanCandidates);
        }

        public List<Game> FindCrossRegionMatches(IEnumerable<string> candidateTitles, IEnumerable<string> cleanCandidates)
        {
            return CollectMatches(_byTitle, _byCleanTitle, candidateTitles, cleanCandidates);
        }

        public Game FindByTitleSubstringInRegion(int regionNumber, IEnumerable<string> candidateTitles)
        {
            if (candidateTitles == null || !_byRegionCleanEntries.TryGetValue(regionNumber, out var regionGames) || regionGames.Count == 0)
            {
                return null;
            }

            if (!_byRegionSubstringEntries.TryGetValue(regionNumber, out var substringEntries))
            {
                substringEntries = new List<(Game, string, string)>(regionGames.Count);
                foreach (var (game, _) in regionGames)
                {
                    if (string.IsNullOrEmpty(game.Title))
                    {
                        continue;
                    }

                    var norm = Parser.Parser.NormalizeEpisodeTitle(game.Title);
                    var cleanNorm = Parser.Parser.CleanSeriesTitle(norm);
                    substringEntries.Add((game, norm, cleanNorm));
                }

                _byRegionSubstringEntries[regionNumber] = substringEntries;
            }

            if (substringEntries.Count == 0)
            {
                return null;
            }

            foreach (var cand in candidateTitles)
            {
                if (string.IsNullOrEmpty(cand))
                {
                    continue;
                }

                var normalizedReleaseTitle = Parser.Parser.NormalizeEpisodeTitle(cand);
                var cleanNormalizedReleaseTitle = Parser.Parser.CleanSeriesTitle(normalizedReleaseTitle);

                Game bestGame = null;
                var bestPosition = int.MaxValue;
                var bestLength = -1;

                foreach (var (game, normalizedTitle, cleanNormalizedTitle) in substringEntries)
                {
                    var normPos = normalizedReleaseTitle.IndexOf(normalizedTitle, StringComparison.CurrentCultureIgnoreCase);
                    if (normPos >= 0 && (normPos < bestPosition || (normPos == bestPosition && normalizedTitle.Length > bestLength)))
                    {
                        bestPosition = normPos;
                        bestLength = normalizedTitle.Length;
                        bestGame = game;
                    }

                    var cleanPos = cleanNormalizedReleaseTitle.IndexOf(cleanNormalizedTitle, StringComparison.CurrentCultureIgnoreCase);
                    if (cleanPos >= 0 && (cleanPos < bestPosition || (cleanPos == bestPosition && normalizedTitle.Length > bestLength)))
                    {
                        bestPosition = cleanPos;
                        bestLength = normalizedTitle.Length;
                        bestGame = game;
                    }
                }

                if (bestGame != null)
                {
                    return bestGame;
                }
            }

            return null;
        }

        public Game FindFuzzyRegionMatch(int regionNumber, IReadOnlyCollection<string> cleanCandidates)
        {
            if (cleanCandidates == null || cleanCandidates.Count == 0 || !_byRegionCleanEntries.TryGetValue(regionNumber, out var entries))
            {
                return null;
            }

            foreach (var (game, gameClean) in entries)
            {
                if (string.IsNullOrEmpty(gameClean))
                {
                    continue;
                }

                foreach (var c in cleanCandidates)
                {
                    if (string.IsNullOrWhiteSpace(c) || c.Length < 4)
                    {
                        continue;
                    }

                    if (string.Equals(gameClean, c, StringComparison.OrdinalIgnoreCase) ||
                        (Math.Abs(gameClean.Length - c.Length) <= 3 &&
                         (gameClean.StartsWith(c) || c.StartsWith(gameClean))))
                    {
                        return game;
                    }
                }
            }

            return null;
        }

        public bool TryGetByNormalizedTitle(string normalizedTargetName, out Game game)
        {
            if (string.IsNullOrWhiteSpace(normalizedTargetName))
            {
                game = null;
                return false;
            }

            return _byNormalizedTitle.TryGetValue(normalizedTargetName, out game);
        }

        private static void AddToBucket(Dictionary<string, List<Game>> map, string key, Game game)
        {
            if (!map.TryGetValue(key, out var list))
            {
                list = new List<Game>(1);
                map[key] = list;
            }

            list.Add(game);
        }

        private static List<Game> CollectMatches(
            Dictionary<string, List<Game>> byTitle,
            Dictionary<string, List<Game>> byCleanTitle,
            IEnumerable<string> candidateTitles,
            IEnumerable<string> cleanCandidates)
        {
            var results = new List<Game>();
            var seen = new HashSet<Game>(ReferenceEqualityComparer.Instance);

            if (byTitle != null && candidateTitles != null)
            {
                foreach (var title in candidateTitles)
                {
                    if (title != null && byTitle.TryGetValue(title, out var matches))
                    {
                        foreach (var game in matches)
                        {
                            if (seen.Add(game))
                            {
                                results.Add(game);
                            }
                        }
                    }
                }
            }

            if (byCleanTitle != null && cleanCandidates != null)
            {
                foreach (var clean in cleanCandidates)
                {
                    if (clean != null && byCleanTitle.TryGetValue(clean, out var matches))
                    {
                        foreach (var game in matches)
                        {
                            if (seen.Add(game))
                            {
                                results.Add(game);
                            }
                        }
                    }
                }
            }

            return results;
        }
    }

    public class RomIntakeScanOptions
    {
        public Platform PreferredPlatform { get; set; }
        public bool InspectArchivesInMemory { get; set; } = true;
        public bool IncludeBios { get; set; } = true;
        public bool AllowDiscConversionVerification { get; set; } = true;
        public bool TreatNullDatCacheAsVerified { get; set; }
        public HashSet<string> UserRejectedExtensions { get; set; }
        public bool ExtractArchiveEntriesForCommit { get; set; }
        public bool RetainCandidates { get; set; } = true;
        public int MaxParallelHashers { get; set; }
        public CancellationToken CancellationToken { get; set; }
        public Action<int> OnTotalDiscoveredChanged { get; set; }
        public Action<string> OnCurrentFileChanged { get; set; }
        public Action<RomIntakeCandidate> OnCandidateProcessed { get; set; }
        public Action<string, int> OnArchiveCompleted { get; set; }
    }

    public class RomIntakeScanResult
    {
        public string SourcePath { get; set; }
        public int TotalFilesScanned { get; set; }
        public List<RomIntakeCandidate> Candidates { get; set; } = new List<RomIntakeCandidate>();
    }

    public class RomIntakeCommitResult
    {
        public bool Imported { get; set; }
        public bool SkippedDuplicate { get; set; }
        public bool SkippedHiddenRegion { get; set; }
        public bool Failed { get; set; }
        public bool UsedDirectImportApproved { get; set; }
        public bool NeedsPlatformRefresh { get; set; }
        public string DestinationPath { get; set; }
        public string Error { get; set; }
        public List<ImportResult> ImportResults { get; set; } = new List<ImportResult>();
    }

    public sealed class DiscVerificationResult : IDisposable
    {
        public bool Success { get; set; }
        public string TempDirectory { get; set; }
        public string PrimaryOutputPath { get; set; }
        public Dictionary<string, string> Hashes { get; set; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public DatEntryWithPlatform DatMatch { get; set; }

        public void Dispose()
        {
            if (string.IsNullOrWhiteSpace(TempDirectory))
            {
                return;
            }

            try
            {
                if (System.IO.Directory.Exists(TempDirectory))
                {
                    System.IO.Directory.Delete(TempDirectory, true);
                }
            }
            catch (Exception)
            {
                // Best effort temporary directory cleanup
            }
        }
    }
}
