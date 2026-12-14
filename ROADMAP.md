# Controllarr Project Roadmap

> **Note**: Completed architectural phases and feature milestones are moved from this roadmap into [**CHANGELOG.md**](CHANGELOG.md) upon completion. For full change history and implementation details, see [**CHANGELOG.md**](CHANGELOG.md) and the [**Controllarr Wiki**](https://github.com/12thirtyfour/Controllarr/wiki).

---

## Tier 2: High Impact / Medium Token Cost (Under-Utilized Features & Flow Optimizations)

1. **Surface Under-Utilized Features**:
   * **Global Library Triage Summary (`LibraryTriageService`)**: Surface misfiled/duplicate/corrupt counts on the Library Index and System Health so issues like misplaced packs are immediately visible without opening each platform drawer.
   * **Direct ROM Patcher & ROMHacking Links (`RomPatchingService`, `RomHackAutomationService`)**: Link directly to `/rom-patcher` and patch automation from `Translations` / `ROM Hacks` game rows.
   * **RetroAchievements Mastery on Library Index (`RetroAchievementsService`)**: Display platform mastery percentages directly on Library Index cards and table rows.
   * **Optional Post-Import Auto-Sync (`VirtualLibraryService`, `SdCardExporterService`)**: Add an optional post-import hook to keep MiSTer, OnionOS, Analogue Pocket, Batocera, ES-DE, and RetroArch virtual/SD trees updated automatically.
   * **On-Demand Per-Platform Integrity Check (`LibraryIntegrityService`)**: Add a one-click verify action in Platform Details alongside the monthly scheduled task.
2. **Save-File & Memory-Card Backup Sync**:
   * Optional companion sync/backup view for `.srm` / `.sav` / `.mcr` save files alongside SD Card Export and Virtual Libraries (MiSTer, OnionOS, Analogue Pocket, Batocera, RetroArch).
3. **Acquisition Flow & Speed Optimizations**:
   * **Auto Collection-Search Fallback for Pack-Only Platforms**: Automatically fall back to a **Platform Collection Search** when a monitored niche/pack-only platform (`loopy`, `cassettevision`, `sufamiturbo`, `studio2`, `gamemaster`, `picno`, `gp32`, `scv`, `gx4000`, `pocketchallengev2`, `ereader`) has `0` files and single-game searches return 0 hits.
   * **Frontend Bundle Chunk Splitting**: Lazy-load heavy modals and chart dependencies (`PageHeading`, `Table`, `Statistics`) to reduce initial load memory and parse time.

---

## Tier 3: Medium Impact / Medium Token Cost (Legacy Sonarr Subsystem Pruning)

1. **Prune Unused TV-Era Subsystems**:
   * Remove `ImportLists` (38 files — Trakt/Simkl/TV watchlists), `CustomFormats` & `ReleaseProfiles` (26 files — TV quality/codec scoring), and `AutoTagging` & `DelayProfiles` (23 files — TV broadcast delay windows & network tagging).
2. **Prune Only Defunct Download Clients & Notification Providers**:
   * Retire only genuinely defunct/broken integrations (`Twitter` whose free v1.1 API is retired, and abandoned/non-functional clients such as `Hadouken`, `Vuze`, or `NzbVortex` if broken), while keeping all still-functional download clients and notification providers (`qBittorrent`, `Transmission`, `Deluge`, `rTorrent`, `SABnzbd`, `NZBGet`, `Aria2`, `Blackhole`, `InternetArchive`, `Mega`, `DownloadStation`, `uTorrent`, `FreeboxDownload`, `Tribler`, `Discord`, `Webhook`, `Email`, `Apprise`, `Gotify`, `Ntfy`, `Pushover`, `Pushcut`, `Prowl`, `SendGrid`, `Simplepush`, `Join`, `Slack`, `Telegram`, `CustomScript`).

---

## Tier 4: Low Impact / High Token Cost (Incremental Maintenance)

1. **Opportunistic Internal TV Symbol Renaming**:
   * Incrementally rename internal C# and TypeScript TV identifiers (`Series`, `Episode`, `Season`, `TvdbId`, `Sonarr`, `AirDate`, `Anime`, `Daily`) as those files are modified, while preserving V3 API and database migration compatibility.
2. **God-File Decomposition**:
   * Split oversized backend (`GameCatalogProxy.CatalogSync.cs`, `RomHackAutomationService.cs`, `InternetArchive.cs`, `DownloadedGamesImportService.cs`, `GameCatalogProxy.cs`, `PlatformCatalogService.cs`, `FileNameBuilder.cs`) and frontend (`MetadataSettings.tsx`, `PlatformDetails.tsx`, `PlatformDetailsRegion.tsx`, `SetupWizardModalContent.tsx`) files into focused modules to reduce future maintenance and context cost.

---

## Release Gate: Stable Production Release (`v1.0.0`)

* Run the full pre-merge gate (`dotnet build --configuration Release`, `corepack yarn --cwd frontend build`, full non-integration `dotnet test`), merge `develop` into `main` to build all 10 OS/arch binary distributions and multi-arch Docker image (`ghcr.io/12thirtyfour/controllarr`), and publish the official `v1.0.0` GitHub Release.
