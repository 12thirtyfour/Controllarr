using System;
using System.IO;
using System.Security.Cryptography;

namespace Controllarr.Core.MediaFiles.Patching
{
    public partial class RomPatchingService
    {
        private static void ExecuteVcdiffInstruction(
            VcdiffInstruction inst,
            byte[] patchBytes,
            byte[] sourceBytes,
            ReadOnlySpan<byte> currentOutputBytes,
            bool hasSourceSegment,
            bool hasTargetSegment,
            int segmentLength,
            int segmentPosition,
            byte[] targetWindow,
            ref int targetOffset,
            ref int dataPos,
            ref int instPos,
            ref int addrPos,
            VcdiffAddressCache cache)
        {
            if (inst.Type == VcdiffOpType.Noop)
            {
                return;
            }

            var size = inst.Size == 0 ? ReadVcdiffVarInt(patchBytes, ref instPos) : inst.Size;

            switch (inst.Type)
            {
                case VcdiffOpType.Add:
                    Buffer.BlockCopy(patchBytes, dataPos, targetWindow, targetOffset, size);
                    dataPos += size;
                    targetOffset += size;
                    break;

                case VcdiffOpType.Run:
                {
                    var runByte = patchBytes[dataPos++];
                    for (var i = 0; i < size; i++)
                    {
                        targetWindow[targetOffset++] = runByte;
                    }

                    break;
                }

                case VcdiffOpType.Copy:
                {
                    var here = segmentLength + targetOffset;
                    var addr = cache.DecodeAddress(here, inst.Mode, patchBytes, ref addrPos);

                    for (var i = 0; i < size; i++)
                    {
                        var copyIndex = addr + i;
                        if (copyIndex < segmentLength)
                        {
                            if (hasSourceSegment)
                            {
                                targetWindow[targetOffset++] = sourceBytes[segmentPosition + copyIndex];
                            }
                            else if (hasTargetSegment && !currentOutputBytes.IsEmpty)
                            {
                                targetWindow[targetOffset++] = currentOutputBytes[segmentPosition + copyIndex];
                            }
                        }
                        else
                        {
                            targetWindow[targetOffset++] = targetWindow[copyIndex - segmentLength];
                        }
                    }

                    break;
                }
            }
        }

        private static int ReadVcdiffVarInt(byte[] data, ref int pos)
        {
            var result = 0;
            while (true)
            {
                if (pos >= data.Length)
                {
                    throw new InvalidDataException("Unexpected end of VCDIFF stream while reading base-128 integer.");
                }

                var b = data[pos++];
                result = (result << 7) | (b & 0x7F);
                if ((b & 0x80) == 0)
                {
                    break;
                }
            }

            return result;
        }

        private static uint ComputeAdler32(byte[] data)
        {
            const uint modAdler = 65521;
            uint a = 1;
            uint b = 0;

            for (var i = 0; i < data.Length; i++)
            {
                a = (a + data[i]) % modAdler;
                b = (b + a) % modAdler;
            }

            return (b << 16) | a;
        }

        private static uint[] BuildCrc32Table()
        {
            var table = new uint[256];
            for (uint i = 0; i < 256; i++)
            {
                var c = i;
                for (var k = 0; k < 8; k++)
                {
                    c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
                }

                table[i] = c;
            }

            return table;
        }

        public static uint ComputeCrc32Uint(byte[] buffer, int offset, int count)
        {
            var crc = 0xFFFFFFFFu;
            var end = offset + count;
            for (var i = offset; i < end; i++)
            {
                crc = Crc32Table[(crc ^ buffer[i]) & 0xFF] ^ (crc >> 8);
            }

            return ~crc;
        }

        private static (string Crc32, string Md5, string Sha1, string Sha256) ComputeAllHashes(byte[] data)
        {
            var crc = ComputeCrc32Uint(data, 0, data.Length).ToString("x8");
            using var md5 = MD5.Create();
            using var sha1 = SHA1.Create();
            using var sha256 = SHA256.Create();

            var md5Hex = BitConverter.ToString(md5.ComputeHash(data)).Replace("-", string.Empty).ToLowerInvariant();
            var sha1Hex = BitConverter.ToString(sha1.ComputeHash(data)).Replace("-", string.Empty).ToLowerInvariant();
            var sha256Hex = BitConverter.ToString(sha256.ComputeHash(data)).Replace("-", string.Empty).ToLowerInvariant();

            return (crc, md5Hex, sha1Hex, sha256Hex);
        }

