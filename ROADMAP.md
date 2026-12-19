# Controllarr Project Roadmap

> **Note**: Completed architectural phases and feature milestones are moved from this roadmap into [**CHANGELOG.md**](CHANGELOG.md) upon completion. For full change history and implementation details, see [**CHANGELOG.md**](CHANGELOG.md) and the [**Controllarr Wiki**](https://github.com/12thirtyfour/Controllarr/wiki).

---

## Phase 1: Structural Refactoring & Internal Hygiene *(Combined Pass)*

1. **God-File Decomposition + Opportunistic Internal TV Symbol Renaming**:
   * Split oversized backend (`GameCatalogProxy.CatalogSync.cs`, `RomHackAutomationService.cs`, `InternetArchive.cs`, `DownloadedGamesImportService.cs`, `GameCatalogProxy.cs`, `PlatformCatalogService.cs`, `FileNameBuilder.cs`) and frontend (`MetadataSettings.tsx`, `PlatformDetails.tsx`, `PlatformDetailsRegion.tsx`, `SetupWizardModalContent.tsx`) files into focused modules, renaming remaining internal C# and TypeScript TV identifiers (`Series`, `Episode`, `Season`, `TvdbId`, `Sonarr`, `AirDate`, `Anime`, `Daily`) in those files during the same pass while preserving V3 API and database migration compatibility.
2. **Hash-First Smart Library Import & Unified Hash-First Architecture**:
   * **Pre-Seeded & First-Run DAT Index**: Ship a compact, versioned DAT hash-index seed bundle with the build and automatically perform incremental first-run updates via `ContentHash` so every supported platform is hash-identifiable immediately without requiring platforms to be added first.
   * **Hash-First Intake Scanner & Setup Wizard**: Replace the manual folder-to-platform matching wizard (`frontend/src/AddPlatform/ImportPlatform`) with a standalone hash-first intake scanner (`Move` / `Copy` / `Adopt In-Place`, grouped platform review, auto-add missing platforms) and simplify the first-run **Setup Wizard** to Root Folder → optional hash-first existing ROM folder scan. *(Note: Strict DAT hash verification, duplicate skipping, failed download rules, disc conversion verification, and queue removal are now enforced in `AddPlatformService`, `DownloadedGamesImportService`, `CompletedDownloadService`, and `ManualImportService`.)*
   * **Full-Catalog Library Triage**: Surface `Misfiled` matches for unadded platforms in **Library Triage** (with one-click add-platform + move).
3. **ROM Patcher & ROM Hacks / Translations Workflow (#14, #16)**:
   * Streamline the ROM Patcher UI (`RomPatcherPage.tsx`): remove server-path/filter-retail/optional-title inputs, keeping file-browse for patches; auto-import verified hacked/translated ROMs via the normal library import pipeline or auto-download unverified patched ROMs directly.
   * Verify ROM+patch pairing and validate patched output hashes against DATs *after* patching, and ensure translations share the same search/download/auto-patch pipeline as ROM hacks.
4. **Expanded EmulatorJS Core Support (#15)**:
   * Audit `https://emulatorjs.org/docs4devs/cores/` and wire supported EmulatorJS cores for all covered platforms in the built-in Web Player.

---

## Phase 2: Release Gate — Stable Production Release (`v1.0.0`)

* Run the full pre-merge gate (`dotnet build --configuration Release`, `corepack yarn --cwd frontend build`, full non-integration `dotnet test`), merge `develop` into `main` to build all 10 OS/arch binary distributions and multi-arch Docker image (`ghcr.io/12thirtyfour/controllarr`), and publish the official `v1.0.0` GitHub Release.
