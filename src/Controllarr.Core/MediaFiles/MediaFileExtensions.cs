using System;
using System.Collections.Generic;
using System.IO;
using Controllarr.Core.Qualities;

namespace Controllarr.Core.MediaFiles
{
    public static class MediaFileExtensions
    {
        private static readonly Dictionary<string, Quality> FileExtensions = new(StringComparer.OrdinalIgnoreCase)
        {
            // Console ROMs, Archives & Optical Disc Images
            { ".zip", Quality.Unknown },
            { ".7z", Quality.Unknown },
            { ".chd", Quality.Unknown },
            { ".rvz", Quality.Unknown },
            { ".ciso", Quality.Unknown },
            { ".gcm", Quality.Unknown },
            { ".wbfs", Quality.Unknown },
            { ".wux", Quality.Unknown },
            { ".wud", Quality.Unknown },
            { ".wua", Quality.Unknown },
            { ".rpx", Quality.Unknown },
            { ".xci", Quality.Unknown },
            { ".nsp", Quality.Unknown },
            { ".nsz", Quality.Unknown },
            { ".nes", Quality.Unknown },
            { ".unf", Quality.Unknown },
            { ".fds", Quality.Unknown },
            { ".sfc", Quality.Unknown },
            { ".smc", Quality.Unknown },
            { ".bs", Quality.Unknown },
            { ".z64", Quality.Unknown },
            { ".n64", Quality.Unknown },
            { ".v64", Quality.Unknown },
            { ".ndd", Quality.Unknown },
            { ".gb", Quality.Unknown },
            { ".gbc", Quality.Unknown },
            { ".gba", Quality.Unknown },
            { ".nds", Quality.Unknown },
            { ".dsi", Quality.Unknown },
            { ".3ds", Quality.Unknown },
            { ".cia", Quality.Unknown },
            { ".cci", Quality.Unknown },
            { ".vb", Quality.Unknown },
            { ".sg", Quality.Unknown },
            { ".sms", Quality.Unknown },
            { ".md", Quality.Unknown },
            { ".smd", Quality.Unknown },
            { ".gen", Quality.Unknown },
            { ".32x", Quality.Unknown },
            { ".cdi", Quality.Unknown },
            { ".gdi", Quality.Unknown },
            { ".cue", Quality.Unknown },
            { ".ccd", Quality.Unknown },
            { ".gg", Quality.Unknown },
            { ".pbp", Quality.Unknown },
            { ".cso", Quality.Unknown },
            { ".vpk", Quality.Unknown },
            { ".xbe", Quality.Unknown },
            { ".xex", Quality.Unknown },
            { ".pce", Quality.Unknown },
            { ".sgx", Quality.Unknown },
            { ".neo", Quality.Unknown },
            { ".ngp", Quality.Unknown },
            { ".ngc", Quality.Unknown },
            { ".a26", Quality.Unknown },
            { ".a52", Quality.Unknown },
            { ".a78", Quality.Unknown },
            { ".j64", Quality.Unknown },
            { ".jag", Quality.Unknown },
            { ".lnx", Quality.Unknown },
            { ".ws", Quality.Unknown },
            { ".wsc", Quality.Unknown },
            { ".col", Quality.Unknown },
            { ".int", Quality.Unknown },
            { ".vec", Quality.Unknown },
            { ".iso", Quality.Unknown },
            { ".bin", Quality.Unknown },
            { ".img", Quality.Unknown },
            { ".nrg", Quality.Unknown },
            { ".pkg", Quality.Unknown },
            { ".wad", Quality.Unknown },
            { ".xiso", Quality.Unknown },
            { ".min", Quality.Unknown },
            { ".chf", Quality.Unknown },
            { ".cpr", Quality.Unknown },
            { ".st", Quality.Unknown },
            { ".st2", Quality.Unknown },
            { ".sv", Quality.Unknown },
            { ".tgc", Quality.Unknown },
            { ".o2", Quality.Unknown },
            { ".pc2", Quality.Unknown },
            { ".raw", Quality.Unknown },
            { ".rom", Quality.Unknown },
            { ".sc", Quality.Unknown },
            { ".sf", Quality.Unknown },
            { ".sf7", Quality.Unknown },
            { ".gam", Quality.Unknown },
            { ".fxe", Quality.Unknown },
            { ".gxb", Quality.Unknown },
            { ".hex", Quality.Unknown },
            { ".arduboy", Quality.Unknown },
            { ".p8", Quality.Unknown },
            { ".tic", Quality.Unknown },
            { ".uze", Quality.Unknown },
            { ".wasm", Quality.Unknown },
            { ".mgw", Quality.Unknown },
            { ".gnw", Quality.Unknown },
            { ".ips", Quality.Unknown },
            { ".bps", Quality.Unknown },
            { ".xdelta", Quality.Unknown },
            { ".vcdiff", Quality.Unknown },
        };