        private enum VcdiffOpType : byte
        {
            Noop = 0,
            Add = 1,
            Run = 2,
            Copy = 3
        }

        private readonly struct VcdiffInstruction
        {
            public VcdiffInstruction(VcdiffOpType type, byte size, byte mode)
            {
                Type = type;
                Size = size;
                Mode = mode;
            }

            public VcdiffOpType Type { get; }
            public byte Size { get; }
            public byte Mode { get; }
        }

        private readonly struct VcdiffInstructionPair
        {
            public VcdiffInstructionPair(VcdiffInstruction first, VcdiffInstruction second)
            {
                First = first;
                Second = second;
            }

            public VcdiffInstruction First { get; }
            public VcdiffInstruction Second { get; }
        }

        private sealed class VcdiffAddressCache
        {
            private const int NearSize = 4;
            private const int SameSize = 3;
            private readonly int[] _near = new int[NearSize];
            private readonly int[] _same = new int[SameSize * 256];
            private int _nextSlot;

            public int DecodeAddress(int here, byte mode, byte[] addrStream, ref int addrPos)
            {
                int addr;
                if (mode == 0)
                {
                    addr = ReadVcdiffVarInt(addrStream, ref addrPos);
                }
                else if (mode == 1)
                {
                    addr = here - ReadVcdiffVarInt(addrStream, ref addrPos);
                }
                else if (mode - 2 < NearSize)
                {
                    addr = _near[mode - 2] + ReadVcdiffVarInt(addrStream, ref addrPos);
                }
                else
                {
                    var m = mode - (2 + NearSize);
                    addr = _same[(m * 256) + addrStream[addrPos++]];
                }

                Update(addr);
                return addr;
            }

            private void Update(int addr)
            {
                _near[_nextSlot] = addr;
                _nextSlot = (_nextSlot + 1) % NearSize;
                _same[addr % (SameSize * 256)] = addr;
            }
        }

        private static VcdiffInstructionPair[] BuildDefaultVcdiffCodeTable()
        {
            var table = new VcdiffInstructionPair[256];
            var idx = 0;
            var noop = new VcdiffInstruction(VcdiffOpType.Noop, 0, 0);

            // Entry 0: RUN 0
            table[idx++] = new VcdiffInstructionPair(new VcdiffInstruction(VcdiffOpType.Run, 0, 0), noop);

            // Entries 1..18: ADD [0, 1..17]
            for (byte s = 0; s <= 17; s++)
            {
                table[idx++] = new VcdiffInstructionPair(new VcdiffInstruction(VcdiffOpType.Add, s, 0), noop);
            }

            // Entries 19..162: COPY mode 0..8, size [0, 4..18]
            for (byte m = 0; m <= 8; m++)
            {
                table[idx++] = new VcdiffInstructionPair(new VcdiffInstruction(VcdiffOpType.Copy, 0, m), noop);
                for (byte s = 4; s <= 18; s++)
                {
                    table[idx++] = new VcdiffInstructionPair(new VcdiffInstruction(VcdiffOpType.Copy, s, m), noop);
                }
            }

            // Entries 163..234: ADD size 1..4 + COPY mode 0..5 size 4..6
            for (byte m = 0; m <= 5; m++)
            {
                for (byte addSize = 1; addSize <= 4; addSize++)
                {
                    for (byte copySize = 4; copySize <= 6; copySize++)
                    {
                        table[idx++] = new VcdiffInstructionPair(
                            new VcdiffInstruction(VcdiffOpType.Add, addSize, 0),
                            new VcdiffInstruction(VcdiffOpType.Copy, copySize, m));
                    }
                }
            }

            // Entries 235..246: ADD size 1..4 + COPY mode 6..8 size 4
            for (byte m = 6; m <= 8; m++)
            {
                for (byte addSize = 1; addSize <= 4; addSize++)
                {
                    table[idx++] = new VcdiffInstructionPair(
                        new VcdiffInstruction(VcdiffOpType.Add, addSize, 0),
                        new VcdiffInstruction(VcdiffOpType.Copy, 4, m));
                }
            }

            // Entries 247..255: COPY mode 0..8 size 4 + ADD size 1
            for (byte m = 0; m <= 8; m++)
            {
                table[idx++] = new VcdiffInstructionPair(
                    new VcdiffInstruction(VcdiffOpType.Copy, 4, m),
                    new VcdiffInstruction(VcdiffOpType.Add, 1, 0));
            }

            return table;
        }
    }
}
