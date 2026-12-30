using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using NLog;

namespace Controllarr.Core.MediaFiles.Disc
{
    public static partial class ChdCdTrackReader
    {
        private const int CdFrameBytes = 2448;
        private const int CdSectorBytes = 2352;
        private const int DvdUnitBytes = 2048;
        private const int CdTrackPadding = 4;
        private const int MaxDataTracksToCheck = 16;

        private const uint CodecZlib = 0x7A6C6962;
        private const uint CodecLzma = 0x6C7A6D61;
        private const uint CodecZstd = 0x7A737464;
        private const uint CodecHuff = 0x68756666;
        private const uint CodecFlac = 0x666C6163;
        private const uint CodecCdZlib = 0x63647A6C;
        private const uint CodecCdLzma = 0x63646C7A;
        private const uint CodecCdZstd = 0x63647A73;
        private const uint CodecCdFlac = 0x6364666C;

        private const uint TagCht2 = 0x43485432;
        private const uint TagChtr = 0x43485452;
        private const uint TagChgd = 0x43484744;
        private const uint TagChse = 0x43485345;

        private const byte CompNone = 4;
        private const byte CompSelf = 5;
        private const byte CompParent = 6;
        private const byte CompRleSmall = 7;
        private const byte CompRleLarge = 8;
        private const byte CompSelf0 = 9;
        private const byte CompSelf1 = 10;
        private const byte CompParent0 = 11;
        private const byte CompParent1 = 12;
        private const byte CompParentSelf = 13;

        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

        private static readonly uint[][] Crc32Tables = InitializeCrc32Tables();
        private static readonly byte[] EccFLut = InitializeEccFLut();
        private static readonly byte[] EccBLut = InitializeEccBLut(EccFLut);

        private static ReadOnlySpan<byte> ChdMagic => "MComprHD"u8;

        private static ReadOnlySpan<byte> CdSyncBytes =>
        [
            0x00, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0x00
        ];

        public static bool HasSessionMetadata(string chdPath)
        {
            if (string.IsNullOrWhiteSpace(chdPath) || !File.Exists(chdPath))
            {
                return false;
            }

            try
            {
                using var stream = new FileStream(chdPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 4096, FileOptions.RandomAccess);
                if (!TryReadV5Header(stream, out var header))
                {
                    return false;
                }

                ReadCdTracksMetadata(stream, header.MetaOffset, out var hasSessionMetadata);
                return hasSessionMetadata;
            }
            catch (Exception ex)
            {
                Logger.Trace(ex, "Unable to read CHD session metadata for {0}", chdPath);
                return false;
            }
        }

