# Controllarr Project Roadmap

> **Note**: Completed architectural phases and feature milestones are moved from this roadmap into [**CHANGELOG.md**](CHANGELOG.md) upon completion. For full change history and implementation details, see [**CHANGELOG.md**](CHANGELOG.md) and the [**Controllarr Wiki**](https://github.com/12thirtyfour/Controllarr/wiki).

---

## Next Up (Start of Next Session)

1. **Remove Dead `Switch TitleDB` / `3DS TitleDB` Feeds & Gate `Libretro DAT` Rollup**:
   * Remove the hashless `Switch TitleDB` (`blawar/titledb`) and `3DS TitleDB` (`hax0kartik/3dsdb`) feeds and parsers completely from catalog sync (100% of their entries are discarded by `!HasAnyHash`).
   * Gate the compiled `dat/<System>.dat` (`Libretro DAT`) rollup feed to platforms that lack an authoritative `No-Intro` or `Redump` feed.
2. **No-Intro/Redump Tag Curation Refinements**:
   * Rename the **Books, Magazines, and Samplers** region (`Region 8`) to **Miscellaneous** across backend, frontend, tests, and documentation (and route `(GBA Video)` cartridges into **Miscellaneous**).
   * Keep native-format `(Switch Online)` and `(Classic Mini)` ROMs folded as alternate versions under their original consoles (while keeping format-distinct Virtual Console platforms separate).
   * Remove the `ExcludedReleaseEditionPattern` exclusion for native-format third-party compilation / modern re-release ROMs (`Evercade`, `Limited Run Games`, `Arcade Archives`, `Collection of Mana`, `Retro-Bit`, etc.) and fold them in as alternate versions ranked strictly below official original retail releases (never selected as the primary/1G1R version when an official retail release exists).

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
