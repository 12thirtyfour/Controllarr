using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Controllarr.Core.MediaFiles.Export;

namespace Controllarr.Core.MediaFiles.Saves
{
    public class SaveConversionResult
    {
        public byte[] Data { get; set; }
        public string TargetExtension { get; set; }
        public bool WasConverted { get; set; }
        public string ConversionSummary { get; set; }
    }

    public interface ISaveFileConverterService
    {
        SaveConversionResult ConvertForDevice(
            byte[] sourceData,
            string sourceFileName,
            string platformSlug,
            SdCardDeviceProfile targetProfile);

        string GetTargetSaveExtension(
            string platformSlug,
            SdCardDeviceProfile targetProfile,
            string sourceExtension);

        bool IsSupportedSaveExtension(string extension);
    }

    /// <summary>
    /// Native C# save-file format converter modeled on euan-forrester/save-file-converter (GPL-3.0).
    /// Handles NDS DeSmuME .dsv footers, N64 RetroArch combined .srm &lt;-&gt; raw .eep/.sra/.fla/.mpk/.sav
    /// with 32-bit word byte-swapping, Genesis 16-bit byte expansion/collapse, GB/GBC/GBA RTC footer
    /// stripping, PS1 DexDrive .gme header stripping, and device extension mapping.
    /// </summary>
    public class SaveFileConverterService : ISaveFileConverterService
    {
        private const int N64CombinedSrmSize = 296960;
        private const int N64EepromOffset = 0x00000;
        private const int N64EepromMaxSize = 2048;
        private const int N64EepromSmallSize = 512;
        private const int N64MempakOffset = 0x00800;
        private const int N64MempakSize = 32768;
        private const int N64SramOffset = 0x20800;
        private const int N64SramSize = 32768;
        private const int N64FlashOffset = 0x28800;
        private const int N64FlashSize = 131072;

        private const int Ps1MemoryCardSize = 131072;
        private const int Ps1DexDriveHeaderSize = 3904;
        private const int NdsDesmumeFooterSize = 122;

        private static readonly byte[] DesmumeFooterMagic = Encoding.ASCII.GetBytes("|-DESMUME SAVE-|");
        private static readonly byte[] DexDriveHeaderMagic = Encoding.ASCII.GetBytes("123-456-STD");

        private static readonly HashSet<string> SupportedExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".srm",
            ".sav",
            ".dsv",
            ".mcr",
            ".mcd",
            ".gme",
            ".eep",
            ".sra",
            ".fla",
            ".mpk",
            ".ps2",
            ".gci",
            ".brm",
            ".nv"
        };

        private static readonly int[] PowerOfTwoSramSizes =
        {
            8192,
            32768,
            65536,
            131072
        };

        public bool IsSupportedSaveExtension(string extension)
        {
            return !string.IsNullOrWhiteSpace(extension) && SupportedExtensions.Contains(extension);
        }

