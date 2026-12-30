using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Controllarr.Common.EnvironmentInfo;
using Controllarr.Common.Extensions;
using Controllarr.Core.MediaFiles;
using Controllarr.Core.Platforms;
using NLog;

namespace Controllarr.Core.Games.Launcher
{
    public partial class GameLauncherService : IGameLauncherService
    {
        private const string DefaultStableEmulatorJsDataPath = "https://cdn.emulatorjs.org/stable/data/";
        private const string DefaultNightlyEmulatorJsDataPath = "https://cdn.emulatorjs.org/nightly/data/";

        private static readonly Logger StaticLogger = LogManager.GetCurrentClassLogger();

        private static readonly HashSet<string> EmulatorJsDirectCores = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "fceumm", "nestopia", "snes9x", "bsnes", "gambatte", "mgba", "beetle_vb",
            "melonds", "desmume", "desmume2015", "a5200", "mame2003", "mame2003_plus",
            "fbneo", "fbalpha2012_cps1", "fbalpha2012_cps2", "pcsx_rearmed", "mednafen_psx_hw",
            "virtualjaguar", "handy", "yabause", "genesis_plus_gx", "genesis_plus_gx_wide",
            "mupen64plus_next", "parallel_n64", "opera", "prosystem", "stella2014", "picodrive",
            "smsplus", "puae", "gearcoleco", "mednafen_pce", "mednafen_pcfx", "mednafen_ngp",
            "mednafen_wswan", "same_cdi", "ppsspp", "azahar", "freeintv", "cap32", "crocods"
        };

