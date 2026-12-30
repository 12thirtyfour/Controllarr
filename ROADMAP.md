# Controllarr Project Roadmap

> **Note**: Completed architectural phases and feature milestones are moved from this roadmap into [**CHANGELOG.md**](CHANGELOG.md) upon completion. For full change history and implementation details, see [**CHANGELOG.md**](CHANGELOG.md) and the [**Controllarr Wiki**](https://github.com/12thirtyfour/Controllarr/wiki).

---

## Phase 1: Frontend & Settings UX Audit Follow-Up

*(Top-level `*arr` Settings categories stay intact; improvements focus on ROM alignment, removing video-media holdovers, fixing bugs/persistence gaps, and polishing gaming workflows.)*

### 1. High-Priority Frontend Bugs, Persistence & UX Fixes *(Wave B2 — Remaining)*
* Move `CollectionSettings.tsx` + `RegionOrderingSection.tsx` (1G1R strategy/scope, revision preference, compression default, hacks/translations/homebrew toggles, drag-and-drop region order), `RetroAchievementsSettings.tsx` (username & Web API key), and `UISettings.tsx` (`matchConsoleTheme`) from browser `localStorage` to backend persistence; unify save UX in `UISettings.tsx`.
* `PlatformDetails.tsx`: group maintenance actions (`Verify Integrity`, `Compress/Decompress`, `Preview Rename`, `Library Triage`) into a "Library Tools" dropdown.
* `InteractiveImportRow.tsx` / `SelectGameModalContent.tsx`: allow searching all games on the selected platform without requiring `Region` first (auto-filling `regionNumber`), and swap `ReleaseType` for ROM format/hash match status.
* `Profiles.tsx` (Virtual Libraries): add **Edit** support for existing virtual libraries and standardize `autoSyncOnRefresh` / `autoSyncOnImport` copy.
* `MetadataSettings.tsx`: style local DAT upload and add drag-and-drop scraper priority ordering.
* `LibretroSettings.tsx`: add Test/Verify Path action for desktop RetroArch paths.
* `Naming.tsx`: wire up `useNamingExamples` for live cartridge + disc path previews.
* `SetupWizardModalContent.tsx`: replace raw `<select>` and hardcoded English strings with `FormInput` + `translate(...)`.
* `PlatformIndex`: add bulk-edit support for `Collection Strategy` / `Revision Preference` / `Enable Compression`.
* `ProwlarrSyncModalContent.tsx` & `Settings.tsx` & `PageSidebar.tsx`: move remaining hardcoded English labels to `translate(...)`.

### 3. Video/TV Holdovers & Dead Code Removal *(Remaining Deferred Items)*
* Consolidate `frontend/src/Settings/MetadataSource/` into `Settings/Metadata/` (still actively imported for metadata language settings).
* Consolidate/remove `frontend/src/ImportFolder/useImportFolders.ts` (still actively imported by `ImportPlatform.tsx`).
* Clean remaining internal TV identifiers (`onSeriesAdd`/`onSeriesDelete`/`supportsOnSeries*` notification props, `isDaily`/`isAbsoluteNumbering`/`isPossibleSpecialGame`/`seasonPack` in `InteractiveSearch`/`InteractiveImport`, `filterBuilderValueTypes.SERIES`/`excludeUnknownSeriesItems` in Activity stores, backend `seasonSearchMaximumSingleGameAge` DTO field).
* Clean `PlatformIndexFooterEnded` legend text and `PlatformIndex` `showStatuses`.

### 4. High-Value ROM/Gaming UX Additions
* In-platform quick search/filter bar (title, Owned/Missing/Queued, Verified, RetroAchievements, Retail-only) and optional box-art grid view in `PlatformDetails.tsx`.
* Platform-level triage count badge on the `Library Triage` toolbar button in `PlatformDetails.tsx`.
* Inline search + Platform filter in `Wanted/Missing`, `Activity/History`, and `InteractiveImport` (plus "Rejected / Unmatched Only" toggle in `InteractiveImport`).
* DAT hash/verification info (CRC32/MD5/SHA-1, No-Intro/Redump/TOSEC badge, format) and direct **Play Now** / **Open in ROM Patcher** / **Verify Hash** quick actions in `GameSummary.tsx` / `RomFileRow.tsx`, plus DAT match status in `InteractiveImport`.
* Per-media compression/archival format rules (cartridge `.zip`/`.7z`/raw; disc `.chd`/`.rvz`/`.cso`/`.cue+.bin`), post-conversion cleanup, `chdman`/`dolphin-tool` paths, and hash-verification/quarantine policy settings.
* Expose already-defined `encryptionPreference` and `preferEncryptedRoms` options in `CollectionSettings.tsx`.
* Libretro configurable saves/states directory (centralized folder vs alongside ROMs for Syncthing/flash-cart sync) and WebPlayer core switcher + save-state sync back to library.
* SD Export size estimator, target free-space check, dry-run folder tree preview, and export filter (Verified Retail / Favorites) in `ExportToSdPage.tsx`.
* Root Folder / download client output shortcuts in `InteractiveImportSelectFolderModalContent.tsx`.
* ROM-specific Notification triggers: **On Hash Verification Failure / Triage**, **On DAT Catalog Update**, and **On Disc Compression Complete**.
* `System → Status` ROM toolchain & DAT summary card (`chdman`, `dolphin-tool`, `7z`/`unrar` versions, DAT index status, staging disk space).
* `FirstRun` Setup Wizard quick-start console region naming (`US`/`EU`/`JP`) and 1-click Internet Archive / Prowlarr Sync shortcut.

---

## Phase 2: Structural Refactoring & Internal Hygiene

1. **God-File Decomposition + Opportunistic Internal TV Symbol Renaming**:
   * Split oversized backend (`GameCatalogProxy.CatalogSync.cs`, `InternetArchive.cs`, `RomHackAutomationService.cs`, `GameCatalogProxy.cs`, `PlatformCatalogService.cs`, `DownloadedGamesImportService.cs`, `FileNameBuilder.cs`, `ManualImportService.cs`, `DiskScanService.cs`) and frontend (`MetadataSettings.tsx`, `PlatformDetails.tsx`, `PlatformDetailsRegion.tsx`) files into focused modules, renaming remaining internal C# and TypeScript TV identifiers (`Series`, `Episode`, `Season`, `TvdbId`, `Sonarr`, `AirDate`, `Anime`, `Daily`) in those files during the same pass while preserving V3 API and database migration compatibility.

---

## Phase 3: Release Gate — Stable Production Release (`v1.0.0`)

* Run the full pre-merge gate (`dotnet build --configuration Release`, `corepack yarn --cwd frontend build`, full non-integration `dotnet test`), merge `develop` into `main` to build all 10 OS/arch binary distributions and multi-arch Docker image (`ghcr.io/12thirtyfour/controllarr`), and publish the official `v1.0.0` GitHub Release.