        public string GetTargetSaveExtension(
            string platformSlug,
            SdCardDeviceProfile targetProfile,
            string sourceExtension)
        {
            var slug = NormalizeSlug(platformSlug);
            var ext = NormalizeExtension(sourceExtension);

            if (slug == "nds")
            {
                return targetProfile switch
                {
                    SdCardDeviceProfile.R4 or
                    SdCardDeviceProfile.TwilightMenu or
                    SdCardDeviceProfile.AnaloguePocket or
                    SdCardDeviceProfile.MiSTer or
                    SdCardDeviceProfile.EverDrive or
                    SdCardDeviceProfile.RetroArch or
                    SdCardDeviceProfile.Batocera or
                    SdCardDeviceProfile.EmulationStation or
                    SdCardDeviceProfile.OnionOS or
                    SdCardDeviceProfile.GarlicOS or
                    SdCardDeviceProfile.ArkOS => ".sav",
                    _ => string.IsNullOrWhiteSpace(ext) ? ".sav" : ext
                };
            }

            if (slug == "n64")
            {
                if (IsRetroArchBasedProfile(targetProfile))
                {
                    return ".srm";
                }

                if (targetProfile == SdCardDeviceProfile.MiSTer)
                {
                    return ".sav";
                }

                if (targetProfile == SdCardDeviceProfile.EverDrive)
                {
                    return ext is ".eep" or ".sra" or ".fla" or ".mpk" ? ext : ".sra";
                }

                return string.IsNullOrWhiteSpace(ext) ? ".sav" : ext;
            }

            if (slug is "ps1" or "psx")
            {
                return targetProfile switch
                {
                    SdCardDeviceProfile.MiSTer => ".sav",
                    SdCardDeviceProfile.XStation => ".mcd",
                    _ when IsRetroArchBasedProfile(targetProfile) => ".srm",
                    _ => string.IsNullOrWhiteSpace(ext) ? ".mcd" : ext
                };
            }

            if (slug is "gb" or "gbc" or "gba")
            {
                if (IsRetroArchBasedProfile(targetProfile))
                {
                    return ".srm";
                }

                return targetProfile switch
                {
                    SdCardDeviceProfile.AnaloguePocket or
                    SdCardDeviceProfile.EverDrive or
                    SdCardDeviceProfile.EZFlash or
                    SdCardDeviceProfile.MiSTer => ".sav",
                    _ => string.IsNullOrWhiteSpace(ext) ? ".sav" : ext
                };
            }

            if (IsRetroArchBasedProfile(targetProfile))
            {
                return ".srm";
            }

            return targetProfile switch
            {
                SdCardDeviceProfile.FXPakPro => ".srm",
                SdCardDeviceProfile.EverDrive => slug is "nes" or "snes" or "genesis" or "sms" or "tg16" ? ".srm" : ".sav",
                SdCardDeviceProfile.MiSTer or
                SdCardDeviceProfile.AnaloguePocket or
                SdCardDeviceProfile.EZFlash or
                SdCardDeviceProfile.R4 or
                SdCardDeviceProfile.TwilightMenu => ".sav",
                _ => string.IsNullOrWhiteSpace(ext) ? ".sav" : ext
            };
        }

        public SaveConversionResult ConvertForDevice(
            byte[] sourceData,
            string sourceFileName,
            string platformSlug,
            SdCardDeviceProfile targetProfile)
        {
            if (sourceData == null)
            {
                throw new ArgumentNullException(nameof(sourceData));
            }

            var slug = NormalizeSlug(platformSlug);
            var sourceExt = NormalizeExtension(Path.GetExtension(sourceFileName ?? string.Empty));
            var targetExt = GetTargetSaveExtension(slug, targetProfile, sourceExt);

            if (slug == "nds")
            {
                return ConvertNds(sourceData, sourceExt, targetExt);
            }

            if (slug == "n64")
            {
                return ConvertN64(sourceData, sourceExt, targetProfile, targetExt);
            }

            if (slug == "genesis")
            {
                return ConvertGenesis(sourceData, sourceExt, targetProfile, targetExt);
            }

            if (slug is "gb" or "gbc" or "gba")
            {
                return ConvertGameBoy(sourceData, sourceExt, targetProfile, targetExt);
            }

            if (slug is "ps1" or "psx")
            {
                return ConvertPs1(sourceData, sourceExt, targetExt);
            }

            var extChanged = !string.Equals(sourceExt, targetExt, StringComparison.OrdinalIgnoreCase);
            return new SaveConversionResult
            {
                Data = sourceData,
                TargetExtension = targetExt,
                WasConverted = extChanged,
                ConversionSummary = extChanged
                    ? $"Mapped {sourceExt} -> {targetExt}"
                    : "Copied as-is"
            };
        }

