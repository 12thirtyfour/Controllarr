using System;
using System.Buffers;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace Controllarr.Core.MediaFiles.LibraryImport
{
    internal static class RomStreamHasher
    {
        private static readonly uint[][] Crc32Tables = InitializeCrc32SlicingBy8Tables();

        internal static void ComputeStreamHashes(
            Stream stream,
            Dictionary<string, string> hashes,
            bool computeCrc32 = true,
            bool computeSha256 = true)
        {
            ComputeStreamSliceHashes(stream, 0, -1, hashes, computeCrc32, computeSha256);
        }

        internal static void ComputeStreamSliceHashes(
            Stream stream,
            long offset,
            long length,
            Dictionary<string, string> hashes,
            bool computeCrc32 = true,
            bool computeSha256 = true)
        {
            CopyAndComputeStreamSliceHashes(stream, null, offset, length, hashes, computeCrc32, computeSha256, CancellationToken.None);
        }

        internal static long CopyAndComputeStreamHashes(
            Stream source,
            Stream destination,
            Dictionary<string, string> hashes,
            bool computeCrc32 = true,
            bool computeSha256 = true,
            CancellationToken cancellationToken = default)
        {
            return CopyAndComputeStreamSliceHashes(source, destination, 0, -1, hashes, computeCrc32, computeSha256, cancellationToken);
        }

        internal static long CopyAndComputeStreamSliceHashes(
            Stream stream,
            Stream destination,
            long offset,
            long length,
            Dictionary<string, string> hashes,
            bool computeCrc32 = true,
            bool computeSha256 = true,
            CancellationToken cancellationToken = default)
        {
            if (offset > 0 && stream.CanSeek)
            {
                stream.Seek(offset, SeekOrigin.Begin);
            }
            else if (offset == 0 && stream.CanSeek && stream.Position != 0)
            {
                stream.Seek(0, SeekOrigin.Begin);
            }

            using var sha256 = computeSha256 ? SHA256.Create() : null;
            using var sha1 = SHA1.Create();
            using var md5 = MD5.Create();

            var buffer = ArrayPool<byte>.Shared.Rent(2 * 1024 * 1024);
            long totalBytes = 0;
            try
            {
                var crc = 0xFFFFFFFFu;
                var remaining = length;

                while (remaining != 0)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    var toRead = remaining > 0
                        ? (int)Math.Min(buffer.Length, remaining)
                        : buffer.Length;
                    var bytesRead = stream.Read(buffer, 0, toRead);
                    if (bytesRead <= 0)
                    {
                        break;
                    }

                    totalBytes += bytesRead;
                    if (remaining > 0)
                    {
                        remaining -= bytesRead;
                    }

                    destination?.Write(buffer, 0, bytesRead);

                    sha256?.TransformBlock(buffer, 0, bytesRead, buffer, 0);
                    sha1.TransformBlock(buffer, 0, bytesRead, buffer, 0);
                    md5.TransformBlock(buffer, 0, bytesRead, buffer, 0);

                    if (computeCrc32)
                    {
                        var i = 0;
                        while (i + 8 <= bytesRead)
                        {
                            var b0 = buffer[i++] ^ (byte)crc;
                            var b1 = buffer[i++] ^ (byte)(crc >> 8);
                            var b2 = buffer[i++] ^ (byte)(crc >> 16);
                            var b3 = buffer[i++] ^ (byte)(crc >> 24);
                            crc = Crc32Tables[7][b0]
                                ^ Crc32Tables[6][b1]
                                ^ Crc32Tables[5][b2]
                                ^ Crc32Tables[4][b3]
                                ^ Crc32Tables[3][buffer[i++]]
                                ^ Crc32Tables[2][buffer[i++]]
                                ^ Crc32Tables[1][buffer[i++]]
                                ^ Crc32Tables[0][buffer[i++]];
                        }

                        while (i < bytesRead)
                        {
                            crc = (crc >> 8) ^ Crc32Tables[0][(crc ^ buffer[i++]) & 0xFF];
                        }
                    }
                }

                sha256?.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
                sha1.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
                md5.TransformFinalBlock(Array.Empty<byte>(), 0, 0);

                if (sha256 != null)
                {
                    hashes["SHA-256"] = Convert.ToHexString(sha256.Hash).ToLowerInvariant();
                }

                hashes["SHA-1"] = Convert.ToHexString(sha1.Hash).ToLowerInvariant();
                hashes["MD5"] = Convert.ToHexString(md5.Hash).ToLowerInvariant();

                if (computeCrc32)
                {
                    hashes["CRC32"] = (~crc).ToString("x8").ToLowerInvariant();
                }

                return totalBytes;
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(buffer);
            }
        }

        internal static int ComputeStablePositiveInt32(string input)
        {
            var bytes = Encoding.UTF8.GetBytes(input ?? string.Empty);
            Span<byte> hash = stackalloc byte[32];
            SHA256.HashData(bytes, hash);

            var value = ((hash[0] & 0x7F) << 24) |
                        (hash[1] << 16) |
                        (hash[2] << 8) |
                        hash[3];

            return value == 0 ? 1 : value;
        }

        private static uint[][] InitializeCrc32SlicingBy8Tables()
        {
            var tables = new uint[8][];
            for (var i = 0; i < 8; i++)
            {
                tables[i] = new uint[256];
            }

            for (var i = 0u; i < 256; i++)
            {
                var entry = i;
                for (var j = 0; j < 8; j++)
                {
                    entry = (entry & 1) == 1 ? (entry >> 1) ^ 0xEDB88320u : entry >> 1;
                }

                tables[0][i] = entry;
            }

            for (var i = 0; i < 256; i++)
            {
                for (var j = 1; j < 8; j++)
                {
                    tables[j][i] = (tables[j - 1][i] >> 8) ^ tables[0][tables[j - 1][i] & 0xFF];
                }
            }

            return tables;
        }
    }
}
