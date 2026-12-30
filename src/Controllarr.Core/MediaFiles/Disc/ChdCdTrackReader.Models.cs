using System;

namespace Controllarr.Core.MediaFiles.Disc
{
    public static partial class ChdCdTrackReader
    {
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
    }
}