        private static SaveConversionResult ConvertNds(byte[] sourceData, string sourceExt, string targetExt)
        {
            if (HasDesmumeFooter(sourceData))
            {
                var strippedLength = sourceData.Length - NdsDesmumeFooterSize;
                var stripped = new byte[strippedLength];
                Buffer.BlockCopy(sourceData, 0, stripped, 0, strippedLength);

                return new SaveConversionResult
                {
                    Data = stripped,
                    TargetExtension = targetExt,
                    WasConverted = true,
                    ConversionSummary = $"Stripped 122-byte DeSmuME .dsv footer ({sourceExt} -> {targetExt})"
                };
            }

            var extChanged = !string.Equals(sourceExt, targetExt, StringComparison.OrdinalIgnoreCase);
            return new SaveConversionResult
            {
                Data = sourceData,
                TargetExtension = targetExt,
                WasConverted = extChanged,
                ConversionSummary = extChanged ? $"Mapped {sourceExt} -> {targetExt}" : "Copied as-is"
            };
        }

        private static SaveConversionResult ConvertN64(
            byte[] sourceData,
            string sourceExt,
            SdCardDeviceProfile targetProfile,
            string fallbackTargetExt)
        {
            // RetroArch combined 296,960-byte .srm -> hardware/MiSTer/EverDrive raw save
            if (sourceData.Length == N64CombinedSrmSize && !IsRetroArchBasedProfile(targetProfile))
            {
                var extracted = ExtractActiveN64Region(sourceData, targetProfile, fallbackTargetExt);
                return extracted;
            }

            // Raw N64 save (.eep, .sra, .fla, .mpk, .sav) -> RetroArch combined 296,960-byte .srm
            if (sourceData.Length != N64CombinedSrmSize && IsRetroArchBasedProfile(targetProfile))
            {
                var combined = PackIntoN64CombinedSrm(sourceData, sourceExt);
                if (combined != null)
                {
                    return new SaveConversionResult
                    {
                        Data = combined,
                        TargetExtension = ".srm",
                        WasConverted = true,
                        ConversionSummary = $"Packed N64 {sourceExt} ({sourceData.Length} B) into RetroArch combined .srm"
                    };
                }
            }

            var extChanged = !string.Equals(sourceExt, fallbackTargetExt, StringComparison.OrdinalIgnoreCase);
            return new SaveConversionResult
            {
                Data = sourceData,
                TargetExtension = fallbackTargetExt,
                WasConverted = extChanged,
                ConversionSummary = extChanged ? $"Mapped {sourceExt} -> {fallbackTargetExt}" : "Copied as-is"
            };
        }

