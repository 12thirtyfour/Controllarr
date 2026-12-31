# Third-Party Notices, Upstream Credits & License Attributions

**Controllarr** is free and open-source software licensed under the **GNU General Public License v3.0 (GPL-3.0)** (see [LICENSE.md](LICENSE.md)).

This document provides explicit credit and license disclosures for the upstream projects, external command-line tools, preservation databases, and open-source libraries that Controllarr builds upon or integrates with.

---

## 1. Core Upstream Architecture (Fork Attribution)

### Sonarr
- **Project**: [Sonarr](https://github.com/Sonarr/Sonarr) (`NzbDrone`)
- **Authors**: Sonarr Contributors (Kayone, markus101, Taloth, and the Sonarr Team)
- **License**: [GNU General Public License v3.0 (GPL-3.0)](https://github.com/Sonarr/Sonarr/blob/develop/LICENSE.md)
- **Usage in Controllarr**: Controllarr was originally forked from the Sonarr backend (.NET) and frontend (React/TypeScript) architecture. While Controllarr has since been decoupled from GitHub's upstream fork network to operate as an independent standalone repository dedicated entirely to video game and console preservation, full attribution, enduring credit, and deepest gratitude are extended to the Sonarr team and contributors. All core scheduling, indexer/download client pipelines, database migration frameworks, and UI paradigms originate from Sonarr's codebase and have been adapted and evolved under the terms of the GPL-3.0 license.

---

## 2. External Command-Line Tools & Runtime Utilities

Controllarr invokes external command-line utilities via separate OS processes (`IProcessProvider`) for lossless disc image compression and archive extraction. Controllarr does not statically link these tools into its .NET assemblies; when running via the official Docker image, `mame-tools`, `dolphin-emu` (`dolphin-tool`), `7zip`, `extract-xiso` (compiled from upstream `XboxDev/extract-xiso` `build-202609111233`), and (on `amd64` / `linux-x64`) `virtualjaguar-libretro` `v3.13.1` `jagcd-tools` (`chdman`) are installed.

### `chdman` (MAME Compressed Hunks of Data Manager)
- **Project**: [MAME (Multiple Arcade Machine Emulator)](https://github.com/mamedev/mame)
- **Authors**: Aaron Giles, Nicola Salmoria, and the MAMEdev Team
- **License**: **GPL-2.0-or-later** (application) / **BSD-3-Clause** (core MAME components) — see [MAME COPYING](https://github.com/mamedev/mame/blob/master/COPYING)
- **Usage in Controllarr**: Invoked as an external CLI process (`chdman createcd`, `chdman createdvd`, `chdman verify`, `chdman info`) by `DiscCompressionService` to convert `.cue`/`.bin`, `.iso`, and `.gdi` optical disc dumps into compressed `.chd` containers. Official `linux-x64` Docker images additionally bundle the `virtualjaguar-libretro` [`jagcd-tools`](https://github.com/libretro/virtualjaguar-libretro/blob/master/docs/jagcd-chd.md) `chdman` build (including MAME PR `#15886` `CHSE` session metadata support for Atari Jaguar CD).

### `dolphin-tool` (Dolphin Emulator Project)
- **Project**: [Dolphin Emulator](https://github.com/dolphin-emu/dolphin)
- **Authors**: Dolphin Emulator Project Contributors
- **License**: **GPL-2.0-or-later** — see [Dolphin license.txt](https://github.com/dolphin-emu/dolphin/blob/master/license.txt)
- **Usage in Controllarr**: Invoked as an external CLI process (`dolphin-tool convert -f rvz`) by `DiscCompressionService` to convert Nintendo GameCube and Wii `.iso`/`.gcm` disc images into lossless `.rvz` format.

### `extract-xiso` (Xbox ISO Creation / Extraction Utility)
- **Project**: [XboxDev/extract-xiso](https://github.com/XboxDev/extract-xiso)
- **Authors**: `in <in@fishtank.com>` and XboxDev Contributors
- **License**: **BSD-4-Clause (Modified Berkeley Software License)** — Copyright (c) 2003 `in <in@fishtank.com>` — see [LICENSE.TXT](https://github.com/XboxDev/extract-xiso/blob/master/LICENSE.TXT). *This product includes software developed by in <in@fishtank.com>.*
- **Usage in Controllarr**: Invoked as an external CLI process (`extract-xiso -r -d <dir> <iso>`) by `DiscCompressionService` to rewrite Redump Original Xbox `.iso` dumps into emulator-ready `.xiso.iso` images.

### 7-Zip (`7zip`)
- **Project**: [7-Zip](https://www.7-zip.org/) ([ip7z/7zip](https://github.com/ip7z/7zip))
- **Authors**: Igor Pavlov
- **License**: **GNU LGPL-2.1-or-later** (with unRAR license restriction for RAR decompression code)
- **Usage in Controllarr**: Installed in container environments (`7zip`) and invoked by `ArchiveExtractionService` to support `.7z` and `.rar` archive extraction alongside managed `.zip` archive readers.

### `gosu` (Docker Container Privilege Drop Utility)
- **Project**: [gosu](https://github.com/tianon/gosu)
- **Authors**: Tianon Gravi and gosu Contributors
- **License**: **Apache License 2.0** — see [gosu LICENSE](https://github.com/tianon/gosu/blob/master/LICENSE)
- **Usage in Controllarr**: Used in the official Docker image entrypoint (`docker/entrypoint.sh`) to drop privileges from `root` to the user-specified `PUID`/`PGID` before launching `/app/bin/Controllarr`.

---

## 3. Emulation & Launcher Ecosystem

### Libretro & RetroArch
- **Project**: [Libretro / RetroArch](https://github.com/libretro/RetroArch)
- **Authors**: Libretro Team and individual core authors
- **License**: **GPL-3.0** (RetroArch); individual Libretro cores (`fceumm`, `nestopia`, `snes9x`, `gambatte`, `sameboy`, `mgba`, `mupen64plus_next`, `melonds`, `genesis_plus_gx`, `picodrive`, `mednafen_saturn`, `mednafen_psx_hw`, `ppsspp`, `mednafen_pce_fast`, `fbneo`, `stella2014`, `pcsx2`, `dolphin`) are governed by their respective upstream licenses (including GPL-2.0, GPL-3.0, MPL-2.0, MIT, BSD, and Snes9x/FBNeo non-commercial terms).
- **Usage in Controllarr**: `GameLauncherService` generates URI launch descriptors (`controllarr://play/{gameId}`), spawns configured local desktop `RetroArch` processes, and configures web player routes referencing Libretro core identifiers. Controllarr does **not** bundle proprietary console BIOS files or copyrighted ROMs.

### EmulatorJS
- **Project**: [EmulatorJS](https://emulatorjs.org/) ([GitHub](https://github.com/EmulatorJS/EmulatorJS))
- **Authors**: Ethan O'Brien (`ethanaobrien`) and EmulatorJS Contributors
- **License**: **GPL-3.0** — see [EmulatorJS LICENSE](https://github.com/EmulatorJS/EmulatorJS/blob/main/LICENSE)
- **Usage in Controllarr**: Loaded dynamically by the in-browser WebAssembly player (`/webplayer`, `WebPlayerPage.tsx`) from the user-configured `WasmCoreBaseUrl` (defaulting to `https://cdn.emulatorjs.org/stable/data/`) to run Libretro `.wasm` cores and WebGL CRT/LCD shaders in the browser.

---

## 4. Preservation Databases, Metadata Scrapers & Community APIs

Controllarr parses online and user-supplied DAT/SMDB catalogs and communicates with community metadata APIs (subject to user-configured priorities and rate-limit fail-safes in `GameMediaAssetService`) to verify cryptographic hashes, gather artwork, and organize hardware-ready folder trees:

- **Hardware Target Game Database (HTGDB)**: Created by **SmokeMonster** and actively maintained by **Frédéric Mahé** and HTGDB contributors ([frederic-mahe/Hardware-Target-Game-Database](https://github.com/frederic-mahe/Hardware-Target-Game-Database), superseding the legacy `SmokeMonsterPacks` repository). Controllarr's `SmdbParserService` and `GameCatalogProxy` parse HTGDB's tab-delimited `SHA-256` / `SHA-1` / `MD5` / `CRC32` manifests (`.txt`/`.smdb` format) and support HTGDB directory naming presets.
- **No-Intro** ([no-intro.org](https://www.no-intro.org/)), **Redump** ([redump.org](http://redump.org/)), **TOSEC** ([tosecdev.org](https://www.tosecdev.org/)), **FinalBurn Neo (`FBNeo`)** ([finalburnneo/FBNeo](https://github.com/finalburnneo/FBNeo)), & **Libretro Database** ([libretro/libretro-database](https://github.com/libretro/libretro-database)): Controllarr's `DatParserService`, `GameCatalogProxy`, and `UnmanagedDiskScanner` parse Logiqx XML and ClrMamePro `.dat` catalogs provided by these preservation projects for cross-referenced `CRC32`, `MD5`, `SHA-1`, and `SHA-256` ROM verification (including SNK Neo Geo AES/MVS/CD and default decrypted Nintendo DS/3DS verification).
- **NSWDB (`nswdb.com`)**: [NSWDB Community Switch Release Database](http://nswdb.com/) (`http://nswdb.com/xml.php`). Parsed by `GameCatalogProxy` to cross-reference Nintendo Switch cartridge releases (`CRC32`, `TitleID`, region, and revision).
- **GameTDB (`gametdb.com`)**: [GameTDB](https://www.gametdb.com/). Parsed by `GameCatalogProxy` (`switchtdb.zip`, `wiiutdb.zip`, `wiitdb.zip`, `dstdb.zip`, `3dstdb.zip`, `ps3tdb.zip`) for Nintendo Switch, Wii U, Wii, GameCube, WiiWare, DS, DSiWare, 3DS, and PlayStation 3 verification catalogs.
- **Arduboy Community Repository (`arduboy.ried.cl`)**: [Arduboy Collection / Community Repo](https://arduboy.ried.cl/) ([eried/ArduboyCollection](https://github.com/eried/ArduboyCollection)). Parsed by `GameCatalogProxy` (`repo.json`) for open-source Arduboy indie game catalog coverage.
- **MAME Software Lists (`mamedev/mame`)**: [MAME Project](https://www.mamedev.org/) ([mamedev/mame/hash](https://github.com/mamedev/mame/tree/master/hash), BSD-3-Clause / GPL-2.0). Parsed by `GameCatalogProxy` for non-arcade console add-ons, handhelds, and Neo Geo AES/MVS software list XML catalogs (`satellaview`, `sufami`, `n64dd`, `gba_ereader`, `pico`, `sgx`, `gamecom`, `svision`, `megaduck`, `gamate`, `gnw`, `neogeo`, `gx4000`, `advision`, `arcadia`, `a2600`, `a5200`, `a7800`, `cdi`, `channelf`, `coleco`, `crvision`, `gmaster`, `gamegear`, `gp32`, `intv`, `jaguar`, `casloopy`, `lynx`, `ngp`, `ngpc`, `pockchalv2`, `pokemini`, `pv1000`, `scv`, `sg1000`, `sms`, `studio2`, `supracan`, `pce`, `vboy`, `vc4000`, `vectrex`, `videopac`, `vsmile_cart`, `wscolor`, `wswan`).
- **NoPayStation (`nopaystation.com`)**: [NoPayStation](https://nopaystation.com/). Parsed by `GameCatalogProxy` (`PSV_GAMES.tsv`, `PS3_GAMES.tsv`, `PSP_GAMES.tsv`, `PSX_GAMES.tsv`, `PS2_GAMES.tsv`) for PlayStation digital storefront title metadata and SHA-256 verification hashes.
- **Switch TitleDB (`blawar/titledb`) & 3DS TitleDB (`hax0kartik/3dsdb`)**: [blawar/titledb](https://github.com/blawar/titledb) and [hax0kartik/3dsdb](https://github.com/hax0kartik/3dsdb). Parsed by `GameCatalogProxy` for Nintendo Switch and Nintendo 3DS digital storefront title metadata.
- **IGDB (Internet Game Database / Twitch Developer API)**: [IGDB.com](https://www.igdb.com/). Integrated via `IgdbMetadataProxy`, `IgdbAuthService`, and `GameMediaAssetService` for console platform metadata, descriptions, box art, screenshots, and video previews using user-supplied Twitch Client ID/Secret credentials.
- **ScreenScraper (`ScreenScraper.fr`)**: [ScreenScraper.fr](https://www.screenscraper.fr/). Integrated in `GameMediaAssetService` for 2D/3D box art, screenshots, title screens, clear logos/wheels, video previews, and PDF game manuals.
- **TheGamesDB (`TGDB`)**: [TheGamesDB.net](https://thegamesdb.net/). Integrated in `GameMediaAssetService` for community game metadata, box art, screenshots, and clear logos.
- **Libretro Thumbnails & LaunchBox Community Database**: [libretro-thumbnails](https://github.com/libretro-thumbnails/libretro-thumbnails) and [LaunchBox Games Database](https://gamesdb.launchbox-app.com/). Integrated in `GameMediaAssetService` (`Named_Boxarts`, `Named_Snaps`, `Named_Titles`, `Named_Logos`) for open-source PNG artwork fallback.
- **MiSTer `Update_All` Community Media Databases (`Update_All_MiSTer`, `ManualsDB`, `ArtworkDB`)**: [theypsilon/Update_All_MiSTer](https://github.com/theypsilon/Update_All_MiSTer) (**GPL-3.0**), **`ajgowans/manualsdb-*`** (curated by **ajgowans**, **Moondandy**, and collaborators on [Internet Archive](https://archive.org/details/mister-manuals)), and **`chipster6502/artworkdb-*`** (curated by **chipster6502**). Integrated in `GameMediaAssetService` (`mister_manuals_artwork`) as the keyless Priority 1 provider for PDF game manuals, 2D/3D box art, screenshots, and title screens.
- **Internet Archive (`archive.org`) & ROMHacking.net Archive**: [Internet Archive](https://archive.org/). Integrated via `InternetArchive` HTTP indexer (`ArchiveOrgClient`), `BiosFileService`, and `RomHackAutomationService` for querying public preservation collections, verifying system BIOS files, and searching archived ROMHacking.net (`romhacking.net-20240801` / `romhacking.net-homebrew-dump`) community ROM hacks, translations, homebrew, and utilities (strictly non-retail).
- **Lexaloffle BBS (`lexaloffle.com`)**: [Lexaloffle Games PICO-8 BBS](https://www.lexaloffle.com/bbs/). Integrated via built-in `LexaloffleSearchService` for automatically searching and downloading public community PICO-8 `.p8.png` cartridges during PICO-8 searches.
- **RetroAchievements**: [RetroAchievements.org](https://retroachievements.org/) ([GitHub](https://github.com/RetroAchievements), GPL-3.0 / MIT). Integrated via `RetroAchievementsService` for mastery tracking, achievement badge display, and verified MD5 hash catalog ingestion (`API_GetGameList.php?h=1`) into the DAT verification cache.
- **Evan-Amos Console Hardware Photography ([Vanamo Media](https://github.com/evan-amos)) & Preservation Hardware Archives**: High-resolution public-domain (**CC0 1.0 Universal** / Public Domain) and CC BY-SA / MIT video game console hardware photography and icons primarily sourced from [Evan-Amos](https://commons.wikimedia.org/wiki/User:Evan-Amos), supplemented for rare/indie hardware by Wikimedia Commons contributors (`Drummyfish`, `Louiemantia`, `VectorVoyager`, `Nesbox` / `SergioFLS`, `Neuroblaster`, `Tagg the Wolf`, `Achitchcock`, `Raimond Spekking`, `Rik1138`, `Marco van den Hout`, `CrazySpy`), [Libretro RetroArch Assets (`xmb/systematic`)](https://github.com/libretro/retroarch-assets) (**CC BY 4.0**), and archival hardware documentation from MarioWiki, Sega Retro, Nintendo Wiki, Video Game Kraken, and KonsolenKost, isolated with transparent backgrounds for library platform cards (`frontend/public/Content/Images/Consoles/*.png`).
- **ROM Patching Standards & Delta Encoding**: Controllarr includes a native cryptographic hash-gated patching pipeline (`RomPatchingService`) and interactive UI (`/rom-patcher`) supporting standard community ROM hack and fan translation patch specifications:
  - **BPS (Beat Patching System)**: Designed by **Near / byuu** ([byuu.net](https://byuu.net/)) for linear delta patching with source, target, and patch CRC32 integrity validation.
  - **IPS (International Patching System)**: Classic 24-bit offset binary byte-replacement patch format widely used across vintage console translation and homebrew communities.
  - **VCDIFF / xdelta (`RFC 3284`)**: IETF RFC 3284 standard for generic delta compression and portable data differencing.
- **Flash-Cart, Handheld CFW & ODE Ecosystem Targets**: Directory export layouts in `SdCardExporterService` and `VirtualLibraryService` are designed for compatibility with [MiSTer FPGA](https://github.com/MiSTer-devel) (GPL-3.0), [RetroArch](https://github.com/libretro/RetroArch) (GPL-3.0), [OnionOS](https://github.com/OnionUI/Onion) (GPL-3.0), [Batocera.linux](https://github.com/batocera-linux) (GPL-2.0), [EmulationStation DE (ES-DE)](https://gitlab.com/es-de/emulationstation-de) (MIT), [ArkOS](https://github.com/christianhaitian/arkos) / [ROCKNIX](https://github.com/ROCKNIX/distribution) (GPL-2.0), [TWiLight Menu++](https://github.com/DS-Homebrew/TWiLightMenu) (GPL-3.0), [Swiss (GameCube)](https://github.com/emukidid/swiss-gc) (GPL-2.0), Analogue openFPGA, Krikzz EverDrive, EZ-Flash, xStation, Fenrir, GDEMU, and FXPak Pro / sd2snes ([ikari_01](https://github.com/mrehkopf/sd2snes), GPL-2.0).
- **Save-File Format Conversion (`save-file-converter`)**: Native C# save-file conversion logic in `SaveFileConverterService` is modeled on [euan-forrester/save-file-converter](https://github.com/euan-forrester/save-file-converter) (**GPL-3.0**) by Euan Forrester, enabling automatic conversion across `.srm`, `.sav`, `.dsv` (DeSmuME footer), N64 combined `.srm`/`.eep`/`.sra`/`.fla`/`.mpk`, Genesis 16-bit/8-bit SRAM, GB/GBC/GBA RTC footers, and PS1 DexDrive `.gme` memory cards during SD card export.

---

## 5. Key Open-Source Libraries (.NET & Frontend)

- **SharpZipLib (`ICSharpCode.SharpZipLib`)** — [MIT License](https://github.com/icsharpcode/SharpZipLib/blob/master/LICENSE.txt) (Archive inspection, central directory CRC32 reading, and `.zip` extraction/repackaging)
- **SharpCompress** — [MIT License](https://github.com/adamhathcock/sharpcompress/blob/master/LICENSE.txt) (`.7z` and `.rar` multi-game collection archive inspection and extraction)
- **SixLabors.ImageSharp** — [Six Labors Split License / Apache-2.0](https://github.com/SixLabors/ImageSharp/blob/main/LICENSE) (Cover art and media image processing)
- **MonoTorrent** — [MIT License](https://github.com/alanmcgovern/monotorrent/blob/master/LICENSE) (BitTorrent `.torrent` file and magnet link parsing)
- **MegaApiClient (`CG.Web.MegaApiClient`)** — [MIT License](https://github.com/gpailler/MegaApiClient/blob/master/LICENSE) (Direct Mega.nz file and folder download/decryption client)
- **Dapper** — [Apache License 2.0](https://github.com/DapperLib/Dapper/blob/main/License.txt) (Micro-ORM data access)
- **FluentMigrator** — [Apache License 2.0](https://github.com/fluentmigrator/fluentmigrator/blob/main/LICENSE.txt) (SQLite & PostgreSQL schema migrations)
- **FluentValidation** — [Apache License 2.0](https://github.com/FluentValidation/FluentValidation/blob/main/License.txt) (Domain and REST API request validation)
- **SQLite / System.Data.SQLite / SourceGear.sqlite3** — [Public Domain](https://www.sqlite.org/copyright.html) / [Apache-2.0](https://github.com/ericsink/cb_sqlite)
- **Npgsql** — [PostgreSQL License](https://github.com/npgsql/npgsql/blob/main/LICENSE)
- **Polly** — [BSD-3-Clause License](https://github.com/App-vNext/Polly/blob/main/LICENSE) (Resilience and transient fault-handling policies)
- **MailKit** — [MIT License](https://github.com/jstedfast/MailKit/blob/master/License.md) (SMTP notification delivery)
- **Newtonsoft.Json** — [MIT License](https://github.com/JamesNK/Newtonsoft.Json/blob/master/LICENSE.md) (JSON serialization)
- **Swashbuckle.AspNetCore** — [MIT License](https://github.com/domaindrivendev/Swashbuckle.AspNetCore/blob/master/LICENSE) (OpenAPI v3/v5 specification generation)
- **NLog** — [BSD-3-Clause License](https://github.com/NLog/NLog/blob/master/LICENSE.txt) (Structured logging)
- **DryIoc** — [MIT License](https://github.com/dadhi/DryIoc/blob/master/LICENSE.txt) (Dependency injection container)
- **Lib.Harmony** — [MIT License](https://github.com/pardeike/Harmony/blob/master/LICENSE) (Runtime patching in `Controllarr.RuntimePatches`)
- **MiniProfiler.AspNetCore** — [MIT License](https://github.com/MiniProfiler/dotnet/blob/main/LICENSE.txt) (Optional request profiling)
- **IPAddressRange** — [MPL-2.0 License](https://github.com/jsakamoto/ipaddressrange/blob/master/LICENSE) (Trusted network CIDR range matching)
- **NUnit / Moq / FluentAssertions** — MIT / BSD-3-Clause / Apache-2.0 (Offline unit test suite)
- **React, TanStack Query, Zustand, React Router, Vite, Lucide React, Chart.js, Fuse.js, @dnd-kit, @floating-ui/react, @microsoft/signalr & TypeScript** — MIT / ISC / Apache-2.0 (Frontend SPA)
