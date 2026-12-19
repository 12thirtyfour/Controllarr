# Controllarr Project Roadmap

> **Note**: Completed architectural phases and feature milestones are moved from this roadmap into [**CHANGELOG.md**](CHANGELOG.md) upon completion. For full change history and implementation details, see [**CHANGELOG.md**](CHANGELOG.md) and the [**Controllarr Wiki**](https://github.com/12thirtyfour/Controllarr/wiki).

---

## Phase 1: Hash-First Intake & Full-Catalog Triage

1. **Pre-Seeded & First-Run DAT Index**:
   * Ship a compact, versioned DAT hash-index seed bundle with the build and automatically perform incremental first-run updates via `ContentHash` so every supported platform is hash-identifiable out of the box without requiring platforms to be added first.
2. **Hash-First Smart Intake Scanner & Setup Wizard**:
   * Replace the manual folder-to-platform matching wizard (`frontend/src/AddPlatform/ImportPlatform`) with a standalone hash-first intake scanner supporting **Move**, **Copy**, and **Adopt In-Place** modes, grouped platform review, and one-click auto-provisioning of missing platforms.
   * Simplify the first-run **Setup Wizard** to Root Folder → optional hash-first existing ROM folder scan.
3. **Full-Catalog Library Triage**:
   * Surface `Misfiled` matches for unadded platforms in **Library Triage** (with one-click add-platform + move) using the pre-seeded full DAT index.

---

## Phase 2: ROM Patching, Translations & Web Player Expansion

1. **ROM Patcher Menu Overhaul & Post-Patch Verification (#14, #16)**:
   * Streamline `RomPatcherPage.tsx`: remove *"Or Patch Path on Server"*, *"Explicit Base Retail ROM Server Path"*, *"Filter Retail Base ROMs"*, and *"Optional Output / Translation Title"* sections, keeping file-browse for patches.
   * Verify ROM+patch pairing and validate the **patched output hash** against DAT catalogs *after* patching: auto-import verified hacked/translated ROMs through the standard library import pipeline, or auto-download unverified patched ROMs directly with the hack title.
   * Ensure translations share the exact same search, download, and auto-patch pipeline as ROM hacks.
2. **Expanded EmulatorJS Core Support (#15)**:
   * Audit `https://emulatorjs.org/docs4devs/cores/` and add supported EmulatorJS cores for all covered platforms in the built-in Web Player.

---

## Phase 3: Structural Refactoring & Internal Hygiene

1. **God-File Decomposition + Opportunistic Internal TV Symbol Renaming**:
   * Split oversized backend (`GameCatalogProxy.CatalogSync.cs`, `RomHackAutomationService.cs`, `InternetArchive.cs`, `DownloadedGamesImportService.cs`, `GameCatalogProxy.cs`, `PlatformCatalogService.cs`, `FileNameBuilder.cs`) and frontend (`MetadataSettings.tsx`, `PlatformDetails.tsx`, `PlatformDetailsRegion.tsx`, `SetupWizardModalContent.tsx`) files into focused modules, renaming remaining internal C# and TypeScript TV identifiers (`Series`, `Episode`, `Season`, `TvdbId`, `Sonarr`, `AirDate`, `Anime`, `Daily`) in those files during the same pass while preserving V3 API and database migration compatibility.

---

## Phase 4: Release Gate — Stable Production Release (`v1.0.0`)

* Run the full pre-merge gate (`dotnet build --configuration Release`, `corepack yarn --cwd frontend build`, full non-integration `dotnet test`), merge `develop` into `main` to build all 10 OS/arch binary distributions and multi-arch Docker image (`ghcr.io/12thirtyfour/controllarr`), and publish the official `v1.0.0` GitHub Release.