        private static SaveConversionResult ExtractActiveN64Region(
            byte[] combinedSrm,
            SdCardDeviceProfile targetProfile,
            string fallbackTargetExt)
        {
            if (HasNonEmptyBytes(combinedSrm, N64FlashOffset, N64FlashSize, 0xFF))
            {
                var raw = SliceAndSwap32(combinedSrm, N64FlashOffset, N64FlashSize);
                var ext = targetProfile == SdCardDeviceProfile.EverDrive ? ".fla" : fallbackTargetExt;
                return new SaveConversionResult
                {
                    Data = raw,
                    TargetExtension = ext,
                    WasConverted = true,
                    ConversionSummary = $"Extracted N64 FlashRAM (128 KiB, byte-swapped) -> {ext}"
                };
            }

            if (HasNonEmptyBytes(combinedSrm, N64SramOffset, N64SramSize, 0xFF))
            {
                var raw = SliceAndSwap32(combinedSrm, N64SramOffset, N64SramSize);
                var ext = targetProfile == SdCardDeviceProfile.EverDrive ? ".sra" : fallbackTargetExt;
                return new SaveConversionResult
                {
                    Data = raw,
                    TargetExtension = ext,
                    WasConverted = true,
                    ConversionSummary = $"Extracted N64 SRAM (32 KiB, byte-swapped) -> {ext}"
                };
            }

            if (HasNonEmptyBytes(combinedSrm, N64EepromOffset, N64EepromMaxSize, 0xFF))
            {
                var eepSize = HasNonEmptyBytes(combinedSrm, N64EepromOffset + N64EepromSmallSize, N64EepromMaxSize - N64EepromSmallSize, 0xFF)
                    ? N64EepromMaxSize
                    : N64EepromSmallSize;
                var raw = new byte[eepSize];
                Buffer.BlockCopy(combinedSrm, N64EepromOffset, raw, 0, eepSize);
                var ext = targetProfile == SdCardDeviceProfile.EverDrive ? ".eep" : fallbackTargetExt;
                return new SaveConversionResult
                {
                    Data = raw,
                    TargetExtension = ext,
                    WasConverted = true,
                    ConversionSummary = $"Extracted N64 EEPROM ({eepSize} B) -> {ext}"
                };
            }

            if (HasNonEmptyBytes(combinedSrm, N64MempakOffset, N64MempakSize, 0x00, 0xFF))
            {
                var raw = new byte[N64MempakSize];
                Buffer.BlockCopy(combinedSrm, N64MempakOffset, raw, 0, N64MempakSize);
                var ext = targetProfile == SdCardDeviceProfile.EverDrive ? ".mpk" : fallbackTargetExt;
                return new SaveConversionResult
                {
                    Data = raw,
                    TargetExtension = ext,
                    WasConverted = true,
                    ConversionSummary = $"Extracted N64 Controller Pak (32 KiB) -> {ext}"
                };
            }

            // Empty combined save; emit default 32 KiB SRAM slice
            var defaultSlice = SliceAndSwap32(combinedSrm, N64SramOffset, N64SramSize);
            return new SaveConversionResult
            {
                Data = defaultSlice,
                TargetExtension = fallbackTargetExt,
                WasConverted = true,
                ConversionSummary = $"Extracted N64 SRAM -> {fallbackTargetExt}"
            };
        }

        private static byte[] PackIntoN64CombinedSrm(byte[] rawData, string sourceExt)
        {
            var combined = new byte[N64CombinedSrmSize];
            Array.Fill(combined, (byte)0xFF);

            // Mempak region defaults to 0x00 in RetroArch combined .srm
            Array.Clear(combined, N64MempakOffset, N64MempakSize * 4);

            if (sourceExt == ".eep" || rawData.Length == N64EepromSmallSize || rawData.Length == N64EepromMaxSize)
            {
                var len = Math.Min(rawData.Length, N64EepromMaxSize);
                Buffer.BlockCopy(rawData, 0, combined, N64EepromOffset, len);
                return combined;
            }

            if (sourceExt == ".mpk")
            {
                var len = Math.Min(rawData.Length, N64MempakSize);
                Buffer.BlockCopy(rawData, 0, combined, N64MempakOffset, len);
                return combined;
            }

            if (sourceExt == ".sra" || rawData.Length == N64SramSize)
            {
                var swapped = Swap32Copy(rawData, N64SramSize);
                Buffer.BlockCopy(swapped, 0, combined, N64SramOffset, N64SramSize);
                return combined;
            }

            if (sourceExt == ".fla" || rawData.Length == N64FlashSize)
            {
                var swapped = Swap32Copy(rawData, N64FlashSize);
                Buffer.BlockCopy(swapped, 0, combined, N64FlashOffset, N64FlashSize);
                return combined;
            }

            return null;
        }

