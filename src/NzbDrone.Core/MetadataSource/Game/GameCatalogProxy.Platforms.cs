using System;
using System.Collections.Generic;
using System.Linq;
using NzbDrone.Core.Dat;

namespace NzbDrone.Core.MetadataSource.Game
{
    public partial class GameCatalogProxy
    {
        public static string GetPlatformOverview(string slug, int tvdbId = 0)
        {
            var entry = BuiltInPlatforms.FirstOrDefault(p =>
                (tvdbId > 0 && p.TvdbId == tvdbId) ||
                (!string.IsNullOrWhiteSpace(slug) && string.Equals(p.Slug, slug.Trim(), StringComparison.OrdinalIgnoreCase)));

            return entry?.Overview;
        }

        private static readonly HashSet<string> OpticalRedumpPlatformSlugs = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "ps1", "ps2", "ps3", "psp", "segacd", "saturn", "dreamcast", "tgcd",
            "gamecube", "wii", "wiiu", "xbox", "xbox360", "jaguarcd", "3do",
            "cdi", "pcfx", "neogeocd", "cd32"
        };

        public static PlatformVerificationInfo GetPlatformVerificationInfo(
            int tvdbId,
            string titleSlug,
            string title,
            Games.EncryptionPreference encryptionPreference = Games.EncryptionPreference.NotEncrypted,
            IEnumerable<DatFile> cachedDatFiles = null)
        {
            TryResolveBuiltInPlatform(tvdbId, titleSlug, title, out var platform);
            var slug = (platform?.Slug ?? titleSlug ?? string.Empty).Trim().ToLowerInvariant();
            var platformName = platform?.Name ?? title;

            var databases = ResolveVerificationDatabases(
                slug,
                platformName,
                platform?.LibretroSystemName,
                encryptionPreference,
                cachedDatFiles);

            var methods = ResolveVerificationMethods(slug, platform?.Extensions);

            return new PlatformVerificationInfo
            {
                Databases = databases,
                Methods = methods
            };
        }

