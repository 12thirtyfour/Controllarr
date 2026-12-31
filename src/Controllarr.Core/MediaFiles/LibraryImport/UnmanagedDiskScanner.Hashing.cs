using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using Controllarr.Core.Dat;
using Controllarr.Core.Datastore;
using Controllarr.Core.Games;
using Controllarr.Core.MediaFiles.Archive;
using Controllarr.Core.MediaFiles.Disc;
using Controllarr.Core.Parser;
using NLog;
using SharpCompress.Archives;

namespace Controllarr.Core.MediaFiles.LibraryImport
{
    public partial class UnmanagedDiskScanner
    {
        private Dictionary<string, string> ComputeHashes(string filePath, List<string> validExtensions)
        {
            return ComputeFileOrArchiveHashes(filePath, validExtensions, _datCacheService, _logger, _discCompressionService, _fileHashCacheService, _chdCacheService);
        }

        public static Dictionary<string, string> ComputeFileOrArchiveHashes(
            string filePath,
            IEnumerable<string> validExtensions = null,
            IDatCacheService datCacheService = null,
            Logger logger = null,
            IDiscCompressionService discCompressionService = null,
            IFileHashCacheService fileHashCacheService = null,
            IChdCacheService chdCacheService = null)
        {
            var effectiveFileHashCache = fileHashCacheService ?? FileHashCacheStore.DefaultInstance;
            var effectiveChdCache = chdCacheService ?? DefaultChdCache;
            var hashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrWhiteSpace(filePath))
            {
                return hashes;
            }

            var extension = Path.GetExtension(filePath).ToLowerInvariant();
            var computeSha256 = !OpticalDiscExtensions.Contains(extension);
            long fileLength = -1;
            long lastWriteTicks = 0;

            try
            {
                if (File.Exists(filePath))
                {
                    var info = new FileInfo(filePath);
                    fileLength = info.Length;
                    lastWriteTicks = info.LastWriteTimeUtc.Ticks;

                    if (effectiveFileHashCache.TryGet(filePath, fileLength, lastWriteTicks, computeSha256, out var cachedHashes))
                    {
                        if (extension.Equals(".chd", StringComparison.OrdinalIgnoreCase))
                        {
                            if (HasAnyCryptographicHash(cachedHashes) &&
                                (HasTrackHash(cachedHashes) ||
                                 datCacheService == null ||
                                 effectiveChdCache.IsUnverifiedChdUnchanged(filePath, fileLength, lastWriteTicks)))
                            {
                                return cachedHashes;
                            }
                        }
                        else if (HasAnyCryptographicHash(cachedHashes))
                        {
                            return cachedHashes;
                        }
                    }
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException)
            {
                (logger ?? StaticLogger).Trace(ex, "Unable to stat file {0} for hash cache lookup", filePath);
            }

            var sfvCrc = TryGetCrcFromSfv(filePath);
            if (!string.IsNullOrWhiteSpace(sfvCrc))
            {
                hashes["SFV_CRC32"] = sfvCrc;
            }

            if (ArchiveRepackService.IsArchiveExtension(extension))
            {
                ComputeArchiveHashes(filePath, extension, validExtensions, datCacheService, logger, hashes);
            }
            else if (extension.Equals(".chd", StringComparison.OrdinalIgnoreCase))
            {
                EnrichChdHashesFromTracks(filePath, datCacheService, discCompressionService, logger, hashes, effectiveChdCache);

                if (!hashes.ContainsKey("INNER_TRACKS_HASHED") &&
                    (datCacheService == null || !MatchesAnyDatHash(datCacheService, hashes)))
                {
                    try
                    {
                        using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 2 * 1024 * 1024, FileOptions.SequentialScan);
                        ComputeStreamHashes(stream, hashes, computeCrc32: true, computeSha256: false);
                    }
                    catch (Exception ex) when (ex is FileNotFoundException || ex is DirectoryNotFoundException)
                    {
                        logger?.Debug("Skipping hash computation for vanished file {0}: {1}", filePath, ex.Message);
                    }
                    catch (Exception ex)
                    {
                        logger?.Error(ex, $"Failed to compute hashes for {filePath}");
                    }
                }
            }
            else
            {
                try
                {
                    using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 2 * 1024 * 1024, FileOptions.SequentialScan);
                    ComputeStreamHashes(stream, hashes, computeCrc32: true, computeSha256: computeSha256);
                }
                catch (Exception ex) when (ex is FileNotFoundException || ex is DirectoryNotFoundException)
                {
                    logger?.Debug("Skipping hash computation for vanished file {0}: {1}", filePath, ex.Message);
                }
                catch (Exception ex)
                {
                    logger?.Error(ex, $"Failed to compute hashes for {filePath}");
                }

                if (DiscSheetHelper.IsDiscSheetExtension(extension))
                {
                    EnrichDiscSheetHashesFromTracks(filePath, datCacheService, logger, hashes);
                }
            }

            if (!string.IsNullOrWhiteSpace(sfvCrc))
            {
                if (hashes.TryGetValue("CRC32", out var computedCrc))
                {
                    if (string.Equals(computedCrc, sfvCrc, StringComparison.OrdinalIgnoreCase))
                    {
                        logger?.Debug("Checksum matched release SFV for {0}: {1}", filePath, computedCrc);
                    }
                    else
                    {
                        logger?.Warn("Checksum MISMATCH with release SFV for {0}! Computed: {1}, Expected SFV: {2}", filePath, computedCrc, sfvCrc);
                    }
                }
            }

            if (fileLength >= 0 &&
                HasAnyCryptographicHash(hashes) &&
                (!extension.Equals(".chd", StringComparison.OrdinalIgnoreCase) || HasTrackHash(hashes)) &&
                !hashes.ContainsKey("CORRUPT_ARCHIVE"))
            {
                effectiveFileHashCache.Set(filePath, fileLength, lastWriteTicks, computeSha256, hashes);
            }