        private static SaveConversionResult ConvertGenesis(
            byte[] sourceData,
            string sourceExt,
            SdCardDeviceProfile targetProfile,
            string targetExt)
        {
            var isHardwareTarget = targetProfile is SdCardDeviceProfile.MiSTer or SdCardDeviceProfile.AnaloguePocket;

            if (isHardwareTarget && IsGenesisByteExpanded(sourceData))
            {
                var collapsed = CollapseGenesisByteExpanded(sourceData);
                return new SaveConversionResult
                {
                    Data = collapsed,
                    TargetExtension = targetExt,
                    WasConverted = true,
                    ConversionSummary = $"Collapsed 16-bit Genesis byte-expanded save -> raw 8-bit ({targetExt})"
                };
            }

            if (IsRetroArchBasedProfile(targetProfile) && !IsGenesisByteExpanded(sourceData) && sourceData.Length > 0 && sourceData.Length <= 32768)
            {
                var expanded = ExpandGenesisTo16Bit(sourceData, 0xFF);
                return new SaveConversionResult
                {
                    Data = expanded,
                    TargetExtension = targetExt,
                    WasConverted = true,
                    ConversionSummary = $"Expanded 8-bit Genesis save -> 16-bit RetroArch ({targetExt})"
                };
            }

            var extChanged = !string.Equals(sourceExt, targetExt, StringComparison.OrdinalIgnoreCase);
            return new SaveConversionResult
            {
                Data = sourceData,
                TargetExtension = targetExt,
                WasConverted = extChanged,
                ConversionSummary = extChanged ? $"Mapped {sourceExt} -> {targetExt}" : "Copied as-is"
            };
        }

        private static SaveConversionResult ConvertGameBoy(
            byte[] sourceData,
            string sourceExt,
            SdCardDeviceProfile targetProfile,
            string targetExt)
        {
            var isHardwareTarget = targetProfile is SdCardDeviceProfile.AnaloguePocket or
                                   SdCardDeviceProfile.EverDrive or
                                   SdCardDeviceProfile.EZFlash or
                                   SdCardDeviceProfile.MiSTer;

            if (isHardwareTarget)
            {
                foreach (var powerOfTwo in PowerOfTwoSramSizes)
                {
                    var trailing = sourceData.Length - powerOfTwo;
                    if (trailing is 16 or 44 or 48)
                    {
                        var stripped = new byte[powerOfTwo];
                        Buffer.BlockCopy(sourceData, 0, stripped, 0, powerOfTwo);
                        return new SaveConversionResult
                        {
                            Data = stripped,
                            TargetExtension = targetExt,
                            WasConverted = true,
                            ConversionSummary = $"Stripped {trailing}-byte RTC footer ({sourceExt} -> {targetExt})"
                        };
                    }
                }
            }

            var extChanged = !string.Equals(sourceExt, targetExt, StringComparison.OrdinalIgnoreCase);
            return new SaveConversionResult
            {
                Data = sourceData,
                TargetExtension = targetExt,
                WasConverted = extChanged,
                ConversionSummary = extChanged ? $"Mapped {sourceExt} -> {targetExt}" : "Copied as-is"
            };
        }

        private static SaveConversionResult ConvertPs1(byte[] sourceData, string sourceExt, string targetExt)
        {
            if (HasDexDriveHeader(sourceData))
            {
                var stripped = new byte[Ps1MemoryCardSize];
                Buffer.BlockCopy(sourceData, Ps1DexDriveHeaderSize, stripped, 0, Ps1MemoryCardSize);
                return new SaveConversionResult
                {
                    Data = stripped,
                    TargetExtension = targetExt,
                    WasConverted = true,
                    ConversionSummary = $"Stripped 3,904-byte DexDrive .gme header -> {targetExt}"
                };
            }

            var extChanged = !string.Equals(sourceExt, targetExt, StringComparison.OrdinalIgnoreCase);
            return new SaveConversionResult
            {
                Data = sourceData,
                TargetExtension = targetExt,
                WasConverted = extChanged,
                ConversionSummary = extChanged ? $"Mapped {sourceExt} -> {targetExt}" : "Copied as-is"
            };
        }

        private static bool HasDesmumeFooter(byte[] data)
        {
            if (data.Length <= NdsDesmumeFooterSize)
            {
                return false;
            }

            var start = data.Length - DesmumeFooterMagic.Length;
            for (var i = 0; i < DesmumeFooterMagic.Length; i++)
            {
                if (data[start + i] != DesmumeFooterMagic[i])
                {
                    return false;
                }
            }

            return true;
        }

        private static bool HasDexDriveHeader(byte[] data)
        {
            if (data.Length < Ps1DexDriveHeaderSize + Ps1MemoryCardSize)
            {
                return false;
            }

            for (var i = 0; i < DexDriveHeaderMagic.Length; i++)
            {
                if (data[i] != DexDriveHeaderMagic[i])
                {
                    return false;
                }
            }

            return true;
        }

