using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;

namespace Controllarr.Core.Bios
{
    public partial class BiosService
    {
        // Maps canonical platform catalog slugs (from GameCatalogProxy) only when the catalog slug differs from the BIOS group key for the exact same device
        private static readonly Dictionary<string, string> CompanionBiosGroupBySlug = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "gg", "gamegear" }
        };

        private static readonly Dictionary<string, string> AbdessSystemFolderByBiosGroup = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "ps1", "Sony - PlayStation" },
            { "ps2", "Sony - PlayStation 2" },
            { "psp", "Sony - PlayStation Portable (PPSSPP)" },
            { "segacd", "Sega - Mega CD - Sega CD" },
            { "saturn", "Sega - Saturn" },
            { "dreamcast", "Sega - Dreamcast" },
            { "sms", "Sega - Master System - Mark III" },
            { "gamegear", "Sega - Game Gear" },
            { "fds", "Nintendo - Family Computer Disk System" },
            { "satellaview", "Nintendo - Satellaview" },
            { "64dd", "Nintendo - Nintendo 64DD" },
            { "gb", "Nintendo - Game Boy" },
            { "gbc", "Nintendo - Game Boy Color" },
            { "sgb", "Nintendo - Super Nintendo Entertainment System" },
            { "gba", "Nintendo - Game Boy Advance" },
            { "nds", "Nintendo - Nintendo DS" },
            { "dsi", "Nintendo - Nintendo DSi" },
            { "pokemonmini", "Nintendo - Pokemon Mini" },
            { "gamecube", "Nintendo - GameCube - Wii" },
            { "tgcd", "NEC - PC Engine - TurboGrafx 16 - SuperGrafx" },
            { "pcfx", "NEC - PC-FX" },
            { "neogeo", "SNK - Neo Geo" },
            { "neogeocd", "SNK - Neo Geo CD" },
            { "3do", "The 3DO Company - 3DO" },
            { "atari5200", "Atari - 5200" },
            { "atari7800", "Atari - 7800" },
            { "lynx", "Atari - Lynx" },
            { "jaguarcd", "Atari - Jaguar" },
            { "colecovision", "Coleco - ColecoVision" },
            { "intellivision", "Mattel - Intellivision" },
            { "odyssey2", "Magnavox - Odyssey2" },
            { "vectrex", "GCE - Vectrex" },
            { "channelf", "Fairchild - Channel F" },
            { "cdi", "Philips - CD-i" }
        };

        private static readonly Dictionary<string, string> PlatformDisplayNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "ps1", "Sony PlayStation (PS1)" },
            { "ps2", "Sony PlayStation 2 (PS2)" },
            { "ps3", "Sony PlayStation 3 (PS3)" },
            { "psp", "Sony PlayStation Portable (PSP)" },
            { "psvita", "Sony PlayStation Vita (PS Vita)" },
            { "segacd", "Sega CD / Mega-CD" },
            { "saturn", "Sega Saturn" },
            { "dreamcast", "Sega Dreamcast" },
            { "sms", "Sega Master System / Mark III" },
            { "gamegear", "Sega Game Gear" },
            { "fds", "Nintendo Famicom Disk System" },
            { "satellaview", "Nintendo Satellaview (BS-X)" },
            { "64dd", "Nintendo 64DD" },
            { "gb", "Nintendo Game Boy" },
            { "gbc", "Nintendo Game Boy Color" },
            { "sgb", "Super Game Boy" },
            { "gba", "Nintendo Game Boy Advance" },
            { "nds", "Nintendo DS" },
            { "dsi", "Nintendo DSi" },
            { "3ds", "Nintendo 3DS" },
            { "pokemonmini", "Nintendo Pokémon Mini" },
            { "gamecube", "Nintendo GameCube" },
            { "switch", "Nintendo Switch" },
            { "tgcd", "TurboGrafx-CD / PC Engine CD-ROM²" },
            { "pcfx", "NEC PC-FX" },
            { "neogeo", "SNK Neo Geo AES / MVS" },
            { "neogeocd", "SNK Neo Geo CD" },
            { "3do", "3DO Interactive Multiplayer" },
            { "atari5200", "Atari 5200" },
            { "atari7800", "Atari 7800" },
            { "lynx", "Atari Lynx" },
            { "jaguarcd", "Atari Jaguar CD" },
            { "colecovision", "ColecoVision" },
            { "intellivision", "Mattel Intellivision" },
            { "odyssey2", "Magnavox Odyssey² / Videopac" },
            { "vectrex", "GCE Vectrex" },
            { "channelf", "Fairchild Channel F" },
            { "cdi", "Philips CD-i" }
        };

        private static readonly Dictionary<string, (string Md5, string Sha1)[]> AlternateBiosHashesByFileName = LoadAlternateBiosHashes();

        internal static readonly List<BiosFile> CanonicalBiosCatalog = LoadCanonicalBiosCatalog();

        private sealed class AlternateBiosHashRecord
        {
            public string Md5 { get; set; }
            public string Sha1 { get; set; }
        }

        private static Dictionary<string, (string Md5, string Sha1)[]> LoadAlternateBiosHashes()
        {
            var raw = LoadEmbeddedJson<Dictionary<string, AlternateBiosHashRecord[]>>("bios_alternate_hashes.json");
            var result = new Dictionary<string, (string Md5, string Sha1)[]>(StringComparer.OrdinalIgnoreCase);
            if (raw != null)
            {
                foreach (var kvp in raw)
                {
                    result[kvp.Key] = (kvp.Value ?? Array.Empty<AlternateBiosHashRecord>())
                        .Select(r => (r.Md5 ?? string.Empty, r.Sha1 ?? string.Empty))
                        .ToArray();
                }
            }

            return result;
        }

        private static List<BiosFile> LoadCanonicalBiosCatalog()
        {
            return LoadEmbeddedJson<List<BiosFile>>("bios_catalog.json") ?? new List<BiosFile>();
        }

        private static T LoadEmbeddedJson<T>(string fileName)
        {
            var assembly = typeof(BiosService).Assembly;
            var resourceName = assembly.GetManifestResourceNames()
                .FirstOrDefault(n => n.EndsWith("." + fileName, StringComparison.OrdinalIgnoreCase));

            if (string.IsNullOrWhiteSpace(resourceName))
            {
                throw new InvalidOperationException($"Missing embedded BIOS resource: {fileName}");
            }

            using var stream = assembly.GetManifestResourceStream(resourceName);
            using var reader = new StreamReader(stream);
            return JsonConvert.DeserializeObject<T>(reader.ReadToEnd());
        }
    }
}
