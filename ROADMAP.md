# Controllarr Project Roadmap

> **Note**: Completed architectural phases and feature milestones are moved from this roadmap into [**CHANGELOG.md**](CHANGELOG.md) upon completion. For full change history and implementation details, see [**CHANGELOG.md**](CHANGELOG.md) and the [**Controllarr Wiki**](https://github.com/12thirtyfour/Controllarr/wiki).

---

## Active Phase: Release Candidate (`v1.0.0-rc.4.5`)

Controllarr is in **Release Candidate** (`v1.0.0-rc.4.5`), targeting the following remaining items in priority order:

1. **First-Run Setup & Guided Onboarding Wizard**:
   * Interactive first-run setup wizard launching on initial boot before handing off to the dashboard (Authentication, Root Folders, Metadata Scrapers, Indexers).
2. **Stable Production Release (`v1.0.0`)**:
   * Merge validated RC state from `develop` into `main` to build all 10 OS/arch binary distributions and multi-arch Docker image (`ghcr.io/12thirtyfour/controllarr`), and publish the official `v1.0.0` GitHub Release.

---

## Post-1.0 Engineering & Architecture Backlog

1. **Add Automated Frontend Testing**:
   * Introduce a lightweight Vitest + React Testing Library setup in `package.json` to cover hooks, formatters, and critical interactive UI flows (`PlatformDetailsRegion`, `InteractiveImportModalContent`, `LibraryTriageDrawer`, First-Run Setup Wizard).
2. **Complete Remaining Backend TV / Sonarr Naming Cleanup**:
   * Finish post-1.0 internal C# domain renames (`ISeriesService` -> `IPlatformService`, `IEpisodeService` -> `IGameService`, `SeasonNumber` -> `RegionNumber`, `TvdbId` -> `CatalogId`, and remaining `Sonarr.*` namespaces).
   * Migrate the remaining 22 frontend `moment` / `moment-timezone` imports to `Intl` / `date-fns` in a dedicated frontend cleanup pass.
