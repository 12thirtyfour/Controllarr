using System;

namespace Controllarr.Core.MediaFiles.Disc
{
    public static partial class ChdCdTrackReader
    {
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