        private static readonly HashSet<string> EmulatorJsNightlyOnlyCores = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "azahar", "freeintv", "bsnes", "genesis_plus_gx_wide", "intv", "3ds"
        };

        private static readonly HashSet<string> EmulatorJsThreadedCores = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "ppsspp", "psp", "azahar", "3ds", "dosbox_pure", "dos"
        };

        private static readonly HashSet<string> EmulatorJsWebGl2Cores = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "ppsspp", "psp", "azahar", "3ds"
        };

        private sealed class PlatformCoreDef
        {
            public string PlatformKey { get; set; }
            public string PlatformName { get; set; }
            public string[] Aliases { get; set; }
            public string DefaultCore { get; set; }
            public string[] AvailableCores { get; set; }
            public bool SupportsWasm { get; set; }
            public bool RequiresThreads { get; set; }
            public bool RequiresWebGL2 { get; set; }
            public bool RequiresNightlyCdn { get; set; }
            public string WasmUnsupportedReason { get; set; } = string.Empty;
            public string EmulatorJsCore { get; set; }
        }

        private static readonly List<PlatformCoreDef> PlatformDefs = new List<PlatformCoreDef>
        {
            new PlatformCoreDef
            {
                PlatformKey = "NES",
                PlatformName = "Nintendo Entertainment System / Famicom",
                Aliases = new[] { "NES", "Nintendo Entertainment System", "Nintendo - Nintendo Entertainment System", "Famicom", "Famicom Disk System", "Nintendo - Family Computer Disk System", "Family Computer Disk System", "fds" },
                DefaultCore = "nestopia",
                AvailableCores = new[] { "nestopia", "fceumm", "mesen", "quicknes" },
                SupportsWasm = true,
                EmulatorJsCore = "nes"
            },
            new PlatformCoreDef
            {
                PlatformKey = "SNES",
                PlatformName = "Super Nintendo / Super Famicom",
                Aliases = new[] { "SNES", "Super Nintendo Entertainment System", "Nintendo - Super Nintendo Entertainment System", "Super Nintendo", "Super Famicom", "sfc", "Satellaview", "satellaview", "Bandai Sufami Turbo", "Sufami Turbo", "Bandai - Sufami Turbo", "sufamiturbo" },
                DefaultCore = "snes9x",
                AvailableCores = new[] { "snes9x", "snes9x2010", "bsnes", "mesen-s" },
                SupportsWasm = true,
                EmulatorJsCore = "snes"
            },
            new PlatformCoreDef
            {
                PlatformKey = "Game Boy",
                PlatformName = "Nintendo Game Boy",
                Aliases = new[] { "Game Boy", "GB", "Nintendo Game Boy", "Nintendo - Game Boy", "gameboy" },
                DefaultCore = "sameboy",
                AvailableCores = new[] { "sameboy", "gambatte", "mgba", "gearboy" },
                SupportsWasm = true,
                EmulatorJsCore = "gb"
            },
            new PlatformCoreDef
            {
                PlatformKey = "Game Boy Color",
                PlatformName = "Nintendo Game Boy Color",
                Aliases = new[] { "Game Boy Color", "GBC", "Nintendo Game Boy Color", "Nintendo - Game Boy Color", "gameboy color" },
                DefaultCore = "sameboy",
                AvailableCores = new[] { "sameboy", "gambatte", "mgba", "gearboy" },
                SupportsWasm = true,
                EmulatorJsCore = "gb"
            },
            new PlatformCoreDef
            {
                PlatformKey = "Game Boy Advance",
                PlatformName = "Nintendo Game Boy Advance",
                Aliases = new[] { "Game Boy Advance", "GBA", "Nintendo Game Boy Advance", "Nintendo - Game Boy Advance", "gameboy advance" },
                DefaultCore = "mgba",
                AvailableCores = new[] { "mgba", "vba_next", "gpsp", "beetle_gba" },
                SupportsWasm = true,
                EmulatorJsCore = "gba"
            },
            new PlatformCoreDef
            {
                PlatformKey = "Virtual Boy",
                PlatformName = "Nintendo Virtual Boy",
                Aliases = new[] { "Virtual Boy", "VB", "Nintendo Virtual Boy", "Nintendo - Virtual Boy" },
                DefaultCore = "beetle_vb",
                AvailableCores = new[] { "beetle_vb", "mednafen_vb" },
                SupportsWasm = true,
                EmulatorJsCore = "vb"
            },
            new PlatformCoreDef
            {
                PlatformKey = "Nintendo 64DD",
                PlatformName = "Nintendo 64DD",
                Aliases = new[] { "Nintendo 64DD", "Nintendo - Nintendo 64DD", "64DD", "64dd" },
                DefaultCore = "parallel_n64",
                AvailableCores = new[] { "parallel_n64", "mupen64plus_next" },
                SupportsWasm = true,
                EmulatorJsCore = "parallel_n64"
            },
            new PlatformCoreDef
            {
                PlatformKey = "Nintendo 64",
                PlatformName = "Nintendo 64",
                Aliases = new[] { "Nintendo 64", "N64", "Nintendo - Nintendo 64" },
                DefaultCore = "mupen64plus_next",
                AvailableCores = new[] { "mupen64plus_next", "parallel_n64" },
                SupportsWasm = true,
                EmulatorJsCore = "n64"
            },
            new PlatformCoreDef
            {
                PlatformKey = "Nintendo DSiWare",
                PlatformName = "Nintendo DSi Shop / DSiWare",
                Aliases = new[] { "Nintendo DSi Shop", "Nintendo DSiWare", "Nintendo - Nintendo DSi", "DSiWare", "dsiware" },
                DefaultCore = "melonds",
                AvailableCores = new[] { "melonds", "desmume" },
                SupportsWasm = true,
                EmulatorJsCore = "nds"
            },
            new PlatformCoreDef
            {
                PlatformKey = "Nintendo DS",
                PlatformName = "Nintendo DS",
                Aliases = new[] { "Nintendo DS", "NDS", "Nintendo - Nintendo DS" },
                DefaultCore = "melonds",
                AvailableCores = new[] { "melonds", "desmume", "desmume2015" },
                SupportsWasm = true,
                EmulatorJsCore = "nds"
            },
            new PlatformCoreDef
            {
                PlatformKey = "Genesis",
                PlatformName = "Sega Genesis / Mega Drive",
                Aliases = new[] { "Genesis", "Sega Genesis", "Sega - Mega Drive - Genesis", "Mega Drive", "Sega Mega Drive", "md" },
                DefaultCore = "genesis_plus_gx",
                AvailableCores = new[] { "genesis_plus_gx", "genesis_plus_gx_wide", "picodrive", "blastem" },
                SupportsWasm = true,
                EmulatorJsCore = "segaMD"
            },
            new PlatformCoreDef
            {
                PlatformKey = "Master System",
                PlatformName = "Sega Master System",
                Aliases = new[] { "Master System", "Sega Master System", "Sega - Master System - Mark III", "SMS" },
                DefaultCore = "genesis_plus_gx",
                AvailableCores = new[] { "genesis_plus_gx", "smsplus", "genesis_plus_gx_wide", "picodrive", "gearsystem" },
                SupportsWasm = true,
                EmulatorJsCore = "segaMS"
            },
            new PlatformCoreDef
            {
                PlatformKey = "Game Gear",
                PlatformName = "Sega Game Gear",
                Aliases = new[] { "Game Gear", "Sega Game Gear", "Sega - Game Gear", "GG" },
                DefaultCore = "genesis_plus_gx",
                AvailableCores = new[] { "genesis_plus_gx", "genesis_plus_gx_wide", "gearsystem", "picodrive" },
                SupportsWasm = true,
                EmulatorJsCore = "segaGG"
            },
            new PlatformCoreDef
            {
                PlatformKey = "Sega CD",
                PlatformName = "Sega CD / Mega-CD",
                Aliases = new[] { "Sega CD", "Mega-CD", "Sega - Mega-CD - Sega CD", "segacd" },
                DefaultCore = "genesis_plus_gx",
                AvailableCores = new[] { "genesis_plus_gx", "genesis_plus_gx_wide", "picodrive" },
                SupportsWasm = true,
                EmulatorJsCore = "segaCD"
            },
            new PlatformCoreDef
            {
                PlatformKey = "Sega 32X",
                PlatformName = "Sega 32X",
                Aliases = new[] { "Sega 32X", "32X", "Sega - 32X", "sega32x" },
                DefaultCore = "picodrive",
                AvailableCores = new[] { "picodrive" },
                SupportsWasm = true,
                EmulatorJsCore = "sega32x"
            },
            new PlatformCoreDef
            {
                PlatformKey = "Sega Saturn",
                PlatformName = "Sega Saturn",
                Aliases = new[] { "Sega Saturn", "Saturn", "Sega - Saturn", "saturn" },
                DefaultCore = "yabause",
                AvailableCores = new[] { "yabause", "beetle_saturn", "kronos" },
                SupportsWasm = true,
                EmulatorJsCore = "segaSaturn"
            },
            new PlatformCoreDef
            {
                PlatformKey = "SG-1000",
                PlatformName = "Sega SG-1000",
                Aliases = new[] { "SG-1000", "Sega SG-1000", "Sega - SG-1000", "sg1000" },
                DefaultCore = "genesis_plus_gx",
                AvailableCores = new[] { "genesis_plus_gx", "gearsystem", "bluemsx" },
                SupportsWasm = true,
                EmulatorJsCore = "genesis_plus_gx"
            },
            new PlatformCoreDef
            {
                PlatformKey = "Sega Pico",
                PlatformName = "Sega Pico / Advanced Pico Beena",
                Aliases = new[] { "Sega Pico", "Sega - Pico", "pico", "Sega Advanced Pico Beena", "beena" },
                DefaultCore = "picodrive",
                AvailableCores = new[] { "picodrive", "genesis_plus_gx" },
                SupportsWasm = false,
                WasmUnsupportedReason = "Sega Pico requires specialized stylus and storyware page controls not exposed by the browser Web Player. Launch in Desktop RetroArch using the picodrive or genesis_plus_gx core.",
                EmulatorJsCore = "pico"
            },
            new PlatformCoreDef
            {
                PlatformKey = "PlayStation 3",
                PlatformName = "Sony PlayStation 3 (PS3)",
                Aliases = new[] { "PlayStation 3", "Sony PlayStation 3", "Sony - PlayStation 3", "PlayStation 3 PSN", "Sony PlayStation 3 PSN", "Sony - PlayStation 3 (PSN)", "PS3", "ps3", "ps3psn" },
                DefaultCore = "rpcs3",
                AvailableCores = new[] { "rpcs3" },
                SupportsWasm = false,
                EmulatorJsCore = "ps3"
            },
            new PlatformCoreDef
            {
                PlatformKey = "PlayStation Vita",
                PlatformName = "Sony PlayStation Vita",
                Aliases = new[] { "PlayStation Vita", "Sony PlayStation Vita", "Sony - PlayStation Vita", "PS Vita", "psvita" },
                DefaultCore = "vita3k",
                AvailableCores = new[] { "vita3k" },
                SupportsWasm = false,
                EmulatorJsCore = "psvita"
            },
            new PlatformCoreDef
            {
                PlatformKey = "PlayStation",
                PlatformName = "Sony PlayStation (PS1)",
                Aliases = new[] { "PlayStation", "Sony PlayStation", "Sony - PlayStation", "PS1", "PSX", "psx" },
                DefaultCore = "mednafen_psx_hw",
                AvailableCores = new[] { "mednafen_psx_hw", "pcsx_rearmed", "swanstation", "mednafen_psx" },
                SupportsWasm = true,
                EmulatorJsCore = "psx"
            },
            new PlatformCoreDef
            {
                PlatformKey = "PSP",
                PlatformName = "Sony PlayStation Portable (PSP)",
                Aliases = new[] { "PlayStation Portable", "Sony PlayStation Portable", "Sony - PlayStation Portable", "PlayStation Portable PSN", "Sony PlayStation Portable PSN", "Sony - PlayStation Portable (PSN)", "PSP", "psp", "psppsn" },
                DefaultCore = "ppsspp",
                AvailableCores = new[] { "ppsspp" },
                SupportsWasm = true,
                RequiresThreads = true,
                RequiresWebGL2 = true,
                WasmUnsupportedReason = string.Empty,
                EmulatorJsCore = "psp"
            },
            new PlatformCoreDef
            {
                PlatformKey = "TurboGrafx-16",
                PlatformName = "NEC TurboGrafx-16 / PC Engine",
                Aliases = new[] { "TurboGrafx-16", "PC Engine", "NEC - PC Engine - TurboGrafx 16", "TurboGrafx-CD", "SuperGrafx", "PC Engine SuperGrafx", "NEC PC Engine SuperGrafx", "NEC - PC Engine SuperGrafx", "PCE", "tg16", "tgcd", "pce", "supergrafx" },
                DefaultCore = "mednafen_pce_fast",
                AvailableCores = new[] { "mednafen_pce_fast", "mednafen_supergrafx" },
                SupportsWasm = true,
                EmulatorJsCore = "pce"
            },
            new PlatformCoreDef
            {
                PlatformKey = "Neo Geo CD",
                PlatformName = "SNK Neo Geo CD",
                Aliases = new[] { "Neo Geo CD", "SNK Neo Geo CD", "SNK - Neo Geo CD", "neogeocd", "neocd" },
                DefaultCore = "neocd",
                AvailableCores = new[] { "neocd", "fbneo" },
                SupportsWasm = false,
                WasmUnsupportedReason = "SNK Neo Geo CD is not supported by EmulatorJS's browser WebAssembly arcade (fbneo) core, which only loads arcade .zip/.7z sets and does not include the neocd core. Launch in Desktop RetroArch using the neocd core with .chd or .cue/.bin disc images and neocd_z.rom / 000-lo.lo BIOS files.",
                EmulatorJsCore = "neocd"
            },
            new PlatformCoreDef
            {
                PlatformKey = "Neo Geo",
                PlatformName = "SNK Neo Geo",
                Aliases = new[] { "Neo Geo", "Neo Geo AES", "Neo Geo MVS", "SNK - Neo Geo", "neogeo" },
                DefaultCore = "fbneo",
                AvailableCores = new[] { "fbneo", "mame2003_plus" },
                SupportsWasm = true,
                EmulatorJsCore = "arcade"
            },
            new PlatformCoreDef
            {
                PlatformKey = "Neo Geo Pocket",
                PlatformName = "SNK Neo Geo Pocket Color",
                Aliases = new[] { "Neo Geo Pocket Color", "Neo Geo Pocket", "SNK - Neo Geo Pocket Color", "ngpc", "ngp" },
                DefaultCore = "mednafen_ngp",
                AvailableCores = new[] { "mednafen_ngp", "race" },
                SupportsWasm = true,
                EmulatorJsCore = "ngp"
            },
            new PlatformCoreDef
            {
                PlatformKey = "WonderSwan",
                PlatformName = "Bandai WonderSwan / Color",
                Aliases = new[] { "WonderSwan Color", "WonderSwan", "Bandai - WonderSwan Color", "Bandai - WonderSwan", "Pocket Challenge V2", "Benesse Pocket Challenge V2", "Benesse - Pocket Challenge V2", "wonderswan", "wsc", "ws", "pocketchallengev2" },
                DefaultCore = "mednafen_wswan",
                AvailableCores = new[] { "mednafen_wswan" },
                SupportsWasm = true,
                EmulatorJsCore = "ws"
            },
            new PlatformCoreDef
            {
                PlatformKey = "Atari 2600",
                PlatformName = "Atari 2600",
                Aliases = new[] { "Atari 2600", "Atari - 2600", "atari2600" },
                DefaultCore = "stella",
                AvailableCores = new[] { "stella", "stella2014" },
                SupportsWasm = true,
                EmulatorJsCore = "atari2600"
            },
            new PlatformCoreDef
            {
                PlatformKey = "Atari 7800",
                PlatformName = "Atari 7800",
                Aliases = new[] { "Atari 7800", "Atari - 7800", "atari7800" },
                DefaultCore = "prosystem",
                AvailableCores = new[] { "prosystem" },
                SupportsWasm = true,
                EmulatorJsCore = "atari7800"
            },
            new PlatformCoreDef
            {
                PlatformKey = "Atari Lynx",
                PlatformName = "Atari Lynx",
                Aliases = new[] { "Atari Lynx", "Atari - Lynx", "lynx" },
                DefaultCore = "handy",
                AvailableCores = new[] { "handy", "mednafen_lynx" },
                SupportsWasm = true,
                EmulatorJsCore = "lynx"
            },
            new PlatformCoreDef
            {
                PlatformKey = "Atari Jaguar CD",
                PlatformName = "Atari Jaguar CD",
                Aliases = new[] { "Atari Jaguar CD", "Atari - Jaguar CD", "Jaguar CD", "jaguarcd", "jagcd" },
                DefaultCore = "virtualjaguar",
                AvailableCores = new[] { "virtualjaguar" },
                SupportsWasm = false,
                WasmUnsupportedReason = "Atari Jaguar CD is not supported by EmulatorJS's current browser WebAssembly virtualjaguar core (which only runs Atari Jaguar cartridge ROMs). Launch in Desktop RetroArch using the upstream virtualjaguar v3+ core or standalone BigPEmu with .cue/.bin, .cdi, or multi-session .chd disc images (bare .iso is not supported).",
                EmulatorJsCore = "jaguarcd"
            },
            new PlatformCoreDef
            {
                PlatformKey = "Atari Jaguar",
                PlatformName = "Atari Jaguar",
                Aliases = new[] { "Atari Jaguar", "Atari - Jaguar", "jaguar" },
                DefaultCore = "virtualjaguar",
                AvailableCores = new[] { "virtualjaguar" },
                SupportsWasm = true,
                EmulatorJsCore = "jaguar"
            },
            new PlatformCoreDef
            {
                PlatformKey = "Atari 5200",
                PlatformName = "Atari 5200",
                Aliases = new[] { "Atari 5200", "Atari - 5200", "atari5200", "5200" },
                DefaultCore = "a5200",
                AvailableCores = new[] { "a5200", "atari800" },
                SupportsWasm = true,
                EmulatorJsCore = "atari5200"
            },
            new PlatformCoreDef
            {
                PlatformKey = "ColecoVision",
                PlatformName = "ColecoVision",
                Aliases = new[] { "ColecoVision", "Coleco - ColecoVision", "coleco", "colecovision" },
                DefaultCore = "gearcoleco",
                AvailableCores = new[] { "gearcoleco", "bluemsx" },
                SupportsWasm = true,
                EmulatorJsCore = "coleco"
            },
            new PlatformCoreDef
            {
                PlatformKey = "3DO",
                PlatformName = "3DO Interactive Multiplayer",
                Aliases = new[] { "3DO", "3DO Interactive Multiplayer", "The 3DO Company - 3DO", "3do" },
                DefaultCore = "opera",
                AvailableCores = new[] { "opera" },
                SupportsWasm = true,
                EmulatorJsCore = "3do"
            },
            new PlatformCoreDef
            {
                PlatformKey = "Intellivision",
                PlatformName = "Mattel Intellivision",
                Aliases = new[] { "Intellivision", "Mattel Intellivision", "Mattel - Intellivision", "intellivision" },
                DefaultCore = "freeintv",
                AvailableCores = new[] { "freeintv" },
                SupportsWasm = true,
                RequiresNightlyCdn = true,
                WasmUnsupportedReason = string.Empty,
                EmulatorJsCore = "intv"
            },
            new PlatformCoreDef
            {
                PlatformKey = "Vectrex",
                PlatformName = "GCE Vectrex",
                Aliases = new[] { "Vectrex", "GCE Vectrex", "GCE - Vectrex", "vectrex" },
                DefaultCore = "vecx",
                AvailableCores = new[] { "vecx" },
                SupportsWasm = false,
                EmulatorJsCore = "vectrex"
            },
            new PlatformCoreDef
            {
                PlatformKey = "PC-FX",
                PlatformName = "NEC PC-FX",
                Aliases = new[] { "PC-FX", "NEC PC-FX", "NEC - PC-FX", "pcfx" },
                DefaultCore = "mednafen_pcfx",
                AvailableCores = new[] { "mednafen_pcfx" },
                SupportsWasm = true,
                EmulatorJsCore = "pcfx"
            },
            new PlatformCoreDef
            {
                PlatformKey = "Pokemon Mini",
                PlatformName = "Nintendo Pokemon Mini",
                Aliases = new[] { "Pokemon Mini", "Nintendo Pokemon Mini", "Nintendo - Pokemon Mini", "pokemonmini", "pokemini" },
                DefaultCore = "pokemini",
                AvailableCores = new[] { "pokemini" },
                SupportsWasm = false,
                EmulatorJsCore = "pokemini"
            },
            new PlatformCoreDef
            {
                PlatformKey = "Odyssey 2",
                PlatformName = "Magnavox Odyssey 2 / Videopac+",
                Aliases = new[] { "Odyssey 2", "Magnavox Odyssey 2", "Magnavox - Odyssey2", "odyssey2", "videopac", "Philips Videopac+ G7400", "Videopac+", "videopacplus" },
                DefaultCore = "o2em",
                AvailableCores = new[] { "o2em" },
                SupportsWasm = false,
                EmulatorJsCore = "odyssey2"
            },
            new PlatformCoreDef
            {
                PlatformKey = "Channel F",
                PlatformName = "Fairchild Channel F",
                Aliases = new[] { "Channel F", "Fairchild Channel F", "Fairchild - Channel F", "channelf" },
                DefaultCore = "freechaf",
                AvailableCores = new[] { "freechaf" },
                SupportsWasm = false,
                EmulatorJsCore = "channelf"
            },
            new PlatformCoreDef
            {
                PlatformKey = "CD-i",
                PlatformName = "Philips CD-i",
                Aliases = new[] { "CD-i", "Philips CD-i", "Philips - CD-i", "cdi" },
                DefaultCore = "same_cdi",
                AvailableCores = new[] { "same_cdi" },
                SupportsWasm = true,
                EmulatorJsCore = "same_cdi"
            },
            new PlatformCoreDef
            {
                PlatformKey = "Dreamcast",
                PlatformName = "Sega Dreamcast",
                Aliases = new[] { "Dreamcast", "Sega Dreamcast", "Sega - Dreamcast", "dreamcast", "dc" },
                DefaultCore = "flycast",
                AvailableCores = new[] { "flycast" },
                SupportsWasm = false,
                EmulatorJsCore = "dreamcast"
            },
            new PlatformCoreDef
            {
                PlatformKey = "PlayStation 2",
                PlatformName = "Sony PlayStation 2 (PS2)",
                Aliases = new[] { "PlayStation 2", "Sony PlayStation 2", "Sony - PlayStation 2", "PS2", "ps2" },
                DefaultCore = "pcsx2",
                AvailableCores = new[] { "pcsx2", "play" },
                SupportsWasm = false,
                EmulatorJsCore = "ps2"
            },
            new PlatformCoreDef
            {
                PlatformKey = "GameCube",
                PlatformName = "Nintendo GameCube / Wii",
                Aliases = new[] { "GameCube", "Nintendo GameCube", "Wii", "Nintendo Wii", "Nintendo WiiWare", "WiiWare", "wiiware", "Nintendo Wii Virtual Console", "Wii VC", "wiivc", "gamecube", "ngc", "wii" },
                DefaultCore = "dolphin",
                AvailableCores = new[] { "dolphin" },
                SupportsWasm = false,
                WasmUnsupportedReason = "Nintendo GameCube and Wii (Dolphin) are listed as unavailable in EmulatorJS due to browser performance limits. Launch in Desktop RetroArch using the dolphin core or standalone Dolphin.",
                EmulatorJsCore = "dolphin"
            },
            new PlatformCoreDef
            {
                PlatformKey = "Wii U",
                PlatformName = "Nintendo Wii U",
                Aliases = new[] { "Wii U", "Nintendo Wii U", "Nintendo - Wii U", "Nintendo Wii U eShop", "Wii U eShop", "wiiueshop", "Nintendo Wii U Virtual Console", "Wii U VC", "wiiuvc", "wiiu" },
                DefaultCore = "cemu",
                AvailableCores = new[] { "cemu" },
                SupportsWasm = false,
                EmulatorJsCore = "wiiu"
            },
            new PlatformCoreDef
            {
                PlatformKey = "Nintendo 3DS",
                PlatformName = "Nintendo 3DS",
                Aliases = new[] { "Nintendo 3DS", "Nintendo - Nintendo 3DS", "Nintendo 3DS eShop", "Nintendo 3DS Virtual Console", "3DS eShop", "3DS VC", "3dseshop", "3dsvc", "3DS", "3ds" },
                DefaultCore = "azahar",
                AvailableCores = new[] { "azahar", "citra" },
                SupportsWasm = true,
                RequiresThreads = true,
                RequiresWebGL2 = true,
                RequiresNightlyCdn = true,
                WasmUnsupportedReason = string.Empty,
                EmulatorJsCore = "3ds"
            },
            new PlatformCoreDef
            {
                PlatformKey = "Nintendo Switch",
                PlatformName = "Nintendo Switch",
                Aliases = new[] { "Nintendo Switch", "Nintendo - Nintendo Switch", "Nintendo Switch eShop", "Switch eShop", "switcheshop", "switch" },
                DefaultCore = "ryujinx",
                AvailableCores = new[] { "ryujinx" },
                SupportsWasm = false,
                EmulatorJsCore = "switch"
            },
            new PlatformCoreDef
            {
                PlatformKey = "Xbox",
                PlatformName = "Microsoft Xbox",
                Aliases = new[] { "Xbox", "Microsoft Xbox", "Microsoft - Xbox", "xbox" },
                DefaultCore = "xemu",
                AvailableCores = new[] { "xemu" },
                SupportsWasm = false,
                EmulatorJsCore = "xbox"
            },
            new PlatformCoreDef
            {
                PlatformKey = "Xbox 360",
                PlatformName = "Microsoft Xbox 360",
                Aliases = new[] { "Xbox 360", "Microsoft Xbox 360", "Microsoft - Xbox 360", "Xbox 360 Digital", "Microsoft Xbox 360 Digital", "xbox360", "xbox360digital" },
                DefaultCore = "xenia",
                AvailableCores = new[] { "xenia" },
                SupportsWasm = false,
                EmulatorJsCore = "xbox360"
            },
            new PlatformCoreDef
            {
                PlatformKey = "GamePark GP32",
                PlatformName = "GamePark GP32",
                Aliases = new[] { "GamePark GP32", "GamePark - GP32", "gp32" },
                DefaultCore = "mame",
                AvailableCores = new[] { "mame" },
                SupportsWasm = false,
                EmulatorJsCore = "gp32"
            },
            new PlatformCoreDef
            {
                PlatformKey = "Amiga CD32",
                PlatformName = "Commodore Amiga CD32",
                Aliases = new[] { "Amiga CD32", "Commodore Amiga CD32", "Commodore - Amiga CD32", "cd32" },
                DefaultCore = "puae",
                AvailableCores = new[] { "puae" },
                SupportsWasm = true,
                EmulatorJsCore = "amiga"
            },
            new PlatformCoreDef
            {
                PlatformKey = "Amstrad GX4000",
                PlatformName = "Amstrad GX4000",
                Aliases = new[] { "Amstrad GX4000", "Amstrad - GX4000", "GX4000", "gx4000" },
                DefaultCore = "cap32",
                AvailableCores = new[] { "cap32", "crocods" },
                SupportsWasm = true,
                EmulatorJsCore = "cap32"
            },
            new PlatformCoreDef
            {
                PlatformKey = "PICO-8",
                PlatformName = "PICO-8",
                Aliases = new[] { "PICO-8", "pico8" },
                DefaultCore = "fake08",
                AvailableCores = new[] { "fake08" },
                SupportsWasm = false,
                WasmUnsupportedReason = "PICO-8 (fake08) does not have a compiled EmulatorJS WebAssembly core. Launch in Desktop RetroArch using the fake08 core or standalone PICO-8.",
                EmulatorJsCore = "fake08"
            },
            new PlatformCoreDef
            {
                PlatformKey = "TIC-80",
                PlatformName = "TIC-80",
                Aliases = new[] { "TIC-80", "tic80" },
                DefaultCore = "tic80",
                AvailableCores = new[] { "tic80" },
                SupportsWasm = false,
                WasmUnsupportedReason = "TIC-80 does not have a compiled EmulatorJS WebAssembly core. Launch in Desktop RetroArch using the tic80 core or standalone TIC-80.",
                EmulatorJsCore = "tic80"
            },
            new PlatformCoreDef
            {
                PlatformKey = "WASM-4",
                PlatformName = "WASM-4",
                Aliases = new[] { "WASM-4", "wasm4" },
                DefaultCore = "wasm4",
                AvailableCores = new[] { "wasm4" },
                SupportsWasm = false,
                WasmUnsupportedReason = "WASM-4 does not have a compiled EmulatorJS WebAssembly core. Launch in Desktop RetroArch using the wasm4 core or standalone WASM-4.",
                EmulatorJsCore = "wasm4"
            },
            new PlatformCoreDef
            {
                PlatformKey = "Uzebox",
                PlatformName = "Uzebox",
                Aliases = new[] { "Uzebox", "uzebox" },
                DefaultCore = "uzem",
                AvailableCores = new[] { "uzem" },
                SupportsWasm = false,
                WasmUnsupportedReason = "Uzebox (uzem) does not have a compiled EmulatorJS WebAssembly core. Launch in Desktop RetroArch using the uzem core.",
                EmulatorJsCore = "uzem"
            },
            new PlatformCoreDef
            {
                PlatformKey = "Arduboy",
                PlatformName = "Arduboy",
                Aliases = new[] { "Arduboy", "arduboy" },
                DefaultCore = "arduous",
                AvailableCores = new[] { "arduous" },
                SupportsWasm = false,
                WasmUnsupportedReason = "Arduboy (arduous) does not have a compiled EmulatorJS WebAssembly core. Launch in Desktop RetroArch using the arduous core.",
                EmulatorJsCore = "arduous"
            },
            new PlatformCoreDef
            {
                PlatformKey = "Nintendo Game & Watch",
                PlatformName = "Nintendo Game & Watch",
                Aliases = new[] { "Nintendo Game & Watch", "Game & Watch", "Nintendo - Game & Watch", "gameandwatch" },
                DefaultCore = "gw",
                AvailableCores = new[] { "gw" },
                SupportsWasm = false,
                WasmUnsupportedReason = "Nintendo Game & Watch (gw) does not have a compiled EmulatorJS WebAssembly core. Launch in Desktop RetroArch using the gw core.",
                EmulatorJsCore = "gw"
            },
            new PlatformCoreDef
            {
                PlatformKey = "Watara Supervision",
                PlatformName = "Watara Supervision",
                Aliases = new[] { "Watara Supervision", "Watara - Supervision", "Supervision", "supervision" },
                DefaultCore = "potator",
                AvailableCores = new[] { "potator" },
                SupportsWasm = false,
                WasmUnsupportedReason = "Watara Supervision (potator) does not have a compiled EmulatorJS WebAssembly core. Launch in Desktop RetroArch using the potator core.",
                EmulatorJsCore = "potator"
            }
        };

        private static readonly string[] PreferredRomEntryExtensions = new[]
        {
            ".cue", ".gb", ".gbc", ".gba", ".nes", ".unf", ".fds", ".sfc", ".smc", ".bs", ".st",
            ".z64", ".n64", ".v64", ".ndd", ".nds", ".dsi", ".3ds", ".cci", ".cia", ".md", ".gen", ".smd", ".32x",
            ".sms", ".sg", ".gg", ".pce", ".sgx", ".vb", ".ws", ".wsc", ".pc2", ".ngp", ".ngc", ".lnx",
            ".a26", ".a52", ".a78", ".j64", ".jag", ".neo", ".col", ".cpr", ".int", ".ccd", ".iso", ".chd", ".pbp", ".cso", ".bin"
        };

        private readonly IAppFolderInfo _appFolderInfo;
        private readonly IPlatformService _seriesService;
        private readonly IGameService _episodeService;
        private readonly IMediaFileService _mediaFileService;
        private readonly Logger _logger;
        private readonly object _lock = new object();
        private LibretroLauncherConfig _inMemoryConfig;

        public GameLauncherService(
            IAppFolderInfo appFolderInfo = null,
            IPlatformService seriesService = null,
            IGameService episodeService = null,
            IMediaFileService mediaFileService = null,
            Logger logger = null)
        {
            _appFolderInfo = appFolderInfo;
            _seriesService = seriesService;
            _episodeService = episodeService;
            _mediaFileService = mediaFileService;
            _logger = logger;
        }

        public LibretroLauncherConfig GetConfig()
        {
            lock (_lock)
            {
                return LoadConfigInternal();
            }
        }

        public LibretroLauncherConfig SaveConfig(LibretroLauncherConfig config)
        {
            if (config == null)
            {
                throw new ArgumentNullException(nameof(config));
            }

            lock (_lock)
            {
                if (string.IsNullOrWhiteSpace(config.PreferredLaunchMode))
                {
                    config.PreferredLaunchMode = "web";
                }

                if (string.IsNullOrWhiteSpace(config.EmulatorJsDataPath))
                {
                    config.EmulatorJsDataPath = "https://cdn.emulatorjs.org/stable/data/";
                }

                if (string.IsNullOrWhiteSpace(config.DefaultShader))
                {
                    config.DefaultShader = "none";
                }

                if (string.IsNullOrWhiteSpace(config.SaveLocationMode) ||
                    (!string.Equals(config.SaveLocationMode, "alongside", StringComparison.OrdinalIgnoreCase) &&
                     !string.Equals(config.SaveLocationMode, "centralized", StringComparison.OrdinalIgnoreCase)))
                {
                    config.SaveLocationMode = "alongside";
                }
                else
                {
                    config.SaveLocationMode = config.SaveLocationMode.Trim().ToLowerInvariant();
                }

                config.SavesDirectory = config.SavesDirectory?.Trim() ?? string.Empty;

                config.CoreOverrides ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                _inMemoryConfig = config;
                SaveConfigInternal(config);
                return config;
            }
        }

        public List<LibretroPlatformCoreOption> GetPlatformCoreOptions()
        {
            var config = GetConfig();
            return PlatformDefs.Select(def =>
            {
                var selected = def.DefaultCore;
                if (config.CoreOverrides != null &&
                    config.CoreOverrides.TryGetValue(def.PlatformKey, out var customCore) &&
                    !string.IsNullOrWhiteSpace(customCore))
                {
                    selected = customCore;
                }

                return new LibretroPlatformCoreOption
                {
                    PlatformKey = def.PlatformKey,
                    PlatformName = def.PlatformName,
                    DefaultCore = def.DefaultCore,
                    SelectedCore = selected,
                    AvailableCores = def.AvailableCores.ToList(),
                    SupportsWebAssembly = def.SupportsWasm,
                    EmulatorJsCoreName = def.EmulatorJsCore
                };
            }).ToList();
        }

        public string ResolveLibretroCore(string platformFolder)
        {
            var def = MatchPlatformDef(platformFolder);
            if (def != null)
            {
                var config = GetConfig();
                if (config.CoreOverrides != null)
                {
                    if (config.CoreOverrides.TryGetValue(def.PlatformKey, out var overrideCore) &&
                        !string.IsNullOrWhiteSpace(overrideCore))
                    {
                        return overrideCore.Trim();
                    }

                    if (!string.IsNullOrWhiteSpace(platformFolder) &&
                        config.CoreOverrides.TryGetValue(platformFolder.Trim(), out var directOverride) &&
                        !string.IsNullOrWhiteSpace(directOverride))
                    {
                        return directOverride.Trim();
                    }
                }

                return def.DefaultCore;
            }

            return "retroarch_auto";
        }

        public GameLaunchDescriptor BuildLaunchDescriptor(int gameId, string platformFolder = "", string romPath = "", int romFileId = 0)
        {
            var config = GetConfig();
            var safePlatform = platformFolder?.Trim() ?? string.Empty;
            var safeRomPath = romPath?.Trim() ?? string.Empty;
            var gameTitle = string.Empty;
            var platformTitle = safePlatform;
            var platformId = 0;
            var resolvedGameId = gameId;
            var resolvedRomFileId = romFileId;
            Platform series = null;

            if (_episodeService != null && gameId > 0)
            {
                try
                {
                    Game episode = null;
                    try
                    {
                        episode = _episodeService.GetEpisode(gameId);
                    }
                    catch (Exception ex)
                    {
                        _logger?.Trace(ex, "Unable to load game {0} for launch descriptor", gameId);
                        episode = null;
                    }

                    if (episode == null && _seriesService != null)
                    {
                        try
                        {
                            var asSeries = _seriesService.GetSeries(gameId);
                            if (asSeries != null)
                            {
                                series = asSeries;
                                platformId = asSeries.Id;
                                platformTitle = asSeries.Title ?? string.Empty;
                                if (string.IsNullOrWhiteSpace(safePlatform))
                                {
                                    safePlatform = asSeries.Title ?? asSeries.TitleSlug ?? string.Empty;
                                }

                                var seriesEpisodes = _episodeService.GetEpisodeBySeries(asSeries.Id) ?? new List<Game>();
                                episode = seriesEpisodes.FirstOrDefault(e => e.RomFileId > 0) ?? seriesEpisodes.FirstOrDefault();
                                if (episode != null)
                                {
                                    resolvedGameId = episode.Id;
                                }
                            }
                        }
                        catch (Exception ex)
                        {
                            _logger?.Trace(ex, "Unable to resolve game by ROM file id {0}", romFileId);

                            // Ignore lookup fallback errors
                        }
                    }

                    if (episode != null)
                    {
                        gameTitle = episode.Title ?? string.Empty;
                        platformId = episode.PlatformId;
                        if (resolvedRomFileId <= 0 && episode.RomFileId > 0)
                        {
                            resolvedRomFileId = episode.RomFileId;
                        }

                        if (series == null && _seriesService != null && episode.PlatformId > 0)
                        {
                            try
                            {
                                series = _seriesService.GetSeries(episode.PlatformId);
                            }
                            catch (Exception ex)
                            {
                                _logger?.Trace(ex, "Unable to load platform {0} for launch descriptor", episode.PlatformId);
                                series = null;
                            }
                        }

                        if (series != null)
                        {
                            platformTitle = series.Title ?? string.Empty;
                            if (string.IsNullOrWhiteSpace(safePlatform))
                            {
                                safePlatform = series.Title ?? series.TitleSlug ?? string.Empty;
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    _logger?.Debug(ex, "Unable to hydrate game metadata for launch descriptor {0}", gameId);
                }
            }

            if (resolvedRomFileId > 0 && _mediaFileService != null)
            {
                var dbRomPath = ResolveRomFilePath(resolvedRomFileId, ref series, ref platformId, ref safePlatform, ref platformTitle);
                if (!string.IsNullOrWhiteSpace(dbRomPath))
                {
                    safeRomPath = dbRomPath;
                }
            }

            if (!string.IsNullOrWhiteSpace(safeRomPath) && !Path.IsPathRooted(safeRomPath) && series != null && !string.IsNullOrWhiteSpace(series.Path))
            {
                var candidatePath = Path.Combine(series.Path, safeRomPath);
                if (File.Exists(candidatePath))
                {
                    safeRomPath = candidatePath;
                }
            }

            var matchedDef = MatchPlatformDef(safePlatform);
            if (matchedDef == null && series != null && !string.IsNullOrWhiteSpace(series.TitleSlug))
            {
                matchedDef = MatchPlatformDef(series.TitleSlug);
            }

            if (matchedDef == null &&
                string.IsNullOrWhiteSpace(safePlatform) &&
                (series == null || string.IsNullOrWhiteSpace(series.TitleSlug)) &&
                !string.IsNullOrWhiteSpace(safeRomPath))
            {
                matchedDef = InferPlatformDefFromRomFile(safeRomPath);
                if (matchedDef != null)
                {
                    safePlatform = matchedDef.PlatformKey;
                }
            }

            var core = matchedDef != null
                ? ResolveLibretroCore(matchedDef.PlatformKey)
                : ResolveLibretroCore(safePlatform);
            var supportsWasm = matchedDef != null && matchedDef.SupportsWasm;
            var emulatorJsCore = matchedDef?.EmulatorJsCore ?? core;
            if (matchedDef != null &&
                matchedDef.SupportsWasm &&
                !string.Equals(core, matchedDef.DefaultCore, StringComparison.OrdinalIgnoreCase) &&
                EmulatorJsDirectCores.Contains(core))
            {
                emulatorJsCore = core;
            }

            var requiresThreads = (matchedDef?.RequiresThreads ?? false) || EmulatorJsThreadedCores.Contains(emulatorJsCore);
            var requiresWebGl2 = (matchedDef?.RequiresWebGL2 ?? false) || EmulatorJsWebGl2Cores.Contains(emulatorJsCore);
            var needsNightlyCdn = (matchedDef?.RequiresNightlyCdn ?? false) || EmulatorJsNightlyOnlyCores.Contains(emulatorJsCore);
            var effectiveDataPath = string.IsNullOrWhiteSpace(config.EmulatorJsDataPath)
                ? DefaultStableEmulatorJsDataPath
                : config.EmulatorJsDataPath;
            if (needsNightlyCdn &&
                effectiveDataPath.Trim().TrimEnd('/').Equals(DefaultStableEmulatorJsDataPath.TrimEnd('/'), StringComparison.OrdinalIgnoreCase))
            {
                effectiveDataPath = DefaultNightlyEmulatorJsDataPath;
            }

            var encodedRom = Uri.EscapeDataString(safeRomPath);
            var encodedCore = Uri.EscapeDataString(core);
            var romFileName = !string.IsNullOrWhiteSpace(safeRomPath)
                ? Path.GetFileName(safeRomPath)
                : string.Empty;
            var isAllowedRomPath = IsPathWithinConfiguredLibrary(safeRomPath);
            var hasRomFile = isAllowedRomPath &&
                             (File.Exists(safeRomPath) || romPath.IsNotNullOrWhiteSpace());

            var streamFileName = romFileName;
            if (isAllowedRomPath &&
                File.Exists(safeRomPath) &&
                ShouldExtractZipForWebPlayer(safeRomPath, emulatorJsCore))
            {
                var innerEntryName = PeekZipRomEntryFileName(safeRomPath);
                if (!string.IsNullOrWhiteSpace(innerEntryName))
                {
                    streamFileName = innerEntryName;
                }
            }

            var streamRoute = !string.IsNullOrWhiteSpace(streamFileName)
                ? $"/api/v5/gamelauncher/{resolvedGameId}/rom/{Uri.EscapeDataString(streamFileName)}"
                : $"/api/v5/gamelauncher/{resolvedGameId}/rom";

            var streamQueryParts = new List<string>();
            if (resolvedRomFileId > 0)
            {
                streamQueryParts.Add($"romFileId={resolvedRomFileId}");
            }

            if (!string.IsNullOrWhiteSpace(safePlatform))
            {
                streamQueryParts.Add($"platformFolder={Uri.EscapeDataString(safePlatform)}");
            }

            if (!string.IsNullOrWhiteSpace(safeRomPath))
            {
                streamQueryParts.Add($"romPath={encodedRom}");
            }

            var romStreamUrl = streamQueryParts.Count > 0
                ? $"{streamRoute}?{string.Join("&", streamQueryParts)}"
                : streamRoute;

            var biosStreamUrl = string.Empty;
            if (config.AutoInjectBios)
            {
                var biosPath = ResolveBiosFilePath(emulatorJsCore, streamFileName, safeRomPath, series, safePlatform);
                if (!string.IsNullOrWhiteSpace(biosPath))
                {
                    string biosFileName;
                    if (emulatorJsCore.Equals("amiga", StringComparison.OrdinalIgnoreCase) &&
                        TryFindAmigaCd32BiosPair(biosPath, out _, out _))
                    {
                        biosFileName = "amiga_cd32_bios.zip";
                    }
                    else if ((emulatorJsCore.Equals("intv", StringComparison.OrdinalIgnoreCase) ||
                              emulatorJsCore.Equals("freeintv", StringComparison.OrdinalIgnoreCase)) &&
                             TryFindIntellivisionBiosFiles(biosPath, out var intvFiles) &&
                             intvFiles.Length >= 2)
                    {
                        biosFileName = "intellivision_bios.zip";
                    }
                    else if ((emulatorJsCore.Equals("nds", StringComparison.OrdinalIgnoreCase) ||
                              emulatorJsCore.Equals("melonds", StringComparison.OrdinalIgnoreCase) ||
                              emulatorJsCore.Equals("desmume", StringComparison.OrdinalIgnoreCase) ||
                              emulatorJsCore.Equals("desmume2015", StringComparison.OrdinalIgnoreCase)) &&
                             TryFindNdsBiosFiles(biosPath, out var ndsFiles) &&
                             ndsFiles.Length >= 2)
                    {
                        biosFileName = "nds_bios.zip";
                    }
                    else
                    {
                        biosFileName = Path.GetFileName(biosPath);
                    }

                    var biosRoute = $"/api/v5/gamelauncher/{resolvedGameId}/bios/{Uri.EscapeDataString(biosFileName)}";
                    biosStreamUrl = streamQueryParts.Count > 0
                        ? $"{biosRoute}?{string.Join("&", streamQueryParts)}"
                        : biosRoute;
                }
            }

            return new GameLaunchDescriptor
            {
                GameId = resolvedGameId,
                PlatformId = platformId,
                GameTitle = !string.IsNullOrWhiteSpace(gameTitle)
                    ? gameTitle
                    : (!string.IsNullOrWhiteSpace(romFileName) ? Path.GetFileNameWithoutExtension(romFileName) : $"Game #{resolvedGameId}"),
                PlatformTitle = !string.IsNullOrWhiteSpace(platformTitle) ? platformTitle : safePlatform,
                PlatformFolder = safePlatform,
                RomPath = safeRomPath,
                RomFileName = romFileName,
                HasRomFile = hasRomFile,
                LibretroCore = core,
                EmulatorJsCore = emulatorJsCore,
                SupportsWebAssembly = supportsWasm,
                RequiresWebAssemblyThreads = requiresThreads,
                RequiresWebGL2 = requiresWebGl2,
                WebAssemblyUnsupportedReason = matchedDef != null && !matchedDef.SupportsWasm
                    ? (matchedDef.WasmUnsupportedReason ?? string.Empty)
                    : string.Empty,
                PreferredLaunchMode = config.PreferredLaunchMode ?? "web",
                Shader = config.DefaultShader ?? "none",
                EmulatorJsDataPath = effectiveDataPath,
                RomStreamUrl = romStreamUrl,
                BiosStreamUrl = biosStreamUrl,
                DesktopProtocolUri = $"controllarr://play/{resolvedGameId}?core={encodedCore}&rom={encodedRom}",
                WebPlayerUrl = $"/webplayer?gameId={resolvedGameId}&core={encodedCore}&rom={encodedRom}"
            };
        }

        internal static bool IsAllowedRetroArchExecutable(string executablePath)
        {
            if (string.IsNullOrWhiteSpace(executablePath))
            {
                return false;
            }

            var fileNameWithoutExtension = Path.GetFileNameWithoutExtension(executablePath.Trim());
            return !string.IsNullOrWhiteSpace(fileNameWithoutExtension) &&
                   fileNameWithoutExtension.StartsWith("retroarch", StringComparison.OrdinalIgnoreCase);
        }

        public DesktopLaunchResult LaunchDesktopGame(int gameId, string platformFolder = "", string romPath = "", int romFileId = 0)
        {
            var descriptor = BuildLaunchDescriptor(gameId, platformFolder, romPath, romFileId);
            var config = GetConfig();

            if (!string.IsNullOrWhiteSpace(config.RetroArchExecutablePath) && File.Exists(config.RetroArchExecutablePath))
            {
                if (!IsAllowedRetroArchExecutable(config.RetroArchExecutablePath))
                {
                    _logger?.Warn("Blocked desktop launch with disallowed executable: {0}", config.RetroArchExecutablePath);
                    return new DesktopLaunchResult
                    {
                        Success = false,
                        LaunchedMode = "retroarch",
                        Message = "Configured RetroArch executable path is not a recognized RetroArch binary.",
                        Descriptor = descriptor
                    };
                }

                if (!string.IsNullOrWhiteSpace(descriptor.RomPath) && !IsPathWithinConfiguredLibrary(descriptor.RomPath))
                {
                    _logger?.Warn("Blocked desktop launch for ROM outside configured library folders: {0}", descriptor.RomPath);
                    return new DesktopLaunchResult
                    {
                        Success = false,
                        LaunchedMode = "retroarch",
                        Message = "ROM path is outside configured library folders.",
                        Descriptor = descriptor
                    };
                }

                try
                {
                    var psi = new ProcessStartInfo
                    {
                        FileName = config.RetroArchExecutablePath,
                        UseShellExecute = false
                    };

                    if (!string.IsNullOrWhiteSpace(config.LibretroCoresDirectory))
                    {
                        var ext = OsInfo.IsWindows ? ".dll" : (OsInfo.IsOsx ? ".dylib" : ".so");
                        var candidateCore = Path.Combine(config.LibretroCoresDirectory, $"{descriptor.LibretroCore}_libretro{ext}");
                        if (File.Exists(candidateCore))
                        {
                            psi.ArgumentList.Add("-L");
                            psi.ArgumentList.Add(candidateCore);
                        }
                    }

                    if (!string.IsNullOrWhiteSpace(config.RetroArchConfigPath) && File.Exists(config.RetroArchConfigPath))
                    {
                        psi.ArgumentList.Add("--config");
                        psi.ArgumentList.Add(config.RetroArchConfigPath);
                    }

                    if (config.FullScreenOnLaunch)
                    {
                        psi.ArgumentList.Add("-f");
                    }

                    if (!string.IsNullOrWhiteSpace(descriptor.RomPath))
                    {
                        psi.ArgumentList.Add(descriptor.RomPath);
                    }

                    using var process = Process.Start(psi);

                    return new DesktopLaunchResult
                    {
                        Success = true,
                        LaunchedMode = "retroarch",
                        Message = $"Launched '{descriptor.GameTitle}' in RetroArch using core '{descriptor.LibretroCore}'.",
                        Descriptor = descriptor
                    };
                }
                catch (Exception ex)
                {
                    _logger?.Warn(ex, "Failed to launch RetroArch desktop process for game {0}", gameId);
                    return new DesktopLaunchResult
                    {
                        Success = false,
                        LaunchedMode = "retroarch",
                        Message = $"Failed to launch RetroArch executable: {ex.Message}",
                        Descriptor = descriptor
                    };
                }
            }

            return new DesktopLaunchResult
            {
                Success = true,
                LaunchedMode = config.PreferredLaunchMode ?? "web",
                Message = descriptor.SupportsWebAssembly
                    ? $"Ready to launch '{descriptor.GameTitle}' in Libretro WebPlayer ({descriptor.LibretroCore})."
                    : $"Ready to launch '{descriptor.GameTitle}' via desktop protocol URI ({descriptor.DesktopProtocolUri}).",
                Descriptor = descriptor
            };
        }

        public Stream OpenRomStream(int gameId, out string fileName, string platformFolder = "", string romPath = "", int romFileId = 0)
        {
            fileName = string.Empty;
            var descriptor = BuildLaunchDescriptor(gameId, platformFolder, romPath, romFileId);
            if (string.IsNullOrWhiteSpace(descriptor.RomPath) || !File.Exists(descriptor.RomPath))
            {
                return null;
            }

            if (!IsPathWithinConfiguredLibrary(descriptor.RomPath))
            {
                _logger?.Warn("Blocked ROM stream request outside configured library folders: {0}", descriptor.RomPath);
                return null;
            }

            if (ShouldExtractZipForWebPlayer(descriptor.RomPath, descriptor.EmulatorJsCore))
            {
                var extracted = TryOpenZipRomStream(descriptor.RomPath, out var innerFileName);
                if (extracted != null)
                {
                    fileName = innerFileName;
                    return extracted;
                }
            }

            fileName = Path.GetFileName(descriptor.RomPath);
            return new FileStream(descriptor.RomPath, FileMode.Open, FileAccess.Read, FileShare.Read);
        }

        private bool IsPathWithinConfiguredLibrary(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath))
            {
                return false;
            }

            string fullPath;
            try
            {
                fullPath = Path.GetFullPath(filePath);
            }
            catch (Exception ex) when (ex is ArgumentException || ex is NotSupportedException || ex is PathTooLongException || ex is System.Security.SecurityException)
            {
                _logger?.Trace(ex, "Invalid file path {0} during library confinement check", filePath);
                return false;
            }

            if (_seriesService == null)
            {
                return !filePath.Contains("..", StringComparison.Ordinal);
            }

            var allSeries = _seriesService.GetAllSeries();
            if (allSeries == null)
            {
                return false;
            }

            foreach (var s in allSeries)
            {
                if (!string.IsNullOrWhiteSpace(s?.Path) && IsUnderDirectory(fullPath, s.Path))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsUnderDirectory(string candidateFullPath, string dirPath)
        {
            try
            {
                var normalizedDir = Path.TrimEndingDirectorySeparator(Path.GetFullPath(dirPath)) + Path.DirectorySeparatorChar;
                return candidateFullPath.StartsWith(normalizedDir, StringComparison.OrdinalIgnoreCase);
            }
            catch (Exception ex) when (ex is ArgumentException || ex is NotSupportedException || ex is PathTooLongException || ex is System.Security.SecurityException)
            {
                StaticLogger.Trace(ex, "Invalid directory path {0} during library confinement check", dirPath);
                return false;
            }
        }

        public Stream OpenBiosStream(int gameId, out string fileName, string platformFolder = "", string romPath = "", int romFileId = 0)
        {
            fileName = string.Empty;
            var descriptor = BuildLaunchDescriptor(gameId, platformFolder, romPath, romFileId);
            Platform series = null;
            if (_seriesService != null && descriptor.PlatformId > 0)
            {
                try
                {
                    series = _seriesService.GetSeries(descriptor.PlatformId);
                }
                catch (Exception ex)
                {
                    _logger?.Trace(ex, "Unable to load platform {0} for BIOS stream", descriptor.PlatformId);
                    series = null;
                }
            }

            var effectiveRomFileName = descriptor.RomFileName;
            if (!string.IsNullOrWhiteSpace(descriptor.RomPath) &&
                File.Exists(descriptor.RomPath) &&
                ShouldExtractZipForWebPlayer(descriptor.RomPath, descriptor.EmulatorJsCore))
            {
                var innerEntryName = PeekZipRomEntryFileName(descriptor.RomPath);
                if (!string.IsNullOrWhiteSpace(innerEntryName))
                {
                    effectiveRomFileName = innerEntryName;
                }
            }

            var biosPath = ResolveBiosFilePath(descriptor.EmulatorJsCore, effectiveRomFileName, descriptor.RomPath, series, descriptor.PlatformFolder);
            if (string.IsNullOrWhiteSpace(biosPath) || !File.Exists(biosPath))
            {
                return null;
            }

            if (descriptor.EmulatorJsCore.Equals("amiga", StringComparison.OrdinalIgnoreCase) &&
                TryFindAmigaCd32BiosPair(biosPath, out var mainKickstartPath, out var extKickstartPath))
            {
                fileName = "amiga_cd32_bios.zip";
                return BuildBiosZipBundleStream(
                    (mainKickstartPath, "kick40060.CD32"),
                    (extKickstartPath, "kick40060.CD32.ext"));
            }

            if ((descriptor.EmulatorJsCore.Equals("intv", StringComparison.OrdinalIgnoreCase) ||
                 descriptor.EmulatorJsCore.Equals("freeintv", StringComparison.OrdinalIgnoreCase)) &&
                TryFindIntellivisionBiosFiles(biosPath, out var intvBiosFiles) &&
                intvBiosFiles.Length >= 2)
            {
                fileName = "intellivision_bios.zip";
                return BuildBiosZipBundleStream(intvBiosFiles);
            }

            if ((descriptor.EmulatorJsCore.Equals("nds", StringComparison.OrdinalIgnoreCase) ||
                 descriptor.EmulatorJsCore.Equals("melonds", StringComparison.OrdinalIgnoreCase) ||
                 descriptor.EmulatorJsCore.Equals("desmume", StringComparison.OrdinalIgnoreCase) ||
                 descriptor.EmulatorJsCore.Equals("desmume2015", StringComparison.OrdinalIgnoreCase)) &&
                TryFindNdsBiosFiles(biosPath, out var ndsBiosFiles) &&
                ndsBiosFiles.Length >= 2)
            {
                fileName = "nds_bios.zip";
                return BuildBiosZipBundleStream(ndsBiosFiles);
            }

            fileName = Path.GetFileName(biosPath);
            return new FileStream(biosPath, FileMode.Open, FileAccess.Read, FileShare.Read);
        }
    }
}
