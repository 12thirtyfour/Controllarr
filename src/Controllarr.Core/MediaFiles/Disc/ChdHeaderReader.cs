using System;
using System.Buffers.Binary;
using System.IO;
using NLog;

namespace Controllarr.Core.MediaFiles.Disc
{
    public static class ChdHeaderReader
    {
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

        private static ReadOnlySpan<byte> ChdMagic => "MComprHD"u8;

        public static bool TryReadUnitBytes(string chdPath, out uint unitBytes)
        {
            unitBytes = 0;

            if (string.IsNullOrWhiteSpace(chdPath) || !File.Exists(chdPath))
            {
                return false;
            }

            try
            {
                using var stream = new FileStream(chdPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 256, FileOptions.None);
                Span<byte> header = stackalloc byte[124];
                var totalRead = 0;
                while (totalRead < 16)
                {
                    var read = stream.Read(header.Slice(totalRead));
                    if (read <= 0)
                    {
                        return false;
                    }

                    totalRead += read;
                }

                if (!header.Slice(0, 8).SequenceEqual(ChdMagic))
                {
                    return false;
                }

                var headerLength = BinaryPrimitives.ReadUInt32BigEndian(header.Slice(8, 4));
                var version = BinaryPrimitives.ReadUInt32BigEndian(header.Slice(12, 4));

                if (version == 5 && headerLength >= 124)
                {
                    while (totalRead < 124)
                    {
                        var read = stream.Read(header.Slice(totalRead, 124 - totalRead));
                        if (read <= 0)
                        {
                            return false;
                        }

                        totalRead += read;
                    }

                    unitBytes = BinaryPrimitives.ReadUInt32BigEndian(header.Slice(60, 4));
                    return unitBytes > 0;
                }

                return false;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException)
            {
                Logger.Trace(ex, "Unable to read CHD unitBytes from {0}", chdPath);
                unitBytes = 0;
                return false;
            }
        }

        public static bool TryReadV5Sha1Hashes(string chdPath, out string rawSha1, out string dataSha1)
        {
            rawSha1 = null;
            dataSha1 = null;

            if (string.IsNullOrWhiteSpace(chdPath) || !File.Exists(chdPath))
            {
                return false;
            }

            try
            {
                using var stream = new FileStream(chdPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 256, FileOptions.None);
                Span<byte> header = stackalloc byte[124];
                var totalRead = 0;
                while (totalRead < 16)
                {
                    var read = stream.Read(header.Slice(totalRead));
                    if (read <= 0)
                    {
                        return false;
                    }

                    totalRead += read;
                }

                if (!header.Slice(0, 8).SequenceEqual(ChdMagic))
                {
                    return false;
                }

                var headerLength = BinaryPrimitives.ReadUInt32BigEndian(header.Slice(8, 4));
                var version = BinaryPrimitives.ReadUInt32BigEndian(header.Slice(12, 4));

                if (version == 5 && headerLength >= 124)
                {
                    while (totalRead < 124)
                    {
                        var read = stream.Read(header.Slice(totalRead, 124 - totalRead));
                        if (read <= 0)
                        {
                            return false;
                        }

                        totalRead += read;
                    }

                    rawSha1 = TryFormatNonZeroSha1(header.Slice(64, 20));
                    dataSha1 = TryFormatNonZeroSha1(header.Slice(84, 20));
                    return rawSha1 != null || dataSha1 != null;
                }

                if (version == 4 && headerLength >= 108)
                {
                    while (totalRead < 108)
                    {
                        var read = stream.Read(header.Slice(totalRead, 108 - totalRead));
                        if (read <= 0)
                        {
                            return false;
                        }

                        totalRead += read;
                    }

                    dataSha1 = TryFormatNonZeroSha1(header.Slice(48, 20));
                    rawSha1 = TryFormatNonZeroSha1(header.Slice(88, 20));
                    return rawSha1 != null || dataSha1 != null;
                }

                return false;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException)
            {
                Logger.Trace(ex, "Unable to read CHD v5 header SHA-1 hashes from {0}", chdPath);
                rawSha1 = null;
                dataSha1 = null;
                return false;
            }
        }

        private static string TryFormatNonZeroSha1(ReadOnlySpan<byte> sha1Bytes)
        {
            if (sha1Bytes.Length != 20)
            {
                return null;
            }

            var hasNonZero = false;
            for (var i = 0; i < sha1Bytes.Length; i++)
            {
                if (sha1Bytes[i] != 0)
                {
                    hasNonZero = true;
                    break;
                }
            }

            return hasNonZero ? Convert.ToHexString(sha1Bytes).ToLowerInvariant() : null;
        }
    }
}