        public static HashSet<string> Extensions => new(FileExtensions.Keys, StringComparer.OrdinalIgnoreCase);

        public static HashSet<string> DiskExtensions => new([".img", ".iso", ".xiso", ".bin", ".nrg"], StringComparer.OrdinalIgnoreCase);

        public static HashSet<string> RomExtensions => new(
        [
            ".zip", ".7z", ".chd", ".rvz", ".ciso", ".gcm", ".wbfs", ".wux", ".wud", ".wua", ".rpx", ".xci", ".nsp", ".nsz",
            ".nes", ".unf", ".fds", ".sfc", ".smc", ".bs", ".z64", ".n64", ".v64", ".ndd", ".gb", ".gbc", ".gba", ".nds", ".dsi",
            ".3ds", ".cia", ".cci", ".vb", ".sg", ".sms", ".md", ".smd", ".gen", ".32x", ".cdi", ".gdi", ".cue", ".ccd",
            ".gg", ".pbp", ".cso", ".vpk", ".xbe", ".xex", ".pce", ".sgx", ".neo", ".ngp", ".ngc", ".a26", ".a52",
            ".a78", ".j64", ".jag", ".lnx", ".ws", ".wsc", ".col", ".int", ".vec", ".iso", ".xiso", ".bin", ".img", ".nrg", ".pkg",
            ".wad", ".min", ".chf", ".cpr", ".st", ".st2", ".sv", ".tgc", ".o2", ".pc2", ".raw", ".rom", ".sc", ".sf", ".sf7",
            ".gam", ".fxe", ".gxb", ".hex", ".arduboy", ".p8", ".tic", ".uze", ".wasm", ".mgw", ".gnw", ".ips", ".bps", ".xdelta", ".vcdiff"
        ],
        StringComparer.OrdinalIgnoreCase);

        public static HashSet<string> ZipCompressibleRomExtensions => new(
        [
            ".nes", ".unf", ".fds", ".sfc", ".smc", ".bs", ".z64", ".n64", ".v64", ".ndd",
            ".gb", ".gbc", ".gba", ".nds", ".dsi", ".vb", ".sg", ".sms", ".md", ".smd",
            ".gen", ".32x", ".gg", ".pce", ".sgx", ".neo", ".ngp", ".ngc", ".a26", ".a52",
            ".a78", ".j64", ".jag", ".lnx", ".ws", ".wsc", ".col", ".int", ".vec",
            ".min", ".chf", ".cpr", ".st", ".st2", ".sv", ".tgc", ".o2", ".pc2", ".raw", ".p8", ".tic", ".uze", ".wasm",
            ".rom", ".sc", ".sf", ".sf7", ".gam", ".fxe", ".gxb", ".hex", ".mgw", ".gnw"
        ],
        StringComparer.OrdinalIgnoreCase);

        public static HashSet<string> PatchExtensions => new([".ips", ".bps", ".xdelta", ".vcdiff"], StringComparer.OrdinalIgnoreCase);

        public static string GetRomExtension(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath))
            {
                return string.Empty;
            }

            if (filePath.EndsWith(".xiso.iso", StringComparison.OrdinalIgnoreCase))
            {
                return ".xiso.iso";
            }

            return Path.GetExtension(filePath);
        }

        public static string GetRomFileNameWithoutExtension(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath))
            {
                return string.Empty;
            }

            var fileName = Path.GetFileName(filePath);
            var ext = GetRomExtension(fileName);
            if (!string.IsNullOrEmpty(ext) && fileName.EndsWith(ext, StringComparison.OrdinalIgnoreCase))
            {
                return fileName.Substring(0, fileName.Length - ext.Length);
            }

            return Path.GetFileNameWithoutExtension(filePath);
        }

        public static Quality GetQualityForExtension(string extension)
        {
            return FileExtensions.TryGetValue(extension, out var quality) ? quality : Quality.Unknown;
        }
    }
}
