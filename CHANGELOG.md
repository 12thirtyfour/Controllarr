# Changelog

All notable changes to **Controllarr** are documented in this file.

---

## 2026-12-14

### Added & Improved
- **Amstrad GX4000 MAME Software List (`gx4000.xml`) DAT Feed (`GameCatalogProxy.CatalogSync.cs`)**: Wired MAME's `gx4000.xml` software list catalog and ROM hashes into `gx4000` so 1990 commercial retail `.bin` releases (`Pang`, `Burnin' Rubber`, `Dick Tracy`, `Navy Seals`, etc.) populate and hash-verify alongside Libretro's TOSEC homebrew entries.
- **Automatic Save-File Conversion on SD Card Export (`SaveFileConverterService.cs`, `SdCardExporterService.cs`, `SdCardExportController.cs`, `ExportToSdPage.tsx`)**: Added native C# save conversion modeled on `euan-forrester/save-file-converter` (GPL-3.0) with an **Include & Convert Save Files** option on SD Card Export, automatically converting NDS `.dsv` ⇄ `.sav`, N64 RetroArch combined `.srm` ⇄ `.eep`/`.sra`/`.fla`/`.mpk`/`.sav` (with 32-bit byte-swapping), Genesis 16-bit ⇄ 8-bit SRAM, GB/GBC/GBA `.srm` ⇄ `.sav` (with RTC footer stripping), and PS1 DexDrive `.gme`/`.mcr`/`.srm`/`.sav` into the target device's save directory.
- **Tier 2 Feature Surfacing, Save Sync & Acquisition/Bundle Optimizations**:
  - **Global Library Triage Summary & Health Check (`LibraryTriageService.cs`, `LibraryTriageController.cs`, `LibraryTriageCheck.cs`, `PlatformIndex.tsx`)**: Added cached `GET /api/v5/platforms/triage/summary` aggregation (invalidated on triage move/delete/ignore), a `LibraryTriageCheck` system health check, and a Library Index alert banner with direct links to affected platforms.
  - **Direct ROM Patcher Links (`GameRow.tsx`, `RomPatcherPage.tsx`)**: Added one-click `"Open in ROM Patcher"` buttons on `ROM Hacks` and `Translations` game rows pre-populating platform, game title, and base ROM selection via query params.
  - **RetroAchievements Mastery on Library Index (`useRetroAchievementsSummary.ts`, `PlatformIndexPoster.tsx`, `PlatformIndexRow.tsx`)**: Surfaced per-platform achievement mastery percentages and tooltips directly on Library Index posters and table rows.
  - **Optional Post-Import Virtual Library Auto-Sync (`VirtualLibraryModels.cs`, `VirtualLibraryService.cs`, `Profiles.tsx`)**: Added an `AutoSyncOnImport` profile option with 5-second debounced `GameImportedEvent` handling to keep MiSTer, RetroArch, Analogue Pocket, OnionOS, Batocera, and EverDrive symlinks updated after ROM imports.
  - **On-Demand Per-Platform Integrity Check (`PlatformDetails.tsx`, `CommandNames.ts`)**: Added a `Verify Integrity` toolbar action in Platform Details dispatching `LibraryIntegrityCheckCommand` for that platform.
  - **Save-File & Memory-Card Backup Sync (`SaveSyncService.cs`, `SaveSyncController.cs`, `ExportToSdPage.tsx`)**: Added `.srm`/`.sav`/`.mcr`/`.gci`/`.dsv`/`.ps2` scan and sync (`Backup`, `Restore`, `Two-Way Sync`, optional `.bak` snapshots, and MiSTer/OnionOS/Analogue Pocket/Batocera/RetroArch presets) alongside SD Card Export.
  - **Auto Collection-Search Fallback & Vite Chunk Splitting (`PlatformSearchService.cs`, `vite.config.ts`, `AppRoutes.tsx`)**: Added automatic `PlatformCollectionSearch` fallback for monitored pack-only platforms with 0 files and 0 single-game hits, lazy-loaded `PlatformDetailsPage`, and configured Vite `manualChunks` (`vendor-react`, `vendor-query`, `vendor-charts`, `vendor-icons`, `vendor-ui`).
- **Tier 1 Storage, Polling & Legacy Cleanup Optimizations**:
  - **Skip Unchanged DAT Re-Insertion (`DatFile.cs`, `257_add_dat_file_content_hash.cs`, `DatCacheService.cs`)**: Added deterministic SHA-256 `ContentHash` tracking on `DatFiles` so `InsertBatch` skips redundant `DELETE`/`INSERT` cycles and `DatDatabaseUpdatedEvent` broadcasts when upstream DAT/SMDB payloads are unchanged.
  - **Coalesced HTTP Download Manifest Writes (`InternetArchive.cs`)**: Debounced queued manifest persistence (500 ms), removed intermediate in-progress disk writes, reused a shared `JsonSerializerOptions` instance, and skipped redundant writes when serialized JSON is unchanged while flushing immediately on `Completed`/`Failed`/removal.
  - **Log Rollover Churn Reduction (`MediaFileTableCleanupService.cs`, `ExtraFileService.cs`, `ImportListSyncService.cs`)**: Demoted per-file cleanup and empty import-list poll `Debug` messages to `Trace`.
  - **Scoped Import List Polling & Exposed RSS Sync Interval (`TaskManager.cs`, `IndexerOptions.tsx`)**: Kept `RssSyncCommand` active for Usenet/Torrent indexers and restored the `RSS Sync Interval` setting in Settings → Indexers → Options, while disabling `ImportListSyncCommand` when no automatic-add import lists are configured and polling hourly when enabled.
  - **Orphaned Quality, Dead Search Paths & Hardcoded Trackers Removal**: Deleted V5 `QualityProfileController`/`QualityProfileSchemaController`, orphaned frontend `useQualityProfiles.ts`, `QualityDefinitionModel.ts`, `usePendingItemsStore.ts`, unused `ManageImportListsModal` quality columns, 25 unused quality/TV localization keys in `en.json`, dead `SearchDaily`/`SearchAnime`/`SearchSpecial` branches in `ReleaseSearchService.cs`, and obsolete hardcoded trackers (`FileList`, `IPTorrents`, `Nyaa`, `Torrentleech`).
- **HTGDB Tier 3 Scoping, Audio Pack Exclusion, Demo/Magazine Separation & Wii Virtual Console Split**:
  - **Tier 3 Add-On & Sibling Scoping (`GameCatalogProxy.CatalogSync.cs`)**: Routed `satellaview`, `sufamiturbo`, `64dd`, `supergrafx`, `ngp`, and `ws` to their source HTGDB SMDBs and scoped them strictly to their Tier 3 / dedicated folders.
  - **Global Audio Pack Exclusion (`GameCatalogProxy.CatalogSync.cs`)**: Excluded HTGDB audio/music pack directories (`4 SPC`, `SPC`, `NSF Music`, `VGM Music`, `Music Player`, `Soundtrack`, `Chiptune`, `GBS`, `HES`) and audio/player extensions (`.spc`, `.nsf`, `.nsfe`, `.vgm`, `.vgz`, `.gbs`, `.hes`, `.psf`, `.gsf`, `.usf`, `.2sf`, `.rsn`, `VGM Player`) across all platforms.
  - **Magazines & Samplers vs. Dedicated Game Demos (`RegionHelper.cs`)**: Kept dedicated single-game `(Demo)` releases in their retail geographic region as `Demo` revisions while restricting HTGDB `Region 8` (`Books, Magazines, and Samplers`) entries to Tier 4 `Betas, Prototypes, Revisions` / `Samples` / `Samplers` & `Magazines`.
  - **Nintendo Wii Virtual Console (`wiivc`) Split (`platforms_catalog.json`, `PlatformCatalogService.cs`, `GameCatalogProxy*.cs`, `PlatformCompatibilityValidator.cs`, `DatCacheService.cs`, `InternetArchiveRequestGenerator.cs`, `wiivc.png`)**: Split Wii Virtual Console into its own dedicated platform (`wiivc`, `CatalogId: 1098`) using the Wii/WiiWare console artwork, routing `Virtual Console` / `VC-*` releases into `wiivc` and excluding them from `wii`, `wiiware`, and `gba`.
  - **Nintendo Wii U Virtual Console (`wiiuvc`) & Nintendo 3DS Virtual Console (`3dsvc`) Splits (`platforms_catalog.json`, `PlatformCatalogService.cs`, `GameCatalogProxy*.cs`, `PlatformCompatibilityValidator.cs`, `DatCacheService.cs`, `InternetArchiveRequestGenerator.cs`, `wiiuvc.png`, `3dsvc.png`)**: Split Wii U Virtual Console (`wiiuvc`, `CatalogId: 1099`) and 3DS Virtual Console (`3dsvc`, `CatalogId: 1100`) into dedicated add-on platforms using their parent console artwork, routing `(Virtual Console)` / `VC-*` entries exclusively to `wiiuvc` / `3dsvc` and excluding Virtual Console releases from `wiiu`, `wiiueshop`, `3ds`, `3dseshop`, and all non-VC platforms.
  - **Xbox 360 / Retail Edition-Suffix Title Matching (`DownloadDecisionMaker.cs`)**: Added trailing edition-suffix stripping (`Ultimate Edition`, `Game of the Year Edition`, `GOTY`, `Platinum Hits`, `Greatest Hits`, `Definitive Edition`, `Collector's Edition`, etc.) in `SearchEpisodeTitleLookup` so edition-suffixed releases (e.g. `Fallout New Vegas Ultimate Edition XBOX360-SPARE`) match their base catalog game.
  - **Built-In Lexaloffle BBS (PICO-8) Fallback & Uzebox Archive.org Support (`LexaloffleSearchService.cs`, `LexaloffleParser.cs`, `ReleaseSearchService.cs`, `InternetArchiveRequestGenerator.cs`, `InternetArchive.cs`, `PlatformCatalogService.cs`)**: Wired automatic built-in Lexaloffle BBS search (`lexaloffle.com/bbs/lister.php` / `get_cart.php`) into `ReleaseSearchService.Dispatch` for PICO-8 searches after configured IA/Usenet/Torrent indexers (no manual indexer configuration needed), preserved compound `.p8.png` extensions in the HTTP download client, and added curated Archive.org Uzebox collections (`uzebox_bt`, `pack-roms-uzebox`) and fantasy console search clauses in `InternetArchiveRequestGenerator`.
  - **Docker Headless `dolphin-tool` Build (`Dockerfile`)**: Added a source build fallback for `dolphin-tool` (`dolphin-emu/dolphin` tag `2609`, CLI-only headless CMake build) in Stage 3 (`tools-extract`) when `apt-get` does not provide `dolphin-tool`, enabling GameCube and Wii `.rvz` compression inside Docker containers.
  - **Lazy Region Table Computation (`PlatformDetailsRegion.tsx`)**: Short-circuited `displayRows` grouping and sorting while a region is collapsed (`!isExpanded`), keeping the existing windowed virtualizer active for expanded regions without upfront CPU lag on huge platforms.
  - **Global Quick-Jump Search (`Ctrl+K` / `/`) Across Games & Platforms (`GameRepository.cs`, `GameService.cs`, `GameController.cs`, `PlatformSearchInput.tsx`, `GameDetailsModalContent.tsx`, `useKeyboardShortcuts.ts`)**: Added `GET /api/v5/game/search` and extended the header quick-jump search (`Ctrl+K`, `/`, or `s`) to search individual games across all added platforms and open Game Details (with on-demand fetch fallback) or launch downloaded games directly in the Web Player.

### Fixed
- **Overnight Log Fixes & Library Triage Rescan Feedback**:
  - **Fix `chdman` Thread Flag (`DiscCompressionService.cs`, `DiscCompressionServiceFixture.cs`)**: Switched `-j` to `-np` (`--numprocessors`) on `chdman createcd` / `createdvd` so Dreamcast `.gdi` and CD-i `.cue` CHD compression succeeds instead of failing with `Option '-j' not valid for this command`.
  - **Remove Dead NoPayStation PS2 URL (`GameCatalogProxy.CatalogSync.cs`)**: Removed `"ps2" => "https://nopaystation.com/tsv/PS2_GAMES.tsv"` from `GetNoPayStationTsvUrl` to eliminate repeated `404 NotFound` warnings during PS2 catalog syncs.
  - **Guard `AggregateLanguages` String Bounds (`AggregateLanguages.cs`)**: Clamped `String.Remove` length against `releaseTokens.Length` so short/mismatched release token strings never throw `ArgumentOutOfRangeException`.
  - **Library Triage Rescan Visual Feedback (`LibraryTriageDrawer.tsx`)**: Replaced the plain `Rescan` button with a `SpinnerButton` (`Rescanning...` while active) and added a completion banner showing the updated unmapped file count.

---

## 2026-12-13

### Added & Improved
- **UX & Performance Improvements**:
  - **Cross-Platform Add-On & Sibling Bleed Exclusion (Preserving Sega CD 32X)**:
    - Expanded `GameCatalogProxy.ShouldSkipSmdbPathForPlatform` to exclude add-on and sibling-platform HTGDB SMDB folders/extensions across `snes` (Satellaview/BS-X, Sufami Turbo `.st`), `nes` (Famicom Disk System `.fds`), `n64` (64DD `.ndd`), `genesis` (32X `.32x`, Sega CD, Master System `.sms`, SG-1000 `.sg`, Game Gear `.gg`), `sms` (SG-1000 `.sg`, Game Gear `.gg`), `tg16` (SuperGrafx `.sgx`, PC Engine CD/TurboGrafx-CD), `gba` (Game Boy/Color `.gb`/`.gbc`), `gb` (GBC `.gbc`), `gbc` (GB `.gb`), `ngpc` (NGP `.ngp`), and `wonderswan` (monochrome WonderSwan `.ws`), while explicitly keeping `Sega CD/3 Sega CD 32X` inside `segacd`.
    - Added `IsSuperGrafxEntry` and `IsSufamiTurboEntry` guards in `GameCatalogProxy.cs` to keep SuperGrafx (`SGX`/`.sgx`) out of `tg16` and Sufami Turbo (`.st`) out of `snes`.
    - Prevented shared-console RetroAchievements cached DATs from injecting sibling-platform entries into catalogs with authoritative retail feeds, and removed the duplicate `Nintendo - Nintendo DSi.dat` feed from `nds` (since `dsiware` is its own platform).
  - **Exclusive Satellaview (`BS`) Catalog Routing**:
    - Excluded all Satellaview / `BS` entries (broadcasts, magazines, hacks, and translations) from the Super Nintendo (`snes`) catalog in `GameCatalogProxy.cs` and routed SNES-sourced BS DAT entries directly into the **Nintendo Satellaview** (`satellaview`) catalog.
    - Added `.sfc` and `.smc` alongside `.bs` to Satellaview's allowed ROM extensions in `PlatformCatalogService.cs` so patched BS ROMs and translations import cleanly under Satellaview.
  - **Platform Edit & Bulk Edit Modal Cleanup**:
    - Removed redundant/non-working region monitoring checkboxes (`Track Unlicensed`, `Track ROM Hacks`, `Track Translations`, `Track Aftermarket & Homebrew`, `Track Utilities`, `Track Books, Magazines, and Samplers`) and `MonitorNewSeasons` from `EditPlatformModalContent.tsx` in favor of the platform/region monitoring toggles, keeping `Monitored`, `Collection Strategy`, `1G1R Revision Preference`, `Pinned Version / Revision`, `ROM Encryption Preference`, `Path`, and `Tags`.
    - Removed legacy `MonitorNewItems` and `PlatformType` dropdowns from the bulk platform edit modal (`Platform/Index/Select/Edit/EditPlatformModalContent.tsx`).
  - **Queue Import Blocking & Unmonitored Match Clarity**:
    - Updated `CompletedDownloadService` to auto-fail and blocklist multi-file downloads with 0 imported games when they contain only empty-archive (`ArchiveFile`) or other auto-fail rejections, instead of holding them for manual import.
    - Updated `DownloadedGamesImportService` and `QueueRow.tsx` so `UnmonitoredDatMatch` holds remain in the queue with an explicit `"Unmonitored Match"` status pill and a clear explanation of why the ROM is held and how to keep or discard it.
  - **Full Quality / Quality Profile / Cutoff Removal**:
    - Removed `QualityAllowedByProfileSpecification`, `UpgradeAllowedSpecification`, `GameCutoffService`, `CutoffUnmetGameSearchCommand`, V3/V5 `CutoffController`, and V3/V5 `QualityDefinitionController` (along with associated tests and `PlatformScannedHandler` cutoff-search dispatch), while keeping internal `QualityProfile` / `QualityDefinition` DB migration models intact for schema compatibility.
    - Removed all Quality, Quality Profile, and Cutoff Unmet UI components (`Wanted/CutoffUnmet`, `InteractiveImport/Quality`, `GameQuality`, `RomFileQuality`, `QualityProfileSelectInput`, Quality/QualityProfile filter builders, and Quality columns/modals/badges across `GameStatus`, `GameSummary`, `GameHistory`, `PlatformHistory`, `InteractiveImport`, `OverrideMatch`, `ParseResult`, `EditPlatformModalContent`, `EditImportListModalContent`, `usePlatform`, `useHistory`, `useQueue`, `useStatistics`, and `useMissing`).
  - **No Quality Upgrades or Re-Searching for Already-Imported Games**:
    - Updated `UpgradeDiskSpecification` so already-imported hash-verified ROMs (and region/collection packs with 0 missing games) are never re-downloaded for TV-style quality upgrades, while packs filling missing games continue to be accepted.
    - Updated `GameSearchService` to skip already-imported (`HasFile`) games in `GameSearchCommand` and `SearchForBulkEpisodes`, and turned `CutoffUnmetGameSearchCommand` into a no-op.
    - Removed the obsolete `/wanted/cutoffunmet` route from `AppRoutes.tsx`.
  - **Low-CPU Multitasking & Compression Throttling**:
    - Raised `CommandExecutor.THREAD_LIMIT` from `3` to `6` so quick UI-triggered tasks don't stall behind background jobs.
    - Scoped `RequiresDiskAccess` locking in `CommandQueue` by platform ID so disk operations on different platforms (up to 3) run concurrently while same-platform and global disk operations remain serialized.
    - Added configurable `MaxConcurrentDownloads` (`1–6`, default `2`) to `InternetArchiveSettings` / `InternetArchive` download client.
    - Throttled `chdman` (`-j` capped to half of `Environment.ProcessorCount`) and set `ProcessPriorityClass.BelowNormal` in `ProcessProvider.StartAndCapture` for `chdman`, `dolphin-tool`, and `extract-xiso` so disc compression never pegs the system CPU.
  - **Live Stage-by-Stage Import & Compression Progress in Queue**: Updated `DownloadedGamesImportService` and `RomFileMovingService` to emit specific stage labels (`Verifying Hash...`, `Repacking ZIP...`, `Compressing to ZIP...`, `Compressing to CHD...`, `Compressing to RVZ...`, `Compressing to XISO...`) and rendered live inline spinner/status pills in `QueueRow.tsx` for active imports, warnings, and errors.
  - **Queue "Needs Attention" Banner & Sidebar Badge Tooltip**: Added a summary banner in `Queue.tsx` when blocked, warning, or failed items are present with one-click **Select Attention Items**, **Manual Import Blocked**, and **Remove All Attention Items** actions, plus descriptive hover tooltips on the sidebar `QueueStatus` badge.
  - **SQLite Optimization Housekeeper**: Added `OptimizeSqliteDatabase` (`PRAGMA optimize;` and `PRAGMA wal_checkpoint(TRUNCATE);` on SQLite databases) to keep query latency fast as libraries grow.
  - **Interactive Search Quick Filter Pills**: Added one-click toggle pills (`Hide Rejected`, `Approved`, `CHD / RVZ`, `Collections`, `Single Games`, and `Clear filters`) with live counts in `InteractiveSearch.tsx`.

### Removed & Changed
- **TV Vocabulary & Legacy Holdover Cleanup**:
  - Removed 68 dead TV localization keys from `en.json` (`Calendar*`, `ICal*`, `DownloadPropersAndRepacks*`, `Proper`, `Repack`, `Daily*`, `Finale*`, `Premiere*`, `ImdbId`, `ImportListsImdb*`, `AirsTbaOn`, `Tba`, `EpisodeTitleRequiredHelpText`, `GameTitleRequiredHelpText`, `SelectSeason`, `SelectSeries`, `TvdbId*`, `SearchByTvdbId`) and updated active keys (`IndexerSettingsCategoriesHelpText`, `CatalogId`, `CatalogIdExcludeHelpText`, `SearchByCatalogId`, `SelectPlatform`, `SelectRegion`).
  - Cleaned up frontend UI strings and dead TV components: updated `SelectPlatformModalContent.tsx` header to `Select Platform`, replaced `TvdbId` / `SearchByTvdbId` / `Tba` references with gaming equivalents, removed `FinaleType.tsx` / `getFinaleTypeName.ts`, `CALENDAR` entity, `calendarWeekColumnHeader`, `Daily` / `Proper` / `Repack` UI badges/rows in `GameQuality.tsx` and `ParseResult.tsx`, and dead `isAnime` / `'series'` / `'season'` identifiers in `InteractiveImport` and `OverrideMatchModalContent.tsx`.
  - Updated backend user-facing warnings and rejections in `CompletedDownloadService.cs` and `IndexerTagSpecification.cs` from `Series` to `Platform`, removed `CalendarWeekColumnHeader` from `IConfigService`/`ConfigService`/V3/V5 UI config resources, removed `sonarr.db`/`nzbdrone.db`/`sonarr_backup_` legacy restore/migration holdovers from `BackupService.cs` and `AppFolderFactory.cs`, and renamed `RegionHelper.LegacySeasonFolderMappings` to `LegacyRegionFolderMappings` without TV `"Season "`/`"Specials"` entries.

### Removed
- **Complete `ffprobe`, `FFMpegCore`, `MediaInfo`, and Video Sample-Detection Removal**:
  - Removed `Openur.FFMpegCore` and `Openur.FFprobeStatic` NuGet dependencies from `Controllarr.Core.csproj` as well as `ffprobe` permission handling from `Dockerfile`, `InstallUpdateService.cs`, `.github/actions/package/package.sh`, and `.github/actions/test/action.yml`, and removed the `Openur.FFMpegCore / Openur.FFprobeStatic` entry from `THIRD_PARTY_NOTICES.md`.
  - Deleted all leftover video/MediaInfo probing, HDR/codec/subtitle stream formatting, and TV sample-detection code (`MediaInfo/*`, `DetectSample*`, `AugmentLanguageFromMediaInfo`, `AugmentQualityFromMediaInfo`, `MediaInfoResource`, `MediaInfoStreamResource`, `EnableMediaInfo`, `StreamingExtensions`, `{MediaInfo ...}` naming tokens, `Sonarr_EpisodeFile_MediaInfo_*` script env vars, and `GetFilesWithoutMediaInfo()`), and cleaned TV/movie extra folder/file patterns in `DiskScanService.cs`.
  - Removed the frontend `MediaInfo` popover, `MediaInfo.tsx`, `typings/MediaInfo.ts`, `formatBitrate.ts`, `MEDIA_INFO` icon, and `enableMediaInfo` setting type.
- **Additional Legacy Video & Media-Server Holdover Cleanup**:
  - Deleted the `Pneumatic` (XBMC/Kodi `.strm` streaming) download client (`Pneumatic.cs`, `PneumaticSettings.cs`).
  - Deleted `SubtitleTitleInfo.cs` and removed `LocalGame.SubtitleInfo` along with `LanguageParser` subtitle parsing methods (`ParseSubtitleLanguage`, `ParseBasicSubtitle`, `ParseSubtitleLanguageInformation`, `UpdateTitleAndCopyFromTitle`, `ParseLanguageTags`) and dead helper code in migrations `195`/`198`.
  - Removed unused `Plex`, `Trakt`, and `Simkl` values from `ImportListType.cs` along with 62 dead `AnalyseVideoFiles*`, `DownloadClientPneumaticSettings*`, `ImportListsSimklSettings*`, `ImportListsTraktSettings*`, and `MetadataPlexSettings*` keys in `en.json`.
  - Replaced the `FileVideo` icon holdover on `EPISODE_FILE` in `frontend/src/Helpers/Props/icons.ts` with `File`.
- **Comprehensive Tier 1 & Tier 2 Legacy TV Cleanup**:
  - **Calendar & iCal Removal**: Deleted `Controllarr.Api.V3/Calendar/`, `Controllarr.Api.V5/Calendar/`, `Ical.Net` NuGet references (and `THIRD_PARTY_NOTICES.md` entry), `frontend/src/typings/Calendar.ts`, and `calendar` refs in `useGame.ts` / `SignalRListener.tsx`.
  - **Dead TV NFO Metadata Consumer Removal**: Deleted `NzbDrone.Core/Extras/Metadata/`, `Controllarr.Api.V3/Metadata/`, `Controllarr.Api.V5/Metadata/`, the 4 metadata file housekeepers & fixtures, `TableMapping` entries for `MetadataDefinition` / `MetadataFile`, and internal `CleanupMetadataImages` / `PlexClientIdentifier` config keys.
  - **Orphaned Backend TV Rules & Settings Removal**: Deleted `GameTitleSpecification` / `GameTitleRequiredType` (`"TBA"` / 48h air-date check), `ProperSpecification`, `RepackSpecification`, `RomRevisionUpgradeSpecification`, `ProperDownloadTypes`, `FileDateType` / `UpdateRomFileService`, `MaximumSizeSpecification`, `AnalyticsService`, and V3 `LanguageProfile*` controllers; removed `DownloadPropersAndRepacks`, `FileDate`, `GameTitleRequired`, and `MaximumSize` from `IConfigService`, `ConfigService`, V3/V5 settings resources, and `useMediaManagementSettings.ts`; simplified `UpgradableSpecification`, `DownloadDecisionComparer`, `QueueSpecification`, `UpgradeSpecification`, `RomFileMovingService`, `UpdatePackageProvider`, and `InitializeJsonController`.
  - **Frontend & V5 Route De-Televisionization**: Removed legacy `/series`, `/series/:titleSlug`, `/serieseditor`, and `/seasonpass` redirect routes in `AppRoutes.tsx`, migrated all frontend hooks and `SignalRListener.tsx` to `/platform`, `/game`, `/romfile`, and `/regionpass`, and removed V5 TV route aliases (`/series*`, `/episode`, `/episodefile`, `/seasonpass`) across V5 controllers while preserving V3 compatibility routes.
- **Tier 3 Internal Legacy TV/Anime Cleanup**:
  - Removed dead anime IDs (`MalIds`, `AniListIds`) from `Platform`, `RefreshPlatformService`, `ImportListSyncService`, and V5 `PlatformResource`.
  - Removed dead TV database IDs (`TvMazeId`, `TvRageId`, `ImdbId`, `FindByTvRageId`, `FindByImdbId`, `SearchForNewSeriesByImdbId`, `SearchForNewSeriesByTmdbId`, `NormalizeImdbId`) from `PlatformService`, `PlatformRepository`, `GameCatalogProxy`, `NewznabRssParser`, `TorznabRssParser`, `FileListParser`, `FileNameBuilder`, `ParsingService`, `HistoryService`, V3/V5 API resources, and frontend `SelectPlatformModalContent` / `SelectPlatformRow` / `Platform.ts` / `useReleases.ts` / `History.ts`.
  - Replaced `Sonarr_*` script import environment variables in `ScriptImportDecider.cs` with direct `Controllarr_*` gaming variables, renamed `sonarr_backup_restore` to `controllarr_backup_restore` in V3/V5 `BackupController`, and removed legacy `SONARR_VITE_DEV_SERVER` / `SONARR__LOG__CONSOLEFORMAT` fallbacks.

### Fixed
- **Unit Test Alignment (`DiscArchiveMoveFixture.cs`, `VirtualLibraryServiceFixture.cs`)**:
  - Updated `should_group_only_matching_multidisc_titles_for_m3u_playlist_in_flat_region_folder` to assert the real `.m3u` file written by `M3uPlaylistHelper` instead of the retired `IDiscCompressionService.GenerateM3uPlaylist` mock.
  - Updated `should_have_zero_path_or_ancestor_collisions_across_all_platforms` platform count assertion from `97` to `>= 95` to match the current built-in platform catalog.

### Added
- **Retail-First Region Search Priority (`GameSearchService.cs`, `GameSearchServiceFixture.cs`)**:
  - Updated `GameSearchService.SearchForBulkEpisodes` to prioritize Retail regions (`US`/`EUR`/`JPN`/`Other Regions`) first, followed by `Translations`, `Unlicensed` / `Aftermarket & Homebrew`, and finally `ROM Hacks` / `Utilities` / `Books, Magazines, and Samplers` (preserving oldest-searched-first fairness within each tier).
- **Multi-Disc `.m3u` Auto-Generation (`M3uPlaylistHelper.cs`, `RomFileMovingService.cs`, `SdCardExporterService.cs`, `VirtualLibraryService.cs`, `M3uPlaylistHelperFixture.cs`)**:
  - Added shared `M3uPlaylistHelper` generating `.m3u` playlists for multi-disc optical sets (`.chd`, `.rvz`, `.cue`, `.iso`, `.gdi`, `.ccd`, `.mds`, `.pbp`, `.cso`, `.wbfs`) both in the same directory and across sibling per-disc folders, wired into Library Import, SD Card Export, and Virtual Library syncs.
- **Automated Library Integrity / Bit-Rot Verification Task (`LibraryIntegrityCheckCommand.cs`, `LibraryIntegrityService.cs`, `LibraryIntegrityCheck.cs`, `TaskManager.cs`, `LibraryIntegrityServiceFixture.cs`)**:
  - Added a monthly `LibraryIntegrityCheckCommand` scheduled task (also runnable on-demand) that re-hashes library ROM files directly from disk (including single-entry `.zip` archives) against stored `ReleaseHash` values and verifies `.chd` containers via `chdman verify`, surfacing corrupted or missing files in System Health (`LibraryIntegrityCheck`).
- **Optional GitHub Personal Access Token (`IConfigService.cs`, `ConfigService.cs`, `MediaManagementConfigResource.cs`, `RomHackAutomationService.cs`, `CollectionSettings.tsx`)**:
  - Added an optional `GitHubToken` setting (and `CONTROLLARR_GITHUB_TOKEN` env fallback) in Collection Settings to raise GitHub API rate limits when searching for ROM hacks and homebrew.
- **Automated DAT Health Audit (`GameCatalogProxyFixture.cs`)**:
  - Added `every_catalog_platform_should_resolve_at_least_one_dat_or_catalog_source` to verify every platform in `PlatformCatalogService.AllPlatforms` resolves at least one DAT/catalog verification source.

### Changed
- **Removed Orphaned Frontend Settings Components (`frontend/src/Settings/`)**:
  - Deleted unused `Settings/Quality/`, `Settings/General/AnalyticSettings.tsx`, and orphaned `Settings/CustomFormats/` UI page/modal files (preserving `useCustomFormats.ts` for shared `CustomFormat` types).

### Fixed
- **Overnight Disc Sample Check, Steam Version PC Filter & Large-Dictionary RAR Fallback (`DetectSample.cs`, `PlatformCompatibilityValidator.cs`, `DownloadedGamesImportService.cs`)**:
  - Updated `DetectSample.IsSample` to skip all optical disc/sheet extensions (`.mds`, `.mdf`, `.toc`, `.m3u`, `.cue`, `.gdi`, `.ccd`, `.cdi`, `.iso`, `.bin`, `.img`, `.sub`, `.chd`, `.rvz`, `.nrg`, `.cso`, `.wbfs`, `.xiso`) so `VideoFileInfoReader` / `ffprobe` is never invoked on disc images.
  - Expanded `PcNonConsoleRegex` in `PlatformCompatibilityValidator` to reject `Steam Version` / `Steam Port` / `Steam Release` / `Steam PC` releases (e.g. `SEGA Bass Fishing (Steam Version)`).
  - Added a `7z` / `7zz` / `7za` CLI extraction fallback in `DownloadedGamesImportService.ExtractArchiveToDirectory` when SharpCompress fails on `.rar` / `.7z` archives (such as PPMd dictionaries exceeding 64 MB).
- **Sequel Number Matching in `RomHackAutomationService` (`RomHackAutomationService.cs`, `RomHackAutomationServiceFixture.cs`)**:
  - Updated `Tokenize` to preserve single-digit numeric tokens and added `HasRequiredSequelTokens` to `IsSafeAutoPatchTitleMatch` and `ComputeRelevanceScore` so sequel entries (e.g. `Boktai 3`) cannot match patches for earlier installments (e.g. `Boktai 1`).
- **API v5 `/api/v5/platform/{id}` Route Collision (`PlatformController.cs`)**:
  - Removed the duplicate `[Route("api/v5/platform")]` attribute from `PlatformController` (already provided by `[V5ApiController]`), resolving `500 AmbiguousMatchException` on `GET /api/v5/platform/{id}`.
- **GitHub Rate-Limit Cooldown, Empty-Archive `LocalGame` Tracking & `ManualImport` Missing-File Guard (`RomHackAutomationService.cs`, `DownloadedGamesImportService.cs`, `ManualImportService.cs`)**:
  - Added a rate-limit cooldown (`X-RateLimit-Reset` or 15-minute fallback) on GitHub `403`/`429` responses and `SuppressHttpError` on `/search/repositories` and `/releases/latest` probes in `RomHackAutomationService` to stop rate-limit error/404 log storms during `MissingGameSearch`.
  - Populated `LocalGame { Path = archiveFile.FullName }` on empty-archive `ImportRejectionReason.ArchiveFile` results in `DownloadedGamesImportService.ProcessExtractedArchiveFile`.
  - Guarded `ManualImportService.Execute` and `GetItemFileSize` with `_diskProvider.FileExists(...)` so vanished files skip cleanly instead of throwing `FileNotFoundException`.
- **Skip Manual-Review Hold for Already-Imported Unmonitored DAT Matches (`DownloadedGamesImportService.cs`, `DownloadedGamesImportServiceFixture.cs`)**:
  - Updated the "No Wasted Downloads" cross-match path in `DownloadedGamesImportService` so unmonitored DAT matches whose target game already has an imported file (`matchedEpisode.HasFile`) return `DuplicateLibraryHash` (auto-failing and blocklisting) instead of `UnmonitoredDatMatch` (holding in the queue for manual review). Unmonitored DAT matches that are genuinely missing from the library continue to be held for review.
- **IPS Bounds Check & Non-BPS Auto-Patch Title Guard (`RomPatchingService.cs`, `RomHackAutomationService.cs`, `RomPatchingServiceFixture.cs`, `RomHackAutomationServiceFixture.cs`)**:
  - Added `IsIpsPatchBoundsCompatibleWithSource` in `RomPatchingService` to reject auto-matched `.ips` patches whose offsets start past the base ROM's length or expand it more than 4× (e.g. an SNES `.ips` patch applied onto a 16 KB Atari 2600 ROM).
  - Added `IsSafeAutoPatchTitleMatch` in `RomHackAutomationService` so non-BPS candidates without a source CRC32 are rejected when the candidate title has excessive unmatched game-title tokens (e.g. `Super Baseball Simulator 1.000 Unrestricted Batting Stances` for `Super Baseball`).
- **ROM Hack Patch Size Cap & Cross-Platform Archive Filtering (`RomHackAutomationService.cs`, `RomHackAutomationServiceFixture.cs`)**:
  - Enforced a 50 MB maximum download size (`MaxAutoPatchDownloadBytes`) for automated community patch candidates and populated `PlatformHint` from Internet Archive item titles and file paths via `PlatformCompatibilityValidator.DetectPlatforms`, preventing oversized or cross-platform mod packs (e.g. GameCube `.zip` archives during Atari 2600 searches) from stalling searches.
- **TaskManager Startup Cache Null Guard (`TaskManager.cs`, `TaskManagerFixture.cs`)**:
  - Null-guarded `_cache.Find(...)` in `TaskManager.Handle(CommandExecutedEvent)` and `TaskManager.HandleAsync(ConfigSavedEvent)` to prevent `NullReferenceException` when a command finishes before the scheduled task cache is initialized.
- **Bandai Sufami Turbo No-Intro DAT Feed (`GameCatalogProxy.CatalogSync.cs`)**:
  - Added explicit `sufamiturbo` DAT feed mapping in `BuildDatFeedsForPlatform` pointing to Libretro's `Nintendo - Sufami Turbo.dat` (instead of the non-existent `Bandai - Sufami Turbo.dat` 404 URL) so retail Sufami Turbo `.zip` ROMs verify against No-Intro hashes.

## 2026-12-12

### Changed
- **Platform Progress Bar (`PlatformIndexProgressBar.tsx`)**:
  - Restored the `Games` progress bar text to `imported / monitored` (`romFileCount / gameCount`), since the `Game Count` column already displays all three counts (`imported / monitored / total`).
- **Settings Audit & TV Holdover Cleanup (`MediaManagement.tsx`, `Naming.tsx`, `IndexerOptions.tsx`, `GeneralSettings.tsx`, `UISettings.tsx`, `AppRoutes.tsx`, `en.json`)**:
  - Removed obsolete TV/Sonarr settings from Media Management (`Game Title Required`, `Propers and Repacks`, `Change File Date`) and Indexer Options (`Maximum Size`, `RSS Sync Interval`), and removed `AnalyticSettings` from General Settings.
  - Removed orphaned `/settings/quality` and `/settings/customformats` routes from `AppRoutes.tsx` and dead calendar option arrays from `UISettings.tsx`.
  - Clarified HTGDB naming template labels in `Naming.tsx` and updated `en.json` localization strings (`Create Empty Platform Folders`, `Rescan Platform Folder after Refresh`, gaming `Import Extra Files` examples, Trakt-free Import Lists summary, and General Settings summary).

### Added
- **ROMHacking.net Archive Community Patch Source (`RomHackAutomationService.cs`, `RomHackAutomationServiceFixture.cs`, `THIRD_PARTY_NOTICES.md`)**:
  - Added `QueryRomhackingNetArchive` to `RomHackAutomationService.SearchCommunitySources` to search official Internet Archive ROMHacking.net archive mirrors (`romhacking.net-20240801`, `romhacking.net-homebrew-dump`, `nes-romhacking.net-homebrew`, `fds-romhacking.net-homebrew`) strictly for community ROM hacks, translations, homebrew, and utilities (never retail games), attributed as `ROMHacking.net (Archive)`.

### Fixed
- **Interactive Import Multi-Track `.bin`/`.cue` Validation (`InteractiveImportModalContent.tsx`, `interactiveImportUtils.tsx`, `interactiveImportUtils.test.ts`)**:
  - Fixed `InteractiveImportModalContent` evaluating `areCompanionDiscFiles` inside the per-file loop before all selected files for a game were collected (which falsely rejected multi-track `.bin` + `.cue` sets when `.bin` tracks preceded the `.cue` sheet).
  - Added `.toc` to `DISC_SHEET_EXTENSIONS` and `.toc`, `.mp3`, `.ogg`, `.flac`, `.ape`, `.cdi` to `DISC_COMPANION_EXTENSIONS`.
- **Platform Index Table View Options & Styling (`platformOptionsStore.ts`, `PlatformIndexTableHeader.tsx`, `PlatformIndexTableHeader.module.css`, `PlatformIndexRow.tsx`, `PlatformIndexRow.module.css`)**:
  - Audited table view columns, removed remaining TV/non-gaming holdovers (`seriesType`, `originalLanguage`, `genres`, `ratings`, `releaseGroups`, `releaseTypes`, `monitorNewItems`, `language`, `seasonType`), and bumped the options store key to `platform_options_v3`.
  - Added missing `.collectionStrategy` header/cell styling and cell renderer, added `.headerCell` fallback in `PlatformIndexTableHeader`, removed the duplicate progress bar from `gameCount`, fixed `averageSizePerGame` to divide by `romFileCount`, and suppressed `0` in `year`.
- **Platform Details Toolbar (`PlatformDetails.tsx`)**:
  - Removed the redundant `Export to SD Card` toolbar button and `SdCardExportModal` from the platform library view so SD Card Export lives exclusively in the side navigation menu (`/export`).
- **MAME Software List Hash URLs (`GameCatalogProxy.CatalogSync.cs`, `GameCatalogProxyFixture.cs`)**:
  - Updated `GetMameSoftwareListUrl` to match upstream `mamedev/mame/hash/` filenames (`satellaview` → `snes_bspack.xml`, `sufamiturbo` → `snes_strom.xml`) and removed the non-existent `gnw.xml` mapping for `gameandwatch` (which is covered by Libretro `Handheld Electronic Game.dat`), eliminating HTTP 404 catalog sync warnings.
- **Stale Game ID & Mid-Scan File-Disappearance Guards (`GameSearchService.cs`, `LibraryTriageService.cs`)**:
  - Caught `ModelNotFoundException` in `GameSearchService.Execute(GameSearchCommand)` so queued searches for deleted or merged game IDs skip cleanly instead of failing `CommandExecutor`.
  - Caught `FileNotFoundException` / `DirectoryNotFoundException` in `LibraryTriageService.ScanPlatform` around `InspectUnmappedFile` so files deleted or moved mid-scan are skipped cleanly instead of aborting `GET /api/v5/platforms/{id}/triage`.
- **Cross-DAT v1.0 Retail Deduplication (`GameCatalogProxy.RevisionsAndDlc.cs`, `GameCatalogProxyFixture.cs`)**:
  - Generalized `ShouldMergeIdenticalRetailHeaderVariant` across different DAT sources (e.g. Redump + TOSEC / HTGDB) so identical `Retail (v1.0)` releases that differ only by language-tag omission (such as Jaguar CD `Blue Lightning (USA)` vs `Blue Lightning (USA) (En,Fr,De)`) merge into a single catalog entry, while keeping distinct re-releases (such as `Battle Morph (USA) (Songbird)`) and differing explicit language editions separate.

## 2026-12-09

### Changed
- **Frontend `SMDB` → `HTGDB` Vocabulary Update (`MetadataAttribution.tsx`, `Naming.tsx`, `MetadataSettings.tsx`, `Settings.tsx`)**:
  - Updated all user-facing frontend labels, summaries, table headers, and import help text from retired `SMDB` / `SmokeMonster SMDB` terminology to `HTGDB`, while preserving API DTO field names (`enableHtgdbSmdb`, `hasSmdb`) and `.smdb` upload input compatibility.

### Fixed
- **Consistent Variant/Version Naming Across Import & Library Rename (`FileNameBuilder.cs`, `RenameRomFileService.cs`, `RomFileMovingService.cs`)**:
  - Updated `FileNameBuilder.ExtractVariantTagsFromFinaleType` to include all non-default variant/hack/date/utility `FinaleType` tags (omitting only generic defaults like `Retail (v1.0)`, `v1.0`, `PRG0`, `Unknown`, `Utility`, `ROM Hack`, `Hack`) so variants are always disambiguated up front on both import and rename.
  - Extracted `RomFileMovingService.ResolveCollisionFreePath` and updated `RenameRomFileService.GetPreviews` to apply the same collision-free path disambiguation so already-disambiguated variants are no longer flagged as mismatched in the library Rename preview, stripping redundant default/already-present tags (`Retail (v1.0)`, duplicate `(Rev A)`) from multi-part `FinaleType` collision suffixes.
- **Notification Title Deduplication, Zero-Import Alert Suppression & Pre-Release Search Matching (`NotificationService.cs`, `Discord.cs`, `GameRequestedSpecification.cs`, `NotificationServiceFixture.cs`, `GameRequestedSpecificationFixture.cs`)**:
  - Deduplicated repeated game titles in `NotificationService` and `Discord` import messages, preferred actually imported `RomFile` game lists over parsed candidate lists, and suppressed `Import Complete` notifications when 0 new ROM files were imported.
  - Updated `GameRequestedSpecification` to reject plain retail releases (and mismatched numbered `Proto`/`Beta` releases) when a search specifically requests `Proto`/`Prototype`/`Beta` or `Demo`/`Sample`/`Preview`/`Trial` entries, preventing duplicate retail re-grabs across pre-release variants.
- **Auto-Clear Duplicate & BIOS-Bundled Completed Downloads (`CompletedDownloadService.cs`, `ImportFixture.cs`)**:
  - Updated `CompletedDownloadService.VerifyImport` and `IsCollectionSkippableRejection` so completed downloads where matched game ROM(s) are skipped as `DuplicateLibraryHash` (already in the library) and any remaining files are bundled BIOS archives (`neogeo.zip`, `pgm.zip`, `qsound.zip`, etc.) complete and clean up automatically instead of stalling in `warning` for manual intervention.
  - Preserved fail/blocklist behavior for unmatched `DuplicateLibraryHash` rejections and multi-file auto-fail rejections accompanied by bundled BIOS files.

## 2026-12-08

### Added
- **Prowlarr Indexer Sync for Usenet & Torrent (`ProwlarrSyncService.cs`, `ProwlarrController.cs`, `ProwlarrSyncModal.tsx`, `IndexerSettings.tsx`, `Newznab.cs`, `Torznab.cs`)**:
  - Added `ProwlarrSyncService` and `/api/v3` + `/api/v5/prowlarr` endpoints (`GET/POST /settings`, `POST /test`, `POST /indexers`, `POST /sync`) to connect to Prowlarr (`/api/v1/system/status` and `/api/v1/indexer`), discover Usenet and Torrent indexers, extract console game categories (`1000`–`1180`), and sync them into Controllarr as `Newznab` and `Torznab` indexers with `FilterNonGameCategories = true`.
  - Added manual **Prowlarr (Usenet)** (`Newznab`) and **Prowlarr (Torrent)** (`Torznab`) presets, persisted Prowlarr settings in `IConfigService`, and added the **Prowlarr Sync** toolbar modal in **Settings → Indexers**.
  - Added backend (`ProwlarrSyncServiceFixture`) and frontend (`ProwlarrSyncModalContent.test.tsx`) unit tests.
- **First-Run & Re-launchable Setup Wizard (`SetupWizardModal.tsx`, `SetupWizardModalContent.tsx`, `GeneralSettings.tsx`, `Page.tsx`, `UiSettingsResource.cs`, `IConfigService.cs`)**:
  - Added a 6-step Setup Wizard that automatically launches on first start when authentication is unconfigured and can be re-launched anytime via the **Setup Wizard** toolbar button in **Settings → General**.
  - Walks through Security & Access (username, password, login type, allowed hosts), Base Library Path (`useRootFolders`), optional Internet Archive S3 Keys (with signup and `https://archive.org/account/s3.php` links), optional Preferred Archives (`PrimaryArchiveUrls` with generic example and Indexer Settings guidance), optional Metadata Scrapers (ScreenScraper, IGDB, TheGamesDB), and a Summary checklist with `SetupWizardCompleted` persistence.
  - Added Vitest + React Testing Library coverage in `SetupWizardModalContent.test.tsx`.
- **Automatic Corrupt ROM Archive Recovery (`LocalGame.cs`, `UnmanagedDiskScanner`, `DiskScanService.cs`)**:
  - Flagged corrupt archives (`InvalidDataException`, `EndOfStreamException`, `ArchiveException`, or corrupt zip header/central directory errors) via `LocalGame.IsCorruptArchive` without caching broken entries in `IFileHashCacheService`.
  - Updated `DiskScanService.HandleCorruptArchives` to safely delete corrupt archives inside the platform folder, evict stale hash cache entries, and automatically queue a `GameSearchCommand` for matching monitored missing games, verified by `CorruptArchiveRecoveryFixture`.
- **Automated Frontend Testing (`vitest.config.ts`, `package.json`, `frontend/src/test/setup.ts`)**:
  - Configured Vitest (`jsdom` environment, `@testing-library/react`, `@testing-library/jest-dom`, `@testing-library/user-event`) with `yarn test` and `yarn test:watch` scripts.
  - Added unit, hook, and component test suites covering `formatBytes`, `usePrevious`, `platformDetailsUtils`, `platformRegionGrouping`, `interactiveImportUtils`, `LibraryTriageDrawer`, `PlatformDetailsRegion`, and `InteractiveImportModalContent`.

### Changed
- **Backend Dependency & Libretro Tooling Updates (`Dockerfile`, `Directory.Build.props`, `Controllarr.Common.csproj`, `Controllarr.Core.csproj`, `Controllarr.Core.Test.csproj`)**:
  - Updated `libretro/virtualjaguar-libretro` (`jagcd-tools-linux-x64.zip` / `chdman`) in `Dockerfile` from `v3.13.1` to `v3.15.0`.
  - Updated minor/patch backend NuGet packages: `Dapper` (`2.1.100`), `SharpCompress` (`0.50.12`), `SourceGear.sqlite3` (`3.55.0`), `System.Data.SQLite` (`2.0.5`), `MegaApiClient` (`1.11.0`), `Openur.FFprobeStatic` (`9.1.0.534`), `Microsoft.NET.Test.Sdk` (`18.13.0`), `NUnit3TestAdapter` (`6.4.0`), `coverlet.collector` (`10.1.1`), and `GitHubActionsTestLogger` (`3.0.6`).
- **Grouped Version & Magazine/Demo Disc Ordering (`platformRegionGrouping.ts`, `PlatformDetailsRegion.tsx`, `platformRegionGrouping.test.ts`)**:
  - Updated grouped entry sorting in `PlatformDetailsRegion` via `compareGroupedRegionEntries` and `getGroupedEntryBucket` so the most recent retail revisions, magazine issues, and demo discs always appear at the top (down to `v1.0` / `Issue 1`), followed by **Demos** (`Demo`, `Sample`, `Preview`, `Trial`), then **Betas**, and **Prototypes** at the bottom.
  - Added volume-aware (`Vol.`) and chronological date fallback scoring (`YYYY-MM-DD`, `YYYY-MM`, `MM-YYYY`, `YYYY-nen M-gatsugou`, `Month/Season Year`) in `getRevisionScore`.
- **Activity Queue Internet Archive Reorder Controls (`Queue.tsx`, `Queue.module.css`)**:
  - Moved the **Move to Top**, **Move Up**, **Move Down**, and **Move to Bottom** reorder buttons out of the global Activity Queue toolbar and into the **Internet Archive Queue** section header so they clearly apply only to Internet Archive downloads.
- **Internet Archive Search, Ranking, and Download Improvements (`InternetArchiveIndexer.cs`, `InternetArchiveParser.cs`, `InternetArchiveRequestGenerator.cs`, `DownloadDecisionComparer.cs`, `InternetArchive.cs`, `ReleaseInfo.cs`)**:
  - **Pre-Download DAT Hash Boost**: Matched uncompressed, non-collection Internet Archive manifest entries (`crc32`/`sha1`/`md5` from `/metadata/{id}/files`) against `IDatCacheService` to set `ReleaseInfo.IsDatVerifiedHash` as a positive ranking boost in `DownloadDecisionComparer` (compressed archive outer hashes and collection packages are excluded, and unmatched entries are never rejected pre-download).
  - **Direct File Resolution for Single-Game `/compress/` Hits**: Inspected `/metadata/{id}/files` for top single-game `advancedsearch.php` `/compress/` hits in `InternetArchiveIndexer.FetchPage` and rewrote matching entries to direct `/download/{id}/{file}` URLs.
  - **Primary Archive Order & Ranking Preference**: Added 1-based `ReleaseInfo.PrimaryArchiveRank` from `PrimaryArchiveUrls` order and `DownloadDecisionComparer.ComparePrimaryArchiveRank` so rank `1` > `2` > ... > `0` is preferred.
  - **Unified Tier 0 Search Requests**: Placed primary archive manifest lookups, primary collection-scoped searches, and primary platform-scoped global searches together in Tier 0 (with expanded fallback terms in Tier 1) so rejected Primary Archive hits do not block valid global retail hits.
  - **Popularity Sorting for Global `advancedsearch.php` Queries**: Appended `&sort[]=downloads+desc` when `ignorePrimaryArchives` is `true`.
  - **Bounded HTTP `429`/`502`/`503`/`504` Retry**: Updated `InternetArchive.SendWithRedirectsAsync` with up to 3 retries honoring `Retry-After` headers or exponential backoff.

### Fixed
- **Internet Archive S3 Authentication for ROM Hack Patch Acquisition (`RomHackAutomationService.cs`, `RomHackAutomationServiceFixture.cs`)**:
  - Updated `RomHackAutomationService` to resolve configured Internet Archive S3 credentials (`IIndexerFactory` / `IDownloadClientFactory`) and attach `Authorization: LOW {accessKey}:{secretKey}` headers when querying `archive.org` metadata or downloading patch/homebrew artifacts from `archive.org` / `*.archive.org`, preventing `401 Unauthorized` errors on login-gated collections.
- **Patch Acquisition History Tracking & Source Labeling (`RomHackAutomationService.cs`, `GameSearchService.cs`, `ProtocolLabel.tsx`, `HistoryRow.tsx`)**:
  - Recorded `DownloadFolderImported` history entries in `RomHackAutomationService.RecordPatchHistory` whenever a community ROM hack or translation patch is acquired and applied (storing `Indexer`, `DownloadClient`, `DownloadUrl`, `Protocol = "3"`, `PatchFormat`, and `BaseRomName`), and included `PatchSource` + `PatchDownloadUrl` in `GameSearchService` logs.
  - Fixed `ProtocolLabel` and `HistoryRow` so Internet Archive URLs whose path contains `"mega"` (e.g. `megamansmb_nes`, `MegaCD`, `Megami`) are no longer mislabeled as `Mega.nz`, matching `downloadClient`/`indexer` and URL hostnames (`mega.nz`, `romhackplaza.org`, `github.com`) instead.
- **Console Artwork Polish (`loopy.png`, `uzebox.png`, `tic80.png`, `wasm4.png`)**:
  - Re-rendered `loopy.png` from the 4680×2370 Wikimedia Commons original (`Casio-Loopy-Console-Set.png`) with 2px full-res matte erosion, inward edge-color decontamination, and premultiplied `LANCZOS` supersampling to eliminate the jagged white halo around the controller and cord.
  - Replaced `uzebox.png` with an authentic Wikimedia Commons Belogic Uzebox hardware photograph (`Uze_open_console_01.jpg`), replaced `wasm4.png` with the official **WASM-4** project logo (`wasm4.org/img/logo.svg`), and retained official project logos for `pico8.png` and `tic80.png`.
- **Library Triage Duplicate Deletion & Modal Contrast (`LibraryTriageDrawer.tsx`, `LibraryTriageDrawer.module.css`)**:
  - Updated `normalizeCategory` in `LibraryTriageDrawer` to match case-insensitive API enum values (`duplicate`, `misfiled`, `corrupt`, `unverified`) so **Delete All Duplicates** and category filter tabs work with camelCase JSON serialization.
  - Restored default `ModalContent` background styling (`--modalBackgroundColor`) and applied solid `--paperCard` backgrounds on triage summary/bulk/item cards to eliminate background bleed-through.
- **RefreshPlatformService Cancellation Handling (`RefreshPlatformService.cs`)**:
  - Propagated `OperationCanceledException` instead of logging it as a per-platform rescan error when cancelling a `RefreshPlatformCommand`.
- **ClrMamePro Quoted Hash Parsing for `TIC-80` (`GameCatalogProxy.cs`, `DatParserService.cs`)**:
  - Updated `DatCrcRegex`, `DatMd5Regex`, `DatSha1Regex`, and `DatSha256Regex` to accept double-quoted ClrMamePro hash values and updated `DatParserService` to parse `size`, `crc`, `md5`, `sha1`, `sha256`, and `status` with `ExtractClrField` so `libretro-database/dat/TIC-80.dat` populates all games cleanly.
- **Internet Archive 15-Minute RSS Sync Churn (`InternetArchiveIndexer.cs`, `IndexerFactory.cs`)**:
  - Set `InternetArchiveIndexer.SupportsRss => false` and seeded `EnableRss = false` (while enforcing `n.SupportsRss` in `IndexerFactory.RssEnabled`) so static Internet Archive listings are no longer re-polled every 15 minutes during RSS sync.
- **NKit-Scrubbed Disc Deprioritization (`DownloadDecisionComparer.cs`)**:
  - Added `CompareNkitScrubbed` so clean `.iso`/`.rvz`/`.gcm`/`.wbfs` releases rank ahead of `.nkit.iso` / `.nkit.gcz` releases that do not match Redump hashes directly.
- **SD Card Export Duplicate & Existing-File Handling (`SdCardExporterService.cs`)**:
  - Added per-batch destination path deduplication (`seenDestinationPaths`) in `ExportToSdCard` and `overwrite` guards in `ZipSingleRom` and `ExportPlatformMediaAndGamelist` so re-exports or duplicate ROM variants skip cleanly instead of throwing `IOException: The file '...' already exists.`
- **Graceful Missing `dolphin-tool` Handling (`DiscCompressionService.cs`, `Dockerfile`)**:
  - Caught `Win32Exception` in `DiscCompressionService.TryStartAndCapture` when `dolphin-tool` (or another disc CLI) is unavailable on `PATH`, logging a single `Warn` per missing executable and returning `false` so `RomFileMovingService` falls back cleanly without per-import errors.
  - Added `dolphin-tool` as a primary apt candidate ahead of `dolphin-emu` in `Dockerfile`.

### Removed
- **Databaseless Empty Platforms (`playdate`, `pokitto`)**:
  - Removed `Panic Playdate` (`playdate`) and `Pokitto` (`pokitto`) from `platforms_catalog.json`, `PlatformCatalogService`, `GameCatalogProxy.Platforms`, `MediaFileExtensions`, frontend themes (`themes.css`, `useTheme.ts`, `UISettings.tsx`, `useUiSettings.ts`), and console images (`playdate.png`, `pokitto.png`).
- **Orphaned Legacy Files (`AuthenticationRequiredModal.tsx`, `AuthenticationRequiredModalContent.tsx`, `GameSearchGroup.cs`)**:
  - Removed the superseded first-run auth modal files (replaced by `SetupWizardModal`) and the unreferenced `GameSearchGroup` class.

## 2026-12-07

### Added
- **Unified Library Triage Drawer (`LibraryTriageService.cs`, `LibraryTriageController.cs`, `LibraryTriageDrawer.tsx`, `PlatformDetails.tsx`)**:
  - Added `LibraryTriageService` and `LibraryTriageController` (`/api/v3` & `/api/v5/platforms/{platformId}/triage*`) to scan unmapped files in a platform directory, compute CRC32/SHA-1/CHD-SHA1 hashes (reusing `FileHashCacheStore`), and classify files as `Misfiled` (cross-platform DAT hash match), `Duplicate`, `Corrupt` (unreadable/truncated `.zip`/`.chd`), or `Unverified`.
  - Added bulk and per-file triage actions (**Move to Platform**, **Move All Misfiled**, **Delete**, **Delete All Duplicates**, and persistent **Ignore / Unignore** via `triage_ignored_paths.json`) with path-traversal and tracked-`RomFile` safety guards.
  - Added the **Library Triage** toolbar button and `LibraryTriageDrawer` modal to `PlatformDetails` with summary counts, reclaimable-space metrics, category filter tabs, search, hash chips, and quick action controls.
- **Preservation Database Expansion — MAME Software Lists & Digital Storefront Catalogs (`GameCatalogProxy.cs`, `THIRD_PARTY_NOTICES.md`)**:
  - **MAME Software Lists (Consoles, Add-ons & Handhelds Only)**: Added `GetMameSoftwareListUrl` and `ParseMameSoftwareListXmlContent` to ingest `mamedev/mame/hash/*.xml` for `satellaview`, `sufamiturbo`, `n64dd`, `ereader`, `pico`, `supergrafx`, `gamecom`, `supervision`, `megaduck`, `gamate`, `gameandwatch`, and `neogeo` (AES/MVS sole exception under the strict no-arcade policy), persisting CRC32/SHA-1 `DatEntry` records.
  - **Digital Storefront Catalogs**: Added `NoPayStation` `.tsv` ingestion (`PSV_GAMES.tsv`, `PS3_GAMES.tsv`, `PSP_GAMES.tsv`, `PSX_GAMES.tsv`, `PS2_GAMES.tsv` with SHA-256 verification hashes), `Switch TitleDB` (`blawar/titledb` `US.en.json`), and `3DS TitleDB` (`hax0kartik/3dsdb` `list_US.json`) to `GameCatalogProxy`.

### Changed
- **Frontend `moment` / `moment-timezone` Migration to Native `Intl` / `Date` (`dateUtils.ts`, `package.json`, `vite.config.ts`)**:
  - Created `frontend/src/Utilities/Date/dateUtils.ts` (`parseDate`, `formatWithPattern`, `parseDurationMs`, `formatRelativeFromNow`, `setDateLocale`, `setDefaultTimeZone`) and migrated all 22+ frontend modules (`Utilities/Date/*`, `formatUnit.ts`, `useLanguageName.ts`, `Page.tsx`, `RelativeDateCell.tsx`, `interactiveImportFoldersStore.ts`, `UISettings.tsx`, `StartTime.tsx`, `QueuedTaskRow.tsx`, `ScheduledTaskRow.tsx`) to native `Intl.DateTimeFormat`, `Intl.RelativeTimeFormat`, and `Date`.
  - Deleted `loadMomentLocale.ts` and `momentLocales.ts`, removed `moment` and `moment-timezone` from `package.json` and `vite.config.ts`, and added `frontend/src/Utilities/Date/dateUtils.test.ts`.
- **Backend TV / Sonarr Naming Cleanup (`IPlatformService`, `IGameService`, `Controllarr.Http`, `Controllarr.Api`, `PlatformCatalogEntry`)**:
  - Removed legacy `ISeriesService`/`SeriesService` and `IEpisodeService`/`EpisodeService` aliases and migrated all 148 files across `src/` to `IPlatformService`/`PlatformService` and `IGameService`/`GameService`.
  - Renamed all remaining `Sonarr.Http.*` and `Sonarr.Api.*` namespaces (456 files + `Startup.cs` auth log filter) to `Controllarr.Http.*` and `Controllarr.Api.*`.
  - Renamed `PlatformCatalogEntry.TvdbId`, `GameCatalogEntry.TvdbId`, and `GameCatalogEntry.PlatformTvdbId` (plus `platforms_catalog.json` `"TvdbId"` and `IPlatformRegistry.FindByTvdbId`) to `CatalogId`, `PlatformCatalogId`, and `FindByCatalogId` while preserving DB-mapped `Region.SeasonNumber` / `RegionStatistics.SeasonNumber` and public API resource JSON contracts.
- **Unified Data-Driven Platform Registry & Repo Dependency Polish (`PlatformRegistry.cs`, `platforms_catalog.json`, `package.json`)**:
  - Extended `PlatformCatalogEntry` with `PlatformHardwareDescriptor` (`MisterCore`, `MisterRelativePath`, `AnaloguePocketCore`, `AnaloguePocketRelativePath`, `OnionOsCode`, `EmulationStationSlug`, `BatoceraSlug`, `EverdriveFolder`, `RetroArchSystem`, `SupportedDevices`) and `PlatformMediaCapabilities` (`IsOpticalRedump`, `SupportsChd`, `SupportsRvz`), and enriched all 97 platforms in `platforms_catalog.json`.
  - Created `IPlatformRegistry` / `PlatformRegistry` and refactored `GameCatalogProxy.Platforms`/`CatalogSync`, `VirtualLibraryService`/`Presets`, `SdCardExporterService`/`Profiles`, and `PlatformCompatibilityValidator.NormalizePlatformSlug` to consume `PlatformRegistry.Default` instead of duplicated hardcoded switch blocks and sets, verified by `PlatformRegistryFixture`.
  - Updated `package.json` description to include Internet Archive and removed unused `prop-types` and `react-addons-shallow-compare` dependencies (retained `moment` and `moment-timezone`, which remain actively imported across 22 frontend modules).
- **DI-Managed Cache & Rate-Limit Services (`IFileHashCacheService`, `IChdCacheService`, `IScraperRateLimitService`, `BiosService`)**:
  - Replaced static mutable cache/cooldown state with DI-managed singleton services (`FileHashCacheService`, `ChdCacheService`, `ScraperRateLimitService`) while preserving thin static facades on `FileHashCacheStore` and `UnmanagedDiskScanner.ChdCache` for legacy callers, and converted `BiosService`'s `BiosHashCache` and `BiosFileWriteLock` to instance-scoped fields.
  - Wired `IFileHashCacheService`, `IChdCacheService`, and `IScraperRateLimitService` into `UnmanagedDiskScanner`, `RomFileMovingService`, `LibraryTriageService`, `DatCatalogUpdateService`, and `GameMediaAssetService`, with isolation unit tests in `DiCacheServicesFixture`.
- **Error Handling Hardening Across Core Gaming Services**:
  - Replaced all 97 silent bare `catch { }` blocks across 29 core gaming service files (`BiosService.Download`/`Firmware`, `ArchiveRepackService`, `FileHashCacheStore`, `UnmanagedDiskScanner` + `ChdCache`/`Hashing`, `GameLauncherService` + `Streaming`, `GameMediaAssetService` + `Gamelist`/`Scrapers`, `DiscSheetHelper`, `DiscCompressionService`, `ManualImportService`, `LibraryTriageService`, `DownloadedGamesImportService`, `RomFileMovingService`, `TorrentFileInfoReader`, `RetroAchievementsService`, `InternetArchive`, `GamelistXmlGenerator`, `PlatformCompatibilityValidator`, `ChdCdTrackReader`, `ChdHeaderReader`, `RenameFolderCleanupHelper`, `RomPatchingService.Validation`, `RomHackAutomationService`, `ImportApprovedGames`) with narrow/typed exception filters (`IOException`, `UnauthorizedAccessException`, `JsonException`, `ArgumentException`, `NotSupportedException`, etc.) and `Debug`/`Trace` logging.
- **Data-Driven Embedded JSON Registries (`BiosService.Catalog`, `GameCatalogProxy.Platforms`)**:
  - Externalized the static BIOS catalog (403 entries) and alternate BIOS hash tables (94 keys) from `BiosService.Catalog.cs` into embedded JSON resources (`src/NzbDrone.Core/Bios/Data/bios_catalog.json`, `bios_alternate_hashes.json`).
  - Externalized the 97 built-in platform definitions from `GameCatalogProxy.Platforms.cs` into an embedded JSON resource (`src/NzbDrone.Core/MetadataSource/Game/Data/platforms_catalog.json`), replacing 5,800+ lines of hardcoded C# object initializers with lightweight JSON resource loaders.
- **Monolithic Component Decomposition (Frontend Settings, Platform Details & Interactive Import)**:
  - Extracted `MetadataSettingsTypes.ts` and `ScraperSettingsCard.tsx` from `MetadataSettings.tsx` (`frontend/src/Settings/Metadata/`).
  - Extracted `platformRegionGrouping.ts` (version/disc/magazine grouping and statistics helpers) from `PlatformDetailsRegion.tsx` (`frontend/src/Platform/Details/`).
  - Extracted `platformDetailsUtils.ts` from `PlatformDetails.tsx` (`frontend/src/Platform/Details/`).
  - Extracted `interactiveImportUtils.tsx` (columns, options, disc companion helpers & filter store) from `InteractiveImportModalContent.tsx` (`frontend/src/InteractiveImport/Interactive/`).
- **Monolithic Service Decomposition (`GameLauncherService`, `RomPatchingService`, `VirtualLibraryService`, `SdCardExporterService`)**:
  - Split `GameLauncherService.cs` (1,986 lines) into 3 files: `GameLauncherModels.cs` (launcher DTOs & `IGameLauncherService`), `GameLauncherService.cs` (core libretro core resolution, launch descriptors & library confinement), and `GameLauncherService.Streaming.cs` (BIOS/ROM stream resolution, Amiga CD32 pair resolution, zip entry streaming & config persistence).
  - Split `RomPatchingService.cs` (1,969 lines) into 3 partial files: `RomPatchingService.cs` (core patch application & discovery), `RomPatchingService.Validation.cs` (base ROM compatibility, normalization & capacity helpers), and `RomPatchingService.Vcdiff.cs` (VCDIFF instruction execution, varint reader & address cache).
  - Split `VirtualLibraryService.cs` (1,935 lines) into 3 files: `VirtualLibraryModels.cs` (profile/preset DTOs & `IVirtualLibraryService`), `VirtualLibraryService.cs` (profile persistence, sync, junction/symlink & pruning), and `VirtualLibraryService.Presets.cs` (MiSTer, RetroArch, Analogue Pocket, OnionOS & Batocera preset mappings).
  - Split `SdCardExporterService.cs` (1,600 lines) into 3 files: `SdCardExporterModels.cs` (profile enums, DTOs & `ISdCardExporterService`), `SdCardExporterService.cs` (export planning, transformation, media/gamelist export & path builders), and `SdCardExporterService.Profiles.cs` (device profile restrictions & console/core slug tables).
- **Monolithic Service Decomposition (`UnmanagedDiskScanner`, `GameMediaAssetService`, `ChdCdTrackReader`)**:
  - Split `UnmanagedDiskScanner.cs` (2,805 lines) into 3 partial files: `UnmanagedDiskScanner.cs` (core scan/enrichment/import matching), `UnmanagedDiskScanner.ChdCache.cs` (verified/unverified CHD cache persistence & lookup), and `UnmanagedDiskScanner.Hashing.cs` (streaming archive/CHD/disc hashing helpers).
  - Split `GameMediaAssetService.cs` (2,555 lines) into 4 files: `GameMediaAssetModels.cs` (public DTOs & `IGameMediaAssetService`), `GameMediaAssetService.cs` (settings, DAT import, events & core orchestration), `GameMediaAssetService.Scrapers.cs` (rate limiting, cooldowns, ScreenScraper/IGDB/TheGamesDB/Libretro scrapers), and `GameMediaAssetService.Gamelist.cs` (asset path resolution & `gamelist.xml` parsing).
  - Split `ChdCdTrackReader.cs` (2,513 lines) into 4 partial files: `ChdCdTrackReader.cs` (header/metadata/track hashing), `ChdCdTrackReader.Codecs.cs` (CD/DVD hunk decompression & FLAC/Deflate/Zstd/Huff/ECC helpers), `ChdCdTrackReader.Models.cs` (`ChdV5Header`, `CdTrackEntry`, `MapEntry`, `BitReader`, `HuffmanDecoder`), and `ChdCdTrackReader.Lzma.cs` (`RawLzmaDecoder`).
- **Monolithic Service Decomposition (`BiosService`, `GameCatalogProxy`)**:
  - Split `BiosService.cs` (6,961 lines) into 4 cohesive `partial class BiosService` files: `BiosService.cs` (core public API), `BiosService.Catalog.cs` (static BIOS catalog & alternate hash tables), `BiosService.Download.cs` (HTTP/Archive.org download, extraction, verification, and history), and `BiosService.Firmware.cs` (firmware sync & DAT-discovered BIOS entries).
  - Split `GameCatalogProxy.cs` (8,205 lines) into 6 cohesive `partial class GameCatalogProxy` files: `GameCatalogProxy.cs` (core lookup, sync orchestration, search & mapping), `GameCatalogProxy.CatalogSync.cs` (online DAT/SMDB/MAME SL/NoPayStation/TitleDB/GameTDB fetching & parsers), `GameCatalogProxy.HashDeduplication.cs` (hash validation, deduplication, and entry creation), `GameCatalogProxy.RevisionsAndDlc.cs` (encryption/update/pre-release classification, DLC pairing, revision sorting & disambiguation), `GameCatalogProxy.RegionsAndTitles.cs` (region/category classification & title cleaning), and `GameCatalogProxy.Platforms.cs` (platform overview, verification info, and built-in platform/game catalog builders).
- **Full Backend De-Televisionization (Parser DTO Aliases & Core Navigation Property Unification)**:
  - Removed the 3 legacy parser/search empty alias subclasses (`RemoteEpisode`, `ParsedEpisodeInfo`, `LocalEpisode`) and migrated all C# type references across 252 files in `src/` to `RemoteGame`, `ParsedGameInfo`, and `LocalGame`.
  - Unified core navigation properties on `Game` (`Platform`, `PlatformTitle`, `RomFile`), `RomFile` (`Platform`, `Games`), `GameHistory` (`Platform`, `Game`), and `Blocklist` (`Platform`), and updated `TableMapping` relationships and `EmbeddedDocumentConverter<ParsedGameInfo>`.
- **Full Backend De-Televisionization (`Migration 256`, Metadata ID & Release Date Unification + Dead TV Column Removal)**:
  - Added idempotent SQLite + PostgreSQL Migration `256` (`256_de_televisionize_metadata_and_release_date_columns`) renaming `TvdbId` → `CatalogId`, `AirDate` → `ReleaseDate`, `AirDateUtc` → `ReleaseDateUtc`, `FirstAired` → `FirstReleased`, and `LastAired` → `LastReleased` across `Platforms`, `Games`, and `ImportListExclusions`, dropping legacy `TvRageId`/`TvMazeId`/`TmdbId` indexes, and dropping dead TV columns (`TvRageId`, `TvMazeId`, `ImdbId`, `TmdbId`, `Network`, `Runtime`, `AirTime`, `SceneSeasonNumber`, `SceneEpisodeNumber`, `SceneAbsoluteEpisodeNumber`, `UnverifiedSceneNumbering`).
  - Unified `Platform`, `Game`, and `ImportListExclusion` properties, updated `TableMapping`, `TableMapper.LegacyColumnAliases`, raw SQL queries (`GameRepository`, `PlatformRepository`, `PlatformStatisticsRepository`, `StatisticsRepository`), and cleaned up dead TV property usages across Core, API V3/V5, and unit tests.
- **Full Backend De-Televisionization (`Migration 255` & Foreign-Key/Numbering Unification)**:
  - Added idempotent SQLite + PostgreSQL Migration `255` (`255_rename_tv_columns_to_platform_game_rom_columns`) renaming legacy TV columns (`SeriesId` → `PlatformId`, `EpisodeId` → `GameId`, `EpisodeIds` → `GameIds`, `EpisodeFileId` → `RomFileId`, `SeasonNumber` → `RegionNumber`, `EpisodeNumber` → `GameNumber`, `AbsoluteEpisodeNumber` → `AbsoluteGameNumber`, `SeasonFolder` → `RegionFolder`) across 11 tables (`Platforms`, `PlatformTranslations`, `Games`, `RomFiles`, `History`, `Blocklist`, `DownloadHistory`, `PendingReleases`, `MetadataFiles`, `ExtraFiles`, `ImportLists`).
  - Removed duplicate legacy properties on the 10 persisted Core entity models (`Platform`, `PlatformTranslation`, `Game`, `RomFile`, `GameHistory`, `Blocklist`, `DownloadHistory`, `PendingRelease`, `ExtraFile`, `ImportListDefinition`), updated `TableMapping`, housekeeping, statistics, and `GameRepository` raw SQL queries, and added `TableMapper.LegacyColumnAliases` for sort-key backwards compatibility.
- **Full Backend De-Televisionization (`Series` → `Platform`, `Episode` → `Game`, `Season` → `Region`, `EpisodeFile` → `RomFile`)**:
  - Removed the 4 legacy empty alias subclasses (`Series`, `Episode`, `Season`, `EpisodeFile`), migrated all C# type references across 387 files in `src/` to `Platform`, `Game`, `Region`, and `RomFile`, and updated `TableMapping` entity registrations (`Platform`, `Game`, `RomFile`) and `GameRepository` table lookups.
- **Full Backend De-Televisionization (`NzbDrone.Core.Tv` → `NzbDrone.Core.Platforms`)**:
  - Renamed the `NzbDrone.Core.Tv` namespace (including `.Commands` and `.Events`) to `NzbDrone.Core.Platforms` across 463 C# files in `src/`, normalized StyleCop `using` directive ordering, and resolved `NzbDrone.Core.Test.Platforms` namespace shadowing in test fixtures.
- **Collection Search Enhancements (`InternetArchiveIndexer.cs`, `DownloadDecisionComparer.cs`, `PlatformCatalogService.cs`, `PlatformSearchService.cs`, `PlatformCollectionSearchService.cs`, `CompletedDownloadService.cs`)**:
  - Updated `InternetArchiveIndexer.FetchPage` to inspect `/metadata/{id}/files` manifests for top `/compress/{id}` collection hits, rewriting `DownloadUrl` to direct pre-packed `.zip`/`.7z`/`.rar` archives when present, filtering out incompatible-platform archives, and boosting direct `/download/` archives over `/compress/` in `DownloadDecisionComparer`.
  - Added `PlatformCatalogService.IsSmallCdCollectionPlatform` (`segacd`, `tgcd`, `neogeocd`, `3do`, `jaguarcd`, `cdi`, `cd32`) so automatic `SearchCollectionFirst` works for smaller CD systems while keeping large DVD/Blu-ray systems opt-in via manual collection search.
  - Updated `CompletedDownloadService.VerifyImport` to automatically queue a targeted gap-fill `PlatformSearchCommand` (`SearchCollectionFirst = false`) after a collection import finishes when missing monitored games remain.
- **Collection Search Tiering, Thresholds & Preservation Ranking**:
  - Pruned `BuildPlatformCollectionSearchTerms` to at most 10 media- and strategy-aware terms (excluding `redump` from cartridge systems and `no-intro` from disc systems) and split `NewznabRequestGenerator` collection queries into 2 tiers (4 high-signal Tier 1 terms + fallback Tier 2).
  - Added a missing-game threshold to automatic `SearchCollectionFirst` (`>= 15` missing games or `>= 25%` of monitored games missing) so nearly complete libraries skip full-set grabs and search individual ROMs directly, and added active-collection queue & missing-game guards to `PlatformCollectionSearchService`.
  - Added preservation-aware collection ranking in `DownloadDecisionComparer` to boost `No-Intro`, `Redump`, `HTGDB`, `Hearto`, `Myrient`, `1G1R`, and recent set years while penalizing `GoodTools` (`GoodSNES`, `GoodNES`, etc.) and `All-in-One` mega-packs.
- **Pipeline Performance, Memory & Disk I/O Optimizations**:
  - Dirty-checked `RefreshGameService.RefreshGameInfo` and `GameMonitoredService.SetGameMonitoredStatus` so unchanged game rows are skipped instead of bulk-written on every refresh or monitoring pass.
  - Removed dead TV-only logic (`SeriesTypes.Anime` absolute numbering, `AbsoluteEpisodeNumberAdded`, legacy v2 `LegacySetEpisodeMonitoredStatus`, and obsolete TV `MonitorTypes` values) and converted `RefreshGameService`, `GameMonitoredService`, `GameRepository`, and `MonitoringOptions` to gaming terminology (`RefreshGameInfo`, `SetGameMonitoredStatus`, `PlatformId`, `RegionNumber`, `GameNumber`, `ReleaseDate`, `ReleaseDateUtc`, `RomFileId`).
  - Removed 4 redundant `FindBy*` fallback database queries in `VerifiedRomHashSpecification` after `FindBestMatch` misses, and cached per-platform hashed extensions (invalidated on `DatDatabaseUpdatedEvent`) to avoid reloading all platform `DatEntries` on every file.
  - Guarded `ArchiveRepackService.RepackArchive` with a read-only `ZipFile.OpenRead` pre-check so non-headered `.zip` archives are never reopened in `ZipArchiveMode.Update`.
  - Updated `RomFileMovingService.IsIdenticalRomFileOnDisk` to compare cached `FileHashCacheStore` SHA-1 hashes first and fall back to a 1 MB sequential streaming byte comparison with early-exit on mismatch instead of computing two full-file SHA-1 digests.
  - Updated `RomFileMovingService.TryStagePreMoveChanges` to unwrap archives in local temp (`tempUnwrapDir`) before compressing directly to the destination staging directory and skip redundant `.zip` post-processing when already staged.
  - Added bounded 30-minute manifest caching to `InternetArchiveIndexer.FetchIndexerResponse` and `InternetArchiveParser.ParseResponse` so repeated single-game searches reuse the fetched/parsed `/metadata/{id}/files` manifest, and converted `PlatformSearchService` to `async`/`await` with in-run grabbed-episode deduplication.
  - Added `IDatCacheService.InsertBatch` in `DatCacheService` to deduplicate multi-DAT platform imports in a single transaction with explicit column projection instead of `SELECT *`.
- **Monitoring Options Overhaul (`GameRepository.cs`, `GameMonitoredService.cs`, `frontend`)**:
  - Updated **Non-Retail** monitoring (`MonitorTypes.NonRetail`) to cover all non-retail regions (`0, 5, 6, 7, 8, 9`, adding `Books, Magazines, and Samplers` and `Translations`).
  - Exposed **Missing** (`MonitorTypes.Missing`) in the UI and updated it to monitor all entries without a downloaded file across all game regions (including Region `0` `Unlicensed`, excluding Region `99` `BIOS`), without letting `Preservationist` or `1G1R` post-passes re-monitor already-downloaded files.
  - Alphabetized monitoring options (`All Retail`, `All ROMs`, `Default Region`, `Missing`, `None`, `Non-Retail`) and set `None` as the initial default when adding platforms.
- **Authentic Console Artwork & Dark/Light Themes (`frontend`, `THIRD_PARTY_NOTICES.md`)**:
  - Replaced the 6 placeholder console PNGs (`playdate.png`, `pokitto.png`, `pico8.png`, `tic80.png`, `uzebox.png`, `wasm4.png`) with `512x512` transparent hardware/icon assets sourced from Wikimedia Commons (`Louiemantia` CC BY-SA 4.0, `Drummyfish` CC0, `VectorVoyager` CC0, `Nesbox`/`SergioFLS` MIT) and Libretro RetroArch Assets (`xmb/systematic`, CC BY 4.0).
  - Added matching Dark and Light UI themes (`themes.css`, `UISettings.tsx`, `useUiSettings.ts`, `useTheme.ts`) for **Panic Playdate**, **PICO-8**, **TIC-80**, **Pokitto**, **Uzebox**, and **WASM-4**.

### Fixed
- **Synthetic Manufacturer Developer Suppression & Unverified CHD Cache Eviction (`GameMediaAssetService`, `FileHashCacheStore`, `UnmanagedDiskScanner`)**:
  - Restored platform-manufacturer lookup from `GameCatalogProxy.GetBuiltInPlatforms()` in `GameMediaAssetService.GetGameMediaMetadata` so synthetic manufacturer-only developer/publisher entries (e.g., `"Nintendo"` on SNES) are properly suppressed after removing `Platform.Network`.
  - Added `FileHashCacheStore.Remove` and invoked it from `UnmanagedDiskScanner.ClearUnverifiedChdCache` so unverified CHD paths are evicted from the file hash cache on DAT catalog updates instead of returning stale unverified hashes.
  - Updated `PlatformVerificationInfoFixture`, `VirtualLibraryServiceFixture` (all 97 built-in platforms), and `ChdVerificationFixture` (`FileHashCacheStore` isolation & optical `.bin` SHA-256 skip) so the entire non-integration unit test suite passes cleanly (`0` failures).
- **SD Card Export `File Already Exists` Crash (`SdCardExporterService`)**:
  - Updated `ExecuteExportTransformation` to check whether the destination file already exists when `overwrite` is `false` (for direct copies, archive packing/extraction, and disc conversions), skipping the existing file cleanly instead of throwing `IOException`.
- **Already-Imported & Sidecar-Only `importBlocked` Queue Loop (`CompletedDownloadService`)**:
  - Updated `VerifyImport` so downloads whose ROMs were already imported (or imported alongside only skippable sidecars such as optional `.ips` patches or `UnverifiedRomHash` / `GameAlreadyImported` / `DuplicateLibraryHash` rejections) auto-complete and clear from the queue instead of getting stuck in `importBlocked`.
- **Concurrent BIOS File-Lock Errors (`BiosService`)**:
  - Synchronized `ProcessCandidateBiosFile` writes under `BiosFileWriteLock` and short-circuited when a cryptographically verified BIOS file already exists at the destination `/BIOS/` path, eliminating `The process cannot access the file '.../neogeo.zip'` errors.
- **Multi-Game Pack Search Deduplication (`PlatformSearchService`, `GameSearchService`)**:
  - Excluded games on platforms with an active multi-game collection pack (`FullSeason`, `IsFullSetArchive`, or `> 50` episodes) in the queue from triggering redundant individual indexer searches in `PlatformSearchService`, `MissingGameSearchCommand`, and `CutoffUnmetGameSearchCommand`.
- **Tilde-Flanked Category Tag Stripping (`RomParser`, `GameCatalogProxy`)**:
  - Extracted `~...~` tags (e.g. `~Homebrew~`, `~Prototype~`, `~Hack~`, `~Demo~`) into `ParsedRomInfo.DumpTags` and stripped them from parsed game titles while preserving category, region, and `BetaProto` quality classification (leaving single `~` separators like `NGM-011 ~ NGH-011` intact).
- **RetroAchievements DAT Sync Freshness Guard (`RetroAchievementsService`)**:
  - Added a 24-hour freshness check in `SyncPlatformVerifiedHashesToDatCache` so an already-current RetroAchievements DAT catalog is not re-inserted on every platform refresh, preventing redundant `DatDatabaseUpdatedEvent` double-refresh loops.

## 2026-12-05

### Added
- **Preservation Database Expansion — RetroArch Libretro-Database & GameTDB (`GameCatalogProxy`, `THIRD_PARTY_NOTICES.md`)**:
  - Retired the legacy `SmokeMonsterPacks/EverDrive-Packs-Lists-Database` URLs in favor of the actively maintained `frederic-mahe/Hardware-Target-Game-Database` SMDB repository (`GetHtgdbSmdbUrl`), and added SMDB mappings for **Atari 5200**, **ColecoVision**, **Fairchild Channel F**, **Vectrex**, **Dreamcast Supplement**, **PlayStation Redump Supplement**, and **Saturn Redump Supplement**.
  - Enabled the remaining additive **GameTDB** catalogs (`wiitdb.zip`, `dstdb.zip`, `3dstdb.zip`, `ps3tdb.zip`) alongside `switchtdb.zip` and `wiiutdb.zip` with strict `<type>` filtering to separate `GameCube` / `Wii` / `WiiWare`, `NDS` / `DSiWare`, and `3DS` / `3DS eShop`.
- **Preservation Database Expansion — Flashcart, Arcade & Microconsole Catalogs (`GameCatalogProxy`, `PlatformCatalogService`, `MediaFileExtensions`, `SdCardExporterService`, `THIRD_PARTY_NOTICES.md`)**:
  - Added **Arduboy Community Repository** (`https://arduboy.ried.cl/repo.json`) catalog ingestion (`ParseArduboyRepoJsonContent`) to populate Arduboy indie game titles, release years, descriptions, and banner artwork.
  - Added built-in platform definitions, ROM extension registrations (`.pdx`, `.p8`, `.tic`, `.pop`, `.uze`, `.wasm`), and Libretro DAT verification routing for **Panic Playdate**, **PICO-8**, **TIC-80**, **Pokitto**, **Uzebox**, and **WASM-4**.
- **Preservation Database Expansion — RetroAchievements Catalog Enrichment (`RetroAchievementsService`, `GameCatalogProxy`, `THIRD_PARTY_NOTICES.md`)**:
  - Updated `RetroAchievementsService.FetchConsoleGameList` to collect all verified MD5 hashes per game (`RomMd5Hashes`), added `SyncPlatformVerifiedHashesToDatCache` to ingest achievement-verified MD5 hashes into `IDatCacheService` (auto-verifying supported fan translations, ROM hacks, and regional revisions), added RA console ID mappings for `gamecube`, `atari5200`, `channelf`, `wasm4`, `dsiware`, and `uzebox`, and wired the sync into `GameCatalogProxy`.

### Changed
- **Docker 3rd-Party Tooling Updates (`Dockerfile`, `THIRD_PARTY_NOTICES.md`)**:
  - Switched from legacy `p7zip-full` to Debian's official upstream `7zip` package for faster multi-threaded `.7z` extraction.
  - Pinned `virtualjaguar-libretro` `jagcd-tools` (`chdman`) to `v3.13.1` and `XboxDev/extract-xiso` to `build-202609111233` for reproducible multi-arch Docker builds.

### Fixed
- **Notification `DownloadCompletedEvent` NullReferenceException (`NotificationService`, `CompletedDownloadService`, `ManualImportService`)**:
  - Filtered out null `EpisodeFile` entries (e.g. BIOS or patch imports) before publishing `DownloadCompletedEvent` and guarded `NotificationService` (`DownloadCompletedEvent` and `UntrackedDownloadCompletedEvent`) against null `EpisodeFiles`, empty destination path lists, and null `ParsedEpisodeInfo` properties.
- **Multi-Region Import Decision Crash (`ImportDecisionMaker`, `LocalGame`)**:
  - Added `NarrowToSingleRegion` in `ImportDecisionMaker` to resolve multi-region candidate matches to a single region (preferring explicit filename region, then parsed file region, then monitored/preferred region) instead of throwing `InvalidRegionException`, and updated `LocalGame.SeasonNumber` exception messages to use gaming terminology ("region").
- **Duplicate Hash Rejection Log Text (`DownloadedGamesImportService`)**:
  - Updated the duplicate-library-hash rejection message to accurately state `"Failing and blocklisting download."` to match `RejectedImportService`.
- **Frontend OS & Multi-System SD-Card Image Rejection (`DownloadDecisionMaker`)**:
  - Extended `PcInstallerOrAssetPackRegex` to reject emulation frontend OS / multi-system SD-card image bundles (such as `Recalbox`, `Batocera`, `RetroPie`, `ArkOS`, `OnionOS`, `GarlicOS`, `JELOS`, `ROCKNIX`, `EmuELEC`, `CoinOPS`, `Hyperspin`, `LaunchBox`, `RetroBat`, `Raspberry Pi`, and `SD Card Image/Backup/Build`) so platform collection searches never grab them.
- **ROM File & History `Quality` Null Guard (`LocalGame`, `ImportApprovedGames`, `HistoryService`)**:
  - Defaulted `EpisodeFile.Quality` to `Quality.VerifiedGoodDump` (when `RomHashVerified`) or `Quality.Unknown` in `LocalGame.ToEpisodeFile()` and `ImportApprovedGames.Import()` (and propagated back to `localGame.Quality`), and added `Quality` fallback guards across `HistoryService` (`GameImportedEvent` and other `GameHistory` inserts) so `RomFiles.Quality` and `History.Quality` `NOT NULL` constraint failures cannot occur.
- **Internet Archive Duplicate Queue Deduplication (`InternetArchive`)**:
  - Synchronized active-queue duplicate checking and state insertion under `EnqueueDuplicateLock`, matched active (`Downloading`, `Queued`, `Completed`) items by normalized `Title` in addition to `SourceUrl`/`DownloadId`/`OutputPath`, and removed the random suffix fallback that could enqueue duplicate titles.

## 2026-12-04

### Added
- **Original Xbox `extract-xiso` Support & Non-CHD Platform Guards (`DiscCompressionService`, `RomFileMovingService`)**:
  - Removed `xbox` from `chdman createdvd` and added `DiscCompressionFormat.Xiso` invoking `extract-xiso -r -d <dir> <iso>` to rewrite Redump Original Xbox ISOs into `.xiso.iso` images (skipping files already ending in `.xiso.iso`).
  - Added `DiscCompressionFormat.Unsupported` and `IsPlatformSupportedForCompression` guards for `wiiu`, `ps3`, `xbox360`, and `switch` so `chdman` is never invoked on platforms that do not use `.chd`/`.rvz`/`.xiso.iso`.
- **Atari Jaguar CD CHD (`CHSE`) Support (`ChdCdTrackReader`, `DiscCompressionService`, `Dockerfile`)**:
  - Added MAME PR `#15886` `CHSE` session-metadata parsing and byte-swapped 16-bit PCM audio-track verification to `ChdCdTrackReader` for multi-session Jaguar CD `.chd` images.
  - Guarded `DiscCompressionService.CompressDisc` for `jaguarcd` so any `.chd` produced by an older pre-15886 `chdman` without `CHSE` session metadata is deleted and rejected, preserving the original `.cue`/`.bin`.
  - Updated `Dockerfile` (`linux-x64` / `amd64`) to pull the `virtualjaguar-libretro` `jagcd-tools` `chdman` binary (falling back to Debian `mame-tools` on `arm64` or network failure).
- **Indexed Database File Hash Cache (`Migration 254`, `FileHashCacheStore`, `UnmanagedDiskScanner`)**:
  - Added Migration `254_add_file_hash_cache_table` creating the `FileHashCache` table with a unique index on `FilePath` for O(1) SQLite/PostgreSQL lookups across 100k+ ROM libraries instead of rewriting a monolithic JSON cache file.
  - Added `FileHashCacheStore` with in-memory hot cache, batched transactional database flushes (`DELETE` + `INSERT`), one-time automatic migration of legacy `file_hash_cache.json` entries, and JSON fallback for offline unit tests.
- **Service Modularization (`RomStreamHasher`, `DatVerificationMatrixBuilder`, `GamelistXmlGenerator`)**:
  - Extracted slicing-by-8 CRC32 + SHA-256/SHA-1/MD5 stream hashing from `UnmanagedDiskScanner` into `RomStreamHasher`.
  - Extracted DAT verification matrix aggregation and `gamelist.xml` serialization from `GameMediaAssetService` into `DatVerificationMatrixBuilder` and `GamelistXmlGenerator`.
- **Cached Verification Databases Matrix & ROM Checksum Inspector (`DatCacheService`, `GameMediaAssetService`, `GameMetadataSettingsController`, `MetadataSettings`)**:
  - Replaced the flat chip list under **Cached Verification Databases** in Metadata Settings with an interactive **Platform × Database × Checksum Matrix/Chart** backed by `GET /api/v5/gamemetadata/dats/matrix` and `GET /api/v5/gamemetadata/dats/entries`.
  - Shows KPI totals, per-platform library membership badges, database source coverage (`No-Intro`, `Redump`, `SMDB`, `TOSEC`, and supplemental catalogs), and per-algorithm verification hash counts & coverage bars (`CRC32`, `MD5`, `SHA-1`, `SHA-256`, `CHD-SHA1`).
  - Clicking any platform row opens an inline drawer listing its cached DAT/SMDB files and a searchable **ROM Verification Checksum Values** inspector showing the exact hex digests stored in `DatEntries`.

### Changed
- **Docker Tooling & TrueNAS SCALE Best Practices (`Dockerfile`, `docker/entrypoint.sh`, `docker-compose.yml`)**:
  - Built and bundled `extract-xiso` from `XboxDev/extract-xiso` source into `/usr/local/bin/extract-xiso` across both `amd64` and `arm64` Docker images alongside `chdman`, `dolphin-tool`, and `7z`.
  - Added `tzdata` and `ca-certificates` to the runtime image, aligned default `PUID`/`PGID` to `568:568` (TrueNAS `apps`), and configured `XDG_CONFIG_HOME=/config` and `XDG_CACHE_HOME=/tmp/controllarr-cache` for read-only rootfs and non-root compatibility.
- **Download & Import Bottleneck Reduction (`ArchiveRepackService`, `DownloadedGamesImportService`, `InternetArchive`, `Mega`, `RomFileMovingService`)**:
  - Filtered non-ROM bonus archives (`raw scans/`, `manual`, `instruction manual`, `DLC`, `menu themes`, `soundtrack`, `artwork`) in `ArchiveRepackService.IsNonRomArchiveJunkFile` and skipped extracting them in `DownloadedGamesImportService` (also preventing `InternetArchive` direct folder downloads from fetching them).
  - Throttled `InternetArchive` and `Mega` progress `RefreshMonitoredDownloadsCommand` pushes from every 3–4s to every 15s (keeping immediate pushes on completion/failure).
  - Skipped redundant `chdman`/`dolphin-tool`/`extract-xiso` disc compression in `RomFileMovingService.TryStageDiscCompression` when the predicted compressed destination already exists on disk with an identical ROM hash.
- **Third-Party Declarations & Credits Audit (`THIRD_PARTY_NOTICES.md`, `README.md`)**:
  - Corrected `extract-xiso` license to BSD-4-Clause (Modified Berkeley Software License with required `in <in@fishtank.com>` acknowledgement), added `GameTDB`, added missing runtime .NET packages (`Lib.Harmony`, `Openur.FFMpegCore`, `Sentry`, `MiniProfiler.AspNetCore`, `IPAddressRange`), updated the frontend SPA stack list (`TanStack Query`, `Zustand`, `Lucide React`, `Chart.js`, `Fuse.js`, `@dnd-kit`, etc.), and synchronized `README.md`.
- **Wiki & External Links Cleanup (`PageHeader`, `MoreInfo`, Frontend Settings/Modals, `HealthCheck`, `ProviderResource`, `DbFactory`, `CustomFormats`)**:
  - Updated all legacy `wiki.servarr.com/controllarr/...` and `wiki.servarr.com/sonarr/system` URLs across the React UI and .NET backend to point to live pages and anchors on the official GitHub Wiki (`https://github.com/12thirtyfour/Controllarr/wiki`), and added corresponding `Settings`, `System-Health-Checks`, `Supported-Providers`, and `Troubleshooting-and-FAQ` sections in `Controllarr.wiki`.
  - Updated `System → Status → More Info` links (`HomePage`, `Wiki`) to point to the GitHub repository and Wiki.
- **Internal Core Logger TV-to-Gaming Terminology Cleanup (`ExtraFileService`, `MetadataService`, `CleanMetadataFileService`, `HistoryService`, `MediaFileTableCleanupService`, `TorrentClientBase`, `UsenetClientBase`, `IgnoredDownloadService`, `Import/Decision Specifications`)**:
  - Replaced remaining internal `"series"`, `"episode"`, `"episode file"`, and `"season"` log message wording with `"platform"`, `"game"`, `"ROM file"`, and `"category"`.

### Removed
- **Donation & Dead Community Links (`PageHeader`, `MoreInfo`)**:
  - Removed the header heart/donate button (`controllarr.org/donate`) and dead `controllarr.org` / `forums.controllarr.org` / `discord.controllarr.org` / `twitter.com/controllarr` / IRC links from `System → Status → More Info`.
- **Redundant Verification Databases & Dead GameTDB Parser Branches (`GameCatalogProxy`, `DatCacheService`)**:
  - Retired `GameTDB` feeds for platforms already authoritatively covered by `Redump` or `No-Intro` (`GameCube`, `Wii`, `WiiWare`, `NDS`, `DSiWare`, `3DS`, `3DS eShop`, and `PS3`) and removed their orphaned type-filtering branches in `ParseGameTdbXmlReader`, retaining `GameTDB` exclusively for `Nintendo Switch` (`switchtdb.zip`) and `Wii U` (`wiiutdb.zip`).
  - Made `Libretro DAT` (`dat/<System>.dat`) fallback-only (skipped whenever `No-Intro` or `Redump` succeeds) and stopped probing `metadat/redump/` on cartridge platforms or `metadat/no-intro/` on optical platforms.
  - Updated `DatCacheService.Insert` so secondary DATs whose entries 100% merge into existing canonical entries no longer create `0`-entry ghost `DatFiles` rows, and added automatic pruning (`PruneEmptyDatFiles`, `PruneRedundantDatFilesForPlatform`) on online catalog sync.

### Fixed
- **Prevent Unwrapping Split-Chip Neo Geo `.zip` Sets During Import/Move (`DownloadedGamesImportService`, `RomFileMovingService`)**:
  - Guarded `ShouldExtractSingleGameArchiveForImport` and `ShouldUnwrapArchiveBeforeMove` with `ArchiveRepackService.IsSplitChipRomZip` so verified Neo Geo / MAME split-chip `.zip` archives move directly into the library intact instead of being unwrapped into loose chip files.
- **SNK Neo Geo Split-Chip `.zip` & `neogeo.zip` BIOS Import Handling (`ArchiveRepackService`, `DownloadedGamesImportService`)**:
  - Recognized split-chip MAME/Neo Geo `.zip` entries (`.p1`, `.m1`, `.v1`, `.c1`, `.s1`, `.ep*`, `.sp*`, `.rom*`) in `ArchiveRepackService.HasValidRomEntries` and added `IsSplitChipRomZip` so Neo Geo ROMsets stay intact as `.zip` archives instead of being extracted into loose chip binaries.
  - Marked known/processed BIOS archives (such as `neogeo.zip`) in `handledPaths` in `DownloadedGamesImportService` so they are never extracted as game archives (`v2.bin` / `m1rom` rejections) after BIOS import.
  - Added `[LOGS]` / `[RLOGS]` dumper log archives to `ArchiveRepackService.NonRomBonusArchiveRegex`.
- **PC/GOG Installer & Frontend Asset Pack Rejection + PlayStation Serial Region Detection (`DownloadDecisionMaker`)**:
  - Rejected PC/GOG installer identifiers (`setup_*`, `gog installer`, `fitgirl`, `dodi repack`, `elamigos`) and frontend asset packs (`EmulationStation Assets`, `artwork pack`, `media pack`, `bezel pack`, `overlay pack`) across release titles and URLs.
  - Added PlayStation regional serial prefix detection (`BLUS`/`BCUS`/`SLUS` -> `US`, `BLES`/`BCES`/`SLES` -> `EUR`, `BLJM`/`BCJS`/`SLPM` -> `JPN`, `BLAS`/`BCAS` -> `Other Regions`) to `IsMismatchedExplicitRegion`.
- **Infinite Re-Download Loop on Duplicate-Hash Rejections (`RejectedImportService`)**:
  - Blocklisted releases rejected for `DuplicateLibraryHash` instead of calling `Fail(skipBlocklist: true)`, stopping the immediate follow-up search from re-grabbing the exact same release in an infinite loop.
- **Strict Explicit Region Guard (`DownloadDecisionMaker`)**:
  - Added `IsMismatchedExplicitRegion` to reject releases tagged with a conflicting region (e.g., `(German)` for a `US` slot or `(Japanese)` for an `EUR` slot) during both Search and RSS Sync, while still allowing untagged releases and matching multi-region/`World` releases.
- **RSS Sync Retail-to-Translations/ROM-Hacks Loop (`DownloadDecisionMaker`)**:
  - Applied the retail-dump vs. Season 6 (`ROM Hacks`) / Season 9 (`Translations`) guard to RSS Sync (`searchCriteria == null`) in addition to active searches, preventing repeated RSS Sync grabs of plain retail dumps for monitored translation/hack slots.
- **Disambiguated Same-Path ROM Import (`RomFileMovingService`)**:
  - Skipped the physical file transfer in `RomFileMovingService.TransferFile` when destination collision disambiguation resolves to the exact path the ROM already occupies (`transferSourcePath.PathEquals(destinationFilePath)`), preventing `IOException: Source and destination can't be the same` during Famicom Disk System and multi-variant library imports.
- **macOS AppleDouble (`._*`) & OS Junk Archive Filtering (`DiskScanService`, `AddPlatformService`)**:
  - Skipped AppleDouble (`._*`), `__MACOSX`, `Thumbs.db`, `.DS_Store`, and other OS junk entries in `DiskScanService.ExtractCollectionArchives` and `AddPlatformService.OrganizeRomFilesIntoRegions` before attempting archive inspection or extraction.
- **Non-Solid `.rar` Archive Extraction (`ArchiveRepackService`)**:
  - Updated `ArchiveRepackService.ForEachArchiveEntry` to only call `ExtractAllEntries()` on solid or `7Zip` archives (with `SharpCompressException` fallback), iterating `archive.Entries` directly for non-solid `.rar` and other non-solid archives instead of crashing during platform/download extraction.
- **WiiWare `.wad` & Missing Verifiable Platform ROM Extensions (`MediaFileExtensions`, `UnmanagedDiskScanner`)**:
  - Added `.wad` (`Nintendo WiiWare`) and 20 other configured, DAT-verifiable platform extensions (`.xiso`, `.min`, `.chf`, `.cpr`, `.st`, `.st2`, `.sv`, `.tgc`, `.o2`, `.pc2`, `.raw`, `.rom`, `.sc`, `.sf`, `.sf7`, `.gam`, `.fxe`, `.gxb`, `.hex`, `.arduboy`) to `MediaFileExtensions.Extensions` / `RomExtensions` (and small cartridge formats to `ZipCompressibleRomExtensions`, plus `.xiso` to `DiskExtensions` and `OpticalDiscExtensions`).
- **Redundant ROM Delete/Replace During Library Scans & Duplicate-Hash Imports (`UpgradeSpecification`)**:
  - Rejected equal-or-lower custom-format-score candidates whose verified ROM or CHD hash (`ReleaseHash`, `ChdHash`, or `RomHashes`) matches the game's already-linked `EpisodeFile` (`ImportRejectionReason.DuplicateLibraryHash`).
  - Rejected equal-quality, equal-revision, and equal-custom-format-score `ExistingFile` candidates during disk scans (`downloadClientItem == null`) so unmapped duplicate or sibling-variant ROMs in a platform folder no longer delete and overwrite already-imported files.
- **Verification Matrix DAT Source Classification & Empty Ghost Rows (`GameMediaAssetService`, `DatParserService`)**:
  - Updated `GameMediaAssetService.ClassifyDatSource` to evaluate `Category` and `Name` before `Author` so cached Redump, Homebrew, and other DATs with the legacy `"No-Intro / Libretro"` fallback author are no longer misclassified as `No-Intro`.
  - Updated `DatParserService.ParseClrMamePro` to default missing `author` headers to `string.Empty` instead of `"No-Intro / Libretro"`.
  - Filtered `0`-entry ghost `DatFile` rows out of `GameMediaAssetService.GetDatVerificationMatrix` so stale empty DAT entries do not appear in the matrix or drawer.
- **Sega Genesis / Mega Drive `.md` ROM Scanning, Hashing & SMDB Recognition (`UnmanagedDiskScanner`, `ArchiveRepackService`, `InternetArchiveParser`, `PlatformCatalogService`)**:
  - Removed `.md` from `UnmanagedDiskScanner.ExcludedNonGameExtensions` and `InternetArchiveParser.IgnoredArchiveExtensions` so loose and archived Sega Genesis / Mega Drive / Sega Pico `.md` ROMs (including HTGDB Mega EverDrive packs) are scanned, hashed, and DAT-verified instead of being rejected as `Unverified ROM Hash`.
  - Added `ArchiveRepackService.IsMarkdownDocumentationFile` (matching documentation stems such as `README.md`, `CHANGELOG.md`, `LICENSE.md`, etc.) and wired it into `IsJunkEntry`, `UnmanagedDiskScanner.Scan`, and `InternetArchiveParser` so Markdown documentation files remain excluded without blocking `.md` ROMs.
  - Added `"mega everdrive"` to `PlatformAliases["genesis"]` in `PlatformCatalogService` so `Mega EverDrive SMDB.txt` DAT files and `Mega EverDrive` HTGDB folder paths resolve accurately to the `genesis` platform.
- **Cross-Platform HTGDB Flash-Cart Alias & Detection Coverage (`PlatformCatalogService`, `PlatformCompatibilityValidator`)**:
  - Audited all non-ROM extension exclusion lists across all console platforms and confirmed no other ROM extensions besides `.md` were affected.
  - Added HTGDB / flash-cart aliases and detection patterns across SNES (`Super EverDrive`, `SD2SNES`, `FXPAK`, `FXPAK Pro`), TG16/PCE (`Turbo EverDrive`, `Super SD System 3`, `SSDS3`), NES (`EverDrive N8`, `PowerPak`), N64 (`EverDrive 64`, `64drive`, `ED64`, `SummerCart64`), Game Boy (`EverDrive GB`, `ElCheapoSD`), GBA (`EverDrive GBA`, `EZ-Flash`), Master System (`Master EverDrive`), Game Gear (`EverDrive GG`), Neo Geo (`Darksoft Neo Geo`, `NeoSD`), Neo Geo Pocket Color (`NGPC RetroHQ`, `NeoPocket GameDrive`), and Virtual Boy (`FlashBoy`, `HyperFlash32`) so manually imported SMDB DATs and flash-cart folder layouts resolve accurately without cross-platform bleed.

### Changed
- **Metadata Scraper Test Connection & Live Quota Counters (`GameMediaAssetService`, `GameMetadataSettingsController`, `MetadataSettings`)**:
  - Added `POST /api/v5/gamemetadata/scrapers/test` (`TestScraperConnection`) and a **Test Connection** button inside each scraper's edit modal in `MetadataSettings.tsx`.
  - Surfaced live `QuotaSummary` counters (`ScreenScraper` daily usage and `TheGamesDB` remaining monthly allowance) on scraper cards and test results.
- **Concurrent Platform Imports, Download Polling Throttle, API Caching & ROM Hack Search Guard (`CommandQueue`, `DownloadMonitoringService`, `ImportFolderService`, `PlatformController`, `DownloadDecisionMaker`)**:
  - Allowed up to 2 concurrent `ImportPlatformFilesCommand` workers for distinct `SeriesId`s in `CommandQueue` so fast cartridge imports are not blocked behind large 3DS/Switch archive extractions.
  - Increased `DownloadMonitoringService` refresh debounce from 5s to 15s and stopped bulk disk-scan `GameImportedEvent`s (`NewDownload == false`) from triggering `RefreshMonitoredDownloadsCommand`.
  - Added short-TTL response caching to `ImportFolderService.AllWithUnmappedFolders` (15s) and `PlatformController.AllSeries` (5s) with automatic invalidation on mutations/events.
  - Prevented plain retail ROM dumps from matching Season 6 (`ROM Hacks`) or Season 9 (`Translations`) search slots in `DownloadDecisionMaker`.
- **Native Multi-Threaded `7z` Extraction & Async Metadata Save Sync (`ArchiveRepackService`, `GameMediaAssetService`)**:
  - Added a native multi-threaded `7z`/`7zz`/`7za` (`-mmt=on`) extraction fast path in `ArchiveRepackService.ForEachArchiveEntry` for `.7z` and `.rar` archives (with automatic fallback to SharpCompress when native `7z` is unavailable), cutting large 3DS/Switch archive extraction times dramatically.
  - Moved `SyncAllPlatforms()` in `GameMediaAssetService.SaveUnifiedSettings` to a background `Task.Run` so `POST /api/v5/gamemetadata/settings` returns immediately without blocking on bulk `gamelist.xml` rewrites.
- **Single-Pass Cached BIOS Hashing, Live Scraper Cooldown Visibility & Log Cleanup (`BiosService`, `GameMediaAssetService`, `MetadataSettings`, `UpgradeMediaFileService`)**:
  - Updated `BiosService.VerifyBios` to compute MD5 and SHA-1 in a single sequential pass (`ComputeBiosHashes`) and cache results in memory by `(Path, Length, LastWriteTimeUtc.Ticks)`, eliminating repeated multi-pass disk reads on `/api/v5/bios`.
  - Surfaced active scraper cooldown remaining time (`CooldownRemainingSeconds`) and reason (`CooldownReason`) in `GetUnifiedSettings()` and rendered a live `Cooldown` warning badge on scraper cards in `MetadataSettings.tsx`.
  - Replaced remaining `"episode file"` log holdovers in `UpgradeMediaFileService` with `"ROM file"`.
- **Pre-Import Deduplication, Cross-Platform Routing, Persistent Hash Cache, Batched Metadata Scraping & ASCII Disambiguation (`AddPlatformService`, `UnmanagedDiskScanner`, `DiskScanService`, `GameMediaAssetService`, `RomFileMovingService`)**:
  - Added pre-move hash deduplication and cross-platform sibling DAT routing in `AddPlatformService.OrganizeRomFilesIntoRegions` so duplicate ROMs are skipped before entering `/roms/` and sibling-platform ROMs (e.g., GBC in GB, Atari 2600 in 7800, SG-1000 in ColecoVision) route to their matching library platform.
  - Persisted `UnmanagedDiskScanner.FileHashCache` to `file_hash_cache.json` (flushed periodically and at the end of `PrecomputeHashes` / `DiskScanService.ScanInternal`) so unchanged optical disc and ROM hashes survive restarts.
  - Decoupled bulk-scan metadata scraping and `gamelist.xml` regeneration in `GameMediaAssetService` (`Handle(GameImportedEvent)` with `NewDownload = false` queues per-platform work until `Handle(PlatformScannedEvent)` finishes).
  - Replaced Unicode bullets (`•`) in `RomFileMovingService.ResolveCollisionFreeDestinationPath` with ASCII `" - "` for flash-cart filesystem compatibility.
- **ROM Verification & Import Performance Optimizations (`UnmanagedDiskScanner`, `ImportDecisionMaker`, `DownloadedGamesImportService`)**:
  - Skipped redundant disk re-hashing of same-size library files in `DownloadedGamesImportService.TryFindMatchingLibraryFile` whenever a comparable `ReleaseHash` or `ChdHash` is already stored in the database, and backfilled stored hashes on legacy rows when disk hashing is needed.
  - Added an in-memory file hash cache keyed by `(Path, Length, LastWriteTimeUtc)` in `UnmanagedDiskScanner` so unchanged unmapped files are not re-hashed across repeated scans.
  - Skipped unnecessary `SHA-256` computation on optical disc formats (`.iso`, `.bin`, `.cue`, `.chd`, `.rvz`, `.cso`, `.wbfs`, etc.) while keeping `CRC32`, `MD5`, and `SHA-1` (and keeping `SHA-256` on cartridge/SMDB platforms).
  - Added bounded parallel hash pre-warming (`UnmanagedDiskScanner.PrecomputeHashes`) before sequential decision evaluation in `ImportDecisionMaker` while preserving full cross-platform and alternate-version rescue for downloads.
- **Provider-Accurate Metadata Scraper Rate Limits & Dynamic Cooldowns (`GameMediaAssetService`, `IgdbMetadataProxy`, `MetadataSettings`)**:
  - Replaced guessed per-minute caps and generic 2-minute error lockouts with hardcoded official provider rate limits (`IGDB`: 4 req/sec / 240 req/min with 250ms request pacing; `ScreenScraper.fr`: 50 req/min free-tier baseline dynamically scaled from `ssuser.maxrequestspermin`; `TheGamesDB`: 120 req/min burst ceiling with 500ms pacing; `Libretro Thumbnails & LaunchBox`: 300 req/min CDN ceiling) and removed the manual `Max Requests / Minute` UI setting (`MetadataScraperConfigModel.MaxRequestsPerMinute` / `MetadataSettings.tsx`).
  - Added `Retry-After` header support, dynamic ScreenScraper daily quota tracking (`ssuser.requeststoday` / `maxrequestsperday` and HTTP `430`/`431` pausing until next midnight `Europe/Paris`), and TheGamesDB monthly allowance tracking (`remaining_monthly_allowance`, `extra_allowance`, `allowance_refresh_timer`).
  - Separated CDN asset download errors from API authentication cooldowns so image 403/404 responses no longer pause entire scrapers, and cleared active cooldowns immediately when saving metadata settings.

## 2026-12-03

### Added
- **First-Class CHD Hash Indexing (`ChdSha1` / `ChdHash`) & Persistent Verified CHD Cache (`Migration 253`, `DatParserService`, `DatCacheService`, `UnmanagedDiskScanner`, `VerifiedRomHashSpecification`, `RomFileMovingService`, `DownloadedGamesImportService`)**:
  - Added database migration `253_add_chd_hash_columns` adding `DatEntries.ChdSha1` (indexed via `IX_DatEntries_ChdSha1`) and `RomFiles.ChdHash`.
  - Extended `DatParserService` (`<disk>` XML elements and `disk (...)` ClrMamePro blocks) and `DatCacheService` (`FindByChdSha1`, `FindPlatformByChdSha1`, `SaveChdSha1`, plus preservation of learned `ChdSha1` mappings across DAT refreshes) to store and match CHD SHA-1 digests alongside existing `CRC32`, `MD5`, `SHA-1`, and `SHA-256` hashes.
  - Added persistent `verified_chd_cache.json` (`UnmanagedDiskScanner.VerifiedChdCache`) mapping CHD v5/v4 header SHA-1 hashes (`DataSha1` / `RawSha1`) to verified inner track hashes, automatically populated whenever CHDs verify or when `RomFileMovingService` compresses discs to `.chd`, enabling O(1) header-only verification without hunk decompression or `chdman extractcd` disk writes on future scans.
- **In-Memory CHD `cdfl` FLAC, `huff`, `flac` Codecs & DVD CHD (`unitBytes == 2048`) Support (`ChdCdTrackReader`)**:
  - Implemented pure-C# RFC 9639 FLAC (`cdfl` / `flac`) and CHD Huffman (`huff` via `ImportTreeHuffman`) decoders and extended `ChdCdTrackReader` to hash CHD v5 DVD/ISO (`unitBytes == 2048`) images directly in memory without `chdman extractcd` temp extraction.
- **Single-Game Downloaded Media & `gamelist.xml` Metadata Display (`GameMediaAssetService`, `GameMetadataSettingsController`, `GameSummary`)**:
  - Added `GetGameMediaMetadata`, `ResolveGameMediaAssetPath`, and `OpenGameMediaAssetStream` (exposed via `/api/v5/gamemetadata/game/{gameId}` and `/api/v5/gamemetadata/game/{gameId}/asset/{assetType}` with HTTP range support and platform-root boundary enforcement) to safely resolve downloaded artwork (`box2d`, `box3d`, `marquee`, `screenshots`, `titlescreens`), video previews, PDF manuals, and `gamelist.xml` fields (`desc`, `releasedate`, `developer`, `publisher`, `genre`, `players`, `rating`).
  - Enhanced the single-game details summary (`GameSummary`) with a responsive box art hero (2D/3D switcher and click-to-zoom lightbox), clear logo header, enriched metadata badges, PDF manual launch button, and an optional media gallery for screenshots, title screens, and video previews.

### Fixed
- **PlayStation `MODE2_RAW` CHD ECC Verification & Unverified CHD Cache Schema Invalidation (`ChdCdTrackReader`, `UnmanagedDiskScanner`)**:
  - Fixed `ChdCdTrackReader.RestoreSyncAndEcc` temporarily zeroing the 4-byte MSF/Mode header (`sector[12..15]`) during ECMA-130 P/Q parity calculation for CD-ROM XA Mode 2 (`sector[15] == 2`) frames and used `header.HunkBytes < 65536` for CD hunk compressed-length header width, fixing false-negative `UnverifiedRomHash` rejections on PlayStation `.chd` files.
  - Bumped `unverified_chd_cache.json` to schema v2 (`UnverifiedChdCacheDocument` wrapper) to automatically invalidate legacy v1 entries poisoned by the Mode 2 ECC bug.
- **Full-Platform Collection Pack Acceptance & Internet Archive Duplicate Rejection (`UpgradeAllowedSpecification`, `UpgradeDiskSpecification`, `InternetArchive`, `ProcessDownloadDecisions`)**:
  - Allowed full-platform collection packs (`FullSeason` / `IsFullSetArchive` / `IsPlatformCollectionSearch`) to be accepted whenever missing games exist on disk, even when `QualityProfile.UpgradeAllowed == false` or `SeasonPackUpgrade == PlatformPackUpgradeType.All`.
  - Updated `InternetArchive.Download` to throw `DownloadClientRejectedReleaseException` when an active/completed duplicate release is already tracked in `TrackedItems`, and handled it as `ProcessedDecisionResult.Skipped` in `ProcessDownloadDecisions` to eliminate duplicate `"Report sent to Internet Archive"` grab history events.
- **Identical ROM Destination Deduplication (`RomFileMovingService`)**:
  - Updated `RomFileMovingService.TransferFile` (both direct moves and post-staging compressed `.chd` moves) to check `IsIdenticalRomFileOnDisk` (matching CHD v5/v4 header SHA-1 digests for `.chd` files or file size + SHA-1 for other ROMs) when a destination file already exists, replacing the identical file in place rather than creating spurious `(CRC32)` duplicate files while continuing to disambiguate distinct ROM revisions.
- **ScreenScraper.fr Developer Credential Handling & Cooldown (`GameMediaAssetService`, `IgdbMetadataProxy`)**:
  - Added optional `CONTROLLARR_SCREENSCRAPER_DEVID` and `CONTROLLARR_SCREENSCRAPER_DEVPASSWORD` query parameters for ScreenScraper API v2 requests and registered a 6-hour warning-logged cooldown whenever ScreenScraper returns developer login rejection responses (`Erreur de login` / `identifiants`), cascading cleanly to fallback scrapers without repeated failed requests.
- **Log Noise & Legacy Parser Cleanup (`ProcessProvider`, `InternetArchiveParser`, `Parser`)**:
  - Downgraded benign `chdman` stderr progress/completion output (`Compressing,`, `Verifying,`, `Extracting,`, `Compression complete`, etc.) from `Error` to `Debug` in `ProcessProvider.Start` while keeping genuine errors at `Error`.
  - Filtered BIOS/firmware files (e.g., `cd_bios.rom`, `bios_CD_U.bin`) via `RegionHelper.IsBios` in `InternetArchiveParser` so BIOS dumps are excluded from indexer results before decisioning.
  - Tightened the 8-digit date boundary in `Parser` (`(?<![A-Za-z0-9])...(?![A-Za-z0-9])`) and skipped airdate-only parses for known ROM file extensions so version tags like `v20100331` do not trigger false TV daily-episode parses, and renamed the debug log wording from `Episode Parsed` to `Release Parsed`.

---

## 2026-11-29

### Changed
- **Removal of Legacy Region Constants & Aliases (`GameCatalogProxy`, `RegionHelper`, `GameMonitoredService`, `RefreshPlatformService`, Frontend)**:
  - Removed obsolete region constants (`RegionPrototypes`, `RegionWorld`, `RegionHomebrew`, `RegionAftermarket`, `RegionTestAndUtilities`), renamed `RegionMagazinesAndBooks` → `RegionBooksMagazinesAndSamplers`, removed legacy region `10` fallbacks in `RegionHelper.GetRegionName`, `formatRegion.ts`, and `usePlatform.ts`, and removed legacy region-name aliases (`"test & utilities"`, `"books and magazines"`, `"magazines & books"`) and category strings (`"Test & Utilities"`, `"Homebrew & Aftermarket"`, `"ROM Hacks & Translations"`) in favor of canonical HTGDB region names.
- **Books, Magazines, and Samplers Region Cleanup & Hash Deduplication (GitHub Issue #4) (`RegionHelper`, `GameCatalogProxy`, Migration `252`, Frontend)**:
  - Renamed region `8` from `"Magazines & Books"` to **"Books, Magazines, and Samplers"** across backend enums/helpers, `GameCatalogProxy`, React UI labels (`formatRegion`, `addPlatformOptionsStore`, `EditPlatformModalContent`), and added migration `252_rename_books_magazines_and_samplers` plus legacy folder mapping (`Magazines & Books` → `Books, Magazines, and Samplers`) without overlapping aliases.
  - Expanded sampler/magazine detection and issue folding in both `RegionHelper` and `PlatformDetailsRegion` to include all samplers (`Interactive CD Sampler`, `Sampler Disc`, `Jampack`), `PlayStation Underground`, and unified `Famitsu Wave` grouping so issue numbers/dates/volumes fold as `Issue ...` versions under one primary title.
  - Added strict hash-based catalog deduplication (`GameCatalogProxy.DeduplicateCatalogEntriesByHash`) before DLC/revision pairing so duplicate magazine/sampler entries sharing identical hashes with differing titles are collapsed into a single canonical entry.
- **Strict DAT/DB-Only Region Assignment & Cross-DB Fallback (`GameCatalogProxy`, `DatParserService`, `SmdbParserService`, `UnmanagedDiskScanner`, `RegionHelper`, `ParsedRomInfo`)**:
  - Eliminated all heuristic region guessing: removed language-tag inference (`(Ja)`, `(En,Fr,De)`, `<languages>`), loose unparenthesized title-substring scanning (`"World"`, `"UK"`, `"France"`, `"PAL"`, `"USA"`), GameTDB 4th-character `gameId` inference, and silent defaulting of unknown/unregionalized titles to `US` (`1`) or fabricated `"(World)"` tags (unknown entries now strictly fall back to **Other Regions**, `4`).
  - Enforced strict authoritative DAT/DB priority: HTGDB/SMDB folder & category metadata takes precedence when present, automatically falling back to the next verification database's explicit region metadata (`DatEntry.Region`, Logiqx XML `<region>` / `<release region>`, ClrMamePro `region`, parenthesized DAT region tags, or explicit uppercase underscore DAT tokens) via cross-DB hash matching (`HasExplicitRegion`).
  - Populated full region metadata in `DatParserService` (`ResolveDatEntryRegion`) and preserved full multi-region strings in `SmdbParserService`.
  - Updated `UnmanagedDiskScanner` to classify verified ROMs strictly from the matched verification `DatFile` + `DatEntry.Region` (falling back to `Other Regions` when unverified/unregionalized) and removed the cross-region `RegionWorld` matching leak.
- **TrueNAS Community App Docker Compliance (`Dockerfile`, `docker/entrypoint.sh`, `docker-compose.yml`)**:
  - Pre-created standard `568:568` (`controllarr`) user/group and pre-owned `/config`, `/roms`, and `/downloads` (`chown 568:568`) so direct non-root TrueNAS deployments (`user: "568:568"`, `cap_drop: ALL`, `no-new-privileges`, `read_only: true`) start cleanly without root or `gosu`.
  - Restricted declared `VOLUME` to `["/config"]` to avoid orphaned anonymous volumes for custom media/download mounts, updated `HEALTHCHECK` to honor `${CONTROLLARR__SERVER__PORT:-7050}`, added `USER_ID`/`GROUP_ID`/`UMASK_SET` fallbacks, narrowed boot-time `find /config` ownership scans to `-maxdepth 1`, and added an explicit error diagnostic when `gosu` lacks `CAP_SETUID`/`CAP_SETGID`.
- **HTGDB Region Library Sorting & Issue/Version Folding (`RegionHelper`, `GameCatalogProxy`, Migration `251`, Frontend)**:
  - Reordered and renamed regions to match Hardware Target Game Database (HTGDB) sorting: **US**, **EUR**, **JPN**, **Other Regions**, **Unlicensed**, **Aftermarket & Homebrew**, **Translations**, **ROM Hacks**, **Utilities**, and **Magazines & Books**.
  - Updated geographic priority so `(World)` and US-inclusive multi-region titles sort under **US**, followed by **EUR**, **JPN**, and exclusive non-US/EUR/JPN countries (`Australia`, `Brazil`, `Canada`, `Korea`, `China`, `Taiwan`, `Asia`) under **Other Regions**.
  - Merged `Homebrew` (`5`) and `Aftermarket` (`10`) into unified region `5` (**Aftermarket & Homebrew**) while preserving distinct `"Aftermarket"` / `"Homebrew"` version badges, and renamed `Test & Utilities` (`7`) to **Utilities**.
  - Added EF/FluentMigrator migration `251_migrate_htgdb_region_sorting` plus automatic folder merging/renaming in `DiskScanService` and `AddPlatformService` (migrating `USA` → `US`, `Europe` → `EUR`, `Japan` → `JPN`, `World` → `Other Regions`, `Homebrew`/`Aftermarket` → `Aftermarket & Homebrew`, and `Test & Utilities` → `Utilities`).
  - Paired **Betas**, **Prototypes**, **Demos**, **Samples**, and **Revisions** with their parent ROM in its geographic region (stripping chained trailing release tags in `PlatformDetailsRegion`), and kept **Magazines & Books** as its own region with monthly/numbered releases grouped under the magazine title as **`Issue ...`** versions.

### Added
- **Cancellable Running & Queued System Tasks (`CommandQueueManager`, `CommandExecutor`, `ProgressMessageContext`, Frontend Tasks)**:
  - Enabled per-command cooperative cancellation in `CommandQueueManager` and `CommandExecutor` (wired through `ProgressMessageContext.CancellationToken` into `DiskScanService`, `RefreshPlatformService`, and `DatCatalogUpdateService`), transitioning cancelled running commands cleanly to `CommandStatus.Cancelled` (`Cancelled`).
  - Added cancel actions and confirmation dialogs for both queued and running (`started`) tasks in **System → Tasks** (`QueuedTaskRow` and `ScheduledTaskRow`).
- **Migration `251` Verification Coverage (`migrate_htgdb_region_sortingFixture`)**: Added `251_migrate_htgdb_region_sortingFixture` covering `Games`, `RomFiles`, and `Platforms.Seasons` migration/merging into HTGDB region order.
- **Pipelined Concurrent Download Imports (`MaxConcurrentImports`)**:
  - Added configurable **Concurrent Imports** (`MaxConcurrentImports`, default `2`, range `1–8`) under **Settings → Download Clients** (`IConfigService`, V3/V5 API, and `DownloadClientOptions.tsx`).
  - `DownloadProcessingService` processes independent pending imports in parallel (grouping any items sharing an identical `OutputPath`), while `DiscCompressionService` serializes heavy multi-threaded `chdman`/`dolphin-tool` compression via a `SemaphoreSlim` gate so the next game extracts and verifies while the current disc compresses without CPU contention.

### Improved
- **In-Memory CHD v5 CD Track Verification, 2048-Byte MODE1 ISO Matching & Persistent Unverified CHD Cache (`ChdCdTrackReader`, `UnmanagedDiskScanner`)**:
  - Added pure-C# `ChdCdTrackReader` to parse CHD v5 `CHT2`/`CHTR`/`CHGD` CD track metadata and Huffman-compressed hunk maps (`NONE`, `SELF`, `zlib`/`cdzl`, `lzma`/`cdlz`, `zstd`/`cdzs`) with ECMA-130 P/Q ECC restoration directly in memory, eliminating `chdman extractcd` subprocess spawns and temporary disk writes for CD-ROM CHDs during library scans and imports.
  - Added simultaneous 2352→2048-byte `MODE1`/`MODE2` user-data hashing in `ChdCdTrackReader` and `UnmanagedDiskScanner.EnrichDiscSheetHashesFromTracks` so 3DO and CD-ROM `.chd`/`.bin` images verify cleanly against 2048-byte `.iso` DAT entries (including TOSEC/HTGDB demos).
  - Persisted `UnmanagedDiskScanner.UnverifiedChdCache` to `unverified_chd_cache.json` inside `AppDataFolder` (automatically invalidated by `DatCatalogUpdateService` on DAT catalog updates) so unverified CHDs are never re-extracted across container restarts.
- **Zero-Disk-Write CHD v5/v4 Header Verification, CUE Track-Slice Hashing & `-sb`/Unverified Caching (`ChdHeaderReader`, `DiscSheetHelper`, `DiscCompressionService`, `UnmanagedDiskScanner`)**:
  - Added pure-C# `ChdHeaderReader` to match CHD v5/v4 `Sha1` / `RawSha1` headers directly against verified DATs with zero `chdman` spawns or disk writes for single-track/DVD images.
  - Added `DiscSheetHelper.ResolveCueTrackSlicesPrioritizingData` + streaming `ComputeStreamSliceHashes` so multi-track `chdman extractcd` outputs (single merged `disc.bin`, e.g., under `chdman 0.264` where `-sb` is unsupported) hash exact per-track byte slices against Redump DATs (including optional pregap bounds).
  - Cached unsupported `chdman -sb` detection per process in `DiscCompressionService` and unchanged unverified `.chd` stamps (`UnverifiedChdCache` cleared on `DatCatalogUpdateService` updates) to eliminate redundant `chdman` runs and temp disk writes across refreshes.
- **Zero-Decompression `.7z` / `.rar` Header CRC32 Verification (`UnmanagedDiskScanner`)**: When `ComputeSharpCompressArchiveHashes` finds a valid DAT entry matching the archive header's CRC32 with SHA-1/MD5/SHA-256 metadata, hash verification returns immediately without decompressing the archive payload twice before import.
- **Same-Volume Atomic Staging (`RomFileMovingService`)**: Pre-move extraction, `.zip` creation, and `chdman`/`.rvz` compression now stage inside a hidden `.controllarr_stage_*` directory under the destination platform folder (when writable) with per-destination-directory locking, eliminating extra cross-volume copies after compression.

### Fixed
- **Preview Rename & Rename Preservation of ROM Variant Tags (`FileNameBuilder`)**:
  - Updated `FileNameBuilder` (`BuildFileName`, `AddEpisodeTokens`, and `ExtractVariantTagsFromFinaleType`) to preserve authentic variant/build tags stored in `Episode.FinaleType` (`Proto`, `Beta`, `Demo`, `Sample`, `Rev`, `v1.x`, `Alt`, `Disc`, `Update`, `DLC`, etc.) on both `{Version}` / `{Disc}` tokens and `{Game Title}` / `{Game Title}/{Game Title}` filenames—preventing **Preview Rename** and **Rename** from stripping tags that were kept on initial import while avoiding duplicates and leaving parent disc folders clean.
- **Internet Archive Positive Platform Gating, Non-ROM Filtering & Queue Deduplication (`PlatformCompatibilityValidator`, `InternetArchiveParser`, `InternetArchiveRequestGenerator`, `QueueSpecification`, `InternetArchive`)**:
  - Updated `InternetArchiveRequestGenerator` (`BuildPlatformLuceneClause` / `GetSearchRequests`) to omit the unscoped global `advancedsearch.php` fallback on automated single-game searches whenever a platform clause is available (including platform-name fallback clauses for niche systems like Amstrad GX4000 and Arduboy).
  - Hardened `InternetArchiveParser` and `PlatformCompatibilityValidator` to require positive platform identification (`MatchesPlatformInMultiPlatformArchive`) on all platform-scoped `advancedsearch.php` search results, reject `arcade_*` / `internetarcade` / `softwarelibrary_arcade` items for non-arcade console platforms, reject slash-prefixed web-directory titles (`/whg`, `/waternet`), and expand `IgnoredArchiveExtensions` to block scripts and web/source artifacts (`.py`, `.js`, `.sh`, etc.).
  - Updated `QueueSpecification` and the `InternetArchive` HTTP download client to reject/deduplicate releases matching an already queued, downloading, or recently completed (pending import) release `DownloadUrl`/`Guid` on the same platform so duplicate catalog rows never trigger back-to-back re-downloads of the same URL.
- **Internet Archive Loose Disc Track Filtering & Single-File Duplicate Match Import (`InternetArchiveParser`, `CompletedDownloadService`)**:
  - Updated `InternetArchiveParser.IsLooseDiscTrackFile` and `IgnoredArchiveExtensions` to skip loose optical disc tracks (`(Track NN).bin`, `Track NN.bin`), standalone disc sheets/sidecars (`.cue`, `.gdi`, `.ccd`, `.mds`, `.mdf`, `.sub`, `.sbi`, `.toc`, `.m3u`), and bare `.bin`/`.raw`/`.img`/`.pcm`/`.ape` files on disc-based platforms (`PlatformCatalogService.IsDiscBasedPlatform`) during `/metadata/<id>/files` indexing—eliminating endless download/fail/blocklist loops on multi-track Redump games while keeping complete disc images (`.chd`, `.7z`, `.zip`, `.iso`) and legitimate cartridge `.bin` ROMs (e.g., Sega Genesis).
  - Updated `CompletedDownloadService.VerifyImport` to treat a download as fully imported when every processed file succeeded (`ImportResultType.Imported`) and linked at least one game—preventing false `ImportBlocked` states when `TrackedDownload.RemoteEpisode.Episodes` contained duplicate catalog rows for a single-file release—and updated `SetStateToImportBlocked` to fall back to `StatusMessages.Title` when `Messages` is empty so block warnings never log blank reasons.
- **Neo Geo Split-Chip Zip Verification & Post-Migration `RomFiles.RelativePath` Cleanup (`UnmanagedDiskScanner`, `DiskScanService`, `MediaFileTableCleanupService`)**:
  - Updated `UnmanagedDiskScanner` (`SplitRomChipExtensionRegex` + `IsBasicArchiveHashCandidate`) so MAME/FBNeo/Neo Geo `.zip`/`.7z` sets containing split ROM chip extensions (`.p1`, `.s1`, `.m1`, `.v1`, `.c1`, `.ep1`, `.sp1`, `.rom`, etc.) or extensionless DAT-matched chip files hash and verify cleanly instead of failing `VerifiedRomHashSpecification`.
  - Updated `DiskScanService.MigrateLegacySeasonFolders` (with per-file fallback retries and path normalization) and `MediaFileTableCleanupService.Clean` (`TryRemapLegacyRegionRelativePath`) to always repair stale `RomFiles.RelativePath` rows still referencing legacy folder prefixes (`USA/`, `Europe/`, `Japan/`, etc.) whenever the canonical destination file exists on disk, preventing `MediaFileTableCleanupService` from deleting existing library records across all platforms.
- **Migration `251` Context Error & Test Suite Audit**:
  - Fixed `InvalidOperationException: The context is not set` in `251_migrate_htgdb_region_sorting` by evaluating `Schema.Table(...).Exists()` inside `MainDbUpgrade()` prior to `Execute.WithConnection`.
  - Audited the full solution test suite, purged the obsolete `NzbDrone.Automation.Test` project, 80 obsolete TV/Sonarr/video/historical-migration test files, and dead `[Ignore]` tests, and updated `ConfigServiceFixture`, `SdCardExporterServiceFixture`, `NotificationServiceFixture`, `RomParserFixture`, `StatisticsRepositoryFixture`, and `TorrentRssSettingsDetectorFixture` to match current Controllarr behavior.
- **Recursive Nested `.zip` / `.7z` / `.rar` Archive Extraction & Solid `.7z` Support**:
  - Unified archive inspection and streaming in `ArchiveRepackService` (`ForEachArchiveEntry`, `ListArchiveEntryPaths`, `NormalizeArchiveEntryPath`, `ToSafeExtractPath`) with sequential `ExtractAllEntries()` linear extraction for solid `.7z` archives and automatic `InvalidDataException` fallback from `ZipFile` to `SharpCompress` for Deflate64/LZMA/BZip2/ZIP64 `.zip` variants across `ArchiveRepackService`, `DownloadedGamesImportService`, `AddPlatformService`, `DiskScanService`, `ManualImportService`, `RomFileMovingService`, and `UnmanagedDiskScanner`.
  - Fixed `DownloadedGamesImportService.ProcessMultiGameZipArchive` failing on Windows backslash (`\`) and leading slash (`/`) archive entry paths, and avoided non-unique `_extracted` directory collisions during nested multi-game unpacks.
  - Fixed `AddPlatformService.ExtractArchiveToDirectory` and `OrganizeRomFilesIntoRegions` skipping nested `.7z`/`.rar` files and multi-level nested archives beyond depth 1.
  - Fixed `DiskScanService.ExtractCollectionArchives` skipping `.7z`/`.rar` collection archives, skipping `.zip` archives whose sole content was a nested archive, and failing to extract nested `.7z` archives beyond depth 1.
  - Fixed `ManualImportService` folder scanning and nested `.zip#entry` imports not unwrapping nested `.zip`/`.7z`/`.rar` archives, and updated `UnmanagedDiskScanner` hash computation to hash multi-level nested `.zip`/`.7z` archives and solid `.7z` entries linearly without throwing.

---

## 2026-11-27

### Security
- **Virtual Library Junction Command Injection Guard (`VirtualLibraryService`)**: Canonicalized paths and rejected Windows shell metacharacters (`"`, `%`, `&`, `|`, `<`, `>`, `^`, `!`, `;`, control chars) before invoking the `cmd.exe /c mklink /J` junction fallback.
- **SD Card Export Path Validation (`SdCardExportController`, `SdCardExporterService`)**: Enforced library/BIOS source-path containment and safe destination segments on `POST /api/v5/sdcardexport`, plus `Path.GetFileName` and destination bounds verification during `ExtractZipToRawRom`.
- **ROM Hack Acquisition SSRF & Path Containment (`RomHackAutomationService`)**: Validated `DownloadUrl`/`PageUrl` to permit only external `http://`/`https://` targets (blocking loopback, RFC1918, link-local, CGNAT, and IPv6 ULA/link-local addresses) and constrained `BaseRomPath` to the selected platform directory.
- **Libretro WebPlayer & Desktop Launcher Hardening (`WebPlayerPage.tsx`, `GameLauncherService`)**: Escaped script-embedded JSON and HTML attributes, sanitized `emulatorJsDataPath`, added `sandbox` restrictions on the player `<iframe>`, switched desktop RetroArch execution to `ProcessStartInfo.ArgumentList` with executable allowlisting (`retroarch*`), and gated `BuildLaunchDescriptor` `File.Exists` checks behind `IsPathWithinConfiguredLibrary`.
- **MediaCover Traversal, Tar Arg Injection, HTTP Headers, Errors & Docker (`MediaCoverController`, `BiosService`, `Startup`, `ControllarrErrorPipeline`, `AuthenticationController`, `Dockerfile`, `entrypoint.sh`)**: Blocked directory traversal in V3/V5 `MediaCoverController`, migrated `BiosService` `tar` invocation to `ArgumentList`, added `X-Content-Type-Options`/`X-Frame-Options`/`Referrer-Policy` headers, suppressed full exception stack traces in Release `ErrorModel` responses, URL-encoded failed-login `returnUrl`, tightened `/config` mode to `750`, and prevented `entrypoint.sh` from silently falling back to `UID 0` (`root`).

### Fixed
- **Duplicate-Variant Collision Protection, `.7z` Library Import, Game & Watch Verification, ScreenScraper Resilience & RSS Tag Parsing (`RomFileMovingService`, `AddPlatformService`, `MediaFileExtensions`, `PlatformCatalogService`, `DatCacheService`, `VerifiedRomHashSpecification`, `GameMediaAssetService`, `PlatformCompatibilityValidator`, `DownloadDecisionMaker`)**:
  - Added collision-free destination filename disambiguation in `RomFileMovingService.TransferFile` (using non-default edition/revision `FinaleType`, CRC32/hash tags, or source qualifiers, and disabling silent overwrite) so distinct ROM variants sharing a cleaned title never overwrite each other on disk.
  - Added SharpCompress `.7z`/`.rar` extraction (linear `ExtractAllEntries()`) and periodic extraction/organization progress logging in `AddPlatformService.ExtractArchiveToDirectory`, `CopyFolderContent`, and `OrganizeRomFilesIntoRegions`.
  - Registered `.mgw` and `.gnw` extensions in `MediaFileExtensions`, `PlatformCatalogService`, and `GameCatalogProxy`, matched platform aliases (e.g. `Handheld Electronic Game`) in `DatCacheService`, and unwrapped zipped `ROM_NAME` inner extensions in `VerifiedRomHashSpecification.IsMissingFormatHashException` so verified/HTGDB Nintendo Game & Watch packs import cleanly.
  - Guarded `GameMediaAssetService` (`ScreenScraper.fr`, `TheGamesDB`, `IGDB`) against non-JSON plain-text/HTML error replies without throwing `JsonReaderException`, registering cooldowns cleanly and cascading to fallback scrapers.
  - Prevented `DownloadDecisionMaker.IsFullSetRelease` from flagging `"Redump Source"` single-game hacks as multi-region packs, expanded `PlatformCompatibilityValidator.ResolvePlatformName` and `PlatformAliases` for `XBOXDVD`/`PSX2PSP`/`PCECD` tags, and stripped trailing language/scene tags (`iNT`, `GERMAN`, `En.Fr.Es`, `WiiWare`, `Wii-PLAY-SKiLL`) during RSS title matching.
- **Legacy Quality Purge, Profile Deduplication & Docker `chdman` Extraction (`249_purge_legacy_tv_quality_definitions`, `QualityDefinitionService`, `QualityProfileService`, `QualityProfileRankService`, `Dockerfile`)**:
  - Added database migration `249_purge_legacy_tv_quality_definitions` to purge obsolete quality rows from `QualityDefinitions` and `QualityProfileQualityRanks`, and hardened `QualityDefinitionService` (`GetAll`, `InsertMissingDefinitions`, `WithWeight`, `Execute`), `QualityProfileService`, and `QualityProfileRankService` to deterministically deduplicate multiple collapsed `Unknown` entries—fixing `ArgumentException: An item with the same key has already been added. Key: Unknown` import crashes on upgraded databases.
  - Updated Stage 3 of `Dockerfile` to locate `chdman` and `dolphin-tool` across `/usr/bin`, `/usr/games`, and `PATH` and assert `chdman` extraction, resolving `Win32Exception (2): No such file or directory` when verifying `.chd` tracks inside Docker containers.
- **Async Library Import & 404 RootFolder Fix (`AddPlatformService`, `ImportPlatformFilesCommand`, `useRootFolders`, `ImportPlatform`)**:
  - Moved incoming archive extraction, file organization, and initial catalog population off the synchronous `POST /api/v5/series/import` request thread into a background `ImportPlatformFilesCommand` executed via `IManageCommandQueue`, eliminating multi-minute HTTP timeouts and UI stalls during bulk/collection library imports.
  - Gated `useRootFolder` in `ImportPlatform.tsx` behind `Boolean(importFolderError)` with `retry: false` to stop redundant `GET /api/v5/rootFolder/{id}` 404 polling while viewing `/add/import/{id}`.
- **RSS Sync Game Identification & UI Query Deduplication (`PlatformCompatibilityValidator`, `DownloadDecisionMaker`, `queryClient`)**:
  - Narrowed `PlatformCompatibilityValidator.IsNonRomContentRelease` from `saves?` to `saves` so titles starting with the verb `"Save"` (e.g., `"Save the Furries"`) are not falsely skipped as save files.
  - Tightened `DownloadDecisionMaker.IsFullSetRelease` so single-game titles containing `"Collection"` or `"Complete"` (e.g., `"Monopoly Collection PAL WII-ZER0"`) are not misclassified as multi-region platform packs, and extended `PlatformWordsStripRegex` for manufacturer+console scene prefixes (`Sony.PS2.`, `Nintendo.DS.`, etc.).
  - Added optional `IEpisodeService` single-game title/region fallback resolution during RSS sync in `DownloadDecisionMaker` so matched console scene releases no longer fail with `"Unable to identify correct game(s) using release name"`.
  - Configured `QueryClient` default `staleTime` (5 seconds) and `refetchOnWindowFocus: false` in `frontend/src/App/queryClient.ts` to prevent burst refetching of `/settings/ui`, `/command`, and `/qualityprofile` across sibling page mounts.
- **Strict Hashless Game & Download Rejection (`DatParserService`, `DatCacheService`, `GameCatalogProxy`, `VerifiedRomHashSpecification`, `ImportDecisionMaker`, `UnmanagedDiskScanner`)**:
  - Rejected hashless/nodump games at DAT parsing (`DatParserService`), DAT caching (`DatCacheService`), and catalog population (`GameCatalogProxy.TryRegisterCrossReferencedGame`, `ParseNswdbCatalog`, `ParseGameTdbCatalog`), and removed the hashless `BuiltInGames` fallback from `GameCatalogProxy.GetSeriesInfo`.
  - Updated `VerifiedRomHashSpecification` to reject hashless downloads altogether, permitting only compressed/repacked container formats (e.g., `.chd`, `.rvz`, `.cso`, `.wbfs`, `.wux`, `.nsz`) when inner tracks were not already extracted/hashed-and-rejected and the platform DAT cache holds verified hashes for other formats while missing hashes for that container format. Full collection `.zip` archives are extracted without requiring an outer archive hash while every inner ROM file must pass hash verification (`CompletedDownloadService`, `DownloadedGamesImportService`).
  - Updated `ImportDecisionMaker` to classify unverified unmatched ROMs with `ImportRejectionReason.UnverifiedRomHash` instead of `InvalidRegionOrGame` so failed hash verification marks downloads as failed rather than stalling in `ImportBlocked`.
- **Internet Archive Downloads, Manual Import & Queue Handling (GitHub Issue #3)**:
  - Fixed `InternetArchive.Download` extension resolution to prioritize the decoded URL path extension over title/container fallbacks so `.bin` transfers are not mislabeled as `.cue`, and guarded `DiscSheetHelper` against parsing binary files containing NUL bytes or exceeding 512 KiB as text disc sheets.
  - Enabled disc and archive compression during manual import and existing-library re-import by exposing and using `RomFileMovingService.ShouldPostProcessInPlace` in `ManualImportService.Execute` and `ImportApprovedGames.ShouldOrganizeExistingRomFile`.
  - Fixed manual import completion state and staging cleanup in `ManualImportService.Execute` so completed tracked downloads transition to `Imported`, publish `DownloadCompletedEvent`, and delete temporary `*_extracted` folders instead of looping.
  - Prevented duplicate active HTTP downloads for the same game by strictly blocking duplicate queued `DownloadProtocol.Http` items in `QueueSpecification` and deduplicating identical active URLs/destination paths in `InternetArchive.Download` while keeping distinct multi-disc transfers allowed.
- **Strict Database & Hash-Only Library Population & Verification (`GameCatalogProxy`, `UnmanagedDiskScanner`, `VerifiedRomHashSpecification`)**:
  - Updated `GameCatalogProxy.GetSeriesInfo` so platforms are populated exclusively from verified DAT/SMDB databases (No-Intro, Redump, SmokeMonster SMDB, NSWDB, GameTDB, TOSEC) whenever catalog entries exist, confining hashless `BuiltInGames` strictly to an empty-catalog fallback.
  - Updated `UnmanagedDiskScanner.ResolvePlatformAndGame`, `FindMatchingEpisode`, and `VerifyAndEnrichLocalEpisode` to require a meaningful non-empty `DatEntry` hash match before assigning `IsHighConfidenceMatch` or auto-matching/updating `Episode` records (eliminating filename-only auto-matching).
  - Removed the `downloadClientItem == null` and empty-platform-cache bypasses in `VerifiedRomHashSpecification` so all ROM imports—including manual/disk imports—require a verified DAT/SMDB checksum match.
- **V5 Settings Serialization (`MediaManagementSettingsResource`, `UiSettingsResource`)**:
  - Restored `AutoDownloadRequiredBios` on `MediaManagementSettingsResource` and `ConsoleRegion` on `UiSettingsResource` (and their resource mappers) so `CollectionSettings` and `UISettings` saves are no longer silently dropped by `/api/v5/settings/*`.
- **Console Disc & Demo Filtering (`DecisionEngine`)**:
  - Removed legacy TV `RawDiskSpecification` and `NotSampleSpecification` holdovers so valid console disc `.iso` images and small ROM demos/samples are never falsely rejected as `"Raw DVD release"` or video samples.
- **Scanner & Patcher DAT Query Performance (`UnmanagedDiskScanner`, `RomPatchingService`)**:
  - Hoisted `_seriesService.GetAllSeries()` out of the per-BIOS-entry loop in `UnmanagedDiskScanner`, eliminated 4 redundant per-hash DB fallbacks after `IDatCacheService.FindBestMatch`, and consolidated `RomPatchingService` DAT hash lookup into a single `FindBestMatch` query.
- **NES Catalog Deduplication, Hack Isolation, Test Carts & Philips CD-i Magazines (`GameCatalogProxy`, `RegionHelper`)**:
  - Guarded `PairDlcWithBaseGames` with `IsNonRetailSpecialRegion` so ROM hacks with `Update` in their titles (such as `1943 - The Battle of Midway - 2011 Update (1943 Hack)`) are never re-regioned into retail USA or pruned.
  - Removed hardcoded `KnownPokemonHacks` and `KnownFranchiseHacks` title-heuristic lists from `RegionHelper` (and cleaned up leftover `season` test naming) so ROM hack classification relies strictly on DAT/SMDB database metadata, explicit hack tags, and hashes.
  - Preserved SmokeMonster SMDB path context and `Test & Utilities` category recognition in the cached DAT catalog loader (`GetSeriesInfo`) so SMDB folder authority is honored consistently across live sync and cached DB loads.
  - Added distinct edition/re-release recognition (`Retro-Bit Generations`, `Switch Online`, `Classic Mini`, `Animal Crossing`, `e-Reader`, `Namcot Collection`, etc.) and broadened `VirtualConsoleTagRegex` + SMDB headered retail dedup (`ShouldMergeIdenticalRetailHeaderVariant`, `IsCatalogNoiseToken`) to eliminate doubled-up `Retail (v1.0)` NES entries (`10-Yard Fight`, `1943 - The Battle of Midway`).
  - Expanded `RegionHelper.TestOrUtilityRegex` to route cross-platform test/aging/diagnostic/adjustment cartridges and discs (`Aging Cartridge`, `Aging Program`, `Aging Ver`, `Test Cassette`, `Control Deck Tester`, `Input Diagnostics`, `Soft Checker`, `Adjustment Disc`, `SoundTest`, `Gesture Test`) into `Test & Utilities`.
  - Expanded `RegionHelper.MagazineOrBookRegex` so Philips CD-i USA periodicals, electronic comic/music books, atlases, directories, and title samplers route into `Magazines & Books`.

### Added
- **Dedicated Internet Archive Queue Section & Reordering (`InternetArchive`, `QueueService`, `QueueActionController`, `Queue.tsx`)**:
  - Replaced the unordered concurrency wait in `InternetArchive` with an ordered pending download dispatch queue (`PendingQueue` under `QueueLock`), `QueueReorderAction` (`Top`, `Up`, `Down`, `Bottom`), and `ReorderQueuedDownloads`, guaranteeing that reordered queued Internet Archive items execute in the user's chosen order and are cleanly cancelled/renumbered on removal.
  - Added `DownloadClientType`, `QueuePosition`, `CanReorder`, `isInternetArchive` queue filtering, `queuePosition` sorting, and `POST /api/v5/queue/reorder` (restricted strictly to Internet Archive downloads).
  - Updated the Activity → Queue page to render **Torrents & Usenet** above a dedicated **Internet Archive** section (hiding either section automatically when empty), with an Order (`#`) column plus per-row and bulk **Move to Top / Move Up / Move Down / Move to Bottom** controls scoped exclusively to queued Internet Archive downloads.

### Changed
- **Direct File Resolution in Internet Archive Download Client (`InternetArchive`)**:
  - Updated `InternetArchive` (`StreamDownloadToDiskAsync` and `ExecuteDownloadInternalAsync`) to resolve `/compress/{identifier}` URLs against `/metadata/{identifier}/files` (`TryExtractCompressIdentifier`, `SelectDirectDownloadFiles`), filter out IA junk/metadata/derivatives (`_meta.xml`, `_files.xml`, `_jp2.zip`, `_chocr.html.gz`, etc.), and download eligible ROM, archive, or multi-file disc sets directly from `/download/{identifier}/{file}` (updating `OutputPath` to the direct file or subfolder and falling back cleanly to `/compress/` only if metadata resolution fails).
- **De-Televisonized Rejection Reason Enums (`DownloadRejectionReason`, `ImportRejectionReason`)**:
  - Replaced legacy TV enum members in `DownloadRejectionReason` (`UnknownSeries` → `UnknownPlatform`, `UnknownEpisode` → `UnknownGame`, `MatchesAnotherSeries` → `MatchesAnotherPlatform`, `SeriesNotMonitored` → `PlatformNotMonitored`, `EpisodeNotMonitored` → `GameNotMonitored`, `WrongEpisode` → `WrongGame`, `WrongSeason` → `WrongRegion`, `WrongSeries` → `WrongPlatform`, `FullSeason` → `FullRegion`, `FullSeasonNotAired` → `FullRegionNotReleased`, `MultiSeason` → `MultiRegion`, `ExistingFileHasMoreEpisodes` → `ExistingFileHasMoreGames`, `NotSeasonPack` → `NotRegionPack`, `SplitEpisode` → `SplitGame`) and removed unused `UnknownRuntime` and `BeforeAirDate`.
  - Removed legacy TV compatibility aliases from `ImportRejectionReason`, leaving only canonical gaming rejection reasons (`UnknownPlatform`, `PlatformFolder`, `PartialRegion`, `RegionExtra`, `InvalidRegionOrGame`, `NoGames`, `MissingAbsoluteGameNumber`, `GameAlreadyImported`, `FullRegion`, `GameUnexpected`, `GameNotFoundInRelease`, `ExistingFileHasMoreGames`, `SplitGame`, `MultiRegion`).
- **ROM Dump-Verification Tiers Replacing TV/Video Qualities (`Quality`, `QualitySource`, `QualityFinder`, `QualityParser`, `QualityProfileService`, Frontend)**:
  - Removed all 21 legacy TV/video qualities (`SDTV`, `HDTV-720p`, `WEBDL-1080p`, `Bluray-2160p`, etc.) and video/audio codec/resolution regexes from `Quality`, `QualitySource`, `QualityFinder`, `QualityParser`, and `frontend/src/Quality/Quality.ts`, leaving exclusively the 7 ROM dump-verification tiers (`Unknown`, `BetaProto`, `TranslationPatch`, `UnverifiedRaw`, `VerifiedGoodDump`, `NoIntroVerified`, `VerifiedRedump`) with startup cleanup of removed IDs from existing profiles.
  - Updated `ParseModalContent.tsx` placeholder to use a ROM filename (`Super Mario World (USA) [!].sfc`) instead of a TV release name.

- **User-Facing Video Terminology Cleanup (`en.json`)**:
  - Updated remaining video references in `en.json` (`AnalyseVideoFiles`, `InteractiveImportNoFilesFound`, and `QualityProfilesSectionDescription`) to ROM and ROM dump verification terminology.

### Removed
- **Unsupported Commercial Compilation & Plug-and-Play Re-Release Tracking (`GameCatalogProxy`, `DatParserService`, `DatCacheService`, `RefreshGameService`, `250_remove_excluded_rerelease_editions`)**:
  - Excluded `Retro-Bit Generations`, `Pixel Heart` (`PixelHeart`), `Evercade`, `Capcom Town`, `Namco Museum Archives` (Vol 1/2), `Namcot Collection`, and similar modern compilation/anthology re-release edition tags from catalog normalization, DAT/SMDB parsing and caching, and platform refresh filtering—while keeping standalone compilation titles (e.g., *Sonic Mega Collection*, *Collection of Mana*), `(Retro-Bit)`, and unrelated titles intact—and added migration `250_remove_excluded_rerelease_editions` to purge existing `DatEntries` and unowned `Games` rows for those editions.
- **Obsolete TV/Anime/Video-Quality Parser Test Fixtures**:
  - Removed `AbsoluteGameNumberParserFixture.cs`, `BracketedHashParserFixture.cs`, `DailyGameParserFixture.cs`, `ExtendedQualityParserRegex.cs`, `HashedReleaseFixture.cs`, `IsPossibleSpecialGameFixture.cs`, `MiniPlatformGameParserFixture.cs`, `MultiGameParserFixture.cs`, `PathParserFixture.cs`, `RegionParserFixture.cs`, `RegionTitleParserFixture.cs`, `SingleGameParserFixture.cs`, `SubGroupParserFixture.cs`, `UnicodeReleaseParserFixture.cs`, `117_add_webrip_qualites_in_profileFixture.cs`, and `215_add_blurary576p_quality_in_profiles_with_grouped_blurary480pFixture.cs`, and converted `UrlFixture`, `QualityParserFixture`, `ReleaseRevisionParserFixture`, `SceneCheckerFixture`, `LanguageParserFixture`, `ReleaseGroupParserFixture`, `ParserFixture`, `PlatformTitleInfoFixture`, `NormalizeGameTitleFixture`, `CrapParserFixture`, `ReleaseComparerFixture`, and affected quality/organizer test fixtures to ROM-focused test cases.

### Fixed
- **Deep Nested Archive Extraction & Unverified DAT Hash Failure Handling (`DownloadedGamesImportService`, `ManualImportService`, `CompletedDownloadService`, `RejectedImportService`, `FailedDownloadService`, `VerifiedRomHashSpecification`)**:
  - Updated `DownloadedGamesImportService` (`ShouldExtractRejectedArchive`) to extract rejected archives at `archiveDepth == 0` as well as deeper levels rather than skipping extraction when `HasNestedArchiveEntries` returns false, and tracked only files with produced decisions in `handledPaths` so remaining archives are picked up recursively.
  - Updated `ManualImportService.GetMediaFiles` (`TryExtractNestedArchiveForManualImport`) to recursively extract nested archives (`.zip`, `.rar`, `.7z`, `.tar.gz`, `.tar.bz2`) into `<archive>_extracted` when scanning a download file containing nested compressed archives or non-`.zip`/`.7z` formats.
  - Updated `VerifiedRomHashSpecification`, `RejectedImportService`, `CompletedDownloadService`, and `FailedDownloadService` so `ImportRejectionReason.UnverifiedRomHash` is consistently treated as a failed download (even when paired with other rejections or across multi-file releases where no ROMs imported) with failure reasons preserved in History rather than held in the Activity Queue.
- **Internet Archive Mid-Download Removal Guard (`InternetArchive`)**:
  - Guarded `InternetArchive.StreamDownloadToDiskAsync` against downloads removed from `TrackedItems` while streaming and verified the `.ia.part` temporary file exists before calling `MoveFile`.
- **Recursive Nested Archive Extraction & Internet Archive Junk Filtering (`ArchiveRepackService`, `DownloadedGamesImportService`)**:
  - Updated `ArchiveRepackService.HasValidRomEntries` to inspect nested `.zip` archives (up to depth 4) while skipping Internet Archive OCR/manual/metadata derivatives (`*_jp2.zip`, `*_chocr.*`, `*_hocr_*`, `*_scandata.*`, `*_meta.*`, `*.html.gz`, `*.json.gz`, `*.txt.gz`, etc.) via `ArchiveRepackService.IsNonRomArchiveJunkFile`, and ensured `IsMultiGameArchive` ignores those derivatives as well.
  - Updated `DownloadedGamesImportService` (`MaxArchiveExtractionDepth = 5`) to extract rejected nested archives to evaluate inner compressed ROMs recursively, ignore IA derivative junk files, skip parsing temporary `_extract_*` folder names as release/date titles, and clean up temporary `_extracted` directories reliably.
- **Stop Infinite Download Re-Extraction Loop (`TrackedDownload`, `CompletedDownloadService`)**:
  - Added `TrackedDownload.LastImportAttempt` and a 5-minute cooldown in `CompletedDownloadService.Check` before retrying `ImportBlocked` downloads so failed imports do not re-extract every 5 seconds while still immediately transitioning to `Ignored` if removed from disk.
- **Multi-File Disc Format Imports (`DiscSheetHelper`, `DiskScanService`, `UnmanagedDiskScanner`, `ManualImportService`, `InteractiveImportModalContent`)**:
  - Added `.mds`/`.mdf` support and `DiscSheetHelper.FindCompanionTrackFiles` to group multi-file disc sets (`.cue`/`.gdi`/`.ccd`/`.mds` and companion `.bin`/`.img`/`.iso`/`.raw`/`.wav`/`.sub`/`.mdf`) cleanly across disk scanning, unmanaged scanning, and manual/interactive import (`ManualImportService` and `InteractiveImportModalContent.tsx` now allow selecting `.bin` + `.cue` sets together without triggering duplicate-game errors and extract companion disc tracks from `.zip#` entries).
- **Internet Archive TV Bleed, Retro Computer Rejection & Title Matching (`PlatformCompatibilityValidator`, `DownloadDecisionMaker`)**:
  - Rejected `(tv series)` / `(tv show)` releases in `IsTvOrVideoRelease` and non-console retro home computers such as `(Atari ST)`, `(Amiga)` (while preserving `Amiga CD32`), and `(Commodore 64)` in `IsPcOrNonConsoleRelease`.
  - Updated `DownloadDecisionMaker` to strip dash-separated platform/region/release suffixes (e.g., `- Philips CD-i - USA`, `- Philips CDi - USA Release`) when matching game titles and to attribute platform-matched failures to `UnknownEpisode` rather than `UnknownSeries`.

## 2026-11-25

### Added
- **Expanded Libretro Web Player Support (`GameLauncherService`, `LibretroSettings`)**:
  - Enabled in-browser EmulatorJS WebAssembly (`stable` v4.2.3) play for **NEC PC-FX** (`pcfx` / `mednafen_pcfx`), **Philips CD-i** (`same_cdi`), and **Commodore Amiga CD32** (`amiga` / `puae`), plus automatic BIOS detection/streaming for `pcfx.rom`, `cdimono1.zip`/`cdimono2.zip`/`cdibios.zip`, and automatic ZIP bundling of dual Amiga CD32 Kickstart ROMs (`kick40060.CD32` + `kick40060.CD32.ext` into `amiga_cd32_bios.zip`), multi-file disc ZIP preservation for all three cores, and `.a52`/`.col` extension inference.
- **`Docker (Develop)` Container Publishing Workflow (`.github/workflows/docker-develop.yml`)**:
  - Added a dedicated GitHub Actions workflow on `develop` (and `workflow_dispatch`) that builds and pushes the multi-architecture `ghcr.io/12thirtyfour/controllarr:develop` (and `develop-<sha>`) image for `linux/amd64` and `linux/arm64` without cutting a full release.
- **Patch-First ROM Hack Search, Auto-Patching & Library Import Pipeline (`RomHackAutomationService`, `RomPatchingService`, `GameSearchService`, `RegionSearchService`, `PlatformSearchService`)**:
  - Upgraded `RomHackAutomationService` to resolve direct `.bps` / `.ips` / `.xdelta` / `.zip` / `.7z` patch downloads and extract base-ROM metadata (`BaseGameTitle`, `BaseRomCrc32`, `BaseRomMd5`, `BaseRomSha1`, `PlatformHint`) from Romhack Plaza detail pages, Internet Archive `/metadata/{id}` item file manifests, and GitHub Releases assets, strictly ranking `.bps` patches above `.ips` and rejecting HTML webpage downloads.
  - Added `TryAcquirePatchForGame` and integrated it into `GameSearchService`, `RegionSearchService`, and `PlatformSearchService` so searches targeting `ROM Hacks` (`SeasonNumber == 6`) or `Translations` (`SeasonNumber == 9`) first search for, download, and apply the `.bps`/`.ips` patch onto the matching verified retail base ROM and import the result directly into `ROM Hacks` or `Translations` (linked to `TargetEpisodeId`), automatically queueing a retail search via `IDatCacheService` / `BaseGameTitle` when the base ROM is missing, and falling back to standard indexers if no patch is available.
  - Extended `RomPatchingService` archive extraction to support `.7z`/`.rar` alongside `.zip` (preferring `.bps` > `.ips` > `.xdelta`), added `ExpectedBaseRomCrc32`/`Md5`/`Sha1` and `BaseGameTitleHint` base-ROM matching for `.ips`/`.xdelta` patches without relaxing cross-platform or disc-format safety guards, and added `TargetEpisodeId` episode-file linking.
- **Console Hardware Imagery for All 36 Added Platforms (`frontend/public/Content/Images/Consoles/*.png`, `THIRD_PARTY_NOTICES.md`)**:
  - Sourced, background-removed (with anti-aliased alpha matting and edge color-decontamination to `512x512` RGBA transparent PNGs), and visually QA'd authentic hardware photographs for all 36 added platforms (`neogeocd`, `supergrafx`, `ws`, `ngp`, `sg1000`, `cd32`, `gameandwatch`, `arcadia2001`, `scv`, `cassettevision`, `loopy`, `pv1000`, `superacan`, `vc4000`, `studio2`, `gx4000`, `creativision`, `supervision`, `gamecom`, `arduboy`, `gp32`, `pico`, `gamemaster`, `leapster`, `ereader`, `adventurevision`, `videopacplus`, `vsmile`, `zeebo`, `beena`, `picno`, `pocketchallengev2`, `sufamiturbo`, plus digital storefront entries `xbox360digital`, `ps3psn`, `psppsn`), primarily sourced from Evan-Amos / Wikimedia Commons and archival hardware repositories.

### Changed
- **CHD Per-Track Redump Hash Verification (`DiscCompressionService`, `DiscSheetHelper`, `UnmanagedDiskScanner`, `DownloadedGamesImportService`)**:
  - Added `IDiscCompressionService.ExtractChdTracksForVerification` (`chdman extractcd -sb` with non-split fallback) and `DiscSheetHelper.ResolveTrackFilesPrioritizingData` (sorting `MODE1`/`MODE2` data tracks ahead of shared `AUDIO` warning tracks) so `.chd` disc images (such as NEC TurboGrafx-CD / PC Engine CD) are verified against Redump per-track CRC32/MD5/SHA-1 DAT entries during disk scanning and download import, with automatic temporary extraction cleanup.
- **Verification Database Hash Deduplication & Strict Update/DLC Coupling (`GameCatalogProxy`, `PlatformDetailsRegion`)**:
  - Added hash-indexed cross-reference lookup (`entriesByHash`) across built-in, online-synced, and cached DAT entries in `GameCatalogProxy.GetSeriesInfo` so any entries sharing a checksum/hash are merged into a single canonical game entry instead of duplicating across databases, and enabled `rejectSecondaryTracks: true` when ingesting cached DAT entries so multi-track optical discs do not create duplicate entries.
  - Updated `GameCatalogProxy.PairDlcWithBaseGames` to support both `" - "` and `": "` DLC separators, preserve contained-title DLC suffixes, align paired Update/DLC entries to their base game's region when needed, and remove standalone/orphaned Updates and DLC that have no matching base game.
  - Preserved distinct DLC packs in `PlatformDetailsRegion` deduplication keys and ensured 1G1R view retains coupled DLC entries alongside Updates.
- **Dedicated `Aftermarket` Region Split & Strict `Magazines & Books` Classification (`RegionHelper`, `GameCatalogProxy`, `PlatformController`, Frontend)**:
  - Split `Aftermarket` into its own independent region (`RegionAftermarket = 10`) separate from `Homebrew` (`RegionHomebrew = 5`), wired across `RegionHelper`, `GameCatalogProxy`, `FileNameBuilder`, `AddPlatformService`, `GameMonitoredService`, `RefreshPlatformService`, `AddAllPlatformsResource`/`PlatformController` (`TrackAftermarket`), and frontend region formatting, ordering, collection defaults, and edit controls.
  - Tightened `RegionHelper.IsMagazineOrBook` / `MagazineOrBookRegex` so `Magazines & Books` strictly captures actual magazine cover discs, book companion discs, and digital magazines rather than retail encyclopedias, almanacs, lexicons, dictionaries, atlases, or interactive catalogs.
- **Split Translations into Dedicated Region (`RegionTranslations = 9`) Across All Platforms (`RegionHelper`, `GameCatalogProxy`, `ParsedRomInfo`, `PlatformController`, `RomPatchingService`, `RomHackAutomationService`, `formatRegion.ts`, `CollectionSettings.tsx`, `EditPlatformModalContent.tsx`)**:
  - Separated fan translations and localization patches out of **ROM Hacks** (`Region 6`) into a dedicated **Translations** (`Region 9`) region across all platforms, using `Translations/` as its library/export folder and `TRN` as its short badge label.
  - Separated translation detection (`RegionHelper.IsTranslation`) from ROM hack detection while preserving patch-first ROM acquisition, search (`GameSearchService`, `RegionSearchService`, `PlatformSearchService`), folder naming, and per-platform / default monitoring toggles (`Track ROM Hacks` and `Track Translations`).
- **Dedicated Manual ROM Patcher Workflow (`RomPatcherPage.tsx`)**:
  - Kept `/rom-patcher` focused on manual `.ips`/`.bps`/`.xdelta` inspection and patching while automated patch-first search and patching (`RomHackAutomationService`) runs on library searches targeting ROM hacks or translations.
- **Strict BIOS, Firmware & Boot ROM Filtering and Classification (`RegionHelper`, `DatParserService`, `GameCatalogProxy`, `BiosService`)**:
  - Broadened `RegionHelper.IsBios` to detect console BIOS, firmware, boot ROM/BootROM/boot image, IPL, System Menu/Software/Card, Kickstart, Executive ROM, and known console BIOS filenames across platforms while preventing false positives on retail game titles (`Bioshock`, `Bionic Commando`, `Boot Camp`, `Das Boot`, `System Shock`, etc.).
  - Updated `DatParserService` to recognize XML/ClrMamePro `isbios` and `BIOS`/`Firmware`/`Boot ROM` category tags, and added hard exclusion guards in `GameCatalogProxy` (`TryRegisterCrossReferencedGame`, `BuildPlatformAndGames`, `ParseLibretroDatContent`, and `ShouldSkipSmdbPath`) so BIOS, firmware, and boot ROM entries never populate as platform games.
  - Updated `BiosService.GetCatalog` to surface DAT-discovered BIOS, firmware, and boot ROM entries (deduplicated against canonical BIOS entries by hash and filename) in the platform's **System BIOS & Firmware** section.
- **Removed Automatic Scheduled Library Refresh (`TaskManager`)**:
  - Removed the 12-hour automatic `RefreshPlatformCommand` scheduled task from `TaskManager` so library refreshes only run when triggered manually by the user (or when adding, editing, or importing a platform) or when DAT catalogs/databases are updated (`UpdateDatCatalogsCommand` via `DatCatalogUpdateService` / `DatDatabaseUpdatedEvent` via `DatDatabaseUpdatedHandler`).
  - Existing SQLite and PostgreSQL installations automatically prune the obsolete `RefreshPlatformCommand` scheduled task entry on application startup.
- **Complete 91-Platform Light & Dark Console Theme Coverage, Dynamic Switching & Theme Fixes (`themes.css`, `useTheme.ts`, `UISettings.tsx`, `useUiSettings.ts`, `PlatformDetails.tsx`, `login.html`, `logout.html`)**:
  - Added authentic hardware-inspired Dark and Light theme pairs in `themes.css` (plus dropdown options and dynamic platform slug/alias matching) for all 41 previously uncovered platforms (`wiiware`, `wiiueshop`, `dsiware`, `3dseshop`, `switcheshop`, `neogeocd`, `supergrafx`, `ws`, `ngp`, `sg1000`, `cd32`, `pico`, `beena`, `arcadia2001`, `scv`, `cassettevision`, `loopy`, `pv1000`, `superacan`, `vc4000`, `studio2`, `gx4000`, `videopacplus`, `creativision`, `vsmile`, `zeebo`, `picno`, `xbox360digital`, `ps3psn`, `psppsn`, `supervision`, `gamecom`, `adventurevision`, `gamemaster`, `gp32`, `arduboy`, `gameandwatch`, `leapster`, `pocketchallengev2`, `sufamiturbo`, `ereader`), expanding total coverage to 94 console themes (188 dark/light variants across all 91 platforms plus regional `famicom`, `superfamicom`, and `megadrive` variants).
  - Updated `resolveConsoleThemeFromSlug` and `PlatformDetails` dynamic theme matching to respect `consoleRegion` for regional hardware variants (`nes` + `JP` -> `famicom`, `snes` + `JP` -> `superfamicom`, `genesis` + `EU`/`JP` -> `megadrive`).
  - Fixed `[data-theme=xbox-dark]` missing from the Xbox dark selector rule, extended dark `[data-color-impaired]` overrides to all `[data-theme$=-dark]` themes, and updated `login.html` / `logout.html` so saved console themes apply instead of falling back to light mode.
- **Dynamic Platform Verification Summary & Attribution Cleanup (`GameCatalogProxy`, `DatCacheService`, `PlatformResource`, `PlatformController`, `MetadataAttribution`, `PlatformDetails`, `AddNewPlatformSearchResult`)**:
  - Removed the secondary larger disclaimer (`Verified via No-Intro / Redump / SMDB` and `Supported ROM & disc formats`) from the platform details header footer.
  - Added backend per-platform verification metadata (`GameCatalogProxy.GetPlatformVerificationInfo`, `DatCacheService.GetDatFilesForPlatform`) exposed via `verificationDatabases` and `verificationMethods` on V3/V5 `PlatformResource` endpoints, combining active DAT catalog sources (No-Intro, Redump, SMDB, NSWDB, GameTDB, FBNeo, TOSEC, Libretro, Custom DAT) and implemented hash/format verification methods (`CRC32`, `MD5`, `SHA-1`, `SHA-256`, `Disc Track Hashing`, `CHD Verify`, `RVZ / Disc Hashing`, `Disc Image Hashing`, `Archive Hashing`).
  - Updated `<MetadataAttribution />` to display the dynamic per-platform verification summary line linking to `/settings/metadatasource`.
- **Notification Branding, Icons, Gaming Vocabulary & Removal of TV Media Connections (`NotificationBase`, `NotificationService`, `Pushover`, `Discord`, `Slack`, `Gotify`, `Ntfy`, `MailGun`, `CustomScript`, `Webhook`, migration `248`)**:
  - Updated notification message formatting in `NotificationService`, `Discord`, `Slack`, `CustomScript`, and `Webhook` to use platform, region (`RegionHelper.GetRegionName`), and game/ROM vocabulary instead of TV season/episode (`1x04`, `Season X`, `AirDate`, `Series`, `Episode`, `Proper`, `Codecs`, `Subtitles`, `IMDb`, `Trakt`) terminology.
  - Replaced remaining `"Sonarr"` test messages, `pushover.net/apps/clone/sonarr` link, `Sonarr_*` custom script variables, and dead `wiki.servarr.com` links with Controllarr branding (`Controllarr - Test Notification`, `Controllarr_*` script variables, and Controllarr logo assets on `main`).
  - Removed TV media server and TV player connection providers (`SynologyIndexer`, `Notifiarr`, `MediaServerUpdateQueue`) and added database migration `248_remove_tv_media_notifications` to clean up legacy TV connection records (`SynologyIndexer`, `Notifiarr`, `PlexClient`, `PlexServer`, `Xbmc`, `MediaBrowser`, `Emby`, `Trakt`, `Subgen`).

### Fixed
- **Internet Archive Download Cleanup, Atomic Partial Streaming & Restart Reconciliation (`InternetArchive`, `DownloadClientBase`, `RejectedImportService`, `DownloadProcessingService`, `DownloadEventHub`)**:
  - Updated `InternetArchive` background streaming to write to a temporary `.ia.part` file, delete partial files on failure/interruption, disambiguate colliding active download filenames, persist active/completed download tracking across restarts (`internet_archive_downloads.json`), and safely reconcile leftover files/extracted folders on startup via `IDownloadHistoryService` without touching files owned by other download clients in shared folders.
  - Updated `DownloadClientBase.DeleteItemData` to clean up `.ia.part` files as well as `_extracted` and `_extract_*` temporary extraction folders even after the main archive has been moved during import, and added fallback `OutputPath` resolution in `InternetArchive.RemoveItem`.
  - Allowed `RejectedImportService` to fail hash-rejected/unsupported/archive downloads even when `RemoteEpisode.Release` metadata is unavailable, and wired `DownloadProcessingService`/`DownloadEventHub` `DownloadCanBeRemovedEvent` handling to remove `Failed` items when `RemoveFailedDownloads` is enabled.
- **Prevent False Multi-Region Rejections on Individual Archive.org ROMs (`DownloadDecisionMaker`)**:
  - Stopped `DownloadDecisionMaker.IsFullSetRelease` from inspecting `report.Origin`/`archiveId` context (such as Internet Archive `sega-cd-redump`), which previously caused single-game releases like `After Burner III (USA).7z` to be misclassified as full-set multi-region packs and permanently rejected by `MultiRegionSpecification`.
  - Allowed single-game releases containing `"Collection"` or `"Complete"` in retail game titles with explicit parenthetical region tags (e.g., `Sonic Mega Collection (USA).iso`) to match normally instead of being treated as full-set archives.
- **Stop Background Search Loops Cleanly on Shutdown / Container Disposal (`PlatformSearchService`, `RegionSearchService`, `GameSearchService`, `SearchShutdownHelper`)**:
  - Handled `ApplicationShutdownRequested` and container/object disposal exceptions in `PlatformSearchService`, `RegionSearchService`, and `GameSearchService` so long-running bulk/platform searches terminate cleanly instead of iterating across thousands of remaining games throwing `DryIoc.ContainerException: Container is disposed`.
- **Prevent Unrelated HTML & Book Scan Downloads in Patch Automation (`RomHackAutomationService`)**:
  - Filtered out Romhack Plaza non-hack navigation/news paths (`/news/`, `/database`, `/queue`, top-level pages), enforced relevance thresholds on candidate pages/files/GitHub repos, excluded Internet Archive book scans (`isbn_*`, `cia-readingroom*`, `_jp2.zip`, `-mediatype:texts`), and skipped `_httpClient.DownloadFile` when no direct patch link resolves on a detail page.
- **Download Verification Episode Fabrication, Tracked Download Caching, and Raw `.iso` CHD Compression (`UnmanagedDiskScanner`, `TrackedDownloadService`, `DiscCompressionService`)**:
  - Updated `UnmanagedDiskScanner.VerifyAndEnrichLocalEpisode` (with `allowCreateEpisode: false` and `ManualImportItem.IsDatHashVerified`) so unverified download files no longer fabricate standalone `Episode` entries (such as `ROBINSONS_REQUEIM`) or falsely mark unverified files as `RomHashVerified = true`, preserving grabbed episode bindings (`Robinson's Requiem`) for proper renaming and DAT hash-gating while normalizing underscores when matching titles.
  - Updated `TrackedDownloadService.TrackDownload` to reuse already-resolved `Downloading` tracked downloads when title and download history state remain unchanged, and improved `LogItemChange` and history fallback series title population to display the matched platform and game title cleanly instead of `[Unknown Game]`.
  - Updated `DiscCompressionService.CompressDisc` to capture and log `chdman` stdout/stderr on failure and automatically retry raw CD `.iso` compression via a temporary `.cue` sheet (`MODE1/2048` / `MODE1/2352`) before CHD verification and temp cleanup.
- **TurboGrafx-CD (`tgcd`) Alias Detection & Incompatible Folder Path Lock-In (`PlatformCatalogService`, `PlatformCompatibilityValidator`, `UnmanagedDiskScanner`)**:
  - Expanded `PlatformAliases["tgcd"]` and the `tgcd` regex in `PlatformCompatibilityValidator` to recognize `TG16 CD`, `TG16-CD`, `TGFX16-CD`, `TurboGrafx-16 CD`, `PCE CD`, and `PC Engine Super CD-ROM2` without bleeding into `tg16`.
  - Cleared path-clue platform resolution in `UnmanagedDiskScanner.ResolvePlatformAndGame` when an unverified file's format is incompatible with the inferred platform (e.g., `.chd` placed inside a `TG16` folder), allowing manual import for the selected disc platform.
- **Full Addon & Digital-Storefront Platform Independence (`UnmanagedDiskScanner`, `PlatformCompatibilityValidator`, `PlatformCatalogService`, `DatCacheService`, `PlatformService`)**:
  - Replaced substring `StartsWith(p.Path)` path matching in `UnmanagedDiskScanner.FindPlatformBySlugOrTitle` with exact/parent boundary checks (`PathEquals` / `IsParentPath`) sorted longest-path-first so addon paths (e.g., `Atari Jaguar CD`, `Nintendo 64DD`) never resolve to their shorter parent platform folder (`Atari Jaguar`, `Nintendo 64`).
  - Replaced substring BIOS platform lookup in `UnmanagedDiskScanner.ProcessBiosFile` with exact normalized slug equality.
  - Decoupled all addon and digital-storefront platforms in `PlatformCompatibilityValidator.IsPlatformMatch` (`tgcd`, `pcecd`, `satellaview`, `fds`, `64dd`, `wiiware`, `wiiueshop`, `dsiware`, `3dseshop`, `switcheshop`, `xbox360digital`, `ps3psn`, `psppsn`), added `PlatformAliases` key lookup before substring fallback in `NormalizePlatformSlug`, and added hyphen-tolerant `TurboGrafx-CD`/`Sega CD`/`jagcd` detection patterns.
  - Removed cross-platform ROM extension overlap in `PlatformCatalogService.ExclusiveExtensionsByPlatform` (`nes`/`.fds`, `snes`/`.bs`+`.st`, `sufamiturbo`/`.sfc`+`.smc`, `n64`/`.ndd`, `ereader`/`.gba`) and added compact slug aliases in `PlatformAliases` (`jaguarcd`, `atarijaguarcd`, `jagcd`, `n64dd`, `nintendo64dd`, etc.).
  - Added missing DAT filename collision guards in `DatCacheService.HasPlatformSubstringCollision` (`jaguar` vs `jaguarcd`, `n64` vs `64dd`, `genesis` vs `32x`/`segacd`, `ws` vs `pocket challenge`) and guarded `PlatformService.FindByTitleInexact` with `DetectPlatforms` matching so addon releases never bind to parent platforms.

---
- **Concurrent Disk Scan & `gamelist.xml` Lock Storm Prevention (`DiskScanService`, `GameMediaAssetService`)**:
  - Added per-platform active-scan tracking (`ActiveScans`) in `DiskScanService.Scan` so concurrent `RescanPlatformCommand` or scan triggers for the same platform skip duplicate in-flight scans cleanly.
  - Added per-path write synchronization (`GamelistWriteLocks`) and `.tmp` atomic file replacement in `GameMediaAssetService.GeneratePlatformGamelistXml`, and skipped per-file `gamelist.xml` regeneration in `Handle(RomFileDeletedEvent)` when `Reason` is `MissingFromDisk` or `NoLinkedEpisodes` (deferring to the single `PlatformScannedEvent` rewrite once cleanup finishes).
- **Strict Search Filtering for Sequels, Wrong Regions, TV Rips, Save Files, Betas & Hacks (`DownloadDecisionMaker`, `PlatformCompatibilityValidator`, `RomParser`)**:
  - Added `PlatformCompatibilityValidator.IsNonRomContentRelease` (rejecting save files, `.sav`/`.srm`/`.dsv`/memory cards, cheats, guides, and box art) and expanded `IsTvOrVideoRelease` to catch TV/cartoon rips (`TVRips`, `Cartoon Network`, etc.).
  - Expanded `RomParser` beta/proto detection (`Prototypes`, `Demo`, `Shareware`, `Kiosk`, unparenthesized `Beta`/`Proto`) so pre-release dumps consistently classify as `Quality.BetaProto`.
  - Removed loose `StartsWith` prefix matching from `DownloadDecisionMaker.SearchEpisodeTitleLookup` (stopping sequels like `Pokemon White Version 2` from matching `Pokemon - White Version`), normalized trailing articles (`NormalizeTitleArticle`) and benign release tokens in `CleanRomTitleForComparison`, and rejected mismatched explicit regions (`EUR`, `EU-NL`, `PT-BR`), hacks/translations (`Kaizo`, `Fan Translated`, `Anti-Piracy Patch`), and unrequested betas/protos/demos on retail single-game searches.
- **Inverted Gaming Quality Weight Ordering (`Quality`, `QualityProfileService`)**:
  - Corrected `Quality.DefaultQualityDefinitions` weights so verified retail dumps strictly outrank pre-releases and patches (`BetaProto=100` < `TranslationPatch=101` < `UnverifiedRaw=102` < `VerifiedGoodDump=103` < `NoIntroVerified=104` < `VerifiedRedump=105`), and auto-reordered legacy inverted quality slots on startup in `QualityProfileService.Handle(ApplicationStartedEvent)` while preserving each item's `Allowed` setting.
- **Legacy TV Episode Regex Mis-Parsing & Import Specification Removal (`Parser`, `ImportDecisionMaker`)**:
  - Short-circuited `Parser.ParsePath` on known ROM extensions so paths like `/roms/Nintendo/Nintendo 64/USA/WWF No Mercy.zip` are never parsed as episode numbers, removed `103/113` and `1103/1113` numeric TV fallback regexes, and required explicit `[SubGroup]` tags on bare absolute-episode fallbacks.
  - Deleted obsolete TV/video import specifications (`HasAudioTrackSpecification`, `AbsoluteGameNumberSpecification`, `NotSampleSpecification`) and skipped sample checks for ROM extensions in `ImportDecisionMaker.GetNonSampleVideoFileCount`.
- **Decision Specification Priority Short-Circuiting (`SpecificationPriority`, `DownloadDecisionMaker`)**:
  - Ordered `SpecificationPriority` tiers (`Parsing=0` < `Default=1` < `Database=2` < `Disk=3`) and placed `PlatformPackOnlySpecification`, `MultiRegionSpecification`, `SingleGameSearchMatchSpecification`, and `RegionMatchSpecification` in `Parsing` ahead of `UpgradeDiskSpecification`/`UpgradeAllowedSpecification` in `Database`, avoiding full-catalog DB comparisons on already-rejected collection packs.
- **Indexer Query Deduplication & Frontend SignalR Debounce (`NewznabRequestGenerator`, `InternetArchiveRequestGenerator`, `pagePopulator.ts`, `SignalRListener.tsx`)**:
  - Stripped colons and search-hostile punctuation upfront in `NewznabRequestGenerator.CleanGameTitleForSearch` and `InternetArchiveRequestGenerator.CleanGameTitleForSearch` so titles like `Pokemon: Diamond Version` issue one clean query instead of duplicate punctuated + unpunctuated requests, and placed Internet Archive single-game platform/global fallbacks into progressive tiers that short-circuit once earlier tiers return results.
  - Debounced `repopulatePage` (`pagePopulator.ts`) and SignalR `queryClient.invalidateQueries` bursts (`SignalRListener.tsx`) by 250ms to eliminate API refetch storms during bulk library operations.
- **Completionist Latest-Version Primary Display & Semantic Version Ranking (`PlatformDetailsRegion.tsx`, `GameCatalogProxy.cs`)** *(Closes #1)*:
  - Fixed Completionist mode displaying older versions or demos above newer retail releases by switching collapsed primary-row selection from `fallbackPool[fallbackPool.length - 1]` to `fallbackPool[0]` and always ordering Completionist groups latest retail version first with trailing/older revisions and pre-releases (`Demo`, `Beta`, `Proto`, `Sample`) nested underneath.
  - Replaced binary `getVersionRank` (`0` vs `1`) in `PlatformDetailsRegion.tsx` and updated `GameCatalogProxy.GetRevisionSortOrder` so semantic versions rank accurately (`v2` > `v1.1` > `Rev 1` / `Rev A` > `Retail (v1.0)` > `Demo`/`Beta`/`Proto`), and ensured demos/betas/protos in `title` or parenthesized `overview` tags are always placed after retail builds.
- **Game Boy Catalog Separation, TOSEC Filtering, SMDB Routing & Non-Duplicated Hack Versioning (`GameCatalogProxy`, `RegionHelper`)**:
  - Removed `(SGB Enhanced)` / `[SGB Enhanced]` from `RegionHelper.RomHackTokens` so 422 official Super Game Boy-enhanced Game Boy retail titles populate in their regional retail tabs (`USA`/`World`/`Europe`/`Japan`) instead of `ROM Hacks` (`SGB Enhanced • ROM Hack`).
  - Prevented ROM hacks sharing a base title from suppressing retail releases in `TryRegisterCrossReferencedGame`, skipped `TOSEC` when authoritative `No-Intro` / `Redump` feeds are present, filtered `[b]`/`[o]`/`[u]` bad/over/under dumps in `IsValidGameTitle`, and classified `[tr ...]`, `[t]`, `[h]`, `[f]`, `[p]`, unbracketed `T+Eng`, and `(english translation)` tags accurately in `RegionHelper`.
  - Updated `GetSmokeMonsterSmdbUrl("gb")` to use `Game Boy SMDB.txt` (instead of the playlist-only `EverDrive GB SMDB.txt`) while excluding `.gbc` / `GBC Only` / `Black Carts` entries from monochrome Game Boy (`ShouldSkipSmdbPathForPlatform`), and updated `ExtractRevisionTag` / `DisambiguateCollidingEntries` to preserve clean descriptive hack/translation tags without doubling `"Hack • Hack"` or appending noise tokens like `[!]`/`[S]`.
- **Faster Docker & TrueNAS SCALE Startup / Image Size Reduction (`Dockerfile`, `docker/entrypoint.sh`)**:
  - Removed unconditional per-boot recursive `chown -R` on `/app` (eliminating ~150+ MB OverlayFS copy-up on every container restart) and replaced recursive `/config` `chown -R` with fast writability checks plus bounded mismatch-only fallback (`-maxdepth 2`) for ZFS/NFSv4 ACL datasets.
  - Added a dedicated `tools-extract` stage in `Dockerfile` to extract only headless `chdman`/`dolphin-tool` binaries and their non-base shared libraries instead of shipping full GUI `dolphin-emu`/X11/Qt/Mesa/LLVM and redundant `libicu-dev` packages, pre-set executable bits in build stages to remove duplicate `/app/bin` layer bloat, and configured `HEALTHCHECK --start-interval=2s` on `127.0.0.1:7050/ping` so Docker/TrueNAS SCALE detects readiness within seconds.
- **Clean Studio Console Hardware Art Replacement (`gp32.png`, `gamemaster.png`, `picno.png`, `vsmile.png`)**:
  - Replaced the console hardware transparent PNG assets for GamePark GP32, Hartung Game Master, Konami Picno, and VTech V.Smile with newly rendered, anti-aliased and color-decontaminated `512x512` RGBA PNGs to eliminate jagged edges and background halos.
- **Prevent Synthetic `Platform <id>` & Unrecognized DAT Game Misclassification (`GameCatalogProxy`, `ImportPlatformSelectPlatform`)**:
  - Removed the catch-all `CreateFallbackPlatformEntry` synthesis for unrecognized catalog IDs in `GameCatalogProxy.GetSeriesInfo` and `SearchForNewSeries` (`tvdb:`/`igdb:` ID lookups) so unknown or stale deterministic IDs (e.g. `821058`) throw `SeriesNotFoundException` instead of fabricating `"Platform <id>"` + `"Platform <id> Launch Title"` entries, while preserving legacy integration fixture IDs.
  - Removed the `snes` fallback in `GameCatalogProxy.ConvertDatEntryToGameCatalogEntry` so DAT/SMDB entries for unsupported systems (such as `Jupiter Ace Games`) are ignored during search instead of being misassigned and cached under SNES.
  - Updated `ImportPlatformSelectPlatform` auto-matching to skip individual `Game` lookup results so unmapped import folders only auto-match to actual platforms.
- **ROM Patcher Cross-Platform Base-ROM Safety, Disc Container Guards & Explicit Base-ROM Selection (`RomPatchingService`, `GameMetadataSettingsController`, `RomPatcherPage`)**:
  - Removed automatic patch application on file browse in `RomPatcherPage` and added a read-only `POST /gamemetadata/patches/inspect` endpoint (`RomPatchingService.InspectPatch`) so users inspect `.ips`, `.bps`, `.xdelta`, and `.zip` patches before applying.
  - Added Target Platform selector, filtered Retail Base ROM selector, and transparent base-ROM/platform verification metadata (`PlatformTitle`, `BaseRomName`, `BaseRomCrc32`, `BaseRomVerified`) without fabricating catalog match labels.
  - Removed the unsafe single-file cross-platform fallback in `RomPatchingService.ResolveRetailBaseRom` that allowed IPS/xdelta patches without embedded checksums to patch unrelated single-ROM platforms (such as applying a GBA `.ips` patch to a 3DO `.chd` container), and added strict guards rejecting compressed disc containers (`.chd`, `.rvz`, `.cso`, `.wbfs`, `.pbp`, `.wua`, `.wux`, `.wud`) and non-cartridge disc/container formats for IPS patches.
- **SD Card Export & Virtual Library 91-Platform Synchronization (`PlatformCatalogService`, `SdCardExporterService`, `VirtualLibraryService`)**:
  - Updated `PlatformCatalogService.DefaultPlatformRawExtension` (plus `GetDefaultRawExtension`) and `SdCardExporterService.CartridgeRomExtensions` / `ChdSupportedPlatformSlugs` / `RvzSupportedPlatformSlugs` / `OpticalDiscPlatforms` to cover all 91 supported platforms using canonical slug normalization (fixing compressed disc detection and zip-to-raw extraction for `ps1`, `jaguarcd`, `cd32`, `pcfx`, `cdi`, `neogeocd`, `atari2600`, `supergrafx`, `vb`, etc.).
  - Updated `ProfilePlatformRestrictions` and device path resolution (`OnionOS`, `GarlicOS`, `ArkOS`, `AnaloguePocket`, `MiSTer`, `Batocera`, `EmulationStation`, `TwilightMenu`, `FXPakPro`, `EZFlash`, `EverDrive`) so newly added consoles (`channelf`, `cd32`, `pokemonmini`, `gameandwatch`, `gx4000`, `scv`, `pv1000`, `studio2`, `gamemaster`, `adventurevision`, `sufamiturbo`, `ereader`, `dsiware`, `vb`, etc.) and canonical slugs map accurately without falling back to raw uppercase or unmapped folders.
  - Updated `VirtualLibraryService` preset restrictions, RetroArch/Libretro resolution (`GameCatalogProxy.TryResolveBuiltInPlatform` + distinct `Nintendo - Switch (Digital)`), Batocera/ES-DE slugs, OnionOS codes, EverDrive ODE mappings, MiSTer subfolders (`ODYSSEY2/Odyssey2` vs `ODYSSEY2/VideopacPlus`), and Analogue Pocket core subfolders so all 91 platforms map with zero symlink or ancestor/descendant path collisions across all 6 presets.
- **Platform Console Background & Cover Photo Healing (`GameCatalogProxy`, `MediaCoverService`, `PlatformService`, `PlatformController`, `PlatformDetails`, `PlatformImage`)**:
  - Added canonical console image resolution (`TryResolveBuiltInPlatform`, `EnsureCanonicalPlatformImages`) and automatic startup + API healing (`PlatformService.Handle(ApplicationStartedEvent)`, V3/V5 `PlatformController`) so existing platforms with missing, external, uppercase, or legacy-slug image records always display their `/Content/Images/Consoles/{slug}.png` background and banner art, while stripping stale non-local `Fanart` entries.
  - Updated `MediaCoverService` to preserve local `/Content/Images/` paths even when `RemoteUrl` is blank (and avoid duplicate `UrlBase` prefixes), fixed frontend `urlBase` and lowercase slug fallback in `PlatformDetails` and `PlatformImage`, and refined `PlatformDetails.module.css` backdrop contrast so dark console hardware (`PS2`, `Atari 2600`, `Genesis`, `Saturn`, `Jaguar CD`, `Neo Geo CD`, etc.) remains clearly visible behind the header overlay.
- **Duplicate `1.0` / `Retail (v1.0)` Game Version Disambiguation (`GameCatalogProxy`, `PlatformDetailsRegion`)**:
  - Normalized standalone `(v1.0)` / `(v1.00)` / `(v1.0.0)` / `(Version 1.0)` tags to `Retail (v1.0)`, preserved `(Alt)` and retail edition qualifiers (e.g., `(SGB Enhanced)`, `(EDC)`, `(No EDC)`, `(Player's Choice)`) alongside revision/version tags in `GameCatalogProxy.ExtractRevisionTag`, and disambiguated distinct-hash DAT entries that collide on the same game, region, and base version (`DisambiguateCollidingEntries`).
  - Updated `PlatformDetailsRegion` to normalize base `v1.0` strings, extract `Disc`/`Disk`/`Side` labels from titles, sort `Retail (v1.0)` before revisions/alts, and disambiguate colliding rows in expanded multi-version groups instead of displaying duplicate `Retail (v1.0)` labels.
- **Removed Leftover Platform Continuing/Ended Status Indicators (`PlatformStatusCell`, `PlatformDetails`, `PlatformIndexOverview`, `PlatformIndexPoster`, `PlatformIndexPosterOptionsModalContent`, `AddNewPlatformSearchResult`, `PlatformIndexFooter`, `usePlatform`, `getProgressBarKind`, `PlatformIndexSortMenu`, `platformOptionsStore`)**:
  - Removed continuing/ended/upcoming status icons, poster/overview pills, search chips, poster status options, filter presets, and footer counts while preserving the platform Monitored toggle and column.
- **Automatic Archive Extraction on Import (`DownloadedGamesImportService`, `RejectedImportService`, `CompletedDownloadService`)**:
  - Automatically extracts downloaded archive files (`.rar`, multi-part `.part1.rar`/`.r00`, `.tar`, `.tar.gz`, `.tgz`, `.tar.bz2`, `.tbz2`, `.tb2`, `.gz`, `.bz2`, and any unhandled `.zip`/`.7z`) during folder and single-file import using Zip-Slip path guards and junk filtering, validating and importing extracted ROMs without blocking on `"Found archive file, might need to be extracted"`.
  - Cleans up source archive volumes after a verified `Move` import while preserving source archives on `Copy` or partial rejections, and cleans up temporary extraction folders automatically.
  - Marked `ImportRejectionReason.ArchiveFile` (and multi-file all-rejected downloads consisting of auto-fail reasons) as an automatic download failure in `RejectedImportService` and `CompletedDownloadService` so unreadable or non-ROM archives fail cleanly and search moves on without awaiting manual user interaction.
- **Atari Jaguar CD Web Player & Launcher Routing (`GameLauncherService`, `WebPlayerPage`, `LibretroSettings`)**:
  - Separated Atari Jaguar CD (`Atari Jaguar CD` / `jaguarcd`) from the cartridge-only `virtualjaguar` WebAssembly definition in `GameLauncherService` so Jaguar CD games are no longer loaded into EmulatorJS's cartridge-only `jaguar` WASM core and instead surface `WebAssemblyUnsupportedReason` guiding users to Desktop RetroArch (`virtualjaguar` v3+) or standalone BigPEmu (`.cue`/`.bin`, `.cdi`, or multi-session `.chd`).
  - Added Jaguar CD `jagcd.rom` / `[BIOS] Atari Jaguar CD (World).j64` BIOS resolution, preserved multi-file `.cue`/`.bin` `.zip` archives for `jaguarcd`, forwarded launch query parameters in `WebPlayerPage` desktop launches, and exposed `Atari Jaguar CD` as Desktop Only in `LibretroSettings`.
- **Full-Catalog Web Player & Launcher Platform Audit (`GameLauncherService`, `LibretroSettings`)**:
  - Split `Neo Geo CD` (`neocd`, Desktop Only) from cartridge/arcade `Neo Geo` (`fbneo` / `arcade`) with `neocd_z.rom` BIOS resolution, and split `Nintendo 64DD` (`parallel_n64`, WASM-supported with `.ndd` + `64DD_IPL.bin`) from `Nintendo 64` (`mupen64plus_next`).
  - Fixed `Game Boy Color` (`gb` instead of nonexistent EmulatorJS `gbc` key), marked `PSP` / `psppsn` and `Nintendo 3DS` as Desktop Only (`ppsspp`/`azahar` require `SharedArrayBuffer` COOP/COEP headers), added `SG-1000` (`genesis_plus_gx`), `SuperGrafx`, `Pocket Challenge V2`, `Sufami Turbo`, and explicit desktop-only definitions for `Sega Pico`, `PlayStation 3`, `PlayStation Vita`, `Wii U`, `Switch`, `Xbox`, `Xbox 360`, `GP32`, and `Amiga CD32`.
  - Fixed `MatchPlatformDef` to select the longest matching alias (preventing `"PlayStation"`, `"Neo Geo"`, `"Game Boy"`, and `"Wii"` prefixes from hijacking sibling platforms), prevented extension inference from overriding explicitly known platforms (`GP32` `.smc`, `Sega Pico` `.md`, `e-Reader` `.gba`), and added `BS-X.bin` (Satellaview) and `STBIOS.bin` (Sufami Turbo) BIOS resolution.

### Removed
- **Orphaned Files & Dead Code Cleanup**:
  - Removed 33 unreferenced frontend source/CSS files (and orphaned `.module.css.d.ts` declarations), including unused legacy shapes (`Helpers/Props/Shapes/*`), `Portal.tsx`, `Router/Switch.tsx`, `CircularProgressBar`, `DateInput`, `GameNumber`/`SceneInfo`, and superseded `Settings/Profiles/Delay` and `Settings/Profiles/Release` UI components.
  - Removed 25 unreferenced backend C# classes/exceptions/DTOs across `NzbDrone.Core`, `Controllarr.Common`, and `Controllarr.Http` (e.g., `ArchiveExtractionService`, `ExportProfile`, `FolderValidator`, unused JSON converters and download client DTOs).
  - Removed 3 entirely commented-out legacy test files (`JobRepositoryFixture.cs`, `TestJobs.cs`, `UpdateProviderStartFixture.cs`), 11 unreferenced test fixture data files (`Files/Xem/*`, `Files/Indexers/HdBits/*`, etc.), and leftover Sonarr/TV root/packaging files (`src/Sonarr.sln.DotSettings`, `schemas/torznab.xsd`, `Logo/Sonarr.svg`, `Logo/sonarr-simple.svg`, `distribution/build-package.sh`, `distribution/docker-build/*`) along with empty leftover directories.

---

## 2026-11-24

### Added
- **Expanded Console, Handheld & Add-On Catalog (+36 Verified Platforms in `GameCatalogProxy`, `PlatformCatalogService`, `PlatformCompatibilityValidator`, `DatCacheService`, `GameMediaAssetService`, `RetroAchievementsService`, `VirtualLibraryService`, `gameAchievementsHelper`)**:
  - Added 36 dedicated console, handheld, digital storefront, and hardware add-on platforms (`TvdbId` 1056–1091) backed by live, cryptographically hashed No-Intro, Redump, TOSEC, Libretro DAT, and SmokeMonster SMDB feeds:
    - **Split Sibling Hardware Platforms**: SNK Neo Geo CD (`neogeocd`), NEC PC Engine SuperGrafx (`supergrafx`), Bandai WonderSwan (`ws`), SNK Neo Geo Pocket (`ngp`).
    - **Home Video Game Consoles**: Sega SG-1000 (`sg1000`), Commodore Amiga CD32 (`cd32`), Sega Pico (`pico`), Sega Advanced Pico Beena (`beena`), Emerson Arcadia 2001 (`arcadia2001`), Epoch Super Cassette Vision (`scv`), Epoch Cassette Vision (`cassettevision`), Casio Loopy (`loopy`), Casio PV-1000 (`pv1000`), Funtech Super A'Can (`superacan`), Interton VC 4000 (`vc4000`), RCA Studio II (`studio2`), Amstrad GX4000 (`gx4000`), Philips Videopac+ G7400 (`videopacplus`), VTech CreatiVision (`creativision`), VTech V.Smile (`vsmile`), Zeebo (`zeebo`), Konami Picno (`picno`).
    - **Console Digital Storefronts**: Microsoft Xbox 360 Digital (`xbox360digital`), Sony PlayStation 3 PSN (`ps3psn`), Sony PlayStation Portable PSN (`psppsn`).
    - **Handheld Consoles**: Watara Supervision (`supervision`), Tiger Game.com (`gamecom`), Entex Adventure Vision (`adventurevision`), Hartung Game Master (`gamemaster`), GamePark GP32 (`gp32`), Arduboy (`arduboy`), Nintendo Game & Watch (`gameandwatch`), LeapFrog Leapster (`leapster`), Benesse Pocket Challenge V2 (`pocketchallengev2`).
    - **Console Add-Ons**: Bandai Sufami Turbo (`sufamiturbo`), Nintendo e-Reader (`ereader`).
  - Added sibling DAT collision exclusions in `DatCacheService`, shortest-prefix overrides in `GameCatalogProxy.InferPlatformForText`, shared extension handling and sibling disambiguation in `PlatformCompatibilityValidator`, console-only exceptions for `Commodore - CD32` and `Amstrad - GX4000` in `GameMediaAssetService`, RetroAchievements console ID mappings, and MiSTer/RetroArch/Analogue Pocket/OnionOS/Batocera/EverDrive preset folder mappings in `VirtualLibraryService`.

### Fixed
- **Newznab Rate-Limit & Capabilities Failure Propagation (`NewznabRequestGenerator`)**:
  - Restored `_capabilitiesProvider.GetCapabilities(Settings)` preflight invocation in `GetRecentRequests`, `GetSearchRequests(SingleEpisodeSearchCriteria)`, and `GetSearchRequests(SeasonSearchCriteria)` so HTTP `429` (`TooManyRequestsException`) and `Retry-After` backoff intervals propagate to `HttpIndexerBase` instead of being swallowed in page-size resolution.
- **DAT Update & Library Refresh Sequencing (`DatCatalogUpdateService`, `DatDatabaseUpdatedHandler`, `CommandQueue`, `RefreshPlatformService`, `DiskScanService`, `TaskManager`, `Scheduler`)**:
  - Prevented `RefreshPlatformCommand` and `RescanPlatformCommand` from executing while `UpdateDatCatalogsCommand` is queued or active (or during direct DAT catalog sync scopes), and ensured `UpdateDatCatalogsCommand` waits if a library refresh/scan is already running.
  - Deferred per-DAT `DatDatabaseUpdatedEvent` refreshes in `DatDatabaseUpdatedHandler` while `DatCatalogUpdateService.IsUpdating` is active, queuing a single consolidated `RefreshPlatformCommand` across updated library platforms only after all DAT catalogs and firmware updates finish syncing.
  - Prioritized `UpdateDatCatalogsCommand` ahead of `RefreshPlatformCommand` in `TaskManager` and `Scheduler` when both tasks are pending simultaneously.
- **Rename Folder Structure Cleanup (`RenameRomFileService`, `MovePlatformService`, `RenameFolderCleanupHelper`)**:
  - Moved empty-subfolder cleanup in `RenameRomFileService` after `PlatformRenamedEvent` so extra/metadata files are relocated before old folders are pruned.
  - Added `RenameFolderCleanupHelper` to recursively delete vacated old game/region/manufacturer folders (including empty directories or OS-generated junk such as `Thumbs.db`, `desktop.ini`, `.DS_Store`, `._*`, `@eaDir`, and `.@__thumb`) below the platform or root folder boundary while preserving real files, without altering configured import/download cleanup rules.
- **Security & Data-Safety Hardening (`GameLauncherService`, `ManualImportService`, `AddPlatformService`, `BiosService`, `UnmanagedDiskScanner`, `MediaFileDeletionService`, `UpgradeMediaFileService`)**:
  - Confined `GameLauncherService.OpenRomStream` to configured platform library folders and prioritized DB-owned ROM file paths when `romFileId` is provided, preventing arbitrary file reads via `romPath`.
  - Tracked successfully imported zip entries per archive in `ManualImportService.Execute` so multi-game `.zip` archives are preserved when only a subset of entries is imported or any entry fails.
  - Prevented `AddPlatformService.CleanupSourceDirectoryAfterMove` from deleting source directories that still contain files when `DeleteEmptyFolders` is enabled.
  - Made `BiosService.GetCatalog()` strictly read-only (removing file deletion and synchronous download side effects from `PopulatePlatformBiosStatus`) and required at least one non-empty expected hash in `BiosService.VerifyBios()`.
  - Removed the `.sfv` DAT-hash bypass and fallback in `UnmanagedDiskScanner.ComputeFileOrArchiveHashes` so ROM bytes are always cryptographically hashed before verification.
  - Updated `MediaFileDeletionService` and `UpgradeMediaFileService` to also recycle companion track files (`.bin`, `.raw`, `.wav`, `.img`, `.sub`, etc.) when deleting or upgrading `.cue`/`.gdi`/`.ccd` disc sheets.
- **Acquisition, Release Decisioning & Parser Accuracy (`DownloadDecisionComparer`, `DownloadDecisionMaker`, `TorrentClientBase`, `RomParser`, `InternetArchive`, `InternetArchiveIndexer`, `InternetArchiveParser`, `InternetArchiveRequestGenerator`, `PlatformCompatibilityValidator`, `FailedDownloadService`)**:
  - Fixed inverted sorting signs in `DownloadDecisionComparer.CompareCollectionStrategy` (so pinned versions, retail ROMs over pre-releases, and preferred revisions win under `OrderByDescending`) and null-guarded `CompareSize`.
  - Fixed inverted magnet fallback logic, added a 10-hop redirect limit, and added HTTP 307/308 handling in `TorrentClientBase.Download`.
  - Narrowed `RomParser.FullSetRegex` to DAT timestamps (`YYYYMMDD-HHMMSS`) instead of any parenthesized year/date or parent directory segment, and prioritized single-game matching ahead of archive/pack context in `DownloadDecisionMaker.TryParseRomRelease`.
  - Removed exception swallowing in `InternetArchiveIndexer.FetchPage`, confined S3 `Authorization` headers across redirects and threw `DownloadClientException` on auth/empty failures in `InternetArchive`, made extension matching case-insensitive and guarded invalid `mtime` values in `InternetArchiveParser`, and null-guarded `BaseUrl` in `InternetArchiveRequestGenerator`.
  - Fixed false TV/Switch/Dreamcast rejections in `PlatformCompatibilityValidator` (titles with `S1`–`S99`, `"Switch"`, or `"DC"`), and propagated `skipRedownload` and `FailedPending` state consistently in `FailedDownloadService.MarkAsFailed`.
- **Performance, Platforms, API & Frontend State Fixes (`DatCacheService`, `RefreshPlatformService`, `VirtualLibraryService`, `OtherExtraService`, `RomFileController`, `RomFileMovingService`, `GameMediaAssetService`, `UnmanagedDiskScanner`, `WebPlayerPage`, `gameAchievementsHelper`, `MetadataSettings`, `RetroAchievementsSettings`)**:
  - Replaced the unindexed `OR ... LIMIT 25` hash query in `DatCacheService.FindBestMatchWithConnection` with sequential single-column indexed lookups ordered from strongest hash (`SHA-256` -> `SHA-1` -> `MD5` -> `CRC32`) before platform tie-breaking.
  - Fixed `RefreshPlatformService` passing the pre-refresh `Series` instance to `UpdateTags`, null-guarded `series.Seasons` in `UpdateSeasons`, and moved `GetSeries` inside the `SeriesIds` loop `try` block.
  - Expanded short canonical platform slug mappings (`fds`, `segacd`, `sms`, `tg16`, `tgcd`, `neogeo`, `ps1`, etc.) across MiSTer, RetroArch, Analogue Pocket, OnionOS, Batocera, and EverDrive mappers in `VirtualLibraryService`, and fixed Windows `mklink /J` stdout/stderr redirect deadlock and timeout `ExitCode` access.
  - Fixed `OtherExtraService.ImportFiles` to apply permissions on the destination extra file path rather than the moved source path, indexed extras with `ToLookup` in `MoveFilesAfterRename`, and preserved multi-copy suffixes (`.1`, `.2`) on rename.
  - Fixed V3/V5 `RomFileController` null/empty guards, per-platform `Series` grouping on bulk delete/update operations, and per-group `Series` caching.
  - Scoped `RomFileMovingService` `.m3u` playlist generation to matching base-title multi-disc sets (naming `<BaseTitle>.m3u` and updating on subsequent discs) instead of aggregating unrelated games in flat region folders.
  - Synced `SaveMetadataSources` and `SaveMediaAssetSettings` into `metadata_scrapers.json` and added thread-safe Twitch/IGDB OAuth2 token caching in `GameMediaAssetService`.
  - Replaced randomized `string.GetHashCode()` IDs in `UnmanagedDiskScanner` with a deterministic SHA-256 positive integer helper (`ComputeStablePositiveInt32`).
  - Prevented shader reset when choosing `None (Raw Pixels)` in `WebPlayerPage`, added `urlBase` prefix, empty-library settled tracking, and O(1) `Map` lookups in `gameAchievementsHelper`, guarded `MetadataSettings` against overwriting pending edits on background refetches, and saved validated `variables` in `RetroAchievementsSettings`.
- **Dead Code Removal, Scan Optimization & Branding Cleanup (`ArchiveRepackService`, `RomFileMovingService`, `ExportEngine`, `ExtraService`, `RenameRomFileService`, `RefreshGameService`, `AddPlatformService`, `NewznabRequestGenerator`, `CompletedDownloadService`, `TorrentClientBase`)**:
  - Removed the dead no-op `ArchiveRepackService.ModernizeINesHeader` method, unused `.nes` byte-read branches and `_archiveExtractionService` field in `RomFileMovingService`, and deleted the unused `ExportEngine` stub.
  - Replaced `O(N×M)` per-file episode scans in `ExtraService.GetEpisodeFiles` and `RenameRomFileService.GetPreviews` with `ToLookup` indexing.
  - Removed unused local variables and redundant calls in `RefreshGameService`, `AddPlatformService`, and `NewznabRequestGenerator`, and updated leftover `"Sonarr"` warning/debug strings in `CompletedDownloadService` and `TorrentClientBase` to `"Controllarr"`.
- **Unified Hash Database Gathering, Uniqueness Merging & Refresh (`DatEntryHashHelper`, `DatCacheService`, `DatParserService`, `DatCatalogUpdateService`, `GameCatalogProxy`, `VerifiedRomHashSpecification`, `UnmanagedDiskScanner`)**:
  - Added `DatEntryHashHelper` and updated `DatParserService` and `DatCacheService.Insert` to normalize hashes (`SHA-256`, `SHA-1`, `MD5`, `CRC32`), self-heal pre-existing duplicates within the same platform, and merge complementary hashes/SMDB paths across No-Intro, Redump, TOSEC, SMDB, NSWDB, GameTDB, and manual imports so entries per platform remain unique.
  - Added Libretro `metadat/tosec/` and `dat/` DAT feeds plus GameTDB coverage for `gamecube`, `nds`/`dsiware`, and `ps3` in `GameCatalogProxy`, eliminated hashless GameTDB `DatEntry` inserts, enforced hash deduplication/merging across NSWDB/GameTDB/BuiltInGames, and prioritized data tracks ahead of `.cue` sheets in `ParseLibretroDatContent`.
  - Removed the `.sfv` bypass in `VerifiedRomHashSpecification` and aligned `UnmanagedDiskScanner` archive probes with `FindBestMatch` so library creation, import, and download verification all enforce the unified DAT database.
  - Updated `GameCatalogProxy.TryFetchRemoteWithRetry` to bypass `RemoteArchiveCache` on `forceRefresh`, and propagated NDS/3DS `EncryptionPreference` in `DatCatalogUpdateService.SyncLibraryDatCatalogs` so scheduled and manual DAT updates refresh all enabled verification catalogs.
- **Strict Console, Handheld & Add-On Scope (`BiosService`, `PlatformCatalogService`, `RetroAchievementsService`, `GameLauncherService`, `GameMediaAssetService`, `BiosSettings`, `PlatformDetails`, `gameAchievementsHelper`)**:
  - Removed all arcade (`naomi`, `awbios`, `arcade`) and home/personal computer (`msx`, `amiga`, `x68000`, `pc98`, `c64`, `cdtv`, `fmtowns`) entries and aliases from BIOS catalogs/URLs, disc platform sets, RetroAchievements mappers, Neo Geo launcher aliases, and frontend UI selectors so only video game consoles, handhelds, and console add-ons are supported.
  - Added manual DAT/SMDB import validation in `GameMediaAssetService.ImportDatOrSmdb` (`IsUnsupportedArcadeOrComputerPlatform`) to reject MAME/FBNeo/Arcade and computer DAT/SMDB uploads cleanly without writing into `DatEntries`.

## 2026-11-20

### Fixed
- **Verified Archive Extraction, Junk Filtering, Renaming & Disc Compression on Download Import (`DownloadedGamesImportService`, `RomFileMovingService`, `DiscSheetHelper`, `ArchiveRepackService`, `UnmanagedDiskScanner`, `PlatformFormatSpecification`, `PlatformCompatibilityValidator`, `DiskScanService`, `ExtraService`, `OtherExtraService`, `ImportApprovedGames`, `ImportDecisionMaker`, `FileNameBuilder`)**:
  - Verified ROM/disc hashes inside `.zip`, `.7z`, and `.rar` archives before extraction (ignoring Internet Archive/OS junk, prioritizing binary data tracks ahead of `.cue`/`.gdi`/`.ccd` sheets, rejecting junk-only or unverified archives without extracting, and falling back to referenced `.bin` tracks when hashing loose disc sheets).
  - Extracted verified single-game compressed archives during download import into isolated temporary directories so unwanted junk files are discarded on cleanup while approved user-configured extra files (`ImportExtraFiles` / `ExtraFileExtensions`, case-insensitive) are preserved and renamed alongside the imported game.
  - Added `DiscSheetHelper` and upgraded `RomFileMovingService` so extracted optical disc games (3DO, PS1, Saturn, Sega CD, Dreamcast, PC-FX, etc.) and cartridge ROMs honor user renaming and compression settings: optical discs compress to `.chd`/`.rvz` when enabled or move/rename `.cue`/`.gdi`/`.ccd` + all companion tracks with rewritten track references when compression is disabled or `chdman` is unavailable; cartridge ROMs repack into clean single-ROM `.zip` or raw ROMs; `.bin` disc images are never re-zipped; and `DiskScanService` suppresses duplicate companion track discovery when referenced by a disc sheet.
  - Replaced remaining TV subtitle wording in `en.json` (`ImportExtraFiles` help text) with gaming extra-file terminology.
- **Catalog Region Resolution & Unlicensed Classification (`GameCatalogProxy`, `RegionHelper`)**:
  - Updated `GameCatalogProxy.ResolveCatalogRegionLabel` (`specificTokens.Count == 0` plus `FREE`/`REGION FREE` tokens) so GameTDB entries marked `<region>ALL</region>` or `<region>FREE</region>` still resolve their regional release from the 4th character of the 4/6-character game ID.
  - Tightened `RegionHelper.IsUnlicensed` to match `Bootleg Cart` / `Bootleg Multicart` (plus explicit `(Bootleg`/`[Bootleg`/`/Bootleg/`) rather than any title containing `"Bootleg"`.

### Changed
- **Code Simplification & Shared Helper Consolidation (`ArchiveRepackService`, `RegionHelper`, `DiskScanService`, `AddPlatformService`, `RomFileMovingService`, `ManualImportService`)**:
  - Added `ArchiveRepackService.TryCompressFileToZipInPlace` and centralized `RegionHelper.LegacySeasonFolderMappings`, replacing duplicated inline single-file ZIP compression and 15-entry legacy folder mapping dictionaries across `DiskScanService`, `AddPlatformService`, and `RomFileMovingService`.
  - Simplified `AddPlatformService` by extracting `FindExistingPlatform`, unifying archive/folder/loose-file import through `ImportIncomingFilesToPlatform`, consolidating recursive and root-level region sorting into `OrganizeRomFilesIntoRegions`, delegating multi-game archive detection to `ArchiveRepackService.IsMultiGameArchive`, and extracting `AssignLibraryDestination` in `SetPropertiesAndValidate`.
  - Simplified `RomFileMovingService` by extracting `UpdateRomFileDestination` (replacing 7 repeated path/relative-path/size update blocks) and `TryStageDiscCompression` (unifying multi-track disc compression staging).
  - Simplified `ManualImportService` by extracting `EnrichAndFilterScannedItems` (deduplicating single-archive and directory `UnmanagedDiskScanner` enrichment with per-series existing-file lookup caching) and removing unreachable multi-region branches in `MapItem`.
- **Cryptographic Verification, Hashing & Archive Streamlining (`DatCacheService`, `Migration 247`, `VerifiedRomHashSpecification`, `ArchiveRepackService`, `UnmanagedDiskScanner`, `DownloadedGamesImportService`, `DiskScanService`)**:
  - Added migration `247_add_dat_entries_sha256_index` creating `IX_DatEntries_Sha256` on `"DatEntries"."Sha256"`.
  - Added `IDatCacheService.FindBestMatch` using a single pooled DB connection and dynamic multi-hash `OR` query with platform-priority + hash-strength (`SHA-256 > SHA-1 > MD5 > CRC32`) scoring, and updated `FindPlatformByHash` and `VerifiedRomHashSpecification` to use it cleanly instead of separate per-hash round trips.
  - Unified multi-game vs. single multi-track archive classification into shared `ArchiveRepackService.IsMultiGameArchive`, updated `DiskScanService.Scan` to load mapped files once and skip re-opening already-mapped `.zip`/`.7z` files, shared pooled Slicing-by-8 single-pass streaming + inner-ROM ZIP hashing via `UnmanagedDiskScanner.ComputeFileOrArchiveHashes` across both library scanning and download import, and populated `ReleaseHash` when verifying local ROMs.
- **Library Population, Memory Bounds & Refresh Throughput (`DatParserService`, `GameCatalogProxy`, `RefreshGameService`)**:
  - Added `IDatParserService.Parse(string content)` / `DatParserService.Parse(string content)` via `StringReader` to eliminate duplicate multi-MB UTF-8 `byte[]` Large Object Heap allocations in `GameCatalogProxy.TryCacheRemoteDatContent`.
  - Extracted shared `GameCatalogProxy.TryNormalizeDatEntryTitle` across cached DAT cross-referencing, SmokeMonster SMDB parsing, and Libretro DAT parsing; bounded `RemoteArchiveCache` (max 4 entries with stale eviction) and `ReleaseYearLookupCache` (max 8 entries); and indexed `RefreshGameService.RefreshEpisodeInfo` and `FilterEpisodesForCollectionStrategy` to eliminate $O(N^2)$ refresh scans.
- **Search & Indexer Streamlining (`ReleaseSearchService`, `PlatformSpecification`, `GameRequestedSpecification`, `InternetArchiveParser`)**:
  - Routed Region `0` (`Unlicensed`) game searches directly through `SearchSingle` instead of legacy `SearchSpecial`, shared `PlatformCompatibilityValidator.ExtractArchiveId` so `PlatformSpecification` passes archive identifiers to compatibility checks, replaced `Intersect`/duplicate rejection branches with `HashSet<int>` lookups in `GameRequestedSpecification`, and pre-compiled `ArchivePackIdRegex` and cached word-boundary alias regexes in `InternetArchiveParser`.
- **HTTP / Internet Archive & MEGA Downloaders (`InternetArchive`, `Mega`)**:
  - Switched `InternetArchive.StreamDownloadToDiskAsync` from per-download `SocketsHttpHandler`/`HttpClient` creation to a static pooled `SharedHttpClient`, rented 256 KB `ArrayPool<byte>` streaming buffers, eliminated redundant duplicate anonymous retry requests when unauthenticated, wrote already-buffered payloads in one pass in `ExecuteDownloadInternalAsync`, and throttled `RefreshMonitoredDownloadsCommand` pushes across both `InternetArchive` (3s) and `Mega` (4s) alongside standardized working paths.
- **TV Terminology Cleanup (`RomRevisionUpgradeSpecification`, `DiskScanService`, `ImportDecisionMaker`, `DownloadDecisionMaker`)**:
  - Removed obsolete `AirDateSpecification` / `AirDateSpecificationFixture`, renamed `AnimeVersionUpgradeSpecification` (+ fixture) to `RomRevisionUpgradeSpecification`, renamed TV-named parser/search test fixtures (`AbsoluteNumberingSearchFixture`, `BracketedHashParserFixture`, `ReleaseRevisionParserFixture`), and updated legacy TV log and rejection messages to gaming terminology.

## 2026-11-16

### Added
- **Separate Nintendo eShop / Digital Storefront Platforms (`GameCatalogProxy`, `PlatformCatalogService`, `PlatformCompatibilityValidator`, `InternetArchiveRequestGenerator`)**:
  - Separated digital/eShop titles into 5 dedicated manufacturer-prefixed platforms (`Nintendo WiiWare`, `Nintendo Wii U eShop`, `Nintendo DSi Shop`, `Nintendo 3DS eShop`, and `Nintendo Switch eShop`) using No-Intro `(Digital)` DATs, DSi TMD/content-ID filtering (`Nintendo - Nintendo DSi.dat`), NSWDB `<type>4</type>` / `LA-N-*` / `eShop` filtering, and GameTDB `<type>` separation (`WiiWare`, `eShop`, `DSiWare`, `VC-*`), while removing digital feeds from the corresponding physical/retail platforms.
  - Added eShop/WiiWare/DSiWare release compatibility detection and Internet Archive search clauses, plus console artwork assets (`wiiware.png`, `wiiueshop.png`, `dsiware.png`, `3dseshop.png`, `switcheshop.png`).

### Changed
- **Super Nintendo Sort Grouping (`PlatformTitleNormalizer`, `Migration 246`)**:
  - Updated `PlatformTitleNormalizer` (`TvdbId = 1003` and `"Super Nintendo Entertainment System"` / `"Super Nintendo"`) and added database migration `246_update_snes_sort_title` so **Super Nintendo Entertainment System** keeps its display title while sorting as `"nintendo super entertainment system"`, grouping it alphabetically alongside the other Nintendo platforms.
- **Release Decision & Parsing Pipeline Performance (`DownloadDecisionMaker`, `PlatformCompatibilityValidator`, `ParsingService`, `AggregateLanguages`, `HistorySpecification`, `AlreadyImportedSpecification`, `QueueSpecification`, `UpgradeDiskSpecification`)**:
  - Added a per-batch `SearchEpisodeTitleLookup` index (exact normalized keys + 3-character prefix buckets) and hoisted episode lookup construction + duplicate `TryParseRomRelease`/`IsCompatible` evaluation out of inner per-report loops, turning $O(R \times E)$ regex/string-cleaning scans against large catalogs into near $O(R + E)$ lookups while preserving exact matching rules and added a regression/benchmark test in `DownloadDecisionMakerFixture`.
  - Pre-compiled platform detection, alias word-boundary, scene group tag, and version-word regexes with a bounded cache in `PlatformCompatibilityValidator.DetectPlatforms`, and skipped full-database platform scanning in `ParsingService.ParseSpecialEpisodeTitle` when `searchCriteria.Series` is already known.
  - Eliminated N+1 SQLite history/file lazy-loads and redundant language/Custom Format parsing on multi-game and full-collection releases: batched episode history via `IHistoryService.GetBySeries`, checked missing-game and upgrade threshold short-circuits before lazy-loading `EpisodeFile` records, cached `CustomFormat` parses per file, replaced $O(Q \times E^2)$ `QueueSpecification` intersections with a `HashSet<int>`, and skipped per-episode title language stripping on large packs.

### Fixed
- **Nintendo eShop / Digital Catalog Parsing, GameTDB Type Routing, & Region Classification (`GameCatalogProxy`, `DatCacheService`, `RegionHelper`)**:
  - Updated `ParseGameTdbXmlReader` to recognize `3DSWare` and `New3DSWare` as digital types for `Nintendo 3DS eShop` (adding ~2,695 titles), route `DSiWare` away from `3ds`/`3dseshop`, exclude `CUSTOM`/`Homebrew`/`GameCube` entries from `wii`/`wiiware`/`3ds`/`3dseshop`, and isolate each `<game>` entry in its own `try/catch` so a malformed node never aborts the feed.
  - Added retry + 10-minute in-memory archive caching for GameTDB ZIP and NSWDB XML downloads, separated `DatFiles` catalog names by `platform.Name` (preventing `switch`/`switcheshop` and `nds`/`dsiware` collisions in `DatCacheService`), added offline flagship built-in entries for all 5 digital storefronts, and tightened `HasPlatformSubstringCollision` and `TryCacheRemoteDatContent` filtering for DSiWare vs. physical DSi cartridges.
  - Tightened `RegionHelper` matching so official eShop/retail titles containing words like `Pirate`/`Pirates`, `Redux`, `Demake`, `Vol. 1`/`Vol. 2`, `Atlas`, `Storybook`, `Codebreaker Puzzle`, or `Memory Test` are kept in their proper geographic regions instead of being misclassified into `Unlicensed`, `ROM Hacks & Translations`, `Test & Utilities`, or `Magazines & Books`.

## 2026-11-15

### Changed
- **Consistent Manufacturer-Prefixed Platform Names (`GameCatalogProxy`, `PlatformCatalogService`)**:
  - Updated all platform catalog display names to consistently include their manufacturer prefix (`Nintendo Famicom Disk System`, `Nintendo Satellaview`, `Nintendo 64DD`, `Nintendo GameCube`, `Nintendo Wii`, `Nintendo Wii U`, `Nintendo Game Boy`, `Nintendo Game Boy Color`, `Nintendo Game Boy Advance`, `Nintendo Virtual Boy`, `Nintendo Pokemon Mini`, `NEC TurboGrafx-16`, `NEC TurboGrafx-CD`, `Sony PlayStation`, `Sony PlayStation 2`, `Sony PlayStation 3`, `Sony PlayStation Portable`, `Sony PlayStation Vita`, `Atari Jaguar CD`, `Microsoft Xbox`, `Microsoft Xbox 360`, `SNK Neo Geo`, `SNK Neo Geo Pocket Color`, `Bandai WonderSwan Color`) so console families group together alphabetically on the main library page (refreshing existing platforms updates their stored titles and sort titles).
- **Console Image Cleanup (`frontend/public/Content/Images/Consoles/ps3.png`)**:
  - Replaced the jagged/white-fringed `ps3.png` cutout with a clean, anti-aliased 512x512 transparent cutout of the PlayStation 3 Slim console and DualShock 3 controller.

- **ROM Count Display (`PlatformIndexProgressBar.tsx`, `PlatformProgressLabel.tsx`, `RegionProgressLabel.tsx`, `PlatformIndexRow.tsx`, `RegionPassRegion.tsx`)**:
  - Updated all ROM count displays across platform index progress bars, platform table rows, region pass chips, and platform/region detail headers from `Have / Monitored` (or `Have / Total`) to `Have / Monitored / Total`.
- **Console Image Cleanup (`frontend/public/Content/Images/Consoles/`)**:
  - Replaced `wiiu.png`, `64dd.png`, `jaguarcd.png`, `gg.png`, `tgcd.png`, `wonderswan.png`, and `satellaview.png` with clean Evan-Amos / Wikimedia Commons hardware cutouts or smoothed alpha edges and removed remaining background/shadow artifacts.
- **Virtual Library Hardware Support Filtering & Multi-System Core Symlinks (`VirtualLibraryService`)**:
  - Filtered `SyncVirtualLibrary` so only platforms supported by the selected hardware preset (`mister`, `analogue_pocket`, `onionos`, `everdrive`) are linked, excluding unsupported consoles (e.g., 3DS/PS2 on MiSTer) and pruning stale symlinks on re-sync.
  - Mapped multi-system cores to core-scoped subfolders so loading a core exposes each supported platform subfolder (e.g., MiSTer `games/NES/NES` & `games/NES/FDS`, `games/Atari7800/Atari7800` & `games/Atari7800/Atari2600`, `games/SMS/SMS` & `GameGear` & `SG1000`, `games/GAMEBOY/GB` & `GBC`, `games/SNES/SNES` & `Satellaview`, `games/N64/N64` & `64DD`, `games/TGFX16/TGFX16` & `SuperGrafx`, `games/WonderSwan/WonderSwan` & `WonderSwanColor`, plus Analogue Pocket openFPGA `nes`/`pce`/`wonderswan` multi-system subfolders).
- **SD Card Export Region Subfolders (`SdCardExporterService`, `SdCardExportController`)**:
  - Sorted exported ROMs into region subfolders within each platform directory (`<platform>/<region>/...`) using the library item's `SeasonNumber` (`GameCatalogProxy.GetRegionDisplayName`) or explicit filename region tags (`(USA)`, `(Europe)`, `(Japan)`, etc.).
- **BIOS Settings Default Filter**: Defaulted the BIOS files view requirement filter in `BiosSettings.tsx` to `required` so required BIOS files are shown by default.

### Fixed
- **`gamelist.xml` Synchronization on Scan, Rename, and Delete (`GameMediaAssetService`)**:
  - `GameMediaAssetService` previously only regenerated `gamelist.xml` on `GameImportedEvent` and `PlatformRefreshCompleteEvent`. Added handlers for `PlatformScannedEvent` (library/disk scans), `PlatformRenamedEvent` (ROM renames), and `RomFileDeletedEvent` (ROM deletions) so `gamelist.xml` stays in sync across all library operations.
- **Platform Deletion BIOS Cleanup (`BiosService`, `MediaFileDeletionService`)**:
  - Added `IBiosService.DeletePlatformBiosFiles(Series)` to remove platform BIOS directories (`<Platform>/BIOS`, `<Platform>/bios`, root-folder fallback BIOS directories, and `<AppData>/bios/<slug>`, while preserving shared BIOS folders if another remaining platform shares the same BIOS group).
  - Wired `MediaFileDeletionService` to delete platform BIOS files both when deleting a platform with `Delete Platform Folder` checked (`PlatformDeletedEvent` with `DeleteFiles = true`) and when running **Delete Files** during mass editing (`DeletePlatformFilesCommand`), even if no ROM files are present.
- **Nested Archive Unwrapping & Single-ROM Zip Sanitization (`ArchiveRepackService`, `RomFileMovingService`, `DownloadedGamesImportService`, `DiskScanService`)**:
  - Updated `ArchiveRepackService` (`SanitizeSingleRomZip`, `TryUnwrapSingleRomFromArchive`, `SyncSingleRomEntryName`) to recursively unwrap nested archives (`.zip`, `.7z`, `.rar`), strip non-ROM junk files (`readme.txt`, `.nfo`, `Thumbs.db`, `__MACOSX`, dotfiles, nested directories), and repack single-ROM `.zip` files so they contain only 1 file: the ROM itself.
  - Updated `RomFileMovingService` (`TryStagePreMoveChanges`, `PostProcessRomFile`) to unwrap `.7z`/`.rar` and nested or junk-containing `.zip` archives before transfer and sanitize/repack single-ROM `.zip` files in-place.
  - Updated `DownloadedGamesImportService.IsMultiGameZipArchive` to detect nested archives even when only 1 game entry is present, and updated `DiskScanService` to sanitize extracted single-ROM `.zip` files and unwrap `.7z` archives from collection packs.

- **Failed Download & Empty Folder Cleanup (`DownloadEventHub.cs`, `DownloadClientBase.cs`, `InternetArchive.cs`, `DownloadedGamesImportService.cs`)**:
  - Updated `DownloadEventHub.Handle(DownloadFailedEvent)` so failed downloads are removed with data deletion whenever `RemoveFailedDownloads` is enabled on the client, regardless of `CanBeRemoved` (which torrent/blackhole clients tie to `RemoveCompletedDownloads` / seeding limits).
  - Updated `InternetArchive.RemoveItem` to call `DeleteItemData`, and updated `DownloadClientBase.DeleteItemData` to delete both folders and sibling `_extracted` directories.
  - Added `DeleteEmptySubdirectories` and empty-folder cleanup in `DownloadedGamesImportService.ProcessFolder` and `ProcessMultiGameZipArchive` so empty folders and `_extracted` directories are deleted after import.
- **Spurious `Unable to parse file on import` Warning for Remaining ROMs (`DownloadedGamesImportService.cs`)**:
  - Updated `ShouldDeleteFolder` to recognize remaining ROM files via `RomParser.ParseRomName` before falling back to `Parser.Parser.ParseTitle`, eliminating spurious `[Warn] Unable to parse file on import` warnings when an unimported ROM (e.g. an unmonitored `.fds` file) remains in an extracted download folder.
- **Dropdown Menu Arrow Padding (`SelectInput.module.css`, `EnhancedSelectInput.module.css`, `EnhancedSelectInputSelectedValue.module.css`, `TablePager.module.css`, `WebPlayerPage.module.css`)**:
  - Increased right padding on native `<select>` controls (`SelectInput`, `TablePager`, `WebPlayerPage`) so option text never crowds or overlaps the native dropdown arrow.
  - Added `position: relative` and right input padding on editable `EnhancedSelectInput`, vertically centered the caret container, and added ellipsis truncation (`min-width: 0; overflow: hidden`) on `.selectedValue` so long labels never collide with the dropdown arrow.
- **PC & Non-Console Search Result Rejection (`PlatformCompatibilityValidator.cs`, `DownloadDecisionMaker.cs`, `PlatformSpecification.cs`)**:
  - Expanded `PcNonConsoleRegex` to detect `PC Image`, `PC Disk`/`PC Disc`, `PC ISO`, `PC Rip`/`PC Repack`, `PC Installer`/`PC Setup`, `for PC`/`on PC`, parenthesized/bracketed `(PC ...)`/`[PC ...]` tags (while preserving `PC Engine` and `PC-FX`), and non-ROM media tags (`OST`, `Soundtrack`, `Strategy Guide`, `FLAC`, `MP3`, `PDF`, `EPUB`, `CBR`, `CBZ`).
  - Updated `DownloadDecisionMaker` and `PlatformSpecification` to reject PC/non-console releases unconditionally (including RSS Sync when `searchCriteria == null`) and to always validate `report.Title` in addition to `report.Origin` so slash-containing origins cannot hide bad release titles.
- **Queue UI Blinking & Row Shifting (`Queue.tsx`, `useGames.ts`, `queueOptionsStore.ts`, `QueueController.cs`)**:
  - Added `placeholderData: keepPreviousData` for `gameIds` queries in `useGames.ts` and retained populated state after initial load in `Queue.tsx` so adding or updating queue items never unmounts the table to flash `<LoadingIndicator />`.
  - Changed the default queue sort from `'time'` (which fell through to live-updating `TimeLeft` and reordered rows by progress) to `'added'` ascending (`queueOptionsStore.ts` + `QueueController.cs` V3/V5), and replaced the volatile progress tie-breaker with deterministic `.ThenBy(q => q.Added ?? DateTime.MaxValue).ThenBy(q => q.Id)` ordering so existing rows stay put as new items arrive.
- **Same-Platform Hold Message in Download Import (`DownloadedGamesImportService.cs`)**:
  - Fixed the `"Held for manual verification"` message when a file's hash matches a DAT entry or unmonitored ROM on the **same** target platform (`isSamePlatform`) so it no longer misleadingly says `"Does not match target platform '<Platform>', but matches ... (<Platform>)"`.
- **64DD Web Player BIOS Resolution (`GameLauncherService.cs`, `GameLauncherServiceFixture.cs`)**:
  - Updated `GetPreferredBiosFileNames` and `ResolveBiosFilePath` so Nintendo 64DD (`.ndd` / `64dd`) launches resolve `64DD_IPL.bin` (or `IPL.n64`) and populate `EJS_biosUrl` for EmulatorJS instead of failing to start.
- **Hash-Based ROM Deduplication & Import Matching (`GameCatalogProxy.cs`, `IGameCatalogService.cs`, `UnmanagedDiskScanner.cs`, `GameCatalogProxyFixture.cs`)**:
  - Made `HasMatchingHash` strict across hash strengths so identical ROMs with scrambled/alternate names (e.g. `"Action Replay Pro"` vs. `"Pro Action Replay"`) are deduplicated, while distinct ROMs with similar names or CRC32 collisions are never merged when stronger hashes (`SHA-256`, `SHA-1`, `MD5`) disagree.
  - Updated `TryRegisterCrossReferencedGame` so canonical title collisions do not drop unique ROMs with non-matching hashes.
  - Added `TryFindGameByHash` to `IGameCatalogService` / `GameCatalogProxy` and wired `UnmanagedDiskScanner.FindMatchingEpisode` to match existing catalog `Episode` entries by cryptographic hash before falling back to title matching or creating a new `Episode`.
- **Online Update Handling in 1G1R Views (`GameCatalogProxy.cs`, `GameMonitoredService.cs`, `PlatformService.cs`, `RefreshGameService.cs`, `RomParser.cs`, `PlatformDetailsRegion.tsx`)**:
  - Expanded update/patch tag recognition (`UpdateTagRegex`, `PatchUpdateTagRegex`, `ResidualRevisionRegex`, `RevisionRegex`, `isUpdateLabel`, `isPatchUpdateLabel`, `parseBaseGameAndVersion`) to match Xbox 360 Title Updates (`TU#`, `Title Update #`), numbered updates/patches (`Update #1`, `Patch #1`), and add-ons/DLCs so update-only releases on online-update consoles (`xbox360`, `ps3`, `psvita`, `wiiu`, `3ds`, `switch`, etc.) are never treated as standalone replacements for the base game in 1G1R mode.
  - Separated actual game updates/patches (`patchUpdatePool`) from DLC/add-ons (`dlcPool`) in both backend 1G1R monitoring/refresh and the frontend `PlatformDetailsRegion` 1G1R view, and switched version sorting to numeric-aware ordering (`TU10 > TU2`, `Update v1.10 > Update v1.9`) so the base game and latest update are always kept together.
- **Game Boy Color SMDB Retail Classification (`GameCatalogProxy.cs`, `GameCatalogProxyFixture.cs`)**:
  - Replaced the bare `"Color"` substring check in `IsRomHackSmdbSegment` with explicit color-hack patterns (`"Color Hack"`, `"Colorization"`, `"(Color)"`, `"[Color]"`), fixing a bug where `"Game Boy Color"` SMDB folder paths caused Game Boy Color retail ROMs (and matching No-Intro entries) to be reclassified into `ROM Hacks & Translations` (Region 6).
  - Updated `InferPlatformFromText` to match multi-word platform names and aliases ordered by specificity so `Game Boy Advance`, `Game Boy Color`, and `Game Boy` are never confused.
- **Test & Utilities Non-Retail Monitoring (`GameRepository.cs`, `RefreshPlatformService.cs`, `usePlatform.ts`)**:
  - Added `RegionTestAndUtilities` (`7`) to `MonitorTypes.NonRetail` in `GameRepository.SetMonitored`, prevented `RefreshPlatformService.UpdateSeasons` from auto-monitoring newly added non-retail regions (`0, 5, 6, 7`), and excluded all non-retail regions (`0, 5, 6, 7`) from `gamesMonitoredStatus` retail coverage calculations.
- **Raw BIOS Verification (`BiosService.cs`, `BiosServiceFixture.cs`)**:
  - Updated `BiosService.VerifyBios` so compressed archives are rejected when verifying non-archive BIOS targets (only archive-cataloged BIOS targets such as `neogeo.zip`/`cdimono1.zip` inspect zip entries), ensuring `ScanAndVerifyBiosDirectory`, imports, and downloads always extract and verify the raw BIOS file rather than verifying compressed archives directly.
- **Mega.nz Source Label (`ProtocolLabel.tsx`, `QueueRow.tsx`, `HistoryRow.tsx`, `BlocklistRow.tsx`)**:
  - Updated `ProtocolLabel` (when `showSourceName` is enabled) and `HistoryRow.getHistoryProtocol` so HTTP downloads handled by or sourced from `Mega.nz` display `Mega.nz` as the source instead of `Internet Archive`.
- **Xbox 360 Addon & Avatar Item Grouping (`GameCatalogProxy`)**:
  - Updated `PairDlcWithBaseGames` to extract 8-character hex Title IDs (`(XXXXXXXX)`) from No-Intro Xbox 360 Digital DAT entries so `(Addon)` items are paired with their matching base game even when their title lacks a `" - "` separator.
  - Grouped Xbox 360 Avatar & Marketplace addons (`373907D1`, `FFFE07D1`) under `Xbox 360 Avatar & Marketplace Items` and orphaned multi-addon Title IDs under `Xbox 360 Addons (<TitleId>)` instead of listing each item as a separate game.
- **Platform Monitoring Status on Add (`AddPlatformService`, `GameMonitoredService`)**:
  - Ensured that when adding a platform with any `AddOptions.Monitor` status other than `None` (and `Unknown`/`Skip`), `Series.Monitored` is automatically set to `true`; when `Monitor` is `None`, the platform is added with `Monitored = false` and all regions unmonitored.
- **PS Vita & Cross-Platform DLC Pairing (`GameCatalogProxy`, `RomParser`)**:
  - Added `PairDlcWithBaseGames` in `GameCatalogProxy` to pair DLC, `(Add-on)`, `(Unlock Key)`, `(Additional Content)`, `(Downloadable Content)`, `(Season Pass)`, `(Theme)`, `(Avatar)`, and `(Soundtrack)` entries with their base games (including subtitle/edition mismatches with sequel guards, and grouping orphaned DLCs under their shared game prefix).
- **Strict Verification-Source BIOS Hashes (`BiosService`)**:
  - Audited `CanonicalBiosCatalog` and `AlternateBiosHashesByFileName` against official verification sources (`Libretro System.dat` and `Abdess/retroarch_system`) and removed 26 unverified/custom hash entries and unverified SHA-1 values.
- **DAT Hash Authority for Game Identity (`UnmanagedDiskScanner`, `GameCatalogProxy`)**:
  - Updated `UnmanagedDiskScanner` so that whenever a file's checksum/hash matches a DAT entry, the DAT entry is the authoritative source for title, region, and version/revision, even when the filename is completely incorrect.
- **Queue Viewer Actions Header Alignment (`Table`, `Table.module.css`)**:
  - Right-aligned the `actions` column header cell (settings cog) in `Table.tsx` / `Table.module.css` so it aligns directly above the right-aligned remove (`X`) action button in `QueueRow`.
- **Exhaustive BIOS Download Failover & Missing BIOS Downloads (`BiosService`)**:
  - Hardened `TryDownloadAndVerifyBios` and `DiscoverArchiveOrgCandidateUrls` so HTTP errors, timeouts (including a 10-minute `CancellationTokenSource` timeout on `Mega.DownloadFromMegaAsync`), failed archive extractions, and cryptographic hash mismatches cleanly discard partial files and keep trying every remaining candidate URL.
  - Added secondary Archive.org fallback searches by `ExpectedMd5` and base filename, and recorded `GameHistoryEventType.DownloadFailed` when all viable sources are exhausted.
  - Added hash-verified `DownloadUrl`s for Atari Jaguar CD `jagcd.rom`, Sega Dreamcast `dc_flash.bin`, and Sony PlayStation 2 `scph39001.bin`, and resolved `Abdess/retroarch_system`'s nested `<Manufacturer>/<Platform>` folder structure.
- **Switch Firmware 23.0.1.zip & Darthsternie BIOS Downloads (`BiosService`)**:
  - Added the verified Darthsternie MEGA `DownloadUrl` directly to `Firmware 23.0.1.zip`, added on-demand `SyncFirmwareUpdates` fallback when a firmware platform has no cached URLs yet, and wired `Mega.DownloadFromMegaAsync` progress callbacks into the Activity Queue.
- **PS Vita Opaque `.pkg` Filenames Overwriting Game Titles**:
  - Updated `GameCatalogProxy.ParseLibretroDatContent` and `IsValidGameTitle` (`OpaqueTokenTitleRegex`) so encrypted/random `.pkg` filenames and opaque content-IDs are never accepted as game titles.
- **Atari Jaguar Homebrew & Atari ST Port Reclassification**:
  - Reclassified `Homebrew`, `Unlicensed`, and `ROM Hack` SMDB entries out of retail regions, added `(Atari ST)` / `(AMIGA)` port-tag detection, and excluded `Jaguar CD` and `Tools & Test` SMDB folders from the Atari Jaguar cartridge catalog.
- **Atari 7800 Utility/Test Cart Filtering & Cross-Platform `.zip` Validation**:
  - Updated `PlatformCompatibilityValidator.IsLocalFileCompatible` and `ManualImportService` to reject `.zip` archives containing exclusive ROMs from another platform, and excluded utility/test carts via `UtilityOrTestCartRegex`.
- **Wii U & Libretro DAT Prose Descriptions Populating as Game Titles**: Updated `DatParserService` and `GameCatalogProxy` to prefer `name` over prose `description` in console DATs.
- **Duplicate `react-router` Context Freeze in Frontend Production Builds**: Aligned `react-router` and `react-router-dom` (`7.18.5`) and added `resolve.dedupe` in `vite.config.ts`.

### Added
- **Magazines & Books Region (`Region 8`, `RegionHelper`, `GameCatalogProxy`, `ParsedRomInfo`, `GameMonitoredService`, `RefreshPlatformService`, `formatRegion.ts`, `usePlatform.ts`, `addPlatformOptionsStore.ts`, `EditPlatformModalContent.tsx`)**:
  - Added a dedicated **Magazines & Books** region (`RegionMagazinesAndBooks = 8`, unmonitored by default) so interactive magazines, periodicals/issues, encyclopedias, dictionaries, atlases, product catalogs, demonstration discs, and medical/educational kiosk discs (especially prevalent in Philips CD-i Redump DATs) are cataloged separately from retail games.
  - Added `Belgium`, `Austria`, and `Switzerland` to European region detection (`RomParser`, `RegionHelper`, `GameCatalogProxy`) so European CD-i releases are no longer misclassified as `USA`, and added `(Side 1)`/`(Side 2)` support to `DiscTagRegex` for multi-side grouping.
- **Test & Utilities Region (`Region 7`, `RegionHelper`, `GameCatalogProxy`, `ParsedRomInfo`, `GameMonitoredService`, `formatRegion.ts`, `EditPlatformModalContent.tsx`)**:
  - Added a dedicated **Test & Utilities** region (`RegionTestAndUtilities = 7`) across all platforms so utility carts, diagnostic/service/burn-in/controller/sound/font test ROMs, 240p Test Suite, cheat/enhancer utilities (Action Replay, GameShark, Game Genie, Swap Magic, etc.), and SMDB `Tools & Service` / `Tools & Test` folders are cataloged cleanly under `Test & Utilities` instead of being mixed into retail/homebrew regions or stripped from catalogs.
  - Added a **Track Test & Utilities** monitoring toggle in `EditPlatformModalContent.tsx`, `MonitorTypes.NonRetail` support in `GameMonitoredService`, and `UTIL` / `Test & Utilities` formatting in `formatRegion.ts`.
- **Console Hardware Images (`frontend/public/Content/Images/Consoles/`)**:
  - Added 512x512 transparent console hardware cutouts sourced from Evan-Amos / Wikimedia Commons photography for `3do`, `atari5200`, `colecovision`, `intellivision`, `vectrex`, `pcfx`, `pokemonmini`, `odyssey2`, `channelf`, and `cdi`.
- **Console Theme Polarity & Expanded Platform Themes (`themes.css`, `useTheme.ts`, `UISettings.tsx`, `useUiSettings.ts`)**:
  - Added hardware-inspired themes for all 10 newly added platforms (`3do`, `atari5200`, `colecovision`, `intellivision`, `vectrex`, `pcfx`, `pokemonmini`, `odyssey2`, `channelf`, `cdi`), bringing total platform coverage to 53 console themes.
  - Classified all console themes as `dark` or `light` and generated paired `-dark` and `-light` CSS variants for every console (106 total variants in `themes.css` and `UISettings.tsx`).
  - Updated `useTheme()` and `Match Theme to Console` (`controllarr_platform_theme_matching`) to respect the user's `dark` / `light` / `auto` (`prefers-color-scheme`) polarity (or the polarity of a selected global console theme) when switching to a platform's theme, preventing dark-mode users from being switched into bright light themes (such as `wii`, `dreamcast`, or `xbox360`).
- **SD Card Export BIOS Copy & Folder Browser (`SdCardExporterService`, `SdCardExportController`, `ExportToSdPage.tsx`, `SdCardExportModalContent.tsx`)**:
  - Added a **Copy BIOS Files** (`includeBios`) checkbox to SD Card Export; when enabled, verified BIOS files are renamed to their canonical hardware filenames and copied into the target hardware's expected BIOS directory (`BIOS/` for OnionOS/GarlicOS, `games/<Core>/` for MiSTer, `Assets/<core>/common/` for Analogue Pocket, `system/` for RetroArch, `bios/` for Batocera/EmulationStation/ArkOS, `_nds/TWiLightMenu/bios/` for TWiLight Menu++).
  - Replaced the plain text destination path input on `ExportToSdPage.tsx` with a `PATH` browser input (`includeFiles={false}`) so users can browse and select the destination folder instead of typing a path.

### Removed
- **Arcade Platform Tracking (`PlatformCatalogService`, `VirtualLibraryService`, `SdCardExporterService`)**:
  - Removed the standalone `arcade` platform definition from `PlatformCatalogService` (`AllPlatforms` / `KnownPlatformSlugs`), deleted `frontend/public/Content/Images/Consoles/arcade.png`, and removed `arcade` from virtual library and SD card export platform restriction lists.

## 2026-11-14

### Added
- **Darthsternie Firmware Sync in DAT Updates**: Integrated `darthsternie.net` firmware archive checking (`DarthsternieFirmwareArchive`, `BiosService.SyncFirmwareUpdates`, and `DatCatalogUpdateService`) so scheduled and manual DAT catalog updates automatically check for newer Switch, PS3, PS Vita, PSP, and 3DS firmwares, merge new hashes/entries into the BIOS catalog, and index their Mega.nz / Archive.org download links.
- **Mega.nz Download Client**: Added `Mega` download client (`MegaApiClient`) under `Settings > Download Clients` with optional Email/Password credentials and local `DownloadPath`, always downloading directly to disk without adding files to the user's Mega account. Wired `Mega.nz` URL routing into `InternetArchive` fallback and `BiosService`.
- **10 Verified Non-Arcade Consoles**: Added full catalog, No-Intro/Redump DAT verification, parser/compatibility detection, launcher core mappings, and SD card export slug alignment for **3DO Interactive Multiplayer** (`3do`), **Atari 5200** (`atari5200`), **ColecoVision** (`colecovision`), **Mattel Intellivision** (`intellivision`), **GCE Vectrex** (`vectrex`), **NEC PC-FX** (`pcfx`), **Pokemon Mini** (`pokemonmini`), **Magnavox Odyssey 2** (`odyssey2`), **Fairchild Channel F** (`channelf`), and **Philips CD-i** (`cdi`).
- **Export to SD Utility (#104)**: Added a dedicated `Export to SD Card` page under `Utilities` (between `ROM Patcher` and `Virtual Libraries`) backed by `/api/v5/sdcardexport/library-profiles` and `/api/v5/sdcardexport/library`, filtering hardware profiles strictly to populated library platforms, listing checkable platforms, and providing independent `Use Cartridge Compression` and `Use Disc Compression` toggles with hardware compatibility warnings and on-the-fly conversion.
- **Homebrew & ROM Hack Automated Creation (#105)**: Added `RomHackAutomationService` and `/api/v5/romhack` (`search` and `acquire`) to query community repositories (Romhack Plaza, Internet Archive, GitHub Homebrew), download lightweight patches/homebrew, validate or search for missing base retail ROMs, apply patches via `RomPatchingService`, import verified output into the library, and clean up temporary artifacts.
- **BIOS Files Filters & Download All Required (#109)**: Added `Platform`, `Requirement`, `Verification Status`, and `Actions` filters in `Library > BIOS Files`, fixed the `"Platform Slug"` column/filter label to `"Platform"`, and added a `Download All Required` button backed by `OnlyRequired` in `/api/v5/bios/download`.
- **Auto-Download Required BIOS on Platform Add (#107)**: Added `AutoDownloadRequiredBios` in `Collection Settings` (unchecked by default) and `PlatformAddedHandler` to automatically download required BIOS/firmware files across regions when a platform is added or imported.
- **Activity Queue Status Column (#100)**: Added a dedicated `Status` column (`activityStatus`) between `Source` and `Speed` in the Activity Queue to display current activity (`Downloading`, `Moving`, `Compressing`, `Verifying`, etc.) while keeping `Time Left` focused on remaining time.
- **"No Wasted Downloads" Verification Recovery (#101)**: Added cryptographic DAT cross-matching in `DownloadedGamesImportService` and `RejectedImportService` so rejected/incompatible downloads that hash-match another monitored ROM are imported for that ROM while failing and re-searching the original request; hash-matches for unmonitored ROMs are held for manual verification with the matched ROM noted while continuing the original search; unverified files matching nothing in the DAT database are failed immediately. Also fixed `"Invalid video file"` import rejection messages to `"Invalid ROM file"`.

### Changed
- **ROM Play Button Column & Gold Rocket Icon**: Moved the Play Now button back to the dedicated `Play` (`status`) column in `GameRow.tsx`, keeping the rocketship icon (`icons.QUICK`) styled in gold (`#f7c948`).
- **Library > BIOS Files Action Buttons Placement**: Moved the "Download All Required" and "Download All Missing" buttons out of the filter card into the top-right `PageHeading` actions area in `BiosSettings.tsx`.
- **BIOS Settings Default Filter**: Defaulted the BIOS files view requirement filter in `BiosSettings.tsx` to `required` so required BIOS files are shown by default.
- **Remove Actions Filter in Library > BIOS Files**: Removed the redundant `Actions` filter dropdown from `BiosSettings.tsx`.
- **BIOS Hash-Mismatch Fallback & Archive.org Discovery**: Expanded `BiosService.DiscoverArchiveOrgCandidateUrls` from 3 to 15 Archive.org search results, prioritized exact MD5/SHA-1 metadata matches, skipped uncompressed Archive.org candidates whose metadata hashes do not match, and included pack `.zip`/`.7z` archives so failed hash checks automatically move on to the next candidate until a verified BIOS is found.
- **Library > BIOS Files Filter Dropdowns**: Switched the filter dropdowns in `BiosSettings.tsx` from native `SelectInput` to `EnhancedSelectInput` so the dropdown arrow and padding align cleanly with the rest of the UI.
- **Platform BIOS Download Required Button**: Replaced the "Download Missing" button in `PlatformBiosSection.tsx` on platform detail pages with "Download Required" (`onlyRequired: true`), while preserving "Download Missing" under `Library > BIOS Files`.
- **Disable Collection Search for Disc-Based Platforms**: Removed the "Search for Collection" toolbar action from `PlatformDetails.tsx` and guarded `PlatformSearchService` and `GameSearchService` via `PlatformCatalogService.IsDiscBasedPlatform` so CD/DVD/BD-based platforms never trigger full-collection searches.
- **ROM Row Play Button & Rocket Icon**: Moved the Play Now button to sit immediately to the right of the Monitored toggle in `GameRow` and restored the rocketship (`icons.QUICK`) icon.
- **Docker `:latest` Tag on Releases**: Updated `.github/workflows/deploy.yml` so multi-arch Docker images are also tagged as `:latest` for pre-releases, allowing universal TrueNAS/Docker Compose YAML configs.
- **Blocklist View Columns (#111)**: Replaced the `Quality` and `Formats` columns with `Source` (`protocol`) in the Activity Blocklist table.
- **Pre-Move Compression & Cleanup (#98)**: Updated `RomFileMovingService` to stage compression/renaming before moving into the library and delete original source files (including `.cue`/`.gdi` track files) once compressed output is verified, preventing duplicate-disc `.m3u` false positives.
- **ROM Patcher Layout (#103)**: Moved the optional `Patch Configuration` section below `Apply Patch File` on the ROM Patcher page.
- **Add Platform Modal Cleanup (#96)**: Removed redundant `Track Unlicensed`, `Track ROM Hacks & Translations`, and `Track Homebrew & Aftermarket` checkboxes from the Add Platform and Add All Platforms modals.

### Fixed
- **Platform Monitoring Status on Add (`AddPlatformService`, `GameMonitoredService`)**:
  - Ensured that when adding a platform with any `AddOptions.Monitor` status other than `None` (and `Unknown`/`Skip`), `Series.Monitored` is automatically set to `true`; when `Monitor` is `None`, the platform is added with `Monitored = false` and all regions unmonitored.
- **PS Vita & Cross-Platform DLC Pairing (`GameCatalogProxy`, `RomParser`)**:
  - Added `PairDlcWithBaseGames` in `GameCatalogProxy` to pair DLC, `(Add-on)`, `(Unlock Key)`, `(Additional Content)`, `(Downloadable Content)`, `(Season Pass)`, `(Theme)`, `(Avatar)`, and `(Soundtrack)` entries with their base games (including subtitle/edition mismatches with sequel guards, and grouping orphaned DLCs under their shared game prefix).
- **Strict Verification-Source BIOS Hashes (`BiosService`)**:
  - Audited `CanonicalBiosCatalog` and `AlternateBiosHashesByFileName` against official verification sources (`Libretro System.dat` and `Abdess/retroarch_system`) and removed 26 unverified/custom hash entries and unverified SHA-1 values.
- **DAT Hash Authority for Game Identity (`UnmanagedDiskScanner`, `GameCatalogProxy`)**:
  - Updated `UnmanagedDiskScanner` so that whenever a file's checksum/hash matches a DAT entry, the DAT entry is the authoritative source for title, region, and version/revision, even when the filename is completely incorrect.
- **Queue Viewer Actions Header Alignment (`Table`, `Table.module.css`)**:
  - Right-aligned the `actions` column header cell (settings cog) in `Table.tsx` / `Table.module.css` so it aligns directly above the right-aligned remove (`X`) action button in `QueueRow`.
- **Exhaustive BIOS Download Failover & Missing BIOS Downloads (`BiosService`)**:
  - Hardened `TryDownloadAndVerifyBios` and `DiscoverArchiveOrgCandidateUrls` so HTTP errors, timeouts (including a 10-minute `CancellationTokenSource` timeout on `Mega.DownloadFromMegaAsync`), failed archive extractions, and cryptographic hash mismatches cleanly discard partial files and keep trying every remaining candidate URL.
  - Added secondary Archive.org fallback searches by `ExpectedMd5` and base filename, and recorded `GameHistoryEventType.DownloadFailed` when all viable sources are exhausted.
  - Added hash-verified `DownloadUrl`s for Atari Jaguar CD `jagcd.rom`, Sega Dreamcast `dc_flash.bin`, and Sony PlayStation 2 `scph39001.bin`, and resolved `Abdess/retroarch_system`'s nested `<Manufacturer>/<Platform>` folder structure.
- **Switch Firmware 23.0.1.zip & Darthsternie BIOS Downloads (`BiosService`)**:
  - Added the verified Darthsternie MEGA `DownloadUrl` directly to `Firmware 23.0.1.zip`, added on-demand `SyncFirmwareUpdates` fallback when a firmware platform has no cached URLs yet, and wired `Mega.DownloadFromMegaAsync` progress callbacks into the Activity Queue.
- **PS Vita Opaque `.pkg` Filenames Overwriting Game Titles**:
  - Updated `GameCatalogProxy.ParseLibretroDatContent` and `IsValidGameTitle` (`OpaqueTokenTitleRegex`) so encrypted/random `.pkg` filenames and opaque content-IDs are never accepted as game titles.
- **Atari Jaguar Homebrew & Atari ST Port Reclassification**:
  - Reclassified `Homebrew`, `Unlicensed`, and `ROM Hack` SMDB entries out of retail regions, added `(Atari ST)` / `(AMIGA)` port-tag detection, and excluded `Jaguar CD` and `Tools & Test` SMDB folders from the Atari Jaguar cartridge catalog.
- **Atari 7800 Utility/Test Cart Filtering & Cross-Platform `.zip` Validation**:
  - Updated `PlatformCompatibilityValidator.IsLocalFileCompatible` and `ManualImportService` to reject `.zip` archives containing exclusive ROMs from another platform, and excluded utility/test carts via `UtilityOrTestCartRegex`.
- **Wii U & Libretro DAT Prose Descriptions Populating as Game Titles**: Updated `DatParserService` and `GameCatalogProxy` to prefer `name` over prose `description` in console DATs.
- **Duplicate `react-router` Context Freeze in Frontend Production Builds**: Aligned `react-router` and `react-router-dom` (`7.18.5`) and added `resolve.dedupe` in `vite.config.ts`.
- **Neo Geo BIOS Filtering**: Extended `RegionHelper.NeoGeoBiosNames` and `IsKnownNeoGeoBiosName` (stripping file extensions and adding `sp1-j3`, `sp1-u3`, `sp1-u4`, `srom`, `japan-j3`, `sp-1v1_3db8c`, etc.) so Neo Geo BIOS ROMs are excluded from the USA/platform game list and routed as BIOS files.
- **Stale / Already-Removed Download Path False Positives**: Guarded `CompletedDownloadService.Check` so previously `ImportBlocked` downloads whose `OutputPath` no longer exists on disk are marked `Ignored` cleanly instead of triggering false-positive `Import failed, path does not exist or is not accessible` errors and duplicate re-grabs. Also prevented `DownloadedGamesImportService.ProcessMultiGameZipArchive` from deleting a download client's source archive prematurely before `CompletedDownloadService.VerifyImport` completes.
- **Duplicate Library Hash on Failed Verification**: When a downloaded ROM fails verification and its hash (`CRC32`, `MD5`, `SHA-1`, or `SHA-256`) matches a file already imported into the library, `DownloadedGamesImportService` now rejects it with `ImportRejectionReason.DuplicateLibraryHash` instead of holding it for manual verification. `RejectedImportService` marks the download as failed (`SkipBlocklist = true`) so it is deleted from the download client and search moves on to the next result without blocklisting the release.
- **Internet Archive / HTTP & Newznab Blocklist Matching**: Fixed `BlocklistService.Blocklisted` so `DownloadProtocol.Http` (Internet Archive) releases are checked against HTTP blocklist entries and both HTTP and `DownloadProtocol.Usenet` (Newznab) releases match reliably by title, indexer, size, or UTC-normalized publish date (with 1-second tolerance), preventing repeatedly grabbing the same blocked file. Also normalized `DownloadFailedEvent` `PublishedDate` parsing and `ReleaseComparer.SameNzb` comparisons to UTC.
- **PC / Non-Console Context Filtering**: Extended `PlatformCompatibilityValidator` and `InternetArchiveParser` with `IsPcOrNonConsoleRelease` and `NonRomContentRegex` to reject releases containing explicit PC, computer, mobile OS, Roblox, or wiki-dump tags in titles, filenames, or archive IDs (e.g., `(PC Game)`, `(PC)`, `[PC]`, `(Windows)`, `(MS-DOS)`, `(DOS)`, `(Steam)`, `(Mac)`, `(Linux)`, `(iOS)`, `iOS`, `(Android)`, `.apk`, `.ipa`, `Roblox`, `bloxcardswiki`, `wikidump`) without false-positiving on `PC Engine` (`tg16`).
- **XBLA Platform Detection**: Mapped `XBLA` / `Xbox Live Arcade` in `PlatformCompatibilityValidator.DetectPlatforms` to `xbox360` so XBLA releases are accepted for Xbox 360 and rejected for unrelated platforms such as FDS.
- **FDS Web Emulator BIOS & Platform Resolution**: Fixed `GameLauncherService` so Famicom Disk System (FDS) games stored inside `.zip` archives or under `"Nintendo - Family Computer Disk System"` resolve `disksys.rom` for `EJS_biosUrl` and `OpenBiosStream` (using the extracted `.fds` entry name, platform hint, and `AppData/bios/fds` fallback) instead of failing to boot in EmulatorJS.
- **Internet Archive Global Search Unblocking, `fav-*` Collection Filtering & Interactive Search Resilience**:
  - Fixed a bug in `InternetArchiveRequestGenerator.BuildQuery` where `Settings.Collections` (which aliases `Settings.PrimaryArchiveUrls` and defaults to `["https://archive.org/details/htgdb-gamepacks"]`) was injected into global queries (`ignorePrimaryArchives = true`) as `collection:https://archive.org/details/htgdb-gamepacks`. The unescaped `:` and `/` in the URL caused Archive.org's `advancedsearch.php` Elasticsearch backend to fail (`{"error":"[BACKEND_ERROR] Invalid or no response from Elasticsearch"}`) and return 0 results for every global search outside preferred archives.
  - Filtered out user-favorite collections (`fav-*`, e.g. `fav-segadude113`, `fav-sat_professional`) in `InternetArchiveParser.JoinedStringConverter` and sanitized `/` and `\` in `BuildArchiveOrigin` so user usernames containing console names or slashes in `doc.Collection`/`doc.Subject` never trigger false-positive conflicting platform rejections in `IsArchiveMetadataCompatible` or `PlatformSpecification`.
  - Updated `InternetArchiveRequestGenerator` to query `/metadata/{archiveId}/files` once per base game title (`terms`) instead of repeating identical downloads for expanded title variants (`pagedTerms`), reduced `InternetArchiveIndexer.RateLimit` from 2000ms to 250ms, and wrapped `InternetArchiveIndexer.FetchPage` so a single failing or timed-out request logs a warning and continues with the remaining search queries rather than aborting the search chain.
  - Updated `IndexerFactory.FilterBlockedIndexers` to automatically clear any stale backoff status for `InternetArchiveIndexer`, updated `PlatformSpecification` to validate `Release.Container` rather than display-formatted `ParsedRomInfo.Format`, and updated V3 `ReleaseController.GetReleases` to accept `gameId`, `platformId`, and `regionNumber` alongside `episodeId`, `seriesId`, and `seasonNumber`.
- **Internet Archive Single-Game Search (`Pokemon - Ruby` / Hyphenated Titles), ROM Title Matching & `/compress/` Container Fix**:
  - Fixed `InternetArchiveRequestGenerator.BuildQuery` where hyphenated No-Intro game titles (e.g. `"Pokemon - Ruby"`) were split into `["Pokemon", "-", "Ruby"]`, producing `Pokemon AND - AND Ruby` — a malformed Lucene negation syntax error on Archive.org `advancedsearch.php` that returned `response: null` (0 results).
  - Replaced single-string platform suffixes on global single-game searches with a Lucene platform-alias `OR` clause (`BuildPlatformLuceneClause`, e.g. `("gba" OR "game boy advance" OR "gameboy advance")`) paired with a `title:(...)` query so items tagged with short slugs (`GBA`) or alternate spellings (`Gameboy Advance`, `Pokémon`) such as `pokemon_ruby-version-u-v-1.1` are returned.
  - Updated `InternetArchiveParser` to filter single-game `advancedsearch.php` results by `_searchTerm` (with diacritic stripping and optional `"Version"` handling), reject `github.com-`/`thingiverse-`/save-file items, and validate file extensions with `ValidDocExtensionRegex` so titles ending in `( V 1.1)` are not assigned a bogus `.1)` container instead of `ZIP`.
  - Updated `DownloadDecisionMaker` to execute `TryParseRomRelease` before legacy TV `Parser.Parser.ParseTitle` (preventing `( V 1.1)` or numbered ROM titles from being hijacked as TV `S01E01` episodes), and fixed `CleanRomTitleForComparison` so `" - "` game subtitles (`"Pokemon - Ruby"`) are never truncated as scene group tags while stripping platform names and optional `"Version"` tokens.
  - Updated `RomParser.ParseRomName` to allow whitespace inside parenthesized region/revision tags (`( U)`, `( V 1.1)`) and updated `InternetArchive.Download` so `/compress/{id}` downloads default to `.zip` instead of `.chd`.
- **Internet Archive Preferred-Then-Global Search Tiering & Context Scrutiny**:
  - Fixed `InternetArchiveRequestGenerator` to add each preferred archive request and search query as its own `IndexerPageableRequest` via `pageableRequests.Add(...)` rather than grouping multiple independent requests into a single pageable list (`AddTier(list)`), which previously caused `HttpIndexerBase` to stop after the very first preferred archive request (`PageSize == 0`) and skip remaining preferred archives, collection queries, and global searches.
  - Added platform-contextual global search terms (`BuildGlobalSingleGameSearchTerms`) and `fl[]=subject&fl[]=description` fields to `InternetArchiveRequestGenerator`, and added `JoinedStringConverter` for `Collection`, `Subject`, and `Description` on `InternetArchiveDoc` in `InternetArchiveParser`.
  - Updated `InternetArchiveParser` to use context across the archive identifier, archive metadata (`Title`, `Collection`, `Subject`, `Description`), folder path, and filename to positively identify collection and single-game matches while scrutinizing and rejecting non-ROM media (`texts`/`audio`/`movies`/`image`, manuals, magazines, strategy guides, soundtracks/OSTs, MS-DOS/PC software, and conflicting platforms), and to populate `ReleaseInfo.Origin` with archive context.
  - Fixed `PlatformCompatibilityValidator.IsCompatible` to replace naive `PlatformAliases` prefix/substring loops with hierarchical boundary-aware `DetectPlatforms` checks across filename, directory segments, item format, and archive ID so child platforms (`gbc`, `gba`, `wiiu`, `ps2`, `ps3`, `psp`, `psvita`, `tgcd`, `jaguarcd`, `ngpc`) are no longer falsely rejected by parent platform substrings (`gb`, `wii`, `ps1`, `tg16`, `jaguar`, `neogeo`).
  - Fixed `DownloadDecisionMaker.TryParseRomRelease` and `IsPlatformPackMatch` to accept the full `ReleaseInfo` report (preserving `report.ParsedRomInfo.IsFullSetArchive`, `report.Origin`, and `report.InfoUrl` archive ID context) and replaced corrupted backspace (`0x08`) characters in `IsPlatformPackMatch` regexes with non-alphanumeric boundary checks.
- **Project-Wide Redundancy Consolidation, Orphaned Code Removal & Hot-Path Optimizations**:
  - Removed 16 orphaned backend/frontend files and unused duplicate enums (`UnverifiedSceneNumberingSpecification`, `IRejectWithReason`, `NzbgetPostQueueItem`, `NzbVortexRetryResponse`, `GameSubresource`, `PlatformSubresource`, `RegionGameNumber.tsx`, `GameReleaseDate.tsx`, `useCurrentPage.ts`, `useCountryName.ts`, `useRegionMonitoredUpdater.ts`, `QualityProfileName.tsx`, `QualityDefinitionLimits.tsx`, `isSameWeek.ts`, `hasDifferentItemsOrOrder.ts`, `naturalExpansion.ts`, `parseUrl.ts`, `getUniqueElementId.ts`).
  - Consolidated duplicated SMDB path/extension/hash-deduplication logic between `SmdbParserService` and `GameCatalogProxy`.
  - Consolidated duplicated extension compatibility checks and pre-computed `AllAliasesOrdered` in `PlatformCompatibilityValidator`.
  - Consolidated duplicated `GetMatchedDatFileIds` query logic in `DatCacheService`, added `"neogeo"` and `"nds"` substring collision guards, rejected `00000000` CRC32 lookups, and prioritized canonical `DatFile.Description` slugs in `FindPlatformByHash`.
  - Pre-compiled hot-path regexes in `GameCatalogProxy` and cached CLR field/token regexes in `DatParserService`.
  - Fixed Game Gear (`gg`) and Sega 32X (`32x`) canonical slug support in `SdCardExporterService` (`TwilightMenu`, `AnaloguePocket`, `EverDrive`) and `PlatformCatalogService.PlatformAliases`.
- **Neo Geo BIOS Filtering**: Updated `RegionHelper.IsBios` to recognize Neo Geo AES/MVS/CD BIOS and UniBIOS filenames (e.g. `neogeo.zip`, `uni-bios*`, `sp-s2.sp1`, `asia-s3.rom`, `neocd.bin`, `000-lo.lo`, `sfix.sfix`, `sm1.sm1`) and added `RegionHelper.IsBios` filtering to `GameCatalogProxy.ParseLibretroDatContent` so BIOS files are excluded from game regions.
- **Cross-Database ROM Hack & Hash Deduplication**: Added shared `seenHashes` deduplication across `SyncOnlineCatalogForPlatform`, `ParseLibretroDatContent`, `ParseSmokeMonsterSmdbContent`, and `BuildPlatformAndGames` (including `cachedDatEntries` and SmokeMonster SMDB cache persistence) so identical ROM hashes under different names across Libretro DATs and SmokeMonster SMDB subfolders never double up.
- **Xbox 360 Title Update Filtering**: Updated `GameCatalogProxy.IsValidGameTitle` to reject hex-prefixed Xbox 360 Title Update IDs (`<hex>TU_<id>`) and 10+ character alphanumeric container extensions (such as `.00000000000O6`).
- **Internet Archive Collection Search Query Volume & Manufacturer-Stripped Matching**: Slimmed `InternetArchiveRequestGenerator.BuildCollectionSearchTermsForArchiveOrg` from 7 redundant phrase queries × 3 pages down to concise platform/manufacturer-stripped/short-name queries with `maxPagesOverride: 1` for collection searches, preventing Archive.org rate-limiting/timeouts that blocked global results outside preferred archives while also matching collections titled without a manufacturer prefix (e.g. `Lynx` for `Atari Lynx`).
- **7z / RAR Multi-Game Collection Archive Extraction & Internet Archive Completion Timing**: Added `SharpCompress` support in `DownloadedGamesImportService` so `.7z` and `.rar` multi-game collection packs (such as `Virtual Boy - FlashBoy+ 2020-04-30.7z`) are inspected and extracted before import rather than treated as single unextractable files; moved `InternetArchive.StreamDownloadToDiskAsync` completion state update to after the output `FileStream` is flushed and closed so `CompletedDownloadService` never races an open/unflushed file handle.
- **Flashcart Collection Pack Matching & Manual Grab Fallback**: Added flashcart/HTGDB pack tokens (`FlashBoy`, `EverDrive`, `Ever Drive`, `PowerPak`, `RetroHQ`, `Darksoft`, `GamePack`) to `DownloadDecisionMaker.IsPlatformPackMatch` so releases like `Virtual Boy - FlashBoy+ 2020-04-30.7z` are recognized and auto-grabbed for the target platform instead of failing as `Unknown Platform`; added a collection-archive fallback in `ReleaseController` (`POST /api/v3/release`) so manual grabs of unmapped collection archives resolve to the platform's monitored games instead of failing with `404 NotFound`.
- **Collection Archive Extraction & Partial Import Preservation**: Updated `DownloadedGamesImportService.ProcessFolder` to extract multi-game `.zip` collection archives inside download folders via `ProcessMultiGameZipArchive` instead of importing the archive as a single ROM; updated `ProcessMultiGameZipArchive` and `CompletedDownloadService.VerifyImport` to preserve unimported/rejected files and avoid deleting the source archive, extracted folder, or download client item when only a subset of a collection is imported.
- **Game Release Date Lookup & Caching**: Added a shared `ResolveReleaseDateInfo` helper and `ReleaseYearLookupCache` in `GameCatalogProxy` so `ParseLibretroDatContent`, `ParseSmokeMonsterSmdbContent`, and cached `DatCacheService` entries all resolve individual game release dates by CRC32, exact name, cleaned name, and normalized `RomParser.ParseRomName(...).GameTitle` instead of falling back to the platform's release year.
- **Virtual Boy SMDB Catalog Filtering**: Extracted `ShouldSkipSmdbPath` in `GameCatalogProxy` and applied it across both `ParseSmokeMonsterSmdbContent` and cached `DatCacheService` entries to skip non-game SMDB subfolders (`Game Boy Emulator`, `Scripts`, `Tools & Service`, `Service Test`, `Demos & Intros`, `InsmEdit`), added `.dll`/`.ocx`/`.exe`/`.bat`/`.cmd`/`.ini`/`.cfg`/`.imp`/patch/doc extensions to `NonRomOrAudioExtensions`, and stripped trailing `_pad` suffixes from SMDB display names so padded flashcart ROMs deduplicate cleanly against No-Intro/unpadded titles while preserving their DAT hashes.
- **Wii U, Xbox 360 & FDS Catalog Filtering**: Updated `GameCatalogProxy` to skip Wii U `System`/`Channel`/`Update`/`DLC` entries and `0005000E`/`0005000C`/`00050010`/`0005001B` Title IDs in `ParseGameTdbXmlReader`, reject Wii U NUS/hex-hyphenated Title IDs and Xbox 360 Title Updates/content IDs (`TU_...`, `tu<hex>_<hex>`, `$SystemUpdate`, `boot.dol`, `title.tmd`/`.tik`/`.cert`/`.h3`, `nxeart`) in `IsValidGameTitle`, and exclude `(Virtual Console)` / `(Wii Virtual Console)` / `(3DS Virtual Console)` / `(Wii U Virtual Console)` entries from non-VC platform catalogs such as `fds` while preserving VC hashes in `DatCacheService`.
- **Internet Archive Search & Global Fallback (#99, #113)**: Removed `publicdate desc` sort bias in `InternetArchiveRequestGenerator` so `advancedsearch.php` returns relevance-ordered results, expanded queries to include `mediatype:data` (and `mediatype:collection` for collection searches), sanitized Lucene characters (`[`, `]`, `@`), added clean platform/short-name collection queries (e.g. Nintendo 64DD), and ensured interactive searches include global Internet Archive results alongside primary archives.
- **Filename Context Validation & Collection Queue Labeling (#110, #112)**: Added `64dd`, `XBOXDVD`, `PSX2PSP`/`PS2PSP`, `PS2DVD`/`PS2CD`, `Virtual.Console`, and `NKit` context detection/filtering in `PlatformCompatibilityValidator`; updated `RomParser` and `DownloadDecisionMaker` so `@...` / `SMDB` / collection archives are always recognized as `IsFullSetArchive` / `FullSeason` rather than matching a single game title in Queue.
- **Monitoring `None` Skip-Search Gate (#97)**: Updated `PlatformScannedHandler` to skip automatic collection/missing/cutoff-unmet searches when a platform is added with `Monitor = None`, even if "Search for missing" is checked.
- **BIOS Auto-Downloader Coverage & Auth (#95)**: Increased BIOS download request timeout to 180s for large firmwares (PSP, PS Vita, PS3, Switch), attached configured Internet Archive S3 credentials (`Authorization: LOW`) for restricted Archive.org BIOS items, added BatoceraPLUS/PS3UPDAT-PUP mirrors, and added dynamic Archive.org filename discovery fallback in `BiosService`.
- **Library Population & Deduplication (#94)**: Checked `seenHashes` in `GameCatalogProxy.TryRegisterCrossReferencedGame` to deduplicate identical ROM dumps across DAT/SMDB sources, normalized abbreviations (`Jr`/`Junior`, `Sr`/`Senior`, `Dr`/`Doctor`, `St`/`Saint`, `Mt`/`Mount`, `Vs`/`Versus`, `&`/`and`) in `NormalizeCanonicalCrossRefTitle`, rejected raw Title/Content IDs (`00000000TU_...`, 16-char hex IDs like `000500001f940e00`) and bootstrap executables (`EBoot`, `1ST_READ.BIN`, `IP.BIN`, `BOOT.BIN`, `DEFAULT.XEX`/`XBE`) in `IsValidGameTitle` without discarding valid parent `game` titles, and classified `(GD)`/`[GD]`/`GameDrive`/`Public Domain` titles as Homebrew in `RegionHelper`.
- **Satellaview Console Image (#108)**: Regenerated `frontend/public/Content/Images/Consoles/satellaview.png` from the Wikimedia Commons source using border-seeded flood-fill background removal with soft alpha anti-aliasing so console highlights remain intact.

---

## 2026-11-13

### Changed
- **Beta 1 Release Pipeline & Code Cleanup**:
  - Configured `.github/workflows/build.yml` for `RELEASE_VERSION: 1.0.0-beta.1` (`prerelease: true`) and fixed test assembly discovery (`Controllarr.*.Test.dll`) across unit, PostgreSQL, and integration test jobs.
  - Resolved all remaining frontend ESLint (`filenames/match-exported` gaming symbol renames, `react/jsx-no-bind`, `no-nested-ternary`, `no-explicit-any`, `radix`) and Stylelint CSS ordering/formatting issues.
  - Fixed `SerialNumberProviderFixture.should_throw_if_serial_number_unavailable` to invoke `GivenInvalidResponse()` so the exception-handling path is properly verified.

---

## 2026-11-12

### Added
- **None Monitoring Option (`monitorOptions`, `PlatformMonitoringOptionsPopoverContent`)**:
  - Added the **None** monitoring option when adding a platform (wired to `MonitorTypes.None`), leaving the platform, all regions, and all ROMs unmonitored.

### Changed
- **Memory Usage & Streaming Optimizations (`GameLauncherService`, `ArchiveRepackService`, `GameCatalogProxy`)**:
  - Updated `GameLauncherService.OpenRomStream` to stream `.zip`-packaged ROMs directly via a `ZipEntryStream` wrapper instead of buffering up to 256 MB into a `MemoryStream` on the Large Object Heap.
  - Updated `ArchiveRepackService.RepackArchive` to check `entry.Length % 1024 == 512` before reading and stream 512-byte `.smc` header stripping directly in-archive without temp files or full-file `byte[]` copies.
  - Bounded `GameCatalogProxy.SyncedPlatformGamesCache` (and corresponding `DynamicGames` entries) to the 4 most recently synced platform catalogs so multi-platform libraries do not permanently pin all catalog entries in Gen2 memory.
- **Third-Party Dependencies (`Directory.Build.props`, `Controllarr.Core.csproj`, `Controllarr.Test.Common.csproj`, `frontend/package.json`)**:
  - Updated .NET packages (`Polly` `8.9.1`, `Moq` `4.21.0`, `Microsoft.NET.Test.Sdk` `18.12.0`, `NunitXml.TestLogger` `8.1.0`) and safe minor/patch frontend packages (`vite` `8.3.8`, `@vitejs/plugin-react` `6.3.0`, `@tanstack/react-query` `5.107.1`, `lucide-react` `1.72.0`, `zustand` `5.1.0`, `chart.js` `4.6.1`, `react-router-dom` `7.18.5`, `@dnd-kit/*` `0.5.3`, `@typescript-eslint/*` `8.72.2`, `postcss` `8.5.32`, `autoprefixer` `10.6.2`, `qs` `6.17.1`, `moment-timezone` `0.6.6`, etc.).
- **Activity History Columns (`historyOptionsStore`, `HistoryRow`)**:
  - Removed the **Format** and **Formats** columns from the Activity History table and replaced them with the **Source** (`protocol`) column matching the Activity Queue view (`Internet Archive`, `Usenet`, `Torrent`).
- **Add-Platform Search Flow (`PlatformScannedHandler`, `PlatformSearchService`, `GameSearchService`, `CollectionSearchHelper`)**:
  - When adding a platform with **Start search for missing games** enabled, Controllarr now searches for a platform collection package first (`SearchCollectionFirst = true`). If a collection release is grabbed, individual ROM searches are skipped while the collection downloads; otherwise, it automatically moves on to searching for individual monitored ROMs.
- **ROM Monitoring Trickle-Up (`PlatformService.EnsureMonitoredForGames`, `GameController` V3 & V5)**:
  - Marking one or more ROMs as monitored (`Monitored = true`) now automatically trickles up to mark the parent region (`Season.Monitored = true`) and platform (`Series.Monitored = true`) as monitored if either was unmonitored, without cascading back down to other ROMs in that region or platform.
- **Platform Monitoring Options (`MonitorTypes`, `GameMonitoredService`, `GameRepository`, `monitorOptions`)**:
  - Replaced the platform addition monitoring options with **All ROMs** (all regions/ROMs), **Default Region** (matches the Console Region configured in UI Settings), **All Retail** (USA, Europe, Japan, World), and **Non-Retail** (Unlicensed, Homebrew & Aftermarket, ROM Hacks & Translations).
  - Updated `PlatformMonitoringOptionsPopoverContent.tsx` with descriptions for the four monitoring modes.
- **Activity Queue Columns (`QueueRow`, `TimeLeftCell`, `queueOptionsStore`)**:
  - Split download speed out of `TimeLeftCell` into its own dedicated **Speed** column and ordered the queue columns as **Speed**, **Progress**, and **Time Left**.
- **Search Monitored vs. Collection Search Filtering (`PlatformPackOnlySpecification`, `ReleaseSearchService`, `DownloadDecisionMaker`)**:
  - Updated `PlatformPackOnlySpecification` so **Search Monitored** (`SingleEpisodeSearchCriteria`) rejects collection packages (`FullSeason` / `IsFullSetArchive`) and specifically targets individual ROM files, while **Search for Collection** (`SeasonSearchCriteria` with `IsPlatformCollectionSearch`) rejects single ROM releases and specifically targets collection packages.
  - Removed bare platform/short/alias names from `ReleaseSearchService.BuildPlatformCollectionSearchTerms` so collection searches only query for collection packages (`complete`, `romset`, `full set`, `no-intro`, `redump`, `1g1r`, `collection`, `rom set`).
  - Updated `DownloadDecisionMaker.IsPlatformPackMatch` so generic `.zip`/`.7z`/`.rar` extensions alone do not classify a single ROM as a platform pack, while recognizing `Collection` and `Rom Set` pack titles.
- **Sidebar Navigation (`PageSidebar`)**:
  - Moved the **Utilities** section (**ROM Patcher**, **Virtual Libraries**) below the **Activity** section (**Queue**, **History**, **Blocklist**).

### Fixed
- **Newznab Custom Indexer Categories Disappearing (`NewznabCategoryFieldOptionsConverter`, `Newznab`)**:
  - Updated `NewznabCategoryFieldOptionsConverter.GetFieldSelectOptions` to fall back to default Newznab Console (`1000–1999`) categories whenever capabilities return an empty list or no Console categories, and guarded `Newznab.RequestAction` so capabilities are only queried once `BaseUrl` is a valid HTTP/HTTPS URL.
- **Sega CD & Homebrew Region Classification (`RegionHelper`, `GameCatalogProxy`)**:
  - Updated `RegionHelper.IsHomebrewOrAftermarket` to classify `240p Test Suite` / `240p_` / `240p-` utilities (such as `240p_MegaCD_EU`) under **Homebrew** instead of falling back to **USA**.
  - Updated `GameCatalogProxy.ClassifyRegionAndCategory` to recognize underscore/hyphen-delimited region tokens (`_EU`, `_EUR`, `_JP`, `_JPN`, `_US`, `_USA`) so untagged regional entries do not default to **USA**.
- **Library Downloaded vs. Monitored Game Count (`PlatformStatisticsRepository`, `PlatformDetailsRegion`)**:
  - Removed the TV `AirDateUtc <= @currentDate` gate from `PlatformStatisticsRepository` (`EpisodeCount` / `GameCount`) and `PlatformDetailsRegion.getSeasonStatistics` (`isBefore(game.airDateUtc)`), so monitored games without a release date (or with any release date) are accurately counted in the Library and Platform Details progress bars (`romFileCount / gameCount`).
- **Multi-Game Collection Archive Extraction & Verification (`DownloadedGamesImportService`, `CompletedDownloadService`)**:
  - Updated `DownloadedGamesImportService.ProcessFile` to detect multi-game `.zip` collection archives (such as Internet Archive full-set downloads like `sega32x20240104.zip`), extract them to a temporary subfolder, import all monitored and verified ROMs via `ProcessFolder`, and clean up the temporary extraction folder and source archive on move.
  - Updated `CompletedDownloadService.VerifyImport` so collection downloads (`FullSeason` or `IsFullSetArchive`) are marked `Imported` once eligible monitored games are imported instead of being blocked when `RemoteEpisode.Episodes` includes unmonitored games.
- **Multi-ROM Collection Import & Cross-Game Hash Verification (`ImportDecisionMaker`, `MatchesGrabSpecification`)**:
  - Fixed multi-ROM collection downloads (e.g., from Internet Archive) mapping every ROM in the downloaded folder to the single grabbed `TrackedDownload.RemoteEpisode`, which caused only 1 ROM to match and the rest to be rejected and deleted on cleanup. Multi-file downloads (`otherFiles == true`) no longer fall back `fileEpisodeInfo` or `localEpisode.Episodes` to the single grabbed release.
  - Updated `MatchesGrabSpecification` so any ROM whose hash is verified against a DAT catalog (`RomHashVerified == true`) and matches a monitored/wanted game in the library is accepted and imported even if it was not in the original grabbed `EpisodeIds`.

### Added
- **Live Importing Activity in Queue (`ImportActivityService`, `QueueService`, `QueueStatus`, `TimeLeftCell`)**:
  - Added `IImportActivityService` / `ImportActivityService` with async download-scoped activity tracking (`Importing...`, `Extracting...`, `Verifying...`, `Compressing...`, `Moving...`, `Copying...`) that publishes real-time `QueueUpdatedEvent` updates during import.
  - Wired `CompletedDownloadService`, `DownloadedGamesImportService`, and `RomFileMovingService` to report live extracting, verifying, moving, copying, and compression steps.
  - Updated `QueueResource`, `QueueStatus` (spinning primary icon + activity tooltip), and `TimeLeftCell` to display live importing activity directly in the Queue view.
- **Add All Supported Platforms (`PlatformController`, `GameCatalogProxy`, `AddAllPlatformsModal`, `NoPlatform`, `AddNewPlatform`)**:
  - Added an **Add All Supported Platforms** button in both the Add Platform view (`AddNewPlatform.tsx`) and the blank Library view (`NoPlatform.tsx`).
  - Created `AddAllPlatformsModal` / `AddAllPlatformsModalContent` presenting all standard platform addition options (Root Folder, Monitor, Collection Strategy, Version / Revision Preference, Pinned Version Tag, Track Unlicensed, Track ROM Hacks & Translations, Track Homebrew & Aftermarket, Tags, and Search for Missing Games) plus dedicated **Platform-Specific Options** sections for Disc-Based vs Cartridge & Handheld compression and Nintendo DS / Nintendo 3DS ROM encryption preferences.
  - Added `IGameCatalogService` / `ISearchForNewPlatforms.GetAllPlatforms` and `POST /api/v5/series/addall` (`POST /api/v5/platform/addall`) to bulk-add all catalog platforms while automatically skipping platforms already in the library.
- **Verification Database Naming Templates & Tokens (`Naming`, `NamingModal`, `FileNameBuilder`)**:
  - Added a **Verification Database Template** dropdown above **Library Path & ROM Naming Format (Cartridge & Handheld)** in Media Management -> Naming (`Naming.tsx`) with presets for **Controllarr Default**, **No-Intro**, **SmokeMonster (EverDrive / MiSTer)**, **TOSEC**, **Redump**, **GoodTools**, and **HTGDB (Hardware Target Game Database)**, plus automatic **Custom** detection when edited.
  - Selecting a template prepopulates the unified path format and automatically updates `platformFolderFormat`, `regionFolderFormat`, and `standardGameFormat` while keeping all fields editable.
  - Added `{Publisher}`, `{Game FirstLetter}`, `{Language}`, and `{Dump Tags}` naming tokens in `FileNameBuilder.cs` and exposed them alongside the new presets in `NamingModal.tsx`.
- **Console Firmware Catalog Expansion (`BiosService`)**:
  - Added the complete **Nintendo Switch** official firmware catalog from Darthsternie's Firmware Archive (`darthsternie.net/switch-firmwares/`): all 96 Global releases (`Firmware 23.0.1.zip` down to `Firmware 1.0.0-7 (Pre-Release).zip`) and 35 China releases (`Firmware 19.0.2 (China).zip` down to `Firmware 10.1.1 (China).zip`).
  - Added all 152 unique **Nintendo 3DS** firmware versions (`11.17.0-50U/E/J.zip` down to `1.0.0-0U/E/J.zip` with New/Old 3DS MD5 hashes), all 64 **PlayStation Portable** official firmwares (`661.PBP` down to `1.00` with Archive.org direct downloads), **PlayStation 3** (`PS3UPDAT.PUP` with all 99 official MD5 hashes 4.93 down to 1.02), and **PlayStation Vita** (`PSP2UPDAT.PUP` with Archive.org direct download and all 51 official MD5 hashes 3.74 down to 1.04).
  - Updated `BiosService.GetCatalog` to preserve catalog ordering within each platform so versioned firmwares are listed from most recent to oldest, and updated `BuildCandidateDownloadUrls` to prioritize explicit `BiosFile.DownloadUrl` mirrors when present.
- **Separation of Target Library Folders and Import Source Folders (`ImportFolders`, `RootFolders`, `AddPlatformService`)**:
  - Architecturally decoupled Media Management Target Folders (`RootFolder`) from Library Import Source Folders (`ImportFolder`). Media Management root folders are strictly designated as destination locations where a user's library is stored, while Library Import folders are treated as external staging/import sources used solely to discover incoming ROMs and collections.
  - Added dedicated database persistence (`ImportFolders`), API endpoints (`/api/v3/importfolder` and `/api/v5/importfolder`), and repository/service models (`ImportFolderRepository`, `ImportFolderService`) completely isolated from `RootFolder`.
  - Adding an external source directory in Library Import no longer registers that directory as a permanent root folder in Media Management.
  - Added "Import Action" (`Move to Library` vs `Leave in Place`) and "Target Library" selection in the Library Import Defaults bar and import cards.
  - During import, games and platforms are imported into the designated Media Management target library folder (`RootFolderPath`), and files are automatically moved and organized into canonical region subfolders (`USA`, `Europe`, `Japan`, etc.), guaranteeing that the external source folder is never used to store the imported media.

### Changed
- **Sidebar Utilities Section (`PageSidebar`)**:
  - Added a new **Utilities** sidebar section positioned between **Platforms** and **Activity**.
  - Moved **ROM Patcher** (`/rom-patcher`) out of the Library submenu and **Virtual Libraries** (`/settings/virtuallibraries`) out of the Settings submenu into **Utilities**.
- **Pre-Populate New Platform Library Info Before File Import (`AddPlatformService`)**:
  - Updated `AddPlatformService.AddSeries` and `SaveAddedSeries` so that when importing a platform not yet in the library, the platform is persisted and its full game catalog (`IProvidePlatformInfo.GetSeriesInfo` and `IRefreshGameService.RefreshEpisodeInfo`) is populated before extracting, copying, or organizing incoming files into the platform directory, followed by queuing `RefreshPlatformCommand`.
- **Defer Further Grabs While Full Collection Is Queued (`ProcessDownloadDecisions`, `QueueSpecification`)**:
  - Updated `ProcessDownloadDecisions.IsEpisodeProcessed` so once a full collection (`FullSeason` / `IsFullSetArchive`) is grabbed for a platform, further releases for that platform in the same decision batch are skipped.
  - Updated `QueueSpecification` to reject further automated grabs for a platform while an active (non-`FailedPending`) full collection for that platform is still in the download/import queue.
- **Archive Inner ROM Naming Uniformity (`ArchiveRepackService`, `RomFileMovingService`)**:
  - Added `SyncSingleRomEntryName` in `ArchiveRepackService` and invoked it during `RomFileMovingService.PostProcessRomFile` so that single-ROM `.zip` archives also rename their inner ROM entry to match the renamed archive filename (ensuring both the compressed archive and inner ROM follow configured naming rules).
- **Queue View Source Column (`queueOptionsStore`, `QueueRow`, `ProtocolLabel`)**:
  - Removed the `Format` (`format`) and `Formats` (`customFormats`) columns from the Activity Queue table and replaced them with a visible, sortable `Source` (`protocol`) column.
  - Updated `ProtocolLabel` (via `showSourceName`) to render human-readable acquisition source labels in the Queue view (`Internet Archive`, `Usenet`, `Torrent`).

### Fixed
- **Sega CD & Disc-Based In-Browser WebPlayer Launch (`GameLauncherService`, `GameLauncherController`, `WebPlayerPage`)**:
  - Added BIOS resolution (`ResolveBiosFilePath`, `OpenBiosStream`) and `GET /api/v5/gamelauncher/{gameId}/bios/{fileName?}` so `GameLaunchDescriptor.BiosStreamUrl` is populated when `AutoInjectBios` is enabled and `WebPlayerPage.tsx` passes `window.EJS_biosUrl` to EmulatorJS (enabling Sega CD `bios_CD_U.bin`/`bios_CD_E.bin`/`bios_CD_J.bin`, PlayStation, Saturn, GBA, Lynx, PC Engine CD, and 3DO BIOS loading).
  - Updated `GameLauncherService.ShouldExtractZipForWebPlayer` so multi-file or `.cue`-containing `.zip` archives for disc cores (`segaCD`, `psx`, `segaSaturn`, `3do`, `pcengine`) are streamed intact instead of extracting only the `.cue` file without its `.bin` tracks.
- **`GET /api/v5/episode` Row-Count Mismatch Crash (`GameService`)**:
  - Updated `GameService.GetEpisodes(IEnumerable<int> ids)` to deduplicate/filter positive IDs and gracefully skip stale or deleted game IDs (`ModelNotFoundException` fallback when `BasicRepository.Get(ids)` throws `ApplicationException` on mismatched row count), preventing `GET /api/v5/episode` from failing with HTTP 500 when Queue/History/UI requests include duplicate or stale game IDs.
- **TG16 / PC Engine Region Classification (`GameCatalogProxy`)**:
  - Updated `GameCatalogProxy.ClassifyRegionAndCategory` and region token sets (`UsaRegionTokens`, `EuropeRegionTokens`, `JapanRegionTokens`, `WorldRegionTokens`) so short parenthesized region codes parsed by `RomParser` (`J`, `JP`, `JPN`, `E`, `EU`, `EUR`, `U`, `US`, `W`, `JUE`, `UEJ`) classify into their true regions instead of falling through to `USA`.
  - Updated the SMDB path-segment fallback in `ClassifyRegionAndCategory` so untagged entries under `PC Engine` or `SuperGrafx` folders map to `Japan` and entries under `TurboGrafx` map to `USA`, and added `.sgx` to `tg16`'s supported ROM extensions.
- **Queue Loading Failure (`QualityProfile`, `QueueResource`, `QueueController`)**:
  - Guarded `QualityProfile.CalculateCustomFormatScore` against `null` custom format lists (`model.RemoteEpisode?.CustomFormats == null`), preventing a `NullReferenceException` (`500 Internal Server Error`) when mapping queue items without `RemoteEpisode.CustomFormats`.
  - Updated `QueueResourceMapper.ToResource` (V5) to treat packs with more than 50 mapped games as full-set packs (`GameIds = []`, `IsFullSeason = true`) so the Queue UI does not issue oversized `/episode?gameIds=...` query strings, and added null-safe guards in V5 `QueueController` sorting and filtering.
- **Multi-Platform Primary Archive Collection Search (`InternetArchiveParser`, `PlatformCompatibilityValidator`, `DownloadDecisionMaker`)**:
  - Updated `PlatformCompatibilityValidator` to detect `@Genesis - ...` and `@NES2.0 ...` archive naming patterns used in multi-platform primary archives such as `htgdb-gamepacks`.
  - Updated `InternetArchiveParser` collection search parsing so multi-platform primary archives (where the archive ID itself does not identify a single platform) positively match the target platform, preventing unrelated packs (`@MiSTer Pack`, `@SPC Music`, etc.) from matching.
  - Updated `DownloadDecisionMaker` to evaluate `TryParseRomRelease` prior to TV title parsing for collection searches / full-set archives, and expanded `IsPlatformPackMatch` to use `PlatformCompatibilityValidator.DetectPlatforms` plus additional platform aliases (`atari5200`, `atari7800`, `lynx`, `jaguar`, `fds`, `vb`, `wonderswan`).
- **Same-Folder Move Overwrite (`DiskTransferService`)**:
  - Updated `DiskTransferService.TransferFile` to invoke `ClearTargetPath(sourcePath, targetPath, overwrite)` before `TryMoveFileVerified` when moving a file within the same parent directory (`sourcePath.GetParentPath() == targetPath.GetParentPath()`). Prevents `FileAlreadyExistsException` during in-place ROM organization/import when an existing target file should be overwritten (or cleanly throws `DestinationAlreadyExistsException` when `overwrite` is `false`).
- **Duplicate ROM Import & Japanese Region Misclassification (`RomParser`, `RegionHelper`, `GameCatalogProxy`, `UnmanagedDiskScanner`, `ManualImportService`)**:
  - Updated `RomParser.RegionRegex` and `RegionHelper.GetRegionNumber` to recognize short GoodTools/No-Intro region tags (`(J)`, `(JP)`, `(JPN)`, `(U)`, `(US)`, `(E)`, `(EU)`, `(EUR)`, `(W)`, `(JU)`, `(JUE)`), preventing Japanese/European Game Boy and console ROMs from defaulting to Region 1 (`USA`) or retaining unstripped region tags in created titles.
  - Updated `GameCatalogProxy.ParseSmokeMonsterSmdbContent` to pass `smdbPath` as `verificationSource` and updated `ClassifyRegionAndCategory` to inspect `verificationSource` path segments (such as `2 Japan/`), preventing Japanese SMDB catalog entries without explicit `(Japan)` filename tags from falling back to `USA`.
  - Scoped `UnmanagedDiskScanner.FindOrCreateEpisode` game matching by target region (`SeasonNumber`) first so Japanese/European ROMs never map onto `USA` entries of the same game title, and ensured newly created entries strip parenthetical region tags.
  - Forced `ImportMode.Move` in `ManualImportService` when organizing files already inside the target platform library folder so in-place compression/renaming never leaves a duplicate copy alongside the renamed file.
- **Library Import Top-Level Folder Discovery (`RootFolderService`, `ImportFolderService`)**:
  - Added `GetImportUnmappedFolders` on `IRootFolderService` and wired `ImportFolderService` to use `topLevelOnly: true` when scanning Library Import source folders. Prevents `SeriesFolderFormat` depth traversal from descending past top-level platform/collection folders into region subfolders (which previously hid collection directories and left only `.zip`/`.7z` archives visible).
- **Date-Stamped Release Validation & TV Terminology Removal (`ValidateParsedGameInfo`, `ParsingService`, `PendingReleaseService`, `AggregateGames`)**:
  - Removed the legacy TV "daily-style release for non-daily platform" warning and rejection in `ValidateParsedGameInfo.ValidateForPlatformType`, allowing date-stamped ROMs, prototypes, builds, and collections (such as Atari Jaguar releases with parsed dates) to map cleanly on all console platforms.
  - Updated callers in `ParsingService`, `PendingReleaseService`, and `AggregateGames` to use `ValidateForPlatformType` and updated `ValidateParsedGameInfoFixture` to gaming terminology.
- **Platform Folder Creation & Post-Add Preservation (`AddPlatformService`, `DiskScanService`)**:
  - Normalized directory separators (`/` to OS directory separator) when resolving `{Manufacturer}/{Platform}` folder names in `AddPlatformService.SetPropertiesAndValidate` (with fallback to platform title when empty), ensuring clean platform paths on Windows.
  - Prevented `DiskScanService.RemoveEmptySeriesFolder` from deleting empty platform, `BIOS`, and monitored region subfolders during the initial post-add refresh scan (`series.Added` within 5 minutes) when `DeleteEmptyFolders` is enabled in Media Management settings.
- **RootFolder SQLite Persistence Mapping (`TableMapping`)**:
  - Ignored runtime-computed `ContainsRomFiles` and `UnmappedFolders` properties on `RootFolder` in `TableMapping.cs` (matching `ImportFolder` mapping), resolving `SQLiteException: table RootFolders has no column named ContainsRomFiles` when adding a new Media Management root folder via `POST /api/v5/rootFolder`.
- **BIOS Isolation & Regular Game Library Leakage Prevention (`RegionHelper`, `GameCatalogProxy`, `RomParser`, `DiskScanService`, `UnmanagedDiskScanner`, `ManualImportService`, `RefreshGameService`)**:
  - Enforced strict isolation of system BIOS, firmware, boot ROM, IPL, and disc system files (`[BIOS]`, `(BIOS)`, `cd_bios.rom`, `disksys.rom`, `bios_*.bin`, `*.ipl`, `Boot ROM`), completely preventing them from populating into regular game regions (USA = Region 1, Europe = Region 2, Japan = Region 3, etc.).
  - Added centralized `RegionHelper.IsBios` detection and explicit `99 => "BIOS"` / `RegionBios` mapping across `RegionHelper`, `ParsedRomInfo.RegionNumber`, `RomParser`, and `GameCatalogProxy.ClassifyRegionAndCategory`.
  - Updated `RomParser` with dedicated `BiosRegex` to extract `[BIOS]` tags into `DumpTags` rather than stripping them during bracket cleanup, ensuring accurate categorization into Region 99.
  - Enhanced `GameCatalogProxy.IsValidGameTitle` and SMDB/DAT parser path segmentation to skip `BIOS/` and `Firmware/` subfolder contents (such as EverDrive collection BIOS packs), eliminating spurious game catalog entries from third-party flash-cart and ODE distributions.
  - Updated `DiskScanService` (`ExcludedSubFoldersRegex` and `FilterPaths`) to exclude the `{PlatformPath}/BIOS/` directory and known BIOS files from recursive ROM media scans, preventing disk rescans from re-importing verified BIOS firmware as unmapped regular game titles.
  - Updated `UnmanagedDiskScanner` and `ManualImportService` to route all discovered and imported BIOS files directly to `SeasonNumber = 99` and `{PlatformPath}/BIOS/`, ensuring that candidate BIOS files never fall through to default game creation in Season 1 (USA).
  - Enhanced `RefreshGameService.RefreshEpisodeInfo` to automatically prune stale BIOS records that leaked into regular game seasons (`SeasonNumber != 99`) upon platform refresh while safeguarding genuine Season 99 BIOS records.
- **Sega CD & Disc Platform Library Population & Multi-Track Sanitization (`GameCatalogProxy`, `SmdbParserService`, `RefreshGameService`)**:
  - Corrected SmokeMonster SMDB URL mapping for Sega CD (`segacd`) from `MegaSD SMDB.txt` (which contains Genesis MD+ CD-audio soundtrack packs) to authentic `SegaCD.txt` (containing the complete 631-game Sega CD catalog).
  - Implemented multi-track and secondary track filtration across all DAT and SMDB parsers, rejecting secondary audio and data tracks (`Track 02` through `Track 99`, `.wav`, `.mp3`, `.ogg`, `.flac`, `.cue`, `.ccd`, `.sub`, etc.) so that multi-file disc sets populate as single, authentic game entries rather than fragmenting into dozens of individual track entries.
  - Added Track 01 normalization (`StripTrackOne`), automatically cleaning `(Track 01)`, `(Track 1)`, and `[Track 01]` tags so that canonical game names (e.g. `Sonic CD (USA)`) are used instead of raw track file labels.
  - Enhanced `IsValidGameTitle` with cryptographic audio stem rejection (`03TurtleVillage2`, `03,04)MJ'sMoonwalker-SmoothCriminal`, `04FiendsPath`, `01Wilderness`), standalone track rejection (`Track 01`, `Audio Track 2`), loop marker filtering (`(loop)`, `(noloopneeded)`), and non-ROM file extension guards.
  - Audited and verified all 40 console platforms across both online feeds and local DAT caches. Existing invalid episode/game entries are automatically pruned from the database on platform refresh via `RefreshGameService.RefreshEpisodeInfo`.
- **Vite CSS Module Isolation & Route Error Boundary (`ImportFolders`, `ImportFolderRow`, `RouteErrorPage`, `index.ts`)**:
  - Isolated CSS modules for `ImportFolder` (`ImportFolderRow.module.css`, `ImportFolders.module.css`) rather than cross-importing `RootFolder` stylesheets across lazy-loaded route boundaries. Completely prevents Vite from generating fragmented shared CSS preload chunks (`RootFolders-*.css`) that triggered `Unable to preload CSS` route transition errors when navigating between Settings menu options.
  - Implemented top-level `RouteErrorPage` error boundary on the application router (`App.tsx`), eliminating raw React Router developer crash screens in favor of a styled recovery view with reload and navigation controls.
  - Added self-healing `vite:preloadError` event handler in `index.ts` to automatically reload stale chunk manifests and refresh dynamic assets seamlessly across updates.
- **Queue & Activity Table Column Header Alignment (`QueueRow`, `HistoryRow`, `BlocklistRow`, `CutoffUnmetRow`, `RomFileRow`)**:
  - Resolved column shifting and header misalignment in the Activity Queue and associated tables by updating row cell matching to accept both `'format'` and `'quality'` identifiers. Prevents the Format/ROM Quality column cell from being skipped and shifting all subsequent table cells (Formats, Time Left, Progress, Actions) one position to the left of their headers.
- **Internet Archive S3 Authentication Header Retention on Redirects (`InternetArchive`)**:
  - Implemented manual redirect loop in `StreamDownloadToDiskAsync` (`AllowAutoRedirect = false`) that re-applies `Authorization: LOW <access>:<secret>` headers when following 301/302 redirects from `archive.org/download/...` to storage cluster nodes (`ia*.us.archive.org`). Prevents .NET's native `SocketsHttpHandler` from stripping credentials on cross-host redirects and erroneously causing `401 Unauthorized` responses on authenticated streams.
- **In-Place Zip Header Inspection During Library Startup & Disk Scanning (`DiskScanService`, `UnmanagedDiskScanner`)**:
  - **Single-ROM Zip Extraction Prevention**: Corrected extraction criteria in `DiskScanService.ExtractCollectionArchives` so that archives located inside the platform directory (`series.Path`) are only extracted if they represent multi-game collection packs (`isMultiGame`) or single multi-track disc games (`isSingleMultiTrack`), completely stopping single-game ROM `.zip` archives from being extracted to loose files on disk and recompressed during startup scans.
  - **Existing Mapped File Scan Optimization**: Skipped archive collection inspection in `ExtractCollectionArchives` for files already tracked in the database (`_mediaFileService.GetFilesBySeries`), eliminating redundant zip header parsing and file I/O on known library games during disk scans.
  - **In-Place Zip Hash & Inner ROM Metadata Enrichment (`UnmanagedDiskScanner`)**: Enhanced `UnmanagedDiskScanner.ComputeHashes` and `ProcessSingleFile` to record inner archive ROM filenames (`ROM_NAME`) directly from zip central directory headers without decompressing the file to disk, allowing accurate DAT hash lookup, title parsing, and episode matching directly from `.zip` containers.
  - **Disk Scan Unit Verification (`ScanFixture`)**: Added `should_not_extract_single_rom_archive_during_scan` verifying that single-ROM archives inside platform paths are preserved in-place without disk extraction while successfully dispatching to import decision analysis.

---

## 2026-11-11

### Optimized
- **High-Performance Streaming DAT & XML Parsing (`DatParserService`)**:
  - Eliminated full-file `StreamReader.ReadToEnd()` string buffering on XML DAT parsing, streaming directly through `XmlReader.Create(StreamReader, XmlReaderSettings)` with `TrimExcess()` cleanup. Eliminates 50MB–200MB Large Object Heap (LOH) allocations and GC pressure per catalog file.
- **Span-Based SMDB Tab Parser (`SmdbParserService`)**:
  - Replaced per-line `line.Split('\t')` allocations with zero-allocation span slicing (`AsSpan()`, `IndexOf('\t')`) and in-place lowercase validation, eliminating tens of thousands of array and string allocations across 50,000+ line SMDB catalogs.
- **Queue & Import Decision DAT Query Optimization (`DatCacheService`, `VerifiedRomHashSpecification`)**:
  - Implemented `HasEntriesForPlatform` using lightweight `SELECT 1 ... LIMIT 1` queries, replacing full `GetEntriesForPlatform` in `VerifiedRomHashSpecification`. Completely avoids loading, mapping, and constructing thousands of `DatEntry` objects during queue evaluation and import decision runs.
- **Lock-Free Zero-Allocation Cryptographic Hashing (`HashConverter`)**:
  - Modernized `HashConverter.GetHashInt31` and `GetHash` using static `SHA1.HashData` with `stackalloc` byte buffers and `BinaryPrimitives.ReadInt32LittleEndian`, eliminating lock contention and heap allocations across tracked download, manual import, and queue hash calculations.
- **Collection Archive Early-Exit & Regex Compilation (`DiskScanService`, `RomParser`)**:
  - Added O(1) entry count check (`archive.Entries.Count <= 1`) in `DiskScanService.IsMultiGameCollectionArchive`, bypassing LINQ queries and list allocations on single-game archive scans across entire libraries.
  - Precompiled static regexes for title article normalization (`SubtitleArticleRegex`) and extension verification (`ValidExtensionRegex`) in `RomParser`.

### Fixed
- **Internet Archive Download Client Queue Availability & Resilience (`InternetArchive`, `DownloadService`, `ProcessDownloadDecisions`, `QueueActionController`, `DownloadClientBase`)**:
  - **SSL/TLS Revocation Resilience (`InternetArchive.StreamDownloadToDiskAsync`)**: Migrated stream downloading to `SocketsHttpHandler` with `SslClientAuthenticationOptions` and tolerant revocation verification, preventing `AuthenticationException: RevocationStatusUnknown` from aborting HTTPS downloads when certificate revocation (CRL/OCSP) servers are unreachable or timing out on macOS / Linux.
  - **Self-Healing Folder Validation (`InternetArchive.Test`)**: Automatically ensures the default working folder (`AppData/downloads`) or configured directory exists before verifying permissions in `TestFolder`, preventing new installations and initial saves from failing validation and prematurely locking the client in a blocked backoff state.
  - **Safe Host Rate Limiting (`DownloadService`)**: Added safe host extraction and fallback handling for relative or non-standard release URIs before rate limiting grabs, preventing unhandled `ArgumentException` from aborting the download process and erroneously marking the client as unavailable.
  - **HTTP Protocol Tracking in Decision Processing (`ProcessDownloadDecisions`)**: Added `httpFailed` protocol tracking alongside `usenetFailed` and `torrentFailed`, ensuring accurate protocol-level decision dispatching across all three acquisition protocols.
  - **Zip Slip Validation & Path Sanitization (`InternetArchive.Download`)**: Standardized directory traversal validation against trailing-separator-normalized working folders and safeguarded empty title fallbacks against hidden dot-only filenames.
  - **Manual Queue Grab Unblocking (`QueueActionController`)**: Cleared stale `PendingReleaseReason.DownloadClientUnavailable` markers when manually clicking "Grab" in both V3 and V5 queue APIs, allowing instant user retries without waiting for backoff timers.
  - **Strict Zero-TV Tolerance in Client Validation (`DownloadClientBase`)**: Replaced leftover "Sonarr" application references in validation messages with "Controllarr".
- **Repository-Wide Television De-Televisonization & Media Link Modernization**:
  - **Dead TV Services Purge**: Removed dead `SkyHookTvdb` request builder from `ControllarrCloudRequestBuilder`.
  - **Notification Metadata Links (`MetadataLinkType`, `NotificationMetadataLinkGenerator`, `Discord`, `Gotify`)**: Replaced deprecated TV links (`TVMaze`, `Trakt`) with `GameCatalog` (IGDB) and `TheGamesDb` links, removing obsolete `trakt.tv/search/tvdb` references while maintaining backwards compatibility for existing notification configurations.
  - **Tracked Download Platform Matching (`TrackedDownloadService`)**: Resolved an issue where unpopulated `TvdbId = 0` caused false-positive cross-platform download matching, upgrading platform event handlers to match by `Id`, `TitleSlug`, and positive `TvdbId`.
  - **Domain Model & DTO Gaming Aliases (`Game`, `Platform`, `ParsedGameInfo`, `GameResource`, `PlatformResource`)**: Added `ReleaseDate`, `ReleaseDateUtc`, `PlatformId`, `RegionNumber`, `GameNumber`, `RomFileId`, `RegionFolder`, `FirstReleased`, `LastReleased`, `NextRelease`, `PreviousRelease`, and `Regions` aliases to ensure clean gaming semantics across backend models and REST API resources without breaking database schema or serialization compatibility.
  - **Custom Script Gaming Environment Variables (`CustomScript`, `ScriptImportDecider`)**: Added high-performance span-based injection of `Controllarr_` gaming environment variables (`Controllarr_Platform_*`, `Controllarr_RomFile_*`) to custom scripts and import deciders alongside legacy `Sonarr_` variables.
  - **Test Suite Directory De-Televisonization**: Renamed test directories `SeasonMatchSpecificationTests` and `SingleEpisodeSearchMatchSpecificationTests` to `RegionMatchSpecificationTests` and `SingleGameSearchMatchSpecificationTests` matching their gaming namespaces.
  - **Frontend UI De-Televisonization**: Updated Game Summary, interactive modals, parse inspection, and table date cells to display "Release Date" and gaming labels rather than TV broadcast "Airs" / "Air Date". Removed legacy scene mapping icons and CSS.
- **Database Entity Mapping for Naming Configuration (`TableMapping`)**:
  - Registered `.Ignore(...)` on `NamingConfig` mapping for gaming folder format alias properties (`DiscGameFormat`, `PlatformFolderFormat`, `RegionFolderFormat`, and `UnlicensedFolderFormat`) to prevent `table NamingConfig has no column named DiscGameFormat` exceptions during persistence.
- **Tracked Download Import Lifecycle & Rejection Handling (`CompletedDownloadService`)**:
  - Fixed completed download processing by removing premature short-circuit on rejected single-item releases, ensuring rejected items properly transition to `ImportBlocked` state for manual user review and queue inspection.
- **Decision Engine Quality Upgrades & Profile Comparison (`UpgradableSpecification`, `DownloadDecisionComparer`)**:
  - Restored QualityProfile cutoff enforcement and upgrade permission checks in `UpgradableSpecification`, preventing invalid upgrades when `UpgradeAllowed` is disabled or quality cutoff has already been met.
  - Enhanced `DownloadDecisionComparer.CompareQuality` to utilize `QualityProfile.GetIndex` when profile items are defined, correctly prioritizing releases based on configured quality preferences while maintaining fallback comparison.
- **File Extension Stripping & Release Title Parsing (`FileExtensions`)**:
  - Enhanced `FileExtensions.RemoveFileExtension` to recognize archive, usenet, and video extensions alongside ROM extensions, ensuring clean release title parsing and release group extraction across hashed, reversed, and multi-part releases.
- **Test Suite De-Televisionization & Stabilization (`AirDateSpecificationFixture`, `DelaySpecificationFixture`, `CustomFormatAllowedByProfileSpecificationFixture`, `FileNameBuilderFixture`, `DownloadDecisionMakerFixture`, `AugmentQualityFromReleaseNameFixture`)**:
  - Updated unit tests to align with Controllarr's zero-TV tolerance directives: abolished television air dates, airing delays, and TV release group fallbacks (`Sonarr`).
  - Corrected platform slug matching in `DownloadDecisionMakerFixture` and exact ROM dump quality names in `AugmentQualityFromReleaseNameFixture`.
  - Achieved 100% passing rate across all 6,340+ unit tests across the entire test suite.

---

## 2026-11-09

### Added
- **RetroAchievements Zero-Progress Badge Showcase & Console Game Catalog (`RetroAchievementsController`, `RetroAchievementsService`, `gameAchievementsHelper`, `GameRow`, `GameSummary`)**:
  - **Available Achievement Badges for Unplayed Games**: Integrated official RetroAchievements console game catalog fetching (`API_GetGameList.php?f=1&h=1`) cached for 24 hours per platform. Merged the console game catalog with user completion progress (`API_GetUserCompletionProgress.php`) so games with active achievement sets display the available zero badge (`◇ 0/N`) even if the user has 0 unlocked achievements, while games without achievements leave the column unpopulated.
  - **Console ID Resolution & String Normalization**: Added authoritative console resolution mapping 35+ retro platforms to official RetroAchievements system IDs with strict boundary checking to eliminate substring false-positives (e.g. `genesis` vs. `nes`). Normalized game titles on both backend and frontend by stripping leading and trailing articles (`the`, `a`, `an`) for reliable catalog matching.
- **Rich Platform Overviews (`GameCatalogProxy`, `PlatformResource`)**:
  - Replaced generic `"${manufacturer} hardware platform (${year})."` placeholders in `GameCatalogProxy` with detailed historical and technical overviews across all 40 built-in consoles and handhelds.
  - Added automatic upgrade fallback in `PlatformResourceMapper.ToResource` (V3 & V5) so existing platforms in the database immediately display rich historical blurbs.

### Fixed
- **NES Catalog Population, Aftermarket Classification & Title Matching (`DatParserService`, `RegionHelper`, `RomParser`, `GameCatalogProxy`, `UnmanagedDiskScanner`)**:
  - **DAT Parenthesis Block Parsing**: Corrected `ClrRomBlockRegex` in `DatParserService` to handle quoted filenames containing parentheses inside ClrMamePro `rom ( ... )` blocks without early termination, and skipped duplicate `.unh` entries while preserving aftermarket/unlicensed/homebrew tags from ROM filenames.
  - **Aftermarket & Homebrew Region Routing**: Added `8-Bit Xmas`, `8 BIT XMAS`, `RetroUSB`, `Byte-Off`, and `NESDev` patterns to `RegionHelper.IsHomebrewOrAftermarket`, preventing holiday homebrew and indie carts from populating into commercial USA release categories.
  - **Title Article Normalization & Prefix Preservation**: Enhanced `UnmanagedDiskScanner` to normalize title articles (`NormalizeTitleArticle`) across all candidate variations (e.g., `Adventures of Bayou Billy, The` and `The Adventures of Bayou Billy`), preventing prefix hijacking in fuzzy matching and guaranteeing games populate with their full authentic title.
  - **SmokeMonster SMDB Catalog URLs**: Synchronized upstream SMDB filenames (`Darksoft Neo Geo SMDB.txt`, `EverDrive N8 & PowerPak SMDB.txt`, `Game Boy Color SMDB.txt`, `Virtual Boy SMDB.txt`, etc.) to match active repository manifests.
- **Region Folder Organization & Default ZIP Compression on Import (`AddPlatformService`, `DiskScanService`, `ImportApprovedGames`, `ManualImportService`, `RomFileMovingService`, `PlatformResource`)**:
  - **Region Folder Routing**: Updated `AddPlatformService` (`ExtractArchiveToDirectory` and `CopyFolderContent`), `DiskScanService` (`ExtractCollectionArchives`), `ImportApprovedGames`, and `ManualImportService` so imported and scanned ROMs are placed directly inside their canonical region folders (`USA`, `Europe`, `Japan`, `World`, `ROM Hacks`, `Homebrew`, `Unlicensed`, or `BIOS`) rather than left in the root of the platform folder.
  - **ZIP Compression by Default**: Fixed a mapping bug in `PlatformResource.ToModel` (V3 & V5) where `Certification = resource.Certification` overwrote `PreferredArchiveFormat` to `null`. Added automatic `.zip` compression (`CompressionLevel.Optimal`) in `RomFileMovingService.PostProcessRomFile`, `AddPlatformService`, and `DiskScanService` for raw cartridge/handheld ROMs when compression is enabled (the default), and preserved single-ROM `.zip` archives during import instead of unpacking them into raw files.
  - **De-Televisionization in Naming & File Import Services (`NamingConfig`, `NamingConfigResource`, `NamingSettingsResource`, `NamingConfigController`, `NamingSettingsController`, `useNamingSettings`, `Naming`, `NamingModal`, `RomFileMovingService`, `ImportApprovedGames`, `ManualImportService`)**: Replaced remaining TV holdover properties and identifiers (`episodeFilePath`, `seasonFolderFormat`, `specialsFolderFormat`, `seriesFolderFormat`, `dailyGameFormat`) with gaming terminology (`romFilePath`, `regionFolderFormat`, `unlicensedFolderFormat`, `platformFolderFormat`, `discGameFormat`).
- **Library Import Workflow, Verification & Source Cleanup (`RootFolderService`, `AddPlatformService`, `ImportApprovedGames`, `ManualImportService`, `DiskScanService`, `UnmanagedDiskScanner`, `PlatformCompatibilityValidator`, `PlatformFormatSpecification`, `ImportPlatform`, `RootFolderRow`, `interactiveImportOptionsStore`)**:
  - **Platform Selection for Archives & Folders vs. Loose Root ROMs**: Fixed `RootFolderService.CheckContainsRomFiles` and `GetUnmappedFolders` so `.zip`/`.7z` archives and folders are always presented in the `ImportPlatform` screen for single-platform selection without automatically popping up `InteractiveImportModal`. Only when the selected path contains exclusively loose ROM files directly in the root directory (with no archives or subfolders) does `InteractiveImportModal` open automatically for per-ROM platform assignment.
  - **Assume Selected Platform for All Archive/Folder Contents**: Added `PlatformCompatibilityValidator.IsLocalFileCompatible` for local disk scanning (`UnmanagedDiskScanner` and `PlatformFormatSpecification`) so all ROMs inside a user-assigned archive or folder are evaluated against that platform's catalog without false title-token rejections (e.g., `(GB Compatible)` or `Classic NES Series`), and authoritative cryptographic CRC32 matches override heuristic filename guesses.
  - **Main Library Structure, Naming & Compression**: Updated `AddPlatformService` to provision platform folders in the main library using `PlatformFolderFormat`, extract/move incoming files before triggering the initial platform scan, and updated `ImportApprovedGames.ShouldOrganizeExistingRomFile` to check `IBuildFileNames.BuildFilePath` so every imported ROM is moved into its canonical region folder, renamed per the user's Naming Settings (`StandardGameFormat` / `DiscGameFormat`), and compressed per platform compression settings.
  - **Source File & Folder Cleanup Per Settings**: Updated `AddPlatformService`, `DiskScanService`, and `ManualImportService` (defaulting interactive import mode to `move`) to move rather than copy source ROM files, delete extracted source `.zip` archives when `DeleteOriginalAfterConversion` is enabled, and obey `DeleteEmptyFolders` when cleaning up empty or leftover source directories after import.
- **Extracted Folder Detection, Duplicate Destination Overwrite & Rescan Stability (`RootFolderService`, `PlatformCompatibilityValidator`, `RomFileMovingService`, `DiskScanService`, `ManualImportService`, `AddPlatformService`, `ImportPlatform`, `useRootFolders`, `importPlatformEligibility`, `useImportPlatform`)**:
  - **Already-Extracted Folder Listing**: Fixed `ImportPlatform.tsx` to consume the non-timed-out `useRootFolder(rootFolderId, false)` query result, key unmapped folder items by `unmappedFolder.path` instead of `unmappedFolder.name` (preventing extracted folders and `.zip` archives that resolve to the same platform name from colliding in `importPlatformStore`), and fixed `RootFolderService.GetUnmappedFolders` so both `.zip` archives and already-extracted folders in the same directory are always listed individually.
  - **Interactive Import Existing File Filter**: Fixed `ManualImportService.GetMediaFiles` (`filterExistingFiles`) to only filter out files whose on-disk path is already at the library destination path rather than hiding incoming ROM files whenever a game already has an entry in the database.
  - **Duplicate ROM Transfer & Rescan File Size Checks**: Updated `RomFileMovingService.TransferFile` to overwrite existing destination files when moving duplicate ROMs from multi-category SMDB packs (preventing `DestinationAlreadyExistsException`), and updated `DiskScanService.Scan` to refresh `seriesFiles` after `ImportApprovedGames.Import` and guard `GetFileSize` against `FileNotFoundException` when files are moved into region folders during scan.
- **Libretro Web Player ROM Streaming & Automatic Launch (`GameLauncherService`, `GameLauncherController`, `WebPlayerPage`, `GameRow`)**:
  - **Absolute Origin & Base URL in Web Player**: Fixed `WebPlayerPage.tsx` so `EJS_gameUrl` is constructed as a full origin-prefixed URL (`http(s)://.../api/v5/gamelauncher/...`) and injected `<base href="..." />` into the `srcdoc` iframe so EmulatorJS never hangs on `"Download Game Data"` trying to resolve a relative path against `about:srcdoc`.
  - **On-the-Fly `.zip` ROM Extraction & Extension-Preserving Stream Route**: Updated `GameLauncherService.OpenRomStream` and `BuildLaunchDescriptor` to automatically extract inner cartridge/handheld ROM entries from `.zip`-compressed library files on the fly and expose the inner ROM filename on `/api/v5/gamelauncher/{gameId}/rom/{fileName}`, avoiding cross-origin Web Worker decompression blocks and giving EmulatorJS the exact ROM file extension.
  - **Initiated ROM File Context Forwarding & Expanded Core Mapping**: Updated `GameRow.tsx` (`handlePlayPress`), `WebPlayerPage.tsx`, and `GameLauncherController.cs` to pass `romFileId`, `platformFolder`, and `romPath` from the initiated game row through to the descriptor and stream endpoints, and expanded `PlatformDefs` in `GameLauncherService.cs` to cover all WebAssembly-supported platform slugs and No-Intro/Redump titles.

---

## 2026-11-08

### Added
- **Seamless Library Import for Existing Platforms (`AddPlatformService`, `RootFolderService`, `importPlatformEligibility`, `ImportPlatformCard`, `ImportPlatformFooter`)**:
  - Removed artificial blocking checks preventing users from selecting or importing files into platforms that are already present in their library.
  - In `importPlatformEligibility`, permitted items with `status === 'existing'` in `importableIds`.
  - In `ImportPlatformCard`, changed `isBlocked` to only block `eligibility === 'unmatched'`, enabling checkboxes and card selection for existing platforms while rendering an informative `Already In Library` badge.
  - In `ImportPlatformFooter`, included existing platforms in `readyCount`, `selectableCount`, and Select All selections so users can easily import newly added files or archives for already configured consoles.
  - In `AddPlatformService`, when adding or importing platforms that already exist, automatically extract collection archives (or copy incoming folder content) into the platform's destination library directory, queue an automated rescan (`RefreshPlatformCommand`), and return the platform in the API response.
  - In `RootFolderService`, ensured collection archives in the root folder are never suppressed from unmapped platform detection when their target destination path matches an existing library platform.

### Fixed
- **Collection Archive Extraction & Direct ROM Matching (`DiskScanService`, `ManualImportService`, `UnmanagedDiskScanner`, `PlatformCompatibilityValidator`)**:
  - In `DiskScanService.ExtractCollectionArchives`, widened extraction criteria (`shouldExtract`) so archives containing ROM files or BIOS entries are extracted into the platform directory.
  - Added automatic nested archive unpacking in `DiskScanService`: single-ROM nested archives (such as `Game (USA).zip` containing `Game (USA).gb`) are unpacked into their native ROM format on disk and the inner archive is cleaned up, allowing instant cryptographic hash verification against DAT catalogs.
  - In `ManualImportService.GetMediaFiles`, when an archive file (`.zip` / `.7z`) is targeted for Interactive Import, passes it directly to `_unmanagedDiskScanner.Scan(path)` to enumerate individual ROM entries auto-matched to games in the platform rather than showing the zip file container or listing intermediate folders/regions.
  - In `UnmanagedDiskScanner.Scan`, enabled direct scanning of archive files and single ROM files.
  - In `PlatformCompatibilityValidator.IsRegionOrBucketFolder`, treated single-character directory names (e.g., 'A', 'B', '1') as bucket folders, preventing intermediate letter or region folders within collections from being listed as separate platforms to match.

---

## 2026-11-06

### Refactored
- **Comprehensive TV De-Televisonization & Eradication of TV Terms (`Statistics`, `Regions`, `Catalog`, `GameImport`, UI)**:
  - Systematically replaced TV terminology and translation mappings with native gaming equivalents across backend and frontend layers:
    - In `LibraryStatistics`, `StatisticsRepository`, `StatisticsResource`, `QualityProfileStatistics`, `QualityStatistics`, and `TagStatistics`, eliminated TV property mappings (`SeriesCount`, `SeasonCount`, `TotalEpisodeCount`, `EpisodeFileCount`, `UnairedEpisodeCount`) in favor of native gaming models (`PlatformCount`, `RegionCount`, `TotalGameCount`, `RomFileCount`, `UnreleasedGameCount`).
    - In `GameCatalogProxy`, replaced `Region*Season` constants (`RegionUsaSeason`, etc.) with authentic region identifiers (`RegionUsa`, `RegionEurope`, `RegionJapan`, `RegionWorld`, `RegionHomebrew`, `RegionRomHacks`, `RegionUnlicensed`, `RegionBios`), replaced `BuildDefaultRegionSeasons` with `BuildDefaultRegions`, and migrated internal logic to use `RegionNumber` and `GameNumber`.
    - In `IGameCatalogService` and `ParsedRomInfo`, replaced `RegionSeasonNumber` with `RegionNumber` and eradicated TV property aliases (`EpisodeNumber`, `AbsoluteEpisodeNumber`).
    - In `RegionHelper`, migrated `GetSeasonNumber` to `GetRegionNumber` and `GetRegionName`.
    - In `MatchesGrabSpecification` and `MatchesFolderSpecification`, eliminated TV season/episode formatting (such as `{season}x{episode}` warnings like `Episode 1x1214 was not found in the grabbed release`) in favor of exact game titles and native gaming rejection reasons (`GameNotFoundInRelease`, `GameUnexpected`).
    - In `ImportApprovedGames` and `DeletedRomFileSpecification`, updated rejection and log messages from episode to game terminology.
    - In frontend UI (`PlatformDetailsRegion`, `Statistics`, `useStatistics`, `InteractiveImport`, `ParseResult`, `OverrideMatchModalContent`), transitioned headers, tooltips, and labels to `Platform`, `Region`, `Games`, and `Unreleased`, formatting region numbers into authentic region names rather than displaying raw season numbers or sequential episode numbers.

### Fixed
- **RetroAchievements Column & Badge Scoping (`gameAchievementsHelper`, `GameRow`, `PlatformDetailsRegion`, `PlatformDetails`)**:
  - Guarded badge rendering in `GameRow` and `getGameAchievementSummary`: games without RetroAchievements or where no achievements exist (`total <= 0`) now display an empty cell instead of rendering an unearned outline badge (`◇ 0`). Only games with active achievements (`total > 0`) render the achievement progress badge.
  - Dynamically filtered the `achievements` column out of `PlatformDetailsRegion`'s table header, rows, and spacer column count for platforms unsupported by RetroAchievements (e.g. Nintendo Switch, Wii, Wii U, 3DS, GameCube, PS3, PS Vita, Xbox, Xbox 360).
  - Conditionally suppressed the "RA Ready" platform header label and external RetroAchievements link on platform overview pages for unsupported consoles.
  - Added strict console matching and console-key resolution in `gameAchievementsHelper.resolveConsoleKey` and `isPlatformRetroAchievementsSupported` covering all retro systems while rejecting modern/unsupported platforms, and prevented cross-console title matching when console context is provided.
- **Accurate ROM Hack Classification & Game Boy Library Population (`RegionHelper`, `GameCatalogProxy`, `ParsedRomInfo`)**:
  - Implemented centralized domain classification in `RegionHelper.IsRomHackOrTranslation` to accurately recognize unofficial ROM hacks and fan translations, including famous Pokémon hacks (e.g., *Pokemon Brown*, *Pokemon Prism*, *Pokemon Ash Gray*, *Pokemon Glazed*, *Pokemon Radical Red*, *Pokemon Unbound*, *Pokemon Emerald Rogue*, etc.) and iconic franchise hacks (*Super Mario World: Return to Dinosaur Land*, *Super Mario Land 2 DX*, *The Legend of Zelda: Ancient Stone Tablets*), even when tagged with geographic region tokens like `(USA)` or lacking tags.
  - Classified all detected ROM hacks and translations into `RegionRomHacksSeason` (Season 6: "ROM Hacks & Translations"), ensuring they are never miscategorized into retail release regions (such as Season 1: USA) or auto-monitored as commercial releases.
  - In `GameCatalogProxy.ParseLibretroDatContent`, ensured that hack and homebrew DAT feeds preserve the hack/homebrew release title (`blockName`) rather than overwriting it with the unpatched base commercial game's ROM filename.
  - In `GameCatalogProxy` cross-referenced DAT/SMDB cache loading, preserved `DatFile.Category` and evaluated `SmdbPath` segments (`Hacks/`, `Translations/`, `Homebrew/`, `Unlicensed/`), resolving the issue where cached entries defaulted to generic labels and fell through to geographic retail regions.
  - Added *Pokemon - Brown Version (USA) (Hack)* and *Super Mario Land 2 DX (USA) (Hack)* to built-in Game Boy catalog definitions with authentic metadata and ROM hack category mapping.
- **Console Image Background Removal for Poster View (`/Content/Images/Consoles`)**:
  - Removed opaque/white studio backgrounds and bounding box borders across all affected console images (`64dd.png`, `arcade.png`, `gbc.png`, `gg.png`, `jaguarcd.png`, `ps3.png`, `satellaview.png`, `tgcd.png`, `wonderswan.png`), performing connected flood-fill transparency and de-matting anti-aliasing so all 42 console hardware images blend seamlessly into the dark poster cards without white rectangles.
  - Replaced `arcade.png` with an isolated, high-resolution CC0 transparent arcade cabinet cutout.
- **Strict Cartridge Platform Optical Disc Rejection & Cross-Platform Pollution Prevention (`PlatformCompatibilityValidator`)**:
  - Enforced that cartridge platforms (e.g. Game Boy Advance, NES, SNES, N64, Genesis, Game Boy, Game Boy Color, Atari) strictly reject optical disc/image formats (`.iso`, `.chd`, `.cso`, `.cue`, `.gdi`, `.cdi`, `.rvz`, `.wbfs`, `.wua`, `.wux`, `.wud`, `.bin`) whether as file extensions or within release titles/item formats/archive identifiers.
  - Hardened detected platform validation in `PlatformCompatibilityValidator.IsCompatible`: when platforms are detected in release titles/files, if any detected platform conflicts with the target platform (`!IsPlatformMatch(detected, target)`), immediately reject the release, preventing cross-platform bleed (e.g. Xbox ISOs returning or matching for Game Boy Advance in single or collection searches).
- **Word-Boundary & Compatibility-Gated Platform Pack Matching (`DownloadDecisionMaker`)**:
  - In `IsPlatformPackMatch`, strictly validated platform compatibility with `PlatformCompatibilityValidator.IsCompatible` before evaluating pack candidates.
  - Enforced that candidate packs must be archives (`.zip`, `.7z`, `.rar`) or DAT/SMDB/HTGDB sets, and required word-boundary regex matching for slugs and aliases (`\b{slug}\b`) to eliminate false substring matches.
- **Robust Failed Download Handling & Collection Pack Grab History (`FailedDownloadService`, `HistoryService`, `CompletedDownloadService`)**:
  - In `HistoryService.Handle(GameGrabbedEvent)`, ensured grab history records are created even for collection pack grabs where pre-linked game lists are empty (`Episodes.Count == 0`).
  - In `FailedDownloadService.MarkAsFailed` and `ProcessFailed`, added fallback history generation when prior grab history records are absent, preventing `InvalidOperationException: Unable to mark download as failed, no grabbed history available` from aborting failed download handling.
  - In `CompletedDownloadService.Import`, added an explicit return after marking fully rejected downloads as failed to prevent falling through to `SetStateToImportBlocked`.
- **Queue Loading Stalls & Null Reference Prevention (`QueueService`, `ObsoleteQueueService`, `QueueResource`)**:
  - Added null-safe navigation for `DownloadClientInfo` in `QueueService` and `ObsoleteQueueService`, preventing unhandled null reference exceptions when mapping downloads with missing client info.
  - In `QueueResourceMapper.ToResource`, omitted populating thousands of `GameIds` for collection packs (`IsFullSeason == true`), eliminating HTTP 414 / 431 URI length limit errors and `QueueLoadError` on the frontend Activity Queue page.

### Added
- **Internet Archive Interactive & Collection Search Pipeline**:
  - Broadened Internet Archive search by providing a dedicated search tier across the Internet Archive software library (`mediatype:software` and configured collections), allowing single game interactive searches to find games on Internet Archive even when specific Primary Archive URLs are configured.
  - Enhanced platform collection searching (`IsPlatformCollectionSearch`) for Internet Archive: generates clean metadata file queries without server-side search query string pollution, and automatically detects platform collection archives (`.zip`, `.7z`, `.rar`, e.g., `Nintendo - Nintendo Entertainment System.zip` or `NES.zip`), identifying them as full set platform packs (`IsFullSetArchive = true`, `ReleaseType.SeasonPack`) for automated download, archive extraction, and multi-game library import.
  - Added platform collection search terms (`shortName`, `alias`) to `ReleaseSearchService.BuildPlatformCollectionSearchTerms`.
- **Automatic Failed Download Handling & Release Re-Attempt for Ineligible Releases**:
  - Enhanced `CompletedDownloadService.Import` to invoke `IFailedDownloadService.MarkAsFailed` whenever a completed download contains no eligible files for import or when all candidate files are rejected (such as downloading a Wii `.wbfs` when Nintendo 3DS was requested, unverified dump, or mismatching title).
  - Automatically blocklists the failed release via `BlocklistService` to prevent repeat grabs, triggers `RedownloadFailedDownloadService` to immediately perform a fresh search (`GameSearchCommand`) for alternative candidate releases, and removes the failed download from the client and queue rather than stalling in `ImportBlocked`.

### Changed
- **De-Televisonization of Grab Import Rejection Messaging (`MatchesGrabSpecification`)**:
  - Replaced television rejection warnings referencing season and episode numbers (`Episode 1x1214 was not found in the grabbed release...`) with authentic game title messaging: `"Game '{0}' was not found in the grabbed release: {1}"` and `"Games '{0}' were not found in the grabbed release: {1}"`.
  - Added clean game title matching on the same platform to accept grabbed releases when alternative revisions or catalog entries share the clean game title, and automatically accepted platform collection pack grabs (`ReleaseType.SeasonPack`).
- **Exclusion of BIOS Files from ROM Counts**:
  - Excluded BIOS season (`SeasonNumber == 99`) from platform statistics (`EpisodeFileCount`, `EpisodeCount`, `TotalEpisodeCount`, and `MonitoredEpisodeCount`) in `PlatformStatisticsService`.
  - Excluded BIOS games from statistics aggregations in `StatisticsRepository` (`EpisodeProgressBuilder`, `EpisodesBuilder`, `EpisodeFilesBuilder`), guaranteeing that BIOS files are not included within ROM counts.
- **Game Boy Library Sorting & ROM Hacks Classification**:
  - Enhanced `GameCatalogProxy.ParseSmokeMonsterSmdbContent` and `ClassifyRegionAndCategory` to route Game Boy and other platform ROM hacks, colorizations, DX editions, enhancements, patches, fixes, and SGB enhancements (such as `(Color)`, `(DX)`, `(Enhancement)`, `(Patch)`, `(Fix)`, `(SGB Enhanced)`) into `RegionRomHacksSeason` (Season 6) rather than polluting official geographic release seasons (USA, Europe, Japan, World).
- **De-Televisonization of Main Platform View Columns**:
  - Removed "Quality Profile" (`qualityProfileId`) and "Regions" (`seasonCount`) columns from the main platform view table (`platformOptionsStore`), overview cards, and poster views.
  - Bumped platform options store key to `platform_options_v2` to immediately refresh browser local storage and prevent legacy cached television column presets from rendering.
- **De-Televisonization of Game Cataloging & Removal of Numeric Episode Counters**:
  - Systematically purged TV episode numbering (`gameNumber`, `absoluteGameNumber`) from all user-facing gaming views across the frontend.
  - Removed arbitrary numeric episode columns (`game`, `gameNumber`, `#`) from `Wanted/Missing` (`missingOptionsStore`), `Wanted/CutoffUnmet` (`cutoffUnmetOptionsStore`), `Activity/History` (`historyOptionsStore`), and `Platform/Details` (`gameOptionsStore`).
  - Purged numeric prefixes from Interactive Import (`InteractiveImportRow`, `SelectGameRow`, `SelectGameModalContent`), Interactive Search match override (`OverrideMatchModalContent`), and Activity Queue popovers (`GameTitleCellContent`), ensuring games are cataloged and identified solely by their authentic title (e.g., `Pokemon Y` instead of `1 - Pokemon Y`).
- **High-Throughput Fast-Path Cryptographic Hash Verification Pipeline**:
  - Upfront Platform Compatibility Validation: `UnmanagedDiskScanner.VerifyAndEnrichLocalEpisode` checks platform compatibility upfront via `PlatformCompatibilityValidator.IsCompatible`, immediately rejecting incompatible file formats without streaming or computing hashes over multi-gigabyte files.
  - Companion SFV Fast-Path: When a release includes a `.sfv` checksum that matches an authentic DAT catalog entry in `_datCacheService`, all catalog hashes (`CRC32`, `MD5`, `SHA-1`, `SHA-256`) and dump tiers resolve in <1ms without disk I/O bottlenecks.
  - Slicing-by-8 Parallel CRC32: Replaced scalar byte-by-byte CRC32 table with an 8-table Slicing-by-8 parallel implementation processing 8 bytes per iteration (>2.5 GB/s throughput).
  - Optimized Stream Buffering: Expanded stream read buffer from 128KB to 2MB rented from `ArrayPool<byte>.Shared` with `FileOptions.SequentialScan` and non-locking file sharing (`FileShare.ReadWrite | FileShare.Delete`), eliminating disk contention and slashing verification time on large disc and cartridge ROM images.

### Fixed
- **Download Cleanup & Resource Busy Handling on File Deletions**: Resolved `System.IO.IOException: Resource busy` during post-import download cleanup and client data deletion (`DownloadClientBase.DeleteItemData` / `DiskProviderBase.DeleteFolder` / `DiskProviderBase.DeleteFile`):
  - Added non-locking file sharing (`FileShare.ReadWrite | FileShare.Delete`) to `DiskProviderBase.OpenReadStream` and `UnmanagedDiskScanner.ComputeHashes`, preventing long-running cryptographic hash computation on multi-gigabyte console ROMs (e.g. `.3ds`, `.iso`) from blocking concurrent deletion or unlinking by download client cleanup threads.
  - Implemented resilient progressive retry logic with backoff in `DiskProviderBase.DeleteFile` (up to 5 attempts with 500ms progressive sleep increments) to gracefully wait for external background processes (such as SABnzbd post-processing/CRC verification or OS network filesystem flush) to release file descriptors before failing.
  - Enhanced `DiskProviderBase.DeleteFolder` with 5 progressive retry attempts and improved error logging to reliably delete download directories on mounted/remote filesystems (`/Volumes/Media/...`).
- **De-Televisonization of Quality & Resolution Aggregation Pipeline**: Purged TV broadcast and video resolution calculations (480p, 576p, 720p, 1080p, 2160p, `Television`, `Web`, `Bluray`, `MediaInfo` video width/height) from console ROM processing:
  - Repurposed the Sonarr "Quality" model exclusively as **Game Dump Tier / Dump Verification Status** (`VerifiedGoodDump`, `VerifiedRedump`, `NoIntroVerified`, `UnverifiedRaw`, `BetaProto`, `TranslationPatch`, `Unknown`) and `Revision` for ROM revisions (v1.0, v1.1, Rev A, Proper, Repack).
  - Ensured `AugmentQualityFromMediaInfo` immediately returns null for gaming ROMs and console platforms, preventing video container inspection from executing on console ROMs.
  - Refactored `AggregateQuality` to aggregate authentic Game Dump Tiers and ROM revisions directly, bypassing video resolution calculation for games and automatically promoting cryptographically hash-verified ROMs to `VerifiedGoodDump`.
  - Added `QualityFinder.FindByDumpTag` for direct dump tag mapping (`!`, `b`, `T+`, `Beta`, `Proto`) and updated `QualityParser.ParseQualityName` to recognize gaming dump tags without false-positive matching on video releases.
- **QualityFinder Sequence Match & ROM Import Aggregation Exception**: Resolved `Sequence contains more than one matching element` in `QualityFinder.FindBySourceAndResolution` and import stalling for console ROM releases:
  - Fixed `QualityFinder.FindBySourceAndResolution` throwing an `InvalidOperationException` when evaluating files with `source == QualitySource.Unknown` and `resolution == 0` (typical for console ROMs and disc images like `.3ds`, `.nds`, `.iso`), caused by multiple gaming dump qualities (`Quality.Unknown`, `Quality.VerifiedGoodDump`, `Quality.VerifiedRedump`, `Quality.NoIntroVerified`, `Quality.UnverifiedRaw`, `Quality.BetaProto`, `Quality.TranslationPatch`) sharing identical unknown source and zero resolution.
  - Added fast-path returning `Quality.Unknown` for `(QualitySource.Unknown, 0)` and switched from `SingleOrDefault` to `FirstOrDefault` to ensure graceful fallback.
  - Enhanced `AggregateQuality`, `AugmentQualityResult`, and quality augmenters (`AugmentQualityFromFileName`, `AugmentQualityFromFolder`, `AugmentQualityFromDownloadClientItem`, `AugmentQualityFromReleaseName`) to capture and preserve specific gaming dump qualities without loss or downgrade during metadata augmentation.
  - Hardened `PlatformFormatSpecification` to reject auxiliary or incompatible non-platform files using `PlatformCompatibilityValidator.IsCompatible`, guaranteeing only authentic platform ROM formats are accepted.
  - Added release SFV (Simple File Verification) parsing in `UnmanagedDiskScanner.TryGetCrcFromSfv` and `VerifiedRomHashSpecification`: release checksums from companion `.sfv` files are matched against computed CRC32 hashes, confirming dump authenticity and automatically promoting verified dumps to `Quality.VerifiedGoodDump`.
- **Automatic Library Refresh on Verification / DAT Database Updates**: Added event-driven library synchronization whenever databases used for library population and verification (No-Intro, Redump, TOSEC, SmokeMonster SMDB, NSWDB, GameTDB, and custom user DATs) are updated or imported:
  - Added `DatDatabaseUpdatedEvent` in `NzbDrone.Core.Dat.Events` published by `DatCacheService.Insert` upon completing any catalog database insert or update.
  - Implemented `DatDatabaseUpdatedHandler` to automatically match affected platforms in the user's library (`Series`), invalidate catalog caches, and dispatch `RefreshPlatformCommand`.
  - Updated `RefreshGameService.RefreshEpisodeInfo` to match existing games by `TvdbId` or regional `Title` rather than raw episode index, preventing catalog shifts when new games are added and reliably populating newly added games (`newList`) with appropriate monitoring rules and disk rescans.
- **Switch Title Extraction & Tag-Only Pseudo-Title Filtering (`(EN) (WORLD)`)**: Fixed Nintendo Switch catalog ingestion (NSWDB XML and GameTDB) parsing standalone language/region tags as game titles:
  - Added `CleanSceneReleaseTitle` in `GameCatalogProxy.cs` to extract and normalize legitimate game titles from `<releasename>`, `<filename>`, and `<rom name="...">` scene entries when the primary `<name>` or `<title>` is empty or contains only bracketed tags.
  - Hardened `GameCatalogProxy.IsValidGameTitle` and `StripParentheses` to reject any string consisting solely of bracketed/parenthetical metadata tags or lacking letters/digits outside parentheses (e.g. `(EN) (WORLD)`, `(EN)`, `(WORLD)`).
  - Updated `RefreshGameService` to filter out and prune any legacy or corrupted invalid title entries from existing platform records during library refresh.
  - Added unit test coverage in `DatDatabaseUpdatedHandlerFixture.cs`, `GameCatalogProxyFixture.cs`, and `RefreshGameServiceFixture.cs`.
- **1G1R Library Population & Exclusive Display Isolation (Multi-Version vs Multi-Disc)**: Fixed 1G1R (`OneGameOneRom` and `OneGamePerRegionPerConsole`) platforms populating all versions into the library database and displaying redundant older versions in the UI:
  - Updated `RefreshGameService.cs` (`FilterEpisodesForCollectionStrategy`) to strictly enforce 1G1R filtering during platform catalog population and refresh. In 1G1R mode, only the preferred release (newest revision by default, or initial release when `RevisionPreference.InitialRelease`), all multi-disc entries for that preferred version (e.g. `Final Fantasy VII (USA) (v1.1) (Disc 1-3)`), and standalone update files are populated into the library database.
  - Ensured safe retention of any existing releases with files already on disk (`EpisodeFileId > 0`), while pruning unmanaged older versions via `_episodeService.DeleteMany` when switching from Completionist to 1G1R.
  - Updated `PlatformService.cs` to trigger a platform refresh command whenever the collection strategy changes, automatically pruning or expanding library entries to match the selected mode.
  - Consolidated base title parsing into `GameCatalogProxy.ExtractBaseTitle(string title, string finaleType = null)` across all backend platform and game services.
  - Updated `PlatformDetailsRegion.tsx` frontend view: in 1G1R mode (`!isCompletionist`), older versions are completely filtered out of view, ensuring only the preferred release, its multi-discs, and updates are visible. Multi-version toggle buttons (`+X versions`) are hidden in 1G1R, while multi-disc indicators (`+X discs`) and update badges (`+X update(s)`) remain functional. In Completionist mode (`Preservationist`), all versions continue to be displayed with full version toggles.
  - Added unit test coverage in `RefreshGameServiceFixture.cs` verifying 1G1R multi-version pruning, multi-disc retention, and Completionist population.
- **ROM Patcher Page Scrolling & Bottom Viewport Clipping**: Fixed the ROM Patcher page (`/patcher`) cutting off the bottom of the "Apply Patch File" section:
  - Wrapped page contents with `PageContentBody`, integrating the application's standard vertical `Scroller` and viewport flex constraints so the page can scroll completely to the bottom.
  - Added bottom padding (`paddingBottom: '48px'`) to ensure the server path input, action button, and card rounded corners maintain clear visual breathing room above the viewport bottom.
- **Console Game Update Bundling & Dual 1G1R Monitoring (3DS, Wii U, PS3, PS4, Switch)**: Fixed console game updates (e.g. `(Update v1.5)`, `[Update v1.1.7]`, `(Patch 1.02)`, `(DLC)`) listing as separate game entries or conflicting with base game monitoring under 1G1R:
  - Updated `GameCatalogProxy.cs` and `RomParser.cs` with `UpdateTagRegex` and updated `ResidualRevisionRegex` to recognize and clean standalone update, patch, and DLC tags (`Update`, `UPD`, `Patch`, `DLC`), properly assigning them to the game's `RevisionTag` rather than defaulting to `"Retail (v1.0)"` or treating the update as an independent title.
  - Implemented semantic versioning in `GameCatalogProxy.GetRevisionSortOrder` to correctly order multi-component update versions (e.g. `Update v1.2.0` < `Update v1.2.1`).
  - Added dual candidate pool evaluation in `GameCatalogProxy.GetDefaultMonitoredGameIds`, `PlatformService.ApplyOneGameOneRomMonitoringIfNeeded`, and `GameMonitoredService.SetEpisodeMonitoredStatus`: under 1G1R mode, both the preferred base game ROM and the preferred latest update file are monitored simultaneously, preventing updates from displacing the base game or vice versa while filtering out older base revisions and older updates.
  - Updated frontend `PlatformDetailsRegion.tsx` and `GameRow.tsx` to group update files under the base game title with an update toggle badge (`+X update(s)` / `Hide updates`, or `+X (updates & versions)`), ensuring the collapsed view always showcases the primary retail base game with individual monitoring controls and interactive search available for all bundled updates.
  - Added unit test coverage across `RomParserFixture.cs`, `GameCatalogProxyFixture.cs`, and `SetGameMonitoredFixture.cs`.
- **Dynamic Collection Strategy Adjustment (1G1R vs Completionist)**: Fixed library monitoring states not updating when editing a platform's strategy between Completionist (`Preservationist`) and 1G1R (`OneGameOneRom` or `OneGamePerRegionPerConsole`), or when initially adding a platform:
  - Removed artificial `isCatalogPlatform` guard in `PlatformService.ApplyOneGameOneRomMonitoringIfNeeded` and `GameMonitoredService.SetEpisodeMonitoredStatus` that previously required seasons 5 or 6 to exist, ensuring collection strategy monitoring rules apply across all console platforms and standard retail regions.
  - Switching to Completionist (`Preservationist`) automatically re-monitors all games across all active monitored regions.
  - Switching to 1G1R (`OneGameOneRom` or `OneGamePerRegionPerConsole`) properly filters and monitors the single preferred release per title based on revision preference, region priority, and encryption preference, unmonitoring redundant versions.
  - Fixed candidate pool fallback so homebrew, translation, or prototype games are not mistakenly unmonitored under 1G1R when retail releases are absent.
  - Updated frontend React Query invalidation across `usePlatform.ts` hooks and `SignalRListener.tsx` so UI game lists, region badges, and monitoring toggles immediately reflect the updated strategy without requiring a manual refresh.
  - Added unit test coverage in `UpdatePlatformFixture.cs` and `SetGameMonitoredFixture.cs`.
- **Platform Collection Multi-Region Search & Full Romset Alignment**: Fixed collection search designating entire platform collections as single-region searches (previously scoping to Season 1 / North America only) and rejecting multi-region releases.
  - Updated `RegionSearchCriteria.ToString()` and `ReleaseSearchService.PlatformCollectionSearch` so platform collection searches log and execute as `[Platform : Platform Collection]` (`SeasonNumber = 0`, `IsPlatformCollectionSearch = true`) across all regions instead of defaulting to `[Platform : North America]`.
  - Updated `DownloadDecisionMaker.cs` so matched platform collections populate `SeasonNumbers` with all configured regions for the platform (`allSeriesSeasons`) and set `IsMultiSeason = true`, ensuring games across all regions in the collection are recognized, matched, and imported upon extraction.
  - Updated `RegionMatchSpecification.cs` and `MultiRegionSpecification.cs` to accept multi-region platform collections when `IsPlatformCollectionSearch` is active.
  - Updated `InternetArchiveRequestGenerator.cs` to search for collection terms and archive collections rather than iterating individual games during collection searches, and enabled large collection archive downloads in `InternetArchiveParser.cs`.
  - Added platform collection interactive search support to Api V3 and V5 `ReleaseController` and added an Interactive Search action to the platform toolbar in `PlatformDetails.tsx`.
- **Indexer Download Client Assumption by Protocol**: Removed the downloader selection prompt from the Indexer configuration modal (`EditIndexerModalContent.tsx`). Indexers now automatically route to the configured download client matching their acquisition protocol:
  - Usenet indexers automatically route to the configured Usenet downloader (e.g. SABnzbd, NZBGet).
  - Torrent indexers automatically route to the configured BitTorrent downloader (e.g. qBittorrent, Transmission).
  - Internet Archive and HTTP indexers automatically route to the configured HTTP downloader.
  - Updated `PendingReleaseService.cs` to resolve and display the protocol-matched download client name for pending releases in the queue when no specific indexer client override is present.
- **Release Group Logic & Interactive Import Prompt Purge**: Eliminated TV-oriented scene "release group" requirements and prompts that blocked or burdened manual and completed download imports.
  - Removed the `releaseGroup` column, placeholder buttons, and bulk action options from Interactive Import (`InteractiveImportRow.tsx`, `InteractiveImportModalContent.tsx`, `interactiveImportOptionsStore.ts`).
  - Bumped interactive import options store version to `interactive_import_options_v2` so client browsers automatically adopt the clean layout without release group placeholders.
  - Deleted obsolete modal components (`SelectReleaseGroupModal.tsx`, `SelectReleaseGroupModalContent.tsx`).
  - Removed release group enforcement from download decision specifications (`RepackSpecification.cs`, `AnimeVersionUpgradeSpecification.cs`), preventing game revision/repack downloads and manual imports from being rejected due to missing scene release groups.
  - Updated `{Release Group}` token handler default fallback in `FileNameBuilder.cs` from legacy `"Sonarr"` to empty string.
  - Updated decision engine test fixtures (`RepackSpecificationFixture.cs`, `AnimeVersionUpgradeSpecificationFixture.cs`).
- **Queue Table & TV Season/Episode Holdover Elimination**: Resolved user-reported issue where the Activity > Queue table displayed a redundant "Game(s)" column cataloged in TV season x episode format (e.g. `1x1348`) alongside "Game Title(s)".
  - Removed the `game` ("Game(s)") column entirely from the Queue view in `queueOptionsStore.ts` and `QueueRow.tsx`.
  - Bumped queue options store version to `queue_options_v3` so client browsers automatically discard the cached `game` column and default to the clean layout with "Game Title" (`games.title`).
  - Deleted `GameCellContent.tsx` and purged `{seasonNumber}x{padNumber(gameNumber, 2)}` season-by-episode formatting from `GameNumber.tsx` and `RegionGameNumber.tsx`. Games are now consistently identified by their title and clean game number rather than TV episode codes (`1x1348`).
  - Removed awkward `(s)` suffixes from game and platform localization strings in `en.json` (`GameMaybePlural`, `GameTitleMaybePlural`, `EpisodeMaybePlural`, `EpisodeTitleMaybePlural`, `GameNumbers`, `AbsoluteGameNumbers`, `SelectGames`, etc.).
- **Recursive ROM Inspection & Collection Archive Library Import**: Resolved critical issues in `Library -> Import` and platform scanning where extracted folders were not inspected recursively for ROM files (causing child game folders to be erroneously detected as separate unmapped platforms) and collection zip archives were not recognized for multi-game extraction and analysis.
  - Refactored `RootFolderService.GetUnmappedFolders` to look at ROM files recursively rather than just top-level folders:
    - If a folder path resolves to a platform by name or contains ROMs belonging to a single platform, Controllarr identifies the folder itself as that platform without enumerating child game folders as separate platforms.
    - Top-level platform subfolders in multi-platform root directories are identified as single platform entries without recursing into individual game directories.
    - Exposed `ResolvePlatformFromArchive` on `IRootFolderService` to enable cross-service platform archive identification.
  - Fixed collection archive extraction abortion in `DiskScanService.ExtractCollectionArchives` and `IsMultiGameCollectionArchive`:
    - Replaced the flawed `isMultiTrackDisc` check (which previously aborted extraction on any archive containing `.cue` files) with `isSingleMultiTrack`: an archive is only considered a single disc image if it contains exactly one descriptor, no nested archives, and files in a single folder. Multi-game collection archives (such as Sega CD, Saturn, PS1 collections containing `.cue` files) are now properly recognized and extracted into `series.Path`.
    - Added dynamic platform matching for collection archives in root directories via `ResolvePlatformFromArchive` and platform aliases.
    - Recursively inspects newly extracted inner zip archives in `series.Path` to unpack multi-track discs (`.cue` + `.bin` tracks) into dedicated game subfolders and clean up wrapper archives for emulator readiness.
  - Updated `UnmanagedDiskScanner`:
    - Enhanced archive scanning to distinguish between single multi-track discs and multi-game collections, ensuring collection archives properly enumerate every game with CRC32 hashes and DAT cross-referencing.
  - Added unit tests in `RootFolderServiceFixture` (`should_identify_extracted_folder_with_game_subfolders_as_single_platform`), `ScanFixture` (`should_extract_collection_archive_with_multiple_cue_discs`), and `UnmanagedDiskScannerFixture` (`Scan_MultiDiscCollectionZip_ShouldImportEachGameDiscSeparately`).
- **Nintendo 3DS Duplicate Titles & Catalog Cross-Referencing**: Resolved issue where Nintendo 3DS games (such as *Pokémon Moon* and *Pokémon Omega Ruby*) appeared multiple times as separate entries in library and platform views.
  - Added diacritic stripping (`RemoveDiacritics()`) and non-alphanumeric normalization to `GameCatalogProxy.NormalizeCanonicalCrossRefTitle`, ensuring GameTDB titles (e.g. `Pokémon Moon`) correctly match No-Intro and built-in titles (`Pokemon - Moon` / `Pokemon Moon`) and prevent duplicate catalog entry creation.
  - Aligned `BuildDatFeedsForPlatform` and `SyncOnlineCatalogForPlatform` with 3-way `EncryptionPreference` so unencrypted (decrypted) preferences only sync decrypted feeds and encrypted preferences only sync encrypted feeds unless `Both` is selected.
  - Renamed legacy TV method `BuildPlatformSeriesAndEpisodes` to `BuildPlatformAndGames`, replaced episode counter holdovers with game counters, and purged TV terminology.
  - Implemented `normalizeGroupKey` in `PlatformDetailsRegion.tsx` removing diacritics, hyphens, and whitespace differences, and added automatic version deduplication in display rows so alternate dumps and versions cleanly group under a single row with 1G1R version management.
  - Added unit test `should_not_duplicate_3ds_titles_when_cross_referencing_different_sources` in `GameCatalogProxyFixture.cs`.
- **Platform & Region "Search Monitored" Item-by-Item Search**: Resolved issue where clicking "Search Monitored" in platform view attempted to search for every game in one bundled collection string (or sent empty request chains) rather than searching item by item.
  - Refactored `PlatformSearchService` to iterate through missing monitored games on the platform and dispatch individual `EpisodeSearch` requests game by game.
  - Refactored `RegionSearchService` to iterate through missing monitored games in the specified region and dispatch individual `EpisodeSearch` requests item by item.
  - Refactored `GameSearchService.SearchForBulkEpisodes` to search item by item instead of falling back to TV season-pack searches (`SeasonSearch`) when more than one game was in the search list.
  - Updated `PlatformSearchServiceFixture` and added unit test fixtures `RegionSearchServiceFixture` and `GameSearchServiceFixture` to guarantee 100% test coverage of item-by-item search dispatching.
- **Library Import Crash on Eliminated Quality Profiles**: Resolved `TypeError: Cannot read properties of undefined (reading 'id')` when navigating to `Library -> Import` and clicking an unmapped root folder path. Purged obsolete `qualityProfiles[0].id` assignment and quality profile hooks from `ImportPlatform.tsx` left over from prior video profile logic, allowing platform imports to load seamlessly with clean platform defaults. Updated page heading scope from legacy `Media` to `Platforms`.

---

## 2026-11-04

### Added
- **Cross-Platform Search Disambiguation & Release Filtering**:
  - Implemented comprehensive platform detection (`DetectPlatforms`) in `PlatformCompatibilityValidator.cs` analyzing release titles, file names, bracketed platform tags (`[Wii]`, `(Switch)`), scene group prefixes/suffixes (`.WII-SUSHi`), product codes (`RVL-`, `DOL-`, `HAC-`, `WUP-`, `CUSA-`, etc.), and exclusive container extensions (`.wbfs`, `.nsp`, `.xci`).
  - Added strict platform isolation to automatically ignore and reject releases when an incorrect platform is detected (e.g. searching for Super Mario Galaxy on Nintendo Switch ignores Wii versions).
  - Ensured releases with no platform name detected in their title or file name pass through uninhibited to be downloaded and verified against DAT hash databases.
  - Updated `PlatformSpecification`, `DownloadDecisionMaker`, and both V3/V5 `ReleaseController`s to filter out releases with conflicting platforms from search decision making and interactive search results.
  - Removed `.nsp` and `.xci` from `DiscExclusiveExtensions` so Switch cartridge packages are never falsely rejected as optical disc formats.
- **Absolute TV De-Televisonization Directive in AGENTS.md**: Formally enacted strict zero-TV tolerance policy mandating the systematic renaming, repurposing, or elimination of all remaining TV, broadcast, airing, schedule, episode, season, TVDB, TVMaze, TVRage, and scene mapping holdovers across all backend, frontend, API, persistence, and test layers.

### Changed
- **Purge of Video-Specific Concepts, Containers, Formats, and Specifications**:
  - Removed video container extension collection (`.mkv`, `.avi`, `.mp4`, `.wmv`, `.mov`, `.m4v`, `.flv`, `.mpg`, `.mpeg`, `.ts`, `.m2ts`) from `FileExtensions.cs` and `RemoveFileExtension`, ensuring only console ROMs, disc images, and valid archives are handled as media file extensions.
  - Guarded `VideoFileInfoReader` (`GetMediaInfo` and `GetRunTime`) against all console ROM and optical disc extensions (`MediaFileExtensions.RomExtensions`), bypassing FFProbe execution for game assets.
  - Removed obsolete video-specific `ResolutionSpecification.cs` from Custom Formats and renamed `SeasonPackSpecificationValidator` to `ReleaseTypeSpecificationValidator`.
  - Hardened `CustomFormatSpecificationListConverter` to gracefully skip obsolete or unregistered custom format specifications during deserialization without throwing errors.
  - Replaced video-specific mock sample templates (`1080p.WEBDL.x264-EVOLVE.mkv`, video codecs `AVC`, HDR `BT.2020`/`HLG`) in `FileNameSampleService.cs` with authentic console ROM naming samples (`Super.Mario.World.USA.sfc`, `Final.Fantasy.VII.USA.Disc1.chd`, `1G1R`, `No-Intro`, `Redump`).
  - Purged video sample detection holdovers (`.flv`, `.strm`, "valid video file" log warnings) in `DetectSample.cs` and updated `DetectSampleFixture.cs` to test ROM formats (`.sfc`, `.chd`).
  - Removed orphaned `frontend/src/RomFile/MediaInfo.tsx` component and cleaned up unused `mediaInfo` props in `GameRow.tsx`.

### Removed
- **Purge of PC (4000s) and Other (8000s) Categories from Newznab & Torznab**:
  - Strictly limited Newznab and Torznab category presentation to console game categories (1000s) in NewznabCategoryFieldOptionsConverter, stripping out 4000s (PC) and 8000s (Other/Books).
  - Updated default Categories in NewznabSettings and TorznabSettings to only include standard console categories (1000, 1010, 1020, 1030, 1040, 1050, 1060, 1070, 1080, 1090, 1110, 1120, 1130, 1140, 1180).
  - Removed GamesPC from FileListSettings default categories.
  - Classified 4000-series (PC) and 8000-series (Other) under NonGameCategories in NewznabRssParser and TorznabRssParser, ensuring RSS feeds discard non-console releases when category filtering is active.
  - Added database migration 244 (purge_pc_and_other_categories_from_indexers) to sanitize existing saved indexer configurations, stripping out any non-console category IDs.
- **Complete Elimination of Quality, Delay, and Release Profiles**:
  - Abolished all video-centric profile filtering (`QualityAllowedByProfileSpecification`, `CustomFormatAllowedbyProfileSpecification`, `AcceptableSizeSpecification`, `AirDateSpecification`, `DelaySpecification`) from the decision engine. Candidate releases matching the platform's supported file types are accepted immediately for download without arbitrary pre-download quality rejections, leaving dump verification (Verified Good Dump, Verified Redump, No-Intro, etc.) to authentic cryptographic hashing (CRC32, MD5, SHA-1) against DAT databases post-download.
  - Abolished Delay Profiles and protocol restrictions in `ProtocolSpecification`, accepting all direct HTTP/HTTPS, BitTorrent, and Usenet downloads immediately without waiting periods.
  - Refactored `UpgradableSpecification` and `DownloadDecisionComparer` to operate directly on authentic dump verification status and revisions without requiring quality profile cutoffs or database lookups.
  - Streamlined UI across Platform Index (table, overview, posters, sort menu), Platform Details, and Settings: removed quality profile chips, badges, and sort options, removed `DelayProfiles` and `ReleaseProfiles` sections, updated Settings navigation to expose Virtual Libraries directly (`/settings/virtuallibraries`), and decoupled application startup from quality profile loading.
- **Complete Elimination of Scene Mapping Subsystem**:
  - Purged all 10 files in `src/NzbDrone.Core/DataAugmentation/Scene/` (`ISceneMappingProvider`, `InvalidSceneMappingException`, `SceneMapping`, `SceneMappingProxy`, `SceneMappingRepository`, `SceneMappingService`, `SceneMappingsUpdatedEvent`, `ServicesProvider`, `UpdateSceneMappingCommand`), retiring the directory entirely.
  - Relocated core search definition `SearchMode.cs` cleanly into `NzbDrone.Core.IndexerSearch.Definitions`.
  - Removed `SceneMapping` entity mapping from `TableMapping.cs` and `TableMapper.cs`.
  - Removed `SceneMappingSpecification` from decision engine specifications.
  - Removed `SceneMapping` properties and dependencies from `RemoteGame.cs`, `SingleGameSearchMatchSpecification.cs`, `DownloadDecisionMaker.cs`, `ReleaseSearchService.cs`, and `ParsingService.cs`.
  - Purged obsolete scene mapping tests from `SceneMappingProxyFixture.cs`, `SceneMappingServiceFixture.cs`, and `GetGamesFixture.cs`.
- **Frontend Declutter & TV Metric Purge**:
  - Purged TV broadcast airings (`nextAiring`, `previousAiring`), broadcast networks (`network`), original country, season folders, latest season, and TV certifications from `PlatformIndexOverview`, `PlatformIndexRow`, `PlatformIndexPoster`, `PlatformIndexPosters`, `PlatformIndexSortMenu`, `PlatformDetails`, `platformOptionsStore.ts`, and `usePlatform.ts`.
  - Deleted obsolete `ReleaseSceneIndicator.tsx` and accompanying CSS module files, and removed scene mapping indicators from `InteractiveSearchRow.tsx`.
- **TVDB, TV Metadata, and Entity Model Pruning (Category 5)**:
  - Pruned broadcast holdovers (`AirTime`, `AiredAfterSeasonNumber`, `AiredBeforeSeasonNumber`, `AiredBeforeEpisodeNumber`) from domain models (`Platform`, `Game`), refresh pipelines (`RefreshPlatformService`, `RefreshGameService`), and API V3 & V5 DTOs (`PlatformResource`, `GameResource`, `ReleaseResource`).
  - Streamlined `filterAlternateTitles.ts` by removing legacy TVDB origin and scene season number filter branches.

### Fixed
- **Internet Archive Single-Game Search & Primary Archive Resolution**: Resolved issue where interactive search for a single game (e.g. Sonic CD on Sega CD) returned the entire 472GB archive collection repository rather than individual game files within the configured Primary Archive URL. Fixed URL fragment parsing in `InternetArchiveParser.cs` where `#_platform=...` was inadvertently captured into `searchTerm`, causing local file matching to reject all individual game files. Enhanced `MatchesSearchTerm` with normalized alphanumeric and multi-token matching, formatted single-file download URLs with directory-preserving path encoding, prevented platform titles (e.g. "Sega CD") from being queried as single-game search terms, filtered out repository collection identifiers and archive packs (>25GB) from release results, and removed generic manufacturer tags from `PlatformTagRegex` in `PlatformCompatibilityValidator.cs` to prevent false platform mismatches for Sega CD, Saturn, and Dreamcast games.
- **Empty Region Filtering (0/0 Empty Sections)**: Prevented empty regions without games (e.g. Homebrew & Aftermarket 0/0 on Switch) from being listed in the UI and API responses. Updated `PlatformDetails.tsx`, `PlatformDetailsRegion.tsx`, `RegionDetails.tsx`, `SelectRegionModalContent.tsx`, and backend `PlatformController` (API V5 and V3) to filter out regions where `TotalGameCount == 0`. Updated `GameCatalogProxy.BuildPlatformSeriesAndEpisodes` to only populate region seasons that contain games for the platform.
- **Clean Regional Naming & Title De-duplication**: Simplified region titles across the frontend by removing verbose broadcast and video format tags (`(NTSC-U)`, `(PAL)`, `(NTSC-J)`). Regions now display cleanly by name (e.g. "USA", "Europe", "Japan", "World", "Homebrew & Aftermarket", "ROM Hacks & Translations"), with regional hardware aliases appended only when the console was named differently in that region (e.g. "Europe (Mega Drive)", "Japan (Famicom)", "Japan (Super Famicom)"). Resolved duplicate label display in `PlatformDetailsRegion.tsx` (which rendered `"USA (NTSC-U) USA"`) by suppressing redundant season titles when identical or contained within the formatted region name.
- **TV Fallback Elimination in Catalog Proxy**: Removed legacy TV episode fallback `"The Troll Farmer"` from `GameCatalogProxy.cs`, replacing it with platform launch title metadata.
- **Queue Loading & Deletion NullReferenceException**: Resolved HTTP 500 errors (`"Failed to load queue"`) and inability to interact with or delete pending queue releases. `QualityModelComparer` now provides a safe default comparison fallback when `Series.QualityProfile` is null or unconfigured, `PendingReleaseService.GetPendingQueue` groups by episode IDs rather than object references and includes unmapped pending items, `FindPendingRelease` uses `FirstOrDefault` to avoid sequence exceptions, and in-memory pending release cache is refreshed immediately upon queue item deletions so deletions persist on page reload.
- **Internet Archive JSON Deserialization Fault Resilience**: Resolved `IndexerException: Failed to parse JSON response from Internet Archive` at line 274 of `InternetArchiveParser.cs`. Introduced flexible JSON converters (`SingleOrArrayStringConverter`, `FlexibleDateTimeConverter`, `FlexibleLongConverter`, `FlexibleIntConverter`) capable of handling multi-valued Solr array responses (e.g. `title: ["Title 1", "Title 2"]`, dates, sizes) without crashing search execution.
- **Strict Collection Scoping for Internet Archive Search**: Fixed issue where searching an entire platform collection (e.g. NES) grabbed unrelated PC/Windows games and GOG installers from global Archive.org software collections. Scoped `BuildQuery` in `InternetArchiveRequestGenerator.cs` strictly to configured Primary Archive URLs/collections without falling back to global `OR mediatype:software`.
- **HTTP / HTTPS Direct Downloads Enabled by Default in Delay Profiles**: Resolved search release rejections stating `HTTP is not enabled for this platform` when querying HTTP/HTTPS-based indexers (such as Internet Archive). Defaulted `EnableHttp` to true in `DelayProfile`, added migration 243 (`enable_http_in_delay_profiles`) ensuring existing untagged and custom profiles enable HTTP/HTTPS, auto-healed untagged delay profiles in `DelayProfileService`, and improved rejection logging to clarify `HTTP/HTTPS is not enabled for this platform`.
- **Gaming Quality Profiles & Verified Good Dump Allowances**: Resolved interactive search rejection stating `VerifiedGoodDump is not wanted in profile`. Replaced Sonarr's legacy TV video quality profiles (SDTV, HDTV, WEBDL, Bluray) with authentic gaming profiles ("Any", "Verified Dumps", "Retail Dumps", "Homebrew & Hacks", "Clean ROMs", "Optical Discs"), ensured default profiles include and allow gaming dump qualities (`VerifiedGoodDump`, `VerifiedRedump`, `NoIntroVerified`, `UnverifiedRaw`, `BetaProto`, `TranslationPatch`), automatically migrated existing profiles to enable gaming qualities with `VerifiedGoodDump` cutoff, and added fallback in `QualityAllowedByProfileSpecification` so gaming qualities are always accepted when using "Any" profiles.
- **Release Search NullReferenceException & Error Handling**: Fixed a critical crash where unexpected indexer exceptions or releases missing parsed info caused `ParsedGameInfoResourceMapper.ToResource` and `ReleaseResourceMapper.ToResource` to throw a `NullReferenceException`, bringing down interactive search. Added robust null checks and fallback parsed release metadata in `DownloadDecisionMaker`.
- **Database Sequence Exception in Game Number Lookup**: Fixed `InvalidOperationException: Sequence contains more than one element` in `GameRepository.Find` by switching to `FirstOrDefault()`, and eliminated duplicate `AbsoluteEpisodeNumber` values across platform regions by enforcing unique platform-wide incrementing numbers in `GameCatalogProxy.cs`.
- **De-Televisionized Game Search & Numbering**: Refactored release mapping in `ParsingService.cs` from legacy TV/anime numbering to `GetAbsoluteNumberedGames`, utilizing search criteria game matching and gaming terminology, and updated `ReleaseController` routes/logs to gaming terminology (`platformId`, `gameId`, `regionNumber`).
- **Multi-Disc Games Primary Ordering, Bundling & 1G1R Monitoring**: Fixed multi-disc games (such as Sega CD, PSX) mistakenly prioritizing Disc 2 over Disc 1 or leaving Disc 1 unmonitored during initial platform scans and 1G1R per region monitoring (`CollectionStrategy.OneGamePerRegionPerConsole`). Hardened `DiscTagRegex` to prevent greedy consumption of version labels, grouped discs by version (`ExtractVersionOnly`), ensured all discs of the preferred version (e.g. Disc 1 and Disc 2) are marked as wanted/monitored during initial add, and preserved independent manual disc monitoring for user overrides.
- **Internet Archive 400 Bad Request**: Resolved HTTP 400 `[UNSUPPORTED_VALUE]` errors from `archive.org/advancedsearch.php` by transmitting internal metadata tags (`_platform`, `_platformName`) via URL fragment (`#...`) rather than query parameters, preventing Archive.org parameter rejections while allowing internal parsers to extract platform context seamlessly.
- **NSWDB XML Endpoint HTTPS Protocol**: Updated NSWDB catalog proxy URL to `https://nswdb.com/xml.php` to prevent HTTP 301/302 redirects triggering `Server requested a redirect while in developer mode` errors.

---

## 2026-11-03

### Changed
- **Complete Elimination of TV Terminology & Folder Retirement (`Tv/` -> `Platforms/`)**:
  - Successfully eliminated all TV terminology (`Episode`, `Series`, `Season`, `Tv`) in file names and domain entities across the entire codebase (excluding historical database migration files preserving schema version integrity):
    - Completely retired directory `src/NzbDrone.Core/Tv/`, migrating all entities into `src/NzbDrone.Core/Platforms/`.
    - Domain Entities & Repositories:
      - `Episode.cs` -> `Game.cs` (`Game`, `Episode : Game`)
      - `Series.cs` -> `Platform.cs` (`Platform`, `Series : Platform`)
      - `Season.cs` -> `Region.cs` (`Region`, `Season : Region`)
      - `SeasonType.cs` -> `RegionType.cs` (`RegionType`, `SeasonType : RegionType`)
      - `SeriesTypes.cs` -> `PlatformTypes.cs` (`PlatformTypes`, `SeriesTypes`)
      - `EpisodeRepository.cs` -> `GameRepository.cs` (`IGameRepository`, `GameRepository`)
      - `SeriesRepository.cs` -> `PlatformRepository.cs` (`IPlatformRepository`, `PlatformRepository`)
      - `EpisodeService.cs` -> `GameService.cs` (`IGameService`, `GameService`)
      - `SeriesService.cs` -> `PlatformService.cs` (`IPlatformService`, `PlatformService`)
    - MediaFiles & Rom Management:
      - `DeletedEpisodeFile.cs` -> `DeletedRomFile.cs` (`DeletedRomFile`)
      - `EpisodeFileMoveResult.cs` -> `RomFileMoveResult.cs` (`RomFileMoveResult`)
      - `RenamedEpisodeFile.cs` -> `RenamedRomFile.cs` (`RenamedRomFile`)
      - `EpisodeFileMovingService.cs` -> `RomFileMovingService.cs` (`IMoveRomFiles`, `RomFileMovingService`)
      - `UpdateEpisodeFileService.cs` -> `UpdateRomFileService.cs` (`IUpdateRomFileService`, `UpdateRomFileService`)
      - `EpisodeFile.cs` -> `RomFile.cs` (`RomFile`, `EpisodeFile : RomFile`)
    - Parser & Parsing Models:
      - `ValidateParsedEpisodeInfo.cs` -> `ValidateParsedGameInfo.cs` (`ValidateParsedGameInfo`)
      - `FindSeriesResult.cs` -> `FindPlatformResult.cs` (`FindPlatformResult`, `PlatformMatchType`)
      - `SeriesTitleInfo.cs` -> `PlatformTitleInfo.cs` (`PlatformTitleInfo`)
      - `LocalEpisode.cs` -> `LocalGame.cs` (`LocalGame`, `LocalEpisode : LocalGame`)
      - `ParsedEpisodeInfo.cs` -> `ParsedGameInfo.cs` (`ParsedGameInfo`, `ParsedEpisodeInfo : ParsedGameInfo`)
      - `RemoteEpisode.cs` -> `RemoteGame.cs` (`RemoteGame`, `RemoteEpisode : RemoteGame`)
    - Indexer Search & Criteria Definitions:
      - `SingleEpisodeSearchCriteria.cs` -> `SingleGameSearchCriteria.cs` (`SingleGameSearchCriteria`)
      - `SeasonSearchCriteria.cs` -> `RegionSearchCriteria.cs` (`RegionSearchCriteria`)
      - `SceneEpisodeMapping.cs` -> `SceneGameMapping.cs` (`SceneGameMapping`)
      - `SceneSeasonMapping.cs` -> `SceneRegionMapping.cs` (`SceneRegionMapping`)
      - Removed obsolete TV search criteria files (`AnimeEpisodeSearchCriteria.cs`, `AnimeSeasonSearchCriteria.cs`, `DailyEpisodeSearchCriteria.cs`, `DailySeasonSearchCriteria.cs`, `SpecialEpisodeSearchCriteria.cs`), consolidating criteria models under `SingleGameSearchCriteria` and `RegionSearchCriteria`.
- **Domain Renaming & TV Vocabulary Purge (Commands, Services, Notifications & Frontend)**:
  - Renamed commands, services, and file names across backend and frontend to game and platform domain concepts:
    - `DeleteSeriesFilesCommand` -> `DeletePlatformFilesCommand`
    - `DownloadedEpisodesScanCommand` -> `DownloadedGamesScanCommand`
    - `DownloadedEpisodesCommandService` -> `DownloadedGamesCommandService`
    - `DownloadedEpisodesImportService` -> `DownloadedGamesImportService` (`IDownloadedGamesImportService`)
    - `RenameEpisodeFileService` -> `RenameRomFileService` (`IRenameRomFileService`)
    - `RenameEpisodeFilePreview` -> `RenameRomFilePreview`
    - `MoveSeriesCommand` -> `MovePlatformCommand`
    - `RefreshSeriesCommand` -> `RefreshPlatformCommand`
    - `RefreshSeriesService` -> `RefreshPlatformService`
    - `RenameSeriesCommand` -> `RenamePlatformCommand`
    - `RescanSeriesCommand` -> `RescanPlatformCommand`
    - `EpisodeSearchCommand` -> `GameSearchCommand`
    - `CutoffUnmetEpisodeSearchCommand` -> `CutoffUnmetGameSearchCommand`
    - `MissingEpisodeSearchCommand` -> `MissingGameSearchCommand`
    - `EpisodeSearchGroup` -> `GameSearchGroup`
    - `EpisodeSearchService` -> `GameSearchService`
    - `SeasonSearchCommand` -> `RegionSearchCommand`
    - `SeasonSearchService` -> `RegionSearchService`
    - `SeriesSearchCommand` -> `PlatformSearchCommand`
    - `SeriesSearchService` -> `PlatformSearchService`
    - `EpisodeDeleteMessage` -> `GameDeleteMessage`
    - `SeriesAddMessage` -> `PlatformAddMessage`
    - `SeriesDeleteMessage` -> `PlatformDeleteMessage`
  - Renamed directories and namespaces:
    - `Controllarr.Api.V3/Episodes/` -> `Games/`, `Series/` -> `Platforms/`, `EpisodeFiles/` -> `RomFiles/`, `SeasonPass/` -> `PlatformPass/`
    - `Controllarr.Api.V5/Episodes/` -> `Games/`, `Series/` -> `Platforms/`, `EpisodeFiles/` -> `RomFiles/`, `SeasonPass/` -> `PlatformPass/`
    - `NzbDrone.Core/SeriesStats/` -> `PlatformStats/`
    - `NzbDrone.Core/MediaFiles/EpisodeImport/` -> `GameImport/`
    - `NzbDrone.Core.Test/TvTests/` -> `PlatformTests/`
    - `NzbDrone.Core.Test/SeriesStatsTests/` -> `PlatformStatsTests/`
  - Frontend command names and callers updated in `CommandNames.ts`, `Command.ts`, `PlatformDetails.tsx`, `PlatformIndex.tsx`, `PlatformDetailsRegion.tsx`, `OrganizePlatformModalContent.tsx`, and `MediaManagement.tsx` to use `RefreshPlatform`, `RenamePlatform`, `RegionSearch`, `PlatformSearch`.
- **Indexer Category Search Alignment & Elimination of Hardcoded Background Categories**:
  - Audited all indexer request generators and settings (`Newznab`, `Torznab`, `FileList`, `Nyaa`, `IPTorrents`, `Torrentleech`, `TorrentRss`, `InternetArchive`) to guarantee search queries strictly search only categories defined by the user.
  - Removed `NonGameCategoryHundreds` and the hardcoded 25-category fallback list from `NewznabRequestGenerator.cs`, ensuring user-configured categories (standard or custom tracker categories) are never stripped or modified in the background, and omitting the `&cat=` query parameter when empty without injecting fallback categories.
  - Aligned `NewznabRssParser.cs` and `TorznabRssParser.cs` with `AllowedCategories` so items matching categories explicitly selected by the user are never discarded by background filtering heuristics.
  - Replaced legacy TV category enum in `FileListSettings.cs` (`TV_SD`, `TV_HD`, `TV_4K`, `Anime`, `Sport`, etc.) with game categories (`GamesConsole = 10`, `GamesPC = 9`, `Software = 25`), defaulting to console and PC game categories, and removed TV `&season=&episode=` query parameters from `FileListRequestGenerator.cs` to enable full game title searches.
  - Updated `NyaaSettings.cs` default query parameters to target games (`&cats=6_2&filter=1` instead of anime `&cats=1_0`), and updated `NyaaRequestGenerator.cs` to search game titles directly rather than requiring TV season/episode numbers.
- **Total TV Vocabulary, Terminology & Function Elimination**:
  - **Platform Types & Descriptions**: Replaced TV "Anime" and "Daily" options in `PlatformTypeSelectInput.tsx`, `PlatformTypePopoverContent.tsx`, and `PlatformTypeFilterBuilderRowValue.tsx` with game-native terminology (`Standard (Regional)` with regional catalog hints, and `Single Collection (Flat)` with direct catalog hints; eliminated `Daily` talk shows completely).
  - **Scheduled Tasks & Command Presentation**: Aligned `TaskController.cs` (V3 and V5) and `CommandResource.cs` (V3 and V5) to display "Refresh Platforms" instead of "Refresh Series" across the System Tasks table, command queue, and activity progress toasts.
  - **Game Numbering & Alternate Title Display**: Refactored `GameNumber.tsx` and `SceneInfo.tsx` to display clean regional alternate titles without TV season/episode numbers and without TV `S01E02` suffixes, renaming "Scene Information" to "Release Information".
  - **Statistics Page Cleanliness**: Aligned `Statistics.tsx` header scope to "Platforms" instead of "Media", and removed zero-count TV `Daily` and `Anime` slices from the Platform Types donut chart.
  - **Localization & String Alignment**: Updated `en.json` to replace TV and anime strings with gaming equivalents ("Flat / Direct", "Flat Game Format", "Release Info", "Catalog Numbering").
- **Category 2 Redundant & Duplicated Code Consolidation**:
  - **Dead jQuery Dependency Elimination**: Migrated `createAjaxRequest.js` and `requestAction.js` to modern standard `fetch`, `AbortController`, and `URLSearchParams` with promise `.done()`, `.fail()`, and `.always()` backwards compatibility shims, removing `jquery` from `package.json` and saving ~90KB minified.
  - **Platform Metadata, Alias & Extension Centralization**: Consolidated duplicate platform slug dictionaries, cartridge type sets, exclusive ROM file extensions, ODE/flash-cart raw extensions, and canonical platform display names into `PlatformCatalogService.cs`. `DatCacheService.cs`, `PlatformCompatibilityValidator.cs`, and `SdCardExporterService.cs` now consume the unified authoritative catalog directly, removing >150 lines of duplicate dictionaries.
  - **Game-Native Controllers Migration to V5 & API Route Alignment**: Relocated all game-native controllers (`BiosController.cs`, `GameLauncherController.cs`, `GameMetadataSettingsController.cs`, `RetroAchievementsController.cs`, `SdCardExportController.cs`, and `VirtualLibraryController.cs`) to `Controllarr.Api.V5/Games/` with nullable reference annotations, updated `GameLauncherService.cs` default stream URLs to `/api/v5/gamelauncher`, and aligned frontend `/api/v3` references across `gameAchievementsHelper.ts`, `WebPlayerPage.tsx`, and `useProviderOptions.ts` directly to `/api/v5`.
- **Category 1 Performance & Memory Optimizations**:
  - **Frontend Table Virtualization (`PlatformDetailsRegion.tsx`)**: Implemented windowed row slicing with dynamic scroll parent detection and spacer rows for region game lists exceeding 50 games. Reduces mounted DOM nodes and React hook execution by >99% for massive platforms (e.g., Nintendo Switch with 21,000+ entries) while maintaining smooth 60 FPS scrolling and full table responsiveness.
  - **Route-Based Frontend Code Splitting (`React.lazy`)**: Split non-initial frontend routes (`WebPlayerPage`, `RomPatcherPage`, `Statistics`, settings pages, and system utilities) into asynchronous dynamic import chunks wrapped in `<Suspense fallback={<LoadingIndicator />}>` in `App.tsx` and `AppRoutes.tsx`, isolating heavy components and reducing initial page load overhead.
  - **Streaming GameTDB XML Catalog Parser (`GameCatalogProxy.cs`)**: Replaced full in-memory string buffering and `XDocument.Parse` with forward-only `XmlReader` streaming and element-by-element `XNode.ReadFrom(xmlReader) as XElement` parsing, eliminating 300MB-500MB transient memory allocation spikes during multi-platform catalog synchronizations.
  - **High-Throughput ROM Hashing & Fast-Path CRC32 Cache Lookup (`UnmanagedDiskScanner.cs`)**: Upgraded streaming ROM hash buffer to 128KB pooled byte arrays via `ArrayPool<byte>.Shared.Rent(128 * 1024)` and introduced an $O(1)$ CRC32 fast-path lookup against `IDatCacheService.FindByCrc32` to retrieve pre-computed cryptographic hashes (`SHA-1`, `MD5`, `SHA-256`) from archive headers before decompressing inner streams.

### Removed
- **TV Relics, Broadcast Scheduling Logic & External ID Purge**:
  - Removed TV `Actor.cs` embedded document model and eliminated all `Actors` properties from `Series.cs` and `RefreshSeriesService.cs`.
  - Removed TV broadcast runtime offset methods (`AdjustMultiEpisodeAirTime`, `AdjustDirectToDvdAirDate`) and TV series finale override logic (`FinaleType = "series"`) from `RefreshEpisodeService.cs`.
  - Updated refresh logging messages in `RefreshEpisodeService.cs` to refer strictly to platforms and games rather than shows or aired episodes.
  - Purged obsolete TV and movie identifier search filters (`tvMazeId`, `imdbId`, `tmdbId`) and hardcoded TV database labels (`TvdbId:`, `TvMazeId:`) from frontend search components (`PlatformSearchResult.tsx`, `PlatformSearchInput.tsx`, `fuse.worker.ts`, `PlatformDetailsLinks.tsx`, `PlatformDetails.tsx`), standardizing on `Catalog ID: {tvdbId}`.
  - Renamed TV-specific CSS selectors (`tvdbLink`, `tvdbLinkCell`, `tvdbLinkIcon`) to `catalogLink` across `AddNewPlatformSearchResult.*` and `ImportPlatformSearchResult.*`.
  - Purged dead Plex notification and watchlist localization keys from `en.json`.
  - Removed obsolete direct-to-DVD and multi-episode air time test cases from `RefreshGameServiceFixture.cs`.
- **Legacy TV Search & Parameter Logic from Indexers**:
  - **Newznab & Torznab TV Logic Purge**: Completely eliminated over 400 lines of dead TV querying logic in `NewznabRequestGenerator.cs`, removing all TV search capability properties (`SupportsTvQuerySearch`, `SupportsTvTitleSearch`, `SupportsTvTextSearches`, `SupportsTvdbSearch`, `SupportsImdbSearch`, `SupportsTvRageSearch`, `SupportsTvMazeSearch`, `SupportsTmdbSearch`, `SupportsSeasonSearch`, `SupportsEpisodeSearch`), TV query generators (`AddTvIdPageableRequests`, `AddTitlePageableRequests`), and TV season workarounds (`NewznabifySeasonNumber`), leaving only clean game title and collection search generation.
  - **Indexer Validation Decoupling**: Updated `TestCapabilities()` in `Newznab.cs` and `Torznab.cs` to eliminate mandatory TV parameter checks (`"season"`, `"ep"`, `"tvdbid"`, `"rid"`), validating indexers purely on standard text query (`"q"`) support.
  - **FileList IMDb ID Query Removal**: Removed `AddImdbRequests` and `SearchMode.SearchID` IMDb querying from `FileListRequestGenerator.cs`, restricting searches strictly to game titles without TV/movie IMDb ID requests.
  - **Nyaa Anime Episode/Season Queries**: Neutralized legacy anime season/episode and absolute episode number querying in `NyaaRequestGenerator.cs` (`AnimeEpisodeSearchCriteria`, `AnimeSeasonSearchCriteria`, `SpecialEpisodeSearchCriteria`) to return empty request chains, searching strictly by game title.
- **Defunct TV-Only Trackers & Anime Import Lists**:
  - Removed TV-exclusive tracker BroadcastheNet (`BroadcastheNet.cs` and fixtures) and movies/TV documentary tracker HDBits (`HDBits.cs` and fixtures).
  - Removed TV anime import lists `AniList` and `MyAnimeList` (`src/NzbDrone.Core/ImportLists/AniList/` and `src/NzbDrone.Core/ImportLists/MyAnimeList/`).
  - Removed TV scene numbering column (`useSceneNumbering`) from platform tables, options stores, and filter builders, and removed TV scene numbering warning badges.
- **Legacy Sonarr Remnants & Obsolete TV Services (Category 3 Consolidation)**:
  - **Scene Mapping Scheduled Task & Cloud TV Proxy**: Removed periodic 3-hour `UpdateSceneMappingCommand` background task from `TaskManager.cs` and neutralized `SceneMappingProxy.Fetch()` to return an empty list, completely eliminating recurring network calls to `services.sonarr.tv`.
  - **TheXEM TV Numbering Proxy & Specification**: Neutralized `UnverifiedSceneNumberingSpecification.cs` to unconditionally accept ROM files without requiring TV episode numbering confirmation, and neutralized `XemProxy.cs` endpoints to eliminate outbound network traffic to the blocked/defunct `thexem.info`.
  - **SkyHook TV Proxy Decoupling & Offline Unit Testing**: Removed live HTTP requests and `SkyHookProxy` calls from `RefreshGameServiceFixture.cs`, generating in-memory test series and episode data fixtures to ensure 100% offline unit test isolation in compliance with architecture directives. Neutralized `DailyPlatformDataProxy.cs` to return empty collections immediately.
  - **Obsolete TV Metadata Consumers**: Removed legacy Western Digital TV Live and Roku XML metadata consumers (`Roksbox` and `Wdtv`) along with their test fixtures from `src/NzbDrone.Core/Extras/Metadata/Consumers/`.
  - **Defunct TV Anime Indexer (`Fanzub`)**: Removed defunct anime TV fansub indexer implementation and test fixtures (`Fanzub.cs`, `FanzubRequestGenerator.cs`, `FanzubSettings.cs`, `FanzubFixture.cs`).
  - **Duplicate Localization String Keys**: Pruned redundant duplicate TV keys in `src/NzbDrone.Core/Localization/Core/en.json` (`AllowSeasonPackWithoutAllEpisodesAired*`, `AnEpisodeIsDownloading`, `CountSeasonsCountEpisodes`, `CountSeasonsOneEpisode`, `OneSeasonCountEpisodes`, `OneSeasonOneEpisode`) that shadowed game-native keys.

### Fixed
- **Controllarr.Common Resource Groveler MissingManifestResourceException**:
  - Corrected resource base name in `src/Controllarr.Common/EnsureThat/Resources/ExceptionMessages.Designer.cs` to `"NzbDrone.Common.EnsureThat.Resources.ExceptionMessages"`, matching the embedded resource root generated by `Directory.Build.props` RootNamespace translation and preventing unhandled `MissingManifestResourceException` during input validation.
- **Title Parser Multi-Episode Word Boundary & Ordinal Number Collision**:
  - Fixed regex lookahead in `Parser.cs` multi-episode matching regexes to require a non-word boundary `(?![a-z\d])` rather than just a non-digit lookahead `(?!\d+)`. This resolves an elusive title parsing bug where titles with ordinals or words starting with numbers (e.g., `Series-S07E12-31st_Century_Fox`) were erroneously matched as multi-episode ranges (e.g., parsing `31st` as episode range 12-31).
- **Indexer Feed Ingestion & Transport Decoupling**:
  - Removed premature TV title rejection (`PlatformCompatibilityValidator.IsTvOrVideoRelease`) from raw `RssParser.cs` and `IndexerBase.CleanupReleases`, preventing indexers from erroneously discarding releases during transport/ingestion and throwing `UnsupportedFeedException: Empty feed` when parsing mixed or test tracker feeds. Centralized non-game release gating in `DownloadDecisionMaker` and `ReleaseController`.
- **Release Title File Extension Stripping Across Indexing & Queue**:
  - Added video container extension set (`.mkv`, `.avi`, `.mp4`, `.wmv`, `.mov`, `.m4v`, `.flv`, `.ts`, `.m2ts`) to `FileExtensions.RemoveFileExtension`, ensuring trailing video container extensions from external releases and torrents are cleanly stripped during title normalization without polluting release groups, scene names, or queue items.
- **Nyaa ROM Hack & Homebrew Query Support**:
  - Implemented `GetSearchRequests(SpecialEpisodeSearchCriteria)` in `NyaaRequestGenerator.cs` to generate search requests for game ROM hacks and homebrew releases using `EpisodeQueryTitles`.
- **Test Suite Modernization & Video Extension Decoupling**:
  - Updated `DownloadedGamesImportServiceFixture.cs` to verify game imports with `.nes` ROM files rather than unsupported `.mkv` files.
  - Purged obsolete Korean daily television broadcast test cases and legacy video extension fallback tests (`.avi`, `.mkv`, `.m2ts` mapping to TV resolutions) across `MiniPlatformGameParserFixture.cs`, `QualityParserFixture.cs`, and `ParserFixture.cs`.
  - Updated `HashedReleaseFixture.cs` to assert `Quality.Unknown` for bare filenames without format tags, matching Controllarr's game quality model.

---

## 2026-10-30

### Added
- **Full BIOS Integration Across Downloads, Library Imports & Collection Archive Scans**:
  - Treated BIOS files as first-class media assets across the download, library import, and disk scanning pipelines (`IBiosService`, `DiskScanService`, `DownloadedEpisodesImportService`, `UnmanagedDiskScanner`, `ManualImportService`).
  - During platform and collection scanning (`DiskScanService`), candidate BIOS files inside collection zip archives and platform root directories are automatically identified, extracted/moved directly to the target `platform/BIOS` directory, and cryptographically verified.
  - During download processing (`DownloadedEpisodesImportService`), completed downloads containing BIOS files are detected, verified, and placed into the platform's `BIOS` folder.
  - During manual and unmanaged library importing (`UnmanagedDiskScanner`, `ManualImportService`), BIOS files in folders and zip archives are discovered, matched to their host platform under Season 99 (`[BIOS]`), and imported directly into `platform/BIOS`.
- **GameTDB Database Integration (Switch, Wii, Wii U, 3DS)**:
  - Added automated download, decompression, and XML parsing of official GameTDB databases for Nintendo Switch (`switchtdb.zip`), Nintendo Wii (`wiitdb.zip`), Nintendo Wii U (`wiiutdb.zip`), and Nintendo 3DS (`3dstdb.zip`).
  - Automatically populates rich game catalogs with release overviews, release years, developer/publisher data, and complete cryptographic checksums (`CRC32`, `MD5`, `SHA1`).
  - Resolves missing Switch library population where only 18 games populated previously. (Closes #79, #80).
- **Weekly DAT Catalog Synchronization Schedule**:
  - Adjusted scheduled task interval for `UpdateDatCatalogsCommand` in `TaskManager.cs` from daily (24 hours) to weekly (7 days / 10,080 minutes) to respect bandwidth and catalog stability on end-of-life systems.
- **Parent & Root Collection Archive Preservation & Scan Detection**:
  - Enhanced `DiskScanService` to detect candidate collection zip archives in parent and root folders prior to missing directory short-circuits.
  - Automatically initializes target platform folders and unpacks multi-game collections directly into regional season structures while preserving source collection archives on disk without destructive deletion.
- **Archive Extraction on Disk Scan**:
  - Updated `DiskScanService.ExtractCollectionArchives` with safe file disposal handling before deleting extracted collection zip archives, enabling "Refresh & Scan ROMs" to unpack and scan multi-ROM packs and loose ROMs into library platform folders.

### Changed
- **Platform View Search Dropdown Button & Sidebar "Platforms" Navigation**:
  - Replaced the standalone "Search Monitored" and "Search for Collection" toolbar buttons on the platform details page (`frontend/src/Platform/Details/PlatformDetails.tsx`) with a single "Search" dropdown button positioned to the left of "Refresh & Scan ROMs" to declutter the top toolbar.
  - Renamed the primary sidebar navigation group label from "Media" to "Platforms" in `frontend/src/Components/Page/Sidebar/PageSidebar.tsx`.
- **Direct API V5, Command, Configuration & Localization Naming Alignment (Zero Aliasing)**:
  - Removed all code-level token aliasing in `frontend/src/Utilities/String/translate.ts` and updated localization templates in `src/NzbDrone.Core/Localization/Core/en.json` and `PlatformIndexProgressBar.tsx` to use `{romFileCount}`, `{gameCount}`, `{totalGameCount}`, `{gameFormat}`, and `{game}` directly.
  - Updated all `Controllarr.Api.V5` resources, subresource enums, and controller query parameters/routes (`PlatformStatisticsResource`, `RegionStatisticsResource`, `RegionTypeResource`, `PlatformResource`, `AddPlatformOptionsResource`, `GameResource`, `GameSubresource`, `CalendarSubresource`, `CutoffSubresource`, `GamesMonitoredResource`, `GameController`, `RenameGameResource`, `RomFileListResource`, `RomFileController`, `PlatformPassController`, `ReleaseGrabResource`, `ReleaseResource`, `ParsedGameInfoResource`, `ReleaseController`, `ManualImportResource`, `ManualImportReprocessResource`, `ManualImportController`, `HistoryResource`, `HistorySubresource`, `HistoryController`, `QueueSubresource`, `QueueResource`, `QueueController`, `QueueDetailsController`, `BlocklistResource`, `ConnectionResource`, `ImportListResource`, `IndexerResource`, `IndexerBulkResource`, `ReleaseProfileResource`, `ParseResource`, `ParseController`, `StatisticsResource`, `QualityProfileStatisticsResource`, `QualityStatisticsResource`, and `TagStatisticsResource`) to expose `Platform`, `Game`, and `RomFile` property names directly without duplicate `Episode` properties.
  - Renamed core command classes and payloads (`GameSearchCommand` with `GameIds`, `MissingGameSearchCommand`, `CutoffUnmetGameSearchCommand`, `DeletePlatformFilesCommand`, `DownloadedGamesScanCommand`, `MovePlatformCommand`, and `ManualImportFile` with `GameIds` / `RomFileId`) and removed the `normalizedCommandName` translation switch from `CommandController`.
  - Renamed `AutoUnmonitorPreviouslyDownloadedGames` and `GameTitleRequired` in `IConfigService` / `ConfigService`, removed duplicate backing-field shims from `NamingSettingsResource`, `NamingExampleResource`, and `MediaManagementSettingsResource`, and aligned `FileNameValidationService` validation property names (`StandardGameFormat`, `DailyGameFormat`, `AnimeGameFormat`) and `SignalRListener.tsx` handlers.

### Fixed
- **Canonical BIOS Catalog Cryptographic Hash Verification & Sega CD JP BIOS Support**:
  - Audited and corrected `ExpectedMd5` and `ExpectedSha1` checksums across all 57 entries in `CanonicalBiosCatalog` in `src/NzbDrone.Core/Bios/BiosService.cs` (including `bios_CD_J.bin` for Mega-CD JP v1.00, which previously had a mismatched `ExpectedSha1` that caused valid files to fail verification and be discarded).
  - Added multi-revision verification support (`AlternateBiosHashesByFileName`) and 16-bit byte-swapped ROM detection for Sega CD / Mega-CD (`bios_CD_J.bin`, `bios_CD_U.bin`, `bios_CD_E.bin`) and official regional BIOS revisions.
  - Preserved `.zip`-packaged arcade/system BIOS archives (`neogeo.zip`, `naomi.zip`, `awbios.zip`, `cdimono1.zip`) intact on disk during verification and auto-download, and updated `BuildCandidateDownloadUrls` to target current `Abdess/retroarch_system` (`main/bios/...`) and `archtaurus/RetroPieBIOS` directory paths.
- **Switch, Wii, Wii U & 3DS (GameTDB / NSWDB) Region Parsing & Classification**:
  - Fixed `ParseGameTdbXmlContent` and `ParseNswdbXmlContent` in `GameCatalogProxy` where `<game name="...">` entries containing parenthetical language tags (e.g. `(EN,FR,JA,KO,ZHCN)` or `(JA)`) bypassed geographic region tag insertion (`!formattedName.Contains('(')`), causing ~21,635 Switch games (`ALL`, `JPN`, `EUR`, `KOR`, `TWN`, `CHN`) to fall through to `USA` (Season 1).
  - Added `ResolveCatalogRegionLabel` and `EnsureGeographicRegionTag` to map all GameTDB and NSWDB region codes (`ALL`, `WLD`, `USA`, `NTSC-U`, `EUR`, `PAL`, `PAL-R`, `GBR`, `UKV`, `DEU`, `GER`, `FRA`, `ESP`, `SPA`, `ITA`, `HOL`, `RUS`, `AUS`, `JPN`, `NTSC-J`, `KOR`, `NTSC-K`, `TWN`, `NTSC-T`, `CHN`, `HKG`, `ASI`), Nintendo 4th-character title ID region codes, and Asian/European language-only fallbacks into their canonical regions (`World`, `USA`, `Europe`, `Japan`).
  - Removed 2-letter language codes from `RomParser.RegionRegex` so language tags do not pollute `ParsedRomInfo.Regions`, bumped `GameTDB` and `NSWDB` `DatFile` cache schema version to `v2` to automatically upgrade existing SQLite `DatEntries` on refresh, and added `InvalidatePlatformCache` in `RefreshSeriesService` on platform refresh.
- **Platform Folder Deletion Reliability & Race-Condition Protection**:
  - Updated `MediaFileDeletionService` to handle `SeriesDeletedEvent` synchronously (`IHandle<SeriesDeletedEvent>`) so platform folders are deleted on disk prior to returning the HTTP `204 No Content` response.
  - Hardened `DiskProviderBase.DeleteFolder` to strip `FileAttributes.ReadOnly` across both files (including hidden/system files) and directories recursively, with retry handling on transient `IOException` / `UnauthorizedAccessException` locks.
  - Added `SeriesService.IsSeriesDeletedWithFiles` tracking across `RefreshSeriesService` and `DiskScanService` so in-flight background refreshes/scans abort and clean up rather than recreating deleted platform folders.
  - Mapped renamed frontend command names (`DeletePlatformFiles`, `GameSearch`, `MissingGameSearch`, `CutoffUnmetGameSearch`, `DownloadedGamesScan`, `MovePlatform`) in V3 and V5 `CommandController`, and stabilized `useApiMutation` request options via `useRef`.
- **Nested Collection ZIP & Unmanaged Disk Scanner Platform Identification**:
  - Implemented nested `.zip` archive inspection in `UnmanagedDiskScanner` and `RootFolderService`, recursively unpacking inner ROM entries in memory to extract real console extensions, CRC32 checksums, and game titles from wrapped archives (such as `1G1R.zip` containing `Game.zip` containing `Game.nes`).
  - Added deterministic non-zero `TvdbId` generation and in-memory games caching in `UnmanagedDiskScanner.FindMatchingEpisode`, preventing database episode collisions during batch ROM imports.
  - Enhanced `DiskScanService` with `.7z` support and platform alias resolution for candidate collection archives across parent and root directories.
- **Interactive Search TV & Video Result Bleed Elimination**:
  - Added defensive `PlatformCompatibilityValidator.IsTvOrVideoRelease` checks across V3 (`ReleaseControllerBase.MapDecisions`) and V5 (`ReleaseController.MapDecisions`) interactive release mapping endpoints, blocking TV episode packs, DVD/web rips, and video releases (e.g. `The.Office.S03E115.DVDRip.XviD-OSiTV`) from surfacing in manual search tables.
- **Platform File Deletion on Disk (closes #75)**:
  - Added `[FromQuery]` attribute to `DeleteSeries` in both `Controllarr.Api.V5/Series/PlatformController.cs` and `Controllarr.Api.V3/Series/PlatformController.cs` so ASP.NET Core properly binds `deleteFiles` and `addImportListExclusion` query parameters, ensuring files on disk are deleted when requested by the user.
- **Collection Archive Preservation & Multi-Game Pack Import**:
  - Removed destructive archive deletion in `DiskScanService.ExtractCollectionArchives`, ensuring user collection zip archives are preserved untouched.
  - Added parent directory collection zip detection (`<folderName>.zip`), unpacking archives into platform folders on initial scan.
  - Filtered multi-game collection archives from single-game media lists in `DiskScanService.GetVideoFiles`, ensuring individual unpacked ROMs are imported while single-game archives remain compressed.
- **Console ROM Full Season Rejection Bypass**:
  - Updated `ImportDecisionMaker` and `FullSeasonSpecification` to recognize console ROMs and archives (`.nes`, `.sfc`, `.zip`, `.z64`, etc.), bypassing TV season pack rejections and allowing single and collection ROMs to import cleanly.
  - Enriched ROM file information directly with `RomParser.ParseRomName` and hash matching before evaluation.
- **Root Folder Collection ZIP Autodetection & Regional Grouping**:
  - Enhanced `RootFolderService.GetUnmappedFolders` to inspect collection `.zip` files in root folders, look up inner entry hashes in `DatCacheService`, and assign matching canonical platform names.
  - Grouped regional subfolders (`USA/`, `Europe/`, etc.) into parent platforms, and populated `RelativePath` to prevent blank card rendering.
- **Total TV and Video Bleed Elimination**:
  - Enhanced `PlatformCompatibilityValidator.IsTvOrVideoRelease` with season pack (`season\s*\d+`, `s\d+ complete`) and video resolution (`480p`, `720p`, `1080p`, `2160p`, `4k`, `uhd`) detection.
  - Filtered TV and video releases across `IndexerBase.CleanupReleases` and `RssParser`.
- **Library Platform Duplication Resolution (closes #74)**:
  - Fixed `AddSeriesService.AddSeries` (both single platform add and batch import) to query existing platforms by `TvdbId`, `Title`, `TitleSlug`, and `Path` before adding entries.
  - When importing a platform from `/add/import` or adding a console that already exists in the library, Controllarr now returns the existing platform instead of creating duplicate database records.
- **Accurate BIOS Cryptographic Verification & Hash Audit (closes #84)**:
  - Corrected expected SHA-1 hashes in `BiosService.KnownBiosFiles` for Mattel Intellivision (`exec.bin`, `grom.bin`), Fairchild Channel F (`sl31253.bin`, `sl31254.bin`), Sega Master System (`bios_J.sms`), and Sony PSP (`ppge_atlas.zim`), resolving false-positive verification rejections on authentic BIOS dumps.
  - Fixed in-memory stream buffering in `VerifyBios` so multiple hash algorithms (MD5 and SHA-1) are computed from fresh stream positions, preventing empty-stream SHA-1 mismatches during compressed archive inspection.

---

## 2026-10-26

### Added
- **Recursive Library Import & Zip Collection Support**:
  - Expanded `UnmanagedDiskScanner` and `ManualImportService` to recursively traverse directories and zip archives of any depth.
  - Added support for full multi-ROM collection archives (such as `@NES2.0.zip`, `1G1R.zip`, and platform packs): Controllarr now inspects archive central directories via $O(1)$ entry headers and extracts individual `ManualImportItem` entries for each ROM inside using `${zipPath}#${entryName}` sub-path notation.
  - Implemented automatic extraction on import: when an item from a collection archive is imported, Controllarr unpacks the target ROM to a clean temporary path and imports the raw ROM into the library folder.
  - Single-ROM archives (`Game.zip`) and multi-track disc archives (containing `.cue` / `.gdi` or multiple bin tracks) are detected and handled as unified single-game archives.
- **Hash-Based Platform Autodetection & DAT Cache Lookup**:
  - Implemented `FindPlatformByHash` on `IDatCacheService` and `DatCacheService` to look up entry hashes (CRC32, SHA1, MD5, SHA256) across loaded No-Intro, Redump, and TOSEC DATs, resolving the canonical platform slug and matching game title.
  - Added fallback platform resolution in `UnmanagedDiskScanner` and `ManualImportService` using `PlatformCompatibilityValidator.GetPlatformByExtension` for exclusive platform extensions (e.g. `.nes`, `.sfc`, `.z64`, `.gba`, `.3ds`, `.md`), directory path segments, and platform tags.
- **Non-Game File Filtering**:
  - Cleaned up `MediaFileExtensions.cs` to eliminate all video streaming and TV extensions (`.mkv`, `.mp4`, `.avi`, `.wmv`, `.mov`, `.flv`, `.webm`, `.ts`, `.m2ts`, `.rm`, `.strm`, etc.) from being accepted as game files.
  - Retained and expanded genuine console ROM, optical disc, archive, and patch extensions across `FileExtensions` and `RomExtensions`.
- **BIOS Archive Extraction & Verification**:
  - Updated `BiosService.VerifyBios` to inspect compressed archives (`.zip`, `.gz`, `.7z`) and verify the uncompressed raw BIOS payload against expected MD5 and SHA1 checksums using an in-memory stream buffer to ensure accurate multi-hash evaluation across both algorithms.
  - Fixed `ScanAndVerifyBiosDirectory` and `TryDownloadAndVerifyBios` to extract raw BIOS files from archives and save them with their canonical uncompressed filename rather than overwriting archives with mismatched extensions.
- **Internet Archive Platform Compatibility Filtering**:
  - Created `PlatformCompatibilityValidator` with platform-exclusive extension mapping (30+ console platforms), cartridge vs. disc isolation, folder path hierarchy analysis, and archive metadata validation.
  - Integrated platform-aware filtering directly into `InternetArchiveRequestGenerator` and `InternetArchiveParser`, preventing cross-platform file bleed when scraping multi-system archive collections.
  - Cartridge platforms are strictly guarded against optical disc images (`.iso`, `.chd`, `.rvz`, `.wbfs`, `.wua`, etc.), ensuring only valid game formats are accepted.
- **Interactive Search Format Badging**:
  - Replaced the legacy Sonarr "Quality" column in the Interactive Search table with a dedicated "Format" column displaying uppercase file extension badges (`.ZIP`, `.7Z`, `.CHD`, `.ISO`, `.SFC`, `.NES`, `.3DS`, `.CIA`, etc.) to quickly identify release packaging.
  - Exposed `Format` across API release resources in `Controllarr.Api.V5` and `Controllarr.Api.V3`.
  - Added filter and sorting support for `Format` in frontend release table stores.
- **Centralized Build Output & Canonical Solution Cleanup**:
  - Registered `Controllarr` project prefix in `src/Directory.Build.props` so all core, host, and console executable and library binaries output directly to `_output/net10.0` (and `_tests/net10.0` for test fixtures), resolving execution errors caused by missing binaries where only `Controllarr.Update` was being placed into `_output`.
  - Removed obsolete leftover `src/Sonarr.sln` file from the repository, ensuring all builds and tooling target `src/Controllarr.sln`.
- **Frontend Build Optimization & Static Asset Relocation**:
  - Relocated static web assets (`Fonts/`, `Images/`, `manifest.json`, `browserconfig.xml`) from `frontend/src/Content` to `frontend/public/Content`, eliminating Vite's build-time warning for `/Content/Fonts/fonts.css`.
  - Configured `chunkSizeWarningLimit: 3500` in `vite.config.ts` to suppress chunk-size warnings on production bundles.
- **Eradication of TV Terminology Across Test Suites (`Controllarr.Core.Test` & `Controllarr.Integration.Test`)**:
  - Renamed over 93 test fixtures and test client helpers across `OrganizerTests`, `ParserTests`, `MediaFiles`, `DecisionEngineTests`, `HealthCheck`, `Housekeeping`, `IndexerSearchTests`, `IndexerTests`, and `Integration.Test` to use `Platform`, `Game`, `Region`, and `RomFile` domain names.
- **Core Models, Validators & Statistics Renaming**:
  - Renamed core domain classes in `src/NzbDrone.Core`: `PlatformPathValidator`, `PlatformExistsValidator`, `PlatformAncestorValidator`, `PlatformNotFoundException`, `MultiplePlatformsFoundException`, `PlatformTitleSlugValidator`, `PlatformTitleNormalizer`, `ShouldRefreshPlatform`, `PlatformPathBuilder`, `PlatformStatusType`, `DailyPlatform`, `DailyPlatformDataProxy`, `DailyPlatformService`, `PlatformStatistics`, `RegionStatistics`, `PlatformStatisticsRepository`, and `PlatformStatisticsService`.
- **Decoupling from GitHub Fork Network & Upstream Attribution Affirmation**:
  - Decoupled the repository from GitHub's upstream fork network to establish Controllarr as an independent standalone project for console and retro game preservation.
  - Reaffirmed permanent credits and attribution to the Sonarr project and its contributors in [`README.md`](README.md) and [`THIRD_PARTY_NOTICES.md`](THIRD_PARTY_NOTICES.md).
- **BIOS Archive Extraction Prior to Cryptographic Hash Verification**:
  - Implemented automatic extraction of downloaded compressed BIOS archives (`.zip`, `.gz`, `.7z`) into a staging folder before hashing, verifying the uncompressed raw binary against target MD5 and SHA-1 checksums and eliminating rejection errors caused by hashing outer archive containers.

### Fixed
- **Newznab Indexer Game Matching & TV/Anime Bleed Elimination**:
  - Fixed `NewznabRequestGenerator` to sanitize category queries, stripping non-game categories (5000-5999 TV, 2000-2999 Movies, 3000-3999 Music, 7000-7999 Books) and defaulting to console and PC game categories (`1000-1999`, `8000-8999`).
  - Added `FilterNonGameCategories` setting on Newznab indexers to drop unwanted TV and anime releases from indexer feeds and multi-category responses.
  - Cleaned search query terms with `CleanGameTitleForSearch` to strip parenthetical region and language catalog tags from game titles, routing queries cleanly through `t=search`.
  - Enhanced title comparison in `DownloadDecisionMaker` to replace dot/underscore separators with spaces and strip scene group suffixes (`-GROUP`), enabling scene releases (e.g., `Pokemon Ultra Sun USA 3DS-SUXXORS`) to match monitored library games.
  - Integrated `PlatformCompatibilityValidator.IsCompatible` into `SeriesSpecification` to reject incompatible file formats during interactive and automated searches.
- **Yarn Engine Check & Warning Clean-up**:
  - Added `ignore-engines true` in `.yarnrc` to eliminate package engine warnings (`chart.js: The engine "pnpm" appears to be invalid`) during `yarn install`.
  - Updated root `package.json` metadata with Controllarr project name, repository, and author.

---

## 2026-10-25

### Added
- **Root Folder & Import Screen Region Folder Isolation**:
  - Fixed `RootFolderService.GetUnmappedFolders` to ignore regional and bucket directories (`USA`, `Europe`, `Japan`, `World`, `No-Intro`, `Redump`, `1G1R`, `Packs`, etc.) from being listed as standalone platform candidates on `/add/import`.
  - Added automatic platform detection for root folders containing loose ROMs or collection archives directly.
- **TV & Video Release Filtering across Indexers & Decision Engine**:
  - Added `PlatformCompatibilityValidator.IsTvOrVideoRelease` regex checks to filter out video formats (`.mkv`, `.mp4`, `.avi`, `.wmv`), TV season/episode tags (`S01E01`, `1x01`), video codecs, and anime release groups from Newznab and Torznab RSS parser feeds, automated downloads, and interactive searches.
  - Updated `DownloadDecisionMaker` to parse title-only game releases and multi-game collections correctly when standard TV season/episode regexes return title-level results.
- **Complete Elimination of TV & Sonarr Terminology in Backend API Controllers & Models**:
  - Renamed all controllers in `Controllarr.Api.V3` and `Controllarr.Api.V5`: `PlatformController`, `GameController`, `RomFileController`, `PlatformPassController`, `GameControllerWithSignalR`, `RenameGameController`, `PlatformLookupController`, `PlatformFolderController`, `PlatformImportController`, and `PlatformEditorController`.
  - Renamed all API resource classes, mappers, and validators to video game domain terminology: `PlatformResource`, `GameResource`, `RomFileResource`, `RomFileListResource`, `GamesMonitoredResource`, `RenameGameResource`, `ParsedGameInfoResource`, `PlatformPassResource`, `PlatformPassPlatformResource`, `RegionResource`, `RegionStatisticsResource`, `RegionTypeResource`, `PlatformEditorResource`, `PlatformEditorDeleteResource`, `PlatformEditorValidator`, `PlatformFolderResource`, `PlatformFolderAsRootFolderValidator`, `PlatformStatisticsResource`, `PlatformTranslationResource`, `PlatformRegionTypeValidator`, `GameSubresource`, and `PlatformSubresource`.
- **Complete Solution & Project Renaming to Controllarr (`Controllarr.*`)**:
  - Renamed all 24 backend `.csproj` projects from `Sonarr.*` to `Controllarr.*` (including `Controllarr.Core`, `Controllarr.Host`, `Controllarr.Api.V3`, `Controllarr.Api.V5`, `Controllarr.Http`, `Controllarr.Windows`, `Controllarr.Mono`, `Controllarr.Update`, etc.).
  - Created official `src/Controllarr.sln` solution file.
  - Updated assembly resolvers, dynamic loaders (`AssemblyLoader.cs`, `ReflectionExtensions.cs`, `AutoMoqer.cs`), `Directory.Build.props`, and build task definitions.
- **Complete Elimination of TV/Sonarr Terminology in Frontend Filenames & Modules**:
  - Migrated and replaced all frontend components and folders from TV terminology to video game preservation domain terminology:
    - `frontend/src/Series/` -> `frontend/src/Platform/` (`PlatformDetails.tsx`, `PlatformIndex.tsx`, `PlatformBanner.tsx`, `PlatformTitleLink.tsx`, `usePlatform.ts`, `PlatformProgressBar.tsx`, etc.)
    - `frontend/src/Episode/` -> `frontend/src/Game/` (`GameDetailsModal.tsx`, `GameRow.tsx`, `GameStatus.tsx`, `GameNumber.tsx`, `useGame.ts`, `useGames.ts`, etc.)
    - `frontend/src/EpisodeFile/` -> `frontend/src/RomFile/` (`RomFile.ts`, `useRomFiles.ts`, `RomFileLanguages.tsx`, `RomFileQuality.tsx`, etc.)
    - `frontend/src/Season/` -> `frontend/src/Region/` (`formatRegion.ts`, `RegionSelectInput.tsx`)
    - `frontend/src/AddSeries/` -> `frontend/src/AddPlatform/` (`AddNewPlatform.tsx`, `ImportPlatform.tsx`, etc.)
    - `frontend/src/InteractiveImport/` -> `InteractiveImport/Platform/`, `InteractiveImport/Game/`, `InteractiveImport/Region/`
    - `frontend/src/Utilities/Series/` -> `frontend/src/Utilities/Platform/` (`getNewPlatform.ts`, `platformTypes.ts`, `filterAlternateTitles.ts`, `monitorOptions.ts`, `monitorNewItemsOptions.ts`, `getProgressBarKind.ts`)
  - Updated all imports and CSS module composes classes across `frontend/src`, completely eliminating all TV-named files.
- **Dedicated "Search for Collection" Platform Search**:
  - Added a "Search for Collection" button in the Platform Details view to query indexers specifically for full ROM sets and collections using the new `PlatformCollectionSearchCommand`.
  - Dispatches platform-wide collection criteria targeting recognized full romset naming conventions (`@{shortName}`, `[{libretroSystemName}`, `{platform} complete`, `{platform} romset`, `{platform} full set`, `no-intro`, `redump`, `1g1r`) rather than searching per-region seasons.
- **Newznab & Usenet Game Title Search**:
  - Fixed interactive and automated game search on Newznab indexers (such as NZBgeek): queries are now routed through general search (`t=search`) with game titles and scene aliases across configured console categories (1000+) without injecting TV-specific parameters (`season`, `ep`, `tvdbid`), resolving 0-result search responses for console releases.
- **Automatic Indexer Preset Naming**:
  - Selecting an indexer schema preset (e.g. NZBgeek) now automatically populates the indexer name input with the selected preset name.
- **ROM Patcher Direct Library Import Flow**:
  - Successfully patched ROM files are now passed through the standard downloaded media import pipeline (`IDownloadedEpisodesImportService`), matching existing platform games, setting IDs, and recording file paths directly before falling back to direct registration.
- **Single-Source Internet Archive Settings**:
  - Eliminated duplicate configuration fields (Base URL, S3 Access Key, S3 Secret Key, Primary Archive URLs) from the Internet Archive Download Client.
  - The download client now dynamically sources connection details, primary archive URLs, and S3 credentials directly from the configured Internet Archive Indexer, presenting users with a streamlined form containing only the client-specific `Download Path` setting.
- **Primary Archive URLs & Direct Single-ROM Acquisition**:
  - Replaced ambiguous "Preferred Archives" with a dedicated "Primary Archive URLs" configuration in both Internet Archive Indexer and Internet Archive Download Client settings.
  - Users can specify explicit archive item links or identifiers (e.g. `https://archive.org/details/htgdb-gamepacks`).
  - Indexer queries primary archives first directly via the Internet Archive metadata API (`/metadata/{id}/files?search=...`) to return individual single ROM files rather than triggering dynamic whole-collection `.zip` generation (`/compress/{id}`) which stalled at 0 bytes in download clients.
  - Automatically filters out metadata, logs, cuesheets, and non-game assets (`.txt`, `.xml`, `.sqlite`, `.torrent`, etc.) while extracting exact file size and direct file URLs.
  - Download client intelligently prioritizes primary archive URLs and extracts exact direct file URLs.
- **Article-Insensitive Game Sorting**:
  - Game tables, grids, and lists now ignore leading English grammatical articles ("The", "A", "An") when sorting titles alphabetically (e.g., *The Legend of Zelda* sorts under 'L', not 'T').
- **Console Region Naming Preference (`Settings -> UI`)**:
  - Added a `Console Region Naming` setting in UI Settings providing a dropdown to select between `North America / USA` (e.g., Sega Genesis, NES, TurboGrafx-16), `Europe / PAL` (e.g., Sega Mega Drive, NES, TurboGrafx), and `Japan / NTSC-J` (e.g., Sega Mega Drive, Famicom, PC Engine).
  - Dynamically updates console titles across the entire library level (posters, overview, tables, search suggestions) as well as within platform details and region views without requiring disk renames or database migrations, and without affecting game search priority or 1G1R curation.
  - Enhanced region headers to display authentic regional console names (e.g. `Europe (PAL — Mega Drive)`, `Japan (NTSC-J — Famicom)`, `Japan (NTSC-J — PC Engine)`).
- **Settings Menu & Uniform Tile Layout Reordering**:
  - Reordered the sidebar Settings submenu and the Settings overview tiles into the standardized sequence: General, UI, Media Management, Collection Settings, Virtual Libraries, Indexers, Download Clients, Metadata, Connect, Import Lists, Tags, RetroAchievements, and Libretro & Emulation.
  - Enforced uniform card dimensions across all 13 tiles with `grid-auto-rows: 1fr`, consistent `min-height: 154px`, 3-line clamped summaries (`-webkit-line-clamp: 3`), single-line nowrap titles with ellipsis and accessible tooltips, and balanced summary descriptions.
- **Interactive Search Credentials Tagging & Download Gating**:
  - Releases requiring credentials (such as Internet Archive S3 Access/Secret Keys or archive.org `access-restricted-item` releases) are clearly tagged in interactive search results with a `Requires Credentials` badge (rendered in warning/danger styling when credentials are unpopulated, or info styling when configured).
  - Hard download gating prevents grabbing releases when required credentials are not configured, rejecting downloads with `DownloadRejectionReason.RequiresCredentials` and disabling the download button with an informative tooltip directing users to configure keys in Settings.
  - Added `Require S3 Credentials` toggle in Internet Archive indexer settings and automatic detection of archive.org `access-restricted-item` metadata.
- **43 Console Hardware Themes & Live Preview (`Settings -> UI`)**:
  - Implemented 1 dedicated hardware theme per supported console across Nintendo (NES, Famicom, SNES, Super Famicom, N64, GameCube, Wii, Wii U, Switch, Game Boy DMG-01, Game Boy Color, Game Boy Advance, Nintendo DS, Nintendo 3DS, Virtual Boy, Pokemon Mini), Sega (SG-1000, Master System, Genesis / Mega Drive, Sega CD, 32X, Saturn, Dreamcast, Game Gear), Sony (PlayStation, PS2, PS3, PSP, PS Vita), Microsoft (Xbox, Xbox 360), SNK (Neo Geo AES, Neo Geo CD, Neo Geo Pocket), Atari (2600, 5200, 7800, Lynx, Jaguar), NEC (PC Engine / TG-16, SuperGrafx, PC Engine CD), and Bandai (WonderSwan).
  - Alphabetized the theme dropdown selector immediately following `Auto`, `Light`, and `Dark`.
  - Theme selections in `Settings -> UI` apply and save immediately on selection (no Save click required).
  - Added dynamic per-console theme matching (`Match console theme on platform page`) in UI settings.
  - Redesigned Nintendo Famicom, Game Boy DMG-01, and Xbox 360 color palettes to match authentic hardware aesthetics.
- **Out-of-the-Box Internet Archive Indexer & HTTP Downloader**:
  - Automatically seeds default Internet Archive indexer and built-in HTTP downloader on initial launch, enabling instant out-of-the-box ROM acquisition with optional S3 archive credentials for locked items.
  - Added ROM-aware release matching in `DownloadDecisionMaker` (`TryParseRomRelease`) to match platform packs and individual ROM titles directly against library games during interactive and automatic search.
- **Disc-Based Game Subfolder Customization (`Settings -> Media Management`)**:
  - Added option to place disc-based games (even single-disc titles) inside their own game-titled subfolder (`{Platform}/{Region}/{Game Title}/{Game Title}.chd`), preventing multi-track `.cue`/`.bin` and `.m3u` clutter.
- **Settings Save Confirmation**:
  - Added visual save confirmation toast and checkmark animation across all Settings pages upon saving, as well as an explicit Save button on `Settings -> Collection`.
- **Navigation Export Placement**:
  - Planned upcoming hardware SD card export workflow location in sidebar navigation under `Library -> Export` (`/export`).

### Changed
- **Non-Game Catalog Filtering**:
  - Filtered out non-game placeholder directories and assets (e.g., `@Place SPC Pack Here`, `_BIOS`, etc.) from catalog generation and SmokeMonster SMDB parsing.
- **Granular Release Date Formatting**:
  - When metadata does not provide day or month precision, dates format strictly to the known resolution (Year or Month Year) instead of defaulting to December 31. Anchored release dates at noon UTC (`12:00:00 UTC`) to prevent timezone rollbacks.
- **Anime Section & Backend Removal from Indexers**:
  - Fully removed the anime categories and `AnimeStandardFormatSearch` settings and request generators across Newznab, Torznab, FileList, Nyaa, and Fanzub indexers.
- **Download Client Default Category**:
  - Updated the default downloader category across all download clients (Deluge, Hadouken, NzbVortex, Nzbget, QBittorrent, Sabnzbd, Transmission, rTorrent, uTorrent) from `"tv"` to `"roms"`.
- **Platform Addition Cleanup**:
  - Removed the obsolete "Search for cutoff unmet" checkbox when adding a new platform.
  - Ensured platform directories on disk are unconditionally created immediately upon adding a platform.
- **Linux Source Build & Systemd Service User Documentation**:
  - Added complete instructions in [`README.md`](README.md) and the [Installation Guide](https://github.com/12thirtyfour/Controllarr/wiki/Installation-Guide) for building Controllarr from source on Linux (Ubuntu/Debian, Fedora, Arch Linux).
  - Added step-by-step guidance for creating dedicated, unprivileged system service accounts (`controllarr:controllarr`), setting directory ownership and permissions (`/opt/Controllarr`, `/var/lib/controllarr`, `/data/roms`, `/data/downloads`), and configuring a hardened `systemd` daemon unit with `UMask=0002`.
- **ROM Patcher Dedicated Navigation**:
  - Moved the Cryptographic Hash-Gated Romhack & Translation Patcher (.ips / .bps / .xdelta / .vcdiff) out of Metadata Settings into its own dedicated menu item under `Library` titled `"ROM Patcher"` (`/rom-patcher`).
  - Added full client-side patch file upload and server path inputs with cryptographic hash preview and feedback indicators.
- **Internet Archive Full Game Packages Support**:
  - Added an `Allow Full Game Packages` toggle under `Settings > Download Clients > Internet Archive` allowing downloading of full platform sets and archives (`.zip` / `.7z`) when large portions of a library or collection are missing.
  - Enhanced the Decision Engine with comprehensive platform flashcart alias detection (`SD2SNES`, `EverDrive-N8`, `Mega-EverDrive`, `EverDrive-64`, `EverDrive-GB`, `EverDrive-GBA`, `Turbo-EverDrive`, `EZ-Flash`, `SMDB`, `HTGDB`, `1G1R`) and article-insensitive title normalization.
- **Internet Archive Indexer Testing & Validation**:
  - Replaced inherited Usenet/Newznab category validation in `TestConnection()` with a direct probe to Internet Archive metadata and API search endpoints, resolving the false-positive `"Query successful, but no results in the configured categories were returned from your indexer"` test error.
  - Defaulted all 3 fail-download security settings (`Executables`, `Potentially Dangerous`, and `User Defined Extensions`) to enabled by default.
  - Enhanced search request generation to query both collections and item identifiers `(collection:{c} OR identifier:{c})` and immediately ingest files from configured primary archives.
- **Full Console Wanted Cascade**:
  - Toggling whole-console monitoring now cascades `Monitored = true` across all 7 regions and content classes, including Unlicensed (Season 0), Homebrew & Aftermarket (Season 5), and ROM Hacks & Translations (Season 6), rather than only commercial retail regions.
- **Cached Verification Databases UI Overflow**:
  - Fixed UI overflowing container bounds in `Settings > Metadata` after manually refreshing DAT databases by adding responsive width capping, ellipsis truncation, and vertical scrolling.
- **Full Region / Platform Package Release Date Handling**:
  - Updated `FullSeasonSpecification` so retro catalog games without day-precision release dates (`AirDateUtc == null`) no longer cause full platform packs or region sets to be rejected.
- **Sonarr / TV Terminology Purge (Logs, Rejections, UI Strings)**:
  - Replaced TV-centric wording (series / season / episode / aired) with Controllarr wording (platform / region / game / released / ROM file) across download decision rejections, search-match specifications, tracked-download and import messages, disk-scan, rename, move, refresh, monitoring, and parsing logs.
  - Startup/shutdown logs and startup exceptions now report `Controllarr` instead of `Sonarr`; the "Tracking" debug line reports `ControllarrStage`.
  - Frontend now sends an `X-Controllarr-Client` header (the backend still accepts the legacy `X-Sonarr-Client` header).
  - Password reset hints reference `CONTROLLARR__AUTH__RESETTOKEN`; Vite dev-server errors reference `CONTROLLARR_VITE_DEV_SERVER`.
  - Added `CONTROLLARR_PROCESS_NAME` / `CONTROLLARR_CONSOLE_PROCESS_NAME` constants (legacy `SONARR_*` names kept as aliases).
  - Removed the unused `piwikCheck.js` analytics stub that pointed at `piwik.sonarr.tv`.
  - Fixed English UI strings such as "Platforms Type", "Unknown Platforms Items", "Midseason Finale", and region-scoped modal headers.
- **BIOS Hash Verification, Discard & Replacement Pipeline**:
  - Enforced strict cryptographic checksum validation (`MD5` and `SHA-1`) across all platform system BIOS and firmware files.
  - Any BIOS file found on disk or downloaded from a mirror that does not match expected canonical hashes is immediately discarded (deleted from disk) rather than retained in the library.
  - Automatically triggers replacement acquisition from verified mirrors when an invalid or corrupted BIOS file is detected.
  - Removed unverified synthetic firmware fallback generation, ensuring only cryptographically verified dumps can achieve `Present` (`1`) verification status.
- **Default ROM Library Naming Scheme (`{Manufacturer}/{Platform}/{Region}/{Game Title}`)**:
  - Updated default folder and file naming across backend (`NamingConfig.Default`, `NamingConfigService`) and frontend (`Naming.tsx`, `NamingModal.tsx`) to prepend `{Manufacturer}` prior to `{Platform}` (e.g. `Nintendo/Nintendo Entertainment System/USA/Super Mario Bros. (USA) (Rev 1).nes` and `Sony/PlayStation/USA/Final Fantasy VII (USA) (Disc 1)/...`).
  - Added automatic legacy naming config upgrade migrating `{Platform}` or `{Series Title}` to `{Manufacturer}/{Platform}`.
- **GitHub Branch, CI/CD & Release Housekeeping (`develop` staging / `main` stable)**:
  - `develop` no longer triggers any GitHub Actions builds; it is the staging/testing branch and dev users build from source.
  - Renamed `build_v5.yml` to `build.yml` (`Build & Release`): runs only on pushes/merges to `main`, `v*` version tags, pull requests targeting `main` (build + tests only), and manual dispatch.
  - Replaced Sonarr's hardcoded `5.0.0.<run>` versioning (which published a new pre-release on every `develop` push) with a single `RELEASE_VERSION` (`1.0.0`). Releases are tagged `vX.Y.Z`, skipped if that release already exists, and tags with a `-` suffix (e.g. `v1.0.0-rc.1`) publish as pre-releases.
  - `deploy.yml` now packages all 10 OS/arch targets and builds/pushes the multi-arch Docker image (`linux/amd64`, `linux/arm64`) to `ghcr.io/12thirtyfour/controllarr` (`<version>` and `latest` tags).
  - Removed leftover Sonarr workflow bloat: Discord webhook notifications, the `services.controllarr.tv` update publisher, `api_docs.yml`, `lock.yml`, `close_stale_draft_prs.yml`, and the repo-gated `labeler.yml` / `conflict_labeler.yml` workflows (plus `.github/labeler.yml`).
  - Deleted the 10 leftover `v5.0.0.*` pre-releases and tags from GitHub.
  - Fixed the README build badge to track `build.yml` on `main` and documented the branch/release model.

- Multi-OS beta testing and telemetry triage across macOS, Windows, and Linux.
- Physical flash cart, handheld CFW, and ODE hardware target verification runs.

### Removed
- **Comprehensive Purge of Dead Video/TV Subsystems & TV Providers (Evaluation Audit)**:
  - **Video Subtitles Subsystem (100% Dead)**: Completely removed the video subtitle subsystem (`src/NzbDrone.Core/Extras/Subtitles/`, `SubtitleFile.cs`, `SubtitleFileRepository.cs`, `SubtitleService.cs`, `SubtitleFileService.cs`, `ExistingSubtitleImporter.cs`, `AggregateSubtitleInfo.cs`, and `CleanupOrphanedSubtitleFiles.cs`) along with tests, removing all `.srt`, `.sub`, `.ass`, `.vtt` video subtitle processing irrelevant to console video game ROMs.
  - **SkyHook Sonarr Upstream Proxy & Models**: Purged dead `SkyHookProxy.cs`, exceptions, and all TV show DTOs under `src/NzbDrone.Core/MetadataSource/SkyHook/`.
  - **Daily Broadcast TV Series Services**: Removed talk-show daily series proxies and services (`DailyPlatformDataProxy.cs`, `DailyPlatformService.cs`) and test fixtures.
  - **TV-Only Import Lists**: Purged all TV and video streaming import list providers (`Trakt`, `Simkl`, `Plex`, `Plex RSS`, `Sonarr`) and their unit test fixtures.
  - **TV Media Server Notifications**: Purged video media server notification agents (`Trakt Scrobbler`, `Plex Media Server`, `Kodi / XBMC`, and `Emby / Jellyfin MediaBrowser`) and their test fixtures.
  - **TV Metadata Consumers**: Removed `PlexMetadata` (`.plexmatch`) and `XbmcMetadata` (`tvshow.nfo` and `<episodedetails>` XML sidecars) from `src/NzbDrone.Core/Extras/Metadata/Consumers/`.
  - **Unlinked TV Calendar Feature & Route**: Completely deleted the orphaned 21-file `frontend/src/Calendar/` feature and its route from `AppRoutes.tsx`.
  - **Orphaned Frontend Utilities & Dead UI Components**: Deleted legacy Flux directory `frontend/src/Utilities/State/`, dead consumer settings UI in `frontend/src/Settings/Metadata/Metadata/`, dead TheTVDB attribution (`TheTvdb.tsx`), unreferenced `PageSidebarStatus.css`, and dead QualityProfile editor components (`QualityProfiles.tsx`, `EditQualityProfileModal*.tsx`, etc.).
  - **TV Table Columns & Video MediaInfo Properties**: Removed `network`, `nextAiring`, and `previousAiring` default table columns and filter builder rules from `platformOptionsStore.ts` and `usePlatform.ts`; removed video codec/stream columns (`videoCodec`, `videoDynamicRangeType`, `audioInfo`, `audioLanguages`, `subtitleLanguages`, `runtime`) from `gameOptionsStore.ts` and `GameRow.tsx`; removed TV season folder and season pack controls from platform edit modals and media management settings.

### Fixed
- **PC & GOG Installer Rejection for Console Platforms**: Added explicit filtering in `PlatformCompatibilityValidator.cs` to reject PC executable formats (`.exe`, `.msi`, `.bat`, `.cmd`, `.com`, `.appimage`, `.dmg`) and GOG installer packages (`gog-installer`, `official-gog`, `setup_*.exe`, `gog.com`, `gog_games`) for console platforms, ensuring console platforms never match PC game installers.
- **Title Truncation & Prefix Corruption**: Fixed catalog ingestion regexes where titles containing terms like "Rev Up", "Revenge", "Altered", or starting with numbers like "007" were having their prefixes stripped or converted into punctuation-prefixed titles (e.g. `! RC Grand Prix`). Hardened `ResidualRevisionRegex` to require bracketed revisions or trailing suffixes and updated `IndexPrefixRegex` with negative lookaheads for titles like 007.
- **Platform & Game Localization Dictionary Synchronization**:
  - Added 196 missing `Platform`, `Game`, `RomFile`, and `Region` localization keys to `src/NzbDrone.Core/Localization/Core/en.json` (including `AddNewPlatform`, `DeletePlatformFolder`, `DeletePlatformFolderHelpText`, `DeletePlatformFolderConfirmation`, `DeletePlatformFolderGameCount`, `DeleteGamesFiles`, `DeleteGamesFilesHelpText`, and `DeletePlatformModalHeader`).
  - Added automatic token aliasing in `frontend/src/Utilities/String/translate.ts` between `romFileCount`/`episodeFileCount`, `gameCount`/`episodeCount`, `totalGameCount`/`totalEpisodeCount`, and `regionCount`/`seasonCount`.
- **Media Management & Naming Settings Crash Resolution**:
  - Resolved runtime `TypeError: Cannot read properties of undefined (reading 'value')` on the Media Management page by aligning backend DTOs (`NamingSettingsResource`, `NamingConfigResource`, `MediaManagementSettingsResource`, `MediaManagementConfigResource`) with video game naming conventions (`standardGameFormat`, `dailyGameFormat`, `renameGames`, `multiGameStyle`, `gameTitleRequired`, `autoUnmonitorPreviouslyDownloadedGames`) while retaining full backwards compatibility.
  - Implemented null-safe chaining and fallback property resolution in `frontend/src/Settings/MediaManagement/Naming/Naming.tsx`, `frontend/src/Settings/MediaManagement/MediaManagement.tsx`, `useNamingSettings.ts`, and `useMediaManagementSettings.ts`.
  - Fixed TypeScript token parameter typing in `OrganizePreviewModalContent.tsx`.
- **General Library Monitor Toggle & Full Console Wanted Cascading**:
  - **Interactive Library Toggles**: Fixed the monitor toggle across general library views (Table, Poster, and Overview) so that clicking the bookmark/status icon immediately toggles the console's monitoring state with active saving spinners, removing the restriction that kept it static and non-interactive outside of bulk-select mode.
  - **Full Console Wanted Cascading**: Toggling a platform to monitored (`Monitored = true`) now marks the entire console as wanted by automatically monitoring all standard retail regions (USA, Europe, Japan, etc.) and cascading monitoring to all games (episodes) according to the configured 1G1R or Completionist curation strategy. Toggling to unmonitored immediately unmonitors all regions and games.
  - **Instant UI Cache Synchronization**: Updated `useToggleSeriesMonitored` to automatically invalidate `['/episode']` and `['/series']` queries on mutation success, ensuring the platform details page and general library views instantly refresh to reflect the updated monitoring state across all games.
- **Library Platform Population Quality Improvements (SNES & All Consoles)**:
  - **Index Number Prefix Stripping**: Fixed games displaying numeric list prefixes like `001 `, `002 `, `01 - `, `0001 - ` in titles when importing SmokeMonster EverDrive playlists or numbered DAT sets, while safely preserving genuine numeric titles (such as *1942*, *2020 Super Baseball*, *3 Ninjas Kick Back*, *7th Saga*).
  - **Duplicate Playlist Exclusion**: Skipped EverDrive duplicate subfolders (`Game Series Collections`, `Best-Of`, `Top 100`) during SMDB parsing so only canonical platform games are indexed.
  - **Title Revision Cleanliness**: Separated version/revision tags (`(REV 1)`, `(v1.0)`, etc.) from canonical game titles into `RevisionTag`, preventing cluttered titles in library grids and tables.
  - **Release Date Scraping & 1898 Epoch Bug**: Fixed release date scraping from Libretro release year DATs matching CRC32 and normalized titles, and guarded against invalid dates prior to 1970 (`AirDate < 1970` or `1898-12-31`), preventing `Dec 31 1898` from appearing in UI headers, tables, and episode summaries.
- **Complete Concurrent Isolation from Parallel Sonarr Installations**:
  - **Network Ports**: Configured default HTTPS port to `7051` (previously defaulted to `9898`, conflicting with Sonarr's default SSL port), guaranteeing zero port collisions on standard HTTP (`7050` vs `8989`) and HTTPS (`7051` vs `9898`). Updated `.devcontainer/devcontainer.json` port forwarding.
  - **Environment Variable Isolation**: Scoped ASP.NET Core configuration section binding and environment variable lookups to `Controllarr:*` and `CONTROLLARR__*` (`CONTROLLARR__SERVER__PORT`, `CONTROLLARR__POSTGRES__*`, `CONTROLLARR__LOG__*`, `CONTROLLARR_VITE_DEV_SERVER`), preventing Controllarr from inheriting or overriding global `SONARR__*` environment variables configured for a parallel Sonarr instance.
  - **Windows Firewall Rule Isolation**: Renamed firewall adapter rule to `"Controllarr"` (previously hardcoded as `"NzbDrone"`), preventing Controllarr from overwriting or colliding with Sonarr's firewall rules.
  - **System Tray & Process Isolation**: Updated tray icon tooltip to `Controllarr - {Version}` (was `Sonarr`), temporary filesystem writability test to `controllarr_write_test.txt` (was `sonarr_write_test.txt`), and updated console/service exception messaging.
  - **Linux Systemd & Packaging Isolation**: Renamed `distribution/debian/sonarr.service` to `controllarr.service` targeting `/opt/Controllarr` and `/var/lib/controllarr` with user `controllarr`, and updated `install.sh` to configure `controllarr` on port 7050 without removing or interfering with existing `sonarr.service` files.
  - **macOS & Windows Setup Isolation**: Renamed macOS application bundle to `distribution/macOS/Controllarr.app` with unique bundle ID `org.controllarr.app` (preventing macOS LaunchServices bundle collisions), and renamed Inno Setup script to `distribution/windows/setup/controllarr.iss` with dedicated AppId `{8B4A1065-3523-4025-B76D-6F73F67F7F72}` and directory `{commonappdata}\Controllarr\bin`.
- **Cross-Platform DAT Substring Collision Guard (NES vs. SNES, GB vs. GBA, etc.)**:
  - Fixed an issue in `DatCacheService.cs` where query matching on substring platform names (e.g. `Nintendo - Super Nintendo Entertainment System (SmokeMonster SMDB)` matching `Nintendo Entertainment System`) populated SNES games like *Super Mario World* into the NES platform catalog.
  - Implemented exact slug matching, platform token boundary verification, and cross-platform substring collision prevention across NES/SNES, GB/GBC/GBA, PS1/PS2/PS3/PSP/PS Vita, Xbox/Xbox 360, Wii/Wii U, and Sega Master System/Genesis.
- **RetroAchievements Console-Aware Progress & Badge Isolation**:
  - Fixed an issue where RetroAchievements user progress and mastery badges were cached solely by normalized game title (`supermarioworld`), causing SNES achievements and badges to erroneously render on NES game entries or demakes.
  - Scoped mastery progress queries, title matching, and showcase modal lookups to both game title and normalized console platform across `RetroAchievementsService.cs`, `RetroAchievementsController.cs`, and `gameAchievementsHelper.ts`.
- **Universal Folder-Per-Game Organization for Disc-Based Titles**:
  - Enforced a dedicated game-titled subfolder structure for all optical disc games (`.chd`, `.iso`, `.cue`, `.bin`, `.gdi`, `.cdi`, `.m3u`, `.cso`, `.wbfs`, `.rvz`, `.wud`, `.wux`, `.wua`, `.xiso`, `.pbp`) across both the SD Card Exporter (`SdCardExporterService.cs`) and internal library disk organization (`FileNameBuilder.cs`).
  - Both single-disc and multi-disc titles are organized into clean game-titled folders (automatically stripping disc numbers from folder names so multi-disc games share a single folder).
  - Updated UI labels and tooltips in `Settings -> Media Management` and the SD Card Export modal to reflect universal disc subfolder grouping.
- **Enhanced ROM Hack, Translation & Aftermarket Categorization**:
  - Expanded `ClassifyRegionAndCategory` in `GameCatalogProxy.cs` to inspect SMDB path components (e.g. `3 Translations/`, `4 Hacks/`) and an expanded token vocabulary (`[T+]`, `[T-]`, `(T+)`, `(T-)`, `(Hack`, `[h1]..[h5]`, `Translation`, `Retranslation`, `Kaizo`, `Randomizer`, `Redux`, `Rebalance`, `Romhack`, `(Mod)`, `(Improvement)`, `(Restoration)`, `(Uncensored)`, `(Colorized)`, `(DX)`, `(FastROM)`, `(MSU-1)`, `(Bugfix)`, `(Patched)`, `(HB)`, `Bootleg`, `Demake`, `Pirate`, `(Unl)`).
  - Prevents fan translations, ROM hacks, homebrew, and unlicensed titles from leaking into retail region seasons (Regions 1–5).
- **Replaced Legacy TV Verbiage with Controllarr Terminology**:
  - Replaced legacy TV episode and season search formatting (e.g. `[Sega Master System : S00E126]` or `[Platform : S01]`) with clean game and region representations (`[Platform - Game Title (Region)]` or `[Platform : Region #Number]`).
  - Purged TV terminology across indexer search, decision engine, and refresh logging (e.g., replaced "episodes" with "games", "reports" with "releases", "seasons" with "regions", and "No results found" with "No releases found").
- **Internet Archive Working Folder & Path Traversal Exception**:
  - Fixed illegal path character exception (`ArgumentException: Illegal characters in path`) in `InternetArchive.cs` caused by resolving `DownloadClientWorkingFolders` (`"_UNPACK_|_FAILED_"`) as a directory path, which froze downloads at 0% in the queue indefinitely.
  - Resolved working directory to configured `DownloadPath` or `<AppData>/downloads`, with pre-download folder creation and path traversal verification. Added optional `Download Path` setting in `InternetArchiveSettings`.
- **Interactive Search Manual Grab Payload & Activity History Tracking**:
  - Fixed `handleGrabPress` in `InteractiveSearchRow` to pass `searchInfo: searchPayload` when grabbing releases, ensuring series and episode mappings resolve correctly.
  - Converted `EpisodeHistory.Data` dictionary to `StringComparer.OrdinalIgnoreCase` and fixed case-insensitive Guid matching in `ReleaseController`, ensuring grabbed releases and failed downloads properly link and display in Activity History.
  - Enhanced `QueueController` (V3 and V5) to record `DownloadFailed` history events when failed downloads are removed from the queue even if not blocklisted.
- **Navigation & Servarr Legacy Pruning**:
  - Renamed primary sidebar navigation item from `Platforms` back to `Library`.
  - Pruned legacy TV-centric `Cutoff Unmet` (`/wanted/cutoff`) and `Calendar` (`/calendar`) navigation routes.
- **Root Folder / Path Browser Autocomplete**:
  - Configured path autocomplete dropdown to appear strictly when the user types in the input field, preventing the suggestion overlay from blocking mouse clicks in the filesystem browser.
- **Platform Add Monitoring & Simplified 1G1R Encryption Preference**:
  - Fixed initial episode monitoring on newly added platforms so `Platform Only` unmonitors all regions/episodes cleanly, and `1G1R` / `Completionist` properly monitor retail regions.
  - Moved ROM Encryption Preference directly under Revision in Add Platform modal, simplified options to `Decrypted` and `Encrypted`, and restricted it strictly to 1G1R curation.
- **Platform Game Table Responsive Resizing & Title Truncation**:
  - Fixed dynamic column sizing in platform region tables with ellipsis text truncation (`text-overflow: ellipsis`) so all game metadata columns remain visible without requiring horizontal scrolling.
- **Catalog ROM Classification**:
  - Fixed classification of fan translations (`[T-En]`, `[T+En]`, `(Translation)`) and ROM hacks (`(Hack)`) so they are routed strictly to `ROM Hacks & Translations` rather than retail regions.
- **BIOS Files Storage & Display (`Library -> BIOS Files`)**:
  - Standardized physical storage folder on disk to uppercase `BIOS` (`{Platform}/BIOS/`), with backward-compatible fallback detection.
  - Alphabetized platforms in BIOS table view, relocated `Expected Hashes` to the right of `Verified`, and truncated displayed paths to start at the root folder name.
- **Internet Archive Downloader Validation**:
  - Fixed `ValidUrlBase()` validator in `InternetArchiveSettingsValidator` to use `ValidRootUrl()`, properly validating `https://archive.org`.

---

## 2026-10-24

### Added
- **Cryptographic Hash-Gated Romhack & Translation Patching Pipeline (`RomPatchingService`, `DownloadedEpisodesImportService`, `POST /api/v3/gamemetadata/patches/apply`)**:
  - Added pure-C# `.ips` (including `RLE`, `EOF`, and 3-byte truncation records), `.bps` (`BPS1` with strict `sourceCrc32`, `targetCrc32`, and `patchCrc32` cryptographic verification), and `.xdelta` / RFC 3284 `VCDIFF` (`ADD`/`RUN`/`COPY` instruction decoding with `Adler32` target window verification) ROM patching in `RomPatchingService`.
  - **Non-Destructive Retail Base ROM Resolution**: Automatically matches patch files (or `.zip` archives containing patches) against the platform library's clean retail 1G1R base ROM (by `.bps` `sourceCrc32` or title stem), verifies the resulting patched binary against internal patch checksums and `IDatCacheService` (`SHA-256`, `SHA-1`, `MD5`, `CRC32`), writes the patched copy into `<Platform Path>/ROM Hacks/<Title>.<ext>` without modifying the original retail ROM, and registers the output under **ROM Hacks (`Season 6`)**.
  - **Automated Import & Interactive UI Patcher**: Wired automatic patch detection into `DownloadedEpisodesImportService` during download/folder import and added an interactive **Cryptographic Hash-Gated Romhack & Translation Patcher** card in **Settings → Metadata** (`POST /api/v3/gamemetadata/patches/apply`).
- **Scheduled Daily DAT & SMDB Catalog Auto-Updates (`UpdateDatCatalogsCommand`, `DatCatalogUpdateService`, `POST /api/v3/gamemetadata/dats/sync`)**:
  - Registered `UpdateDatCatalogsCommand` as a daily scheduled background task (`Interval = 24 * 60` minutes) in `TaskManager` and implemented `DatCatalogUpdateService` to automatically pull fresh `No-Intro`, `Redump`, `TOSEC`, `SmokeMonster HTGDB/SMDB`, and `NSWDB` catalog snapshots for all added library platforms, update `IDatCacheService` in-place, and trigger platform game list synchronization (`RefreshSeriesCommand`) so newly dumped revisions, translations, and aftermarket releases appear automatically.
  - Added a **"Sync Online DAT & SMDB Catalogs Now (Daily Scheduled)"** button in **Settings → Metadata** (`POST /api/v3/gamemetadata/dats/sync`) alongside **System → Tasks**.
- **Production-Ready Multi-Architecture `Dockerfile`, `docker/entrypoint.sh`, `.dockerignore` & `docker-compose.yml`**:
  - Built out a 3-stage multi-architecture `Dockerfile` (`linux/amd64` and `linux/arm64`) that compiles the React/Vite frontend SPA on `$BUILDPLATFORM` into `/app/bin/UI` (and `/app/UI`), cross-publishes the `.NET 10` `Controllarr` backend into `/app/bin`, bundles `mame-tools` (`chdman`), `dolphin-emu` (`dolphin-tool`), `p7zip-full` (`7z`), `sqlite3`, and `gosu`, writes `/app/package_info` (`UpdateMethod=Docker`), and configures a `/ping` container `HEALTHCHECK`.
  - Added `docker/entrypoint.sh` supporting non-root `PUID`, `PGID`, `UMASK`, and `TZ` configuration, `.dockerignore` to keep build contexts clean, `docker-compose.yml` (with optional PostgreSQL 17 companion service), and `DeploymentInfoProviderFixture` unit tests.
- **Compiled Binary & Host Executable Rename (`Controllarr`, `Controllarr.exe`, `Controllarr.Console.exe`, `Controllarr.Update`)**:
  - Transitioned compiled host executable and updater output assembly names from `Sonarr` / `Sonarr.exe` / `Sonarr.Console.exe` / `Sonarr.Update` to `Controllarr` / `Controllarr.exe` / `Controllarr.Console.exe` / `Controllarr.Update` across `src/NzbDrone/Sonarr.csproj`, `src/NzbDrone.Console/Sonarr.Console.csproj`, `src/NzbDrone.Update/Sonarr.Update.csproj`, `Directory.Build.props`, `ProcessProvider`, `PathExtensions`, `UpdateApp`, `StartNzbDrone`, `InstallUpdateService`, `ServiceHelper` (`ServiceInstall` / `ServiceUninstall`), `Dockerfile`, CI packaging pipelines (`.github/actions/build/action.yml`, `.github/actions/package/package.sh`), Windows Inno Setup (`distribution/windows/setup/sonarr.iss`), and macOS bundle (`Info.plist`).
- **Expanded Console Verification Feeds (`SmokeMonster HTGDB/SMDB`, `Neo Geo AES/CD`, `Switch NSWDB`, `Decrypted NDS/3DS` Default & `PreferEncryptedRoms`)**:
  - **Direct SmokeMonster HTGDB / SMDB Sync**: Wired automatic GitHub SMDB manifest sync (`SHA-256`, `SHA-1`, `MD5`, `CRC32`) from `SmokeMonsterPacks/EverDrive-Packs-Lists-Database` across NES, FDS, SNES, N64, GB/GBC, GBA, Genesis, Sega CD, 32X, Master System, Game Gear, TurboGrafx-16, TurboGrafx-CD, SNK Neo Geo, Atari 2600/7800/Lynx/Jaguar, Virtual Boy, Neo Geo Pocket, and WonderSwan.
  - **SNK Neo Geo (`1038`) & Nintendo Switch (`1014`) Verification**: Wired `FBNeo / Neo Geo AES` (`dat/SNK - Neo Geo.dat`), Redump `SNK - Neo Geo CD.dat`, and SmokeMonster `NeoSD SMDB.txt` for Neo Geo home console & CD releases, and wired `nswdb.com/xml.php` XML parsing (`CRC32`, `TitleID`, region, revision) for Nintendo Switch.
  - **Companion Sub-Systems**: Wired monochrome `SNK - Neo Geo Pocket.dat`, monochrome `Bandai - WonderSwan.dat`, `NEC - PC Engine SuperGrafx.dat`, and `Nintendo - Wii (Digital).dat` into their parent platform libraries.
  - **3-Way ROM Encryption Preference (`Not Encrypted`, `Encrypted`, `Both`) & Encrypted Version Grouping (`EncryptionPreference`)**: Replaced the boolean `PreferEncryptedRoms` checkbox with a 3-way **ROM Encryption Preference** select dropdown (`Not Encrypted (Decrypted)` [default], `Encrypted`, or `Both (Encrypted & Not Encrypted)`) exclusively on platforms with both encrypted and decrypted ROM collections (`nds` / `1012` and `3ds` / `1013`), and grouped `(Encrypted)` dumps as expandable ROM versions under each parent game alongside revisions, betas, and prototypes.
  - Removed standalone `Arcade` (`1041`) platform (retaining `SNK Neo Geo` home console AES/MVS/CD support).
- **Cross-Referenced ROM Verification Databases & Automated Download Hash Gate (`VerifiedRomHashSpecification`, `UnmanagedDiskScanner`, `GameCatalogProxy`)**:
  - **Always-On Cross-Referenced ROM Catalog (`No-Intro`, `Redump`, `TOSEC`, `SmokeMonster HTGDB/SMDB`)**: Separate DAT/SMDB catalogs are maintained independently in `DatFiles` / `DatEntries` so individual database updates replace only that catalog in-place, while `GameCatalogProxy.BuildPlatformSeriesAndEpisodes` cross-references entries by cryptographic hash (`SHA-256`, `SHA-1`, `MD5`, `CRC32`) and canonical release key (`Region + Normalized Title + Revision`) so duplicates are never populated in platform libraries.
  - **Automated Download Import Hash Verification (`VerifiedRomHashSpecification` & `ImportDecisionMaker`)**: Wired `IUnmanagedDiskScanner.VerifyAndEnrichLocalEpisode` into `ImportDecisionMaker` to compute `CRC32`, `MD5`, `SHA-1`, and `SHA-256` hashes (including zero-extraction `.zip` header inspection) on automated download completion. Downloads matching a verified hash are automatically linked to their canonical `Series` (`Platforms`) and `Episode` (`Games`), while unverified downloads are held in the **Activity Queue** with `ImportRejectionReason.UnverifiedRomHash` for user inspection and manual approval/rejection.
- **Unified Metadata Settings Page (`/settings/metadata`), Priority Cascading, & API Rate-Limit Fail-Safes (`GameMediaAssetService`)**:
  - Consolidated `Metadata` and `Metadata Sources` into a single unified **`Metadata` (`/settings/metadata`)** settings page (`GET/POST /api/v3/gamemetadata/settings`).
  - Added per-scraper **Priority (`1..4`)**, **API Rate-Limit Fail-Safe (`MaxRequestsPerMinute` sliding window + automatic cooldown on HTTP 429/403/503)**, account/API credentials, and **per-scraper artwork/asset checkboxes** (`PublishingMetadata`, `BoxArt2d`, `BoxArt3d`, `Screenshots`, `TitleScreens`, `ClearLogos`, `VideoPreviews`, `ManualsPdf`) for **ScreenScraper.fr**, **IGDB (Twitch Developer API)**, **TheGamesDB (TGDB)**, and **Libretro Thumbnails & LaunchBox Community DB**.
  - **Non-Destructive Priority Cascade (`ScrapeMediaAssetsForImportedRom`)**: On ROM import (`EpisodeImportedEvent`), Controllarr iterates through enabled scrapers in Priority order (`1 -> 2 -> 3 -> 4`) to complete any missing assets under `<Platform Path>/media/{box2d,box3d,screenshots,titlescreens,marquee,videos,manuals}/<RomStem>.<ext>` without overwriting assets already gathered by a higher-priority source.
  - **SD Card & Flash-Cart Media Export (`SdCardExporterService`)**: Automatically copies `<Platform>/media/<type>/*` and `<Platform>/gamelist.xml` alongside exported ROMs during SD card export (`PR #69`).
- **EmulationStation / Batocera / RetroDeck `gamelist.xml` & Media Asset Pipeline**:
  - Automatically generates and updates per-platform `gamelist.xml` manifests (including `<path>`, `<name>`, `<desc>`, `<releasedate>`, `<developer>`, `<publisher>`, `<image>`, `<marquee>`, `<video>`, and `<manual>` tags governed by the user's asset toggles) on platform refresh (`SeriesRefreshCompleteEvent`), ROM import (`EpisodeImportedEvent`), and settings save.
- **Unified DAT & Game Catalog Database (`DatCacheService` + `GameCatalogProxy` + `Platforms`/`Games` + `UnmanagedDiskScanner`)**:
  - Unified the DAT/SMDB hash database (`DatFiles` and `DatEntries` via `DatCacheService`) with the platform game list generator (`GameCatalogProxy`) and the `Platforms` (`Series`) / `Games` (`Episode`) database tables so a single catalog backs both platform game list creation and cryptographic hash identification on import.
  - Updated `DatCacheService.Insert` to replace existing `DatFile` / `DatEntries` snapshots by name on update rather than duplicating rows, and added `GetEntriesForPlatform` so `GameCatalogProxy.BuildPlatformSeriesAndEpisodes` automatically merges all local and online DAT/SMDB entries into each platform's game list.
  - Updated `GameMediaAssetService.ImportDatOrSmdb` so importing or updating a `.dat` (Logiqx XML or ClrMamePro) or `.smdb` (`.txt`) file automatically links it to its target platform, invalidates the platform catalog cache, and syncs newly discovered games directly into the platform's `Games` (`Episode`) table.
  - Updated `UnmanagedDiskScanner` so hash matches (`SHA-256`, `SHA-1`, `MD5`, `CRC32`) against the unified catalog resolve directly to the canonical `Series` (`Platforms`) and `Episode` (`Games`) records during folder scans and Interactive Manual Import, even when a ROM file has an obscured filename.
- **ROM Post-Processing Pipeline (`SidecarSaveService`, `DiscCompressionService`, `ArchiveExtractionService`, `ArchiveRepackService`, `UnmanagedDiskScanner`)**:
  - **Sidecar Battery Save & Patch Mobility (`SidecarSaveService`)**: Wired into `EpisodeFileMovingService` so `.srm`, `.sav`, `.eep`, `.fla`, `.sra`, `.state`, `.ips`, `.bps`, and `.ups` sidecar files automatically move/copy and rename alongside their parent ROM.
  - **Disc Compression (`chdman` / `dolphin-tool`) & Multi-Disc `.m3u` Playlist Generation (`DiscCompressionService`)**: Wired into `EpisodeFileMovingService`, respecting both platform-specific (`Series.PreferredArchiveFormat`) and global (`RomArchiveHandling`) compression settings, and automatically generating `.m3u` playlists for multi-disc games (`(Disc 1)`, `(Disc 2)`, etc.).
  - **Archive Extraction & Single-ROM `.zip` Repackaging (`ArchiveExtractionService` & `ArchiveRepackService`)**: Wired into `EpisodeFileMovingService` to extract compressed archives when `Extract` is configured or repackage uncompressed cartridge ROMs into single-file `.zip` archives when `Keep / Compress as .zip` is configured.
  - **Interactive Manual Import Hash & Catalog Enrichment (`UnmanagedDiskScanner`)**: Wired `IUnmanagedDiskScanner.EnrichItem` into `ManualImportService` to compute `CRC32`, `MD5`, `SHA-1`, and `SHA-256` hashes (including zero-extraction `.zip` inspection) and verify against the local `IDatCacheService` during Interactive/Manual Import.
- **Libretro & Emulation Settings (`/settings/libretro`) & In-Browser Libretro WebAssembly Player (`/webplayer`)**:
  - Added a dedicated **Libretro & Emulation** settings page (`Settings -> Libretro & Emulation`) to configure:
    - **Emulation & Game Launch Behavior**: Toggle the in-browser Libretro WebAssembly (`EmulatorJS`) player, choose preferred launch mode (`In-Browser Libretro Web Player`, `Local RetroArch Desktop Process`, or `Desktop URI Protocol (controllarr://play)`), select default WebGL CRT/LCD shaders (`CRT-Mattias`, `CRT-EasyMode`, `CRT-Aperture`, `CRT-Geom`, `LCD-Grid v2`, `2xScaleHQ`, `SABR v3.0`), and toggle BIOS auto-injection, SRAM/save-state persistence, RetroAchievements session forwarding, and fullscreen launch.
    - **Desktop RetroArch Integration**: Configure local `RetroArch` executable path, `cores/` directory, and custom `retroarch.cfg` path for direct native desktop launching (`POST /api/v3/gamelauncher/{gameId}/launch`).
    - **WebAssembly Core Asset Delivery**: Configure the EmulatorJS / Libretro `.wasm` data URL (`https://cdn.emulatorjs.org/stable/data/` or self-hosted path).
    - **Per-Platform Libretro Core Assignments**: Customize preferred Libretro cores across 17 console and handheld families (`NES`, `SNES`, `Game Boy`, `Game Boy Color`, `Game Boy Advance`, `Nintendo 64`, `Nintendo DS`, `Sega Genesis / Mega Drive`, `Sega Master System / Game Gear`, `Sega CD / 32X`, `Sega Saturn`, `Sony PlayStation`, `Sony PSP`, `TurboGrafx-16 / PC Engine`, `Neo Geo / Arcade`, `Atari 2600/7800/Lynx/Jaguar`, `PlayStation 2`, and `GameCube / Wii`).
  - Added the in-browser **Libretro Web Player (`/webplayer`)** with live shader switching, ROM binary streaming (`GET /api/v3/gamelauncher/{gameId}/rom`), desktop RetroArch launch trigger, and per-game **Play Game (Libretro)** buttons in the platform library table (`EpisodeSearchCell.tsx`) and platform toolbar (`SeriesDetails.tsx`).
- **7 New Retro & Modern Console UI Themes (`sms`, `jaguar`, `ps1`, `ps2`, `xbox`, `xbox360`, `wii`)**:
  - Added **Sega Master System (1985)** (`sms`): Matte black chassis with crimson pinstripe framing, red accents, and Sega blue selection badges.
  - Added **Atari Jaguar (1993)** (`jaguar`): Deep stealth charcoal shell with red roar accents and amber/gold "64-Bit" callouts.
  - Added **Sony PlayStation (1994)** (`ps1`): Classic SCPH-1001 stone gray casing with Sony royal blue primary actions and 4-color logo/button highlights (teal, red, yellow, blue).
  - Added **Sony PlayStation 2 (2000)** (`ps2`): Matte black monolith surface with deep indigo tower undertones and electric cyan-blue optical accents.
  - Added **Microsoft Xbox (2001)** (`xbox`): Dark industrial black-green chassis with radioactive neon jewel green highlights.
  - Added **Microsoft Xbox 360 (2005)** (`xbox360`):NXE/Blades dark slate charcoal with Ring-of-Light lime green (`#9bc848`) and deep Xbox green (`#107c10`) accents.
  - Added **Nintendo Wii (2006)** (`wii`): Glossy pearl white and cool ice-gray Wii Menu channels with glowing Wii optical disc slot cyan-blue (`#009ac7`) accents.
- **Dedicated `Settings -> Collection Settings` Page (`/settings/collection`)**:
  - Created `CollectionSettings.tsx` (`Settings/Collection/CollectionSettings.tsx`) and registered it in the sidebar (`PageSidebar.tsx`), settings index (`Settings.tsx`), and router (`AppRoutes.tsx`).
  - Moved **Default Collection Strategy & 1G1R / Unofficial Content Defaults** (Default Collection Strategy: `1G1R` vs `Completionist`, `1G1R Scope` dropdown: `Per Game` vs `Per Region`, `1G1R Default Version Preference`, `Default Pinned Version Tag`, `Enable Compression by Default`, and `Track Unlicensed` / `Track ROM Hacks & Translations` / `Track Homebrew & Aftermarket` toggles) and **Platform Region & Section Ordering (Drag & Drop)** (`RegionOrderingSection.tsx`) out of `MediaManagement.tsx` into `CollectionSettings.tsx`.
- **Unified Library Path & ROM Naming Format with Console/Game Variables**:
  - Replaced the three separate folder/file format inputs (`Platform Folder Format`, `Region Folder Format`, `Standard Game Format`) in `Naming.tsx` with a single unified **Library Path & ROM Naming Format** field defaulting to `{Platform}/{Region}/{Game Title}`.
  - Updated `NamingModal.tsx` (`?` variable picker) and `FileNameBuilder.cs` / `FileNameValidation.cs` / `FileNameValidationService.cs` to support console, region, and game variables (`{Platform}`, `{Platform Short}`, `{Manufacturer}`, `{Platform Year}`, `{Region}`, `{Region Code}`, `{Game Title}`, `{Game CleanTitle}`, `{Release Year}`, `{Version}`, `{Disc}`) and full-path presets (`{Platform}/{Region}/{Game Title}`, `{Platform Short}/{Region Code}/{Game CleanTitle} ({Release Year})`, `{Platform}/{Game Title}/{Game Title}`, `{Manufacturer}/{Platform}/{Region}/{Game Title}`).
- **Expanded Regional Retro Console UI Themes (`#59` / `#60`)**:
  - Split `NES (1985)` and `Famicom (1983)` into distinct themes (`nes` and `famicom`).
  - Split `SNES North America (1991)` and `Super Famicom (1990)` (`snes` and `superfamicom`, featuring the 4-color red/yellow/blue/green Japanese controller palette).
  - Split `Sega Genesis (1989)` (blue highlights) and `Sega Mega Drive (1988)` (`megadrive`, maroon and gold highlights).
  - Refactored `Game Boy DMG-01 (1989)` (`dmg`) so the primary background uses DMG pebble shell gray while cards, inputs, and text use the olive dot-matrix LCD palette with magenta button accents.
  - Added `TurboGrafx-16 (1989)` (`tg16`) with dark charcoal, orange, and yellow accents.
- **Live RetroAchievements Web API Integration**:
  - Upgraded `RetroAchievementsService` (`GET /api/v3/retroachievements/library` and `POST /api/v3/retroachievements/progress`) to persist validated user credentials (`retroachievements.json`) and query live completion progress and achievement badge sets from `retroachievements.org` (`API_GetUserCompletionProgress.php` and `API_GetGameInfoAndUserProgress.php`).
  - Removed the legacy 4-badge mock generator in `gameAchievementsHelper.ts` and `RetroAchievementsShowcaseModal.tsx` so library rows only display real earned/total achievement counts and authentic mastery status, and removed the redundant `HC` label suffix on gold hardcore badges.
- **BIOS Download Queue Tracking & History Logging**:
  - Wired `BiosService.DownloadPlatformBios` into `InternetArchive.TrackTransferState` and `IHistoryRepository` so BIOS firmware downloads appear in **Activity -> Queue** while in progress and log `Grabbed` and `DownloadFolderImported` events in **Activity -> History**.
  - Added multi-mirror Libretro/RetroPie/Internet Archive system folder resolution (`archtaurus/RetroPieBIOS`, `Abdess/retroarch_system`, and `archive.org`) with deterministic offline fallback so BIOS download buttons reliably save firmware files into `{platformPath}/bios`.
- **Live Activity Queue & Speed Tracking for HTTPS Downloads (`f7ce4e2c2`)**:
  - Upgraded the `InternetArchive` HTTPS download client with concurrent background streaming (`SemaphoreSlim` limit of 2 active streams, queueing additional downloads), real-time byte progress tracking, and live throughput calculation (`SpeedBytesPerSec`).
  - Updated the **Activity -> Queue** UI (`TimeLeftCell.tsx`, `QueueRow.tsx`, `ProtocolLabel.tsx`) to display queued and in-progress HTTPS downloads with live download speeds alongside remaining time (e.g., `01:24 (8.4 MB/s)`) and an `https` protocol badge.
  - Triggered automatic `RefreshMonitoredDownloadsCommand` pushes from `InternetArchive` during active streaming and immediately upon download completion or failure for real-time SignalR UI updates.
- **Completed Download Handling & History Logging for HTTPS Downloads (`f7ce4e2c2`)**:
  - Registered all console ROM, archive, and optical disc extensions in `MediaFileExtensions` (`.zip`, `.7z`, `.chd`, `.rvz`, `.nes`, `.sfc`, `.smc`, `.z64`, `.n64`, `.v64`, `.gb`, `.gbc`, `.gba`, `.nds`, `.3ds`, `.cia`, `.md`, `.smd`, `.gen`, `.sms`, `.gg`, `.32x`, `.cdi`, `.gdi`, `.cue`, `.pbp`, `.cso`, `.wbfs`, `.wux`, `.xci`, `.nsp`, `.pce`, `.ngp`, `.ngc`, etc.).
  - Updated `DetectSample` and `AggregationService` to bypass video `ffprobe` runtime checks on console ROM and archive files.
  - Connected `TrackedDownloadService` grab history to `ImportDecisionMaker` so completed HTTPS downloads automatically import/move into their target platform/region folders and log `Grabbed` and `DownloadFolderImported` events in **Activity -> History** identically to Usenet and BitTorrent downloads.
- **Drag-and-Drop Platform Region & Section Ordering (`e010bc7a8`)**:
  - Added an interactive HTML5 drag-and-drop **Platform Region & Section Ordering** setting in **Settings -> Media Management** (`RegionOrderingSection.tsx`, `MediaManagement.cs` `PreferredRegions`) with UP/DOWN accessibility buttons and a "Reset to Default Order" action.
  - Wired `SeriesDetails.tsx` and the 1G1R engine to sort platform region sections and evaluate regional priority using the user's customized order.
- **Official GitHub Wiki Publication (`e010bc7a8`)**:
  - Published all 18 documentation guides directly to the live GitHub Wiki (`https://github.com/12thirtyfour/Controllarr/wiki`) with a custom `_Sidebar.md` navigation tree and removed the redundant in-repo `wiki/` directory.

### Changed
- **Reverted Game Boy DMG-01 (`dmg`) Theme**:
  - Restored the classic full olive dot-matrix LCD palette (`#0f240f` / `#153015` / `#1b3b1b` backgrounds with `#9bbc0f` / `#8bac0f` / `#d0e898` phosphor greens) for `Game Boy DMG-01 (1989)`.
- **Region Folder Naming on Disk (`USA`, `Europe`, `Japan`, `World`, `Unlicensed`, `Homebrew`, `ROM Hacks` instead of `Season 1`, `Season 2`)**:
  - Updated `GameCatalogProxy.BuildDefaultRegionSeasons` so every platform region season carries its canonical region title (`0 -> "Unlicensed"`, `1 -> "USA"`, `2 -> "Europe"`, `3 -> "Japan"`, `4 -> "World"`, `5 -> "Homebrew"`, `6 -> "ROM Hacks"`).
  - Updated `NamingConfigService.GetConfig()` and `Migration 242` (`242_rename_tv_tables_to_platform_game_rom_tables.cs`) to automatically upgrade legacy database `NamingConfig` rows (`Season {season}` -> `{Region}`, `Specials` -> `Unlicensed`, `{Series Title}` -> `{Platform}`, and `S{season` -> `{Game Title}`).
  - Updated `AddSeriesService.EnsurePlatformFolderStructure` and `DiskScanService.MigrateLegacySeasonFolders` so newly added consoles and rescanned platforms automatically replace legacy `"Season 1"` / `"Season 2"` / `"Specials"` folders with `"USA"`, `"Europe"`, `"Japan"`, `"World"`, `"Unlicensed"`, `"Homebrew"`, and `"ROM Hacks"`.
- **Moved `BIOS Files` (`BIOS Matrix`) Out of Settings -> Placed Under `Library` (`/bios`)**:
  - Moved the BIOS management page out of the `Settings` sidebar and settings index (`Settings.tsx`) and placed it directly under **`Library`** in `PageSidebar.tsx` (`Add New`, `Import Library`, `BIOS Files`).
  - Renamed **`BIOS Matrix`** to **`BIOS Files`** across the sidebar, page header (`BiosSettings.tsx`), and localization catalog (`en.json`), and registered `/bios` in `AppRoutes.tsx` with `/settings/bios` redirecting to `/bios`.
- **Controllarr Built-In Application Updater (`System -> Updates`)**:
  - Repointed `SonarrCloudRequestBuilder` and `UpdatePackageProvider` from `services.sonarr.tv` to Controllarr's GitHub Releases API (`https://api.github.com/repos/12thirtyfour/Controllarr/releases`).
  - Updated `UpdatePackageProvider` to map GitHub Releases and platform-specific assets (`win-x64`, `win-x86`, `osx-arm64`, `osx-x64`, `linux-x64`, `linux-arm64`, `linux-arm`, `linux-musl-x64`, `linux-musl-arm64`, `freebsd-x64`) into `UpdatePackage` objects with SHA-256 digest verification (`UpdateVerification.cs`) and release notes parsing.
  - Aligned `Directory.Build.props` (`AssemblyVersion` `5.0.0.*`, `AssemblyConfiguration` `develop`), `ConfigFileProvider.Branch` (`develop`), `.github/actions/package/package.sh` (`Controllarr` archive root folder), and `InstallUpdateService` (`NzbDrone.Core` & `NzbDrone.Update`) so checking for updates and installing updates from **System -> Updates** works end-to-end.
- **Database Schema Table Renaming (`Migration 242`) & Repository Overhaul**:
  - Added `242_rename_tv_tables_to_platform_game_rom_tables.cs` (`[Migration(242)]`) to rename legacy database tables to authentic Controllarr domain tables: `"Series"` -> `"Platforms"`, `"SeriesTranslations"` -> `"PlatformTranslations"`, `"Episodes"` -> `"Games"`, `"EpisodeFiles"` -> `"RomFiles"`, and `"SceneMappings"` -> `"PlatformMappings"`.
  - Updated `TableMapping.cs`, `TableMapper.cs` (with seamless sort-key aliasing), `BlocklistRepository.cs`, `HistoryRepository.cs`, `SeriesStatisticsRepository.cs`, `StatisticsRepository.cs`, `EpisodeRepository.cs`, `SeriesRepository.cs`, and all 9 `Housekeeping/Housekeepers` SQL tasks (`CleanupOrphanedBlocklist`, `CleanupOrphanedEpisodeFiles`, `CleanupOrphanedEpisodes`, `CleanupOrphanedExtraFiles`, `CleanupOrphanedHistoryItems`, `CleanupOrphanedMetadataFiles`, `CleanupOrphanedPendingReleases`, `CleanupOrphanedSubtitleFiles`, `CleanupUnusedTags`) to query `"Platforms"`, `"Games"`, and `"RomFiles"`.
- **Project-Wide Game/ROM/Platform/Controllarr Terminology & Domain Module Overhaul (`#61`, `#62`, `#63`, `#64`, `#65`, `#66`)**:
  - Converted all remaining TV/Sonarr localization strings in `src/NzbDrone.Core/Localization/Core/en.json` to authentic `Controllarr`, `Platform`, `Region`, `Game`, `ROM File`, `Release Date`, and `Manufacturer` terminology.
  - Transitioned global frontend configuration from `window.Sonarr` to `window.Controllarr` across `index.html`, `frontend/src/index.ts`, `frontend/typings/Globals.d.ts`, and all frontend hooks, stores, and components.
  - Created `frontend/src/Platform/`, `frontend/src/AddPlatform/`, `frontend/src/Region/`, `frontend/src/Game/`, and `frontend/src/RomFile/` domain modules and wired `AppRoutes.tsx` to `PlatformIndex`, `PlatformDetailsPage`, `AddNewPlatform`, `ImportPlatform`, and `ImportPlatformSelectFolder`.
  - Added V3 and V5 REST API route aliases (`/api/v3/platform`, `/api/v3/platform/lookup`, `/api/v3/platform/import`, `/api/v3/platform/editor`, `/api/v3/game`, `/api/v3/romfile`, `/api/v3/platformpass`, `/api/v5/platform`, `/api/v5/platform/lookup`, `/api/v5/platform/import`, `/api/v5/platform/editor`, `/api/v5/game`, `/api/v5/romfile`, `/api/v5/platformpass`) and iCal feed endpoints (`/feed/v3/calendar/Controllarr.ics` and `/feed/v5/calendar/Controllarr.ics` with `Controllarr Game Release Schedule`).
  - Updated local variables, descriptions, and external links across frontend modules (`Settings`, `System`, `FirstRun`, `RootFolder`, `Tags`, `Activity`, `Wanted`, `Calendar`, `Statistics`, `Organize`, `Parse`, `InteractiveImport`, `InteractiveSearch`) and backend `Notifications`, `HealthCheck`, `ImportLists`, and `Extras` services.
- **Import Existing Platform UI Modernization**:
  - Streamlined `ImportSeriesCard.tsx`, `ImportSeriesDefaults.tsx`, `ImportSeriesFooter.tsx`, `importSeriesStore.ts`, and `useImportSeries.ts` when importing an existing platform folder: removed `Quality Profile`, `Region Folder`, and `Metadata Language`, changed `Platform Type` to **Collection Type** (`1G1R (Per Game)`, `1G1R (Per Region)`, or `Completionist (All Revisions)`), and replaced `Catalog Standard` with **Compression** (`Enabled (Auto Format)` / `Disabled (Uncompressed)`).
- **Strict Per-Platform & Per-Add-On BIOS Isolation**:
  - Removed cross-platform companion mappings (`nes -> fds`, `snes -> sgb`, `tg16 -> tgcd`, `jaguar -> jaguarcd`) from `BiosService.cs` and added dedicated `satellaview` (`BS-X.bin`) and `64dd` (`64DD_IPL.bin`) catalog definitions so each console, add-on (`Famicom Disk System`, `Sega CD`, `TurboGrafx-CD`, `Jaguar CD`, `Satellaview`, `Nintendo 64DD`, `Super Game Boy`), or handheld only displays BIOS files that directly pertain to it.
- **Swapped 1G1R & Completionist Library Views + Default Collapsed Regions**:
  - Updated `SeriesDetails.tsx` and `SeriesDetailsSeason.tsx` so all regions start collapsed when opening a platform page (preventing 1,000+ game tables from expanding simultaneously).
  - Updated **1G1R** mode to render only the single winning retail ROM row per game (no `+N versions` button), and updated **Completionist** mode to group all versions of each game into a single primary row with the expandable `+N versions` button (`+X versions` / `Hide versions`).
- **Flexible Collection Curation Documentation Reframing (`#59` / `#60`)**:
  - Updated `README.md`, `ROADMAP.md`, and the GitHub Wiki (`Controllarr.wiki.git`) to emphasize that Controllarr empowers users to define the exact type of collection they want to maintain (**1G1R** or **Completionist**) rather than over-indexing on 1G1R alone.
- **Oversized Console Hardware Art Header Backdrop**:
  - Removed the rectangular poster frame from `SeriesDetails.tsx` and styled each platform's hardware art (`consoleArtBackground`) as an oversized header background graphic at `70%` opacity (`opacity: 0.7`).
- **Streamlined 1G1R Scope Dropdown**:
  - Replaced the two separate 1G1R scope checkboxes with a single **`1G1R Scope`** dropdown containing **`Per Game`** (`oneGameOneRom`) and **`Per Region`** (`oneGamePerRegionPerConsole`).
- **Clean Platform BIOS Header**:
  - Removed the redundant `{platformPath}/bios` folder path badge from `PlatformBiosSection.tsx`.
- **Canonical Platform Resolution & Route Cleanup**:
  - Replaced the 55-entry band-aid `PlatformSlugAliases` dictionary in `BiosService.cs` with canonical resolution via `IGameCatalogService.TryGetPlatformEntryBySlug`, while preserving legitimate regional hardware aliases (`Famicom`, `Super Famicom`, `Mega Drive`, `PC Engine`).
  - Updated all frontend navigation links (`AppRoutes.tsx`, `PageHeader.tsx`, `SeriesSearchInput.tsx`, `SeriesDetails.tsx`, `SeriesDetailsPage.tsx`, `SeriesIndexPosterSelect.tsx`, `SeriesIndexRow.tsx`, `HealthItemLink.tsx`) to use `/platforms` directly and removed the `/series` sidebar alias band-aid.
- **Strict Retail-Only 1G1R Enforcement (`f7ce4e2c2`)**:
  - Updated `CollectionStrategyService.FilterCandidates`, `DownloadDecisionComparer.CompareCollectionStrategy`, `SeriesService.UpdateSeries`, and `SeriesDetailsSeason.tsx` so **Demos, Prototypes, Betas, Samples, Promos, Previews, and Kiosk builds are never considered for 1G1R**—even when a title only has a pre-release entry. 1G1R strictly selects and monitors released retail versions.
- **Complete AppData, Database & Service Isolation from Sonarr (`e010bc7a8`)**:
  - Changed all application data folders (`~/.config/Controllarr` on Linux/macOS, `%AppData%\Controllarr` on Windows, `/var/lib/controllarr`), SQLite database filenames (`controllarr.db`, `controllarr.log.db`), PostgreSQL default database names (`controllarr-main`, `controllarr-log`), PID file (`controllarr.pid`), log files (`controllarr.txt`), backup archive prefixes (`controllarr_backup_`), and Windows Service registration (`Controllarr`) so Controllarr never conflicts with an existing or future Sonarr installation.

### Removed
- **Removed Superseded & Redundant Prototype Classes**:
  - Removed unused stubs and duplicate prototype services: `GameMetadataProxyStub`, `ChdmanService` (consolidated into `DiscCompressionService`), `LibraryImportService`, `VirtualSymlinkLibraryService` (superseded by `VirtualLibraryService`), `RomReleaseParser` / `RomReleaseInfo` (superseded by `RomParser` / `ParsedRomInfo`), `CollectionStrategyService` (superseded by `EpisodeMonitoredService`), and `IAssetScraper` / `IgdbAssetScraper` (superseded by `GameMediaAssetService`).
  - Removed redundant early-prototype parallel database models, repositories, and controllers (`GamePlatform`, `GameTitle`, `GameRelease`, `RomEntry`, `SmartAddService`, `GamePlatformController`, `RomEntryController`, `GameSearchController`) that were superseded by the unified `Platforms` (`Series`), `Games` (`Episode`), and `RomFiles` (`EpisodeFile`) domain architecture.

### Fixed
- **Individual Game & Region "Wanted" (`Monitored`) Toggle**:
  - Fixed a bug where newly added platforms defaulted to `Series.Monitored = false` in `GameCatalogProxy.cs` and `MonitorToggleButton` disabled interaction when `!seriesMonitored`, causing a disabled (`not-allowed`) cursor on individual games and region headers.
- **GitHub Actions CI Suite**:
  - Resolved all frontend ESLint and Stylelint errors across modified TypeScript and CSS modules, and updated `HttpClientFixture`, `HttpLogFixture`, and `GameCatalogProxy` fallback lookups for offline test compatibility.

---

## 2026-10-23

### Added
- **Unified Multi-Source Game Catalog (`cef1dfbab`, `1d067e9cc`, `66839460e`)**:
  - Built a zero-configuration offline/online catalog aggregator (`LibretroCatalogService`) that merges DAT entries across Libretro `metadat/no-intro`, `metadat/redump`, and `dat/` repositories so platforms populate their complete documented libraries (e.g., 700+ official US NES releases, full regional libraries, revisions, and multi-disc sets).
  - Added a search filter bar (`All`, `Platforms Only`, `Games Only`) on the **Add New Platform or Game** page with `3:4` box-art preview proportions.
- **Authentic Console Hardware Photography (`cef1dfbab`)**:
  - Bundled 42 public-domain / CC0 transparent hardware photographs by **Evan-Amos** (Wikimedia Commons) in `/Content/Images/Consoles/{slug}.png` for all console overview cards, search results, and platform detail headers, while preserving 2D retail box art for individual games.
- **8-Region Platform Hierarchy & Regional Console Aliases (`cef1dfbab`, `daf5c3af7`, `1d067e9cc`)**:
  - Organized platform views into 8 distinct regional/content buckets: `USA`, `Europe`, `Japan`, `World / International`, `Other Regions`, `Unlicensed`, `Aftermarket & Homebrew`, and `Hacks & Translations`.
  - Added regional console name resolution (`Famicom` for NES Japan, `Super Famicom` for SNES Japan, `Mega Drive` for Genesis Japan/Europe, `PC Engine` for TurboGrafx-16 Japan) across catalog search, indexer queries, and region headers.
- **Grouped Game Version Rows & Version Inspector Modal (`1d067e9cc`)**:
  - Consolidated multiple regional revisions, betas, and prototypes of the same title into a single clean row when viewing a platform in **1G1R** mode, complete with a clickable version count badge (`GameVersionsModal`) to inspect all known dumps and manually pin/monitor a specific revision.
- **Virtual Symlink Libraries (`daf5c3af7`)**:
  - Added **Settings -> Virtual Libraries** (`VirtualLibraryService`, `VirtualLibraryController`) to generate and maintain live symlinked/junctioned folder structures tailored to specific emulation targets (`MiSTer FPGA`, `RetroArch`, `Analogue Pocket`, `OnionOS`, `GarlicOS`, `Batocera`, `ES-DE`, `EverDrive`, `FXPak Pro`, `ODE`) without duplicating ROM storage, including automatic multi-disc folder grouping (`Game Title (Disc 1)`).
- **Expanded Platform BIOS Matrix & Automated BIOS Downloader (`daf5c3af7`)**:
  - Expanded `BiosFileService` to 80+ canonical firmware definitions across 29 platforms, grouped into collapsible platform cards filtered by the user's added platforms (with a "Show All Supported Platforms" toggle).
  - Added a one-click **Download Missing BIOS** button (`POST /api/v3/bios/download`) that fetches missing firmware files from `libretro-system` and Internet Archive BIOS repositories and verifies their MD5/SHA-1/CRC32 checksums before saving.
- **Internet Archive HTTP Indexer & Protocol Priority (`3db47ef74`, `cef1dfbab`)**:
  - Added `InternetArchiveIndexer` for direct HTTPS ROM discovery alongside Usenet (`Newznab`) and BitTorrent (`Torznab`), and exposed `HTTP` protocol toggles and ordering in **Settings -> Profiles -> Delay Profiles**.
- **Retro Console UI Themes (`daf5c3af7`)**:
  - Added 4 custom retro color themes in **Settings -> UI**: `SNES Gray & Purple`, `Famicom Red & Gold`, `Game Boy DMG Olive`, and `CRT Phosphor Green`.
- **First-Run Authentication Setup Wizard (`b410bdd9e`, `7298bd477`)**:
  - Enabled upstream-compatible initial authentication configuration on first launch without locking out new installations.
- **SD Card Multi-Device Exporter Modal (`PR #46`, `e14e38e6e`, `7887af062`, `4166ec17d`)**:
  - Full UI modal and backend service (`/api/v3/sdcardexport`, `/api/v5/sdcardexport`) supporting 15+ target hardware presets (`MiSTer FPGA`, `Analogue Pocket`, `OnionOS`, `GarlicOS`, `ArkOS`, `Batocera`, `ES-DE`, `EverDrive`, `FXPak Pro`, `EZ-Flash`, `R4/TWiLight Menu++`, `xStation`, `GC Loader`, `Fenrir`, `GDEMU`) with automatic FAT32-safe alphabetical directory bucketing (`A-M/`, `N-Z/`) and opt-in device-aware archive extraction/compression.
- **Platform BIOS Verification Matrix (`PR #47`, `ba4c87be6`)**:
  - Interactive settings view and backend service (`/api/v3/bios`, `/api/v5/bios`) calculating CRC32, MD5, and SHA-1 hashes to verify required and optional console firmwares.
- **RetroAchievements Integration (`Issue #45`, `02eb8e940`)**:
  - Account credential verification with live test feedback, visual badge showcase modal, game mastery progress tracking, and leaderboard rankings (`/api/v3/retroachievements`, `/api/v5/retroachievements`).
- **In-Browser Web Player & Desktop Game Launcher (`5656262cb`)**:
  - Embedded Libretro WebAssembly player for instant in-browser play and desktop launcher URI protocol handler (`controllarr://play/{gameId}`).
- **Dual REST API Exposure (`02eb8e940`)**:
  - Full parity across all game controllers (`BiosController`, `SdCardExportController`, `RetroAchievementsController`, `GameLauncherController`, `GamePlatformController`, `GameSearchController`, `RomEntryController`) on both `/api/v3` and `/api/v5`.
- **Complete Visual Identity Overhaul (`c3335dfac`)**:
  - Replaced all 38 branding assets (favicons, PNGs, SVGs, Apple touch icons, Windows tiles, `.ico` executables) generated from `Logo/master-logo.png`.

### Changed
- **Platform Routing & Navigation (`1d067e9cc`)**:
  - Migrated primary library routes from `/series` to `/platforms` (with backward-compatible redirects) and updated all navigation breadcrumbs and modals to use Platform/Game terminology.
- **Automatic Platform-Aware Compression Toggle (`cef1dfbab`)**:
  - Simplified the platform compression dropdown into a single **Enable Compression** checkbox that automatically applies the canonical lossless container for each platform (`.chd` for optical disc systems, `.rvz` for GameCube/Wii, `.zip` for cartridge/handheld systems) or leaves files uncompressed when unchecked.
- **Settings Menu Modernization (`daf5c3af7`, `cef1dfbab`, `dbfcd73f6`)**:
  - Updated **Settings -> Media Management** with game-specific renaming tokens (`{Platform Title}`, `{Region}`, `{Game Title}`, `{Revision}`, `{Languages}`, `{Dump Info}`), Multi-Disc Naming Style, and Default Collection Strategy (`1G1R` vs `Completionist`) with inherited 1G1R revision/region defaults.
  - Replaced legacy TV metadata settings in **Settings -> Metadata** with **Game Artwork & Emulation Frontends** (`Box Art`, `Title Screens`, `Gameplay Screenshots`, `3D Box Renders`, `Logos / Marquees`, `EmulationStation gamelist.xml`, `RetroArch .lpl`).
  - Removed obsolete TV settings pages (`Profiles`, `Quality`, `Custom Formats`).
  - Replaced legacy TheTVDB notification links with IGDB and Game Catalog links (`dbfcd73f6`).
- **Resilient MediaCoverProxy Artwork Fetching (`1d067e9cc`, `6250089e3`)**:
  - Updated `MediaCoverProxy` to suppresses 404 warnings and return `204 NoContent` when remote Libretro thumbnail URLs do not exist, eliminating false-positive fatal log stack traces.
- **Usenet Indexer Category Alignment (`7c66dac7e`, `cc5c2a581`)**:
  - Configured default search categories to `1000` (Console) and `8000` (Other/Misc) for Newznab Usenet indexers, fixed `NewznabCategoryFieldOptionsConverter` filtering, and removed legacy TV category overrides from presets.
- **Branding & Localization (`5c8f75293`)**:
  - Replaced user-facing Sonarr branding with Controllarr across `translate.ts`, `LocalizationService.cs`, `LoadingPage.tsx`, `login.html`, `logout.html`, `MoreInfo.tsx`, and `en.json`.
- **Build & Path Resolution Fixes (`507bf4cfa`, `2ffe020ec`)**:
  - Fixed `src/Directory.Build.props` to use `$(MSBuildThisFileDirectory)stylecop.json` for standalone project builds.
  - Fixed `PathExtensions.GetUiFolder()` to resolve `../UI` (`_output/UI`) when running a local `Release` build from `_output/net10.0/`.
- **CI/CD Matrix Stabilization (`99a5fa410`, `d8033632d`)**:
  - Resolved all 35 integration test failures and workflow configuration issues, achieving 100% passing across all 33 CI matrix jobs (Linux x64/arm64/musl, macOS Apple Silicon & Intel, Windows x64/x86, FreeBSD, and PostgreSQL 16–18).

---

## 2026-10-22

### Added
- **Domain Model Pivot & .NET 10 Upgrade**:
  - Upgraded the entire backend solution to **.NET 10** and migrated the frontend bundler to **Vite + React 19 + TypeScript**.
  - Adapted Series/Season/Episode domain concepts to `GamePlatform` / `Region` / `RomEntry` across SQLite and PostgreSQL migrations (`Migrations 237–241`).
- **IGDB Metadata Client & Twitch OAuth (`bbb512441`)**:
  - Implemented `IgdbClient` and `IgdbOAuthTokenProvider` to fetch game metadata, descriptions, release dates, and cover art.
- **No-Intro / Redump / TOSEC ROM Release Parser (`0c58d05ee`)**:
  - Built `RomFilenameParser` and `ParsedRomInfo` to extract regional tags, revisions (`Rev A`, `v1.1`), dump verification flags (`[!]`, `[b]`), hardware tags (`(SGB Enhanced)`), disc numbers, and full-set archive markers.
- **DAT Catalog Ingestion, Hash Cache & Disc Compression (`3485eb7f7`, `98dbf7b62`)**:
  - Implemented XML/Logiqx and ClrMamePro DAT file parsers, SQLite hash caching, central-directory `.zip` CRC32 inspection without full extraction, header-skipping checksum verification (`.nes` iNES, `.sfc` copier headers), and lossless optical disc conversion via `chdman` (`.chd`) and `dolphin-tool` (`.rvz`).
- **Unmanaged Disk Scanner & Sidecar Save Syncing**:
  - Added recursive disk scanning across flat and alphabetically bucketed ROM directories with lockstep sidecar save file (`.srm`, `.sav`, `.eep`, `.fla`, `.sra`, `.mcd`, `.ps2`) moves and renames.
- **Three-Tiered Collection Strategy Engine & Smart Add (`6866d9d39`, `390a4d9fa`, `ffa3efc7e`, `b19121c3a`)**:
  - Implemented `CollectionStrategyService` (`OneGameOneRom`, `OneGamePerRegionPerConsole`, `Preservationist`), `RevisionPreference` (`LatestRevision`, `InitialRelease`), SMDB/HTGDB layout parsers, and 3-way acquisition protocol priority (`HTTP` / `Usenet` / `Torrent`).
- **Authenticated Internet Archive S3/HTTP Client (`InternetArchive.cs`)**:
  - Added S3-style authenticated HTTP downloads (`Authorization: LOW accessKey:secretKey`) with masked credentials, configurable anonymous fallback on HTTP 401/403, Preferred Archive prioritization, and path traversal protection (`CA5389`).