        public static bool TryHashCdTracks(
            string chdPath,
            Func<Dictionary<string, string>, bool> isDatMatch,
            out Dictionary<string, string> matchedHashes,
            out bool allDataTracksHashed,
            Action<string> onDiagnostic = null)
        {
            matchedHashes = null;
            allDataTracksHashed = false;

            if (string.IsNullOrWhiteSpace(chdPath) || !File.Exists(chdPath))
            {
                onDiagnostic?.Invoke("file not found");
                return false;
            }

            try
            {
                using var stream = new FileStream(chdPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 65536, FileOptions.RandomAccess);
                if (!TryReadV5Header(stream, out var header))
                {
                    onDiagnostic?.Invoke("not CHD v5 CD/DVD");
                    return false;
                }

                var mapEntries = ReadV5Map(stream, header);
                if (mapEntries == null)
                {
                    onDiagnostic?.Invoke("failed to read v5 map");
                    return false;
                }

                if (header.UnitBytes == DvdUnitBytes)
                {
                    return TryHashDvdImage(
                        stream,
                        header,
                        mapEntries,
                        isDatMatch,
                        onDiagnostic,
                        out matchedHashes,
                        out allDataTracksHashed);
                }

                var tracks = ReadCdTracksMetadata(stream, header.MetaOffset, out var hasSessionMetadata);
                if (tracks.Count == 0)
                {
                    onDiagnostic?.Invoke("no CD track metadata");
                    return false;
                }

                var dataTracks = new List<CdTrackEntry>();
                foreach (var track in tracks)
                {
                    if (track.IsDataTrack)
                    {
                        dataTracks.Add(track);
                    }
                }

                var isJaguarCdAudioData = false;
                if (dataTracks.Count == 0)
                {
                    if (hasSessionMetadata)
                    {
                        foreach (var track in tracks)
                        {
                            if (track.SessionNumber > 1)
                            {
                                dataTracks.Add(track);
                            }
                        }

                        if (dataTracks.Count == 0)
                        {
                            dataTracks.AddRange(tracks);
                        }

                        isJaguarCdAudioData = dataTracks.Count > 0;
                    }

                    if (dataTracks.Count == 0)
                    {
                        onDiagnostic?.Invoke("no data tracks");
                        return false;
                    }
                }

                var framesPerHunk = (int)(header.HunkBytes / CdFrameBytes);
                if (framesPerHunk <= 0)
                {
                    onDiagnostic?.Invoke("invalid hunk frame count");
                    return false;
                }

                var hunkBuffer = ArrayPool<byte>.Shared.Rent((int)header.HunkBytes);
                try
                {
                    var cachedHunkIndex = -1;
                    var checksRemaining = Math.Min(MaxDataTracksToCheck, dataTracks.Count);
                    var decodedCount = 0;

                    for (var i = 0; i < checksRemaining; i++)
                    {
                        var track = dataTracks[i];
                        if (!TryHashTrackFrames(
                                stream,
                                header,
                                mapEntries,
                                framesPerHunk,
                                hunkBuffer,
                                ref cachedHunkIndex,
                                track.ChdStartFrame,
                                track.Frames,
                                track.SectorSize,
                                track.UserDataOffset,
                                isDatMatch,
                                onDiagnostic,
                                out var trackMatch,
                                swapAudioBytePairs: isJaguarCdAudioData))
                        {
                            if (trackMatch == null)
                            {
                                // Decoding failure (e.g., unsupported codec in this track); fall back to chdman
                                return false;
                            }

                            matchedHashes = trackMatch;
                            allDataTracksHashed = true;
                            return true;
                        }

                        if (track.Pregap > 0 &&
                            track.Pregap < track.Frames &&
                            !string.IsNullOrWhiteSpace(track.PgType) &&
                            track.PgType.StartsWith("V", StringComparison.OrdinalIgnoreCase))
                        {
                            if (!TryHashTrackFrames(
                                    stream,
                                    header,
                                    mapEntries,
                                    framesPerHunk,
                                    hunkBuffer,
                                    ref cachedHunkIndex,
                                    track.ChdStartFrame + track.Pregap,
                                    track.Frames - track.Pregap,
                                    track.SectorSize,
                                    track.UserDataOffset,
                                    isDatMatch,
                                    onDiagnostic,
                                    out var trimmedMatch,
                                    swapAudioBytePairs: isJaguarCdAudioData))
                            {
                                if (trimmedMatch == null)
                                {
                                    return false;
                                }

                                matchedHashes = trimmedMatch;
                                allDataTracksHashed = true;
                                return true;
                            }
                        }

                        decodedCount++;
                    }

                    allDataTracksHashed = decodedCount == Math.Min(MaxDataTracksToCheck, dataTracks.Count);
                    if (allDataTracksHashed &&
                        tracks.Count > 1 &&
                        isDatMatch != null &&
                        TryHashMergedDiscStream(
                            stream,
                            header,
                            mapEntries,
                            tracks,
                            framesPerHunk,
                            hunkBuffer,
                            ref cachedHunkIndex,
                            isDatMatch,
                            onDiagnostic,
                            out var mergedMatch))
                    {
                        matchedHashes = mergedMatch;
                        return true;
                    }

                    return false;
                }
                finally
                {
                    ArrayPool<byte>.Shared.Return(hunkBuffer);
                }
            }
            catch (Exception ex)
            {
                onDiagnostic?.Invoke($"exception: {ex.Message}");
                matchedHashes = null;
                allDataTracksHashed = false;
                return false;
            }
        }

        public static void ComputeMode1OrMode2UserDataHashes(
            Stream stream,
            long offset,
            long length,
            Dictionary<string, string> hashes,
            bool computeCrc32)
        {
            if (stream == null || hashes == null || length < CdSectorBytes)
            {
                return;
            }

            if (stream.CanSeek)
            {
                stream.Seek(offset, SeekOrigin.Begin);
            }

            using var sha256 = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            using var sha1 = IncrementalHash.CreateHash(HashAlgorithmName.SHA1);
            using var md5 = IncrementalHash.CreateHash(HashAlgorithmName.MD5);

            var sectorCount = length / CdSectorBytes;
            var sectorBuffer = ArrayPool<byte>.Shared.Rent(CdSectorBytes);
            try
            {
                var crc = 0xFFFFFFFFu;
                var userDataOffset = 16;
                var detectedMode = false;

                for (long s = 0; s < sectorCount; s++)
                {
                    if (!ReadExact(stream, sectorBuffer, 0, CdSectorBytes))
                    {
                        break;
                    }

                    if (!detectedMode)
                    {
                        userDataOffset = ResolveUserDataOffsetFromSector(sectorBuffer);
                        detectedMode = true;
                    }

                    sha256.AppendData(sectorBuffer, userDataOffset, 2048);
                    sha1.AppendData(sectorBuffer, userDataOffset, 2048);
                    md5.AppendData(sectorBuffer, userDataOffset, 2048);

                    if (computeCrc32)
                    {
                        crc = UpdateCrc32(crc, sectorBuffer.AsSpan(userDataOffset, 2048));
                    }
                }

                hashes["SHA-256"] = Convert.ToHexString(sha256.GetHashAndReset()).ToLowerInvariant();
                hashes["SHA-1"] = Convert.ToHexString(sha1.GetHashAndReset()).ToLowerInvariant();
                hashes["MD5"] = Convert.ToHexString(md5.GetHashAndReset()).ToLowerInvariant();
                if (computeCrc32)
                {
                    hashes["CRC32"] = (~crc).ToString("x8").ToLowerInvariant();
                }
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(sectorBuffer);
            }
        }

