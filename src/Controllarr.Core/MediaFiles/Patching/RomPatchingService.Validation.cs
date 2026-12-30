using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using Controllarr.Common.Extensions;
using Controllarr.Core.MediaFiles.Archive;
using Controllarr.Core.MetadataSource.Game;
using Controllarr.Core.Platforms;
using Controllarr.Core.Qualities;
using NLog;
using SharpCompress.Archives;

namespace Controllarr.Core.MediaFiles.Patching
{
    public partial class RomPatchingService
    {
        private static readonly Logger StaticLogger = LogManager.GetCurrentClassLogger();

        private static bool IsArchiveExtension(string ext)
        {
            return string.Equals(ext, ".zip", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(ext, ".7z", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(ext, ".rar", StringComparison.OrdinalIgnoreCase);
        }

        private static string GetPatchedDownloadsDirectory()
        {
            return Path.Combine(Path.GetTempPath(), "controllarr_patched_downloads");
        }

        private static void PurgeExpiredPatchedDownloads()
        {
            var cutoff = DateTime.UtcNow - PatchedDownloadTtl;
            foreach (var kvp in PatchedDownloads)
            {
                if (kvp.Value == null || kvp.Value.CreatedUtc < cutoff)
                {
                    if (PatchedDownloads.TryRemove(kvp.Key, out var removed) && !string.IsNullOrWhiteSpace(removed?.FilePath))
                    {
                        try
                        {
                            if (File.Exists(removed.FilePath))
                            {
                                File.Delete(removed.FilePath);
                            }
                        }
                        catch (Exception ex)
                        {
                            StaticLogger.Trace(ex, "Unable to delete expired patched download {0}", removed.FilePath);
                        }
                    }
                }
            }
        }

        private static string StorePatchedDownload(string sourceFilePath, string downloadFileName, string outputExt)
        {
            PurgeExpiredPatchedDownloads();

            var downloadsDir = GetPatchedDownloadsDirectory();
            Directory.CreateDirectory(downloadsDir);

            var token = Guid.NewGuid().ToString("N");
            var safeExt = string.IsNullOrWhiteSpace(outputExt) ? ".bin" : outputExt;
            var destinationPath = Path.Combine(downloadsDir, token + safeExt);
            File.Copy(sourceFilePath, destinationPath, overwrite: true);

            PatchedDownloads[token] = new PatchedDownloadRecord
            {
                FilePath = destinationPath,
                DownloadFileName = downloadFileName,
                CreatedUtc = DateTime.UtcNow
            };

            return token;
        }

        private static bool TryMatchBpsSourceBytes(
            byte[] bytes,
            string ext,
            uint expectedSourceCrc32,
            long? expectedSourceSize,
            out byte[] matchedBytes,
            out uint actualCrc32)
        {
            actualCrc32 = ComputeCrc32Uint(bytes, 0, bytes.Length);
            if (actualCrc32 == expectedSourceCrc32 &&
                (!expectedSourceSize.HasValue || bytes.LongLength == expectedSourceSize.Value))
            {
                matchedBytes = bytes;
                return true;
            }

            var isSnesRom = string.Equals(ext, ".sfc", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(ext, ".smc", StringComparison.OrdinalIgnoreCase);
            if (isSnesRom && bytes.Length > 512 && bytes.Length % 1024 == 512)
            {
                var unheaderedLen = bytes.Length - 512;
                if (!expectedSourceSize.HasValue || unheaderedLen == expectedSourceSize.Value)
                {
                    var unheaderedCrc = ComputeCrc32Uint(bytes, 512, unheaderedLen);
                    if (unheaderedCrc == expectedSourceCrc32)
                    {
                        var unheadered = new byte[unheaderedLen];
                        Buffer.BlockCopy(bytes, 512, unheadered, 0, unheaderedLen);
                        matchedBytes = unheadered;
                        actualCrc32 = unheaderedCrc;
                        return true;
                    }
                }
            }

            matchedBytes = null;
            return false;
        }

        private static bool VerifyExpectedBaseChecksums(
            byte[] bytes,
            string fileName,
            RomPatchRequestModel request,
            out string errorMessage)
        {
            errorMessage = null;
            var expectedCrc = request.ExpectedBaseRomCrc32?.Trim().ToLowerInvariant();
            var expectedMd5 = request.ExpectedBaseRomMd5?.Trim().ToLowerInvariant();
            var expectedSha1 = request.ExpectedBaseRomSha1?.Trim().ToLowerInvariant();

            if (string.IsNullOrWhiteSpace(expectedCrc) &&
                string.IsNullOrWhiteSpace(expectedMd5) &&
                string.IsNullOrWhiteSpace(expectedSha1))
            {
                return true;
            }

            var (actualCrc, actualMd5, actualSha1, _) = ComputeAllHashes(bytes);
            if (!string.IsNullOrWhiteSpace(expectedCrc) && !string.Equals(actualCrc, expectedCrc, StringComparison.OrdinalIgnoreCase))
            {
                errorMessage = $"Selected base ROM '{fileName}' has CRC32 {actualCrc}, which does not match expected base ROM CRC32 {expectedCrc}.";
                return false;
            }

            if (!string.IsNullOrWhiteSpace(expectedMd5) && !string.Equals(actualMd5, expectedMd5, StringComparison.OrdinalIgnoreCase))
            {
                errorMessage = $"Selected base ROM '{fileName}' has MD5 {actualMd5}, which does not match expected base ROM MD5 {expectedMd5}.";
                return false;
            }

            if (!string.IsNullOrWhiteSpace(expectedSha1) && !string.Equals(actualSha1, expectedSha1, StringComparison.OrdinalIgnoreCase))
            {
                errorMessage = $"Selected base ROM '{fileName}' has SHA-1 {actualSha1}, which does not match expected base ROM SHA-1 {expectedSha1}.";
                return false;
            }

            return true;
        }

        private static bool ValidateBaseRomCompatibility(
            string path,
            string innerExt,
            long byteLength,
            RomPatchFormat format,
            out string errorMessage)
        {
            var outerExt = Path.GetExtension(path);
            var effectiveExt = !string.IsNullOrWhiteSpace(innerExt) ? innerExt : outerExt;

            if (NonPatchableCompressedDiscExtensions.Contains(outerExt) ||
                NonPatchableCompressedDiscExtensions.Contains(innerExt ?? string.Empty))
            {
                errorMessage = $"'{Path.GetFileName(path)}' is a compressed disc container ({effectiveExt}) and cannot be patched directly. Decompress to a raw image or select an uncompressed retail ROM.";
                return false;
            }

            if (format == RomPatchFormat.Ips)
            {
                if (OpticalDiscExtensionsForIps.Contains(outerExt) ||
                    OpticalDiscExtensionsForIps.Contains(innerExt ?? string.Empty))
                {
                    errorMessage = $"IPS patches only support cartridge ROM formats and cannot be applied to '{Path.GetFileName(path)}' ({effectiveExt}).";
                    return false;
                }

                if (byteLength > MaxIpsRomBytes)
                {
                    errorMessage = $"IPS patches use 24-bit offsets (cartridge ROMs) and cannot be applied to '{Path.GetFileName(path)}' ({byteLength / (1024 * 1024)} MiB).";
                    return false;
                }
            }

            errorMessage = null;
            return true;
        }

        private static (long? SourceSize, long? TargetSize, uint? SourceCrc32, uint? TargetCrc32) TryReadBpsHeaderInfo(byte[] patchBytes)
        {
            if (patchBytes == null || patchBytes.Length < 16 ||
                patchBytes[0] != (byte)'B' ||
                patchBytes[1] != (byte)'P' ||
                patchBytes[2] != (byte)'S' ||
                patchBytes[3] != (byte)'1')
            {
                return (null, null, null, null);
            }

            try
            {
                var pos = 4;
                var sourceSize = ReadBpsVarInt(patchBytes, ref pos);
                var targetSize = ReadBpsVarInt(patchBytes, ref pos);
                var sourceCrc = BitConverter.ToUInt32(patchBytes, patchBytes.Length - 12);
                var targetCrc = BitConverter.ToUInt32(patchBytes, patchBytes.Length - 8);
                return (sourceSize, targetSize, sourceCrc, targetCrc);
            }
            catch (Exception ex)
            {
                StaticLogger.Trace(ex, "Unable to parse BPS patch header metadata");
                return (null, null, TryReadBpsSourceCrc32Internal(patchBytes), TryReadBpsTargetCrc32Internal(patchBytes));
            }
        }

        private static uint? TryReadBpsSourceCrc32Internal(byte[] patchBytes) =>
            patchBytes.Length >= 16 ? BitConverter.ToUInt32(patchBytes, patchBytes.Length - 12) : null;

        private static uint? TryReadBpsTargetCrc32Internal(byte[] patchBytes) =>
            patchBytes.Length >= 16 ? BitConverter.ToUInt32(patchBytes, patchBytes.Length - 8) : null;

        private static long? TryInspectIpsMaxEndOffset(byte[] patchBytes)
        {
            if (patchBytes == null || patchBytes.Length < 8 ||
                patchBytes[0] != (byte)'P' ||
                patchBytes[1] != (byte)'A' ||
                patchBytes[2] != (byte)'T' ||
                patchBytes[3] != (byte)'C' ||
                patchBytes[4] != (byte)'H')
            {
                return null;
            }

            long maxEnd = 0;
            var pos = 5;

            while (pos + 3 <= patchBytes.Length)
            {
                if (patchBytes[pos] == (byte)'E' &&
                    patchBytes[pos + 1] == (byte)'O' &&
                    patchBytes[pos + 2] == (byte)'F')
                {
                    return maxEnd;
                }

                if (pos + 5 > patchBytes.Length)
                {
                    return maxEnd > 0 ? maxEnd : null;
                }

                var offset = (patchBytes[pos] << 16) | (patchBytes[pos + 1] << 8) | patchBytes[pos + 2];
                var size = (patchBytes[pos + 3] << 8) | patchBytes[pos + 4];
                pos += 5;

                if (size == 0)
                {
                    if (pos + 3 > patchBytes.Length)
                    {
                        return maxEnd > 0 ? maxEnd : null;
                    }

                    var rleCount = (patchBytes[pos] << 8) | patchBytes[pos + 1];
                    pos += 3;
                    var end = (long)offset + rleCount;
                    if (end > maxEnd)
                    {
                        maxEnd = end;
                    }
                }
                else
                {
                    if (pos + size > patchBytes.Length)
                    {
                        return maxEnd > 0 ? maxEnd : null;
                    }

                    pos += size;
                    var end = (long)offset + size;
                    if (end > maxEnd)
                    {
                        maxEnd = end;
                    }
                }
            }

            return maxEnd > 0 ? maxEnd : null;
        }

        private static (byte[] RomBytes, string Extension) ReadRomBytesAndExtension(string path)
        {
            var ext = Path.GetExtension(path);
            if (NonPatchableCompressedDiscExtensions.Contains(ext))
            {
                return (null, ext);
            }

            if (string.Equals(ext, ".zip", StringComparison.OrdinalIgnoreCase))
            {
                using (var archive = ZipFile.OpenRead(path))
                {
                    var entry = archive.Entries.FirstOrDefault(e =>
                        e.Length > 0 &&
                        !ArchiveRepackService.IsJunkEntry(e.FullName, e.Name));
                    if (entry != null)
                    {
                        using (var s = entry.Open())
                        using (var ms = new MemoryStream())
                        {
                            s.CopyTo(ms);
                            return (ms.ToArray(), Path.GetExtension(entry.Name));
                        }
                    }
                }

                return (null, ext);
            }

            if (string.Equals(ext, ".7z", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(ext, ".rar", StringComparison.OrdinalIgnoreCase))
            {
                using (var archive = ArchiveFactory.OpenArchive(path))
                {
                    var entry = archive.Entries.FirstOrDefault(e =>
                        !e.IsDirectory &&
                        e.Size > 0 &&
                        !string.IsNullOrWhiteSpace(e.Key) &&
                        !ArchiveRepackService.IsJunkEntry(e.Key, Path.GetFileName(e.Key)));
                    if (entry != null)
                    {
                        using (var s = entry.OpenEntryStream())
                        using (var ms = new MemoryStream())
                        {
                            s.CopyTo(ms);
                            return (ms.ToArray(), Path.GetExtension(entry.Key));
                        }
                    }
                }

                return (null, ext);
            }

            return (File.ReadAllBytes(path), ext);
        }

        private (int? EpisodeId, int? EpisodeFileId) RegisterPatchedRomInLibrary(
            Platform series,
            string hackTitle,
            string outputRomPath,
            long byteSize,
            int? targetEpisodeId = null,
            int targetRegionNumber = GameCatalogProxy.RegionRomHacks)
        {
            if (_episodeService == null || _mediaFileService == null)
            {
                return (null, null);
            }

            try
            {
                var existingEpisodes = _episodeService.GetEpisodeBySeries(series.Id) ?? new List<Game>();
                var hackEpisode = (targetEpisodeId.HasValue
                        ? existingEpisodes.FirstOrDefault(e => e.Id == targetEpisodeId.Value)
                        : null)
                    ?? existingEpisodes.FirstOrDefault(e =>
                        e.RegionNumber == targetRegionNumber &&
                        string.Equals(e.Title, hackTitle, StringComparison.OrdinalIgnoreCase));

                if (hackEpisode == null)
                {
                    var nextEpNum = existingEpisodes
                        .Where(e => e.RegionNumber == targetRegionNumber)
                        .Select(e => e.GameNumber)
                        .DefaultIfEmpty(0)
                        .Max() + 1;

                    hackEpisode = new Game
                    {
                        PlatformId = series.Id,
                        CatalogId = Math.Abs(HashCode.Combine(series.CatalogId, hackTitle.ToLowerInvariant())) + 500000,
                        RegionNumber = targetRegionNumber,
                        GameNumber = nextEpNum,
                        AbsoluteGameNumber = nextEpNum,
                        Title = hackTitle,
                        FinaleType = targetRegionNumber == GameCatalogProxy.RegionTranslations ? "Translation" : "ROM Hack",
                        Overview = $"Patched ROM hack / translation generated onto verified {series.Title} retail base ROM.",
                        ReleaseDate = DateTime.UtcNow.ToString("yyyy-MM-dd"),
                        ReleaseDateUtc = DateTime.UtcNow,
                        Monitored = true,
                        Ratings = new Ratings { Votes = 100, Value = 9.0m }
                    };

                    _episodeService.InsertMany(new List<Game> { hackEpisode });
                }

                var relativePath = series.Path.GetRelativePath(outputRomPath);
                var existingFiles = _mediaFileService.GetFilesWithRelativePath(series.Id, relativePath);
                foreach (var old in existingFiles)
                {
                    _mediaFileService.Delete(old, DeleteMediaFileReason.Upgrade);
                }

                var episodeFile = new RomFile
                {
                    PlatformId = series.Id,
                    RegionNumber = hackEpisode.RegionNumber,
                    RelativePath = relativePath,
                    Size = byteSize,
                    DateAdded = DateTime.UtcNow,
                    Quality = new QualityModel(Quality.Unknown),
                    Games = new List<Game> { hackEpisode }
                };

                var savedFile = _mediaFileService.Add(episodeFile);
                return (hackEpisode.Id, savedFile?.Id);
            }
            catch (Exception ex)
            {
                _logger?.Debug(ex, "Unable to register patched ROM in media file database for {0}", hackTitle);
                return (null, null);
            }
        }

        private static string NormalizeMatchKey(string input)
        {
            if (string.IsNullOrWhiteSpace(input))
            {
                return string.Empty;
            }

            var idx = input.IndexOf('(');
            var basePart = idx > 0 ? input.Substring(0, idx) : input;
            var bracketIdx = basePart.IndexOf('[');
            if (bracketIdx > 0)
            {
                basePart = basePart.Substring(0, bracketIdx);
            }

            return new string(basePart.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());
        }

        private static string SanitizeFileName(string name)
        {
            var invalid = Path.GetInvalidFileNameChars();
            return new string(name.Select(c => invalid.Contains(c) ? '_' : c).ToArray()).Trim();
        }

        private static void EnsureCapacity(List<byte> buffer, int requiredSize)
        {
            if (buffer.Count < requiredSize)
            {
                buffer.AddRange(new byte[requiredSize - buffer.Count]);
            }
        }

        private static long ReadBpsVarInt(byte[] data, ref int pos)
        {
            long result = 0;
            long shift = 1;

            while (true)
            {
                if (pos >= data.Length)
                {
                    throw new InvalidDataException("Unexpected end of BPS stream while reading variable-length integer.");
                }

                var b = data[pos++];
                result += (b & 0x7F) * shift;
                if ((b & 0x80) != 0)
                {
                    break;
                }

                shift <<= 7;
                result += shift;
            }

            return result;
        }
    }
}
