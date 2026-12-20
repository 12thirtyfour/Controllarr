# Controllarr Project Roadmap

> **Note**: Completed architectural phases and feature milestones are moved from this roadmap into [**CHANGELOG.md**](CHANGELOG.md) upon completion. For full change history and implementation details, see [**CHANGELOG.md**](CHANGELOG.md) and the [**Controllarr Wiki**](https://github.com/12thirtyfour/Controllarr/wiki).

---

## Phase 1: Structural Refactoring & Internal Hygiene

1. **Unified Intake Pipeline Finalization**:
   * Consolidate `DiskScanService.ExtractCollectionArchives` onto `ArchiveIntakeExtractor`, retire any remaining legacy `AddPlatformService` incoming-folder pathing once all callers use Smart Intake, and promote `IRomIntakePipeline` from optional (`= null` fallback) to a required DI dependency on `SmartLibraryImportService`, `AddPlatformService`, and `DownloadedGamesImportService`.
2. **God-File Decomposition + Opportunistic Internal TV Symbol Renaming**:
   * Split oversized backend (`GameCatalogProxy.CatalogSync.cs`, `InternetArchive.cs`, `RomHackAutomationService.cs`, `GameCatalogProxy.cs`, `PlatformCatalogService.cs`, `DownloadedGamesImportService.cs`, `FileNameBuilder.cs`, `ManualImportService.cs`, `DiskScanService.cs`) and frontend (`MetadataSettings.tsx`, `PlatformDetails.tsx`, `PlatformDetailsRegion.tsx`) files into focused modules, renaming remaining internal C# and TypeScript TV identifiers (`Series`, `Episode`, `Season`, `TvdbId`, `Sonarr`, `AirDate`, `Anime`, `Daily`) in those files during the same pass while preserving V3 API and database migration compatibility.

---

## Phase 2: Release Gate — Stable Production Release (`v1.0.0`)

* Run the full pre-merge gate (`dotnet build --configuration Release`, `corepack yarn --cwd frontend build`, full non-integration `dotnet test`), merge `develop` into `main` to build all 10 OS/arch binary distributions and multi-arch Docker image (`ghcr.io/12thirtyfour/controllarr`), and publish the official `v1.0.0` GitHub Release.
