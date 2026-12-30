using System;
using System.Buffers;
using System.IO;
using System.IO.Compression;
using SharpCompress.Compressors.ZStandard;

namespace Controllarr.Core.MediaFiles.Disc
{
    public static partial class ChdCdTrackReader
    {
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
    }
}
