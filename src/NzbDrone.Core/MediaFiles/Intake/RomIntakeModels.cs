using System;
using System.Collections.Generic;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Dat;
using NzbDrone.Core.MediaFiles.GameImport;
using NzbDrone.Core.Platforms;

namespace NzbDrone.Core.MediaFiles.Intake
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
                    f.RelativePath.PathEquals(excludeRelativePath))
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
    }

    public enum RomIntakeStatus
    {
        Verified = 0,
        Duplicate = 1,
        Unverified = 2,
        Corrupt = 3,
        Bios = 4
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
        public Dictionary<string, Platform> PlatformsBySlugCache { get; set; }
        public Dictionary<int, List<Game>> GamesByPlatformCache { get; set; } = new Dictionary<int, List<Game>>();
    }

    public class RomIntakeScanOptions
    {
        public Platform PreferredPlatform { get; set; }
        public bool InspectArchivesInMemory { get; set; } = true;
        public bool IncludeBios { get; set; } = true;
        public bool AllowDiscConversionVerification { get; set; } = true;
        public bool TreatNullDatCacheAsVerified { get; set; }
        public HashSet<string> UserRejectedExtensions { get; set; }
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
