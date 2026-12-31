# Controllarr Project Roadmap

> **Note**: Completed architectural phases and feature milestones are moved from this roadmap into [**CHANGELOG.md**](CHANGELOG.md) upon completion. For full change history and implementation details, see [**CHANGELOG.md**](CHANGELOG.md) and the [**Controllarr Wiki**](https://github.com/12thirtyfour/Controllarr/wiki).

---

## `v1.0.0` Release Readiness Roadmap

### Phase A — Release & Security Blockers (P0)
- Patch NuGet CVEs (`SixLabors.ImageSharp` `4.1.4`, `Microsoft.Bcl.Cryptography` `>= 10.0.5`) and re-enable NuGet vulnerability auditing (`NU1901`–`NU1904`) in `Directory.Build.props`.
- Sterilize dead cloud/telemetry plumbing (`services.controllarr.dev` polling in `ServerSideNotificationService`, unused `Sentry` backend/frontend SDKs, and `stacktrace-js` if unused).
- Fix broken localization watch path in `vite.config.ts` (`src/Controllarr.Core/Localization/Core`).
- Clean all CI/packaging/installer `Sonarr` holdovers (`.github/workflows/build.yml`, `.github/actions/build/action.yml`, `package.sh`, `package/action.yml`, `test/action.yml`, `controllarr.iss`, `build.bat`, `Info.plist` + `controllarr.icns`, `install.sh`), add `yarn test` to CI, align `ubuntu-24.04`, and update fallback versions from `5.0.0.*` / `1.0.0-rc.4.5` to `1.0.0`.

### Phase B — Docker & TrueNAS Community App Polish (P0)
- Add semver GHCR tags (`1.0.0`, `1.0`, `1`, `latest`) and full OCI labels (`version`, `revision`, `created`, `documentation`) to `deploy.yml` / `Dockerfile`.
- Pin exact upstream commit SHAs and SHA-256 checksums for `dolphin-tool`, `extract-xiso`, and `jagcd-tools` in `Dockerfile`, and align `unrar` / ARM64 `chdman` parity.
- Update `docker-compose.yml` defaults to `BRANCH: main`, `VERSION: 1.0.0.0` and document both generic Docker (`PUID=1000`) and TrueNAS SCALE (`568:568`, `read_only: true`, `cap_drop: ALL`) deployments.
- Verify hardened non-root `read_only: true` + `568:568` runtime boot and prepare `truenas/apps` Community App manifests (`app.yaml`, `questions.yaml`, `templates/docker-compose.yaml`, `app_readme.md`).

### Phase C — Final Sonarr / NzbDrone / TV Scrub (P1)
- Rename `NzbDrone*` core classes (`ControllarrValidationResult`, `ControllarrException`, `ControllarrLogger`, `ControllarrClientException`, etc.).
- Scrub remaining user-facing TV error strings in API controllers (`RomFileController`, `ReleaseController`) and dead TV keys/placeholders in `en.json`.
- Rename `AddSkyhookData` and sweep remaining `Series`/`Episode`/`Season` identifiers across backend C# and frontend TypeScript.

### Phase D — Orphan Cleanup, Safe Dependency Updates & Release Gate (P1)
- Remove unused npm dependencies (`react-async-script`, `react-measure`, `react-slider`, unused `@fontsource/*`, `react-google-recaptcha` if unused) and audit legacy helper scripts (`scripts/docs.sh`, `scripts/verify-env.sh`).
- Migrate off deprecated `StyleCop.Analyzers.Unstable` and apply safe minor/patch dependency updates (`SharpCompress` `0.51.0`).
- Run the full pre-merge Release Gate (`dotnet build --configuration Release`, `corepack yarn --cwd frontend build`, `yarn typecheck`, `yarn test`, full non-integration `dotnet test`), merge `develop` into `main` to build all 10 OS/arch distributions + multi-arch Docker image, and publish `v1.0.0`.
