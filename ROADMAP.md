# Controllarr Project Roadmap

> **Note**: Completed architectural phases and feature milestones are moved from this roadmap into [**CHANGELOG.md**](CHANGELOG.md) upon completion. For full change history and implementation details, see [**CHANGELOG.md**](CHANGELOG.md) and the [**Controllarr Wiki**](https://github.com/12thirtyfour/Controllarr/wiki).

---

## `v1.0.0` Release Readiness Roadmap

> **Phase A** (CVE patching, dead cloud/Sentry sterilization, CI/installer `Sonarr` cleanup), **Phase B** (Docker dual-mode/OCI/semver tags & TrueNAS SCALE Community App manifests), **Phase C** (`NzbDrone*` → `Controllarr*` renames, API TV message scrub, dead `en.json` key cleanup), and **Phase D** (unused npm dependency removal, `SharpCompress` `0.51.0`, `StyleCop.Analyzers` `1.2.0-beta.556`, stale test fixes) are complete and documented in [**CHANGELOG.md**](CHANGELOG.md).

### Final Release Gate (`v1.0.0`)
- Run the full pre-merge Release Gate (`dotnet build --configuration Release`, `corepack yarn --cwd frontend build`, `yarn typecheck`, `yarn test`, full non-integration `dotnet test`), merge `develop` into `main` to build all 10 OS/arch distributions + multi-arch Docker image, and publish `v1.0.0`.

---

## Post-`v1.0.0` Enhancements

- **Scheduled Metadata & Media Asset Backfill Task**: Add a recurring scheduled task (e.g., daily `SyncMissingMediaAssetsCommand` in `TaskManager`) that scans already-imported ROMs for missing covers, screenshots, descriptions, and PDF manuals, respects active scraper rate-limit cooldowns, and automatically resumes/backfills on subsequent cycles.
- **MiSTer `Update_All` Free Manuals & Artwork Databases**: Integrate the free, no-API-key MiSTer Downloader JSON databases curated in `theypsilon/Update_All_MiSTer`—specifically **`ajgowans/manualsdb-*`** (Moondandy / Archive.org PDF game manuals, prioritized first for `ManualsPdf` to avoid burning ScreenScraper quota) and **`chipster6502/artworkdb-*`** (`box2d`, `box3d`, `screenshots`, `titles` fallback alongside `libretro_launchbox`)—and add full attribution for **theypsilon (`Update_All_MiSTer`)**, **ajgowans**, **Moondandy**, and **chipster6502** in `THIRD_PARTY_NOTICES.md` and `README.md` Credits when implemented.