        private static bool TryHashDvdImage(
            Stream stream,
            ChdV5Header header,
            MapEntry[] mapEntries,
            Func<Dictionary<string, string>, bool> isDatMatch,
            Action<string> onDiagnostic,
            out Dictionary<string, string> matchedHashes,
            out bool allDataTracksHashed)
        {
            matchedHashes = null;
            allDataTracksHashed = false;

            var hunkBuffer = ArrayPool<byte>.Shared.Rent((int)header.HunkBytes);
            try
            {
                using var sha256 = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                using var sha1 = IncrementalHash.CreateHash(HashAlgorithmName.SHA1);
                using var md5 = IncrementalHash.CreateHash(HashAlgorithmName.MD5);
                var crc = 0xFFFFFFFFu;
                var remaining = header.LogicalBytes;

                for (var hunkIdx = 0; hunkIdx < mapEntries.Length && remaining > 0; hunkIdx++)
                {
                    if (!TryDecompressHunk(stream, header, mapEntries, hunkIdx, 0, hunkBuffer, 0))
                    {
                        var failedEntry = mapEntries[hunkIdx];
                        var codecLabel = failedEntry.Compression <= 3 && failedEntry.Compression < header.Compressors.Length
                            ? FormatFourCc(header.Compressors[failedEntry.Compression])
                            : $"comp#{failedEntry.Compression}";
                        onDiagnostic?.Invoke($"failed to decompress DVD hunk {hunkIdx} (comp={failedEntry.Compression}, codec={codecLabel})");
                        return false;
                    }

                    var toHash = (int)Math.Min(header.HunkBytes, remaining);
                    var slice = hunkBuffer.AsSpan(0, toHash);
                    sha256.AppendData(slice);
                    sha1.AppendData(slice);
                    md5.AppendData(slice);
                    crc = UpdateCrc32(crc, slice);
                    remaining -= (ulong)toHash;
                }

                var isoHashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["SHA-256"] = Convert.ToHexString(sha256.GetHashAndReset()).ToLowerInvariant(),
                    ["SHA-1"] = Convert.ToHexString(sha1.GetHashAndReset()).ToLowerInvariant(),
                    ["MD5"] = Convert.ToHexString(md5.GetHashAndReset()).ToLowerInvariant(),
                    ["CRC32"] = (~crc).ToString("x8").ToLowerInvariant()
                };

                allDataTracksHashed = true;
                if (isDatMatch != null && isDatMatch(isoHashes))
                {
                    matchedHashes = isoHashes;
                    return true;
                }

                return false;
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(hunkBuffer);
            }
        }

