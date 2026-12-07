# Controllarr Project Roadmap

> **Note**: Completed architectural phases and feature milestones are moved from this roadmap into [**CHANGELOG.md**](CHANGELOG.md) upon completion. For full change history and implementation details, see [**CHANGELOG.md**](CHANGELOG.md) and the [**Controllarr Wiki**](https://github.com/12thirtyfour/Controllarr/wiki).

---

## Completed Milestones (Moved to [CHANGELOG.md](CHANGELOG.md))

| Phase | Milestone Summary | Status | Reference |
| :--- | :--- | :---: | :--- |
| **Phase 1** | Foundation, .NET 10 Upgrade, Vite SPA Migration & Database Baselines (Migrations 237–240) | ✅ Completed | [2026-10-22](CHANGELOG.md#2026-10-22---architectural-foundation-batches-012) |
| **Phase 2** | HTGDB/SMDB Integration, ROM Ingestion Pipeline, Protocol Priority & Internet Archive S3/HTTP Client | ✅ Completed | [2026-10-22](CHANGELOG.md#2026-10-22---architectural-foundation-batches-012) |
| **Phase 3** | Flexible Collection Curation Engine (1G1R & Completionist), Unified Path Naming, `/platforms` UI Modernization & Global Game Search | ✅ Completed | [2026-10-23](CHANGELOG.md#2026-10-23) / [2026-10-24](CHANGELOG.md#2026-10-24) |
| **Phase 4** | Platform BIOS Files (Strict Add-On Isolation + Auto-Downloader under `Library -> BIOS Files`), `chdman`/`dolphin-tool` Compression & Virtual Symlink Libraries | ✅ Completed | [2026-10-23](CHANGELOG.md#2026-10-23) / [2026-10-24](CHANGELOG.md#2026-10-24) |
| **Phase 5** | Multi-Architecture Docker Packaging, Port `7050` Standardization & Official GitHub Wiki Suite | ✅ Completed | [2026-10-23](CHANGELOG.md#2026-10-23) / [2026-10-24](CHANGELOG.md#2026-10-24) |
| **Phase 6** | SD Card Multi-Device Exporter (15+ Hardware Targets), Live RetroAchievements API Integration & WebAssembly/Desktop Game Launcher | ✅ Completed | [2026-10-23](CHANGELOG.md#2026-10-23) / [2026-10-24](CHANGELOG.md#2026-10-24) |
| **Phase 7** | Brand Unification, AppData/DB Isolation (`~/.config/Controllarr`), Database Table Renames (`Migration 242`), Built-In GitHub Releases Updater, Collection Settings, Regional Console Themes & HTTPS Activity Queue/History | ✅ Completed | [2026-10-23](CHANGELOG.md#2026-10-23) / [2026-10-24](CHANGELOG.md#2026-10-24) |
| **Phase 8** | Cross-Referenced ROM Verification Catalogs (`No-Intro`, `Redump`, `TOSEC`, `SmokeMonster HTGDB/SMDB`, `Neo Geo AES/CD`, `Switch NSWDB`), 3-Way `EncryptionPreference` (`NotEncrypted`, `Encrypted`, `Both`) & Encrypted Version Grouping, Automated Download Cryptographic Hash Gate (`VerifiedRomHashSpecification`), Priority-Cascading Metadata Scrapers (`IGDB`, `ScreenScraper`, `TheGamesDB`, `Libretro/LaunchBox`) with API Rate-Limit Fail-Safes, `gamelist.xml` & SD Card Media Export, Local DAT/SMDB Import, Scheduled Daily DAT Catalog Auto-Updates (`UpdateDatCatalogsCommand`), Cryptographic Hash-Gated `.ips`/`.bps`/`.xdelta` Romhack & Translation Patching Pipeline (`RomPatchingService`), Disc Compression (`.chd`/`.rvz`) & `.m3u` Generation, Archive Repackaging, Sidecar Save Mobility, Compiled Binary Rename (`Controllarr`) & Production Multi-Arch `Dockerfile` + `docker-compose.yml` | ✅ Completed | [2026-10-24](CHANGELOG.md#2026-10-24) |
| **Phase 9** | Complete Controllarr Unification & Upstream Detachment: .NET Project & Solution Renaming (`Controllarr.*`), Total Elimination of TV/Sonarr Filenames & Modules across React/Vite Frontend (`Platform/`, `Game/`, `RomFile/`, `Region/`), Backend API Controllers & Models (`PlatformController`, `GameController`, `RomFileController`, `PlatformResource`, etc.), Over 93+ Test Fixtures Renamed to Video Game Domain Terminology, Dedicated ROM Patcher Menu (`/patcher`) with Automatic Import Matching, "Search for Collection" Platform Search, Partial Date Precision Handling, Internet Archive Full Package Acquisition & Multi-OS Linux Source Build Standards | ✅ Completed | [2026-10-25](CHANGELOG.md#2026-10-25) - [2026-11-04](CHANGELOG.md#2026-11-04) |

---

## Active Phase: Release Candidate Verification & Multi-Platform Testing (`v1.0.0-rc.4.5`)

Controllarr has entered **Release Candidate** (`v1.0.0-rc.4.5`). All 10 OS/architecture binary distributions and multi-arch Docker images are built from `main` for end-to-end validation:
* **First-Run Setup & Guided Onboarding Wizard**:
  * Interactive first-run setup wizard launching on initial boot before handing off to the dashboard (Authentication, Root Folders, Metadata Scrapers, Indexers).
* **Multi-OS Live Testing**:
  * Real-world testing across macOS, Windows, Linux, and Docker for Usenet (`Newznab`), BitTorrent (`Torznab`), and HTTPS (`InternetArchive`).
  * Continuous UI/UX polish based on live testing feedback.
* **Torznab / Newznab Game-Specific Indexer Attributes & Volume Factors**:
  * Extend `Torznab` and `Newznab` indexer definitions with game-specific category attributes (ROM container format hints, region tags, and download/upload ratio volume factors) for specialized private retro trackers.

### Phase: Release Candidate (RC) & Production Distribution
*Once features work fully as expected in Beta, advance to Release Candidate:*
* **v1.0.0 Release Candidate (RC)**:
  * Maintain pre-release tag `v1.0.0-rc.4.5` to build and validate all 10 OS/arch binary distributions and multi-arch Docker image (`ghcr.io/12thirtyfour/controllarr`) via the production release pipeline.
* **Stable Production Release (v1.0.0)**:
  * Merge validated RC state into `main` and publish official `v1.0.0` release.

---

## Pitched Ideas & Future Enhancements (Post-1.0 Backlog)

* **Battery Save & Save State Synchronization**:
  * Optional bi-directional backup and synchronization of `.srm`/`.sav` battery saves and emulator save states across local emulators, network shares, and handheld SD cards.
* **Existing Library Duplicate & Misfiled ROM Sweeper (with Dry-Run Preview)**:
  * Manual "Scan & Clean Unmapped Files" action to preview and remove redundant duplicate ROMs on disk and relocate misfiled sibling-platform ROMs (e.g., GBC in GB, Atari 2600 in 7800, SG-1000 in ColecoVision).
* **Per-Platform "Unmatched Files" Triage Drawer**:
  * Surface unverified/rejected ROMs (homebrew, ROM hacks, bad dumps) per platform with computed CRC32/SHA-1 hashes and quick actions (Move to Platform, Delete, Ignore).
* **Preservation Database Expansion (Phased Rollout)**:
  * **Phase B — MAME Software Lists (Consoles, Add-ons & Handhelds Only)**: Ingest `mamedev/mame/hash/*.xml` for unrepresented consoles, add-ons (Satellaview, Sufami Turbo, N64DD, GBA e-Reader, Sega Pico, SuperGrafx), and handhelds (Game.com, Supervision, Mega Duck, Gamate, Game & Watch). **Strict no-arcade policy**: exclude arcade/cabinet lists with **Neo Geo (AES/MVS)** as the sole exception.
  * **Phase C — Digital Storefront Catalogs**: Add **NoPayStation** `.tsv` catalogs (PS Vita, PS3 PSN, PSP PSN/Minis, PS1/PS2 Classics), **Switch TitleDB** (`blawar/titledb` for eShop/updates/DLC), and **3DS TitleDB / hShop** metadata.
* **Full Backend De-Televisionization (Zero-TV Domain & Schema Unification)**:
  * Systematically eliminate remaining legacy Sonarr C# identifiers across the backend (`Series` → `Platform`, `Episode` → `Game`, `Season` → `Region`, `EpisodeFile` → `RomFile`, `TvdbId` → `CatalogId`, `AirDate` → `ReleaseDate`, `NzbDrone.Core.Tv` → `NzbDrone.Core.Platforms`) along with a coordinated database column rename migration in clean atomic batches.
* **Collection Search Enhancements (Remaining Items)**:
  * **Direct Internet Archive Collection Files Over `/compress/{id}`**: Inspect cached `/metadata/{id}/files` manifests for top Internet Archive collection hits to prefer pre-packed `.zip`/`.7z` files over dynamic `/compress/{id}` endpoints and confirm target platform file presence before grabbing.
  * **Smarter Disc-Platform Collection Handling**: Keep automatic `SearchCollectionFirst` off for large DVD/Blu-ray systems (`ps2`, `ps3`, `wii`, `wiiu`, `xbox`, `xbox360`, `switch`), while allowing manual collection search (and smaller CD systems like Sega CD, TurboGrafx-CD, Neo Geo CD, 3DO) with a configurable size ceiling.
  * **Automatic Post-Collection Gap-Fill Search**: When a full-set collection finishes importing in `CompletedDownloadService`, automatically queue a targeted missing-game search for only the remaining unfulfilled monitored games on that platform.
