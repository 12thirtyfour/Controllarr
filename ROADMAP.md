# Controllarr Project Roadmap

> **Note**: Completed architectural phases and feature milestones are moved from this roadmap into [**CHANGELOG.md**](CHANGELOG.md) upon completion. For full change history and implementation details, see [**CHANGELOG.md**](CHANGELOG.md) and the [**Controllarr Wiki**](https://github.com/12thirtyfour/Controllarr/wiki).

---

## Phase 1: Frontend & Settings UX Audit Follow-Up

*(Top-level `*arr` Settings categories stay intact; improvements focus on ROM alignment, removing video-media holdovers, fixing bugs/persistence gaps, and polishing gaming workflows.)*

### 1. Settings Reorganization (Within Existing `*arr` Categories)
* Move `GitHub Personal Access Token` out of `CollectionSettings.tsx` (currently saved under `/settings/mediamanagement`) into **Indexers** or **General/Metadata**.
* Unify BIOS & Virtual Libraries navigation:
  * Surface `/bios` (`BiosSettings.tsx`) inside `Settings.tsx` and cross-link from `CollectionSettings.tsx` (while `autoDownloadRequiredBios` lives in Collection Settings and `autoInjectBios` in Libretro Settings).
  * Align `Virtual Libraries` sidebar group and route (currently under `Utilities` in `PageSidebar.tsx` but routed to `/settings/virtuallibraries` and missing from the `Settings` submenu).
* Reorder `Settings → UI` (`UISettings.tsx`): move **Style** (Themes, Match Console Theme, Console Region Naming) above **Dates**, and demote `LongDateFormat` / `TimeZone` under Advanced.
* Unhide ROM-critical settings behind "Show Advanced":
  * `DownloadClientOptions.tsx`: surface `MaxConcurrentImports` and `AutoRedownloadFailed` at standard visibility.
  * `MediaManagement.tsx`: unhide `Importing` fieldset / `ImportExtraFiles` at standard visibility.
* Folder/code hygiene: move `RegionOrderingSection.tsx` into `Settings/Collection/`, rename `Settings/Profiles/` → `Settings/VirtualLibraries/`, and split `MetadataSettings.tsx` DAT Verification Matrix into its own subcomponent.

### 2. High-Priority Frontend Bugs, Persistence & UX Fixes
* **Wave B (Persistence & Workflow Polish — Pending)**:
  * Move `CollectionSettings.tsx` + `RegionOrderingSection.tsx` (1G1R strategy/scope, revision preference, compression default, hacks/translations/homebrew toggles, drag-and-drop region order), `RetroAchievementsSettings.tsx` (username & Web API key), and `UISettings.tsx` (`matchConsoleTheme`) from browser `localStorage` to backend persistence; unify save UX in `UISettings.tsx` and split the ~199-option flat `theme` `<select>` into Base Mode (`Auto`/`Light`/`Dark`) + searchable Console Theme picker.
  * `PlatformDetails.tsx`: group maintenance actions (`Verify Integrity`, `Compress/Decompress`, `Preview Rename`, `Library Triage`) into a "Library Tools" dropdown.
  * `GameRow.tsx` / `gameOptionsStore.ts`: restore a clear Owned/Queued/Downloading/Missing `GameStatus` indicator alongside the `Play` button.
  * `InteractiveImportRow.tsx` / `SelectGameModalContent.tsx`: allow searching all games on the selected platform without requiring `Region` first (auto-filling `regionNumber`), and swap `ReleaseType` for ROM format/hash match status.
  * `ExportToSdPage.tsx`: split SD Export and Save-File Backup Sync into tabs; disable/reset compression checkboxes when the selected hardware profile requires uncompressed ROMs.
  * `RomPatcherPage.tsx`: replace unsearchable native `<select>` for `Retail Base ROM` with a filterable combobox and add a patch file dropzone.
  * `LibretroSettings.tsx` & `MetadataSettings.tsx`: replace plain text inputs for Desktop RetroArch paths and `datServerPath` with `PathInput`, add Test/Verify Path, style local DAT upload, and add drag-and-drop scraper priority ordering.
  * `Profiles.tsx` (Virtual Libraries): add **Edit** support for existing virtual libraries and standardize `autoSyncOnRefresh` / `autoSyncOnImport` copy.
  * `Naming.tsx`: wire up `useNamingExamples` for live cartridge + disc path previews.
  * `SetupWizardModalContent.tsx`: replace raw `<select>` and hardcoded English strings with `FormInput` + `translate(...)`.
  * `Indexers` options clarity: label Usenet-only (`MinimumAge`, `Retention`) and non-IA (`RssSyncInterval`) settings clearly.
  * `Tags`: update `TagsSectionDescription` in `en.json` to include Connections and omit unused Profiles.
  * `Activity/Blocklist`: add toolbar `Refresh` button and preset protocol filters.
  * `Activity/Queue`: merge/rename duplicate `Status` column labels (`Status Icon` vs `Activity`).
  * `PlatformIndex`: default `posterOptions.showTitle` to `true`, add bulk-edit support for `Collection Strategy`/`Revision Preference`/`Enable Compression`, and replace TV sort options (`OriginalLanguage`, `Rating`) with gaming sorts.
  * `InteractiveSearch`: expose `TableOptionsModal` trigger so users can hide irrelevant columns (`Peers` for IA/Usenet, `IndexerFlags`).
  * `ProwlarrSyncModalContent.tsx` & `Settings.tsx` & `PageSidebar.tsx`: move remaining hardcoded English labels to `translate(...)`.

### 3. Video/TV Holdovers & Dead Code Removal
* Remove orphaned `frontend/src/Settings/MetadataSource/` (redirects to `/settings/metadata`) and `frontend/src/ImportFolder/` (0 imports).
* Remove `seasonSearchMaximumSingleGameAge` ("Maximum Single Game Age") from Indexer modals, bulk editor, and DTOs.
* Replace TV-lifecycle `Statistics` charts (`PlatformsByStatus`, `PlatformType`, `Unreleased`, `GameQualities`) with ROM-centric metrics (Verified vs Triage, Cartridge vs Optical Disc, Top Platforms by Size/Completion %, BIOS readiness).
* Replace TV-episode `ParseResult.tsx` fields (`GameNumbers`, `AbsoluteGameNumbers`, `Special`, `FullRegion`/`fullSeason`, `MultiRegion`, `PartialRegion`, `ReleaseGroup`) with ROM parser fields (region tags, revision, disc number, format, CRC32, dump flags).
* Flatten the redundant 1-item `Wanted → Missing` sidebar submenu, remove dead hidden `Home` (`/`) sidebar item, and remove `Wanted/Missing` TV filters (`excludeSpecials`/`includeSpecials`, `seriesType`) and scene props (`sceneSeasonNumber`, `sceneGameNumber`, `sceneAbsoluteGameNumber`, `absoluteGameNumber`).
* Clean TV columns/fields across Library views: `Network` in `GameSummary.tsx`; `Language`/`OriginalLanguage` hero chips on `PlatformDetails.tsx`; unused `gameNumber`/`runtime`/`releaseGroup`/`indexerFlags` columns in `GameRow.tsx`; dead `ShowQualityProfile` toggle and `showStatuses` in `PlatformIndex`; `seriesType`/`releaseGroups`/`releaseTypes` in `Platform/usePlatform.ts`; `PlatformIndexFooterEnded` legend.
* Remove dead TV types/fields and icons: `Quality.resolution`/`minSize`/`maxSize`/`preferredSize` & `Revision.isRepack`/`real` in `Quality/Quality.ts`; `allowFingerprinting`/`seasonPackUpgrade*` in `useMediaManagementSettings.ts`; `animeGameFormat`/`multiGameStyle`/`unlicensedFolderFormat` in `useNamingSettings.ts`; `firstDayOfWeek` in `useUiSettings.ts`; `onSeriesAdd`/`onSeriesDelete`/`supportsOnSeries*` notification props; `isDaily`/`isAbsoluteNumbering`/`isPossibleSpecialGame`/`seasonPack` in `InteractiveSearch`/`InteractiveImport`; `filterBuilderValueTypes.SERIES`/`excludeUnknownSeriesItems` in Activity stores; `icons.SERIES_CONTINUING` usages; video holdover copy in `en.json` (`"(ex. for transcoding)"`, `"(.nfo will be imported as .nfo-orig)"`, `WhyCantIFindMyShow`).
* Clean up `PageSidebar.tsx` mobile `ReactDOM.findDOMNode` usage and `InteractiveImportModalContent.tsx` duplicate `!isFetching && !isFetching`.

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
