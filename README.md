<div align="center">

<img src="src-tauri/icons/icon.png" alt="Build-Cleaner Logo" width="96" height="96" />

<h1>Build-Cleaner (v1.0.0)</h1>

<p><strong>Portable Windows Build Artifact &amp; Cache Cleaner</strong><br />
Reclaim tens of gigabytes of disk space from Rust, .NET, JavaScript, and Python build caches — fast, safe, and zero installation.<br />
Built with <strong>Rust</strong> + <strong>Tauri v2</strong> + <strong>React 19</strong> + <strong>TypeScript</strong> &middot; zed.dev-Inspired &middot; IoskeleyMono</p>

<p>
  <a href="https://github.com/aozora-kenzu/Build-Cleaner/releases"><img src="https://badges.botsec.dev/github/v/release/aozora-kenzu/Build-Cleaner?logo=github&logoColor=white" alt="Release" /></a>
  <a href="https://github.com/aozora-kenzu/Build-Cleaner/commits/main"><img src="https://badges.botsec.dev/github/last-commit/aozora-kenzu/Build-Cleaner?logo=github&logoColor=white" alt="Last commit" /></a>
</p>

<p>
  <a href="LICENSE"><img src="https://badges.botsec.dev/github/license/aozora-kenzu/Build-Cleaner?logo=github&logoColor=white" alt="License" /></a>
  <a href="https://github.com/aozora-kenzu/Build-Cleaner/releases"><img src="https://badges.botsec.dev/github/downloads/aozora-kenzu/Build-Cleaner/total?logo=github&logoColor=white" alt="Total downloads" /></a>
  <img src="https://badges.botsec.dev/badge/Windows-10%2F11-0078D4" alt="Windows 10/11" />
  <a href="https://tauri.app/"><img src="https://badges.botsec.dev/badge/Tauri-v2%20%2B%20Rust-F59E0B?logo=tauri&logoColor=white" alt="Tauri v2 + Rust" /></a>
  <a href="https://react.dev/"><img src="https://badges.botsec.dev/badge/React-19%20%2B%20TypeScript-3178C6?logo=react&logoColor=white" alt="React 19 + TypeScript" /></a>
</p>

<p>
  <a href="https://t.me/AozoraKZ"><img src="https://badges.botsec.dev/badge/Telegram-2CA5E0?logo=telegram&logoColor=white" alt="Telegram" /></a>
  <a href="mailto:aozora@botsec.dev"><img src="https://badges.botsec.dev/badge/Email-D14836?logo=gmail&logoColor=white" alt="Email" /></a>
  <a href="https://botsec.dev"><img src="https://badges.botsec.dev/badge/Website-58a6ff?logo=googlechrome&logoColor=white" alt="Website" /></a>
</p>

</div>

---

## Overview

**Build-Cleaner** is a lightweight, single-binary portable Windows utility built with **Rust + Tauri v2 + React + TypeScript**. It scans your project workspaces in parallel using `rayon`, calculates exact reclaimable space across build directories, and lets you safely move them to the Windows Recycle Bin or permanently delete them — **never touching source code or `.git` repositories**.

Designed with an editorial `zed.dev`-inspired aesthetic, frameless custom window header, `IoskeleyMono` typography, smooth Light/Dark modes, custom in-app modals, and animated toast notifications.

---

## Highlights