        private static List<string> ResolveVerificationDatabases(
            string slug,
            string platformName,
            string libretroSystemName,
            Games.EncryptionPreference encryptionPreference,
            IEnumerable<DatFile> cachedDatFiles)
        {
            var matchedDatabases = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var hasNoIntroDecrypted = false;
            var hasNoIntroEncrypted = false;
            var hasNoIntroPlain = false;
            var hasLibretroFallback = false;

            if (cachedDatFiles != null)
            {
                var platformDatFiles = DatCacheService.FilterDatFilesForPlatform(
                    cachedDatFiles,
                    slug,
                    platformName,
                    libretroSystemName);

                foreach (var datFile in platformDatFiles)
                {
                    var labelSource = !string.IsNullOrWhiteSpace(datFile.Category)
                        ? datFile.Category.Trim()
                        : (datFile.Name ?? string.Empty).Trim();

                    if (string.IsNullOrWhiteSpace(labelSource))
                    {
                        continue;
                    }

                    if (labelSource.Contains("Aftermarket & Homebrew", StringComparison.OrdinalIgnoreCase) ||
                        labelSource.Contains("ROM Hacks", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    if (labelSource.Contains("No-Intro", StringComparison.OrdinalIgnoreCase))
                    {
                        if (slug == "nds" || slug == "3ds")
                        {
                            if (labelSource.Contains("Decrypted", StringComparison.OrdinalIgnoreCase))
                            {
                                hasNoIntroDecrypted = true;
                            }
                            else if (labelSource.Contains("Encrypted", StringComparison.OrdinalIgnoreCase))
                            {
                                hasNoIntroEncrypted = true;
                            }
                            else
                            {
                                hasNoIntroPlain = true;
                            }
                        }
                        else
                        {
                            hasNoIntroPlain = true;
                        }
                    }
                    else if (labelSource.Contains("Redump", StringComparison.OrdinalIgnoreCase))
                    {
                        matchedDatabases.Add("Redump");
                    }
                    else if (labelSource.Contains("FBNeo", StringComparison.OrdinalIgnoreCase))
                    {
                        matchedDatabases.Add("FBNeo");
                    }
                    else if (labelSource.Contains("NSWDB", StringComparison.OrdinalIgnoreCase))
                    {
                        matchedDatabases.Add("NSWDB");
                    }
                    else if (labelSource.Contains("TOSEC", StringComparison.OrdinalIgnoreCase))
                    {
                        matchedDatabases.Add("TOSEC");
                    }
                    else if (labelSource.Contains("SmokeMonster", StringComparison.OrdinalIgnoreCase) ||
                             labelSource.Contains("SMDB", StringComparison.OrdinalIgnoreCase))
                    {
                        matchedDatabases.Add("SMDB");
                    }
                    else if (labelSource.Contains("GameTDB", StringComparison.OrdinalIgnoreCase))
                    {
                        matchedDatabases.Add("GameTDB");
                    }
                    else if (labelSource.Contains("Libretro", StringComparison.OrdinalIgnoreCase) ||
                             labelSource.Contains("Wii U Catalog", StringComparison.OrdinalIgnoreCase))
                    {
                        hasLibretroFallback = true;
                    }
                    else
                    {
                        matchedDatabases.Add("Custom DAT");
                    }
                }

                if (slug == "nds" || slug == "3ds")
                {
                    if (hasNoIntroDecrypted && hasNoIntroEncrypted)
                    {
                        matchedDatabases.Add("No-Intro (Decrypted & Encrypted)");
                    }
                    else if (hasNoIntroDecrypted)
                    {
                        matchedDatabases.Add("No-Intro (Decrypted)");
                    }
                    else if (hasNoIntroEncrypted)
                    {
                        matchedDatabases.Add("No-Intro (Encrypted)");
                    }
                    else if (hasNoIntroPlain)
                    {
                        matchedDatabases.Add("No-Intro");
                    }
                }
                else if (hasNoIntroPlain)
                {
                    matchedDatabases.Add("No-Intro");
                }

                var hasHigherSpecificityPrimary = matchedDatabases.Contains("FBNeo") ||
                                                  matchedDatabases.Contains("NSWDB") ||
                                                  matchedDatabases.Contains("Redump") ||
                                                  matchedDatabases.Contains("TOSEC") ||
                                                  matchedDatabases.Any(d => d.StartsWith("No-Intro", StringComparison.OrdinalIgnoreCase));

                if (hasLibretroFallback && (!hasHigherSpecificityPrimary || slug == "gameandwatch"))
                {
                    matchedDatabases.Add("Libretro");
                }
            }

            if (matchedDatabases.Count == 0)
            {
                AddConfiguredDatabasesForSlug(slug, encryptionPreference, matchedDatabases);
            }

            return OrderVerificationDatabases(matchedDatabases);
        }

        private static void AddConfiguredDatabasesForSlug(
            string slug,
            Games.EncryptionPreference encryptionPreference,
            HashSet<string> databases)
        {
            if (slug is "switch" or "switcheshop")
            {
                databases.Add("NSWDB");
                databases.Add("GameTDB");
                return;
            }

            if (slug == "neogeo")
            {
                databases.Add("FBNeo");
                databases.Add("No-Intro");
            }
            else if (slug is "nds" or "3ds")
            {
                var noIntroLabel = encryptionPreference switch
                {
                    Games.EncryptionPreference.Both => "No-Intro (Decrypted & Encrypted)",
                    Games.EncryptionPreference.Encrypted => "No-Intro (Encrypted)",
                    _ => "No-Intro (Decrypted)"
                };

                databases.Add(noIntroLabel);
            }
            else if (slug is "dsiware" or "3dseshop" or "wiiware" or "wiiueshop")
            {
                databases.Add("No-Intro");
            }
            else if (slug is "xbox360digital" or "ps3psn" or "psppsn")
            {
                databases.Add("No-Intro");
                return;
            }
            else if (slug is "gameandwatch" or "pico8" or "tic80" or "uzebox" or "wasm4")
            {
                databases.Add("Libretro");
                return;
            }
            else if (slug is "playdate" or "pokitto")
            {
                databases.Add("Custom DAT");
                return;
            }
            else if (OpticalRedumpPlatformSlugs.Contains(slug))
            {
                databases.Add("Redump");
            }
            else
            {
                databases.Add("No-Intro");
            }

            if (!string.IsNullOrWhiteSpace(GetHtgdbSmdbUrl(slug)))
            {
                databases.Add("SMDB");
            }

            if (!string.IsNullOrWhiteSpace(GetGameTdbUrl(slug)))
            {
                databases.Add("GameTDB");
            }

            if (slug == "arduboy")
            {
                databases.Add("Arduboy Community Repo");
            }

            if (!string.IsNullOrWhiteSpace(GetMameSoftwareListUrl(slug)))
            {
                databases.Add("MAME Software List");
            }

            if (!string.IsNullOrWhiteSpace(GetNoPayStationTsvUrl(slug)))
            {
                databases.Add("NoPayStation");
            }

            if (!string.IsNullOrWhiteSpace(GetSwitchTitleDbUrl(slug)))
            {
                databases.Add("Switch TitleDB");
            }

            if (!string.IsNullOrWhiteSpace(Get3dsTitleDbUrl(slug)))
            {
                databases.Add("3DS TitleDB");
            }
        }

        private static List<string> OrderVerificationDatabases(HashSet<string> databases)
        {
            var preferredOrder = new[]
            {
                "FBNeo",
                "No-Intro",
                "No-Intro (Decrypted & Encrypted)",
                "No-Intro (Decrypted)",
                "No-Intro (Encrypted)",
                "Redump",
                "NSWDB",
                "TOSEC",
                "Libretro",
                "SMDB",
                "GameTDB",
                "Arduboy Community Repo",
                "MAME Software List",
                "NoPayStation",
                "Switch TitleDB",
                "3DS TitleDB",
                "RetroAchievements",
                "Custom DAT"
            };

            var ordered = new List<string>();
            foreach (var name in preferredOrder)
            {
                if (databases.Contains(name))
                {
                    ordered.Add(name);
                }
            }

            foreach (var remaining in databases.Where(d => !ordered.Contains(d, StringComparer.OrdinalIgnoreCase)).OrderBy(d => d, StringComparer.OrdinalIgnoreCase))
            {
                ordered.Add(remaining);
            }

            return ordered;
        }

        private static List<string> ResolveVerificationMethods(string slug, IEnumerable<string> extensions)
        {
            var methods = new List<string> { "CRC32", "MD5", "SHA-1", "SHA-256" };
            var extSet = new HashSet<string>(extensions ?? Enumerable.Empty<string>(), StringComparer.OrdinalIgnoreCase);

            var hasDiscSheet = extSet.Contains(".cue") || extSet.Contains(".gdi") || extSet.Contains(".ccd");
            var hasChd = extSet.Contains(".chd");

            if (hasDiscSheet)
            {
                methods.Add("Disc Track Hashing");
            }

            if (hasChd)
            {
                methods.Add("CHD Verify");
            }

            if (extSet.Contains(".rvz"))
            {
                methods.Add("RVZ / Disc Hashing");
            }
            else if (OpticalRedumpPlatformSlugs.Contains(slug) && !hasDiscSheet && !hasChd)
            {
                methods.Add("Disc Image Hashing");
            }

            if (extSet.Contains(".zip") || extSet.Contains(".7z"))
            {
                methods.Add("Archive Hashing");
            }

            return methods;
        }

        private static List<PlatformCatalogEntry> BuildPlatforms()
        {
            return new List<PlatformCatalogEntry>
            {
                CreatePlatform(
                    1001,
                    "Nintendo Entertainment System",
                    "NES",
                    "nes",
                    "Nintendo",
                    1985,
                    "Nintendo - Nintendo Entertainment System",
                    "Super Mario Bros. 3 (USA)",
                    new[] { "NES", "Famicom", "FC", "Nintendo NES" },
                    new[] { ".nes", ".unf", ".zip", ".7z" },
                    "Nintendo's landmark 8-bit home console (released in Japan as the Family Computer in 1983 and North America in 1985) revitalized the video game industry. Powered by the Ricoh 2A03 processor and custom cartridge mapper chips (MMC1–MMC5), it introduced foundational franchises including Super Mario Bros., The Legend of Zelda, Metroid, Castlevania, and Mega Man."),
                CreatePlatform(
                    1002,
                    "Nintendo Famicom Disk System",
                    "FDS",
                    "fds",
                    "Nintendo",
                    1986,
                    "Nintendo - Family Computer Disk System",
                    "Zelda no Densetsu - The Hyrule Fantasy (Japan)",
                    new[] { "FDS", "Disk System" },
                    new[] { ".fds", ".zip", ".7z" },
                    "Released exclusively in Japan in 1986 as a peripheral for the Family Computer, the Famicom Disk System used proprietary Quick Disk media with 112 KB of rewritable storage and an extra wavetable audio channel. It debuted The Legend of Zelda, Metroid, Kid Icarus, and Super Mario Bros.: The Lost Levels with native save functionality andDisk Writer kiosk support."),
                CreatePlatform(
                    1003,
                    "Super Nintendo Entertainment System",
                    "SNES",
                    "snes",
                    "Nintendo",
                    1990,
                    "Nintendo - Super Nintendo Entertainment System",
                    "Super Mario World (USA)",
                    new[] { "SNES", "Super NES", "Super Nintendo", "Super Famicom", "SFC" },
                    new[] { ".sfc", ".smc", ".zip", ".7z" },
                    "Nintendo's 16-bit flagship console (known as the Super Famicom in Japan) defined an era of pixel art and orchestral chip music via its Ricoh 5A22 CPU, Mode 7 affine background scaling, and Sony SPC700 8-channel ADPCM sound processor. Enhancement chips like the Super FX and SA-1 powered classics such as Super Mario World, Chrono Trigger, Super Metroid, and Star Fox."),
                CreatePlatform(
                    1004,
                    "Nintendo Satellaview",
                    "BS-X",
                    "satellaview",
                    "Nintendo",
                    1995,
                    "Nintendo - Satellaview",
                    "BS Zelda no Densetsu (Japan)",
                    new[] { "BSX", "BS-X" },
                    new[] { ".bs", ".sfc", ".zip" },
                    "A satellite modem peripheral for the Japanese Super Famicom operated by Nintendo and St.GIGA between 1995 and 2000. Players tuned into live 'SoundLink' broadcasts through the BS-X town hub to download episodic remakes and exclusives such as BS Zelda no Densetsu, Radical Dreamers, and BS F-Zero Grand Prix onto rewritable 8M Memory Packs."),
                CreatePlatform(
                    1005,
                    "Nintendo 64",
                    "N64",
                    "n64",
                    "Nintendo",
                    1996,
                    "Nintendo - Nintendo 64",
                    "Super Mario 64 (USA)",
                    new[] { "N64", "Ultra 64" },
                    new[] { ".z64", ".n64", ".v64", ".zip", ".7z" },
                    "Engineered with Silicon Graphics around a 64-bit NEC VR4300 CPU and Reality Coprocessor, the Nintendo 64 pioneered 3D camera control, analog thumbstick movement, force-feedback Rumble Pak peripherals, and four-player built-in multiplayer. Its cartridge library features all-time classics including Super Mario 64, The Legend of Zelda: Ocarina of Time, and GoldenEye 007."),
                CreatePlatform(
                    1006,
                    "Nintendo 64DD",
                    "64DD",
                    "64dd",
                    "Nintendo",
                    1999,
                    "Nintendo - Nintendo 64DD",
                    "F-Zero X Expansion Kit (Japan)",
                    new[] { "N64DD" },
                    new[] { ".ndd", ".zip" },
                    "A magnetic disk drive attachment for the Nintendo 64 released in Japan in 1999 using 64 MB rewritable magneto-optical disks and a built-in real-time clock. Celebrated by preservationists for creative suites and expansions like the Mario Artist series, Doshin the Giant, SimCity 64, and the F-Zero X Expansion Kit."),
                CreatePlatform(
                    1007,
                    "Nintendo GameCube",
                    "GCN",
                    "gamecube",
                    "Nintendo",
                    2001,
                    "Nintendo - GameCube",
                    "Super Smash Bros. Melee (USA)",
                    new[] { "GCN", "NGC", "Nintendo GameCube" },
                    new[] { ".rvz", ".iso", ".gcm", ".ciso" },
                    "Nintendo's sixth-generation compact console combined an IBM PowerPC 'Gekko' processor and ATI 'Flipper' GPU with 1.5 GB miniDVD optical discs and the iconic WaveBird wireless controller. Home to Super Smash Bros. Melee, Metroid Prime, The Legend of Zelda: The Wind Waker, and Luigi's Mansion."),
                CreatePlatform(
                    1008,
                    "Nintendo Wii",
                    "Wii",
                    "wii",
                    "Nintendo",
                    2006,
                    "Nintendo - Wii",
                    "Super Mario Galaxy (USA)",
                    new[] { "Nintendo Wii", "RVL" },
                    new[] { ".rvz", ".wbfs", ".iso" },
                    "Revolutionizing home gaming with the motion-sensing Wii Remote and Nunchuk, the Nintendo Wii brought accessible multiplayer and innovative 3D design to over 100 million households while maintaining full hardware backward compatibility with the GameCube. Highlights include Super Mario Galaxy, Wii Sports, Xenoblade Chronicles, and Metroid Prime Trilogy."),
                CreatePlatform(
                    1009,
                    "Nintendo Game Boy",
                    "GB",
                    "gb",
                    "Nintendo",
                    1989,
                    "Nintendo - Game Boy",
                    "Tetris (World) (Rev A)",
                    new[] { "GB", "GameBoy", "DMG" },
                    new[] { ".gb", ".zip", ".7z" },
                    "Designed by Gunpei Yokoi and Nintendo R&D1, the original dot-matrix Game Boy (DMG-01) paired a Sharp LR35902 8-bit processor and four-shade reflective LCD with legendary battery life. Bundled with Tetris and later igniting the global Pokémon phenomenon, it established portable gaming as a cornerstone of the medium."),
                CreatePlatform(
                    1010,
                    "Nintendo Game Boy Color",
                    "GBC",
                    "gbc",
                    "Nintendo",
                    1998,
                    "Nintendo - Game Boy Color",
                    "Pokemon - Crystal Version (USA, Europe)",
                    new[] { "GBC", "GameBoy Color", "CGB" },
                    new[] { ".gbc", ".zip", ".7z" },
                    "Doubling the clock speed and memory of the original Game Boy while adding a 56-color simultaneous palette from 32,768 colors and an infrared communications port, the Game Boy Color bridged Nintendo's 8-bit handheld era with titles like Pokémon Gold, Silver & Crystal, The Legend of Zelda: Oracle of Ages & Seasons, and Shantae."),
                CreatePlatform(
                    1011,
                    "Nintendo Game Boy Advance",
                    "GBA",
                    "gba",
                    "Nintendo",
                    2001,
                    "Nintendo - Game Boy Advance",
                    "Pokemon - Emerald Version (USA, Europe)",
                    new[] { "GBA", "GameBoy Advance", "AGB" },
                    new[] { ".gba", ".zip", ".7z" },
                    "Powered by a 32-bit ARM7TDMI processor alongside a Z80 coprocessor for backward compatibility, the Game Boy Advance delivered supercharged 2D sprite scaling and affine effects in the palm of your hand. Its library represents a golden age of 2D craftsmanship including Metroid Fusion, Castlevania: Aria of Sorrow, Pokémon Emerald, and Mother 3."),
                CreatePlatform(
                    1012,
                    "Nintendo DS",
                    "NDS",
                    "nds",
                    "Nintendo",
                    2004,
                    "Nintendo - Nintendo DS",
                    "Pokemon - HeartGold Version (USA)",
                    new[] { "NDS", "DS", "Nintendo DSi" },
                    new[] { ".nds", ".zip", ".7z" },
                    "Featuring a clamshell dual-screen layout with a resistive lower touchscreen, built-in microphone, and IEEE 802.11 wireless connectivity, the Nintendo DS became the best-selling handheld console in history. Its diverse library spans Pokémon HeartGold & SoulSilver, Mario Kart DS, The World Ends with You, and Chrono Trigger."),
                CreatePlatform(
                    1013,
                    "Nintendo 3DS",
                    "3DS",
                    "3ds",
                    "Nintendo",
                    2011,
                    "Nintendo - Nintendo 3DS",
                    "Pokemon X (USA)",
                    new[] { "3DS", "N3DS", "New 3DS" },
                    new[] { ".3ds", ".cia", ".cci", ".zip" },
                    "Nintendo's glasses-free autostereoscopic 3D handheld introduced the Circle Pad, StreetPass/SpotPass social connectivity, and a custom PICA200 GPU. Its catalog blends landmark first-party entries and RPGs such as The Legend of Zelda: A Link Between Worlds, Fire Emblem: Awakening, Super Mario 3D Land, and Pokémon X & Y."),
                CreatePlatform(
                    1014,
                    "Nintendo Switch",
                    "Switch",
                    "switch",
                    "Nintendo",
                    2017,
                    "Nintendo - Switch",
                    "Pokemon Legends - Arceus (World)",
                    new[] { "Switch", "NSW", "NX" },
                    new[] { ".nsp", ".xci", ".nsz" },
                    "Combining home console dock output with portable handheld play and detachable Joy-Con controllers around a custom NVIDIA Tegra processor, the Nintendo Switch unified Nintendo's console and portable software pipelines. Acclaimed for The Legend of Zelda: Breath of the Wild, Super Mario Odyssey, Metroid Dread, and Super Smash Bros. Ultimate."),
                CreatePlatform(
                    1015,
                    "Sega Genesis",
                    "Genesis",
                    "genesis",
                    "Sega",
                    1988,
                    "Sega - Mega Drive - Genesis",
                    "Sonic The Hedgehog 2 (World)",
                    new[] { "Genesis", "Mega Drive", "MD", "Sega Mega Drive" },
                    new[] { ".md", ".gen", ".bin", ".zip", ".7z" },
                    "Known internationally as the Mega Drive, Sega's 16-bit powerhouse paired a 7.6 MHz Motorola 68000 CPU and Zilog Z80 sound controller with the unmistakable grit of the Yamaha YM2612 FM synthesizer. Famous for 'Blast Processing' speed, arcade conversions, Sonic the Hedgehog, Streets of Rage 2, Gunstar Heroes, and Phantasy Star IV."),
                CreatePlatform(
                    1016,
                    "Sega CD",
                    "Sega CD",
                    "segacd",
                    "Sega",
                    1991,
                    "Sega - Mega-CD - Sega CD",
                    "Sonic CD (USA)",
                    new[] { "Sega CD", "Mega CD", "Mega-CD", "SCD" },
                    new[] { ".chd", ".cue", ".bin", ".iso" },
                    "Sega's CD-ROM expansion for the Genesis / Mega Drive added a faster 12.5 MHz Motorola 68000 coprocessor, hardware sprite scaling and rotation, Red Book CD audio, and 8-channel Ricoh PCM sound. Best known for Sonic CD, Snatcher, Lunar: Eternal Blue, Final Fight CD, and Popful Mail."),
                CreatePlatform(
                    1017,
                    "Sega 32X",
                    "32X",
                    "32x",
                    "Sega",
                    1994,
                    "Sega - 32X",
                    "Knuckles' Chaotix (Japan, USA)",
                    new[] { "32X", "Super 32X" },
                    new[] { ".32x", ".zip", ".7z" },
                    "Codenamed Project Mars, the Sega 32X cartridge add-on upgraded the Genesis with dual 32-bit Hitachi SH-2 RISC processors, a 32,768-color palette, and PWM digital audio. Though short-lived, it delivered standout 32-bit arcade ports including Virtua Racing Deluxe, Star Wars Arcade, Doom, and Knuckles' Chaotix."),
                CreatePlatform(
                    1018,
                    "Sega Saturn",
                    "Saturn",
                    "saturn",
                    "Sega",
                    1994,
                    "Sega - Saturn",
                    "Nights into Dreams... (USA)",
                    new[] { "Saturn", "SS" },
                    new[] { ".chd", ".cue", ".bin", ".iso" },
                    "Engineered with a complex dual-SH-2 CPU and dual-VDP video architecture alongside RAM expansion cartridge slot support, the Sega Saturn became an unmatched powerhouse for 2D fighting games, shoot-'em-ups, and distinctive 3D classics like Panzer Dragoon Saga, Radiant Silvergun, Nights into Dreams, and Saturn Bomberman."),
                CreatePlatform(
                    1019,
                    "Sega Dreamcast",
                    "Dreamcast",
                    "dreamcast",
                    "Sega",
                    1998,
                    "Sega - Dreamcast",
                    "Sonic Adventure (USA)",
                    new[] { "Dreamcast", "DC" },
                    new[] { ".chd", ".gdi", ".cdi", ".cue" },
                    "Sega's final home console was ahead of its time, introducing a built-in modem for online play, 1 GB GD-ROM optical discs, 480p VGA crispness via its Hitachi SH-4 CPU and PowerVR2 GPU, and the interactive Visual Memory Unit (VMU). Beloved for Soulcalibur, Jet Set Radio, Shenmue, Phantasy Star Online, and Marvel vs. Capcom 2."),
                CreatePlatform(
                    1020,
                    "NEC TurboGrafx-16",
                    "TG16",
                    "tg16",
                    "NEC",
                    1987,
                    "NEC - PC Engine - TurboGrafx 16",
                    "Bonk's Adventure (USA)",
                    new[] { "TG16", "PC Engine", "PCE", "TurboGrafx" },
                    new[] { ".pce", ".sgx", ".zip", ".7z" },
                    "Co-developed by Hudson Soft and NEC (released in Japan as the PC Engine), the TurboGrafx-16 combined an efficient 8-bit HuC6280 CPU with dual 16-bit graphics processors and credit-card-sized HuCard ROM media. Celebrated for its vibrant color palettes and legendary scrolling shooters like Blazing Lazers, R-Type, Soldier Blade, and Bonk's Adventure."),
                CreatePlatform(
                    1021,
                    "NEC TurboGrafx-CD",
                    "TG-CD",
                    "tgcd",
                    "NEC",
                    1988,
                    "NEC - PC Engine CD - TurboGrafx-CD",
                    "Akumajou Dracula X - Chi no Rondo (Japan)",
                    new[] { "TGCD", "PC Engine CD", "PCECD" },
                    new[] { ".chd", ".cue", ".bin" },
                    "The world's first CD-ROM video game console peripheral (later integrated into the TurboDuo and PC Engine Duo), evolving across System Card 1.0, 2.0, 3.0, and Arcade Card RAM upgrades. Home to Castlevania: Rondo of Blood, Ys Book I & II, Lords of Thunder, and Gate of Thunder."),
                CreatePlatform(
                    1022,
                    "Sony PlayStation",
                    "PS1",
                    "ps1",
                    "Sony",
                    1994,
                    "Sony - PlayStation",
                    "Castlevania - Symphony of the Night (USA)",
                    new[] { "PS1", "PSX", "PSOne", "Sony PlayStation" },
                    new[] { ".chd", ".pbp", ".cue", ".bin", ".iso" },
                    "Sony's debut home console ushered in the 3D CD-ROM revolution with its 32-bit MIPS R3000A CPU, Geometry Transformation Engine, and DualShock analog controller. Becoming the first console to ship 100 million units, it hosted Final Fantasy VII, Metal Gear Solid, Castlevania: Symphony of the Night, Gran Turismo, and Resident Evil 2."),
                CreatePlatform(
                    1023,
                    "Sony PlayStation 2",
                    "PS2",
                    "ps2",
                    "Sony",
                    2000,
                    "Sony - PlayStation 2",
                    "Shadow of the Colossus (USA)",
                    new[] { "PS2", "Sony PlayStation 2" },
                    new[] { ".chd", ".iso", ".cso", ".bin" },
                    "Powered by the custom 128-bit 'Emotion Engine' CPU, 'Graphics Synthesizer' GPU, and DVD-ROM drive with hardware PS1 backward compatibility, the PlayStation 2 stands as the best-selling home console in gaming history. Its vast catalog spans Shadow of the Colossus, Metal Gear Solid 3: Snake Eater, God of War II, Final Fantasy X, and Silent Hill 2."),
                CreatePlatform(
                    1024,
                    "Sony PlayStation Portable",
                    "PSP",
                    "psp",
                    "Sony",
                    2004,
                    "Sony - PlayStation Portable",
                    "Crisis Core - Final Fantasy VII (USA)",
                    new[] { "PSP", "Sony PSP" },
                    new[] { ".iso", ".cso", ".pbp", ".chd" },
                    "Sony's first handheld system brought console-grade 3D graphics to a 4.3-inch widescreen LCD using Universal Media Disc (UMD) optical media and Memory Stick PRO Duo storage. Standout releases include Crisis Core: Final Fantasy VII, Monster Hunter Freedom Unite, Metal Gear Solid: Peace Walker, God of War: Ghost of Sparta, and Tactics Ogre."),
                CreatePlatform(
                    1025,
                    "Atari Jaguar CD",
                    "Jaguar CD",
                    "jaguarcd",
                    "Atari",
                    1995,
                    "Atari - Jaguar CD",
                    "Tempest 2000 (USA)",
                    new[] { "Atari Jaguar CD" },
                    new[] { ".chd", ".cue", ".bin" },
                    "Atari's top-mounted 2x CD-ROM attachment for the Atari Jaguar featured a built-in cartridge pass-through port, Jeff Minter's Virtual Light Machine (VLM) audio-visual synthesizer, and Memory Track save cartridge support for titles such as Battlemorph, Primal Rage, and Myst."),
                CreatePlatform(
                    1026,
                    "Nintendo Wii U",
                    "Wii U",
                    "wiiu",
                    "Nintendo",
                    2012,
                    "Nintendo - Wii U",
                    "Mario Kart 8 (USA)",
                    new[] { "WiiU", "Nintendo Wii U" },
                    new[] { ".wua", ".wux", ".wud", ".rpx" },
                    "Nintendo's first high-definition console introduced asymmetric second-screen gameplay and off-TV streaming via the Wii U GamePad tablet controller. Its first-party library laid the groundwork for the modern era with Mario Kart 8, Splatoon, Super Mario Maker, Xenoblade Chronicles X, and The Legend of Zelda: The Wind Waker HD."),
                CreatePlatform(
                    1027,
                    "Nintendo Virtual Boy",
                    "VB",
                    "vb",
                    "Nintendo",
                    1995,
                    "Nintendo - Virtual Boy",
                    "Virtual Boy Wario Land (Japan, USA)",
                    new[] { "VB" },
                    new[] { ".vb", ".zip" },
                    "Gunpei Yokoi's tabletop 32-bit stereoscopic 3D system used oscillating dual red LED linear arrays and a dual-D-pad controller to render true parallax depth around an NEC V810 RISC processor. Though only 22 official titles were released, Virtual Boy Wario Land, Jack Bros., and Galactic Pinball remain cult favorites."),
                CreatePlatform(
                    1028,
                    "Sega Master System",
                    "SMS",
                    "sms",
                    "Sega",
                    1985,
                    "Sega - Master System - Mark III",
                    "Phantasy Star (USA, Europe)",
                    new[] { "SMS", "Master System", "Mark III" },
                    new[] { ".sms", ".zip", ".7z" },
                    "Evolved from the Japanese Sega Mark III, the 8-bit Master System boasted a Zilog Z80 CPU, rich color hardware, both Sega Card and Mega Cartridge slots, and optional FM Synthesis audio (YM2413). A massive hit across Europe and Brazil, it debuted Phantasy Star, Alex Kidd in Miracle World, Wonder Boy III: The Dragon's Trap, and Master of Darkness."),
                CreatePlatform(
                    1029,
                    "Sega Game Gear",
                    "GG",
                    "gg",
                    "Sega",
                    1990,
                    "Sega - Game Gear",
                    "Sonic The Hedgehog (World)",
                    new[] { "GG", "Game Gear" },
                    new[] { ".gg", ".zip", ".7z" },
                    "Sega's full-color backlit 8-bit handheld shared core architecture with the Master System while expanding the color palette to 4,096 colors in a comfortable landscape grip. Its portable library includes Shinobi, Sonic Chaos, Defenders of Oasis, Ristar, and Tails Adventure."),
                CreatePlatform(
                    1030,
                    "Sony PlayStation 3",
                    "PS3",
                    "ps3",
                    "Sony",
                    2006,
                    "Sony - PlayStation 3",
                    "Demon's Souls (USA)",
                    new[] { "PS3", "Sony PlayStation 3" },
                    new[] { ".iso", ".pkg" },
                    "Built around the multi-core Cell Broadband Engine, NVIDIA RSX 'Reality Synthesizer' GPU, and high-capacity Blu-ray Disc drive, the PlayStation 3 ushered Sony into the HD era and free PlayStation Network online play. Iconic titles include The Last of Us, Demon's Souls, Metal Gear Solid 4: Guns of the Patriots, and Uncharted 2: Among Thieves."),
                CreatePlatform(
                    1031,
                    "Sony PlayStation Vita",
                    "PS Vita",
                    "psvita",
                    "Sony",
                    2011,
                    "Sony - PlayStation Vita",
                    "Persona 4 Golden (USA)",
                    new[] { "Vita", "PSV", "PS Vita" },
                    new[] { ".vpk", ".zip" },
                    "Featuring a vibrant 5-inch OLED display (on original PCH-1000 models), dual analog sticks, front touchscreen, and rear touchpad powered by a quad-core ARM Cortex-A9 CPU, the PlayStation Vita became a beloved haven for JRPGs and indie classics led by Persona 4 Golden, Gravity Rush, Tearaway, and Uncharted: Golden Abyss."),
                CreatePlatform(
                    1032,
                    "Microsoft Xbox",
                    "Xbox",
                    "xbox",
                    "Microsoft",
                    2001,
                    "Microsoft - Xbox",
                    "Halo - Combat Evolved (USA)",
                    new[] { "Original Xbox", "OG Xbox" },
                    new[] { ".iso", ".xiso" },
                    "Microsoft's debut sixth-generation console brought PC-class architecture to the living room with a 733 MHz Intel Pentium III CPU, custom NVIDIA NV2A GPU, built-in internal hard drive for save data and custom soundtracks, and broadband Ethernet for Xbox Live. Home to Halo: Combat Evolved, Ninja Gaiden Black, Panzer Dragoon Orta, and Star Wars: Knights of the Old Republic."),
                CreatePlatform(
                    1033,
                    "Microsoft Xbox 360",
                    "Xbox 360",
                    "xbox360",
                    "Microsoft",
                    2005,
                    "Microsoft - Xbox 360",
                    "Halo 3 (USA)",
                    new[] { "X360", "360" },
                    new[] { ".iso", ".xex", ".god" },
                    "Powered by a triple-core IBM PowerPC 'Xenon' CPU and ATI 'Xenos' GPU with unified shaders, the Xbox 360 defined modern online multiplayer, Achievements, and digital indie distribution via Xbox Live Arcade. Its acclaim spans Halo 3, Gears of War, Forza Horizon, Lost Odyssey, and Red Dead Redemption."),
                CreatePlatform(
                    1034,
                    "Atari 2600",
                    "2600",
                    "atari2600",
                    "Atari",
                    1977,
                    "Atari - 2600",
                    "Pitfall! - Pitfall Harry's Jungle Adventure (USA)",
                    new[] { "2600", "VCS" },
                    new[] { ".a26", ".bin", ".zip" },
                    "Originally launched in 1977 as the Atari Video Computer System (VCS), the Atari 2600 popularized microprocessor-based ROM cartridges and the iconic single-button CX40 joystick. With just 128 bytes of RAM on its MOS 6507/TIA chipset, developers crafted enduring classics like Pitfall!, Adventure, Yars' Revenge, River Raid, and Space Invaders."),
                CreatePlatform(
                    1035,
                    "Atari 7800",
                    "7800",
                    "atari7800",
                    "Atari",
                    1986,
                    "Atari - 7800",
                    "Food Fight (USA)",
                    new[] { "7800" },
                    new[] { ".a78", ".bin", ".zip" },
                    "Designed by General Computer Corporation with full hardware backward compatibility for Atari 2600 cartridges, the Atari 7800 ProSystem used its custom MARIA graphics chip to move dozens of colorful sprites simultaneously without flicker in arcade hits like Food Fight, Centipede, Ballblazer, and Ninja Golf."),
                CreatePlatform(
                    1036,
                    "Atari Lynx",
                    "Lynx",
                    "lynx",
                    "Atari",
                    1989,
                    "Atari - Lynx",
                    "California Games (USA, Europe)",
                    new[] { "Lynx" },
                    new[] { ".lnx", ".zip" },
                    "Originally engineered by Epyx as the 'Handy', the Atari Lynx was the world's first handheld console with a color backlit LCD, hardware sprite scaling and distortion, ambidextrous flip-screen play, and up to 17-player ComLynx networking. Highlights include California Games, Chip's Challenge, Todd's Adventures in Slime World, and Blue Lightning."),
                CreatePlatform(
                    1037,
                    "Atari Jaguar",
                    "Jaguar",
                    "jaguar",
                    "Atari",
                    1993,
                    "Atari - Jaguar",
                    "Alien vs Predator (World)",
                    new[] { "Jaguar" },
                    new[] { ".j64", ".jag", ".zip" },
                    "Marketed as the first 64-bit home console, the Atari Jaguar utilized a multi-chip architecture featuring the custom 'Tom' and 'Jerry' RISC processors alongside a Motorola 68000 controller. Its library is headlined by Jeff Minter's Tempest 2000, Rebellion's Alien vs Predator, Rayman, and Iron Soldier."),
                CreatePlatform(
                    1038,
                    "SNK Neo Geo",
                    "Neo Geo",
                    "neogeo",
                    "SNK",
                    1990,
                    "SNK - Neo Geo",
                    "Metal Slug 3 (World)",
                    new[] { "AES", "MVS", "Neo-Geo" },
                    new[] { ".zip", ".7z", ".neo" },
                    "SNK's legendary 24-bit arcade and home console platform (spanning MVS arcade cabinets and AES home cartridges) paired a Motorola 68000 CPU and Z80 audio processor with massive multi-hundred-megabit ROM cartridges. Revered for peerless 2D pixel art in Metal Slug, The King of Fighters '98, Garou: Mark of the Wolves, and Samurai Shodown II."),
                CreatePlatform(
                    1039,
                    "SNK Neo Geo Pocket Color",
                    "NGPC",
                    "ngpc",
                    "SNK",
                    1999,
                    "SNK - Neo Geo Pocket Color",
                    "SNK vs. Capcom - The Match of the Millennium (World)",
                    new[] { "NGPC" },
                    new[] { ".ngc", ".zip", ".7z" },
                    "SNK's 16-bit color handheld (powered by a Toshiba TLCS-900/H CPU) is celebrated for its crisp reflective screen, 40-hour battery life, and tactile microswitch 8-way thumbstick. Its compact library boasts masterpieces like SNK vs. Capcom: The Match of the Millennium, Sonic the Hedgehog Pocket Adventure, and Metal Slug: 1st & 2nd Mission."),
                CreatePlatform(
                    1040,
                    "Bandai WonderSwan Color",
                    "WSC",
                    "wonderswan",
                    "Bandai",
                    2000,
                    "Bandai - WonderSwan Color",
                    "Final Fantasy (Japan)",
                    new[] { "WSC", "WonderSwan Color" },
                    new[] { ".wsc", ".zip", ".7z" },
                    "Conceived by Game Boy creator Gunpei Yokoi's company Koto Laboratory and published by Bandai in Japan, the WonderSwan Color expanded the original monochrome handheld with color graphics and increased RAM on a single AA battery. Famous for Squaresoft's remakes of Final Fantasy I, II, and IV, Judgement Silversword, and Golden Axe."),
                CreatePlatform(
                    1041,
                    "3DO Interactive Multiplayer",
                    "3DO",
                    "3do",
                    "The 3DO Company",
                    1993,
                    "The 3DO Company - 3DO",
                    "Road Rash (USA)",
                    new[] { "3DO", "3DO Interactive Multiplayer", "The 3DO Company - 3DO" },
                    new[] { ".chd", ".iso", ".cue", ".bin" },
                    "Conceived by EA founder Trip Hawkins and licensed to Panasonic, Sanyo, and GoldStar, the 3DO Interactive Multiplayer brought 32-bit CD-ROM gaming into living rooms in 1993. Remembered for Road Rash, Star Control II, Need for Speed, and Return Fire."),
                CreatePlatform(
                    1042,
                    "Atari 5200",
                    "5200",
                    "atari5200",
                    "Atari",
                    1982,
                    "Atari - 5200",
                    "Missile Command (USA)",
                    new[] { "Atari 5200", "A5200", "5200" },
                    new[] { ".a52", ".bin", ".zip" },
                    "Atari's 1982 SuperSystem adapted the Atari 400/800 home computer architecture into a dedicated home console with enhanced ANTIC/GTIA graphics and four-port analog controllers. Notable for faithful arcade ports including Star Raiders, Missile Command, and Berzerk."),
                CreatePlatform(
                    1043,
                    "ColecoVision",
                    "ColecoVision",
                    "colecovision",
                    "Coleco",
                    1982,
                    "Coleco - ColecoVision",
                    "Donkey Kong (USA, Europe)",
                    new[] { "ColecoVision", "Coleco" },
                    new[] { ".col", ".rom", ".bin", ".zip" },
                    "Powered by a Zilog Z80A CPU and Texas Instruments TMS9918A video chip, ColecoVision delivered near-arcade-quality visuals in 1982 with its iconic Donkey Kong pack-in, Expansion Module #1 Atari 2600 adapter, and hits like Zaxxon and Smurf: Rescue in Gargamel's Castle."),
                CreatePlatform(
                    1044,
                    "Mattel Intellivision",
                    "Intellivision",
                    "intellivision",
                    "Mattel",
                    1979,
                    "Mattel - Intellivision",
                    "Astrosmash (USA, Europe)",
                    new[] { "Intellivision", "Mattel Intellivision", "INTV" },
                    new[] { ".int", ".rom", ".bin", ".zip" },
                    "Mattel's 16-bit Intellivision pioneered realistic sports simulations, voice synthesis with the Intellivoice module, and deep strategy titles like Utopia, Tron: Deadly Discs, and Advanced Dungeons & Dragons."),
                CreatePlatform(
                    1045,
                    "GCE Vectrex",
                    "Vectrex",
                    "vectrex",
                    "GCE",
                    1982,
                    "GCE - Vectrex",
                    "Mine Storm (World)",
                    new[] { "Vectrex", "GCE Vectrex" },
                    new[] { ".vec", ".gam", ".bin", ".zip" },
                    "The only home console with a built-in monochrome vector CRT monitor, the GCE Vectrex rendered razor-sharp glowing vector graphics without pixelation, complete with translucent color screen overlays and built-in Mine Storm."),
                CreatePlatform(
                    1046,
                    "NEC PC-FX",
                    "PC-FX",
                    "pcfx",
                    "NEC",
                    1994,
                    "NEC - PC-FX",
                    "Team Innocent - The Point of No Return (Japan)",
                    new[] { "PC-FX", "NEC PC-FX" },
                    new[] { ".chd", ".cue", ".ccd", ".iso" },
                    "NEC's 32-bit CD-ROM successor to the PC Engine/TurboGrafx-16 featured a tower-PC form factor and hardware Motion JPEG playback for full-motion video RPGs, visual novels, and shooters like Zenki FX and Chip-Chan Kick!."),
                CreatePlatform(
                    1047,
                    "Nintendo Pokemon Mini",
                    "Pokemon Mini",
                    "pokemonmini",
                    "Nintendo",
                    2001,
                    "Nintendo - Pokemon Mini",
                    "Pokemon Party Mini (USA)",
                    new[] { "Pokemon Mini", "Pokemini" },
                    new[] { ".min", ".zip" },
                    "Nintendo's ultra-compact handheld cartridge system—smaller than a deck of cards—featured a monochrome LCD, built-in rumble, real-time clock, shock sensor, and infrared link for bite-sized Pokemon minigames."),
                CreatePlatform(
                    1048,
                    "Magnavox Odyssey 2",
                    "Odyssey 2",
                    "odyssey2",
                    "Magnavox",
                    1978,
                    "Magnavox - Odyssey2",
                    "K.C. Munchkin! (USA)",
                    new[] { "Odyssey 2", "Magnavox Odyssey 2", "Odyssey2", "Videopac" },
                    new[] { ".bin", ".o2", ".zip" },
                    "Known as the Philips Videopac G7000 in Europe, the Magnavox Odyssey 2 paired a full alphanumeric membrane keyboard with cartridge gaming and optional The Voice speech synthesis for classics like K.C. Munchkin! and Quest for the Rings."),
                CreatePlatform(
                    1049,
                    "Fairchild Channel F",
                    "Channel F",
                    "channelf",
                    "Fairchild",
                    1976,
                    "Fairchild - Channel F",
                    "Videocart-01 - Tic-Tac-Toe + Shooting Gallery + Doodle + Quadra-Doodle (USA)",
                    new[] { "Channel F", "Fairchild Channel F" },
                    new[] { ".chf", ".bin", ".zip" },
                    "Released in 1976 as the first programmable ROM cartridge video game console, the Fairchild Channel F introduced the pause button, microprocessor-driven AI, and 8-way twistable joystick controllers."),
                CreatePlatform(
                    1050,
                    "Philips CD-i",
                    "CD-i",
                    "cdi",
                    "Philips",
                    1991,
                    "Philips - CD-i",
                    "Hotel Mario (USA)",
                    new[] { "CD-i", "Philips CD-i", "CDi" },
                    new[] { ".chd", ".cue", ".iso", ".bin" },
                    "Philips' interactive multimedia CD player gained cult fame in gaming history for its full-motion video titles and licensed Nintendo collaborations including Hotel Mario, Link: The Faces of Evil, and Zelda: The Wand of Gamelon."),
                CreatePlatform(
                    1051,
                    "Nintendo WiiWare",
                    "WiiWare",
                    "wiiware",
                    "Nintendo",
                    2008,
                    "Nintendo - Wii (Digital)",
                    "Cave Story (USA) (WiiWare)",
                    new[] { "WiiWare", "Wii eShop", "Nintendo WiiWare", "Wii Shop Channel" },
                    new[] { ".wad", ".zip" },
                    "Nintendo's Wii Shop Channel digital storefront delivered original downloadable WiiWare games and Virtual Console classics directly to the Wii's internal storage, featuring highlights such as Cave Story, World of Goo, LostWinds, and Mega Man 9."),
                CreatePlatform(
                    1052,
                    "Nintendo Wii U eShop",
                    "Wii U eShop",
                    "wiiueshop",
                    "Nintendo",
                    2012,
                    "Nintendo - Wii U (Digital)",
                    "Fast Racing NEO (USA) (eShop)",
                    new[] { "Wii U eShop", "WiiU eShop", "Nintendo Wii U eShop", "Wii U Digital" },
                    new[] { ".wua", ".wux", ".wud", ".rpx", ".zip" },
                    "The Nintendo Wii U eShop offered digital-only indie and first-party releases alongside Virtual Console titles, highlighted by Fast Racing NEO, Pullblox World, NES Remix, and Shovel Knight."),
                CreatePlatform(
                    1053,
                    "Nintendo DSi Shop",
                    "DSiWare",
                    "dsiware",
                    "Nintendo",
                    2008,
                    "Nintendo - Nintendo DSi",
                    "Shantae - Risky's Revenge (USA) (DSiWare)",
                    new[] { "DSiWare", "DSi Shop", "Nintendo DSi Shop", "Nintendo DSiWare" },
                    new[] { ".nds", ".dsi", ".zip", ".7z" },
                    "Nintendo's DSiWare storefront brought downloadable bite-sized and full-featured experiences to the Nintendo DSi and 3DS family, including Shantae: Risky's Revenge, Mario vs. Donkey Kong: Minis March Again!, and Boxlife."),
                CreatePlatform(
                    1054,
                    "Nintendo 3DS eShop",
                    "3DS eShop",
                    "3dseshop",
                    "Nintendo",
                    2011,
                    "Nintendo - Nintendo 3DS (Digital)",
                    "Pushmo (USA) (eShop)",
                    new[] { "3DS eShop", "Nintendo 3DS eShop", "3DS Digital", "eShop 3DS" },
                    new[] { ".cia", ".3ds", ".cci", ".zip" },
                    "The Nintendo 3DS eShop hosted hundreds of digital-exclusive games, 3D Classics, and indie standouts such as Pushmo, BoxBoy!, Attack of the Friday Monsters!, and SteamWorld Dig."),
                CreatePlatform(
                    1055,
                    "Nintendo Switch eShop",
                    "Switch eShop",
                    "switcheshop",
                    "Nintendo",
                    2017,
                    "Nintendo - Switch",
                    "Golf Story (World) (eShop)",
                    new[] { "Switch eShop", "Nintendo Switch eShop", "NSW eShop", "Switch Digital" },
                    new[] { ".nsp", ".nsz" },
                    "The Nintendo Switch eShop serves as Nintendo's digital marketplace for Switch, featuring digital-first indie darlings and eShop exclusives including Golf Story, Tetris 99, Snipperclips, and Baba Is You."),
                CreatePlatform(
                    1056,
                    "SNK Neo Geo CD",
                    "Neo Geo CD",
                    "neogeocd",
                    "SNK",
                    1994,
                    "SNK - Neo Geo CD",
                    "Metal Slug (World)",
                    new[] { "Neo Geo CD", "SNK Neo Geo CD", "NGCD", "NeoGeo CD" },
                    new[] { ".chd", ".cue", ".bin", ".iso", ".zip", ".7z" },
                    "SNK's CD-ROM home console brought AES-grade 24-bit fighting and action titles to affordable optical media with arranged CD-DA soundtracks and console-exclusive modes in Ironclad, Samurai Shodown RPG, and Crossed Swords II."),
                CreatePlatform(
                    1057,
                    "NEC PC Engine SuperGrafx",
                    "SuperGrafx",
                    "supergrafx",
                    "NEC",
                    1989,
                    "NEC - PC Engine SuperGrafx",
                    "Ghouls'n Ghosts (Japan)",
                    new[] { "SuperGrafx", "PC Engine SuperGrafx", "NEC PC Engine SuperGrafx", "SGX" },
                    new[] { ".sgx", ".pce", ".zip", ".7z" },
                    "An upgraded 16-bit-graphics successor to NEC's PC Engine featuring twin HuC6270 video display controllers and expanded RAM. Released exclusively in Japan with seven dedicated titles including Dai Makaimura (Ghouls'n Ghosts) and Aldynes."),
                CreatePlatform(
                    1058,
                    "Bandai WonderSwan",
                    "WS",
                    "ws",
                    "Bandai",
                    1999,
                    "Bandai - WonderSwan",
                    "Gunpey (Japan)",
                    new[] { "WonderSwan", "Bandai WonderSwan", "WS" },
                    new[] { ".ws", ".zip", ".7z" },
                    "Bandai's original 16-bit monochrome LCD handheld designed by Gunpei Yokoi's Koto Laboratory featured ambidextrous horizontal/vertical play and 40-hour single-AA battery life across exclusives like Gunpey, Klonoa: Moonlight Museum, and Makaimura for WonderSwan."),
                CreatePlatform(
                    1059,
                    "SNK Neo Geo Pocket",
                    "NGP",
                    "ngp",
                    "SNK",
                    1998,
                    "SNK - Neo Geo Pocket",
                    "King of Fighters R-1 (Japan, Europe)",
                    new[] { "Neo Geo Pocket", "SNK Neo Geo Pocket", "NGP" },
                    new[] { ".ngp", ".zip", ".7z" },
                    "SNK's original 16-bit monochrome handheld introduced the signature microswitch 'clicky stick' before being succeeded by the Color model, featuring dedicated monochrome titles like King of Fighters R-1, Samurai Shodown!, and Melonchan's Growth Diary."),
                CreatePlatform(
                    1060,
                    "Sega SG-1000",
                    "SG-1000",
                    "sg1000",
                    "Sega",
                    1983,
                    "Sega - SG-1000",
                    "Girl's Garden (Japan)",
                    new[] { "SG-1000", "Sega SG-1000", "SC-3000" },
                    new[] { ".sg", ".sc", ".sf7", ".bin", ".zip", ".7z" },
                    "Released on the same day as Nintendo's Famicom in 1983, Sega's first cartridge home console used a Zilog Z80 CPU and TMS9918 video processor, laying the technical foundation for the Master System and Game Gear."),
                CreatePlatform(
                    1061,
                    "Commodore Amiga CD32",
                    "CD32",
                    "cd32",
                    "Commodore",
                    1993,
                    "Commodore - CD32",
                    "Microcosm (Europe)",
                    new[] { "Amiga CD32", "Commodore CD32", "CD32" },
                    new[] { ".chd", ".cue", ".bin", ".iso", ".zip", ".7z" },
                    "Released in 1993 as Europe's first 32-bit CD-ROM home game console, the Amiga CD32 paired Commodore's AGA chipset with an Akiko chunky-to-planar co-processor for titles like Banshee, Super Stardust, and Liberation: Captive 2."),
                CreatePlatform(
                    1062,
                    "Sega Pico",
                    "Pico",
                    "pico",
                    "Sega",
                    1993,
                    "Sega - PICO",
                    "Sonic Gameworld (USA)",
                    new[] { "Sega Pico", "Pico", "Sega - PICO" },
                    new[] { ".md", ".bin", ".zip", ".7z" },
                    "Built upon Sega Genesis/Mega Drive hardware inside a book-shaped console with stylus-sensitive storybooks, the Sega Pico delivered interactive edutainment titles starring Sonic, Mickey Mouse, and Pokemon."),
                CreatePlatform(
                    1063,
                    "Sega Advanced Pico Beena",
                    "Beena",
                    "beena",
                    "Sega",
                    2005,
                    "Sega - Beena",
                    "Soreike! Anpanman - Wakuwaku Eigo Game! (Japan)",
                    new[] { "Beena", "Sega Beena", "Advanced Pico Beena" },
                    new[] { ".bin", ".rom", ".zip", ".7z" },
                    "Sega Toys' ARM7-powered successor to the Sega Pico featured wireless dual-stylus storybooks and SD card expansion for educational titles across Japan."),
                CreatePlatform(
                    1064,
                    "Emerson Arcadia 2001",
                    "Arcadia 2001",
                    "arcadia2001",
                    "Emerson",
                    1982,
                    "Emerson - Arcadia 2001",
                    "Cat Trax (USA, Europe)",
                    new[] { "Arcadia 2001", "Emerson Arcadia 2001", "Leisure Vision" },
                    new[] { ".bin", ".rom", ".zip", ".7z" },
                    "A compact second-generation Signetics 2650-based console licensed internationally under dozens of variants (including Schmidt TVG-2000 and Bandai Arcadia), notable for crisp arcade-style color cartridges."),
                CreatePlatform(
                    1065,
                    "Epoch Super Cassette Vision",
                    "SCV",
                    "scv",
                    "Epoch",
                    1984,
                    "Epoch - Super Cassette Vision",
                    "Lupin III (Japan)",
                    new[] { "Super Cassette Vision", "Epoch Super Cassette Vision", "SCV" },
                    new[] { ".bin", ".rom", ".zip", ".7z" },
                    "Epoch's 1984 Japanese and European third-generation home console built on an NEC uPD7801G CPU featured surprisingly capable multi-color sprite hardware and licensed Dragon Ball and Lupin III cartridges."),
                CreatePlatform(
                    1066,
                    "Epoch Cassette Vision",
                    "Cassette Vision",
                    "cassettevision",
                    "Epoch",
                    1981,
                    "Epoch - Cassette Vision",
                    "Kikori no Yosaku (Japan)",
                    new[] { "Cassette Vision", "Epoch Cassette Vision" },
                    new[] { ".bin", ".rom", ".zip", ".7z" },
                    "Japan's best-selling pre-Famicom programmable cartridge console housed a custom NEC processor directly inside each cartridge while keeping switches and dials on the console body."),
                CreatePlatform(
                    1067,
                    "Casio Loopy",
                    "Loopy",
                    "loopy",
                    "Casio",
                    1995,
                    "Casio - Loopy",
                    "Anime Land (Japan)",
                    new[] { "Casio Loopy", "Loopy" },
                    new[] { ".bin", ".rom", ".zip", ".7z" },
                    "Casio's unique 32-bit SuperH SH-1 console released in Japan in 1995 featured a built-in thermal color sticker printer, catering to creative, fashion, and romance simulation software."),
                CreatePlatform(
                    1068,
                    "Casio PV-1000",
                    "PV-1000",
                    "pv1000",
                    "Casio",
                    1983,
                    "Casio - PV-1000",
                    "Pooyan (Japan)",
                    new[] { "Casio PV-1000", "PV-1000" },
                    new[] { ".bin", ".rom", ".zip", ".7z" },
                    "Casio's short-lived 1983 Z80-powered home console delivered faithful conversions of early arcade hits like Pooyan, Tutankham, and Dig Dug during its brief Japanese run."),
                CreatePlatform(
                    1069,
                    "Funtech Super A'Can",
                    "Super A'Can",
                    "superacan",
                    "Funtech",
                    1995,
                    "Funtech - Super Acan",
                    "Sango Fighter (Taiwan)",
                    new[] { "Super A'Can", "Funtech Super Acan", "Funtech Super A'Can", "Super Acan" },
                    new[] { ".bin", ".rom", ".zip", ".7z" },
                    "Engineered in Taiwan with a Motorola 68000 and 6502 co-processor, Funtech's 1995 16-bit console supported 32,768 simultaneous colors and released twelve sought-after Taiwanese exclusives."),
                CreatePlatform(
                    1070,
                    "Interton VC 4000",
                    "VC 4000",
                    "vc4000",
                    "Interton",
                    1978,
                    "Interton - VC 4000",
                    "Invaders (Europe)",
                    new[] { "VC 4000", "Interton VC 4000" },
                    new[] { ".bin", ".rom", ".zip", ".7z" },
                    "Germany's landmark 1978 8-bit Signetics 2650 home console spawned numerous European compatibles across the Radofin/Acetronic family and featured keypad controllers for strategy and action games."),
                CreatePlatform(
                    1071,
                    "RCA Studio II",
                    "Studio II",
                    "studio2",
                    "RCA",
                    1977,
                    "RCA - Studio II",
                    "Space War (USA)",
                    new[] { "RCA Studio II", "Studio II", "RCA - Studio II" },
                    new[] { ".st2", ".bin", ".rom", ".zip", ".7z" },
                    "Released in early 1977 on the RCA CDP1802 COSMAC microprocessor, the Studio II utilized dual integrated 10-key keypads and monochrome RF graphics alongside five built-in games."),
                CreatePlatform(
                    1072,
                    "Amstrad GX4000",
                    "GX4000",
                    "gx4000",
                    "Amstrad",
                    1990,
                    "Amstrad - GX4000",
                    "Burnin' Rubber (Europe)",
                    new[] { "Amstrad GX4000", "GX4000" },
                    new[] { ".cpr", ".bin", ".zip", ".7z" },
                    "Amstrad's 1990 entry into the European cartridge console market packed the enhanced 4,096-color CPC Plus ASIC graphics and DMA sound hardware into a dedicated plug-and-play console."),
                CreatePlatform(
                    1073,
                    "Philips Videopac+ G7400",
                    "Videopac+",
                    "videopacplus",
                    "Philips",
                    1983,
                    "Philips - Videopac+",
                    "Pick Axe Pete+ (Europe)",
                    new[] { "Videopac+", "Philips Videopac+", "G7400", "Odyssey 3" },
                    new[] { ".bin", ".o2", ".zip", ".7z" },
                    "Philips' enhanced European successor to the Odyssey 2 / Videopac G7000 added an EF9340/EF9341 co-processor for high-resolution multi-color background graphics on compatible '+' cartridges."),
                CreatePlatform(
                    1074,
                    "VTech CreatiVision",
                    "CreatiVision",
                    "creativision",
                    "VTech",
                    1981,
                    "VTech - CreatiVision",
                    "Sonic Invader (Europe)",
                    new[] { "CreatiVision", "VTech CreatiVision", "FunVision", "Laser 2001" },
                    new[] { ".rom", ".bin", ".zip", ".7z" },
                    "VTech's 1981 6502/TMS9918 hybrid console combined dual joystick-keypad controllers with color arcade cartridges and optional computer expansion across Europe, Australia, and Asia."),
                CreatePlatform(
                    1075,
                    "VTech V.Smile",
                    "V.Smile",
                    "vsmile",
                    "VTech",
                    2004,
                    "VTech - V.Smile",
                    "Spider-Man & Friends - Secret Missions (USA)",
                    new[] { "V.Smile", "VTech V.Smile", "VSmile" },
                    new[] { ".bin", ".rom", ".zip", ".7z" },
                    "Designed around a 16-bit Sunplus SPG microprocessor, the VTech V.Smile brought interactive Smartridge educational adventures featuring Spider-Man, Toy Story, and Scooby-Doo to millions of homes."),
                CreatePlatform(
                    1076,
                    "Zeebo",
                    "Zeebo",
                    "zeebo",
                    "Tectoy / Qualcomm",
                    2009,
                    "Mobile - Zeebo",
                    "Zeebo Extreme - Baja (Brazil)",
                    new[] { "Zeebo", "Mobile - Zeebo" },
                    new[] { ".bin", ".zip", ".7z" },
                    "Developed by Tectoy and Qualcomm for emerging markets in Brazil and Mexico, the Zeebo delivered digital-only BREW console games over built-in 3G cellular connectivity."),
                CreatePlatform(
                    1077,
                    "Konami Picno",
                    "Picno",
                    "picno",
                    "Konami",
                    1992,
                    "Konami - Picno",
                    "Shirayukihime Monogatari (Japan)",
                    new[] { "Picno", "Konami Picno" },
                    new[] { ".bin", ".rom", ".zip", ".7z" },
                    "Konami's 1992 Japanese touch-pen creative and educational console allowed young players to draw, paint, and explore interactive story cartridges on a television."),
                CreatePlatform(
                    1078,
                    "Microsoft Xbox 360 Digital",
                    "Xbox 360 Digital",
                    "xbox360digital",
                    "Microsoft",
                    2005,
                    "Microsoft - Xbox 360 (Digital)",
                    "Geometry Wars - Retro Evolved (World) (XBLA)",
                    new[] { "Xbox 360 Digital", "Xbox Live Arcade", "XBLA", "Xbox 360 (Digital)" },
                    new[] { ".xex", ".god", ".iso", ".zip", ".7z" },
                    "Covering Microsoft's Xbox Live Arcade, Games on Demand, and digital title update packages, the Xbox 360 Digital catalog preserves landmark digital-first classics including Geometry Wars, Braid, Shadow Complex, and Castlevania: Harmony of Despair."),
                CreatePlatform(
                    1079,
                    "Sony PlayStation 3 PSN",
                    "PS3 PSN",
                    "ps3psn",
                    "Sony",
                    2006,
                    "Sony - PlayStation 3 (PSN)",
                    "Journey (USA) (PSN)",
                    new[] { "PS3 PSN", "PlayStation 3 PSN", "Sony PlayStation 3 (PSN)" },
                    new[] { ".pkg", ".rap", ".zip", ".7z" },
                    "Sony's PlayStation Network digital catalog for PS3 features digital-only releases, PSN exclusives, and HD downloadable titles led by Journey, Tokyo Jungle, Super Stardust HD, and Scott Pilgrim vs. The World."),
                CreatePlatform(
                    1080,
                    "Sony PlayStation Portable PSN",
                    "PSP PSN",
                    "psppsn",
                    "Sony",
                    2008,
                    "Sony - PlayStation Portable (PSN)",
                    "Patapon 3 (USA) (PSN)",
                    new[] { "PSP PSN", "PlayStation Portable PSN", "Sony PlayStation Portable (PSN)" },
                    new[] { ".pkg", ".pbp", ".iso", ".cso", ".zip", ".7z" },
                    "Covering digital PlayStation Store releases and PSP Minis distributed directly via PlayStation Network, the PSP PSN library includes LocoRoco, Patapon, PixelJunk Monsters Deluxe, and digital-only localizations."),
                CreatePlatform(
                    1081,
                    "Watara Supervision",
                    "Supervision",
                    "supervision",
                    "Watara",
                    1992,
                    "Watara - Supervision",
                    "Crystball (USA, Europe)",
                    new[] { "Supervision", "Watara Supervision", "QuickShot Supervision" },
                    new[] { ".sv", ".bin", ".zip", ".7z" },
                    "Released as a budget rival to the Nintendo Game Boy powered by a 65C02 CPU and larger 4-shade monochrome LCD, the Watara Supervision offered a tiltable screen and budget hits like Crystball and Sonny X'Press."),
                CreatePlatform(
                    1082,
                    "Tiger Game.com",
                    "Game.com",
                    "gamecom",
                    "Tiger Electronics",
                    1997,
                    "Tiger - Game.com",
                    "Lights Out (USA)",
                    new[] { "Game.com", "Tiger Game.com", "GameCom" },
                    new[] { ".tgc", ".bin", ".zip", ".7z" },
                    "Pioneering a touchscreen stylus interface, dual cartridge slots, and an internet modem cartridge years ahead of modern smartphones, Tiger's Game.com featured licensed conversions of Resident Evil 2, Sonic Jam, and Duke Nukem 3D."),
                CreatePlatform(
                    1083,
                    "Entex Adventure Vision",
                    "Adventure Vision",
                    "adventurevision",
                    "Entex",
                    1982,
                    "Entex - Adventure Vision",
                    "Space Force (USA)",
                    new[] { "Adventure Vision", "Entex Adventure Vision" },
                    new[] { ".bin", ".rom", ".zip", ".7z" },
                    "Entex's self-contained tabletop cartridge system used a single 40-LED array and spinning mirror inside a futuristic visor to display glowing red raster graphics across four arcade-inspired cartridges."),
                CreatePlatform(
                    1084,
                    "Hartung Game Master",
                    "Game Master",
                    "gamemaster",
                    "Hartung",
                    1990,
                    "Hartung - Game Master",
                    "Falling Block (Europe)",
                    new[] { "Game Master", "Hartung Game Master", "Systema 2000" },
                    new[] { ".bin", ".rom", ".zip", ".7z" },
                    "Hartung's rare European handheld console used a built-in low-resolution dot-matrix LCD and oversized cartridges, distributed across Europe under brands including Systema 2000 and Delplay."),
                CreatePlatform(
                    1085,
                    "GamePark GP32",
                    "GP32",
                    "gp32",
                    "GamePark",
                    2001,
                    "GamePark - GP32",
                    "Astonishia Story R (Korea)",
                    new[] { "GP32", "GamePark GP32" },
                    new[] { ".smc", ".fxe", ".gxb", ".bin", ".zip", ".7z" },
                    "South Korea's open-architecture 32-bit ARM9 handheld utilized SmartMedia cards for both commercial Korean releases like Astonishia Story R and Mill, and a thriving early homebrew scene."),
                CreatePlatform(
                    1086,
                    "Arduboy",
                    "Arduboy",
                    "arduboy",
                    "Arduboy Inc.",
                    2016,
                    "Arduboy Inc - Arduboy",
                    "MicroCity (World)",
                    new[] { "Arduboy", "Arduboy Inc - Arduboy" },
                    new[] { ".hex", ".arduboy", ".zip", ".7z" },
                    "Credit-card-sized open-source miniature handheld powered by an ATmega32u4 microcontroller and sharp 128x64 monochrome OLED display with hundreds of community-built arcade and puzzle games."),
                CreatePlatform(
                    1087,
                    "Nintendo Game & Watch",
                    "Game & Watch",
                    "gameandwatch",
                    "Nintendo",
                    1980,
                    "Handheld Electronic Game",
                    "Ball (World)",
                    new[] { "Game & Watch", "Nintendo Game & Watch", "Handheld Electronic Game" },
                    new[] { ".mgw", ".gnw", ".zip", ".7z" },
                    "Gunpei Yokoi's iconic 1980–1991 series of microprocessor-driven segmented LCD electronic games that debuted Donkey Kong's D-pad, Balloon Fight, Oil Panic, and Mr. Game & Watch."),
                CreatePlatform(
                    1088,
                    "LeapFrog Leapster",
                    "Leapster",
                    "leapster",
                    "LeapFrog",
                    2003,
                    "LeapFrog - Leapster Learning Game System",
                    "Sonic X (USA)",
                    new[] { "Leapster", "LeapFrog Leapster", "Leapster Learning Game System" },
                    new[] { ".bin", ".rom", ".zip", ".7z" },
                    "LeapFrog's touchscreen ARM educational handheld launched in 2003 with stylus mini-games and licensed learning cartridges starring Sonic X, Spider-Man, and SpongeBob SquarePants."),
                CreatePlatform(
                    1089,
                    "Benesse Pocket Challenge V2",
                    "Pocket Challenge V2",
                    "pocketchallengev2",
                    "Benesse",
                    2000,
                    "Benesse - Pocket Challenge V2",
                    "Shinken Zemi Chuu-1 Kouza - Eigo - New Horizon Taiou (Japan)",
                    new[] { "Pocket Challenge V2", "Benesse Pocket Challenge V2" },
                    new[] { ".pc2", ".ws", ".bin", ".zip", ".7z" },
                    "Built upon WonderSwan monochrome hardware specifically for Benesse's Japanese Shinken Zemi correspondence learning courses with vertical/horizontal study cartridges."),
                CreatePlatform(
                    1090,
                    "Bandai Sufami Turbo",
                    "Sufami Turbo",
                    "sufamiturbo",
                    "Bandai",
                    1996,
                    "Nintendo - Sufami Turbo",
                    "SD Ultra Battle - Ultraman Densetsu (Japan)",
                    new[] { "Sufami Turbo", "Bandai Sufami Turbo", "Nintendo Sufami Turbo" },
                    new[] { ".st", ".sfc", ".smc", ".zip", ".7z" },
                    "Bandai's compact Super Famicom cartridge add-on featured twin mini-cartridge slots allowing two games (including SD Gundam Generations and poi-style linkable releases) to share saves and characters."),
                CreatePlatform(
                    1091,
                    "Nintendo e-Reader",
                    "e-Reader",
                    "ereader",
                    "Nintendo",
                    2001,
                    "Nintendo - e-Reader",
                    "Mario Party-e (USA)",
                    new[] { "e-Reader", "Nintendo e-Reader", "Card e-Reader" },
                    new[] { ".raw", ".bin", ".gba", ".zip", ".7z" },
                    "Nintendo's optical dot-code card scanner peripheral for Game Boy Advance unlocked NES classics, Super Mario Advance 4 bonus levels, Animal Crossing patterns, and standalone Pokemon mini-games."),
                CreatePlatform(
                    1092,
                    "Panic Playdate",
                    "Playdate",
                    "playdate",
                    "Panic",
                    2022,
                    string.Empty,
                    string.Empty,
                    new[] { "Playdate", "Panic Playdate" },
                    new[] { ".pdx", ".zip", ".7z" },
                    "Panic's pocket-sized yellow handheld with a high-contrast 1-bit monochrome screen and signature mechanical crank for indie and seasonal digital games."),
                CreatePlatform(
                    1093,
                    "PICO-8",
                    "PICO-8",
                    "pico8",
                    "Lexaloffle Games",
                    2015,
                    "PICO-8",
                    "Celeste",
                    new[] { "PICO-8", "pico8" },
                    new[] { ".p8", ".p8.png", ".zip", ".7z" },
                    "Lexaloffle's fantasy console for making, sharing, and playing tiny 128x128 16-color cartridges with built-in Lua code, sprite, map, and chiptune editors."),
                CreatePlatform(
                    1094,
                    "TIC-80",
                    "TIC-80",
                    "tic80",
                    "Nesbox",
                    2017,
                    "TIC-80",
                    string.Empty,
                    new[] { "TIC-80", "tic80" },
                    new[] { ".tic", ".zip", ".7z" },
                    "Open-source fantasy computer supporting 240x136 16-color cartridges written in Lua, MoonScript, JavaScript, Ruby, Wren, or Fennel."),
                CreatePlatform(
                    1095,
                    "Pokitto",
                    "Pokitto",
                    "pokitto",
                    "Pokitto Oy",
                    2017,
                    string.Empty,
                    string.Empty,
                    new[] { "Pokitto" },
                    new[] { ".pop", ".bin", ".zip", ".7z" },
                    "Open-source ARM Cortex-M0+ DIY pocket game console featuring color pixel graphics, Python/C++ homebrew cartridges, and hardware GPIO expansion."),
                CreatePlatform(
                    1096,
                    "Uzebox",
                    "Uzebox",
                    "uzebox",
                    "Belogic",
                    2008,
                    "Uzebox",
                    string.Empty,
                    new[] { "Uzebox", "Belogic Uzebox" },
                    new[] { ".uze", ".zip", ".7z" },
                    "Minimalist open-source 8-bit retro console built around an ATmega644 microcontroller with an interrupt-driven software video/sound kernel."),
                CreatePlatform(
                    1097,
                    "WASM-4",
                    "WASM-4",
                    "wasm4",
                    "WASM-4 Community",
                    2021,
                    "WASM-4",
                    string.Empty,
                    new[] { "WASM-4", "wasm4" },
                    new[] { ".wasm", ".zip", ".7z" },
                    "Minimalist 160x160 4-color WebAssembly fantasy console designed for compact cross-language homebrew cartridges.")
            };
        }

        private static PlatformCatalogEntry CreatePlatform(
            int tvdbId,
            string name,
            string shortName,
            string slug,
            string manufacturer,
            int year,
            string libretroSystem,
            string representativeBoxart,
            string[] aliases,
            string[] extensions,
            string overview = null)
        {
            return new PlatformCatalogEntry
            {
                TvdbId = tvdbId,
                Name = name,
                ShortName = shortName,
                Slug = slug,
                Manufacturer = manufacturer,
                ReleaseYear = year,
                LibretroSystemName = libretroSystem,
                RepresentativeBoxartName = representativeBoxart,
                Overview = !string.IsNullOrWhiteSpace(overview) ? overview : $"{manufacturer} hardware platform ({year}).",
                Aliases = aliases.ToList(),
                Extensions = extensions.ToList()
            };
        }

        private static List<GameCatalogEntry> BuildGames()
        {
            var games = new List<GameCatalogEntry>();
            var id = 100001;

            void Add(string slug, string noIntroName, int year, string summary, string source = "No-Intro")
            {
                var platform = BuiltInPlatforms.First(p => p.Slug == slug);
                var isDualEncryptionPlatform = slug == "nds" || slug == "3ds";
                var effectiveSource = isDualEncryptionPlatform && source == "No-Intro" ? "No-Intro (Decrypted)" : source;
                var entry = CreateCatalogEntryFromNoIntroName(platform, noIntroName, year, effectiveSource, summary);
                if (entry != null)
                {
                    entry.TvdbId = id++;
                    games.Add(entry);
                }

                if (isDualEncryptionPlatform && !noIntroName.Contains("(Encrypted)", StringComparison.OrdinalIgnoreCase))
                {
                    var encryptedEntry = CreateCatalogEntryFromNoIntroName(
                        platform,
                        $"{noIntroName} (Encrypted)",
                        year,
                        "No-Intro (Encrypted)",
                        $"{summary} (Encrypted ROM dump)");

                    if (encryptedEntry != null)
                    {
                        encryptedEntry.TvdbId = id++;
                        games.Add(encryptedEntry);
                    }
                }
            }

            // Pokémon Series (GB, GBC, GBA, N64, GCN, NDS, 3DS, Switch)
            Add("gb", "Pokemon - Red Version (USA, Europe)", 1998, "Begin your journey in the Kanto region to catch all 151 original Pokemon and defeat the Elite Four.");
            Add("gb", "Pokemon - Blue Version (USA, Europe)", 1998, "Classic Kanto RPG adventure featuring version-exclusive Pokemon and link cable trading.");
            Add("gb", "Pokemon - Yellow Version - Special Pikachu Edition (USA, Europe)", 1999, "Travel across Kanto with Pikachu following right behind you and obtain Bulbasaur, Charmander, and Squirtle.");
            Add("gb", "Pocket Monsters - Aka (Japan)", 1996, "Original Japanese release of Pocket Monsters Red Version for Game Boy.");
            Add("gb", "Pocket Monsters - Aka (Japan) (Rev A)", 1996, "Revised Japanese release of Pocket Monsters Red Version for Game Boy.");
            Add("gb", "Pocket Monsters - Midori (Japan)", 1996, "Original Japanese release of Pocket Monsters Green Version for Game Boy.");
            Add("gb", "Pokemon - Brown Version (USA) (Hack)", 2014, "Acclaimed full-scale Game Boy ROM hack by Koolboyman set in the Rijon region with new Pokemon, types, and Gym Badges.", "SmokeMonster HTGDB / SMDB");
            Add("gbc", "Pokemon - Gold Version (USA, Europe)", 2000, "Explore the Johto and Kanto regions, discover 100 new Pokemon, and encounter the legendary Ho-Oh.");
            Add("gbc", "Pokemon - Silver Version (USA, Europe)", 2000, "Journey through Johto with a real-time clock, day/night cycle, and the legendary Lugia.");
            Add("gbc", "Pokemon - Crystal Version (USA, Europe)", 2001, "Initial retail release of Pokemon Crystal featuring Suicune and the Battle Tower.");
            Add("gbc", "Pokemon - Crystal Version (USA, Europe) (Rev A)", 2001, "Updated revision (Rev A / v1.1) of Pokemon Crystal Version.");
            Add("gbc", "Pokemon Trading Card Game (USA, Australia)", 2000, "Collect cards, build decks, and defeat the eight Club Masters to inherit the Legendary Pokemon Cards.");
            Add("gbc", "Pokemon Pinball (USA, Australia)", 1999, "Catch 'em all on Red and Blue pinball tables with built-in Rumble Pak support.");
            Add("gbc", "Pokemon Puzzle Challenge (USA, Australia)", 2000, "Fast-paced puzzle action set in the Johto region based on Panel de Pon.");
            Add("gbc", "Pokemon Prism (USA) (Hack)", 2016, "Acclaimed full-scale GBC ROM hack set in the Naljo region.", "HTGDB / SMDB");
            Add("gba", "Pokemon - Emerald Version (USA, Europe)", 2005, "Definitive Hoenn adventure featuring Rayquaza, both Team Magma and Team Aqua, and the Battle Frontier.");
            Add("gba", "Pokemon - FireRed Version (USA, Europe)", 2004, "Initial retail release (v1.0) of Pokemon FireRed Version.");
            Add("gba", "Pokemon - FireRed Version (USA, Europe) (Rev 1)", 2004, "Updated retail revision (Rev 1 / v1.1) of Pokemon FireRed Version.");
            Add("gba", "Pokemon - LeafGreen Version (USA, Europe)", 2004, "Initial retail release (v1.0) of Pokemon LeafGreen Version.");
            Add("gba", "Pokemon - LeafGreen Version (USA, Europe) (Rev 1)", 2004, "Updated retail revision (Rev 1 / v1.1) of Pokemon LeafGreen Version.");
            Add("gba", "Pokemon - Ruby Version (USA)", 2003, "Initial retail release of Pokemon Ruby Version in Hoenn.");
            Add("gba", "Pokemon - Ruby Version (USA, Europe) (Rev 2)", 2004, "Latest retail revision (Rev 2 / v1.2) of Pokemon Ruby Version with RTC Berry glitch fix.");
            Add("gba", "Pokemon - Sapphire Version (USA)", 2003, "Initial retail release of Pokemon Sapphire Version in Hoenn.");
            Add("gba", "Pokemon - Sapphire Version (USA, Europe) (Rev 2)", 2004, "Latest retail revision (Rev 2 / v1.2) of Pokemon Sapphire Version with RTC Berry glitch fix.");
            Add("gba", "Pokemon Mystery Dungeon - Red Rescue Team (USA, Australia)", 2006, "Wake up transformed into a Pokemon and form a rescue team to explore shifting mystery dungeons.");
            Add("gba", "Pokemon Pinball - Ruby & Sapphire (USA)", 2003, "Capture over 200 Hoenn Pokemon across Ruby and Sapphire pinball tables.");
            Add("gba", "Pokemon Unbound (USA) (Hack)", 2022, "Feature-packed GBA ROM hack set in the Borrius region.", "HTGDB / SMDB");
            Add("n64", "Pokemon Stadium (USA)", 2000, "Initial retail release of Pokemon Stadium for Nintendo 64.");
            Add("n64", "Pokemon Stadium (USA) (Rev 2)", 2000, "Latest retail revision (Rev 2) of Pokemon Stadium.");
            Add("n64", "Pokemon Stadium 2 (USA)", 2001, "3D tournament battles supporting all 251 Generation I and II Pokemon plus Earl's Pokemon Academy.");
            Add("n64", "Pokemon Snap (USA)", 1999, "Ride the ZERO-ONE across Pokemon Island and photograph wild Pokemon in their natural habitats.");
            Add("n64", "Pokemon Puzzle League (USA)", 2000, "Fast-paced 2D and 3D puzzle battles starring Ash Ketchum and the Indigo Plateau Masters.");
            Add("gamecube", "Pokemon Colosseum (USA)", 2004, "Explore the Orre region and snag Shadow Pokemon to purify their hearts in full 3D Double Battles.", "Redump");
            Add("gamecube", "Pokemon XD - Gale of Darkness (USA)", 2005, "Return to the Orre region to confront Cipher and rescue Shadow Lugia (XD001).", "Redump");
            Add("nds", "Pokemon - Platinum Version (USA)", 2009, "Initial retail release of Pokemon Platinum Version.");
            Add("nds", "Pokemon - Platinum Version (USA) (Rev 1)", 2009, "Latest retail revision (Rev 1) of Pokemon Platinum Version.");
            Add("nds", "Pokemon - HeartGold Version (USA)", 2010, "DS remake of Pokemon Gold featuring Johto & Kanto, walking partner Pokemon, and Pokewalker support.");
            Add("nds", "Pokemon - SoulSilver Version (USA)", 2010, "DS remake of Pokemon Silver featuring Lugia, walking partner Pokemon, and 16 Gym Badges.");
            Add("nds", "Pokemon - Diamond Version (USA, Europe) (Rev 5)", 2007, "Journey across the Sinnoh region, battle Team Galactic, and encounter the temporal Pokemon Dialga.");
            Add("nds", "Pokemon - Pearl Version (USA, Europe) (Rev 5)", 2007, "Journey across the Sinnoh region, battle Team Galactic, and encounter the spatial Pokemon Palkia.");
            Add("nds", "Pokemon - Black Version (USA, Europe)", 2011, "Explore the Unova region with 156 brand-new Pokemon and confront Team Plasma and Reshiram.");
            Add("nds", "Pokemon - White Version (USA, Europe)", 2011, "Explore the Unova region, White Forest, and encounter the legendary Pokemon Zekrom.");
            Add("nds", "Pokemon - Black Version 2 (USA, Europe)", 2012, "Direct sequel set two years later in Unova featuring Black Kyurem and the Pokemon World Tournament.");
            Add("nds", "Pokemon - White Version 2 (USA, Europe)", 2012, "Direct sequel set two years later in Unova featuring White Kyurem and the Pokemon World Tournament.");
            Add("nds", "Pokemon Mystery Dungeon - Explorers of Sky (USA)", 2009, "Expanded edition of Explorers of Time & Darkness with Special Episodes and additional starter Pokemon.");
            Add("nds", "Pokemon Conquest (USA)", 2012, "Tactical turn-based strategy crossover between Pokemon and Nobunaga's Ambition in the Ransei region.");
            Add("3ds", "Pokemon X (USA)", 2013, "First full 3D main-series adventure set in the Kalos region introducing Mega Evolution and Xerneas.");
            Add("3ds", "Pokemon Y (USA)", 2013, "Explore the Kalos region, master Mega Evolution, and encounter the Destruction Pokemon Yveltal.");
            Add("3ds", "Pokemon Omega Ruby (USA)", 2014, "3DS reimagining of Pokemon Ruby featuring Primal Groudon, Mega Evolution, and Soaring in the sky.");
            Add("3ds", "Pokemon Alpha Sapphire (USA)", 2014, "3DS reimagining of Pokemon Sapphire featuring Primal Kyogre, Mega Evolution, and the Delta Episode.");
            Add("3ds", "Pokemon Sun (USA)", 2016, "Explore the tropical Alola region with legendary Solgaleo and regional Alolan variants.");
            Add("3ds", "Pokemon Moon (USA)", 2016, "Explore the tropical Alola region with legendary Lunala and island challenge trials.");
            Add("3ds", "Pokemon Ultra Sun (USA)", 2017, "Expanded Alola adventure featuring Dusk Mane Necrozma, Ultra Wormholes, and Team Rainbow Rocket.");
            Add("3ds", "Pokemon Ultra Moon (USA)", 2017, "Expanded Alola adventure featuring Dawn Wings Necrozma, Ultra Wormholes, and Team Rainbow Rocket.");
            Add("switch", "Pokemon Legends - Arceus (World)", 2022, "Action-RPG set in the ancient Hisui region where you survey wild Pokemon to create the first Pokedex.");
            Add("switch", "Pokemon Sword (World)", 2019, "Explore the Galar region, challenge Dynamax Gym Leaders, and encounter the legendary Zacian.");
            Add("switch", "Pokemon Shield (World)", 2019, "Explore the Galar region, Wild Area, and encounter the legendary Zamazenta.");
            Add("switch", "Pokemon Scarlet (World)", 2022, "Open-world adventure across the Paldea region with Terastal phenomenon and Koraidon.");
            Add("switch", "Pokemon Violet (World)", 2022, "Open-world adventure across the Paldea region with Terastal phenomenon and Miraidon.");

            // NES (Expanded Retail, Revisions, Europe, Japan, Homebrew, Hacks, Unlicensed)
            Add("nes", "Super Mario Bros. (World)", 1985, "Side-scrolling platformer masterpiece where Mario and Luigi rescue Princess Toadstool from Bowser.");
            Add("nes", "Super Mario Bros. (Europe) (Rev A)", 1987, "PAL European release of Super Mario Bros.");
            Add("nes", "Super Mario Bros. 2 (USA)", 1988, "Initial USA retail release of Super Mario Bros. 2 set in Subcon.");
            Add("nes", "Super Mario Bros. 2 (USA) (Rev A)", 1988, "Latest retail revision (Rev A) of Super Mario Bros. 2.");
            Add("nes", "Super Mario Bros. 3 (USA)", 1990, "Initial USA retail release (PRG0) of Super Mario Bros. 3.");
            Add("nes", "Super Mario Bros. 3 (USA) (Rev A)", 1990, "Updated USA retail revision (Rev A / PRG1) of Super Mario Bros. 3.");
            Add("nes", "Super Mario Bros. 3 (Europe)", 1991, "European PAL release of Super Mario Bros. 3.");
            Add("nes", "Super Mario Bros. 3 (Japan) (Rev A)", 1988, "Japanese Famicom release of Super Mario Bros. 3.");
            Add("nes", "Super Mario Bros. (Japan)", 1985, "Original Japanese Nintendo Family Computer (Famicom) cartridge release of Super Mario Bros.");
            Add("nes", "Dragon Quest (Japan)", 1986, "Original Japanese Famicom release of Dragon Quest.");
            Add("nes", "Final Fantasy III (Japan)", 1990, "Classic Famicom RPG introducing the job-change system.");
            Add("nes", "Fire Emblem - Ankoku Ryuu to Hikari no Tsurugi (Japan)", 1990, "Inaugural Famicom tactical RPG starring Prince Marth.");
            Add("nes", "Mother (Japan)", 1989, "Shigesato Itoi's original Japanese Famicom RPG.");
            Add("nes", "Legend of Zelda, The (USA)", 1987, "Initial USA release (PRG0) of The Legend of Zelda.");
            Add("nes", "Legend of Zelda, The (USA) (Rev A)", 1987, "Updated USA revision (Rev A / PRG1) of The Legend of Zelda with TM screen & bug fixes.");
            Add("nes", "Legend of Zelda, The (Europe) (Rev A)", 1987, "European PAL release of The Legend of Zelda.");
            Add("nes", "Zelda II - The Adventure of Link (USA)", 1988, "Action-RPG sequel featuring side-scrolling combat, magic spells, and the Triforce of Courage.");
            Add("nes", "Metroid (USA)", 1987, "Non-linear sci-fi exploration on Planet Zebes as bounty hunter Samus Aran battles Mother Brain.");
            Add("nes", "Metroid (Europe)", 1988, "European PAL release of Metroid.");
            Add("nes", "Mega Man (USA)", 1987, "Battle Dr. Wily's six original Robot Masters including Cut Man, Elec Man, and Guts Man.");
            Add("nes", "Mega Man 2 (USA)", 1989, "Battle eight Robot Masters including Metal Man and Quick Man before storming Dr. Wily's fortress.");
            Add("nes", "Mega Man 3 (USA)", 1990, "Introduces Proto Man, Rush the robotic dog, and the slide maneuver.");
            Add("nes", "Mega Man 4 (USA)", 1992, "Introduces the Mega Buster charge shot against Dr. Cossack's Robot Masters.");
            Add("nes", "Mega Man 4 (USA) (Rev A)", 1992, "Updated retail revision (Rev A) of Mega Man 4.");
            Add("nes", "Mega Man 5 (USA)", 1992, "Battle Proto Man's army of Robot Masters and collect the BEAT letters.");
            Add("nes", "Mega Man 6 (USA)", 1994, "Global Robot Master tournament featuring Rush Jet and Power Armor adapters.");
            Add("nes", "Castlevania (USA)", 1987, "Initial USA release (PRG0) of Castlevania.");
            Add("nes", "Castlevania (USA) (Rev A)", 1987, "Updated USA revision (Rev A / PRG1) of Castlevania fixing late-game crash bugs.");
            Add("nes", "Castlevania II - Simon's Quest (USA)", 1988, "Non-linear RPG-platformer with day-to-night cycle as Simon lifts Dracula's curse.");
            Add("nes", "Castlevania III - Dracula's Curse (USA)", 1990, "Branching-path gothic platformer starring Trevor Belmont, Sypha, Grant, and Alucard.");
            Add("nes", "Akumajou Densetsu (Japan)", 1989, "Japanese Famicom release of Castlevania III featuring the VRC6 expansion audio chip.");
            Add("nes", "Contra (USA)", 1988, "Run-and-gun co-op action classic featuring the Spread Gun and the Konami Code.");
            Add("nes", "Super C (USA)", 1990, "Explosive NES sequel to Contra featuring overhead and side-scrolling stages.");
            Add("nes", "Mike Tyson's Punch-Out!! (Japan, USA)", 1987, "Initial retail release of Mike Tyson's Punch-Out!!.");
            Add("nes", "Mike Tyson's Punch-Out!! (Japan, USA) (Rev A)", 1987, "Updated retail revision (Rev A) of Mike Tyson's Punch-Out!!.");
            Add("nes", "Punch-Out!! (USA)", 1990, "Re-issued edition featuring Mr. Dream as the final WVBA champion.");
            Add("nes", "Kirby's Adventure (USA)", 1993, "Initial USA release of Kirby's Adventure.");
            Add("nes", "Kirby's Adventure (USA) (Rev A)", 1993, "Updated retail revision (Rev A) of Kirby's Adventure.");
            Add("nes", "Final Fantasy (USA)", 1990, "Lead the four Light Warriors to restore the elemental Orbs in the RPG that launched a franchise.");
            Add("nes", "Dragon Warrior (USA)", 1989, "Initial USA release of Dragon Warrior (Dragon Quest).");
            Add("nes", "Dragon Warrior (USA) (Rev A)", 1989, "Updated USA revision (Rev A) of Dragon Warrior.");
            Add("nes", "Dragon Warrior III (USA)", 1992, "Epic class-based RPG prequel tracing the legend of Erdrick.");
            Add("nes", "Dragon Warrior IV (USA)", 1992, "Five-chapter story-driven RPG classic on the NES.");
            Add("nes", "Ninja Gaiden (USA)", 1989, "Fast-paced wall-clinging ninja action starring Ryu Hayabusa with cinematic cutscenes.");
            Add("nes", "Ninja Gaiden II - The Dark Sword of Chaos (USA)", 1990, "Introduces shadow clone techniques and elemental ninpo arts.");
            Add("nes", "DuckTales (USA)", 1989, "Scrooge McDuck pogo-jumps around the globe (and the Moon) in Capcom's platformer.");
            Add("nes", "Chip 'n Dale Rescue Rangers (USA)", 1990, "Co-op crate-throwing platformer from Capcom based on the Disney series.");
            Add("nes", "Bionic Commando (USA)", 1988, "Grappling-hook swing action starring Ladd Spencer.");
            Add("nes", "Blaster Master (USA)", 1988, "Explore cavernous worlds inside the SOPHIA III tank and on foot.");
            Add("nes", "Batman - The Video Game (USA)", 1990, "Dark, wall-jumping action platformer from Sunsoft with an iconic soundtrack.");
            Add("nes", "River City Ransom (USA)", 1989, "Open-ended co-op beat-'em-up RPG as Alex and Ryan battle Slick's gangs.");
            Add("nes", "Double Dragon II - The Revenge (USA) (Rev A)", 1990, "Co-op martial arts brawler starring Billy and Jimmy Lee.");
            Add("nes", "Teenage Mutant Ninja Turtles II - The Arcade Game (USA)", 1990, "Four-turtle arcade beat-'em-up action against the Foot Clan.");
            Add("nes", "Teenage Mutant Ninja Turtles III - The Manhattan Project (USA)", 1992, "Original NES beat-'em-up adventure with signature Turtle special moves.");
            Add("nes", "Battletoads (USA)", 1991, "Notoriously challenging brawler/action game from Rare.");
            Add("nes", "Tetris (USA)", 1989, "Nintendo's official NES Tetris used in the Classic Tetris World Championship.");
            Add("nes", "Tetris (USA) (Unl)", 1989, "Tengen unlicensed NES release of Tetris.");
            Add("nes", "Micro Machines (USA) (Unl)", 1991, "Camerica/Codemasters unlicensed miniature racing classic for the NES.");
            Add("nes", "Bible Adventures (USA) (Unl)", 1991, "Wisdom Tree unlicensed NES platformer.");
            Add("nes", "Dr. Mario (Japan, USA) (Rev A)", 1990, "Clear viruses with vitamin capsules in Nintendo's addictive puzzle classic.");
            Add("nes", "Excitebike (Japan, USA)", 1985, "Motocross racing and track design launch title.");
            Add("nes", "Balloon Fight (USA)", 1986, "Arcade-style flight action and Balloon Trip survival mode.");
            Add("nes", "Ice Climber (USA, Europe)", 1985, "Scale 32 icy mountain peaks as Popo and Nana.");
            Add("nes", "Kid Icarus (USA, Europe) (Rev A)", 1987, "Ascend from the Underworld to Skyworld as Pit to rescue Palutena.");
            Add("nes", "StarTropics (USA)", 1990, "Island-hopping action-adventure starring Mike Jones and his Island Yo-Yo.");
            Add("nes", "Crystalis (USA)", 1990, "Post-apocalyptic action-RPG from SNK featuring four elemental swords.");
            Add("nes", "Ghosts'n Goblins (USA)", 1986, "Challenging arcade platformer starring Sir Arthur.");
            Add("nes", "Life Force (USA)", 1988, "Horizontal and vertical scrolling shoot-'em-up spin-off of Gradius.");
            Add("nes", "Gradius (USA)", 1986, "Pilot the Vic Viper using the iconic power-up meter bar.");
            Add("nes", "Jackal (USA)", 1988, "Top-down armed jeep rescue action from Konami.");
            Add("nes", "Micro Mages (World) (Aftermarket)", 2019, "Modern four-player cooperative NES homebrew platformer crammed into 40 KB.", "HTGDB / SMDB");
            Add("nes", "Alwa's Awakening - The 8-Bit Edition (World) (Aftermarket)", 2021, "Full-featured Metroidvania homebrew crafted specifically for the NES.", "HTGDB / SMDB");
            Add("nes", "Super Mario Bros. 3Mix (USA) (Hack)", 2014, "Expansive ROM hack of Super Mario Bros. 3 featuring worlds from across Mario history.", "HTGDB / SMDB");
            Add("nes", "EarthBound Beginnings (USA)", 2015, "Official English release of Mother.");
            Add("nes", "EarthBound Beginnings (USA) (Proto)", 1990, "Official English localization prototype of Mother (EarthBound Zero).");

            // SNES
            Add("snes", "Super Mario World (USA)", 1991, "Explore Dinosaur Land with Yoshi across 96 exits in Nintendo's flagship 16-bit platformer.");
            Add("snes", "Legend of Zelda, The - A Link to the Past (USA)", 1992, "Journey between the Light World and Dark World to rescue the descendants of the Seven Sages.");
            Add("snes", "Super Metroid (Japan, USA)", 1994, "Atmospheric action-exploration masterpiece as Samus returns to Planet Zebes to rescue the last Metroid.");
            Add("snes", "Chrono Trigger (USA)", 1995, "Time-traveling RPG created by the Dream Team to stop Lavos across multiple eras and endings.");
            Add("snes", "Final Fantasy III (USA)", 1994, "Initial USA release (v1.0) of Final Fantasy III (Final Fantasy VI).");
            Add("snes", "Final Fantasy III (USA) (Rev 1)", 1994, "Updated USA revision (Rev 1 / v1.1) of Final Fantasy III (Final Fantasy VI).");
            Add("snes", "Donkey Kong Country (USA)", 1994, "Initial USA release of Donkey Kong Country.");
            Add("snes", "Donkey Kong Country (USA) (Rev 2)", 1994, "Latest USA revision (Rev 2 / v1.2) of Donkey Kong Country.");
            Add("snes", "Donkey Kong Country 2 - Diddy's Kong Quest (USA) (En,Fr) (Rev 1)", 1995, "Diddy and Dixie Kong storm Crocodile Isle in one of the finest platformers ever made.");
            Add("snes", "EarthBound (USA)", 1995, "Quirky modern-day RPG following Ness and friends on a cosmic journey against Giygas.");
            Add("snes", "Super Mario RPG - Legend of the Seven Stars (USA)", 1996, "Isometric turn-based RPG collaboration between Nintendo and Square.");
            Add("snes", "Super Mario World 2 - Yoshi's Island (USA) (Rev 1)", 1995, "Hand-drawn Super FX2 platformer where the Yoshi clan protects Baby Mario.");
            Add("snes", "Mega Man X (USA) (Rev 1)", 1994, "Fast-paced 16-bit action introducing X, Zero, wall-jumping, and hidden armor upgrades.");
            Add("snes", "Super Mario Kart (USA)", 1992, "Mode 7 kart racing classic featuring Battle Mode and four Cup circuits.");
            Add("snes", "Super Castlevania IV (USA)", 1991, "16-bit reimagining of Simon Belmont's quest with eight-directional whip control.");
            Add("snes", "Secret of Mana (USA)", 1993, "Real-time action RPG with three-player cooperative Ring Command combat.");
            Add("snes", "Street Fighter II Turbo (USA) (Rev 1)", 1993, "High-speed 16-bit conversion of Capcom's arcade fighting phenomenon.");
            Add("snes", "Star Fox 2 (USA, Europe) (Classic Mini)", 2017, "Completed official release of the previously unreleased Argonaut/Nintendo Super FX sequel.");
            Add("snes", "Star Fox 2 (USA) (Proto)", 1995, "Original 1995 Super FX2 development prototype of Star Fox 2.");
            Add("snes", "Final Fantasy V (Japan)", 1992, "Super Famicom RPG featuring the Job & Ability mastery system.");
            Add("snes", "Seiken Densetsu 3 (Japan)", 1995, "Super Famicom action-RPG sequel to Secret of Mana (Trials of Mana).");
            Add("snes", "Fire Emblem - Seisen no Keifu (Japan)", 1996, "Two-generation Super Famicom tactical RPG epic (Genealogy of the Holy War).");
            Add("snes", "Chrono Trigger (Japan)", 1995, "Original Japanese Super Famicom release of Chrono Trigger.");

            // Nintendo 64
            Add("n64", "Super Mario 64 (USA)", 1996, "Landmark 3D platformer where Mario collects 120 Power Stars inside Princess Peach's castle.");
            Add("n64", "Legend of Zelda, The - Ocarina of Time (USA)", 1998, "Initial Gold Cart release (v1.0) of Ocarina of Time.");
            Add("n64", "Legend of Zelda, The - Ocarina of Time (USA) (Rev 2)", 1998, "Latest retail revision (Rev 2 / v1.2) of Ocarina of Time.");
            Add("n64", "Legend of Zelda, The - Majora's Mask (USA)", 2000, "Relive a three-day cycle in Termina using transformation masks to stop the falling moon.");
            Add("n64", "Super Smash Bros. (USA)", 1999, "Four-player crossover platform fighter starring Nintendo's iconic characters.");
            Add("n64", "Mario Kart 64 (USA)", 1997, "3D kart racing classic featuring four-player split-screen Grand Prix and Block Fort battles.");
            Add("n64", "GoldenEye 007 (USA)", 1997, "Stealth and objective-based FPS with legendary four-player split-screen multiplayer.");
            Add("n64", "Perfect Dark (USA) (Rev 1)", 2000, "Sci-fi stealth shooter starring Joanna Dark with customizable Combat Simulator bots.");
            Add("n64", "Banjo-Kazooie (USA) (Rev 1)", 1998, "Collectathon 3D platformer from Rare starring Banjo the bear and Kazooie the breegull.");
            Add("n64", "Star Fox 64 (USA) (Rev 1)", 1997, "Branching-route 3D rail shooter with Rumble Pak support across the Lylat System.");
            Add("n64", "Paper Mario (USA)", 2001, "Storybook RPG adventure with timed action commands and partner abilities.");

            // GameCube & Wii
            Add("gamecube", "Super Smash Bros. Melee (USA) (En,Ja) (Rev 2)", 2001, "High-speed technical platform fighter featuring 26 Nintendo fighters and Adventure Mode.", "Redump");
            Add("gamecube", "Legend of Zelda, The - The Wind Waker (USA)", 2003, "Cel-shaded seafaring adventure across the Great Sea with the Wind Waker baton.", "Redump");
            Add("gamecube", "Metroid Prime (USA)", 2002, "First-person adventure on Tallon IV blending visor scanning, morph ball puzzles, and exploration.", "Redump");
            Add("gamecube", "Paper Mario - The Thousand-Year Door (USA)", 2004, "Search for the seven Crystal Stars around Rogueport in a beloved turn-based RPG.", "Redump");
            Add("gamecube", "Super Mario Sunshine (USA)", 2002, "Clean up Isle Delfino using the water-powered F.L.U.D.D. pack to collect Shine Sprites.", "Redump");
            Add("gamecube", "Luigi's Mansion (USA)", 2001, "Capture ghosts with the Poltergust 3000 to rescue Mario from King Boo.", "Redump");
            Add("gamecube", "Mario Kart - Double Dash!! (USA)", 2003, "Two-character co-op kart racing with character-specific Special Items.", "Redump");
            Add("gamecube", "Fire Emblem - Path of Radiance (USA)", 2005, "Tactical RPG following Ike and the Greil Mercenaries across the continent of Tellius.", "Redump");
            Add("wii", "Super Mario Galaxy (USA)", 2007, "Gravity-defying 3D platforming across cosmic galaxies with Rosalina and the Lumas.", "Redump");
            Add("wii", "Super Mario Galaxy 2 (USA)", 2010, "Expanded cosmic platforming sequel featuring Yoshi and Starship Mario.", "Redump");
            Add("wii", "Legend of Zelda, The - Twilight Princess (USA)", 2006, "Dark fantasy adventure where Link transforms into a wolf to save Hyrule from the Twilight Realm.", "Redump");
            Add("wii", "Xenoblade Chronicles (USA)", 2012, "Massive JRPG set on the frozen bodies of two giant titans, the Bionis and the Mechonis.", "Redump");

            // Game Boy / GBC / GBA / DS
            Add("gb", "Legend of Zelda, The - Link's Awakening (USA, Europe) (Rev B)", 1993, "Stranded on Koholint Island, Link must collect the eight Instruments of the Sirens to awaken the Wind Fish.");
            Add("gb", "Tetris (World) (Rev A)", 1989, "The iconic pack-in puzzle phenomenon with Type-A Korobeiniki music and two-player link battles.");
            Add("gb", "Super Mario Land 2 - 6 Golden Coins (USA, Europe) (Rev B)", 1992, "Reclaim Mario's castle from Wario across six themed zones.");
            Add("gb", "Super Mario Land 2 DX (USA) (Hack)", 2017, "Full color DX hack by toruzz of Super Mario Land 2 with enhanced Luigi gameplay and color graphics.", "SmokeMonster HTGDB / SMDB");
            Add("gbc", "Legend of Zelda, The - Oracle of Ages (USA, Australia)", 2001, "Time-bending handheld Zelda adventure in Labrynna that links with Oracle of Seasons.");
            Add("gbc", "Legend of Zelda, The - Oracle of Seasons (USA, Australia)", 2001, "Change the four seasons with the Rod of Seasons in Holodrum and link with Oracle of Ages.");
            Add("gba", "Metroid Fusion (USA)", 2002, "Investigate the Biologic Space Labs station while hunted by the deadly SA-X parasite.");
            Add("gba", "Metroid - Zero Mission (USA)", 2004, "Expanded GBA reimagining of Samus Aran's original mission on Planet Zebes.");
            Add("gba", "Castlevania - Aria of Sorrow (USA)", 2003, "Explore Dracula's castle in 2035 as Soma Cruz using the Tactical Soul system.");
            Add("gba", "Legend of Zelda, The - The Minish Cap (USA)", 2005, "Shrink to microscopic size with the talking cap Ezlo to restore the Picori Blade.");
            Add("gba", "Golden Sun (USA, Europe)", 2001, "Command Psynergy and elemental Djinn in Camelot's acclaimed handheld RPG.");
            Add("gba", "Advance Wars (USA) (Rev 1)", 2001, "Turn-based tactical warfare from Intelligent Systems featuring CO Powers and map design.");
            Add("gba", "Fire Emblem (USA, Australia)", 2003, "Lead Lyn, Eliwood, and Hector in the first Fire Emblem released in North America.");
            Add("gba", "Mother 3 (Japan)", 2006, "Emotional RPG masterpiece starring Lucas and Flint in the Nowhere Islands.");
            Add("gba", "Mother 3 (Japan) [T+Eng v1.3] (Hack)", 2008, "Fan-translated English edition of Mother 3.", "HTGDB / SMDB");
            Add("nds", "Mario Kart DS (USA)", 2005, "Dual-screen kart racing introducing retro tracks and Mission Mode.");
            Add("nds", "New Super Mario Bros. (USA)", 2006, "2.5D side-scrolling Mario platformer with Mega Mushroom and multiplayer mini-games.");
            Add("nds", "Castlevania - Dawn of Sorrow (USA)", 2005, "Direct DS sequel to Aria of Sorrow featuring Soul synthesis and gothic exploration.");
            Add("nds", "World Ends with You, The (USA)", 2008, "Dual-screen action RPG set in modern Shibuya during the seven-day Reapers' Game.");

            // Sega Genesis / Saturn / Dreamcast
            Add("genesis", "Sonic The Hedgehog 2 (World) (Rev A)", 1992, "High-speed 16-bit platforming introducing Miles 'Tails' Prower and the Spin Dash.");
            Add("genesis", "Sonic & Knuckles + Sonic The Hedgehog 3 (World)", 1994, "Complete lock-on adventure across Angel Island with Sonic, Tails, and Knuckles.");
            Add("genesis", "Streets of Rage 2 (USA)", 1992, "Legendary 16-bit beat-'em-up featuring an iconic Yuzo Koshiro soundtrack.");
            Add("genesis", "Phantasy Star IV (USA)", 1995, "Culmination of the Algol Star System sci-fi RPG saga with manga-style cutscenes.");
            Add("genesis", "Shining Force II (USA)", 1994, "Tactical fantasy RPG with free-roaming town exploration and class promotions.");
            Add("genesis", "Gunstar Heroes (USA)", 1993, "Explosive run-and-gun action from Treasure with combinable weapon types.");
            Add("genesis", "Castlevania - Bloodlines (USA)", 1994, "Globe-trotting 16-bit Castlevania starring John Morris and Eric Lecarde.");
            Add("genesis", "Castlevania - The New Generation (Europe)", 1994, "European PAL Sega Mega Drive release of Castlevania: Bloodlines.");
            Add("genesis", "Vampire Killer (Japan)", 1994, "Japanese Sega Mega Drive release of Castlevania: Bloodlines.");
            Add("genesis", "Alien Soldier (Europe)", 1995, "Boss-rush run-and-gun tour de force from Treasure for the Sega Mega Drive.");
            Add("genesis", "Bare Knuckle II - Shitou e no Requiem (Japan)", 1993, "Japanese Sega Mega Drive release of Streets of Rage 2.");
            Add("saturn", "Panzer Dragoon Saga (USA) (Disc 1)", 1998, "Four-disc tactical dragon-riding RPG set in a post-apocalyptic world.", "Redump");
            Add("saturn", "Nights into Dreams... (USA)", 1996, "Acrobatic 3D flight score-attack adventure from Sonic Team.", "Redump");
            Add("dreamcast", "Sonic Adventure (USA)", 1999, "Full 3D high-speed adventure across six interwoven character campaigns and Chao Gardens.", "Redump");
            Add("dreamcast", "Shenmue (USA) (Disc 1)", 2000, "Open-world cinematic adventure following Ryo Hazuki across 1986 Yokosuka.", "Redump");
            Add("dreamcast", "SoulCalibur (USA)", 1999, "Eight-way run weapon fighter widely hailed as one of the greatest launch-era titles ever.", "Redump");
            Add("dreamcast", "Jet Grind Radio (USA)", 2000, "Cel-shaded inline-skating graffiti action across Tokyo-to.", "Redump");
            Add("dreamcast", "Marvel vs. Capcom 2 (USA)", 2000, "Arcade-perfect 3v3 tag-team fighting game with a 56-character roster.", "Redump");

            // PlayStation 1 / PlayStation 2 / PSP
            Add("ps1", "Final Fantasy VII (USA) (Disc 1)", 1997, "Join Cloud Strife and AVALANCHE against Shinra and Sephiroth in Square's landmark RPG.", "Redump");
            Add("ps1", "Castlevania - Symphony of the Night (USA)", 1997, "Explore Dracula's inverted castle as Alucard in the genre-defining Metroidvania masterpiece.", "Redump");
            Add("ps1", "Metal Gear Solid (USA) (Disc 1) (Rev 1)", 1998, "Tactical espionage action as Solid Snake infiltrates Shadow Moses Island.", "Redump");
            Add("ps1", "Resident Evil 2 (USA) (Disc 1)", 1998, "Survive the Raccoon City outbreak as Leon S. Kennedy and Claire Redfield.", "Redump");
            Add("ps1", "Silent Hill (USA)", 1999, "Psychological survival horror as Harry Mason searches the fog-shrouded town for his daughter.", "Redump");
            Add("ps1", "Chrono Cross (USA) (Disc 1)", 2000, "Parallel-dimension RPG sequel to Chrono Trigger featuring over 40 recruitable characters.", "Redump");
            Add("ps1", "Crash Bandicoot - Warped (USA)", 1998, "Time-traveling 3D platforming adventure from Naughty Dog.", "Redump");
            Add("ps1", "Spyro the Dragon (USA)", 1998, "Glide and flame across the Dragon Realms in Insomniac's colorful 3D platformer.", "Redump");
            Add("ps1", "Gran Turismo 2 (USA) (Simulation Mode) (Rev 1)", 1999, "The Real Driving Simulator featuring over 600 licensed vehicles and endurance racing.", "Redump");
            Add("ps2", "Shadow of the Colossus (USA)", 2005, "Scale and defeat sixteen towering Colossi across a forbidden land to restore Mono.", "Redump");
            Add("ps2", "Metal Gear Solid 3 - Snake Eater (USA)", 2004, "Cold War jungle survival stealth starring Naked Snake and The Boss.", "Redump");
            Add("ps2", "Final Fantasy X (USA)", 2001, "Journey across Spira with Tidus and Yuna to defeat Sin.", "Redump");
            Add("ps2", "Kingdom Hearts II (USA)", 2006, "Action-RPG crossover uniting Sora, Donald, and Goofy against Organization XIII.", "Redump");
            Add("ps2", "God of War II (USA)", 2007, "Mythological hack-and-slash spectacle as Kratos defies the Olympian gods.", "Redump");
            Add("ps2", "Shin Megami Tensei - Persona 4 (USA)", 2008, "Solve a supernatural murder mystery in Inaba while balancing high school life and dungeon crawling.", "Redump");
            Add("psp", "Crisis Core - Final Fantasy VII (USA)", 2008, "Action-RPG prequel to Final Fantasy VII starring SOLDIER operative Zack Fair.", "Redump");
            Add("psp", "Monster Hunter Freedom Unite (USA)", 2009, "Hunt colossal wyverns solo or in four-player ad-hoc co-op.", "Redump");

            // TurboGrafx-16 / Neo Geo / Xbox
            Add("tgcd", "Akumajou Dracula X - Chi no Rondo (Japan)", 1993, "Richter Belmont and Maria Renard battle Dracula in the acclaimed PC Engine Super CD-ROM2 classic.", "Redump");
            Add("neogeo", "Metal Slug 3 (World)", 2000, "Masterpiece 2D run-and-gun arcade action with branching paths and vehicles.");
            Add("xbox", "Halo - Combat Evolved (USA)", 2001, "Sci-fi FPS landmark as Master Chief battles the Covenant and the Flood on Installation 04.", "Redump");
            Add("xbox", "Star Wars - Knights of the Old Republic (USA)", 2003, "BioWare's epic RPG set 4,000 years before the Galactic Empire.", "Redump");

            // Nintendo Digital Storefronts (WiiWare / Wii U eShop / DSi Shop / 3DS eShop / Switch eShop)
            Add("wiiware", "Cave Story (USA)", 2010, "Expanded WiiWare edition of Studio Pixel's beloved subterranean action-adventure.");
            Add("wiiware", "World of Goo (USA)", 2008, "Physics-based puzzle construction classic built by 2D Boy.");
            Add("wiiueshop", "Fast Racing NEO (USA)", 2015, "High-speed anti-gravity racer exclusive to Wii U eShop.");
            Add("wiiueshop", "NES Remix (USA)", 2013, "Bite-sized remixed challenges spanning classic 8-bit Nintendo games.");
            Add("dsiware", "Shantae - Risky's Revenge (USA)", 2010, "Fan-favorite half-genie Metroidvania debuting on Nintendo DSi Shop.");
            Add("dsiware", "Mario vs. Donkey Kong - Minis March Again! (USA)", 2009, "Touchscreen puzzle-platformer featuring Mini Mario construction levels.");
            Add("3dseshop", "Pushmo (USA)", 2011, "3D block-pulling puzzle standout created by Intelligent Systems.");
            Add("3dseshop", "BoxBoy! (USA)", 2015, "Minimalist puzzle-platformer by HAL Laboratory built around box-generating mechanics.");
            Add("switcheshop", "Golf Story (World)", 2017, "Comedy-driven golf RPG from Sidebar Games crafted exclusively for Nintendo Switch eShop.");
            Add("switcheshop", "Golf Story (Europe)", 2017, "European digital release of Sidebar Games' Nintendo Switch eShop golf RPG.");
            Add("switcheshop", "Snipperclips - Cut it out, together! (World)", 2017, "Co-op paper-cutting puzzle launch showcase for Joy-Con multiplayer.");

            MarkLatestAndInitialRevisions(games);
            return games;
        }
    }
}
