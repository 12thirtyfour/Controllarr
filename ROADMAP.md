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

## Active Phase: Release Candidate (`v1.0.0-rc.4.5`)

Controllarr is in **Release Candidate** (`v1.0.0-rc.4.5`), targeting the following remaining items in priority order:

1. **Full Backend De-Televisionization (Zero-TV Domain & Schema Unification)**:
   * Systematically eliminate remaining legacy Sonarr C# identifiers across the backend (`Series` → `Platform`, `Episode` → `Game`, `Season` → `Region`, `EpisodeFile` → `RomFile`, `TvdbId` → `CatalogId`, `AirDate` → `ReleaseDate`, `NzbDrone.Core.Tv` → `NzbDrone.Core.Platforms`) along with a coordinated database column rename migration in clean atomic batches:
     * [x] **Batch 1**: `NzbDrone.Core.Tv` (including `.Commands` / `.Events`) → `NzbDrone.Core.Platforms` namespace unification.
     * [x] **Batch 2**: Core domain entity renames (`Series` → `Platform`, `Episode` → `Game`, `Season` → `Region`, `EpisodeFile` → `RomFile`) and removal of legacy C# type aliases.
     * [x] **Batch 3**: Database schema column rename migration (`255+`) and foreign-key/property unification (`PlatformId`, `RomFileId`, `RegionNumber`, `GameNumber`).
     * [x] **Batch 4**: Metadata identifier & release date unification (`TvdbId` → `CatalogId`, `AirDate` → `ReleaseDate`) and removal of remaining dead TV columns (`TvRageId`, `TvMazeId`, `ImdbId`, `TmdbId`, `Network`, `Runtime`, `AirTime`).
     * [ ] **Batch 5**: Service, parser, specification, and API DTO parameter/property renames.
2. **First-Run Setup & Guided Onboarding Wizard**:
   * Interactive first-run setup wizard launching on initial boot before handing off to the dashboard (Authentication, Root Folders, Metadata Scrapers, Indexers).
3. **Stable Production Release (`v1.0.0`)**:
   * Merge validated RC state from `develop` into `main` to build all 10 OS/arch binary distributions and multi-arch Docker image (`ghcr.io/12thirtyfour/controllarr`), and publish the official `v1.0.0` GitHub Release.

---

## Post-1.0 Backlog

1. **Unified Library Triage, Duplicate & Misfiled ROM Sweeper**:
   * Per-platform triage drawer and dry-run "Scan & Clean Unmapped Files" tool surfacing unmatched/unverified ROMs (with computed CRC32/SHA-1 hashes), redundant duplicate ROMs, and misfiled sibling-platform ROMs (e.g., GBC in GB, Atari 2600 in 7800, SG-1000 in ColecoVision) with quick actions (Move to Platform, Delete, Ignore).
