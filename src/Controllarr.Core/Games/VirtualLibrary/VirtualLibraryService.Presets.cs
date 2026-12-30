using System;
using System.IO;
using Controllarr.Core.MetadataSource.Game;

namespace Controllarr.Core.Games.VirtualLibrary
{
    public partial class VirtualLibraryService
    {
        public static bool IsPlatformSupportedByPreset(string preset, string canonicalSlug)
        {
            if (string.IsNullOrWhiteSpace(canonicalSlug))
            {
                return false;
            }

            var normalizedPreset = (preset ?? "mister").Trim().ToLowerInvariant();
            switch (normalizedPreset)
            {
                case "mister":
                case "analogue_pocket":
                case "onionos":
                    return PlatformRegistry.Default.IsDeviceSupported(normalizedPreset, canonicalSlug);
                case "everdrive":
                    return PlatformRegistry.Default.IsDeviceSupported("everdrive_virtual", canonicalSlug);
                default:
                    return true;
            }
        }

        internal static string ResolvePresetRelativePath(string preset, string canonicalSlug, string slugOrTitle = null)
        {
            return MapPlatformToPresetRelativePath(preset, canonicalSlug, slugOrTitle);
        }

        private static string MapPlatformToPresetRelativePath(string preset, string canonicalSlug, string slugOrTitle)
        {
            var norm = !string.IsNullOrWhiteSpace(canonicalSlug)
                ? canonicalSlug.ToLowerInvariant()
                : (slugOrTitle ?? string.Empty).ToLowerInvariant();

            switch ((preset ?? "mister").ToLowerInvariant())
            {
                case "mister":
                    return Path.Combine("games", GetMisterCoreRelativePath(norm));
                case "retroarch":
                    return GetRetroArchSystemName(norm);
                case "analogue_pocket":
                    return GetPocketRelativePath(norm);
                case "onionos":
                    return Path.Combine("Roms", GetOnionSystemCode(norm));
                case "batocera":
                    return Path.Combine("roms", GetBatoceraSystemSlug(norm));
                case "everdrive":
                    return PlatformRegistry.Default.GetEverdriveFolder(norm, norm.ToUpperInvariant());
                default:
                    return Path.Combine("games", GetMisterCoreRelativePath(norm));
            }
        }

        private static string GetMisterCoreRelativePath(string norm)
        {
            return PlatformRegistry.Default.GetMisterRelativePath(norm, norm.ToUpperInvariant());
        }

        private static string GetPocketRelativePath(string norm)
        {
            return PlatformRegistry.Default.GetAnaloguePocketRelativePath(norm, norm);
        }

        private static string GetMisterCoreName(string norm)
        {
            return PlatformRegistry.Default.GetMisterCore(norm, norm.ToUpperInvariant());
        }

        private static string GetRetroArchSystemName(string norm)
        {
            if (string.Equals(norm, "switcheshop", StringComparison.OrdinalIgnoreCase))
            {
                return "Nintendo - Switch (Digital)";
            }

            return PlatformRegistry.Default.GetRetroArchSystem(norm, norm);
        }

        private static string GetPocketCoreName(string norm)
        {
            return PlatformRegistry.Default.GetAnaloguePocketCore(norm, norm);
        }

        private static string GetOnionSystemCode(string norm)
        {
            return PlatformRegistry.Default.GetOnionOsCode(norm, norm.ToUpperInvariant());
        }

        private static string GetBatoceraSystemSlug(string norm)
        {
            return PlatformRegistry.Default.GetBatoceraSlug(norm, norm);
        }
    }
}