            return hashes;
        }

        private static bool HasAnyCryptographicHash(Dictionary<string, string> hashes)
        {
            if (hashes == null || hashes.Count == 0)
            {
                return false;
            }

            return HasTrackHash(hashes) ||
                   (hashes.TryGetValue("CHD-SHA1", out var chdSha1) && !string.IsNullOrWhiteSpace(chdSha1)) ||
                   (hashes.TryGetValue("CHD-RAW-SHA1", out var chdRawSha1) && !string.IsNullOrWhiteSpace(chdRawSha1));
        }

        private static bool HasTrackHash(Dictionary<string, string> hashes)
        {
            if (hashes == null || hashes.Count == 0)
            {
                return false;
            }

            return (hashes.TryGetValue("CRC32", out var crc) && !string.IsNullOrWhiteSpace(crc)) ||
                   (hashes.TryGetValue("MD5", out var md5) && !string.IsNullOrWhiteSpace(md5)) ||
                   (hashes.TryGetValue("SHA-1", out var sha1) && !string.IsNullOrWhiteSpace(sha1)) ||
                   (hashes.TryGetValue("SHA-256", out var sha256) && !string.IsNullOrWhiteSpace(sha256));
        }

        private static void ComputeArchiveHashes(
            string filePath,
            string extension,
            IEnumerable<string> validExtensions,
            IDatCacheService datCacheService,
            Logger logger,
            Dictionary<string, string> hashes)
        {
            var validExtensionSet = validExtensions != null
                ? new HashSet<string>(validExtensions, StringComparer.OrdinalIgnoreCase)
                : null;

            try
            {
                if (extension.Equals(".zip", StringComparison.OrdinalIgnoreCase))
                {
                    ComputeZipArchiveHashes(filePath, validExtensionSet, datCacheService, hashes);
                    return;
                }

                ComputeSharpCompressArchiveHashes(filePath, validExtensionSet, datCacheService, hashes);
            }
            catch (Exception ex)
            {
                if (ex is FileNotFoundException || ex is DirectoryNotFoundException)
                {
                    logger?.Debug("Skipping archive hash inspection for vanished file {0}: {1}", filePath, ex.Message);
                }
                else if (IsCorruptArchiveException(ex))
                {
                    hashes["CORRUPT_ARCHIVE"] = ex.Message;
                    logger?.Warn(ex, "Detected corrupt archive {0}: {1}", filePath, ex.Message);
                }
                else
                {
                    logger?.Error(ex, $"Failed to inspect archive hashes for {filePath}");
                }
            }
        }

        internal static bool IsCorruptArchiveException(Exception ex)
        {
            if (ex == null || ex is UnauthorizedAccessException)
            {
                return false;
            }

            if (ex is InvalidDataException ||
                ex is EndOfStreamException ||
                ex is SharpCompress.Common.ArchiveException)
            {
                return true;
            }

            if ((ex is IndexOutOfRangeException ||
                 ex is ArgumentOutOfRangeException ||
                 ex is FormatException) &&
                ((!string.IsNullOrWhiteSpace(ex.Source) &&
                  ex.Source.StartsWith("SharpCompress", StringComparison.OrdinalIgnoreCase)) ||
                 (!string.IsNullOrWhiteSpace(ex.StackTrace) &&
                  ex.StackTrace.Contains("SharpCompress", StringComparison.OrdinalIgnoreCase))))
            {
                return true;
            }

            if (ex is IOException &&
                !string.IsNullOrWhiteSpace(ex.Message) &&
                (ex.Message.Contains("Zip Header", StringComparison.OrdinalIgnoreCase) ||
                 ex.Message.Contains("Central Directory", StringComparison.OrdinalIgnoreCase) ||
                 ex.Message.Contains("compressed stream", StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }

            return !string.IsNullOrWhiteSpace(ex.Message) &&
                   (ex.Message.Contains("Failed to locate the Zip Header", StringComparison.OrdinalIgnoreCase) ||
                    ex.Message.Contains("End of Central Directory", StringComparison.OrdinalIgnoreCase) ||
                    ex.Message.Contains("Cannot determine compressed stream type", StringComparison.OrdinalIgnoreCase));
        }

        private static void ComputeZipArchiveHashes(
            string filePath,
            HashSet<string> validExtensionSet,
            IDatCacheService datCacheService,
            Dictionary<string, string> hashes)
        {
            try
            {
                using var archive = ZipFile.OpenRead(filePath);
                var romEntries = archive.Entries
                    .Where(e => IsValidArchiveHashCandidate(e.FullName, e.Name, validExtensionSet, allowNestedArchives: false))
                    .OrderBy(e => GetCandidateHashPriority(e.Name))
                    .ThenBy(e => GetTrackPriorityBoost(e.Name))
                    .ThenByDescending(e => e.Length)
                    .ToList();

                if (romEntries.Count == 0)
                {
                    var hasNestedArchive = archive.Entries.Any(e =>
                        !e.FullName.EndsWith("/") &&
                        !e.FullName.EndsWith("\\") &&
                        !ArchiveRepackService.IsJunkEntry(e.FullName, e.Name) &&
                        !RegionHelper.IsBios(e.Name, null, null, e.FullName) &&
                        ArchiveRepackService.IsArchiveExtension(Path.GetExtension(e.Name)));

                    if (hasNestedArchive)
                    {
                        archive.Dispose();
                        TryComputeNestedArchiveHashes(filePath, validExtensionSet, datCacheService, hashes);
                        return;
                    }

                    if (datCacheService != null)
                    {
                        var fallbackEntries = archive.Entries
                            .Where(e => IsBasicArchiveHashCandidate(e.FullName, e.Name, allowNestedArchives: false) && e.Crc32 != 0)
                            .ToList();

                        if (fallbackEntries.Count == 1)
                        {
                            var fallbackEntry = fallbackEntries[0];
                            var crc32Hex = fallbackEntry.Crc32.ToString("x8").ToLowerInvariant();
                            var datMatch = datCacheService.FindBestMatch(crc32Hex);
                            if (IsHeaderCrcDatMatchPlausible(datMatch, fallbackEntry.Length, fallbackEntry.Name, allowCrc32Only: false))
                            {
                                var verifiedHashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                                using (var entryStream = fallbackEntry.Open())
                                {
                                    ComputeStreamHashes(entryStream, verifiedHashes, computeCrc32: false, computeSha256: !OpticalDiscExtensions.Contains(Path.GetExtension(fallbackEntry.Name)));
                                }

                                if (StreamHashesMatchDatEntry(verifiedHashes, datMatch))
                                {
                                    hashes["CRC32"] = crc32Hex;
                                    hashes["ROM_NAME"] = fallbackEntry.Name;
                                    if (fallbackEntry.Length > 0)
                                    {
                                        hashes["ROM_SIZE"] = fallbackEntry.Length.ToString();
                                    }

                                    foreach (var kvp in verifiedHashes)
                                    {
                                        hashes[kvp.Key] = kvp.Value;
                                    }

                                    return;
                                }
                            }
                        }
                    }

                    return;
                }

                if (datCacheService != null)
                {
                    foreach (var candidate in romEntries)
                    {
                        if (candidate.Crc32 == 0)
                        {
                            continue;
                        }

                        var crc32Hex = candidate.Crc32.ToString("x8").ToLowerInvariant();
                        var datMatch = datCacheService.FindBestMatch(crc32Hex);
                        if (!IsHeaderCrcDatMatchPlausible(datMatch, candidate.Length, candidate.Name, allowCrc32Only: true))
                        {
                            continue;
                        }

                        hashes["CRC32"] = crc32Hex;
                        hashes["ROM_NAME"] = candidate.Name;
                        if (candidate.Length > 0)
                        {
                            hashes["ROM_SIZE"] = candidate.Length.ToString();
                        }

                        if (!string.IsNullOrWhiteSpace(datMatch.Sha1) || !string.IsNullOrWhiteSpace(datMatch.Md5) || !string.IsNullOrWhiteSpace(datMatch.Sha256))
                        {
                            CopyHashesFromDatEntry(datMatch, hashes);
                        }
                        else
                        {
                            using var entryStream = candidate.Open();
                            ComputeStreamHashes(entryStream, hashes, computeCrc32: false, computeSha256: !OpticalDiscExtensions.Contains(Path.GetExtension(candidate.Name)));
                        }

                        return;
                    }
                }

                var primary = romEntries[0];
                hashes["CRC32"] = primary.Crc32.ToString("x8").ToLowerInvariant();
                hashes["ROM_NAME"] = primary.Name;
                if (primary.Length > 0)
                {
                    hashes["ROM_SIZE"] = primary.Length.ToString();
                }

                var primaryDat = primary.Crc32 != 0
                    ? datCacheService?.FindBestMatch(hashes["CRC32"])
                    : null;
                if (primary.Crc32 != 0 &&
                    IsHeaderCrcDatMatchPlausible(primaryDat, primary.Length, primary.Name, allowCrc32Only: true) &&
                    (!string.IsNullOrWhiteSpace(primaryDat.Sha1) || !string.IsNullOrWhiteSpace(primaryDat.Md5) || !string.IsNullOrWhiteSpace(primaryDat.Sha256)))
                {
                    CopyHashesFromDatEntry(primaryDat, hashes);
                }
                else
                {
                    using var entryStream = primary.Open();
                    ComputeStreamHashes(entryStream, hashes, computeCrc32: false, computeSha256: !OpticalDiscExtensions.Contains(Path.GetExtension(primary.Name)));
                }

                if (datCacheService != null && !MatchesAnyDatHash(datCacheService, hashes) && romEntries.Count > 1)
                {
                    var fallbackCandidates = new List<ZipArchiveEntry>();
                    fallbackCandidates.AddRange(romEntries.Skip(1).Where(e => !DiscSheetHelper.IsDiscSheetExtension(Path.GetExtension(e.Name))).Take(2));
                    var sheetFallback = romEntries.Skip(1).FirstOrDefault(e => DiscSheetHelper.IsDiscSheetExtension(Path.GetExtension(e.Name)));
                    if (sheetFallback != null)
                    {
                        fallbackCandidates.Add(sheetFallback);
                    }

                    foreach (var fallback in fallbackCandidates)
                    {
                        var candidateHashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                        {
                            ["CRC32"] = fallback.Crc32.ToString("x8").ToLowerInvariant(),
                            ["ROM_NAME"] = fallback.Name
                        };

                        using (var fallbackStream = fallback.Open())
                        {
                            ComputeStreamHashes(fallbackStream, candidateHashes, computeCrc32: false, computeSha256: !OpticalDiscExtensions.Contains(Path.GetExtension(fallback.Name)));
                        }

                        if (MatchesAnyDatHash(datCacheService, candidateHashes))
                        {
                            foreach (var kvp in candidateHashes)
                            {
                                hashes[kvp.Key] = kvp.Value;
                            }

                            return;
                        }
                    }
                }
            }
            catch (InvalidDataException)
            {
                ComputeSharpCompressArchiveHashes(filePath, validExtensionSet, datCacheService, hashes);
            }
        }

        private static void ComputeSharpCompressArchiveHashes(
            string filePath,
            HashSet<string> validExtensionSet,
            IDatCacheService datCacheService,
            Dictionary<string, string> hashes)
        {
            List<(string FullName, string Name, long Size, long Crc)> nonDirEntries;
            List<(string FullName, string Name, long Size, long Crc)> romEntries;
            bool hasNestedArchive;

            var archive = ArchiveFactory.OpenArchive(filePath);
            try
            {
                nonDirEntries = archive.Entries
                    .Where(e => !e.IsDirectory && !string.IsNullOrWhiteSpace(e.Key))
                    .Select(e =>
                    {
                        var fullKey = ArchiveRepackService.NormalizeArchiveEntryPath(e.Key);
                        return (FullName: fullKey, Name: Path.GetFileName(fullKey), Size: e.Size, Crc: (long)(e.Crc ?? 0));
                    })
                    .ToList();

                romEntries = nonDirEntries
                    .Where(x => IsValidArchiveHashCandidate(x.FullName, x.Name, validExtensionSet, allowNestedArchives: false))
                    .OrderBy(x => GetCandidateHashPriority(x.Name))
                    .ThenBy(x => GetTrackPriorityBoost(x.Name))
                    .ThenByDescending(x => x.Size)
                    .ToList();

                hasNestedArchive = romEntries.Count == 0 && nonDirEntries.Any(x =>
                    !ArchiveRepackService.IsJunkEntry(x.FullName, x.Name) &&
                    !RegionHelper.IsBios(x.Name, null, null, x.FullName) &&
                    ArchiveRepackService.IsArchiveExtension(Path.GetExtension(x.Name)));

                if (romEntries.Count == 0)
                {
                    if (hasNestedArchive)
                    {
                        archive.Dispose();
                        archive = null;
                        TryComputeNestedArchiveHashes(filePath, validExtensionSet, datCacheService, hashes);
                        return;
                    }

                    if (datCacheService != null)
                    {
                        var fallbackEntries = nonDirEntries
                            .Where(x => x.Crc != 0 && IsBasicArchiveHashCandidate(x.FullName, x.Name, allowNestedArchives: false))
                            .ToList();

                        if (fallbackEntries.Count == 1)
                        {
                            var fallbackCandidate = fallbackEntries[0];
                            var crc32Hex = ((uint)fallbackCandidate.Crc).ToString("x8").ToLowerInvariant();
                            var datMatch = datCacheService.FindBestMatch(crc32Hex);
                            if (IsHeaderCrcDatMatchPlausible(datMatch, fallbackCandidate.Size, fallbackCandidate.Name, allowCrc32Only: false))
                            {
                                var entry = archive.Entries.FirstOrDefault(e =>
                                    !e.IsDirectory &&
                                    !string.IsNullOrWhiteSpace(e.Key) &&
                                    string.Equals(ArchiveRepackService.NormalizeArchiveEntryPath(e.Key), fallbackCandidate.FullName, StringComparison.OrdinalIgnoreCase));

                                if (entry != null)
                                {
                                    var verifiedHashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                                    using (var entryStream = entry.OpenEntryStream())
                                    {
                                        ComputeStreamHashes(entryStream, verifiedHashes, computeCrc32: false, computeSha256: !OpticalDiscExtensions.Contains(Path.GetExtension(fallbackCandidate.Name)));
                                    }

                                    if (StreamHashesMatchDatEntry(verifiedHashes, datMatch))
                                    {
                                        hashes["CRC32"] = crc32Hex;
                                        hashes["ROM_NAME"] = fallbackCandidate.Name;
                                        if (fallbackCandidate.Size > 0)
                                        {
                                            hashes["ROM_SIZE"] = fallbackCandidate.Size.ToString();
                                        }

                                        foreach (var kvp in verifiedHashes)
                                        {
                                            hashes[kvp.Key] = kvp.Value;
                                        }

                                        return;
                                    }
                                }
                            }
                        }
                    }

                    return;
                }
            }
            finally
            {
                archive?.Dispose();
            }

            if (datCacheService != null)
            {
                foreach (var candidate in romEntries)
                {
                    if (candidate.Crc == 0)
                    {
                        continue;
                    }

                    var crc32Hex = ((uint)candidate.Crc).ToString("x8").ToLowerInvariant();
                    var datMatch = datCacheService.FindBestMatch(crc32Hex);
                    if (!IsHeaderCrcDatMatchPlausible(datMatch, candidate.Size, candidate.Name, allowCrc32Only: true))
                    {
                        continue;
                    }

                    if (!string.IsNullOrWhiteSpace(datMatch.Sha1) ||
                        !string.IsNullOrWhiteSpace(datMatch.Md5) ||
                        !string.IsNullOrWhiteSpace(datMatch.Sha256))
                    {
                        hashes["CRC32"] = crc32Hex;
                        hashes["ROM_NAME"] = candidate.Name;
                        if (candidate.Size > 0)
                        {
                            hashes["ROM_SIZE"] = candidate.Size.ToString();
                        }

                        CopyHashesFromDatEntry(datMatch, hashes);
                        return;
                    }
                }
            }

            var primary = romEntries[0];
            var candidateList = new List<(string FullName, string Name, long Size, long Crc)> { primary };
            if (datCacheService != null && romEntries.Count > 1)
            {
                candidateList.AddRange(romEntries.Skip(1).Where(x => !DiscSheetHelper.IsDiscSheetExtension(Path.GetExtension(x.Name))).Take(2));
                var sheetFallback = romEntries.Skip(1).FirstOrDefault(x => DiscSheetHelper.IsDiscSheetExtension(Path.GetExtension(x.Name)));
                if (!string.IsNullOrWhiteSpace(sheetFallback.FullName) && !candidateList.Any(c => string.Equals(c.FullName, sheetFallback.FullName, StringComparison.OrdinalIgnoreCase)))
                {
                    candidateList.Add(sheetFallback);
                }
            }

            var candidateNameByKey = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var candidate in candidateList)
            {
                candidateNameByKey[candidate.FullName] = candidate.Name;
            }

            Dictionary<string, string> primaryHashes = null;
            Dictionary<string, string> matchedHashes = null;

            ArchiveRepackService.ForEachArchiveEntry(filePath, (rawKey, openStream) =>
            {
                if (matchedHashes != null)
                {
                    return;
                }

                var normalizedKey = ArchiveRepackService.NormalizeArchiveEntryPath(rawKey);
                if (!candidateNameByKey.TryGetValue(normalizedKey, out var candidateName))
                {
                    return;
                }

                var candidateHashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["ROM_NAME"] = candidateName
                };

                using (var entryStream = openStream())
                {
                    ComputeStreamHashes(entryStream, candidateHashes, computeCrc32: true, computeSha256: !OpticalDiscExtensions.Contains(Path.GetExtension(candidateName)));
                }

                if (string.Equals(normalizedKey, primary.FullName, StringComparison.OrdinalIgnoreCase))
                {
                    primaryHashes = candidateHashes;
                }

                if (datCacheService != null && MatchesAnyDatHash(datCacheService, candidateHashes))
                {
                    matchedHashes = candidateHashes;
                }
            });

            var winningHashes = matchedHashes ?? primaryHashes;
            if (winningHashes != null)
            {
                foreach (var kvp in winningHashes)
                {
                    hashes[kvp.Key] = kvp.Value;
                }
            }
        }

        private static void TryComputeNestedArchiveHashes(
            string archivePath,
            HashSet<string> validExtensionSet,
            IDatCacheService datCacheService,
            Dictionary<string, string> hashes)
        {
            var tempDir = Path.Combine(Path.GetTempPath(), "controllarr-nested-hash-" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(tempDir);
                if (!ArchiveRepackService.TryUnwrapGameFromArchive(archivePath, tempDir, out var unwrappedRomPath, out _))
                {
                    return;
                }

                if (string.IsNullOrWhiteSpace(unwrappedRomPath) || !File.Exists(unwrappedRomPath))
                {
                    return;
                }

                var romExt = Path.GetExtension(unwrappedRomPath);
                if (ArchiveRepackService.IsArchiveExtension(romExt))
                {
                    return;
                }

                var unwrappedHashes = ComputeFileOrArchiveHashes(unwrappedRomPath, validExtensionSet, datCacheService);
                hashes["ROM_NAME"] = Path.GetFileName(unwrappedRomPath);
                foreach (var kvp in unwrappedHashes)
                {
                    if (!hashes.ContainsKey(kvp.Key))
                    {
                        hashes[kvp.Key] = kvp.Value;
                    }
                }
            }
            catch (Exception ex)
            {
                StaticLogger.Debug(ex, "Nested archive hash inspection failed in {0}", tempDir);
            }
            finally
            {
                if (Directory.Exists(tempDir))
                {
                    try
                    {
                        Directory.Delete(tempDir, true);
                    }
                    catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException)
                    {
                        StaticLogger.Trace(ex, "Unable to clean up nested archive temp directory {0}", tempDir);
                    }
                }
            }
        }

        private static void EnrichChdHashesFromTracks(
            string chdPath,
            IDatCacheService datCacheService,
            IDiscCompressionService discCompressionService,
            Logger logger,
            Dictionary<string, string> hashes,
            IChdCacheService chdCacheService = null)
        {
            var effectiveChdCache = chdCacheService ?? DefaultChdCache;
            if (ChdHeaderReader.TryReadV5Sha1Hashes(chdPath, out var rawSha1, out var dataSha1))
            {
                if (!string.IsNullOrWhiteSpace(dataSha1))
                {
                    hashes["CHD-SHA1"] = dataSha1;
                }

                if (!string.IsNullOrWhiteSpace(rawSha1))
                {
                    hashes["CHD-RAW-SHA1"] = rawSha1;
                }

                if (datCacheService != null)
                {
                    foreach (var candidateSha1 in new[] { dataSha1, rawSha1 })
                    {
                        if (string.IsNullOrWhiteSpace(candidateSha1))
                        {
                            continue;
                        }

                        var datMatch = datCacheService.FindByChdSha1(candidateSha1) ??
                                       datCacheService.FindBestMatch(null, null, candidateSha1, null) ??
                                       datCacheService.FindBySha1(candidateSha1);
                        if (IsMeaningfulDatMatch(datMatch))
                        {
                            if (string.IsNullOrWhiteSpace(datMatch.ChdSha1))
                            {
                                hashes["SHA-1"] = candidateSha1;
                            }

                            CopyHashesFromDatEntry(datMatch, hashes);
                            hashes["INNER_TRACKS_HASHED"] = "true";
                            hashes["ROM_NAME"] = Path.GetFileName(chdPath);
                            effectiveChdCache.RemoveUnverifiedChd(chdPath);

                            return;
                        }
                    }

                    foreach (var candidateSha1 in new[] { dataSha1, rawSha1 })
                    {
                        if (string.IsNullOrWhiteSpace(candidateSha1) ||
                            !effectiveChdCache.TryGetVerifiedChdHashes(candidateSha1, out var cachedHashes))
                        {
                            continue;
                        }

                        if (MatchesAnyDatHash(datCacheService, cachedHashes))
                        {
                            foreach (var kvp in cachedHashes)
                            {
                                hashes[kvp.Key] = kvp.Value;
                            }

                            hashes["INNER_TRACKS_HASHED"] = "true";
                            hashes["ROM_NAME"] = Path.GetFileName(chdPath);
                            effectiveChdCache.RemoveUnverifiedChd(chdPath);

                            return;
                        }
                    }
                }
            }

            if (datCacheService == null)
            {
                return;
            }

            var chdFileInfo = File.Exists(chdPath) ? new FileInfo(chdPath) : null;
            if (chdFileInfo != null &&
                effectiveChdCache.IsUnverifiedChdUnchanged(chdPath, chdFileInfo.Length, chdFileInfo.LastWriteTimeUtc.Ticks))
            {
                hashes["INNER_TRACKS_HASHED"] = "true";
                return;
            }

            if (ChdCdTrackReader.TryHashCdTracks(
                    chdPath,
                    candidate => MatchesAnyDatHash(datCacheService, candidate),
                    out var cdMatchedHashes,
                    out var allDataTracksHashed,
                    reason => logger?.Debug("In-memory CHD verification fell back to chdman for '{0}': {1}", Path.GetFileName(chdPath), reason)))
            {
                foreach (var kvp in cdMatchedHashes)
                {
                    hashes[kvp.Key] = kvp.Value;
                }

                hashes["INNER_TRACKS_HASHED"] = "true";
                hashes["ROM_NAME"] = Path.GetFileName(chdPath);
                effectiveChdCache.RemoveUnverifiedChd(chdPath);

                effectiveChdCache.RecordVerifiedChdHashes(chdPath, hashes, datCacheService);
                return;
            }

            if (allDataTracksHashed)
            {
                hashes["INNER_TRACKS_HASHED"] = "true";
                if (chdFileInfo != null)
                {
                    effectiveChdCache.MarkUnverifiedChd(chdPath, chdFileInfo.Length, chdFileInfo.LastWriteTimeUtc.Ticks);
                }

                return;
            }

            if (discCompressionService == null)
            {
                return;
            }

            var tempDir = Path.Combine(Path.GetTempPath(), "controllarr-chd-verify-" + Guid.NewGuid().ToString("N"));
            try
            {
                if (discCompressionService.ExtractChdTracksForVerification(chdPath, tempDir, out var cuePath) &&
                    !string.IsNullOrWhiteSpace(cuePath) &&
                    File.Exists(cuePath))
                {
                    if (DiscSheetHelper.ResolveTrackFilesPrioritizingData(cuePath).Any(File.Exists))
                    {
                        hashes["INNER_TRACKS_HASHED"] = "true";
                    }

                    EnrichDiscSheetHashesFromTracks(cuePath, datCacheService, logger, hashes, Path.GetFileName(chdPath));

                    if (chdFileInfo != null)
                    {
                        if (MatchesAnyDatHash(datCacheService, hashes))
                        {
                            effectiveChdCache.RemoveUnverifiedChd(chdPath);
                            effectiveChdCache.RecordVerifiedChdHashes(chdPath, hashes, datCacheService);
                        }
                        else
                        {
                            effectiveChdCache.MarkUnverifiedChd(chdPath, chdFileInfo.Length, chdFileInfo.LastWriteTimeUtc.Ticks);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                logger?.Debug(ex, "Unable to verify inner tracks of CHD {0}", chdPath);
            }
            finally
            {
                try
                {
                    if (Directory.Exists(tempDir))
                    {
                        Directory.Delete(tempDir, true);
                    }
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException)
                {
                    (logger ?? StaticLogger).Trace(ex, "Unable to clean up CHD extraction temp directory {0}", tempDir);
                }
            }
        }

        private static void EnrichDiscSheetHashesFromTracks(
            string sheetPath,
            IDatCacheService datCacheService,
            Logger logger,
            Dictionary<string, string> hashes,
            string originalRomName = null)
        {
            if (datCacheService != null && MatchesAnyDatHash(datCacheService, hashes))
            {
                return;
            }

            if (string.Equals(Path.GetExtension(sheetPath), ".cue", StringComparison.OrdinalIgnoreCase))
            {
                var slices = DiscSheetHelper.ResolveCueTrackSlicesPrioritizingData(sheetPath);
                if (slices.Count == 0)
                {
                    return;
                }

                var maxSlicesToCheck = datCacheService == null ? 1 : Math.Min(16, slices.Count);
                for (var i = 0; i < maxSlicesToCheck; i++)
                {
                    var slice = slices[i];
                    if (!File.Exists(slice.FilePath))
                    {
                        continue;
                    }

                    try
                    {
                        using var stream = new FileStream(slice.FilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 2 * 1024 * 1024, FileOptions.SequentialScan);
                        var trackHashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                        ComputeStreamSliceHashes(stream, slice.StartOffsetBytes, slice.LengthBytes, trackHashes, computeCrc32: true);

                        if (datCacheService == null || MatchesAnyDatHash(datCacheService, trackHashes))
                        {
                            foreach (var kvp in trackHashes)
                            {
                                hashes[kvp.Key] = kvp.Value;
                            }

                            hashes["ROM_NAME"] = !string.IsNullOrWhiteSpace(originalRomName)
                                ? originalRomName
                                : Path.GetFileName(sheetPath);
                            return;
                        }

                        if (slice.IsDataTrack && slice.LengthBytes >= 2352 && slice.LengthBytes % 2352 == 0)
                        {
                            var userDataHashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                            ChdCdTrackReader.ComputeMode1OrMode2UserDataHashes(stream, slice.StartOffsetBytes, slice.LengthBytes, userDataHashes, computeCrc32: true);
                            if (MatchesAnyDatHash(datCacheService, userDataHashes))
                            {
                                foreach (var kvp in userDataHashes)
                                {
                                    hashes[kvp.Key] = kvp.Value;
                                }

                                hashes["ROM_NAME"] = !string.IsNullOrWhiteSpace(originalRomName)
                                    ? originalRomName
                                    : Path.GetFileName(sheetPath);
                                return;
                            }
                        }

                        if (slice.PregapStartOffsetBytes.HasValue)
                        {
                            var pregapLength = (slice.StartOffsetBytes + slice.LengthBytes) - slice.PregapStartOffsetBytes.Value;
                            var pregapHashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                            ComputeStreamSliceHashes(stream, slice.PregapStartOffsetBytes.Value, pregapLength, pregapHashes, computeCrc32: true);

                            if (MatchesAnyDatHash(datCacheService, pregapHashes))
                            {
                                foreach (var kvp in pregapHashes)
                                {
                                    hashes[kvp.Key] = kvp.Value;
                                }

                                hashes["ROM_NAME"] = !string.IsNullOrWhiteSpace(originalRomName)
                                    ? originalRomName
                                    : Path.GetFileName(sheetPath);
                                return;
                            }

                            if (slice.IsDataTrack && pregapLength >= 2352 && pregapLength % 2352 == 0)
                            {
                                var pregapUserHashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                                ChdCdTrackReader.ComputeMode1OrMode2UserDataHashes(stream, slice.PregapStartOffsetBytes.Value, pregapLength, pregapUserHashes, computeCrc32: true);
                                if (MatchesAnyDatHash(datCacheService, pregapUserHashes))
                                {
                                    foreach (var kvp in pregapUserHashes)
                                    {
                                        hashes[kvp.Key] = kvp.Value;
                                    }

                                    hashes["ROM_NAME"] = !string.IsNullOrWhiteSpace(originalRomName)
                                        ? originalRomName
                                        : Path.GetFileName(sheetPath);
                                    return;
                                }
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        logger?.Debug(ex, "Unable to compute track slice hashes for {0} (track {1})", slice.FilePath, slice.TrackNumber);
                    }
                }

                if (datCacheService != null && slices.Count > 1)
                {
                    var singleBinPath = slices[0].FilePath;
                    var allShareSameFile = !string.IsNullOrWhiteSpace(singleBinPath) &&
                                           File.Exists(singleBinPath) &&
                                           slices.All(s => string.Equals(s.FilePath, singleBinPath, StringComparison.OrdinalIgnoreCase));

                    if (allShareSameFile)
                    {
                        try
                        {
                            using var mergedStream = new FileStream(singleBinPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 2 * 1024 * 1024, FileOptions.SequentialScan);
                            var mergedHashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                            ComputeStreamHashes(mergedStream, mergedHashes, computeCrc32: true, computeSha256: true);
                            if (MatchesAnyDatHash(datCacheService, mergedHashes))
                            {
                                foreach (var kvp in mergedHashes)
                                {
                                    hashes[kvp.Key] = kvp.Value;
                                }

                                hashes["ROM_NAME"] = !string.IsNullOrWhiteSpace(originalRomName)
                                    ? originalRomName
                                    : Path.GetFileName(sheetPath);
                            }
                        }
                        catch (Exception ex)
                        {
                            logger?.Debug(ex, "Unable to compute merged disc BIN hashes for {0}", singleBinPath);
                        }
                    }
                }

                return;
            }

            var tracks = DiscSheetHelper.ResolveTrackFilesPrioritizingData(sheetPath);
            if (tracks.Count == 0)
            {
                return;
            }

            var maxTracksToCheck = datCacheService == null ? 1 : Math.Min(8, tracks.Count);
            for (var i = 0; i < maxTracksToCheck; i++)
            {
                var trackPath = tracks[i];
                if (!File.Exists(trackPath))
                {
                    continue;
                }

                try
                {
                    var trackHashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    using (var stream = new FileStream(trackPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 2 * 1024 * 1024, FileOptions.SequentialScan))
                    {
                        ComputeStreamHashes(stream, trackHashes, computeCrc32: true, computeSha256: false);
                    }

                    if (datCacheService == null || MatchesAnyDatHash(datCacheService, trackHashes))
                    {
                        foreach (var kvp in trackHashes)
                        {
                            hashes[kvp.Key] = kvp.Value;
                        }

                        hashes["ROM_NAME"] = !string.IsNullOrWhiteSpace(originalRomName)
                            ? originalRomName
                            : Path.GetFileName(sheetPath);
                        return;
                    }
                }
                catch (Exception ex)
                {
                    logger?.Debug(ex, "Unable to compute track hashes for {0}", trackPath);
                }
            }
        }

        private static bool IsBasicArchiveHashCandidate(string fullName, string name, bool allowNestedArchives)
        {
            if (string.IsNullOrWhiteSpace(fullName) ||
                fullName.EndsWith("/") ||
                fullName.EndsWith("\\") ||
                ArchiveRepackService.IsJunkEntry(fullName, name))
            {
                return false;
            }

            var ext = Path.GetExtension(name);
            if (!string.IsNullOrWhiteSpace(ext) && ExcludedNonGameExtensions.Contains(ext))
            {
                return false;
            }

            if (!allowNestedArchives && !string.IsNullOrWhiteSpace(ext) && ArchiveRepackService.IsArchiveExtension(ext))
            {
                return false;
            }

            return !RegionHelper.IsBios(name, null, null, fullName);
        }

        private static bool IsValidArchiveHashCandidate(string fullName, string name, HashSet<string> validExtensionSet, bool allowNestedArchives)
        {
            if (!IsBasicArchiveHashCandidate(fullName, name, allowNestedArchives))
            {
                return false;
            }

            var ext = Path.GetExtension(name);
            if (string.IsNullOrWhiteSpace(ext))
            {
                return false;
            }

            return (validExtensionSet != null && validExtensionSet.Contains(ext)) ||
                   MediaFileExtensions.RomExtensions.Contains(ext) ||
                   DiscSheetHelper.IsCompanionTrackExtension(ext) ||
                   SplitRomChipExtensionRegex.IsMatch(ext);
        }

        private static int GetCandidateHashPriority(string fileName)
        {
            var ext = Path.GetExtension(fileName);
            if (DiscSheetHelper.IsDiscSheetExtension(ext))
            {
                return 2;
            }

            if (ArchiveRepackService.IsArchiveExtension(ext))
            {
                return 1;
            }

            return 0;
        }

        private static int GetTrackPriorityBoost(string fileName)
        {
            if (string.IsNullOrWhiteSpace(fileName))
            {
                return 1;
            }

            if (fileName.Contains("(Track 01)", StringComparison.OrdinalIgnoreCase) ||
                fileName.Contains("(Track 1)", StringComparison.OrdinalIgnoreCase) ||
                fileName.Contains("Track 01", StringComparison.OrdinalIgnoreCase) ||
                fileName.Contains("Track 1", StringComparison.OrdinalIgnoreCase))
            {
                return 0;
            }

            return 1;
        }

        private static bool IsMeaningfulDatMatch(DatEntry datEntry)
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

        private static bool IsHeaderCrcDatMatchPlausible(DatEntry datMatch, long entrySize, string entryName, bool allowCrc32Only)
        {
            if (!IsMeaningfulDatMatch(datMatch))
            {
                return false;
            }

            if (datMatch.Size > 0 && entrySize > 0 && datMatch.Size != entrySize)
            {
                return false;
            }

            var isCrc32Only = string.IsNullOrWhiteSpace(datMatch.Sha256) &&
                              string.IsNullOrWhiteSpace(datMatch.Sha1) &&
                              string.IsNullOrWhiteSpace(datMatch.Md5) &&
                              string.IsNullOrWhiteSpace(datMatch.ChdSha1);

            if (isCrc32Only && !allowCrc32Only)
            {
                return false;
            }

            if (!string.IsNullOrWhiteSpace(entryName))
            {
                var datExt = !string.IsNullOrWhiteSpace(datMatch.RomName) ? Path.GetExtension(datMatch.RomName) : null;
                var datSlug = !string.IsNullOrWhiteSpace(datExt) ? PlatformCompatibilityValidator.GetPlatformByExtension(datExt) : null;
                if (!string.IsNullOrWhiteSpace(datSlug))
                {
                    if (!PlatformCompatibilityValidator.IsLocalFileCompatible(entryName, datSlug))
                    {
                        return false;
                    }

                    if (isCrc32Only && PlatformCatalogService.CartridgePlatforms.Contains(datSlug))
                    {
                        var entryExt = Path.GetExtension(entryName);
                        if (string.IsNullOrWhiteSpace(entryExt))
                        {
                            return false;
                        }

                        var matchesDatExt = string.Equals(entryExt, datExt, StringComparison.OrdinalIgnoreCase);
                        var matchesExclusive = PlatformCatalogService.ExclusiveExtensionsByPlatform.TryGetValue(datSlug, out var exts) &&
                                               exts.Contains(entryExt);
                        if (!matchesDatExt && !matchesExclusive)
                        {
                            return false;
                        }
                    }
                }
            }

            return true;
        }

        private static bool StreamHashesMatchDatEntry(Dictionary<string, string> computedHashes, DatEntry datMatch)
        {
            if (computedHashes == null || datMatch == null)
            {
                return false;
            }

            var matchedAny = false;

            if (!string.IsNullOrWhiteSpace(datMatch.Sha256) &&
                computedHashes.TryGetValue("SHA-256", out var sha256) &&
                !string.IsNullOrWhiteSpace(sha256))
            {
                if (!string.Equals(sha256.Trim(), datMatch.Sha256.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }

                matchedAny = true;
            }

            if (!string.IsNullOrWhiteSpace(datMatch.Sha1) &&
                computedHashes.TryGetValue("SHA-1", out var sha1) &&
                !string.IsNullOrWhiteSpace(sha1))
            {
                if (!string.Equals(sha1.Trim(), datMatch.Sha1.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }

                matchedAny = true;
            }

            if (!string.IsNullOrWhiteSpace(datMatch.Md5) &&
                computedHashes.TryGetValue("MD5", out var md5) &&
                !string.IsNullOrWhiteSpace(md5))
            {
                if (!string.Equals(md5.Trim(), datMatch.Md5.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }

                matchedAny = true;
            }

            return matchedAny;
        }

        private static bool MatchesAnyDatHash(IDatCacheService datCacheService, Dictionary<string, string> hashes)
        {
            if (datCacheService == null || hashes == null || hashes.Count == 0)
            {
                return false;
            }

            hashes.TryGetValue("SHA-256", out var sha256);
            hashes.TryGetValue("SHA-1", out var sha1);
            hashes.TryGetValue("MD5", out var md5);
            hashes.TryGetValue("CRC32", out var crc32);

            if (IsMeaningfulDatMatch(datCacheService.FindBestMatch(crc32, md5, sha1, sha256)))
            {
                return true;
            }

            return hashes.TryGetValue("CHD-SHA1", out var chdSha1) &&
                   !string.IsNullOrWhiteSpace(chdSha1) &&
                   IsMeaningfulDatMatch(datCacheService.FindByChdSha1(chdSha1));
        }

        private static void CopyHashesFromDatEntry(DatEntry datMatch, Dictionary<string, string> hashes)
        {
            if (datMatch == null || hashes == null)
            {
                return;
            }

            if (!string.IsNullOrWhiteSpace(datMatch.Crc32) && !hashes.ContainsKey("CRC32"))
            {
                hashes["CRC32"] = datMatch.Crc32.ToLowerInvariant();
            }

            if (!string.IsNullOrWhiteSpace(datMatch.Sha1))
            {
                hashes["SHA-1"] = datMatch.Sha1.ToLowerInvariant();
            }

            if (!string.IsNullOrWhiteSpace(datMatch.Md5))
            {
                hashes["MD5"] = datMatch.Md5.ToLowerInvariant();
            }

            if (!string.IsNullOrWhiteSpace(datMatch.Sha256))
            {
                hashes["SHA-256"] = datMatch.Sha256.ToLowerInvariant();
            }

            if (!string.IsNullOrWhiteSpace(datMatch.ChdSha1) && !hashes.ContainsKey("CHD-SHA1"))
            {
                hashes["CHD-SHA1"] = datMatch.ChdSha1.ToLowerInvariant();
            }
        }

        private static void ComputeStreamHashes(Stream stream, Dictionary<string, string> hashes, bool computeCrc32, bool computeSha256 = true)
        {
            RomStreamHasher.ComputeStreamHashes(stream, hashes, computeCrc32, computeSha256);
        }

        private static void ComputeStreamSliceHashes(Stream stream, long offset, long length, Dictionary<string, string> hashes, bool computeCrc32, bool computeSha256 = true)
        {
            RomStreamHasher.ComputeStreamSliceHashes(stream, offset, length, hashes, computeCrc32, computeSha256);
        }

        public static string TryGetCrcFromSfv(string filePath)
        {
            try
            {
                var directory = Path.GetDirectoryName(filePath);
                if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory))
                {
                    return null;
                }

                var fileName = Path.GetFileName(filePath);
                var sfvFiles = Directory.GetFiles(directory, "*.sfv");
                foreach (var sfvFile in sfvFiles)
                {
                    var lines = File.ReadAllLines(sfvFile);
                    foreach (var line in lines)
                    {
                        var trimmed = line.Trim();
                        if (string.IsNullOrWhiteSpace(trimmed) || trimmed.StartsWith(";") || trimmed.StartsWith("#"))
                        {
                            continue;
                        }

                        var lastSpace = trimmed.LastIndexOfAny(new[] { ' ', '\t' });
                        if (lastSpace > 0)
                        {
                            var filePart = trimmed.Substring(0, lastSpace).Trim();
                            var crcPart = trimmed.Substring(lastSpace + 1).Trim();

                            if (crcPart.Length == 8 &&
                                (string.Equals(filePart, fileName, StringComparison.OrdinalIgnoreCase) ||
                                 string.Equals(Path.GetFileName(filePart), fileName, StringComparison.OrdinalIgnoreCase)))
                            {
                                return crcPart.ToLowerInvariant();
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                StaticLogger.Trace(ex, "Unable to read SFV checksum sidecar for {0}", filePath);
            }

            return null;
        }

        public static int ComputeStablePositiveInt32(string input)
        {
            return RomStreamHasher.ComputeStablePositiveInt32(input);
        }
    }
}
