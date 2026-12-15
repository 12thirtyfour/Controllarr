# Controllarr Project Roadmap

> **Note**: Completed architectural phases and feature milestones are moved from this roadmap into [**CHANGELOG.md**](CHANGELOG.md) upon completion. For full change history and implementation details, see [**CHANGELOG.md**](CHANGELOG.md) and the [**Controllarr Wiki**](https://github.com/12thirtyfour/Controllarr/wiki).

---

## Phase 1: Structural Refactoring & Internal Hygiene *(Combined Pass)*

1. **God-File Decomposition + Opportunistic Internal TV Symbol Renaming**:
   * Split oversized backend (`GameCatalogProxy.CatalogSync.cs`, `RomHackAutomationService.cs`, `InternetArchive.cs`, `DownloadedGamesImportService.cs`, `GameCatalogProxy.cs`, `PlatformCatalogService.cs`, `FileNameBuilder.cs`) and frontend (`MetadataSettings.tsx`, `PlatformDetails.tsx`, `PlatformDetailsRegion.tsx`, `SetupWizardModalContent.tsx`) files into focused modules, renaming remaining internal C# and TypeScript TV identifiers (`Series`, `Episode`, `Season`, `TvdbId`, `Sonarr`, `AirDate`, `Anime`, `Daily`) in those files during the same pass while preserving V3 API and database migration compatibility.
2. **Hash-First Smart Library Import (Auto-Sort Intake Scanner)**:
   * **Pre-Seeded & First-Run DAT Index**: Ship the latest DAT hash index bundled with the build and automatically update DAT catalogs on first run so every supported platform can be hash-identified immediately without requiring platforms to be added first.
   * Replace the manual folder-to-platform matching wizard with a hash-first intake scanner: point at any folder, hash ROMs/archives/CHDs in a throttled background job (`FileHashCacheService` + `ChdCacheService`), and resolve exact platforms/games via add-on-aware `DatCacheService.FindPlatformByHash` (with container/header fallbacks for `.rvz`/`.wbfs`/`.cso`/`.nsz`/`.cia` and atomic handling for multi-file `.cue`/`.gdi` disc sets).
   * Present a grouped platform review summary (including auto-adding missing platforms on approval), support **Move**, **Copy**, and **Adopt In-Place** modes, and organize verified files directly into `<RootFolder>/<Manufacturer>/<Platform>/<Region>/<GameName>` while leaving unmatched files untouched.

---

## Phase 2: Release Gate — Stable Production Release (`v1.0.0`)

* Run the full pre-merge gate (`dotnet build --configuration Release`, `corepack yarn --cwd frontend build`, full non-integration `dotnet test`), merge `develop` into `main` to build all 10 OS/arch binary distributions and multi-arch Docker image (`ghcr.io/12thirtyfour/controllarr`), and publish the official `v1.0.0` GitHub Release.