        private static bool IsGenesisByteExpanded(byte[] data)
        {
            if (data.Length < 4 || (data.Length & 1) != 0)
            {
                return false;
            }

            var allEvenZero = true;
            var allEvenFf = true;
            var allEvenEqualOdd = true;
            var hasNonZeroOdd = false;

            for (var i = 0; i < data.Length; i += 2)
            {
                var even = data[i];
                var odd = data[i + 1];

                if (even != 0x00)
                {
                    allEvenZero = false;
                }

                if (even != 0xFF)
                {
                    allEvenFf = false;
                }

                if (even != odd)
                {
                    allEvenEqualOdd = false;
                }

                if (odd != 0x00 && odd != 0xFF)
                {
                    hasNonZeroOdd = true;
                }
            }

            return hasNonZeroOdd && (allEvenZero || allEvenFf || allEvenEqualOdd);
        }

        private static byte[] CollapseGenesisByteExpanded(byte[] data)
        {
            var collapsed = new byte[data.Length / 2];
            for (var i = 0; i < collapsed.Length; i++)
            {
                collapsed[i] = data[(i * 2) + 1];
            }

            return collapsed;
        }

        private static byte[] ExpandGenesisTo16Bit(byte[] rawData, byte fillEvenByte)
        {
            var expanded = new byte[rawData.Length * 2];
            for (var i = 0; i < rawData.Length; i++)
            {
                expanded[i * 2] = fillEvenByte;
                expanded[(i * 2) + 1] = rawData[i];
            }

            return expanded;
        }

        private static bool HasNonEmptyBytes(byte[] buffer, int offset, int length, byte emptyByteA, byte? emptyByteB = null)
        {
            var end = Math.Min(buffer.Length, offset + length);
            for (var i = offset; i < end; i++)
            {
                var b = buffer[i];
                if (b != emptyByteA && (!emptyByteB.HasValue || b != emptyByteB.Value))
                {
                    return true;
                }
            }

            return false;
        }

        private static byte[] SliceAndSwap32(byte[] source, int offset, int length)
        {
            var result = new byte[length];
            Buffer.BlockCopy(source, offset, result, 0, length);
            Swap32InPlace(result);
            return result;
        }

        private static byte[] Swap32Copy(byte[] source, int targetLength)
        {
            var result = new byte[targetLength];
            Array.Fill(result, (byte)0xFF);
            var copyLen = Math.Min(source.Length, targetLength);
            Buffer.BlockCopy(source, 0, result, 0, copyLen);
            Swap32InPlace(result);
            return result;
        }

        private static void Swap32InPlace(byte[] buffer)
        {
            for (var i = 0; i + 3 < buffer.Length; i += 4)
            {
                (buffer[i], buffer[i + 3]) = (buffer[i + 3], buffer[i]);
                (buffer[i + 1], buffer[i + 2]) = (buffer[i + 2], buffer[i + 1]);
            }
        }

        private static bool IsRetroArchBasedProfile(SdCardDeviceProfile profile)
        {
            return profile is SdCardDeviceProfile.RetroArch or
                   SdCardDeviceProfile.Batocera or
                   SdCardDeviceProfile.EmulationStation or
                   SdCardDeviceProfile.OnionOS or
                   SdCardDeviceProfile.GarlicOS or
                   SdCardDeviceProfile.ArkOS;
        }

        private static string NormalizeSlug(string slug)
        {
            return (slug ?? string.Empty).Trim().ToLowerInvariant();
        }

        private static string NormalizeExtension(string ext)
        {
            if (string.IsNullOrWhiteSpace(ext))
            {
                return string.Empty;
            }

            return ext.StartsWith(".", StringComparison.Ordinal)
                ? ext.ToLowerInvariant()
                : "." + ext.ToLowerInvariant();
        }
    }
}
