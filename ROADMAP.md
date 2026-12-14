# Controllarr Project Roadmap

> **Note**: Completed architectural phases and feature milestones are moved from this roadmap into [**CHANGELOG.md**](CHANGELOG.md) upon completion. For full change history and implementation details, see [**CHANGELOG.md**](CHANGELOG.md) and the [**Controllarr Wiki**](https://github.com/12thirtyfour/Controllarr/wiki).

---

## Phase 1: Bidirectional Library Compression & Decompression

* **Throttled Background Conversion Command**: Convert tracked library files in place to match the platform's current compression setting — compressing uncompressed ROMs/discs (`.zip`, `.chd`, `.rvz`, `.xiso.iso`) when compression is **On**, and decompressing compressed files (`.zip` → raw ROM, `.chd` → `.cue`/`.bin`/`.iso` via `chdman`, `.rvz` → `.iso` via `dolphin-tool`) when compression is **Off**, updating `RomFiles` path/size and removing the original only after verifying the converted output.
* **Three Trigger Points**:
  1. **On-Demand Button**: **Compress / Decompress Library** action on Platform Details.
  2. **Platform Edit Toggle**: Optional *"Convert existing library files in the background"* checkbox when changing a platform's compression setting On ↔ Off.
  3. **Library Triage Integration**: Surface tracked files that mismatch the platform's compression setting inside **Library Triage** with a one-click **Convert All** action.

---

## Phase 2: Legacy Provider & TV Subsystem Pruning *(Delete Unused Code Before Refactoring)*

1. **Prune Only Defunct Download Clients & Notification Providers**:
   * Retire only genuinely defunct/broken integrations (`Twitter` whose free v1.1 API is retired, and abandoned/non-functional clients such as `Hadouken`, `Vuze`, or `NzbVortex` if broken), while keeping all still-functional download clients and notification providers (`qBittorrent`, `Transmission`, `Deluge`, `rTorrent`, `SABnzbd`, `NZBGet`, `Aria2`, `Blackhole`, `InternetArchive`, `Mega`, `DownloadStation`, `uTorrent`, `FreeboxDownload`, `Tribler`, `Discord`, `Webhook`, `Email`, `Apprise`, `Gotify`, `Ntfy`, `Pushover`, `Pushcut`, `Prowl`, `SendGrid`, `Simplepush`, `Join`, `Slack`, `Telegram`, `CustomScript`).
2. **Prune Unused TV-Era Subsystems**:
   * Remove `ImportLists` (38 files — Trakt/Simkl/TV watchlists), `CustomFormats` & `ReleaseProfiles` (26 files — TV quality/codec scoring), and `AutoTagging` & `DelayProfiles` (23 files — TV broadcast delay windows & network tagging) across backend, API, frontend, and tests.

---

## Phase 3: Structural Refactoring & Internal Hygiene *(Combined Pass)*

1. **God-File Decomposition + Opportunistic Internal TV Symbol Renaming**:
   * Split oversized backend (`GameCatalogProxy.CatalogSync.cs`, `RomHackAutomationService.cs`, `InternetArchive.cs`, `DownloadedGamesImportService.cs`, `GameCatalogProxy.cs`, `PlatformCatalogService.cs`, `FileNameBuilder.cs`) and frontend (`MetadataSettings.tsx`, `PlatformDetails.tsx`, `PlatformDetailsRegion.tsx`, `SetupWizardModalContent.tsx`) files into focused modules, renaming remaining internal C# and TypeScript TV identifiers (`Series`, `Episode`, `Season`, `TvdbId`, `Sonarr`, `AirDate`, `Anime`, `Daily`) in those files during the same pass while preserving V3 API and database migration compatibility.

---

## Phase 4: Release Gate — Stable Production Release (`v1.0.0`)

* Run the full pre-merge gate (`dotnet build --configuration Release`, `corepack yarn --cwd frontend build`, full non-integration `dotnet test`), merge `develop` into `main` to build all 10 OS/arch binary distributions and multi-arch Docker image (`ghcr.io/12thirtyfour/controllarr`), and publish the official `v1.0.0` GitHub Release.
