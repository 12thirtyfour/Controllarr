using System;
using System.Collections.Generic;
using Controllarr.Common.Disk;
using Controllarr.Core.MediaFiles.Disc;
using Controllarr.Core.MetadataSource.Game;
using NLog;

namespace Controllarr.Core.MediaFiles.Export
{
    public partial class SdCardExporterService
    {
        private static bool IsChdSupportedPlatform(string platformFolder)
        {
            var normalized = Parser.PlatformCompatibilityValidator.NormalizePlatformSlug(platformFolder, platformFolder);
            return !string.IsNullOrWhiteSpace(normalized) && PlatformRegistry.Default.SupportsChd(normalized);
        }

        private static bool IsRvzSupportedPlatform(string platformFolder)
        {
            var normalized = Parser.PlatformCompatibilityValidator.NormalizePlatformSlug(platformFolder, platformFolder);
            return !string.IsNullOrWhiteSpace(normalized) && PlatformRegistry.Default.SupportsRvz(normalized);
        }

        private static readonly Dictionary<string, string> OnionOsSystemMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "SNES", "SFC" },
            { "Super Nintendo Entertainment System", "SFC" },
            { "NES", "FC" },
            { "Nintendo Entertainment System", "FC" },
            { "Game Boy", "GB" },
            { "Game Boy Color", "GBC" },
            { "Game Boy Advance", "GBA" },
            { "Nintendo DS", "NDS" },
            { "Genesis", "MD" },
            { "Sega Genesis", "MD" },
            { "Mega Drive", "MD" },
            { "Sega CD", "SEGACD" },
            { "Mega-CD", "SEGACD" },
            { "Master System", "MS" },
            { "Game Gear", "GG" },
            { "PlayStation", "PS" },
            { "Sony PlayStation", "PS" }
        };

        private static readonly Dictionary<string, string> AnaloguePocketCoreMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "SNES", "snes" },
            { "Super Nintendo Entertainment System", "snes" },
            { "NES", "nes" },
            { "Nintendo Entertainment System", "nes" },
            { "Game Boy", "gb" },
            { "Game Boy Color", "gbc" },
            { "Game Boy Advance", "gba" },
            { "Genesis", "genesis" },
            { "Sega Genesis", "genesis" },
            { "Master System", "sms" },
            { "Game Gear", "gg" }
        };

        private static readonly Dictionary<string, string> MisterCoreMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "SNES", "SNES" },
            { "Super Nintendo Entertainment System", "SNES" },
            { "NES", "NES" },
            { "Nintendo Entertainment System", "NES" },
            { "Game Boy", "GAMEBOY" },
            { "Game Boy Color", "GBC" },
            { "Game Boy Advance", "GBA" },
            { "Nintendo 64", "N64" },
            { "Genesis", "Genesis" },
            { "Sega Genesis", "Genesis" },
            { "Mega Drive", "Genesis" },
            { "Sega CD", "MegaCD" },
            { "Mega-CD", "MegaCD" },
            { "Master System", "SMS" },
            { "Game Gear", "GameGear" },
            { "PlayStation", "PSX" },
            { "Sony PlayStation", "PSX" },
            { "Sega Saturn", "Saturn" },
            { "TurboGrafx-16", "TGFX16" },
            { "TurboGrafx-CD", "TGFX16-CD" },
            { "PC Engine CD", "TGFX16-CD" }
        };

        private static readonly string[] MediaAssetTypes = new[]
        {
            "box2d",
            "box3d",
            "screenshots",
            "titlescreens",
            "marquee",
            "videos",
            "manuals"
        };

        private static readonly HashSet<string> AlphabeticalBuckets = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "#",
            "A-F",
            "G-M",
            "N-S",
            "T-Z"
        };

        private static readonly Dictionary<string, string> EmulationStationSlugMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "SNES", "snes" },
            { "Super Nintendo Entertainment System", "snes" },
            { "NES", "nes" },
            { "Nintendo Entertainment System", "nes" },
            { "Game Boy", "gb" },
            { "Game Boy Color", "gbc" },
            { "Game Boy Advance", "gba" },
            { "Nintendo 64", "n64" },
            { "Nintendo DS", "nds" },
            { "GameCube", "gc" },
            { "Nintendo GameCube", "gc" },
            { "Genesis", "megadrive" },
            { "Sega Genesis", "megadrive" },
            { "Mega Drive", "megadrive" },
            { "Sega CD", "segacd" },
            { "Mega-CD", "segacd" },
            { "Master System", "mastersystem" },
            { "Game Gear", "gamegear" },
            { "Sega Saturn", "saturn" },
            { "Dreamcast", "dreamcast" },
            { "Sega Dreamcast", "dreamcast" },
            { "PlayStation", "psx" },
            { "Sony PlayStation", "psx" },
            { "PlayStation 2", "ps2" }
        };

        private static string ResolveDeviceFolder(
            string platformFolder,
            Dictionary<string, string> directMap,
            Func<string, string, string> registryLookup,
            string fallback)
        {
            if (directMap.TryGetValue(platformFolder, out var direct))
            {
                return direct;
            }

            var normalized = Parser.PlatformCompatibilityValidator.NormalizePlatformSlug(platformFolder, platformFolder);
            if (!string.IsNullOrWhiteSpace(normalized))
            {
                return registryLookup(normalized, fallback);
            }

            return fallback;
        }

        private static string ResolveOnionOsSystem(string platformFolder) =>
            ResolveDeviceFolder(platformFolder, OnionOsSystemMap, PlatformRegistry.Default.GetOnionOsCode, platformFolder.ToUpperInvariant());

        private static string ResolveAnaloguePocketCore(string platformFolder) =>
            ResolveDeviceFolder(platformFolder, AnaloguePocketCoreMap, PlatformRegistry.Default.GetAnaloguePocketCore, platformFolder.ToLowerInvariant());

        private static string ResolveMisterCore(string platformFolder) =>
            ResolveDeviceFolder(platformFolder, MisterCoreMap, PlatformRegistry.Default.GetMisterCore, platformFolder);

        private static string ResolveEmulationStationSlug(string platformFolder, string fallback = null) =>
            ResolveDeviceFolder(platformFolder, EmulationStationSlugMap, PlatformRegistry.Default.GetEmulationStationSlug, fallback ?? platformFolder.ToLowerInvariant());

        private readonly IDiskProvider _diskProvider;
        private readonly IDiscCompressionService _discCompressionService;
        private readonly Logger _logger;

        public SdCardExporterService(
            IDiskProvider diskProvider,
            Logger logger,
            IDiscCompressionService discCompressionService = null)
        {
            _diskProvider = diskProvider;
            _discCompressionService = discCompressionService;
            _logger = logger;
        }

        public IReadOnlyList<SdCardProfileDescriptor> GetSupportedProfiles()
        {
            return ProfileCatalog;
        }
    }
}
