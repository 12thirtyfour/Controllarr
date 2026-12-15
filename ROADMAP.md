# Controllarr Project Roadmap

> **Note**: Completed architectural phases and feature milestones are moved from this roadmap into [**CHANGELOG.md**](CHANGELOG.md) upon completion. For full change history and implementation details, see [**CHANGELOG.md**](CHANGELOG.md) and the [**Controllarr Wiki**](https://github.com/12thirtyfour/Controllarr/wiki).

---

## Phase 1: Structural Refactoring & Internal Hygiene *(Combined Pass)*

1. **God-File Decomposition + Opportunistic Internal TV Symbol Renaming**:
   * Split oversized backend (`GameCatalogProxy.CatalogSync.cs`, `RomHackAutomationService.cs`, `InternetArchive.cs`, `DownloadedGamesImportService.cs`, `GameCatalogProxy.cs`, `PlatformCatalogService.cs`, `FileNameBuilder.cs`) and frontend (`MetadataSettings.tsx`, `PlatformDetails.tsx`, `PlatformDetailsRegion.tsx`, `SetupWizardModalContent.tsx`) files into focused modules, renaming remaining internal C# and TypeScript TV identifiers (`Series`, `Episode`, `Season`, `TvdbId`, `Sonarr`, `AirDate`, `Anime`, `Daily`) in those files during the same pass while preserving V3 API and database migration compatibility.
2. **Hash-First Smart Library Import & Unified Hash-First Architecture**:
   * **Pre-Seeded & First-Run DAT Index**: Ship a compact, versioned DAT hash-index seed bundle with the build and automatically perform incremental first-run updates via `ContentHash` so every supported platform is hash-identifiable immediately without requiring platforms to be added first.
   * **Unified Intake & Download Import Pipeline**: Replace the manual folder-to-platform matching wizard with a hash-first intake scanner and unify **Library Import** and **Download Import** (`DownloadedGamesImportService`) onto one deterministic pipeline: extract (preserving split-chip arcade ROMsets and atomic multi-file `.cue`/`.gdi` disc sets) → hash in a throttled background job (`FileHashCacheService` + `ChdCacheService`) → resolve exact platform & game via add-on-aware `DatCacheService.FindPlatformByHash` → move/copy/adopt into `<RootFolder>/<Manufacturer>/<Platform>/<Region>/<GameName>` (leaving unmatched files untouched).
   * **Scoped Filename Parsing**: Restrict title/regex parsing strictly to indexer search queries and unhashed disc containers (`.rvz`, `.wbfs`, `.cso`, `.nsz`, `.cia`).
   * **Self-Healing `RomFile` Links & Full-Catalog Triage**: Verify tracked `RomFile` hashes against the DAT index during **Verify Integrity** / Disk Scan to automatically re-link misbound files, surface `Misfiled` matches for unadded platforms in **Library Triage** (with one-click add-platform + move), and simplify the first-run **Setup Wizard** to Root Folder → optional hash-first existing ROM folder scan.

---

## Phase 2: Release Gate — Stable Production Release (`v1.0.0`)

* Run the full pre-merge gate (`dotnet build --configuration Release`, `corepack yarn --cwd frontend build`, full non-integration `dotnet test`), merge `develop` into `main` to build all 10 OS/arch binary distributions and multi-arch Docker image (`ghcr.io/12thirtyfour/controllarr`), and publish the official `v1.0.0` GitHub Release.
