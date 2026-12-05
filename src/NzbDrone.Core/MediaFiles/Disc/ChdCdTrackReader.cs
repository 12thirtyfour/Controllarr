using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using SharpCompress.Compressors.ZStandard;

namespace NzbDrone.Core.MediaFiles.Disc
{
    public static class ChdCdTrackReader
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
            catch
            {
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

        private static bool TryDecompressHunk(
            Stream stream,
            ChdV5Header header,
            MapEntry[] mapEntries,
            int hunkIndex,
            int framesPerHunk,
            byte[] dest,
            int depth)
        {
            if (depth > 8 || hunkIndex < 0 || hunkIndex >= mapEntries.Length)
            {
                return false;
            }

            var entry = mapEntries[hunkIndex];
            if (entry.Compression == CompSelf)
            {
                return TryDecompressHunk(stream, header, mapEntries, (int)entry.Offset, framesPerHunk, dest, depth + 1);
            }

            if (entry.Compression == CompParent)
            {
                return false;
            }

            if (entry.Compression == CompNone)
            {
                stream.Seek((long)entry.Offset, SeekOrigin.Begin);
                return ReadExact(stream, dest, 0, (int)header.HunkBytes);
            }

            if (entry.Compression > 3 || entry.Length == 0 || entry.Length > header.HunkBytes * 2)
            {
                return false;
            }

            var codec = header.Compressors[entry.Compression];
            var compBuf = ArrayPool<byte>.Shared.Rent((int)entry.Length);
            try
            {
                stream.Seek((long)entry.Offset, SeekOrigin.Begin);
                if (!ReadExact(stream, compBuf, 0, (int)entry.Length))
                {
                    return false;
                }

                return codec switch
                {
                    CodecZlib => TryDecompressDeflateToHunk(compBuf, 0, (int)entry.Length, dest, (int)header.HunkBytes),
                    CodecLzma => TryDecompressLzma(compBuf.AsSpan(0, (int)entry.Length), dest.AsSpan(0, (int)header.HunkBytes)),
                    CodecZstd => TryDecompressZstd(compBuf, 0, (int)entry.Length, dest, (int)header.HunkBytes),
                    CodecHuff => TryDecompressHuff(compBuf.AsSpan(0, (int)entry.Length), dest.AsSpan(0, (int)header.HunkBytes)),
                    CodecFlac => TryDecompressFlacHunk(compBuf, (int)entry.Length, dest, (int)header.HunkBytes),
                    CodecCdZlib or CodecCdLzma or CodecCdZstd => TryDecompressCdHunk(
                        codec,
                        compBuf,
                        (int)entry.Length,
                        framesPerHunk,
                        header.HunkBytes,
                        dest),
                    CodecCdFlac => TryDecompressCdFlacHunk(
                        compBuf,
                        (int)entry.Length,
                        framesPerHunk,
                        dest),
                    _ => false
                };
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(compBuf);
            }
        }

        private static string FormatFourCc(uint fourCc)
        {
            Span<char> chars =
            [
                (char)((fourCc >> 24) & 0xFF),
                (char)((fourCc >> 16) & 0xFF),
                (char)((fourCc >> 8) & 0xFF),
                (char)(fourCc & 0xFF)
            ];
            return new string(chars);
        }

        private static bool TryDecompressFlacHunk(
            byte[] compBuf,
            int compLength,
            byte[] dest,
            int expectedLen)
        {
            if (compLength < 2 || expectedLen <= 0 || expectedLen % 4 != 0)
            {
                return false;
            }

            var endianTag = compBuf[0];
            if (endianTag != (byte)'L' && endianTag != (byte)'B')
            {
                return false;
            }

            var bigEndianSamples = endianTag == (byte)'B';
            var totalSamplePairsNeeded = expectedLen / 4;
            return TryDecompressFlacCore(
                compBuf.AsSpan(1, compLength - 1),
                dest.AsSpan(0, expectedLen),
                totalSamplePairsNeeded,
                isCdLayout: false,
                bigEndianSamples: bigEndianSamples);
        }

        private static bool TryDecompressCdFlacHunk(
            byte[] compBuf,
            int compLength,
            int framesPerHunk,
            byte[] dest)
        {
            const int samplesPerCdFrame = CdSectorBytes / 4; // 588 stereo 16-bit pairs
            var totalSamplePairsNeeded = framesPerHunk * samplesPerCdFrame;

            for (var f = 0; f < framesPerHunk; f++)
            {
                dest.AsSpan((f * CdFrameBytes) + CdSectorBytes, CdFrameBytes - CdSectorBytes).Clear();
            }

            return TryDecompressFlacCore(
                compBuf.AsSpan(0, compLength),
                dest.AsSpan(0, framesPerHunk * CdFrameBytes),
                totalSamplePairsNeeded,
                isCdLayout: true,
                bigEndianSamples: true);
        }

        private static bool TryDecompressFlacCore(
            ReadOnlySpan<byte> flacPayload,
            Span<byte> dest,
            int totalSamplePairsNeeded,
            bool isCdLayout,
            bool bigEndianSamples)
        {
            const int samplesPerCdFrame = CdSectorBytes / 4; // 588 stereo 16-bit pairs
            var reader = new BitReader(flacPayload);
            var decodedPairs = 0;
            var channel0 = ArrayPool<long>.Shared.Rent(65536);
            var channel1 = ArrayPool<long>.Shared.Rent(65536);
            var qlpCoefs = ArrayPool<int>.Shared.Rent(32);

            try
            {
                while (decodedPairs < totalSamplePairsNeeded)
                {
                    if (!reader.HasRemainingBits)
                    {
                        return false;
                    }

                    var syncAndStrategy = reader.Read(16);
                    if ((syncAndStrategy & 0xFFFCu) != 0xFFF8u || (syncAndStrategy & 0x0002u) != 0)
                    {
                        return false;
                    }

                    var bsCode = (int)reader.Read(4);
                    var srCode = (int)reader.Read(4);
                    var chAssign = (int)reader.Read(4);
                    var bpsCode = (int)reader.Read(3);
                    var reservedBit = reader.Read(1);
                    if (bsCode == 0 || srCode == 15 || bpsCode == 3 || reservedBit != 0)
                    {
                        return false;
                    }

                    if (chAssign != 1 && chAssign != 8 && chAssign != 9 && chAssign != 10)
                    {
                        return false;
                    }

                    var bps = bpsCode switch
                    {
                        0 => 16,
                        1 => 8,
                        2 => 12,
                        4 => 16,
                        5 => 20,
                        6 => 24,
                        7 => 32,
                        _ => 0
                    };

                    if (bps != 16)
                    {
                        return false;
                    }

                    if (!SkipFlacUtf8Number(ref reader))
                    {
                        return false;
                    }

                    var blockSize = bsCode switch
                    {
                        1 => 192,
                        >= 2 and <= 5 => 576 << (bsCode - 2),
                        6 => (int)reader.Read(8) + 1,
                        7 => (int)reader.Read(16) + 1,
                        _ => 256 << (bsCode - 8)
                    };

                    if (blockSize <= 0 || blockSize > 65535 || decodedPairs + blockSize > totalSamplePairsNeeded)
                    {
                        return false;
                    }

                    if (srCode == 12)
                    {
                        reader.Read(8);
                    }
                    else if (srCode is 13 or 14)
                    {
                        reader.Read(16);
                    }

                    // Header CRC-8
                    reader.Read(8);

                    var sub0Bps = chAssign == 9 ? bps + 1 : bps;
                    var sub1Bps = (chAssign == 8 || chAssign == 10) ? bps + 1 : bps;

                    if (!TryDecodeFlacSubframe(ref reader, blockSize, sub0Bps, channel0.AsSpan(0, blockSize), qlpCoefs) ||
                        !TryDecodeFlacSubframe(ref reader, blockSize, sub1Bps, channel1.AsSpan(0, blockSize), qlpCoefs))
                    {
                        return false;
                    }

                    reader.AlignToByte();
                    reader.Read(16); // Frame CRC-16

                    for (var i = 0; i < blockSize; i++)
                    {
                        long left;
                        long right;
                        switch (chAssign)
                        {
                            case 8:
                                left = channel0[i];
                                right = left - channel1[i];
                                break;
                            case 9:
                                right = channel1[i];
                                left = channel0[i] + right;
                                break;
                            case 10:
                            {
                                var mid = (channel0[i] << 1) | (channel1[i] & 1L);
                                var side = channel1[i];
                                left = (mid + side) >> 1;
                                right = (mid - side) >> 1;
                                break;
                            }

                            default:
                                left = channel0[i];
                                right = channel1[i];
                                break;
                        }

                        var pairIndex = decodedPairs + i;
                        int dstOffset;
                        if (isCdLayout)
                        {
                            var frameIdx = pairIndex / samplesPerCdFrame;
                            var pairInFrame = pairIndex % samplesPerCdFrame;
                            dstOffset = (frameIdx * CdFrameBytes) + (pairInFrame * 4);
                        }
                        else
                        {
                            dstOffset = pairIndex * 4;
                        }

                        if (bigEndianSamples)
                        {
                            dest[dstOffset] = (byte)(left >> 8);
                            dest[dstOffset + 1] = (byte)(left & 0xFF);
                            dest[dstOffset + 2] = (byte)(right >> 8);
                            dest[dstOffset + 3] = (byte)(right & 0xFF);
                        }
                        else
                        {
                            dest[dstOffset] = (byte)(left & 0xFF);
                            dest[dstOffset + 1] = (byte)(left >> 8);
                            dest[dstOffset + 2] = (byte)(right & 0xFF);
                            dest[dstOffset + 3] = (byte)(right >> 8);
                        }
                    }

                    decodedPairs += blockSize;
                }

                return decodedPairs == totalSamplePairsNeeded;
            }
            finally
            {
                ArrayPool<long>.Shared.Return(channel0);
                ArrayPool<long>.Shared.Return(channel1);
                ArrayPool<int>.Shared.Return(qlpCoefs);
            }
        }

        private static bool SkipFlacUtf8Number(ref BitReader reader)
        {
            var first = (int)reader.Read(8);
            if ((first & 0x80) == 0)
            {
                return true;
            }

            var extraBytes = 0;
            var mask = 0x40;
            while (extraBytes < 6 && (first & mask) != 0)
            {
                extraBytes++;
                mask >>= 1;
            }

            if (extraBytes == 0 || (first & mask) != 0)
            {
                return false;
            }

            for (var i = 0; i < extraBytes; i++)
            {
                if ((reader.Read(8) & 0xC0) != 0x80)
                {
                    return false;
                }
            }

            return true;
        }

        private static bool TryDecodeFlacSubframe(
            ref BitReader reader,
            int blockSize,
            int bps,
            Span<long> output,
            int[] qlpCoefs)
        {
            if (reader.Read(1) != 0)
            {
                return false;
            }

            var subframeType = (int)reader.Read(6);
            var wastedBits = 0;
            if (reader.Read(1) != 0)
            {
                var unaryZeros = reader.ReadUnary0();
                if (unaryZeros < 0 || unaryZeros + 1 >= bps)
                {
                    return false;
                }

                wastedBits = unaryZeros + 1;
            }

            var effectiveBps = bps - wastedBits;
            if (effectiveBps <= 0)
            {
                return false;
            }

            if (subframeType == 0)
            {
                var value = reader.ReadSigned(effectiveBps) << wastedBits;
                output.Fill(value);
                return true;
            }

            if (subframeType == 1)
            {
                for (var i = 0; i < blockSize; i++)
                {
                    output[i] = reader.ReadSigned(effectiveBps) << wastedBits;
                }

                return true;
            }

            if ((subframeType & 0x38) == 0x08 && (subframeType & 0x07) <= 4)
            {
                var order = subframeType & 0x07;
                if (order > blockSize)
                {
                    return false;
                }

                for (var i = 0; i < order; i++)
                {
                    output[i] = reader.ReadSigned(effectiveBps);
                }

                if (!TryDecodeFlacResidual(ref reader, blockSize, order, output.Slice(order)))
                {
                    return false;
                }

                for (var i = order; i < blockSize; i++)
                {
                    var residual = output[i];
                    output[i] = order switch
                    {
                        0 => residual,
                        1 => residual + output[i - 1],
                        2 => residual + (2 * output[i - 1]) - output[i - 2],
                        3 => residual + (3 * output[i - 1]) - (3 * output[i - 2]) + output[i - 3],
                        4 => residual + (4 * output[i - 1]) - (6 * output[i - 2]) + (4 * output[i - 3]) - output[i - 4],
                        _ => residual
                    };
                }

                if (wastedBits > 0)
                {
                    for (var i = 0; i < blockSize; i++)
                    {
                        output[i] <<= wastedBits;
                    }
                }

                return true;
            }

            if ((subframeType & 0x20) != 0)
            {
                var order = (subframeType & 0x1F) + 1;
                if (order > blockSize || order > 32)
                {
                    return false;
                }

                for (var i = 0; i < order; i++)
                {
                    output[i] = reader.ReadSigned(effectiveBps);
                }

                var rawPrecision = (int)reader.Read(4);
                if (rawPrecision == 15)
                {
                    return false;
                }

                var qlpPrecision = rawPrecision + 1;
                var qlpShift = (int)reader.ReadSigned(5);

                for (var i = 0; i < order; i++)
                {
                    qlpCoefs[i] = (int)reader.ReadSigned(qlpPrecision);
                }

                if (!TryDecodeFlacResidual(ref reader, blockSize, order, output.Slice(order)))
                {
                    return false;
                }

                for (var i = order; i < blockSize; i++)
                {
                    long prediction = 0;
                    for (var j = 0; j < order; j++)
                    {
                        prediction += qlpCoefs[j] * output[i - j - 1];
                    }

                    var shifted = qlpShift >= 0
                        ? (prediction >> qlpShift)
                        : (prediction << -qlpShift);
                    output[i] = shifted + output[i];
                }

                if (wastedBits > 0)
                {
                    for (var i = 0; i < blockSize; i++)
                    {
                        output[i] <<= wastedBits;
                    }
                }

                return true;
            }

            return false;
        }

        private static bool TryDecodeFlacResidual(
            ref BitReader reader,
            int blockSize,
            int predictorOrder,
            Span<long> residualDest)
        {
            var codingMethod = (int)reader.Read(2);
            if (codingMethod > 1)
            {
                return false;
            }

            var partitionOrder = (int)reader.Read(4);
            var numPartitions = 1 << partitionOrder;
            if ((blockSize & (numPartitions - 1)) != 0)
            {
                return false;
            }

            var defaultPartitionSamples = blockSize >> partitionOrder;
            if (defaultPartitionSamples < predictorOrder)
            {
                return false;
            }

            var paramBits = codingMethod == 0 ? 4 : 5;
            var escapeCode = (1 << paramBits) - 1;
            var outIdx = 0;

            for (var p = 0; p < numPartitions; p++)
            {
                var sampleCount = p == 0 ? defaultPartitionSamples - predictorOrder : defaultPartitionSamples;
                var riceParam = (int)reader.Read(paramBits);

                if (riceParam == escapeCode)
                {
                    var unencodedBits = (int)reader.Read(5);
                    if (unencodedBits == 0)
                    {
                        residualDest.Slice(outIdx, sampleCount).Clear();
                        outIdx += sampleCount;
                    }
                    else
                    {
                        for (var s = 0; s < sampleCount; s++)
                        {
                            residualDest[outIdx++] = reader.ReadSigned(unencodedBits);
                        }
                    }
                }
                else
                {
                    for (var s = 0; s < sampleCount; s++)
                    {
                        var q = reader.ReadUnary0();
                        if (q < 0)
                        {
                            return false;
                        }

                        var r = (ulong)reader.Read(riceParam);
                        var folded = ((ulong)q << riceParam) | r;
                        var val = (long)(folded >> 1) ^ -(long)(folded & 1UL);
                        residualDest[outIdx++] = val;
                    }
                }
            }

            return outIdx == residualDest.Length;
        }

        private static bool TryDecompressCdHunk(
            uint cdCodec,
            byte[] compBuf,
            int compLength,
            int framesPerHunk,
            uint hunkBytes,
            byte[] dest)
        {
            var eccBytes = (framesPerHunk + 7) / 8;
            var baseUncompressedLen = framesPerHunk * CdSectorBytes;
            var compLenBytes = hunkBytes < 65536 ? 2 : 3;

            if (compLength < eccBytes + compLenBytes)
            {
                return false;
            }

            var baseCompLen = compLenBytes == 2
                ? (compBuf[eccBytes] << 8) | compBuf[eccBytes + 1]
                : (compBuf[eccBytes] << 16) | (compBuf[eccBytes + 1] << 8) | compBuf[eccBytes + 2];

            var baseCompOffset = eccBytes + compLenBytes;
            if (baseCompLen <= 0 || baseCompOffset + baseCompLen > compLength)
            {
                return false;
            }

            var sectorRaw = ArrayPool<byte>.Shared.Rent(baseUncompressedLen);
            try
            {
                var ok = cdCodec switch
                {
                    CodecCdZlib => TryDecompressDeflateExact(compBuf, baseCompOffset, baseCompLen, sectorRaw, baseUncompressedLen),
                    CodecCdLzma => TryDecompressLzma(compBuf.AsSpan(baseCompOffset, baseCompLen), sectorRaw.AsSpan(0, baseUncompressedLen)),
                    CodecCdZstd => TryDecompressZstd(compBuf, baseCompOffset, baseCompLen, sectorRaw, baseUncompressedLen),
                    _ => false
                };

                if (!ok)
                {
                    return false;
                }

                for (var f = 0; f < framesPerHunk; f++)
                {
                    var srcSpan = sectorRaw.AsSpan(f * CdSectorBytes, CdSectorBytes);
                    var dstSpan = dest.AsSpan(f * CdFrameBytes, CdFrameBytes);
                    srcSpan.CopyTo(dstSpan.Slice(0, CdSectorBytes));
                    dstSpan.Slice(CdSectorBytes).Clear();

                    if ((compBuf[f >> 3] & (1 << (f & 7))) != 0)
                    {
                        RestoreSyncAndEcc(dstSpan.Slice(0, CdSectorBytes));
                    }
                }

                return true;
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(sectorRaw);
            }
        }

        private static void RestoreSyncAndEcc(Span<byte> sector2352)
        {
            CdSyncBytes.CopyTo(sector2352.Slice(0, 12));
            if (sector2352[15] == 2)
            {
                Span<byte> savedHeader = stackalloc byte[4];
                sector2352.Slice(12, 4).CopyTo(savedHeader);
                sector2352.Slice(12, 4).Clear();
                EccComputeBlock(sector2352.Slice(12), 86, 24, 2, 86, sector2352.Slice(0x81C));
                EccComputeBlock(sector2352.Slice(12), 52, 43, 86, 88, sector2352.Slice(0x8C8));
                savedHeader.CopyTo(sector2352.Slice(12, 4));
                return;
            }

            EccComputeBlock(sector2352.Slice(12), 86, 24, 2, 86, sector2352.Slice(0x81C));
            EccComputeBlock(sector2352.Slice(12), 52, 43, 86, 88, sector2352.Slice(0x8C8));
        }

        private static void EccComputeBlock(
            ReadOnlySpan<byte> src,
            int majorCount,
            int minorCount,
            int majorMult,
            int minorInc,
            Span<byte> dest)
        {
            var size = majorCount * minorCount;
            for (var major = 0; major < majorCount; major++)
            {
                var index = ((major >> 1) * majorMult) + (major & 1);
                byte eccA = 0;
                byte eccB = 0;

                for (var minor = 0; minor < minorCount; minor++)
                {
                    var temp = src[index];
                    index += minorInc;
                    if (index >= size)
                    {
                        index -= size;
                    }

                    eccA ^= temp;
                    eccB ^= temp;
                    eccA = EccFLut[eccA];
                }

                eccA = EccBLut[EccFLut[eccA] ^ eccB];
                dest[major] = eccA;
                dest[major + majorCount] = (byte)(eccA ^ eccB);
            }
        }

        private static bool TryDecompressDeflateToHunk(byte[] src, int offset, int length, byte[] dest, int expectedLen)
        {
            return TryDecompressDeflateExact(src, offset, length, dest, expectedLen);
        }

        private static bool TryDecompressDeflateExact(byte[] src, int offset, int length, byte[] dest, int expectedLen)
        {
            using var ms = new MemoryStream(src, offset, length, writable: false);
            using var deflate = new DeflateStream(ms, CompressionMode.Decompress, leaveOpen: true);
            var total = 0;
            while (total < expectedLen)
            {
                var read = deflate.Read(dest, total, expectedLen - total);
                if (read <= 0)
                {
                    break;
                }

                total += read;
            }

            return total == expectedLen;
        }

        private static bool TryDecompressZstd(byte[] src, int offset, int length, byte[] dest, int expectedLen)
        {
            using var decompressor = new Decompressor();
            var written = decompressor.Unwrap(src, offset, length, dest, 0, expectedLen);
            return written == expectedLen;
        }

        private static bool TryDecompressLzma(ReadOnlySpan<byte> compressed, Span<byte> output)
        {
            // MAME CHD LZMA codec encodes raw LZMA1 stream using lc=3, lp=0, pb=2 (prop = 0x5D)
            return RawLzmaDecoder.Decode(compressed, output, lc: 3, lp: 0, pb: 2);
        }

        private static bool TryDecompressHuff(ReadOnlySpan<byte> compressed, Span<byte> output)
        {
            if (compressed.IsEmpty || output.IsEmpty)
            {
                return false;
            }

            var bits = new BitReader(compressed);
            var decoder = HuffmanDecoder.ImportTreeHuffman(256, 16, ref bits);
            if (decoder == null)
            {
                return false;
            }

            for (var i = 0; i < output.Length; i++)
            {
                var sym = decoder.DecodeOne(ref bits);
                if (sym < 0)
                {
                    return false;
                }

                output[i] = (byte)sym;
            }

            return true;
        }

        private static int ResolveUserDataOffsetFromSector(byte[] sector2352)
        {
            if (sector2352 == null || sector2352.Length < 16)
            {
                return 16;
            }

            return sector2352[15] == 2 ? 24 : 16;
        }

        private static ulong ReadUInt48BigEndian(ReadOnlySpan<byte> bytes)
        {
            return ((ulong)bytes[0] << 40)
                 | ((ulong)bytes[1] << 32)
                 | ((ulong)bytes[2] << 24)
                 | ((ulong)bytes[3] << 16)
                 | ((ulong)bytes[4] << 8)
                 | bytes[5];
        }

        private static bool ReadExact(Stream stream, byte[] buffer, int offset, int count)
        {
            var total = 0;
            while (total < count)
            {
                var read = stream.Read(buffer, offset + total, count - total);
                if (read <= 0)
                {
                    return false;
                }

                total += read;
            }

            return true;
        }

        private static bool ReadExactSpan(Stream stream, Span<byte> buffer)
        {
            var total = 0;
            while (total < buffer.Length)
            {
                var read = stream.Read(buffer.Slice(total));
                if (read <= 0)
                {
                    return false;
                }

                total += read;
            }

            return true;
        }

        private static uint UpdateCrc32(uint crc, ReadOnlySpan<byte> data)
        {
            var i = 0;
            while (i + 8 <= data.Length)
            {
                var b0 = data[i++] ^ (byte)crc;
                var b1 = data[i++] ^ (byte)(crc >> 8);
                var b2 = data[i++] ^ (byte)(crc >> 16);
                var b3 = data[i++] ^ (byte)(crc >> 24);
                crc = Crc32Tables[7][b0]
                    ^ Crc32Tables[6][b1]
                    ^ Crc32Tables[5][b2]
                    ^ Crc32Tables[4][b3]
                    ^ Crc32Tables[3][data[i++]]
                    ^ Crc32Tables[2][data[i++]]
                    ^ Crc32Tables[1][data[i++]]
                    ^ Crc32Tables[0][data[i++]];
            }

            while (i < data.Length)
            {
                crc = (crc >> 8) ^ Crc32Tables[0][(crc ^ data[i++]) & 0xFF];
            }

            return crc;
        }

        private static uint[][] InitializeCrc32Tables()
        {
            const uint poly = 0xEDB88320u;
            var tables = new uint[8][];
            for (var t = 0; t < 8; t++)
            {
                tables[t] = new uint[256];
            }

            for (uint i = 0; i < 256; i++)
            {
                var c = i;
                for (var k = 0; k < 8; k++)
                {
                    c = (c & 1) != 0 ? poly ^ (c >> 1) : c >> 1;
                }

                tables[0][i] = c;
            }

            for (var t = 1; t < 8; t++)
            {
                for (var i = 0; i < 256; i++)
                {
                    tables[t][i] = (tables[t - 1][i] >> 8) ^ tables[0][tables[t - 1][i] & 0xFF];
                }
            }

            return tables;
        }

        private static byte[] InitializeEccFLut()
        {
            var lut = new byte[256];
            for (var i = 0; i < 256; i++)
            {
                var j = (i << 1) ^ ((i & 0x80) != 0 ? 0x11D : 0);
                lut[i] = (byte)j;
            }

            return lut;
        }

        private static byte[] InitializeEccBLut(byte[] fLut)
        {
            var lut = new byte[256];
            for (var i = 0; i < 256; i++)
            {
                lut[i ^ fLut[i]] = (byte)i;
            }

            return lut;
        }

        private readonly struct ChdV5Header
        {
            public ChdV5Header(uint[] compressors, ulong logicalBytes, ulong mapOffset, ulong metaOffset, uint hunkBytes, uint unitBytes, int hunkCount)
            {
                Compressors = compressors;
                LogicalBytes = logicalBytes;
                MapOffset = mapOffset;
                MetaOffset = metaOffset;
                HunkBytes = hunkBytes;
                UnitBytes = unitBytes;
                HunkCount = hunkCount;
            }

            public uint[] Compressors { get; }
            public ulong LogicalBytes { get; }
            public ulong MapOffset { get; }
            public ulong MetaOffset { get; }
            public uint HunkBytes { get; }
            public uint UnitBytes { get; }
            public int HunkCount { get; }
        }

        private sealed class CdTrackEntry
        {
            public int TrackNumber { get; set; }
            public int SessionNumber { get; set; } = 1;
            public string Type { get; set; }
            public int Frames { get; set; }
            public int Pregap { get; set; }
            public string PgType { get; set; }
            public int ChdStartFrame { get; set; }
            public bool IsDataTrack { get; set; }
            public int SectorSize { get; set; }
            public int UserDataOffset { get; set; }
        }

        private struct MapEntry
        {
            public byte Compression;
            public uint Length;
            public ulong Offset;
        }

        private ref struct BitReader
        {
            private readonly ReadOnlySpan<byte> _data;
            private int _byteOffset;
            private ulong _buffer;
            private int _bits;

            public BitReader(ReadOnlySpan<byte> data)
            {
                _data = data;
                _byteOffset = 0;
                _buffer = 0;
                _bits = 0;
            }

            public bool HasRemainingBits => _bits > 0 || _byteOffset < _data.Length;

            public uint Read(int numBits)
            {
                if (numBits == 0)
                {
                    return 0;
                }

                while (_bits < numBits)
                {
                    var nextByte = _byteOffset < _data.Length ? _data[_byteOffset++] : (byte)0;
                    _buffer = (_buffer << 8) | nextByte;
                    _bits += 8;
                }

                _bits -= numBits;
                var mask = numBits >= 32 ? 0xFFFFFFFFUL : (1UL << numBits) - 1UL;
                return (uint)((_buffer >> _bits) & mask);
            }

            public long ReadSigned(int numBits)
            {
                if (numBits <= 0)
                {
                    return 0;
                }

                var raw = (ulong)Read(numBits);
                var signBit = 1UL << (numBits - 1);
                if ((raw & signBit) != 0)
                {
                    var extendMask = numBits >= 64 ? 0UL : ~((1UL << numBits) - 1UL);
                    return (long)(raw | extendMask);
                }

                return (long)raw;
            }

            public int ReadUnary0()
            {
                var zeros = 0;
                while (true)
                {
                    if (_bits == 0)
                    {
                        if (_byteOffset >= _data.Length)
                        {
                            return -1;
                        }

                        _buffer = (_buffer << 8) | _data[_byteOffset++];
                        _bits += 8;
                    }

                    _bits--;
                    if (((_buffer >> _bits) & 1UL) != 0)
                    {
                        return zeros;
                    }

                    zeros++;
                }
            }

            public void AlignToByte()
            {
                var discard = _bits & 7;
                if (discard > 0)
                {
                    _bits -= discard;
                }
            }

            public ulong Read64(int numBits)
            {
                if (numBits <= 24)
                {
                    return Read(numBits);
                }

                var highBits = numBits - 24;
                var high = (ulong)Read(highBits);
                var low = (ulong)Read(24);
                return (high << 24) | low;
            }

            public uint Peek(int numBits)
            {
                while (_bits < numBits)
                {
                    var nextByte = _byteOffset < _data.Length ? _data[_byteOffset++] : (byte)0;
                    _buffer = (_buffer << 8) | nextByte;
                    _bits += 8;
                }

                var mask = numBits >= 32 ? 0xFFFFFFFFUL : (1UL << numBits) - 1UL;
                return (uint)((_buffer >> (_bits - numBits)) & mask);
            }

            public void Remove(int numBits)
            {
                _bits -= numBits;
            }
        }

        private sealed class HuffmanDecoder
        {
            private readonly int _maxBits;
            private readonly ushort[] _lookup;

            private HuffmanDecoder(int maxBits, ushort[] lookup)
            {
                _maxBits = maxBits;
                _lookup = lookup;
            }

            public static HuffmanDecoder ImportTreeRle(int numCodes, int maxBits, ref BitReader bits)
            {
                var rleBits = maxBits >= 16 ? 5 : maxBits >= 8 ? 4 : 3;
                var lengths = new int[numCodes];

                for (var cur = 0; cur < numCodes;)
                {
                    var nodeBits = (int)bits.Read(rleBits);
                    if (nodeBits != 1)
                    {
                        lengths[cur++] = nodeBits;
                    }
                    else
                    {
                        nodeBits = (int)bits.Read(rleBits);
                        if (nodeBits == 1)
                        {
                            lengths[cur++] = nodeBits;
                        }
                        else
                        {
                            var count = (int)bits.Read(rleBits) + 3;
                            for (var r = 0; r < count && cur < numCodes; r++)
                            {
                                lengths[cur++] = nodeBits;
                            }
                        }
                    }
                }

                return BuildFromLengths(numCodes, maxBits, lengths);
            }

            public static HuffmanDecoder ImportTreeHuffman(int numCodes, int maxBits, ref BitReader bits)
            {
                var smallLengths = new int[24];
                smallLengths[0] = (int)bits.Read(3);
                var start = (int)bits.Read(3) + 1;
                var count = 0;

                for (var index = 1; index < smallLengths.Length; index++)
                {
                    if (index < start || count == 7)
                    {
                        smallLengths[index] = 0;
                    }
                    else
                    {
                        count = (int)bits.Read(3);
                        smallLengths[index] = count == 7 ? 0 : count;
                    }
                }

                var smallHuff = BuildFromLengths(24, 6, smallLengths);
                if (smallHuff == null)
                {
                    return null;
                }

                var temp = numCodes - 9;
                var fullBits = 0;
                while (temp > 0)
                {
                    temp >>= 1;
                    fullBits++;
                }

                var lengths = new int[numCodes];
                var cur = 0;
                var last = 0;

                while (cur < numCodes)
                {
                    var v = smallHuff.DecodeOne(ref bits);
                    if (v < 0)
                    {
                        return null;
                    }

                    if (v != 0)
                    {
                        last = v - 1;
                        lengths[cur++] = last;
                    }
                    else
                    {
                        var repeat = (int)bits.Read(3) + 2;
                        if (repeat == 9)
                        {
                            repeat += (int)bits.Read(fullBits);
                        }

                        for (var r = 0; r < repeat && cur < numCodes; r++)
                        {
                            lengths[cur++] = last;
                        }
                    }
                }

                return BuildFromLengths(numCodes, maxBits, lengths);
            }

            private static HuffmanDecoder BuildFromLengths(int numCodes, int maxBits, int[] lengths)
            {
                var bitHisto = new int[33];
                for (var i = 0; i < numCodes; i++)
                {
                    var len = lengths[i];
                    if (len < 0 || len > maxBits)
                    {
                        return null;
                    }

                    bitHisto[len]++;
                }

                var codeStart = new uint[maxBits + 1];
                uint current = 0;
                for (var len = maxBits; len >= 1; len--)
                {
                    codeStart[len] = current;
                    current = (current + (uint)bitHisto[len]) >> 1;
                }

                var lookupSize = 1 << maxBits;
                var lookup = new ushort[lookupSize];
                for (var sym = 0; sym < numCodes; sym++)
                {
                    var len = lengths[sym];
                    if (len == 0)
                    {
                        continue;
                    }

                    var code = codeStart[len]++;
                    var shift = maxBits - len;
                    var baseIndex = (int)(code << shift);
                    var count = 1 << shift;
                    var packed = (ushort)((sym << 5) | len);

                    for (var j = 0; j < count; j++)
                    {
                        if (baseIndex + j < lookupSize)
                        {
                            lookup[baseIndex + j] = packed;
                        }
                    }
                }

                return new HuffmanDecoder(maxBits, lookup);
            }

            public int DecodeOne(ref BitReader bits)
            {
                var peek = (int)bits.Peek(_maxBits);
                var entry = _lookup[peek];
                var len = entry & 0x1F;
                if (len <= 0)
                {
                    return -1;
                }

                bits.Remove(len);
                return entry >> 5;
            }
        }

        private static class RawLzmaDecoder
        {
            private const int NumStates = 12;
            private const int NumLenToPosStates = 4;
            private const int NumPosSlotBits = 6;
            private const int NumAlignBits = 4;
            private const int StartPosModelIndex = 4;
            private const int EndPosModelIndex = 14;
            private const int NumFullDistances = 1 << (EndPosModelIndex / 2);
            private const int NumPosStatesBitsMax = 4;
            private const int NumPosStatesMax = 1 << NumPosStatesBitsMax;

            public static bool Decode(ReadOnlySpan<byte> src, Span<byte> dst, int lc, int lp, int pb)
            {
                if (src.Length < 5 || dst.Length == 0)
                {
                    return false;
                }

                var posMask = (1 << pb) - 1;
                var lpMask = (1 << lp) - 1;

                var rc = new RangeDecoder(src);

                var isMatch = InitProbs(NumStates << NumPosStatesBitsMax);
                var isRep = InitProbs(NumStates);
                var isRepG0 = InitProbs(NumStates);
                var isRepG1 = InitProbs(NumStates);
                var isRepG2 = InitProbs(NumStates);
                var isRep0Long = InitProbs(NumStates << NumPosStatesBitsMax);
                var posSlotDecoders = InitProbs(NumLenToPosStates * (1 << NumPosSlotBits));
                var posDecoders = InitProbs(NumFullDistances - EndPosModelIndex + 1);
                var posAlignDecoder = InitProbs(1 << NumAlignBits);

                var litProbsCount = 0x300 << (lc + lp);
                var litProbs = InitProbs(litProbsCount);

                var lenDecoder = new LenDecoder();
                var repLenDecoder = new LenDecoder();

                var state = 0;
                uint rep0 = 0;
                uint rep1 = 0;
                uint rep2 = 0;
                uint rep3 = 0;
                var pos = 0;

                while (pos < dst.Length)
                {
                    var posState = pos & posMask;
                    if (rc.DecodeBit(ref isMatch[(state << NumPosStatesBitsMax) + posState]) == 0)
                    {
                        var prevByte = pos > 0 ? dst[pos - 1] : (byte)0;
                        var litState = ((pos & lpMask) << lc) + (prevByte >> (8 - lc));
                        var probBase = litState * 0x300;
                        var symbol = 1;

                        if (state >= 7)
                        {
                            var matchByte = dst[pos - (int)rep0 - 1];
                            do
                            {
                                var matchBit = (matchByte >> 7) & 1;
                                matchByte <<= 1;
                                var bit = rc.DecodeBit(ref litProbs[probBase + ((1 + matchBit) << 8) + symbol]);
                                symbol = (symbol << 1) | bit;
                                if (matchBit != bit)
                                {
                                    break;
                                }
                            }
                            while (symbol < 0x100);
                        }

                        while (symbol < 0x100)
                        {
                            symbol = (symbol << 1) | rc.DecodeBit(ref litProbs[probBase + symbol]);
                        }

                        dst[pos++] = (byte)(symbol - 0x100);
                        state = UpdateStateLiteral(state);
                    }
                    else
                    {
                        int len;
                        if (rc.DecodeBit(ref isRep[state]) != 0)
                        {
                            len = 0;
                            if (rc.DecodeBit(ref isRepG0[state]) == 0)
                            {
                                if (rc.DecodeBit(ref isRep0Long[(state << NumPosStatesBitsMax) + posState]) == 0)
                                {
                                    state = state < 7 ? 9 : 11;
                                    len = 1;
                                }
                            }
                            else
                            {
                                uint distance;
                                if (rc.DecodeBit(ref isRepG1[state]) == 0)
                                {
                                    distance = rep1;
                                }
                                else
                                {
                                    if (rc.DecodeBit(ref isRepG2[state]) == 0)
                                    {
                                        distance = rep2;
                                    }
                                    else
                                    {
                                        distance = rep3;
                                        rep3 = rep2;
                                    }

                                    rep2 = rep1;
                                }

                                rep1 = rep0;
                                rep0 = distance;
                            }

                            if (len == 0)
                            {
                                len = repLenDecoder.Decode(ref rc, posState) + 2;
                                state = state < 7 ? 8 : 11;
                            }
                        }
                        else
                        {
                            rep3 = rep2;
                            rep2 = rep1;
                            rep1 = rep0;
                            len = 2 + lenDecoder.Decode(ref rc, posState);
                            state = state < 7 ? 7 : 10;

                            var lenToPos = len - 2;
                            if (lenToPos >= NumLenToPosStates)
                            {
                                lenToPos = NumLenToPosStates - 1;
                            }

                            var posSlot = DecodeBitTree(ref rc, posSlotDecoders, lenToPos * (1 << NumPosSlotBits), NumPosSlotBits);
                            if (posSlot >= StartPosModelIndex)
                            {
                                var numDirectBits = (posSlot >> 1) - 1;
                                rep0 = (2u | (uint)(posSlot & 1)) << numDirectBits;
                                if (posSlot < EndPosModelIndex)
                                {
                                    rep0 += DecodeReverseBitTree(ref rc, posDecoders, (int)(rep0 - (uint)posSlot - 1u), numDirectBits);
                                }
                                else
                                {
                                    rep0 += rc.DecodeDirectBits(numDirectBits - NumAlignBits) << NumAlignBits;
                                    rep0 += DecodeReverseBitTree(ref rc, posAlignDecoder, 0, NumAlignBits);
                                    if (rep0 == 0xFFFFFFFFu)
                                    {
                                        break;
                                    }
                                }
                            }
                            else
                            {
                                rep0 = (uint)posSlot;
                            }
                        }

                        var dist = (int)rep0 + 1;
                        if (dist <= 0 || dist > pos)
                        {
                            return false;
                        }

                        var copyLen = Math.Min(len, dst.Length - pos);
                        for (var c = 0; c < copyLen; c++)
                        {
                            dst[pos] = dst[pos - dist];
                            pos++;
                        }
                    }
                }

                return pos == dst.Length;
            }

            private static ushort[] InitProbs(int count)
            {
                var arr = new ushort[count];
                Array.Fill(arr, (ushort)1024);
                return arr;
            }

            private static int UpdateStateLiteral(int state)
            {
                if (state < 4)
                {
                    return 0;
                }

                if (state < 10)
                {
                    return state - 3;
                }

                return state - 6;
            }

            private static int DecodeBitTree(ref RangeDecoder rc, ushort[] probs, int offset, int numBits)
            {
                var m = 1;
                for (var i = 0; i < numBits; i++)
                {
                    m = (m << 1) + rc.DecodeBit(ref probs[offset + m]);
                }

                return m - (1 << numBits);
            }

            private static uint DecodeReverseBitTree(ref RangeDecoder rc, ushort[] probs, int offset, int numBits)
            {
                var m = 1;
                uint symbol = 0;
                for (var i = 0; i < numBits; i++)
                {
                    var bit = rc.DecodeBit(ref probs[offset + m]);
                    m = (m << 1) + bit;
                    symbol |= (uint)bit << i;
                }

                return symbol;
            }

            private ref struct RangeDecoder
            {
                private readonly ReadOnlySpan<byte> _src;
                private int _pos;
                private uint _range;
                private uint _code;

                public RangeDecoder(ReadOnlySpan<byte> src)
                {
                    _src = src;
                    _pos = 5;
                    _range = 0xFFFFFFFFu;
                    _code = ((uint)src[1] << 24)
                          | ((uint)src[2] << 16)
                          | ((uint)src[3] << 8)
                          | src[4];
                }

                public int DecodeBit(ref ushort prob)
                {
                    var bound = (_range >> 11) * prob;
                    if (_code < bound)
                    {
                        _range = bound;
                        prob = (ushort)(prob + ((2048 - prob) >> 5));
                        Normalize();
                        return 0;
                    }

                    _range -= bound;
                    _code -= bound;
                    prob = (ushort)(prob - (prob >> 5));
                    Normalize();
                    return 1;
                }

                public uint DecodeDirectBits(int numTotalBits)
                {
                    uint result = 0;
                    for (var i = numTotalBits; i != 0; i--)
                    {
                        _range >>= 1;
                        var t = (_code - _range) >> 31;
                        _code -= _range & (t - 1u);
                        result = (result << 1) | (1u - t);
                        Normalize();
                    }

                    return result;
                }

                private void Normalize()
                {
                    if (_range < 0x01000000u)
                    {
                        _range <<= 8;
                        var next = _pos < _src.Length ? _src[_pos++] : (byte)0;
                        _code = (_code << 8) | next;
                    }
                }
            }

            private sealed class LenDecoder
            {
                private readonly ushort[] _lowCoder = InitProbs(NumPosStatesMax * 8);
                private readonly ushort[] _midCoder = InitProbs(NumPosStatesMax * 8);
                private readonly ushort[] _highCoder = InitProbs(256);
                private ushort _choice = 1024;
                private ushort _choice2 = 1024;

                public int Decode(ref RangeDecoder rc, int posState)
                {
                    if (rc.DecodeBit(ref _choice) == 0)
                    {
                        return DecodeBitTree(ref rc, _lowCoder, posState * 8, 3);
                    }

                    if (rc.DecodeBit(ref _choice2) == 0)
                    {
                        return 8 + DecodeBitTree(ref rc, _midCoder, posState * 8, 3);
                    }

                    return 16 + DecodeBitTree(ref rc, _highCoder, 0, 8);
                }
            }
        }
    }
}
