using System;
using System.Collections.Generic;
using System.Linq;

namespace Controllarr.Core.Games
{
    public interface IPlatformCatalogService
    {
        List<PlatformDefinition> GetAll();
        PlatformDefinition FindBySlug(string slug);
    }

    public partial class PlatformCatalogService : IPlatformCatalogService
    {
        public static readonly HashSet<string> KnownPlatformSlugs = new(StringComparer.OrdinalIgnoreCase)
        {
            "nes", "fds", "snes", "satellaview", "n64", "64dd", "gamecube", "wii", "wiiware", "wiivc", "wiiu", "wiiueshop", "wiiuvc",
            "gb", "gbc", "gba", "nds", "dsiware", "3ds", "3dseshop", "3dsvc", "switch", "switcheshop",
            "genesis", "segacd", "32x", "saturn", "dreamcast", "sms", "gg", "sg1000", "pico", "beena",
            "tg16", "supergrafx", "tgcd",
            "ps1", "ps2", "psp", "psppsn", "ps3", "ps3psn", "psvita",
            "xbox", "xbox360", "xbox360digital",
            "atari2600", "atari5200", "atari7800", "lynx", "jaguar", "jaguarcd",
            "neogeo", "neogeocd", "ngp", "ngpc", "ws", "wonderswan", "vb",
            "3do", "cd32", "colecovision", "intellivision", "vectrex", "pcfx", "pokemonmini", "odyssey2", "videopacplus", "channelf", "cdi",
            "arcadia2001", "scv", "cassettevision", "loopy", "pv1000", "superacan", "vc4000", "studio2", "gx4000", "creativision", "vsmile", "zeebo", "picno",
            "supervision", "gamecom", "adventurevision", "gamemaster", "gp32", "arduboy", "pico8", "tic80", "uzebox", "wasm4", "gameandwatch", "leapster", "pocketchallengev2",
            "sufamiturbo", "ereader"
        };

        public static readonly HashSet<string> CartridgePlatforms = new(StringComparer.OrdinalIgnoreCase)
        {
            "nes", "fds", "snes", "satellaview", "sufamiturbo", "n64", "64dd", "gb", "gbc", "gba", "ereader", "nds", "dsiware", "3ds", "3dseshop", "3dsvc", "switch", "switcheshop",
            "genesis", "32x", "sms", "gg", "sg1000", "pico", "beena", "tg16", "pce", "supergrafx", "atari2600", "atari5200", "atari7800", "lynx",
            "jaguar", "neogeo", "ngp", "ngpc", "ws", "wonderswan", "vb", "psvita",
            "colecovision", "intellivision", "vectrex", "pokemonmini", "odyssey2", "videopacplus", "channelf",
            "arcadia2001", "scv", "cassettevision", "loopy", "pv1000", "superacan", "vc4000", "studio2", "gx4000", "creativision", "vsmile", "zeebo", "picno",
            "supervision", "gamecom", "adventurevision", "gamemaster", "gp32", "arduboy", "pico8", "tic80", "uzebox", "wasm4", "gameandwatch", "leapster", "pocketchallengev2"
        };

        private static readonly HashSet<string> DiscBasedPlatformSlugs = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "ps1", "ps2", "ps3", "ps4", "ps5", "psp",
            "segacd", "saturn", "dreamcast",
            "gamecube", "wii", "wiiu",
            "tgcd", "jaguarcd", "xbox", "xbox360", "xboxone", "xboxseriesx",
            "3do", "neogeocd", "cdi", "pcfx", "cd32", "pippin"
        };

        private static readonly HashSet<string> SmallCdCollectionPlatformSlugs = new(StringComparer.OrdinalIgnoreCase)
        {
            "segacd", "tgcd", "neogeocd", "3do", "jaguarcd", "cdi", "cd32"
        };

        public static bool IsDiscBasedPlatform(string platformSlug, string platformTitle = null)
        {
            var normalized = Parser.PlatformCompatibilityValidator.NormalizePlatformSlug(platformSlug, platformTitle);
            return !string.IsNullOrWhiteSpace(normalized) && DiscBasedPlatformSlugs.Contains(normalized);
        }

        public static bool IsSmallCdCollectionPlatform(string platformSlug, string platformTitle = null)
        {
            var normalized = Parser.PlatformCompatibilityValidator.NormalizePlatformSlug(platformSlug, platformTitle);
            return !string.IsNullOrWhiteSpace(normalized) && SmallCdCollectionPlatformSlugs.Contains(normalized);
        }

        public static string GetDefaultRawExtension(string platformSlugOrTitle)
        {
            if (string.IsNullOrWhiteSpace(platformSlugOrTitle))
            {
                return ".rom";
            }

            var trimmed = platformSlugOrTitle.Trim();
            if (DefaultPlatformRawExtension.TryGetValue(trimmed, out var direct))
            {
                return direct;
            }

            var normalized = Parser.PlatformCompatibilityValidator.NormalizePlatformSlug(trimmed, trimmed);
            if (!string.IsNullOrWhiteSpace(normalized))
            {
                if (DefaultPlatformRawExtension.TryGetValue(normalized, out var slugExt))
                {
                    return slugExt;
                }

                var platformDef = Platforms.FirstOrDefault(p => string.Equals(p.Slug, normalized, StringComparison.OrdinalIgnoreCase));
                if (platformDef?.RomFileExtensions != null && platformDef.RomFileExtensions.Count > 0)
                {
                    return platformDef.RomFileExtensions[0];
                }
            }

            return ".rom";
        }

        public List<PlatformDefinition> GetAll()
        {
            return Platforms.ToList();
        }

        public PlatformDefinition FindBySlug(string slug)
        {
            if (string.IsNullOrWhiteSpace(slug))
            {
                return null;
            }

            return Platforms.FirstOrDefault(p => string.Equals(p.Slug, slug, StringComparison.OrdinalIgnoreCase));
        }
    }
}
