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

1. **First-Run Setup & Guided Onboarding Wizard**:
   * Interactive first-run setup wizard launching on initial boot before handing off to the dashboard (Authentication, Root Folders, Metadata Scrapers, Indexers).
2. **Stable Production Release (`v1.0.0`)**:
   * Merge validated RC state from `develop` into `main` to build all 10 OS/arch binary distributions and multi-arch Docker image (`ghcr.io/12thirtyfour/controllarr`), and publish the official `v1.0.0` GitHub Release.

---

## Post-1.0 Engineering & Architecture Backlog

1. **Decompose Monolithic Services & Large UI Components**:
   * ✅ **Batch 1 Completed**: Split `GameCatalogProxy.cs` (8,205 lines -> 6 partial files) and `BiosService.cs` (6,961 lines -> 4 partial files).
   * ✅ **Batch 2 Completed**: Split `UnmanagedDiskScanner.cs` (2,805 lines -> 3 partial files), `GameMediaAssetService.cs` (2,555 lines -> 4 files), and `ChdCdTrackReader.cs` (2,513 lines -> 4 partial files).
   * ✅ **Batch 3 Completed**: Split `GameLauncherService.cs` (1,986 lines -> 3 files), `RomPatchingService.cs` (1,969 lines -> 3 partial files), `VirtualLibraryService.cs` (1,935 lines -> 3 files), and `SdCardExporterService.cs` (1,600 lines -> 3 files).
   * ✅ **Batch 4 Completed**: Extracted modular utilities/types/cards from `MetadataSettings.tsx`, `PlatformDetailsRegion.tsx`, `PlatformDetails.tsx`, and `InteractiveImportModalContent.tsx`.
   * Remaining target: Batch 5 — externalize static platform/BIOS catalogs into embedded JSON registries.
2. **Replace Static Mutable State with DI-Managed Cache Services**:
   * Migrate static mutable caches and cooldown state (`FileHashCacheStore`, `UnmanagedDiskScanner` CHD caches, `GameMediaAssetService`, `SdCardExporterService`, `BiosService`) into DI-managed singletons (`IFileHashCacheService`, `IChdCacheService`, etc.) to eliminate cross-test leakage and make cache invalidation explicit.
3. **Harden Error Handling (Eliminate Silent Bare `catch` Blocks)**:
   * Replace 80+ bare `catch { }` blocks across core gaming services (`UnmanagedDiskScanner`, `BiosService`, `GameLauncherService`, `ArchiveRepackService`, `FileHashCacheStore`, `GameMediaAssetService`) with narrow exception types (`IOException`, `UnauthorizedAccessException`, `JsonException`) and `Debug`/`Trace` logging.
4. **Add Automated Frontend Testing**:
   * Introduce a lightweight Vitest + React Testing Library setup in `package.json` to cover hooks, formatters, and critical interactive UI flows (`PlatformDetailsRegion`, `InteractiveImportModalContent`, `LibraryTriageDrawer`, First-Run Setup Wizard).
5. **Complete Remaining Backend TV / Sonarr Naming Cleanup**:
   * Finish post-1.0 internal C# domain renames (`ISeriesService` -> `IPlatformService`, `IEpisodeService` -> `IGameService`, `SeasonNumber` -> `RegionNumber`, `TvdbId` -> `CatalogId`, and remaining `Sonarr.*` namespaces).
6. **Unified Data-Driven Platform Registry & Repo Dependency Polish**:
   * Consolidate per-platform metadata, DAT sources, and hardware preset folder mappings into a single platform descriptor to prevent drift across `GameCatalogProxy`, `VirtualLibraryService`, `SdCardExporterService`, and `PlatformCompatibilityValidator`; update `package.json` description (add Internet Archive) and prune legacy fork dependencies (`moment`, `moment-timezone`, `prop-types`, `react-addons-shallow-compare`).