        private static bool TryHashTrackFrames(
            Stream stream,
            ChdV5Header header,
            MapEntry[] mapEntries,
            int framesPerHunk,
            byte[] hunkBuffer,
            ref int cachedHunkIndex,
            int startFrame,
            int frameCount,
            int sectorSize,
            int defaultUserDataOffset,
            Func<Dictionary<string, string>, bool> isDatMatch,
            Action<string> onDiagnostic,
            out Dictionary<string, string> matchedHashes,
            bool swapAudioBytePairs = false)
        {
            // Returns: true + matchedHashes==null -> hashed cleanly, no DAT match;
            //          false + matchedHashes!=null -> DAT match found;
            //          false + matchedHashes==null -> decode error, caller should fall back to chdman.
            matchedHashes = null;

            var hash2048UserData = !swapAudioBytePairs && sectorSize == CdSectorBytes;
            using var rawSha256 = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            using var rawSha1 = IncrementalHash.CreateHash(HashAlgorithmName.SHA1);
            using var rawMd5 = IncrementalHash.CreateHash(HashAlgorithmName.MD5);
            var rawCrc = 0xFFFFFFFFu;

            using var userSha256 = hash2048UserData ? IncrementalHash.CreateHash(HashAlgorithmName.SHA256) : null;
            using var userSha1 = hash2048UserData ? IncrementalHash.CreateHash(HashAlgorithmName.SHA1) : null;
            using var userMd5 = hash2048UserData ? IncrementalHash.CreateHash(HashAlgorithmName.MD5) : null;
            var userCrc = 0xFFFFFFFFu;

            var userDataOffset = defaultUserDataOffset;
            var detectedMode = false;
            var swappedSectorBuffer = swapAudioBytePairs ? ArrayPool<byte>.Shared.Rent(sectorSize) : null;
            try
            {
                for (var i = 0; i < frameCount; i++)
                {
                    var chdFrame = startFrame + i;
                    var hunkIdx = chdFrame / framesPerHunk;
                    var frameInHunk = chdFrame % framesPerHunk;

                    if (hunkIdx < 0 || hunkIdx >= mapEntries.Length)
                    {
                        onDiagnostic?.Invoke($"hunk {hunkIdx} out of range (count={mapEntries.Length})");
                        return false;
                    }

                    if (hunkIdx != cachedHunkIndex)
                    {
                        if (!TryDecompressHunk(stream, header, mapEntries, hunkIdx, framesPerHunk, hunkBuffer, 0))
                        {
                            var failedEntry = mapEntries[hunkIdx];
                            var codecLabel = failedEntry.Compression <= 3 && failedEntry.Compression < header.Compressors.Length
                                ? FormatFourCc(header.Compressors[failedEntry.Compression])
                                : $"comp#{failedEntry.Compression}";
                            onDiagnostic?.Invoke($"failed to decompress hunk {hunkIdx} (comp={failedEntry.Compression}, codec={codecLabel})");
                            cachedHunkIndex = -1;
                            return false;
                        }

                        cachedHunkIndex = hunkIdx;
                    }

                    var frameOffset = frameInHunk * CdFrameBytes;
                    var sectorSpan = hunkBuffer.AsSpan(frameOffset, sectorSize);

                    if (swapAudioBytePairs)
                    {
                        var dest = swappedSectorBuffer.AsSpan(0, sectorSize);
                        for (var b = 0; b + 1 < sectorSize; b += 2)
                        {
                            dest[b] = sectorSpan[b + 1];
                            dest[b + 1] = sectorSpan[b];
                        }

                        if ((sectorSize & 1) == 1)
                        {
                            dest[sectorSize - 1] = sectorSpan[sectorSize - 1];
                        }

                        rawSha256.AppendData(dest);
                        rawSha1.AppendData(dest);
                        rawMd5.AppendData(dest);
                        rawCrc = UpdateCrc32(rawCrc, dest);
                        continue;
                    }

                    if (hash2048UserData && !detectedMode)
                    {
                        userDataOffset = sectorSpan[15] == 2 ? 24 : sectorSpan[15] == 1 ? 16 : defaultUserDataOffset;
                        detectedMode = true;
                    }

                    rawSha256.AppendData(sectorSpan);
                    rawSha1.AppendData(sectorSpan);
                    rawMd5.AppendData(sectorSpan);
                    rawCrc = UpdateCrc32(rawCrc, sectorSpan);

                    if (hash2048UserData)
                    {
                        var userSpan = sectorSpan.Slice(userDataOffset, 2048);
                        userSha256.AppendData(userSpan);
                        userSha1.AppendData(userSpan);
                        userMd5.AppendData(userSpan);
                        userCrc = UpdateCrc32(userCrc, userSpan);
                    }
                }
            }
            finally
            {
                if (swappedSectorBuffer != null)
                {
                    ArrayPool<byte>.Shared.Return(swappedSectorBuffer);
                }
            }

            var rawHashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["SHA-256"] = Convert.ToHexString(rawSha256.GetHashAndReset()).ToLowerInvariant(),
                ["SHA-1"] = Convert.ToHexString(rawSha1.GetHashAndReset()).ToLowerInvariant(),
                ["MD5"] = Convert.ToHexString(rawMd5.GetHashAndReset()).ToLowerInvariant(),
                ["CRC32"] = (~rawCrc).ToString("x8").ToLowerInvariant()
            };

            if (isDatMatch != null && isDatMatch(rawHashes))
            {
                matchedHashes = rawHashes;
                return false;
            }

            if (hash2048UserData)
            {
                var userHashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["SHA-256"] = Convert.ToHexString(userSha256.GetHashAndReset()).ToLowerInvariant(),
                    ["SHA-1"] = Convert.ToHexString(userSha1.GetHashAndReset()).ToLowerInvariant(),
                    ["MD5"] = Convert.ToHexString(userMd5.GetHashAndReset()).ToLowerInvariant(),
                    ["CRC32"] = (~userCrc).ToString("x8").ToLowerInvariant()
                };

