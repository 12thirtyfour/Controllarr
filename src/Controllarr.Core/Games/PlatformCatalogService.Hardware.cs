using System.Collections.Generic;

namespace Controllarr.Core.Games
{
    public partial class PlatformCatalogService
    {
        private static readonly List<PlatformDefinition> Platforms = new List<PlatformDefinition>
        {
            new PlatformDefinition
            {
                Name = "Nintendo Entertainment System",
                Slug = "nes",
                Manufacturer = "Nintendo",
                RegionalConsoleNames = new Dictionary<string, string>
                {
                    { "US", "NES" },
                    { "EU", "NES" },
                    { "JP", "Famicom" }
                },
                RomFileExtensions = new List<string> { ".nes", ".unf" }
            },
            new PlatformDefinition
            {
                Name = "Famicom Disk System",
                Slug = "fds",
                Manufacturer = "Nintendo",
                RegionalConsoleNames = new Dictionary<string, string>
                {
                    { "US", "Famicom Disk System" },
                    { "EU", "Famicom Disk System" },
                    { "JP", "Famicom Disk System" }
                },
                RomFileExtensions = new List<string> { ".fds" }
            },
            new PlatformDefinition
            {
                Name = "Super Nintendo Entertainment System",
                Slug = "snes",
                Manufacturer = "Nintendo",
                RegionalConsoleNames = new Dictionary<string, string>
                {
                    { "US", "Super Nintendo" },
                    { "EU", "Super Nintendo" },
                    { "JP", "Super Famicom" }
                },
                RomFileExtensions = new List<string> { ".sfc", ".smc" }
            },
            new PlatformDefinition
            {
                Name = "Satellaview",
                Slug = "satellaview",
                Manufacturer = "Nintendo",
                RegionalConsoleNames = new Dictionary<string, string>
                {
                    { "US", "Satellaview" },
                    { "EU", "Satellaview" },
                    { "JP", "Satellaview" }
                },
                RomFileExtensions = new List<string> { ".bs", ".sfc", ".smc" }
            },
            new PlatformDefinition
            {
                Name = "Nintendo 64",
                Slug = "n64",
                Manufacturer = "Nintendo",
                RegionalConsoleNames = new Dictionary<string, string>
                {
                    { "US", "Nintendo 64" },
                    { "EU", "Nintendo 64" },
                    { "JP", "Nintendo 64" }
                },
                RomFileExtensions = new List<string> { ".z64", ".n64", ".v64" }
            },
            new PlatformDefinition
            {
                Name = "64DD",
                Slug = "64dd",
                Manufacturer = "Nintendo",
                RegionalConsoleNames = new Dictionary<string, string>
                {
                    { "US", "64DD" },
                    { "EU", "64DD" },
                    { "JP", "64DD" }
                },
                RomFileExtensions = new List<string> { ".ndd", ".z64", ".n64", ".v64" }
            },
            new PlatformDefinition
            {
                Name = "GameCube",
                Slug = "gamecube",
                Manufacturer = "Nintendo",
                RegionalConsoleNames = new Dictionary<string, string>
                {
                    { "US", "GameCube" },
                    { "EU", "GameCube" },
                    { "JP", "GameCube" }
                },
                RomFileExtensions = new List<string> { ".iso", ".ciso", ".gcm", ".rvz" }
            },
            new PlatformDefinition
            {
                Name = "Wii",
                Slug = "wii",
                Manufacturer = "Nintendo",
                RegionalConsoleNames = new Dictionary<string, string>
                {
                    { "US", "Wii" },
                    { "EU", "Wii" },
                    { "JP", "Wii" }
                },
                RomFileExtensions = new List<string> { ".iso", ".wbfs", ".rvz" }
            },
            new PlatformDefinition
            {
                Name = "Game Boy",
                Slug = "gb",
                Manufacturer = "Nintendo",
                RegionalConsoleNames = new Dictionary<string, string>
                {
                    { "US", "Game Boy" },
                    { "EU", "Game Boy" },
                    { "JP", "Game Boy" }
                },
                RomFileExtensions = new List<string> { ".gb" }
            },
            new PlatformDefinition
            {
                Name = "Game Boy Color",
                Slug = "gbc",
                Manufacturer = "Nintendo",
                RegionalConsoleNames = new Dictionary<string, string>
                {
                    { "US", "Game Boy Color" },
                    { "EU", "Game Boy Color" },
                    { "JP", "Game Boy Color" }
                },
                RomFileExtensions = new List<string> { ".gbc" }
            },
            new PlatformDefinition
            {
                Name = "Game Boy Advance",
                Slug = "gba",
                Manufacturer = "Nintendo",
                RegionalConsoleNames = new Dictionary<string, string>
                {
                    { "US", "Game Boy Advance" },
                    { "EU", "Game Boy Advance" },
                    { "JP", "Game Boy Advance" }
                },
                RomFileExtensions = new List<string> { ".gba" }
            },
            new PlatformDefinition
            {
                Name = "Nintendo DS",
                Slug = "nds",
                Manufacturer = "Nintendo",
                RegionalConsoleNames = new Dictionary<string, string>
                {
                    { "US", "Nintendo DS" },
                    { "EU", "Nintendo DS" },
                    { "JP", "Nintendo DS" }
                },
                RomFileExtensions = new List<string> { ".nds" }
            },
            new PlatformDefinition
            {
                Name = "Nintendo 3DS",
                Slug = "3ds",
                Manufacturer = "Nintendo",
                RegionalConsoleNames = new Dictionary<string, string>
                {
                    { "US", "Nintendo 3DS" },
                    { "EU", "Nintendo 3DS" },
                    { "JP", "Nintendo 3DS" }
                },
                RomFileExtensions = new List<string> { ".3ds", ".cia" }
            },
            new PlatformDefinition
            {
                Name = "Nintendo Switch",
                Slug = "switch",
                Manufacturer = "Nintendo",
                RegionalConsoleNames = new Dictionary<string, string>
                {
                    { "US", "Nintendo Switch" },
                    { "EU", "Nintendo Switch" },
                    { "JP", "Nintendo Switch" }
                },
                RomFileExtensions = new List<string> { ".nsp", ".xci", ".nsz" }
            },
            new PlatformDefinition
            {
                Name = "Sega Genesis",
                Slug = "genesis",
                Manufacturer = "Sega",
                RegionalConsoleNames = new Dictionary<string, string>
                {
                    { "US", "Genesis" },
                    { "EU", "Mega Drive" },
                    { "JP", "Mega Drive" }
                },
                RomFileExtensions = new List<string> { ".md", ".gen", ".bin" }
            },
            new PlatformDefinition
            {
                Name = "Sega CD",
                Slug = "segacd",
                Manufacturer = "Sega",
                RegionalConsoleNames = new Dictionary<string, string>
                {
                    { "US", "Sega CD" },
                    { "EU", "Mega-CD" },
                    { "JP", "Mega-CD" }
                },
                RomFileExtensions = new List<string> { ".cue", ".bin", ".iso", ".chd" }
            },
            new PlatformDefinition
            {
                Name = "Sega 32X",
                Slug = "32x",
                Manufacturer = "Sega",
                RegionalConsoleNames = new Dictionary<string, string>
                {
                    { "US", "Sega 32X" },
                    { "EU", "Sega 32X" },
                    { "JP", "Sega 32X" }
                },
                RomFileExtensions = new List<string> { ".32x" }
            },
            new PlatformDefinition
            {
                Name = "Sega Saturn",
                Slug = "saturn",
                Manufacturer = "Sega",
                RegionalConsoleNames = new Dictionary<string, string>
                {
                    { "US", "Saturn" },
                    { "EU", "Saturn" },
                    { "JP", "Saturn" }
                },
                RomFileExtensions = new List<string> { ".cue", ".bin", ".iso", ".chd" }
            },
            new PlatformDefinition
            {
                Name = "Sega Dreamcast",
                Slug = "dreamcast",
                Manufacturer = "Sega",
                RegionalConsoleNames = new Dictionary<string, string>
                {
                    { "US", "Dreamcast" },
                    { "EU", "Dreamcast" },
                    { "JP", "Dreamcast" }
                },
                RomFileExtensions = new List<string> { ".cue", ".bin", ".iso", ".chd", ".gdi" }
            },
            new PlatformDefinition
            {
                Name = "TurboGrafx-16",
                Slug = "tg16",
                Manufacturer = "NEC",
                RegionalConsoleNames = new Dictionary<string, string>
                {
                    { "US", "TurboGrafx-16" },
                    { "EU", "TurboGrafx" },
                    { "JP", "PC Engine" }
                },
                RomFileExtensions = new List<string> { ".pce" }
            },
            new PlatformDefinition
            {
                Name = "TurboGrafx-CD",
                Slug = "tgcd",
                Manufacturer = "NEC",
                RegionalConsoleNames = new Dictionary<string, string>
                {
                    { "US", "TurboGrafx-CD" },
                    { "EU", "TurboGrafx-CD" },
                    { "JP", "PC Engine CD" }
                },
                RomFileExtensions = new List<string> { ".cue", ".bin", ".iso", ".chd" }
            },
            new PlatformDefinition
            {
                Name = "PlayStation",
                Slug = "ps1",
                Manufacturer = "Sony",
                RegionalConsoleNames = new Dictionary<string, string>
                {
                    { "US", "PlayStation" },
                    { "EU", "PlayStation" },
                    { "JP", "PlayStation" }
                },
                RomFileExtensions = new List<string> { ".cue", ".bin", ".iso", ".chd", ".pbp" }
            },
            new PlatformDefinition
            {
                Name = "PlayStation 2",
                Slug = "ps2",
                Manufacturer = "Sony",
                RegionalConsoleNames = new Dictionary<string, string>
                {
                    { "US", "PlayStation 2" },
                    { "EU", "PlayStation 2" },
                    { "JP", "PlayStation 2" }
                },
                RomFileExtensions = new List<string> { ".cue", ".bin", ".iso", ".chd" }
            },
            new PlatformDefinition
            {
                Name = "PlayStation Portable",
                Slug = "psp",
                Manufacturer = "Sony",
                RegionalConsoleNames = new Dictionary<string, string>
                {
                    { "US", "PlayStation Portable" },
                    { "EU", "PlayStation Portable" },
                    { "JP", "PlayStation Portable" }
                },
                RomFileExtensions = new List<string> { ".iso", ".cso" }
            },
            new PlatformDefinition
            {
                Name = "Jaguar CD",
                Slug = "jaguarcd",
                Manufacturer = "Atari",
                RegionalConsoleNames = new Dictionary<string, string>
                {
                    { "US", "Jaguar CD" },
                    { "EU", "Jaguar CD" },
                    { "JP", "Jaguar CD" }
                },
                RomFileExtensions = new List<string> { ".cue", ".bin", ".iso", ".chd" }
            },
            new PlatformDefinition
            {
                Name = "Wii U",
                Slug = "wiiu",
                Manufacturer = "Nintendo",
                RegionalConsoleNames = new Dictionary<string, string>
                {
                    { "US", "Wii U" },
                    { "EU", "Wii U" },
                    { "JP", "Wii U" }
                },
                RomFileExtensions = new List<string> { ".wua", ".wud", ".wux", ".rpx" }
            },
            new PlatformDefinition
            {
                Name = "Virtual Boy",
                Slug = "vb",
                Manufacturer = "Nintendo",
                RegionalConsoleNames = new Dictionary<string, string>
                {
                    { "US", "Virtual Boy" },
                    { "EU", "Virtual Boy" },
                    { "JP", "Virtual Boy" }
                },
                RomFileExtensions = new List<string> { ".vb" }
            },
            new PlatformDefinition
            {
                Name = "Sega Master System",
                Slug = "sms",
                Manufacturer = "Sega",
                RegionalConsoleNames = new Dictionary<string, string>
                {
                    { "US", "Master System" },
                    { "EU", "Master System" },
                    { "JP", "SG-1000 Mark III" }
                },
                RomFileExtensions = new List<string> { ".sms" }
            },
            new PlatformDefinition
            {
                Name = "Sega Game Gear",
                Slug = "gg",
                Manufacturer = "Sega",
                RegionalConsoleNames = new Dictionary<string, string>
                {
                    { "US", "Game Gear" },
                    { "EU", "Game Gear" },
                    { "JP", "Game Gear" }
                },
                RomFileExtensions = new List<string> { ".gg" }
            },
            new PlatformDefinition
            {
                Name = "PlayStation 3",
                Slug = "ps3",
                Manufacturer = "Sony",
                RegionalConsoleNames = new Dictionary<string, string>
                {
                    { "US", "PlayStation 3" },
                    { "EU", "PlayStation 3" },
                    { "JP", "PlayStation 3" }
                },
                RomFileExtensions = new List<string> { ".iso", ".pkg" }
            },
            new PlatformDefinition
            {
                Name = "PlayStation Vita",
                Slug = "psvita",
                Manufacturer = "Sony",
                RegionalConsoleNames = new Dictionary<string, string>
                {
                    { "US", "PlayStation Vita" },
                    { "EU", "PlayStation Vita" },
                    { "JP", "PlayStation Vita" }
                },
                RomFileExtensions = new List<string> { ".vpk" }
            },
            new PlatformDefinition
            {
                Name = "Xbox",
                Slug = "xbox",
                Manufacturer = "Microsoft",
                RegionalConsoleNames = new Dictionary<string, string>
                {
                    { "US", "Xbox" },
                    { "EU", "Xbox" },
                    { "JP", "Xbox" }
                },
                RomFileExtensions = new List<string> { ".iso", ".xiso" }
            },
            new PlatformDefinition
            {
                Name = "Xbox 360",
                Slug = "xbox360",
                Manufacturer = "Microsoft",
                RegionalConsoleNames = new Dictionary<string, string>
                {
                    { "US", "Xbox 360" },
                    { "EU", "Xbox 360" },
                    { "JP", "Xbox 360" }
                },
                RomFileExtensions = new List<string> { ".iso", ".xex", ".god" }
            },
            new PlatformDefinition
            {
                Name = "Atari 2600",
                Slug = "atari2600",
                Manufacturer = "Atari",
                RegionalConsoleNames = new Dictionary<string, string>
                {
                    { "US", "Atari 2600" },
                    { "EU", "Atari 2600" },
                    { "JP", "Atari 2600" }
                },
                RomFileExtensions = new List<string> { ".a26", ".bin" }
            },
            new PlatformDefinition
            {
                Name = "Atari 7800",
                Slug = "atari7800",
                Manufacturer = "Atari",
                RegionalConsoleNames = new Dictionary<string, string>
                {
                    { "US", "Atari 7800" },
                    { "EU", "Atari 7800" },
                    { "JP", "Atari 7800" }
                },
                RomFileExtensions = new List<string> { ".a78", ".bin" }
            },
            new PlatformDefinition
            {
                Name = "Atari Lynx",
                Slug = "lynx",
                Manufacturer = "Atari",
                RegionalConsoleNames = new Dictionary<string, string>
                {
                    { "US", "Atari Lynx" },
                    { "EU", "Atari Lynx" },
                    { "JP", "Atari Lynx" }
                },
                RomFileExtensions = new List<string> { ".lnx" }
            },
            new PlatformDefinition
            {
                Name = "Atari Jaguar",
                Slug = "jaguar",
                Manufacturer = "Atari",
                RegionalConsoleNames = new Dictionary<string, string>
                {
                    { "US", "Atari Jaguar" },
                    { "EU", "Atari Jaguar" },
                    { "JP", "Atari Jaguar" }
                },
                RomFileExtensions = new List<string> { ".j64", ".jag" }
            },
            new PlatformDefinition
            {
                Name = "Neo Geo",
                Slug = "neogeo",
                Manufacturer = "SNK",
                RegionalConsoleNames = new Dictionary<string, string>
                {
                    { "US", "Neo Geo" },
                    { "EU", "Neo Geo" },
                    { "JP", "Neo Geo" }
                },
                RomFileExtensions = new List<string> { ".zip", ".7z", ".neo" }
            },
            new PlatformDefinition
            {
                Name = "Neo Geo Pocket Color",
                Slug = "ngpc",
                Manufacturer = "SNK",
                RegionalConsoleNames = new Dictionary<string, string>
                {
                    { "US", "Neo Geo Pocket Color" },
                    { "EU", "Neo Geo Pocket Color" },
                    { "JP", "Neo Geo Pocket Color" }
                },
                RomFileExtensions = new List<string> { ".ngc" }
            },
            new PlatformDefinition
            {
                Name = "WonderSwan Color",
                Slug = "wonderswan",
                Manufacturer = "Bandai",
                RegionalConsoleNames = new Dictionary<string, string>
                {
                    { "US", "WonderSwan Color" },
                    { "EU", "WonderSwan Color" },
                    { "JP", "WonderSwan Color" }
                },
                RomFileExtensions = new List<string> { ".wsc" }
            },
            new PlatformDefinition
            {
                Name = "3DO Interactive Multiplayer",
                Slug = "3do",
                Manufacturer = "The 3DO Company",
                RegionalConsoleNames = new Dictionary<string, string>
                {
                    { "US", "3DO" },
                    { "EU", "3DO" },
                    { "JP", "3DO" }
                },
                RomFileExtensions = new List<string> { ".chd", ".iso", ".cue", ".bin" }
            },
            new PlatformDefinition
            {
                Name = "Atari 5200",
                Slug = "atari5200",
                Manufacturer = "Atari",
                RegionalConsoleNames = new Dictionary<string, string>
                {
                    { "US", "Atari 5200" },
                    { "EU", "Atari 5200" },
                    { "JP", "Atari 5200" }
                },
                RomFileExtensions = new List<string> { ".a52", ".bin" }
            },
            new PlatformDefinition
            {
                Name = "ColecoVision",
                Slug = "colecovision",
                Manufacturer = "Coleco",
                RegionalConsoleNames = new Dictionary<string, string>
                {
                    { "US", "ColecoVision" },
                    { "EU", "ColecoVision" },
                    { "JP", "ColecoVision" }
                },
                RomFileExtensions = new List<string> { ".col", ".rom", ".bin" }
            },
            new PlatformDefinition
            {
                Name = "Mattel Intellivision",
                Slug = "intellivision",
                Manufacturer = "Mattel",
                RegionalConsoleNames = new Dictionary<string, string>
                {
                    { "US", "Intellivision" },
                    { "EU", "Intellivision" },
                    { "JP", "Intellivision" }
                },
                RomFileExtensions = new List<string> { ".int", ".rom", ".bin" }
            },
            new PlatformDefinition
            {
                Name = "GCE Vectrex",
                Slug = "vectrex",
                Manufacturer = "GCE",
                RegionalConsoleNames = new Dictionary<string, string>
                {
                    { "US", "Vectrex" },
                    { "EU", "Vectrex" },
                    { "JP", "Vectrex" }
                },
                RomFileExtensions = new List<string> { ".vec", ".gam", ".bin" }
            },
            new PlatformDefinition
            {
                Name = "NEC PC-FX",
                Slug = "pcfx",
                Manufacturer = "NEC",
                RegionalConsoleNames = new Dictionary<string, string>
                {
                    { "US", "PC-FX" },
                    { "EU", "PC-FX" },
                    { "JP", "PC-FX" }
                },
                RomFileExtensions = new List<string> { ".chd", ".cue", ".ccd", ".iso" }
            },
            new PlatformDefinition
            {
                Name = "Pokemon Mini",
                Slug = "pokemonmini",
                Manufacturer = "Nintendo",
                RegionalConsoleNames = new Dictionary<string, string>
                {
                    { "US", "Pokemon Mini" },
                    { "EU", "Pokemon Mini" },
                    { "JP", "Pokemon Mini" }
                },
                RomFileExtensions = new List<string> { ".min" }
            },
            new PlatformDefinition
            {
                Name = "Magnavox Odyssey 2",
                Slug = "odyssey2",
                Manufacturer = "Magnavox",
                RegionalConsoleNames = new Dictionary<string, string>
                {
                    { "US", "Odyssey 2" },
                    { "EU", "Videopac" },
                    { "JP", "Odyssey 2" }
                },
                RomFileExtensions = new List<string> { ".bin", ".o2" }
            },
            new PlatformDefinition
            {
                Name = "Fairchild Channel F",
                Slug = "channelf",
                Manufacturer = "Fairchild",
                RegionalConsoleNames = new Dictionary<string, string>
                {
                    { "US", "Channel F" },
                    { "EU", "Channel F" },
                    { "JP", "Channel F" }
                },
                RomFileExtensions = new List<string> { ".chf", ".bin" }
            },
            new PlatformDefinition
            {
                Name = "Philips CD-i",
                Slug = "cdi",
                Manufacturer = "Philips",
                RegionalConsoleNames = new Dictionary<string, string>
                {
                    { "US", "Philips CD-i" },
                    { "EU", "Philips CD-i" },
                    { "JP", "Philips CD-i" }
                },
                RomFileExtensions = new List<string> { ".chd", ".cue", ".iso", ".bin" }
            },
            new PlatformDefinition
            {
                Name = "SNK Neo Geo CD",
                Slug = "neogeocd",
                Manufacturer = "SNK",
                RegionalConsoleNames = new Dictionary<string, string>
                {
                    { "US", "Neo Geo CD" },
                    { "EU", "Neo Geo CD" },
                    { "JP", "Neo Geo CD" }
                },
                RomFileExtensions = new List<string> { ".chd", ".cue", ".bin", ".iso" }
            },
            new PlatformDefinition
            {
                Name = "NEC PC Engine SuperGrafx",
                Slug = "supergrafx",
                Manufacturer = "NEC",
                RegionalConsoleNames = new Dictionary<string, string>
                {
                    { "US", "SuperGrafx" },
                    { "EU", "SuperGrafx" },
                    { "JP", "PC Engine SuperGrafx" }
                },
                RomFileExtensions = new List<string> { ".sgx", ".pce" }
            },
            new PlatformDefinition
            {
                Name = "Bandai WonderSwan",
                Slug = "ws",
                Manufacturer = "Bandai",
                RegionalConsoleNames = new Dictionary<string, string>
                {
                    { "US", "WonderSwan" },
                    { "EU", "WonderSwan" },
                    { "JP", "WonderSwan" }
                },
                RomFileExtensions = new List<string> { ".ws" }
            },
            new PlatformDefinition
            {
                Name = "SNK Neo Geo Pocket",
                Slug = "ngp",
                Manufacturer = "SNK",
                RegionalConsoleNames = new Dictionary<string, string>
                {
                    { "US", "Neo Geo Pocket" },
                    { "EU", "Neo Geo Pocket" },
                    { "JP", "Neo Geo Pocket" }
                },
                RomFileExtensions = new List<string> { ".ngp" }
            },
            new PlatformDefinition
            {
                Name = "Sega SG-1000",
                Slug = "sg1000",
                Manufacturer = "Sega",
                RegionalConsoleNames = new Dictionary<string, string>
                {
                    { "US", "SG-1000" },
                    { "EU", "SG-1000" },
                    { "JP", "SG-1000" }
                },
                RomFileExtensions = new List<string> { ".sg", ".sf", ".sc", ".sf7", ".bin" }
            },
            new PlatformDefinition
            {
                Name = "Commodore Amiga CD32",
                Slug = "cd32",
                Manufacturer = "Commodore",
                RegionalConsoleNames = new Dictionary<string, string>
                {
                    { "US", "Amiga CD32" },
                    { "EU", "Amiga CD32" },
                    { "JP", "Amiga CD32" }
                },
                RomFileExtensions = new List<string> { ".chd", ".cue", ".bin", ".iso" }
            },
            new PlatformDefinition
            {
                Name = "Sega Pico",
                Slug = "pico",
                Manufacturer = "Sega",
                RegionalConsoleNames = new Dictionary<string, string>
                {
                    { "US", "Sega Pico" },
                    { "EU", "Sega Pico" },
                    { "JP", "Sega Pico" }
                },
                RomFileExtensions = new List<string> { ".md", ".bin" }
            },
            new PlatformDefinition
            {
                Name = "Sega Advanced Pico Beena",
                Slug = "beena",
                Manufacturer = "Sega",
                RegionalConsoleNames = new Dictionary<string, string>
                {
                    { "US", "Beena" },
                    { "EU", "Beena" },
                    { "JP", "Advanced Pico Beena" }
                },
                RomFileExtensions = new List<string> { ".bin", ".rom" }
            },
            new PlatformDefinition
            {
                Name = "Emerson Arcadia 2001",
                Slug = "arcadia2001",
                Manufacturer = "Emerson",
                RegionalConsoleNames = new Dictionary<string, string>
                {
                    { "US", "Arcadia 2001" },
                    { "EU", "Arcadia 2001" },
                    { "JP", "Arcadia 2001" }
                },
                RomFileExtensions = new List<string> { ".bin", ".rom" }
            },
            new PlatformDefinition
            {
                Name = "Epoch Super Cassette Vision",
                Slug = "scv",
                Manufacturer = "Epoch",
                RegionalConsoleNames = new Dictionary<string, string>
                {
                    { "US", "Super Cassette Vision" },
                    { "EU", "Yeno Super Cassette Vision" },
                    { "JP", "Super Cassette Vision" }
                },
                RomFileExtensions = new List<string> { ".bin", ".rom" }
            },
            new PlatformDefinition
            {
                Name = "Epoch Cassette Vision",
                Slug = "cassettevision",
                Manufacturer = "Epoch",
                RegionalConsoleNames = new Dictionary<string, string>
                {
                    { "US", "Cassette Vision" },
                    { "EU", "Cassette Vision" },
                    { "JP", "Cassette Vision" }
                },
                RomFileExtensions = new List<string> { ".bin", ".rom" }
            },
            new PlatformDefinition
            {
                Name = "Casio Loopy",
                Slug = "loopy",
                Manufacturer = "Casio",
                RegionalConsoleNames = new Dictionary<string, string>
                {
                    { "US", "Casio Loopy" },
                    { "EU", "Casio Loopy" },
                    { "JP", "Casio Loopy" }
                },
                RomFileExtensions = new List<string> { ".bin", ".rom" }
            },
            new PlatformDefinition
            {
                Name = "Casio PV-1000",
                Slug = "pv1000",
                Manufacturer = "Casio",
                RegionalConsoleNames = new Dictionary<string, string>
                {
                    { "US", "Casio PV-1000" },
                    { "EU", "Casio PV-1000" },
                    { "JP", "Casio PV-1000" }
                },
                RomFileExtensions = new List<string> { ".bin", ".rom" }
            },
            new PlatformDefinition
            {
                Name = "Funtech Super A'Can",
                Slug = "superacan",
                Manufacturer = "Funtech",
                RegionalConsoleNames = new Dictionary<string, string>
                {
                    { "US", "Super A'Can" },
                    { "EU", "Super A'Can" },
                    { "JP", "Super A'Can" }
                },
                RomFileExtensions = new List<string> { ".bin", ".rom" }
            },
            new PlatformDefinition
            {
                Name = "Interton VC 4000",
                Slug = "vc4000",
                Manufacturer = "Interton",
                RegionalConsoleNames = new Dictionary<string, string>
                {
                    { "US", "VC 4000" },
                    { "EU", "Interton VC 4000" },
                    { "JP", "VC 4000" }
                },
                RomFileExtensions = new List<string> { ".bin", ".rom" }
            },
            new PlatformDefinition
            {
                Name = "RCA Studio II",
                Slug = "studio2",
                Manufacturer = "RCA",
                RegionalConsoleNames = new Dictionary<string, string>
                {
                    { "US", "RCA Studio II" },
                    { "EU", "RCA Studio II" },
                    { "JP", "RCA Studio II" }
                },
                RomFileExtensions = new List<string> { ".st2", ".bin", ".rom" }
            },
            new PlatformDefinition
            {
                Name = "Amstrad GX4000",
                Slug = "gx4000",
                Manufacturer = "Amstrad",
                RegionalConsoleNames = new Dictionary<string, string>
                {
                    { "US", "Amstrad GX4000" },
                    { "EU", "Amstrad GX4000" },
                    { "JP", "Amstrad GX4000" }
                },
                RomFileExtensions = new List<string> { ".cpr", ".bin" }
            },
            new PlatformDefinition
            {
                Name = "Philips Videopac+ G7400",
                Slug = "videopacplus",
                Manufacturer = "Philips",
                RegionalConsoleNames = new Dictionary<string, string>
                {
                    { "US", "Videopac+" },
                    { "EU", "Philips Videopac+" },
                    { "JP", "Videopac+" }
                },
                RomFileExtensions = new List<string> { ".bin", ".o2" }
            },
            new PlatformDefinition
            {
                Name = "VTech CreatiVision",
                Slug = "creativision",
                Manufacturer = "VTech",
                RegionalConsoleNames = new Dictionary<string, string>
                {
                    { "US", "CreatiVision" },
                    { "EU", "VTech CreatiVision" },
                    { "JP", "CreatiVision" }
                },
                RomFileExtensions = new List<string> { ".rom", ".bin" }
            },
            new PlatformDefinition
            {
                Name = "VTech V.Smile",
                Slug = "vsmile",
                Manufacturer = "VTech",
                RegionalConsoleNames = new Dictionary<string, string>
                {
                    { "US", "V.Smile" },
                    { "EU", "V.Smile" },
                    { "JP", "V.Smile" }
                },
                RomFileExtensions = new List<string> { ".bin", ".rom" }
            },
            new PlatformDefinition
            {
                Name = "Zeebo",
                Slug = "zeebo",
                Manufacturer = "Tectoy / Qualcomm",
                RegionalConsoleNames = new Dictionary<string, string>
                {
                    { "US", "Zeebo" },
                    { "EU", "Zeebo" },
                    { "JP", "Zeebo" }
                },
                RomFileExtensions = new List<string> { ".bin" }
            },
            new PlatformDefinition
            {
                Name = "Konami Picno",
                Slug = "picno",
                Manufacturer = "Konami",
                RegionalConsoleNames = new Dictionary<string, string>
                {
                    { "US", "Konami Picno" },
                    { "EU", "Konami Picno" },
                    { "JP", "Konami Picno" }
                },
                RomFileExtensions = new List<string> { ".bin", ".rom" }
            },
            new PlatformDefinition
            {
                Name = "Microsoft Xbox 360 Digital",
                Slug = "xbox360digital",
                Manufacturer = "Microsoft",
                RegionalConsoleNames = new Dictionary<string, string>
                {
                    { "US", "Xbox 360 Digital" },
                    { "EU", "Xbox 360 Digital" },
                    { "JP", "Xbox 360 Digital" }
                },
                RomFileExtensions = new List<string> { ".xex", ".god", ".iso" }
            },
            new PlatformDefinition
            {
                Name = "Sony PlayStation 3 PSN",
                Slug = "ps3psn",
                Manufacturer = "Sony",
                RegionalConsoleNames = new Dictionary<string, string>
                {
                    { "US", "PS3 PSN" },
                    { "EU", "PS3 PSN" },
                    { "JP", "PS3 PSN" }
                },
                RomFileExtensions = new List<string> { ".pkg", ".rap", ".edat", ".iso" }
            },
            new PlatformDefinition
            {
                Name = "Sony PlayStation Portable PSN",
                Slug = "psppsn",
                Manufacturer = "Sony",
                RegionalConsoleNames = new Dictionary<string, string>
                {
                    { "US", "PSP PSN" },
                    { "EU", "PSP PSN" },
                    { "JP", "PSP PSN" }
                },
                RomFileExtensions = new List<string> { ".pkg", ".pbp", ".iso", ".cso" }
            },
            new PlatformDefinition
            {
                Name = "Watara Supervision",
                Slug = "supervision",
                Manufacturer = "Watara",
                RegionalConsoleNames = new Dictionary<string, string>
                {
                    { "US", "Supervision" },
                    { "EU", "Watara Supervision" },
                    { "JP", "Supervision" }
                },
                RomFileExtensions = new List<string> { ".sv", ".bin" }
            },
            new PlatformDefinition
            {
                Name = "Tiger Game.com",
                Slug = "gamecom",
                Manufacturer = "Tiger Electronics",
                RegionalConsoleNames = new Dictionary<string, string>
                {
                    { "US", "Game.com" },
                    { "EU", "Game.com" },
                    { "JP", "Game.com" }
                },
                RomFileExtensions = new List<string> { ".tgc", ".bin" }
            },
            new PlatformDefinition
            {
                Name = "Entex Adventure Vision",
                Slug = "adventurevision",
                Manufacturer = "Entex",
                RegionalConsoleNames = new Dictionary<string, string>
                {
                    { "US", "Adventure Vision" },
                    { "EU", "Adventure Vision" },
                    { "JP", "Adventure Vision" }
                },
                RomFileExtensions = new List<string> { ".bin", ".rom" }
            },
            new PlatformDefinition
            {
                Name = "Hartung Game Master",
                Slug = "gamemaster",
                Manufacturer = "Hartung",
                RegionalConsoleNames = new Dictionary<string, string>
                {
                    { "US", "Game Master" },
                    { "EU", "Hartung Game Master" },
                    { "JP", "Game Master" }
                },
                RomFileExtensions = new List<string> { ".bin", ".rom" }
            },
            new PlatformDefinition
            {
                Name = "GamePark GP32",
                Slug = "gp32",
                Manufacturer = "GamePark",
                RegionalConsoleNames = new Dictionary<string, string>
                {
                    { "US", "GP32" },
                    { "EU", "GP32" },
                    { "JP", "GP32" }
                },
                RomFileExtensions = new List<string> { ".smc", ".fxe", ".gxb", ".bin" }
            },
            new PlatformDefinition
            {
                Name = "Arduboy",
                Slug = "arduboy",
                Manufacturer = "Arduboy Inc.",
                RegionalConsoleNames = new Dictionary<string, string>
                {
                    { "US", "Arduboy" },
                    { "EU", "Arduboy" },
                    { "JP", "Arduboy" }
                },
                RomFileExtensions = new List<string> { ".hex", ".arduboy" }
            },
            new PlatformDefinition
            {
                Name = "PICO-8",
                Slug = "pico8",
                Manufacturer = "Lexaloffle Games",
                RegionalConsoleNames = new Dictionary<string, string>
                {
                    { "US", "PICO-8" },
                    { "EU", "PICO-8" },
                    { "JP", "PICO-8" }
                },
                RomFileExtensions = new List<string> { ".p8", ".p8.png" }
            },
            new PlatformDefinition
            {
                Name = "TIC-80",
                Slug = "tic80",
                Manufacturer = "Nesbox",
                RegionalConsoleNames = new Dictionary<string, string>
                {
                    { "US", "TIC-80" },
                    { "EU", "TIC-80" },
                    { "JP", "TIC-80" }
                },
                RomFileExtensions = new List<string> { ".tic" }
            },
            new PlatformDefinition
            {
                Name = "Uzebox",
                Slug = "uzebox",
                Manufacturer = "Belogic",
                RegionalConsoleNames = new Dictionary<string, string>
                {
                    { "US", "Uzebox" },
                    { "EU", "Uzebox" },
                    { "JP", "Uzebox" }
                },
                RomFileExtensions = new List<string> { ".uze" }
            },
            new PlatformDefinition
            {
                Name = "WASM-4",
                Slug = "wasm4",
                Manufacturer = "WASM-4 Community",
                RegionalConsoleNames = new Dictionary<string, string>
                {
                    { "US", "WASM-4" },
                    { "EU", "WASM-4" },
                    { "JP", "WASM-4" }
                },
                RomFileExtensions = new List<string> { ".wasm" }
            },
            new PlatformDefinition
            {
                Name = "Nintendo Game & Watch",
                Slug = "gameandwatch",
                Manufacturer = "Nintendo",
                RegionalConsoleNames = new Dictionary<string, string>
                {
                    { "US", "Game & Watch" },
                    { "EU", "Game & Watch" },
                    { "JP", "Game & Watch" }
                },
                RomFileExtensions = new List<string> { ".mgw", ".gnw" }
            },
            new PlatformDefinition
            {
                Name = "LeapFrog Leapster",
                Slug = "leapster",
                Manufacturer = "LeapFrog",
                RegionalConsoleNames = new Dictionary<string, string>
                {
                    { "US", "Leapster" },
                    { "EU", "Leapster" },
                    { "JP", "Leapster" }
                },
                RomFileExtensions = new List<string> { ".bin", ".rom" }
            },
            new PlatformDefinition
            {
                Name = "Benesse Pocket Challenge V2",
                Slug = "pocketchallengev2",
                Manufacturer = "Benesse",
                RegionalConsoleNames = new Dictionary<string, string>
                {
                    { "US", "Pocket Challenge V2" },
                    { "EU", "Pocket Challenge V2" },
                    { "JP", "Pocket Challenge V2" }
                },
                RomFileExtensions = new List<string> { ".pc2", ".ws", ".bin" }
            },
            new PlatformDefinition
            {
                Name = "Bandai Sufami Turbo",
                Slug = "sufamiturbo",
                Manufacturer = "Bandai",
                RegionalConsoleNames = new Dictionary<string, string>
                {
                    { "US", "Sufami Turbo" },
                    { "EU", "Sufami Turbo" },
                    { "JP", "Sufami Turbo" }
                },
                RomFileExtensions = new List<string> { ".st", ".sfc", ".smc" }
            },
            new PlatformDefinition
            {
                Name = "Nintendo e-Reader",
                Slug = "ereader",
                Manufacturer = "Nintendo",
                RegionalConsoleNames = new Dictionary<string, string>
                {
                    { "US", "e-Reader" },
                    { "EU", "e-Reader" },
                    { "JP", "Card e-Reader" }
                },
                RomFileExtensions = new List<string> { ".raw", ".bin", ".gba" }
            }
        };
    }
}
