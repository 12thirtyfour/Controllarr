using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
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
            var assembly = typeof(GameCatalogProxy).Assembly;
            var resourceName = assembly.GetManifestResourceNames()
                .FirstOrDefault(n => n.EndsWith(".platforms_catalog.json", StringComparison.OrdinalIgnoreCase));

            if (string.IsNullOrWhiteSpace(resourceName))
            {
                throw new InvalidOperationException("Missing embedded platform catalog resource: platforms_catalog.json");
            }

            using var stream = assembly.GetManifestResourceStream(resourceName);
            using var reader = new StreamReader(stream);
            return JsonConvert.DeserializeObject<List<PlatformCatalogEntry>>(reader.ReadToEnd()) ?? new List<PlatformCatalogEntry>();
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