                if (isDatMatch != null && isDatMatch(userHashes))
                {
                    matchedHashes = userHashes;
                    return false;
                }
            }

            return true;
        }

        private static bool TryHashMergedDiscStream(
            Stream stream,
            ChdV5Header header,
            MapEntry[] mapEntries,
            List<CdTrackEntry> tracks,
            int framesPerHunk,
            byte[] hunkBuffer,
            ref int cachedHunkIndex,
            Func<Dictionary<string, string>, bool> isDatMatch,
            Action<string> onDiagnostic,
            out Dictionary<string, string> matchedHashes)
        {
            matchedHashes = null;

            var hasVirtualPregap = false;
            for (var tIdx = 0; tIdx < tracks.Count; tIdx++)
            {
                var tr = tracks[tIdx];
                if (tr.Pregap > 0 &&
                    tr.Pregap < tr.Frames &&
                    !string.IsNullOrWhiteSpace(tr.PgType) &&
                    tr.PgType.StartsWith("V", StringComparison.OrdinalIgnoreCase))
                {
                    hasVirtualPregap = true;
                    break;
                }
            }

            using var fullSha256 = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            using var fullSha1 = IncrementalHash.CreateHash(HashAlgorithmName.SHA1);
            using var fullMd5 = IncrementalHash.CreateHash(HashAlgorithmName.MD5);
            var fullCrc = 0xFFFFFFFFu;

            using var trimmedSha256 = hasVirtualPregap ? IncrementalHash.CreateHash(HashAlgorithmName.SHA256) : null;
            using var trimmedSha1 = hasVirtualPregap ? IncrementalHash.CreateHash(HashAlgorithmName.SHA1) : null;
            using var trimmedMd5 = hasVirtualPregap ? IncrementalHash.CreateHash(HashAlgorithmName.MD5) : null;
            var trimmedCrc = 0xFFFFFFFFu;

            var maxSectorSize = 0;
            for (var tIdx = 0; tIdx < tracks.Count; tIdx++)
            {
                if (tracks[tIdx].SectorSize > maxSectorSize)
                {
                    maxSectorSize = tracks[tIdx].SectorSize;
                }
            }

            var swappedBuffer = maxSectorSize > 0 ? ArrayPool<byte>.Shared.Rent(maxSectorSize) : null;
            try
            {
                for (var tIdx = 0; tIdx < tracks.Count; tIdx++)
                {
                    var track = tracks[tIdx];
                    var isVirtualPregapTrack = track.Pregap > 0 &&
                                               track.Pregap < track.Frames &&
                                               !string.IsNullOrWhiteSpace(track.PgType) &&
                                               track.PgType.StartsWith("V", StringComparison.OrdinalIgnoreCase);
                    var swapBytes = !track.IsDataTrack;

                    for (var i = 0; i < track.Frames; i++)
                    {
                        var chdFrame = track.ChdStartFrame + i;
                        var hunkIdx = chdFrame / framesPerHunk;
                        var frameInHunk = chdFrame % framesPerHunk;

                        if (hunkIdx < 0 || hunkIdx >= mapEntries.Length)
                        {
                            onDiagnostic?.Invoke($"merged-disc hunk {hunkIdx} out of range (count={mapEntries.Length})");
                            return false;
                        }

                        if (hunkIdx != cachedHunkIndex)
                        {
                            if (!TryDecompressHunk(stream, header, mapEntries, hunkIdx, framesPerHunk, hunkBuffer, 0))
                            {
                                onDiagnostic?.Invoke($"merged-disc failed to decompress hunk {hunkIdx} on track {track.TrackNumber}");
                                cachedHunkIndex = -1;
                                return false;
                            }

                            cachedHunkIndex = hunkIdx;
                        }

                        var frameOffset = frameInHunk * CdFrameBytes;
                        var sectorSpan = hunkBuffer.AsSpan(frameOffset, track.SectorSize);
                        ReadOnlySpan<byte> payloadSpan;

                        if (swapBytes && swappedBuffer != null)
                        {
                            var dest = swappedBuffer.AsSpan(0, track.SectorSize);
                            for (var b = 0; b + 1 < track.SectorSize; b += 2)
                            {
                                dest[b] = sectorSpan[b + 1];
                                dest[b + 1] = sectorSpan[b];
                            }

                            if ((track.SectorSize & 1) == 1)
                            {
                                dest[track.SectorSize - 1] = sectorSpan[track.SectorSize - 1];
                            }

                            payloadSpan = dest;
                        }
                        else
                        {
                            payloadSpan = sectorSpan;
                        }

                        fullSha256.AppendData(payloadSpan);
                        fullSha1.AppendData(payloadSpan);
                        fullMd5.AppendData(payloadSpan);
                        fullCrc = UpdateCrc32(fullCrc, payloadSpan);

                        if (hasVirtualPregap && (!isVirtualPregapTrack || i >= track.Pregap))
                        {
                            trimmedSha256.AppendData(payloadSpan);
                            trimmedSha1.AppendData(payloadSpan);
                            trimmedMd5.AppendData(payloadSpan);
                            trimmedCrc = UpdateCrc32(trimmedCrc, payloadSpan);
                        }
                    }
                }
            }
            finally
            {
                if (swappedBuffer != null)
                {
                    ArrayPool<byte>.Shared.Return(swappedBuffer);
                }
            }

            var fullHashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["SHA-256"] = Convert.ToHexString(fullSha256.GetHashAndReset()).ToLowerInvariant(),
                ["SHA-1"] = Convert.ToHexString(fullSha1.GetHashAndReset()).ToLowerInvariant(),
                ["MD5"] = Convert.ToHexString(fullMd5.GetHashAndReset()).ToLowerInvariant(),
                ["CRC32"] = (~fullCrc).ToString("x8").ToLowerInvariant()
            };

            if (isDatMatch(fullHashes))
            {
                matchedHashes = fullHashes;
                return true;
            }

            if (hasVirtualPregap)
            {
                var trimmedHashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["SHA-256"] = Convert.ToHexString(trimmedSha256.GetHashAndReset()).ToLowerInvariant(),
                    ["SHA-1"] = Convert.ToHexString(trimmedSha1.GetHashAndReset()).ToLowerInvariant(),
                    ["MD5"] = Convert.ToHexString(trimmedMd5.GetHashAndReset()).ToLowerInvariant(),
                    ["CRC32"] = (~trimmedCrc).ToString("x8").ToLowerInvariant()
                };

                if (isDatMatch(trimmedHashes))
                {
                    matchedHashes = trimmedHashes;
                    return true;
                }
            }

            return false;
        }

        private static bool TryReadV5Header(Stream stream, out ChdV5Header header)
        {
            header = default;
            Span<byte> buf = stackalloc byte[124];
            if (!ReadExactSpan(stream, buf))
            {
                return false;
            }

            if (!buf.Slice(0, 8).SequenceEqual(ChdMagic))
            {
                return false;
            }

            var headerLen = BinaryPrimitives.ReadUInt32BigEndian(buf.Slice(8, 4));
            var version = BinaryPrimitives.ReadUInt32BigEndian(buf.Slice(12, 4));
            if (version != 5 || headerLen < 124)
            {
                return false;
            }

            for (var i = 104; i < 124; i++)
            {
                if (buf[i] != 0)
                {
                    // Delta child CHD with parent dependency
                    return false;
                }
            }

            var compressors = new[]
            {
                BinaryPrimitives.ReadUInt32BigEndian(buf.Slice(16, 4)),
                BinaryPrimitives.ReadUInt32BigEndian(buf.Slice(20, 4)),
                BinaryPrimitives.ReadUInt32BigEndian(buf.Slice(24, 4)),
                BinaryPrimitives.ReadUInt32BigEndian(buf.Slice(28, 4))
            };

            var logicalBytes = BinaryPrimitives.ReadUInt64BigEndian(buf.Slice(32, 8));
            var mapOffset = BinaryPrimitives.ReadUInt64BigEndian(buf.Slice(40, 8));
            var metaOffset = BinaryPrimitives.ReadUInt64BigEndian(buf.Slice(48, 8));
            var hunkBytes = BinaryPrimitives.ReadUInt32BigEndian(buf.Slice(56, 4));
            var unitBytes = BinaryPrimitives.ReadUInt32BigEndian(buf.Slice(60, 4));

            var isCdUnit = unitBytes == CdFrameBytes && hunkBytes > 0 && hunkBytes % CdFrameBytes == 0 && metaOffset != 0;
            var isDvdUnit = unitBytes == DvdUnitBytes && hunkBytes > 0 && hunkBytes % DvdUnitBytes == 0;

            if ((!isCdUnit && !isDvdUnit) || logicalBytes == 0 || mapOffset == 0)
            {
                return false;
            }

            var hunkCount = (logicalBytes + hunkBytes - 1) / hunkBytes;
            if (hunkCount > int.MaxValue)
            {
                return false;
            }

            header = new ChdV5Header(compressors, logicalBytes, mapOffset, metaOffset, hunkBytes, unitBytes, (int)hunkCount);
            return true;
        }

        private static List<CdTrackEntry> ReadCdTracksMetadata(Stream stream, ulong metaOffset, out bool hasSessionMetadata)
        {
            var tracks = new List<CdTrackEntry>();
            var visited = new HashSet<ulong>();
            var currentSession = 1;
            hasSessionMetadata = false;
            Span<byte> metaHeader = stackalloc byte[16];

            var offset = metaOffset;
            while (offset != 0 && visited.Add(offset))
            {
                if ((long)offset < 0 || (long)offset + 16 > stream.Length)
                {
                    break;
                }

                stream.Seek((long)offset, SeekOrigin.Begin);
                if (!ReadExactSpan(stream, metaHeader))
                {
                    break;
                }

                var tag = BinaryPrimitives.ReadUInt32BigEndian(metaHeader.Slice(0, 4));
                var length = ((uint)metaHeader[5] << 16) | ((uint)metaHeader[6] << 8) | metaHeader[7];
                var next = BinaryPrimitives.ReadUInt64BigEndian(metaHeader.Slice(8, 8));

                if (tag == TagChse && length > 0 && length <= 4096)
                {
                    hasSessionMetadata = true;
                    var payload = new byte[length];
                    if (ReadExact(stream, payload, 0, payload.Length))
                    {
                        var text = Encoding.ASCII.GetString(payload).TrimEnd('\0', ' ', '\r', '\n');
                        foreach (var part in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                        {
                            if (part.StartsWith("SESSION:", StringComparison.OrdinalIgnoreCase) &&
                                int.TryParse(part.AsSpan(8), out var parsedSession) &&
                                parsedSession > 0)
                            {
                                currentSession = parsedSession;
                            }
                        }
                    }
                }
                else if ((tag == TagCht2 || tag == TagChtr || tag == TagChgd) && length > 0 && length <= 4096)
                {
                    var payload = new byte[length];
                    if (ReadExact(stream, payload, 0, payload.Length))
                    {
                        var text = Encoding.ASCII.GetString(payload).TrimEnd('\0', ' ', '\r', '\n');
                        if (TryParseCdMetadataLine(text, out var entry))
                        {
                            entry.SessionNumber = currentSession;
                            tracks.Add(entry);
                        }
                    }
                }

                offset = next;
            }

            tracks.Sort((a, b) => a.TrackNumber.CompareTo(b.TrackNumber));

            var chdFrame = 0;
            for (var i = 0; i < tracks.Count; i++)
            {
                var t = tracks[i];
                t.ChdStartFrame = chdFrame;
                var paddedFrames = ((t.Frames + CdTrackPadding - 1) / CdTrackPadding) * CdTrackPadding;
                chdFrame += paddedFrames;
            }

            return tracks;
        }

        private static bool TryParseCdMetadataLine(string line, out CdTrackEntry entry)
        {
            entry = null;
            if (string.IsNullOrWhiteSpace(line))
            {
                return false;
            }

            var trackNum = 0;
            var frames = 0;
            var pregap = 0;
            string type = null;
            string pgType = null;

            var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            foreach (var part in parts)
            {
                var colon = part.IndexOf(':');
                if (colon <= 0)
                {
                    continue;
                }

                var key = part.Substring(0, colon);
                var val = part.Substring(colon + 1);
                if (key == "TRACK")
                {
                    int.TryParse(val, out trackNum);
                }
                else if (key == "TYPE")
                {
                    type = val;
                }
                else if (key == "FRAMES")
                {
                    int.TryParse(val, out frames);
                }
                else if (key == "PREGAP")
                {
                    int.TryParse(val, out pregap);
                }
                else if (key == "PGTYPE")
                {
                    pgType = val;
                }
            }

            if (trackNum <= 0 || frames <= 0 || string.IsNullOrWhiteSpace(type))
            {
                return false;
            }

            ResolveTrackFormat(type, out var isData, out var sectorSize, out var userDataOffset);
            entry = new CdTrackEntry
            {
                TrackNumber = trackNum,
                Type = type,
                Frames = frames,
                Pregap = pregap,
                PgType = pgType,
                IsDataTrack = isData,
                SectorSize = sectorSize,
                UserDataOffset = userDataOffset
            };
            return true;
        }

        private static void ResolveTrackFormat(string type, out bool isDataTrack, out int sectorSize, out int userDataOffset)
        {
            switch (type.ToUpperInvariant())
            {
                case "MODE1_RAW":
                    isDataTrack = true;
                    sectorSize = 2352;
                    userDataOffset = 16;
                    break;
                case "MODE2_RAW":
                    isDataTrack = true;
                    sectorSize = 2352;
                    userDataOffset = 24;
                    break;
                case "MODE1":
                case "MODE2_FORM1":
                    isDataTrack = true;
                    sectorSize = 2048;
                    userDataOffset = 0;
                    break;
                case "MODE2_FORM2":
                    isDataTrack = true;
                    sectorSize = 2324;
                    userDataOffset = 0;
                    break;
                case "MODE2":
                case "MODE2_FORM_MIX":
                    isDataTrack = true;
                    sectorSize = 2336;
                    userDataOffset = 0;
                    break;
                default:
                    isDataTrack = false;
                    sectorSize = 2352;
                    userDataOffset = 0;
                    break;
            }
        }

        private static MapEntry[] ReadV5Map(Stream stream, ChdV5Header header)
        {
            var entries = new MapEntry[header.HunkCount];
            stream.Seek((long)header.MapOffset, SeekOrigin.Begin);

            if (header.Compressors[0] == 0)
            {
                var raw = new byte[header.HunkCount * 4];
                if (!ReadExact(stream, raw, 0, raw.Length))
                {
                    return null;
                }

                for (var i = 0; i < header.HunkCount; i++)
                {
                    var blockIndex = BinaryPrimitives.ReadUInt32BigEndian(raw.AsSpan(i * 4, 4));
                    entries[i] = new MapEntry
                    {
                        Compression = CompNone,
                        Length = header.HunkBytes,
                        Offset = (ulong)blockIndex * header.HunkBytes
                    };
                }

                return entries;
            }

            Span<byte> mapHeader = stackalloc byte[16];
            if (!ReadExactSpan(stream, mapHeader))
            {
                return null;
            }

            var mapBytes = BinaryPrimitives.ReadUInt32BigEndian(mapHeader.Slice(0, 4));
            var firstOffs = ReadUInt48BigEndian(mapHeader.Slice(4, 6));
            var lengthBits = mapHeader[12];
            var selfBits = mapHeader[13];
            var parentBits = mapHeader[14];

            if (mapBytes == 0 || mapBytes > 64 * 1024 * 1024)
            {
                return null;
            }

            var compressedMap = new byte[mapBytes];
            if (!ReadExact(stream, compressedMap, 0, compressedMap.Length))
            {
                return null;
            }

            var bits = new BitReader(compressedMap);
            var decoder = HuffmanDecoder.ImportTreeRle(16, 8, ref bits);
            if (decoder == null)
            {
                return null;
            }

            byte lastComp = 0;
            var repCount = 0;
            var types = new byte[header.HunkCount];
            for (var i = 0; i < header.HunkCount; i++)
            {
                if (repCount > 0)
                {
                    types[i] = lastComp;
                    repCount--;
                }
                else
                {
                    var val = decoder.DecodeOne(ref bits);
                    if (val < 0)
                    {
                        return null;
                    }

                    if (val == CompRleSmall)
                    {
                        var countSym = decoder.DecodeOne(ref bits);
                        if (countSym < 0)
                        {
                            return null;
                        }

                        types[i] = lastComp;
                        repCount = 2 + countSym;
                    }
                    else if (val == CompRleLarge)
                    {
                        var high = decoder.DecodeOne(ref bits);
                        var low = decoder.DecodeOne(ref bits);
                        if (high < 0 || low < 0)
                        {
                            return null;
                        }

                        types[i] = lastComp;
                        repCount = 2 + 16 + (high << 4) + low;
                    }
                    else
                    {
                        types[i] = (byte)val;
                        lastComp = (byte)val;
                    }
                }
            }

            var curOffset = firstOffs;
            ulong lastSelf = 0;
            ulong lastParent = 0;

            for (var i = 0; i < header.HunkCount; i++)
            {
                var comp = types[i];
                ulong offset = 0;
                uint compLen = 0;

                switch (comp)
                {
                    case 0:
                    case 1:
                    case 2:
                    case 3:
                        compLen = (uint)bits.Read(lengthBits);
                        bits.Read(16); // CRC-16
                        offset = curOffset;
                        curOffset += compLen;
                        break;
                    case CompNone:
                        compLen = header.HunkBytes;
                        bits.Read(16); // CRC-16
                        offset = curOffset;
                        curOffset += compLen;
                        break;
                    case CompSelf:
                        lastSelf = bits.Read64(selfBits);
                        offset = lastSelf;
                        break;
                    case CompSelf0:
                        comp = CompSelf;
                        offset = lastSelf;
                        break;
                    case CompSelf1:
                        comp = CompSelf;
                        lastSelf++;
                        offset = lastSelf;
                        break;
                    case CompParentSelf:
                        comp = CompParent;
                        offset = (ulong)i;
                        lastParent = offset;
                        break;
                    case CompParent:
                        lastParent = bits.Read64(parentBits);
                        offset = lastParent;
                        break;
                    case CompParent0:
                        comp = CompParent;
                        offset = lastParent;
                        break;
                    case CompParent1:
                        comp = CompParent;
                        lastParent++;
                        offset = lastParent;
                        break;
                    default:
                        return null;
                }

                entries[i] = new MapEntry
                {
                    Compression = comp,
                    Length = compLen,
                    Offset = offset
                };
            }

            return entries;
        }
    }
}
