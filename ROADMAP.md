# Controllarr Project Roadmap

> **Note**: Completed architectural phases and feature milestones are moved from this roadmap into [**CHANGELOG.md**](CHANGELOG.md) upon completion. For full change history and implementation details, see [**CHANGELOG.md**](CHANGELOG.md) and the [**Controllarr Wiki**](https://github.com/12thirtyfour/Controllarr/wiki).

---

## Active Phase: Release Candidate (`v1.0.0-rc.4.5`)

Controllarr is in **Release Candidate** (`v1.0.0-rc.4.5`), targeting the following remaining items in priority order:

1. **Disable or Slow Down Legacy `RssSyncCommand` / `ImportListSyncCommand` Polling**:
   * `RssSyncCommand` still polls indexers every 15 minutes (`ConfigService.RssSyncInterval` defaults to `15`) despite `RSS Sync Interval` being removed from the Settings UI, and `ImportListSyncCommand` runs every 5 minutes. Disable by default (`0`) or lower polling frequency for static ROM libraries.
2. **Refresh `CHANGELOG.md` Lifecycle Header**:
   * Update the top note in `CHANGELOG.md` (which still says `"currently in active Alpha"` beneath the `Release Candidate (v1.0.0-rc.4.5)` heading) before cutting `v1.0.0`.
3. **Stable Production Release (`v1.0.0`)**:
   * Run the full pre-merge gate (`dotnet build --configuration Release`, `corepack yarn --cwd frontend build`, full non-integration `dotnet test`), merge `develop` into `main` to build all 10 OS/arch binary distributions and multi-arch Docker image (`ghcr.io/12thirtyfour/controllarr`), and publish the official `v1.0.0` GitHub Release.

---

## Post-`v1.0.0` Planned Enhancements

1. **Save-File & Memory-Card Backup Sync**:
   * Optional companion sync/backup view for `.srm` / `.sav` / `.mcr` save files alongside SD Card Export and Virtual Libraries (MiSTer, OnionOS, Analogue Pocket, Batocera, RetroArch).
2. **Virtualized / Lazy Region Tables for Huge Platforms**:
   * Render large platform region tables (Atari 2600, C64, MAME/Arcade, PS1, GBA) with windowed/virtualized rendering or collapsed-by-default regions to reduce DOM size and scroll/filter lag.
3. **Global Quick-Jump Search (`Ctrl+K` / `/`) Across Games & Platforms**:
   * Extend the header quick-jump palette to search individual games across all added platforms and open Game Details or the Web Player directly.