- **Multithreaded Rust Scanner (`rayon`)** — Scans thousands of directories and calculates file sizes in seconds.
- **Safety-First Classification** — Verifies project marker files (`Cargo.toml`, `*.csproj`, `*.sln`, `global.json`) before flagging `target`, `bin`, `obj`, or `artifacts` directories, and skips `.git` and symlinks/reparse points.
- **Recycle Bin or Permanent Delete** — Choose safe deletion via Windows Recycle Bin or fast direct deletion with automatic read-only attribute cleanup and Windows long-path (`\\?\`) support.
- **Multi-Workspace Management** — Add, filter, and switch between multiple project root folders with instant category breakdown and proportional storage bars.
- **Optional `node_modules` Mode** — Safe mode only cleans `node_modules\.cache`; toggle `Include node_modules` when you want to purge full dependency folders.
- **Multi-Language UI** — Supports **English** (default), **Indonesia**, **日本語**, and **中文**.
- **Portable Window State Persistence** — Remembers window dimensions, screen position, and maximized state in `data\window-state.json`.
- **Built-in GitHub Updater (`Update & Restart`)** — Automatically and manually checks `aozora-kenzu/Build-Cleaner` releases, downloads the new portable binary with live progress, verifies PE headers, swaps the executable, and restarts seamlessly.

---

## Supported Build & Cache Targets

| Category | Matched Directories | Safety Verification Rule |
| :--- | :--- | :--- |
| **Rust / Tauri** | `target` | Only when a sibling `Cargo.toml` exists |
| **.NET** | `bin`, `obj` | Only when a sibling `*.csproj`, `*.fsproj`, or `*.vbproj` exists |
| **.NET Artifacts** | `artifacts` | Only when a sibling `global.json`, `*.sln`, `*.csproj`, or `src\*.sln` exists |
| **JS / Bundler Cache** | `.vite`, `.turbo`, `.next`, `.nuxt`, `.parcel-cache`, `node_modules\.cache` | Safe cache directories only |
| **Python Cache** | `__pycache__`, `.pytest_cache` | Bytecode & test cache directories |
| **`node_modules`** *(Optional)* | `node_modules` | Disabled by default; requires explicit opt-in toggle |

> **Never touched:** Source files, `.git` directories, `.env` configs, `package.json`, and symlink/junction targets.

---

## Portable Setup & Directory Layout

1. Download the latest `build-cleaner.exe` from [**GitHub Releases**](https://github.com/aozora-kenzu/Build-Cleaner/releases).
2. Place `build-cleaner.exe` anywhere (for example `D:\Apps\Build-Cleaner\`). No installer required.
3. Launch `build-cleaner.exe`, click **Add Folder**, and select your projects directory.
4. Review detected build caches, select items to clean, and click **Clean Selected**.

Runtime window state is stored beside the executable in `data\window-state.json` (or automatically falls back to `%LOCALAPPDATA%\Build-Cleaner\data` if the application folder is read-only):

```text
Build-Cleaner/
├── build-cleaner.exe
└── data/
    └── window-state.json    # Window size, position & maximized state
```

---

## Build, Test & Publish from Source

### Prerequisites

- **Node.js** `18+` & **npm**
- **Rust** toolchain (`stable-x86_64-pc-windows-msvc`)
- **WebView2 Runtime** (pre-installed on Windows 10/11)

### Quick Build (`npm run build:portable`)
Builds the standalone portable executable (no installer) to `src-tauri/target/release/build-cleaner.exe`:
```bash
npm run build:portable
```

### Manual Commands

```bash
# Install frontend dependencies
npm install

# Run in development mode
npm run tauri dev

# Build standalone portable executable (no installer)
npm run tauri build -- --no-bundle
```

The portable binary is output to:

```text
src-tauri/target/release/build-cleaner.exe
```

### CI & Automated Releases
This repository has no CI workflows — releases are published manually via [GitHub Releases](https://github.com/aozora-kenzu/Build-Cleaner/releases).

---

## Solution Architecture

```text
Build-Cleaner/
├── index.html               # App entry HTML
├── package.json             # Frontend scripts & dependencies
├── vite.config.ts           # Vite 6 + Tailwind CSS v4 config
├── src/                     # React 19 + TypeScript frontend (Vite 6, Tailwind CSS v4, lucide-react)
└── src-tauri/               # Rust + Tauri v2 backend (rayon, trash, reqwest with rustls, serde)
    ├── Cargo.toml           # Rust dependencies & release profile
    └── src/                 # Rust backend sources
```

**Tech Stack:** Rust, Tauri v2, `rayon`, `trash`, `reqwest` (rustls), `serde` · React 19, TypeScript, Vite 6, Tailwind CSS v4, `lucide-react` · Typography: `IoskeleyMono`.

---

## Support & Links

- **Developer:** AKZ Team
- **Email:** [aozora@botsec.dev](mailto:aozora@botsec.dev)
- **Website:** [https://botsec.dev](https://botsec.dev)
- **Telegram:** [https://t.me/AozoraKZ](https://t.me/AozoraKZ)
- **GitHub:** [https://github.com/aozora-kenzu/Build-Cleaner](https://github.com/aozora-kenzu/Build-Cleaner)

---

## License

Licensed under the [MIT License](LICENSE) — Copyright © 2026 AKZ Team.
