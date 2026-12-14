<p align="center">
  <img src="Logo/256.png" alt="Controllarr" width="160" />
</p>

<h1 align="center">Controllarr</h1>

<p align="center">
  <strong>The automated console ROM and game library manager for Usenet, BitTorrent, and Internet Archive.</strong>
</p>

<p align="center">
  <a href="LICENSE.md"><img src="https://img.shields.io/badge/license-GPL--3.0-blue.svg" alt="License: GPL-3.0" /></a>
  <a href="https://dotnet.microsoft.com/"><img src="https://img.shields.io/badge/.NET-10.0-purple.svg" alt=".NET 10" /></a>
  <a href="https://react.dev/"><img src="https://img.shields.io/badge/Frontend-React%20%7C%20TypeScript%20%7C%20Vite-61dafb.svg" alt="React Vite" /></a>
  <a href="https://github.com/12thirtyfour/Controllarr/wiki"><img src="https://img.shields.io/badge/docs-wiki-brightgreen.svg" alt="Wiki Documentation" /></a>
  <a href="https://github.com/12thirtyfour/Controllarr/actions"><img src="https://img.shields.io/github/actions/workflow/status/12thirtyfour/Controllarr/build.yml?branch=main&label=build" alt="Build Status" /></a>
</p>

---

> [!WARNING]
> **Release Candidate (`v1.0.0-rc.4.5`) — Do Not Use on an Established Library**  
> Controllarr is currently in **Release Candidate (`v1.0.0-rc.4.5`)**. Do **not** trust pre-release builds with an already established ROM or game library. Always test using a **separate copy** of your library until a final stable `v1.0.0+` release is verified.

---

## What is Controllarr?

**Controllarr** brings the automated library management workflow of Sonarr and Radarr to retro and modern console game collections (port `7050`, .NET 10 + React/TypeScript, SQLite or PostgreSQL).

* **Console-Only Curation**: Supports cartridge, handheld, optical disc, and hardware add-on systems under **1G1R** or **Completionist** modes using the HTGDB 10-region layout (`US`, `EUR`, `JPN`, `Other Regions`, `Unlicensed`, `Aftermarket & Homebrew`, `Translations`, `ROM Hacks`, `Utilities`, `Books, Magazines, and Samplers`) with parent-ROM folding for Betas/Protos/Revisions.
* **3-Way Acquisition**: Search and download across **Internet Archive (HTTP/S3)**, **Usenet (Newznab)**, and **BitTorrent (Torznab)** with live Activity Queue progress and configurable concurrent imports.
* **Strict Hash Verification & Patching**: Validates `CRC32`, `MD5`, `SHA-1`, and `SHA-256` checksums against cross-referenced **No-Intro**, **Redump**, **TOSEC**, **SmokeMonster HTGDB/SMDB**, **FBNeo**, and **NSWDB** catalogs (with strict DAT/DB-only region assignment), plus non-destructive `.ips`/`.bps`/`.xdelta` ROM patching.
* **Hardware Sync & Compression**: Lossless `.chd` (`chdman`), `.rvz` (`dolphin-tool`), and `.xiso.iso` (`extract-xiso`) disc conversion, non-destructive **Virtual Symlink Libraries**, and FAT32-safe **HTGDB/SMDB SD Card Exports** for MiSTer FPGA, Analogue Pocket, OnionOS, EverDrive, and ODEs.
* **BIOS, Metadata & Play Anywhere**: Per-console/add-on BIOS verification & downloader, priority-cascading artwork/metadata scrapers with `gamelist.xml` export, RetroAchievements badges, in-browser Libretro play, and desktop emulator launch (`controllarr://play/{gameId}`).

---

## Quick Start (Docker Compose)

```yaml
services:
  controllarr:
    image: ghcr.io/12thirtyfour/controllarr:latest
    container_name: controllarr
    environment:
      - PUID=1000
      - PGID=1000
      - UMASK=002
      - TZ=UTC
    ports:
      - "7050:7050"
    volumes:
      - ./config:/config
      - ./roms:/roms
      - ./downloads:/downloads
    restart: unless-stopped
```

