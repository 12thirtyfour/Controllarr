# Controllarr Project Roadmap

> **Note**: Completed architectural phases and feature milestones are moved from this roadmap into [**CHANGELOG.md**](CHANGELOG.md) upon completion. For full change history and implementation details, see [**CHANGELOG.md**](CHANGELOG.md) and the [**Controllarr Wiki**](https://github.com/12thirtyfour/Controllarr/wiki).

---

## `v1.0.0` Release Readiness Roadmap

> **Phase A** (CVE patching, dead cloud/Sentry sterilization, CI/installer `Sonarr` cleanup), **Phase B** (Docker dual-mode/OCI/semver tags & TrueNAS SCALE Community App manifests), **Phase C** (`NzbDrone*` → `Controllarr*` renames, API TV message scrub, dead `en.json` key cleanup), and **Phase D** (unused npm dependency removal, `SharpCompress` `0.51.0`, `StyleCop.Analyzers` `1.2.0-beta.556`, stale test fixes) are complete and documented in [**CHANGELOG.md**](CHANGELOG.md).

### Final Release Gate (`v1.0.0`)
- Run the full pre-merge Release Gate (`dotnet build --configuration Release`, `corepack yarn --cwd frontend build`, `yarn typecheck`, `yarn test`, full non-integration `dotnet test`), merge `develop` into `main` to build all 10 OS/arch distributions + multi-arch Docker image, and publish `v1.0.0`.