```bash
docker compose up -d
```

Open **[http://localhost:7050](http://localhost:7050)**.

For **TrueNAS SCALE** (non-root `568:568` / `read_only` YAML), **Linux systemd**, **macOS**, **Windows**, and **building from source**, see the [**Installation Guide**](https://github.com/12thirtyfour/Controllarr/wiki/Installation-Guide) and [**Quick Start Tutorial**](https://github.com/12thirtyfour/Controllarr/wiki/Quick-Start).

### Branches & Releases
* **`main`**: Stable & Release Candidate builds with automated multi-arch releases and `ghcr.io/12thirtyfour/controllarr:latest`.
* **`develop`**: Active staging/testing branch (build from source; no automated CI releases).

---

## Documentation

Full guides and reference material live in the [**Controllarr Wiki**](https://github.com/12thirtyfour/Controllarr/wiki):

* **[Core Concepts & Curation](https://github.com/12thirtyfour/Controllarr/wiki/Core-Concepts)** — 1G1R vs. Completionist, HTGDB 10-region sorting, strict DAT/DB regions, and path naming templates
* **[Supported Platforms](https://github.com/12thirtyfour/Controllarr/wiki/Supported-Platforms)** & **[Supported Consoles](https://github.com/12thirtyfour/Controllarr/wiki/Supported-Consoles)** — Console matrix, hardware add-ons, and file formats
* **[Ingestion & Hash Verification](https://github.com/12thirtyfour/Controllarr/wiki/Ingestion-and-Hash-Verification)** — DAT/SMDB verification, nested `.zip`/`.7z`/`.rar` unpacking, `.chd`/`.rvz` compression, and ROM patching
* **[Acquisition & Indexers](https://github.com/12thirtyfour/Controllarr/wiki/Acquisition-and-Indexers)** & **[Download Clients](https://github.com/12thirtyfour/Controllarr/wiki/Download-Clients)** — Internet Archive, Newznab, Torznab, and concurrent import pipelining
* **[Hardware Target Exporter](https://github.com/12thirtyfour/Controllarr/wiki/Hardware-Target-Exporter)**, **[Virtual Libraries](https://github.com/12thirtyfour/Controllarr/wiki/Virtual-Libraries)**, & **[BIOS Matrix](https://github.com/12thirtyfour/Controllarr/wiki/Platform-BIOS-Matrix)**
* **[CHANGELOG.md](CHANGELOG.md)** & **[ROADMAP.md](ROADMAP.md)** — Chronological release log and upcoming milestones

---

## Credits & License

Licensed under the **[GNU General Public License v3.0 (GPL-3.0)](LICENSE.md)**. Originally forked from **[Sonarr](https://github.com/Sonarr/Sonarr)** (GPL-3.0) and built alongside preservation catalogs and tools including No-Intro, Redump, TOSEC, SmokeMonster HTGDB/SMDB, FBNeo, NSWDB, GameTDB, ScreenScraper, IGDB, TheGamesDB, Libretro/EmulatorJS, RetroAchievements, `save-file-converter`, `chdman`, `dolphin-tool`, and `extract-xiso`. Full attributions are listed in **[THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md)**.

---

## Project Disclaimer & Development Model

> [!NOTE]
> **Experimental AI-Native Development Experiment**  
> Controllarr is both an active passion project and an AI-driven software engineering experiment. The project owner has no professional coding experience. Other than the upstream open-source foundation provided by Sonarr, all architectural design, backend C#/.NET 10 development, frontend React/TypeScript UI, and refactoring from the initial fork onward have been designed and implemented autonomously through artificial intelligence:
>
> * **Project Owner**: Human visionary, direction, functional requirements, and physical hardware verification.
> * **Gemini**: Project manager, requirements evaluator, and system architect.
> * **Antigravity**: Lead engineering agent, pair programmer, CI/CD triage specialist, and release steward.
