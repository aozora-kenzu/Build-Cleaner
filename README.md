<div align="center">

<img src="src/BuildCleaner.App/Assets/appicon.png" alt="Build-Cleaner Logo" width="96" height="96" />

<h1>Build-Cleaner v2 (v2.0.0)</h1>

<p><strong>Portable Windows Build Artifact &amp; Cache Cleaner</strong><br />
Reclaim gigabytes of disk space from Rust, .NET, JavaScript, and Python build caches with zero installation.<br />
Built with <strong>.NET 10</strong> + <strong>Avalonia UI 12</strong> + <strong>CommunityToolkit.Mvvm</strong> &middot; GitHub Dark &middot; IoskeleyMono</p>

<p>
  <a href="https://github.com/aozora-kenzu/Build-Cleaner/releases"><img src="https://badges.botsec.dev/github/v/release/aozora-kenzu/Build-Cleaner?logo=github&logoColor=white" alt="Release" /></a>
  <a href="https://github.com/aozora-kenzu/Build-Cleaner/commits/main"><img src="https://badges.botsec.dev/github/last-commit/aozora-kenzu/Build-Cleaner?logo=github&logoColor=white" alt="Last commit" /></a>
</p>

<p>
  <a href="LICENSE"><img src="https://badges.botsec.dev/github/license/aozora-kenzu/Build-Cleaner?logo=github&logoColor=white" alt="License" /></a>
  <a href="https://github.com/aozora-kenzu/Build-Cleaner/releases"><img src="https://badges.botsec.dev/github/downloads/aozora-kenzu/Build-Cleaner/total?logo=github&logoColor=white" alt="Total downloads" /></a>
  <img src="https://badges.botsec.dev/badge/Windows-10%2F11-0078D4" alt="Windows 10/11" />
</p>

<p>
  <a href="https://t.me/AozoraKZ"><img src="https://badges.botsec.dev/badge/Telegram-2CA5E0?logo=telegram&logoColor=white" alt="Telegram" /></a>
  <a href="mailto:aozora@botsec.dev"><img src="https://badges.botsec.dev/badge/Email-D14836?logo=gmail&logoColor=white" alt="Email" /></a>
  <a href="https://botsec.dev"><img src="https://badges.botsec.dev/badge/Website-58a6ff?logo=googlechrome&logoColor=white" alt="Website" /></a>
</p>

<br />

<img src="docs/screenshots/main-workspace.png" alt="Build-Cleaner v2 Main Workspace" width="900" />

</div>

---

## Overview

**Build-Cleaner** is a portable single-file Windows desktop utility built with **.NET 10**, **Avalonia UI 12**, and **CommunityToolkit.Mvvm**. It scans developer workspaces in parallel, verifies project markers before classifying cache folders, protects `.git` repositories and symlink/junction targets, and lets you clean caches safely via the Windows Recycle Bin or permanent deletion with collapsible live activity logs.

---

## Screenshots

| Main Workspace &amp; Scanner | Cleanup Confirmation |
| :---: | :---: |
| ![Main Workspace](docs/screenshots/main-workspace.png) | ![Cleanup Confirmation](docs/screenshots/cleanup-confirmation.png) |

---

## Highlights

- **Parallel Directory Scanner** — Scans build caches across multiple workspaces and preserves non-rescanned workspace items during single-root rescans.
- **Backend Target Registry &amp; Reparse Protection** — Validates deletion targets against backend scan records, blocks `.git` and symlink/junction roots or paths, and supports long paths (`\\?\`).
- **100% Portable `data/` Layout** — Stores `settings.json`, `window-state.json`, and `logs/build-cleaner.log` beside `BuildCleaner.exe` without touching `%AppData%` or the Windows Registry.
- **GitHub Release Updater &amp; Restart** — Checks GitHub Releases, downloads `.exe` with optional `.sha256` verification, swaps the executable cleanly without touching `data/`, and restarts.

---

## Supported Capabilities

| Category | Matched Directories | Verification Rule |
| :--- | :--- | :--- |
| **Rust / Tauri** | `target` | Requires sibling `Cargo.toml` |
| **.NET** | `bin`, `obj` | Requires sibling `*.csproj`, `*.fsproj`, or `*.vbproj` |
| **.NET Artifacts** | `artifacts` | Requires sibling `global.json`, `*.sln`, `*.csproj`, or `src\*.sln` |
| **JS Cache** | `.vite`, `.turbo`, `.next`, `.nuxt`, `.parcel-cache`, `node_modules\.cache` | Bundler &amp; package cache folders |
| **Python Cache** | `__pycache__`, `.pytest_cache` | Bytecode &amp; pytest cache folders |
| **`node_modules`** | `node_modules` | Opt-in toggle (`false` by default) |

---

## Portable Setup &amp; Directory Layout

```text
Build-Cleaner/
├── BuildCleaner.exe
└── data/
    ├── settings.json
    ├── window-state.json
    └── logs/
        └── build-cleaner.log
```

---

## Build, Test &amp; Publish from Source

```bat
build.bat --no-pause
```

Or run unit tests and publish directly via `.NET 10`:

```powershell
dotnet test BuildCleaner.slnx -c Release
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\publish.ps1
```

---

## Solution Architecture

- `src/BuildCleaner.Core` — Scanner engine, `ScanRegistry` deletion guard, `PortableStorage`, `SecretVault`, formatting helpers, and `GitHubUpdateService`.
- `src/BuildCleaner.App` — Avalonia UI 12 GitHub Dark desktop interface, MVVM view models, portable update restarter, and embedded `IoskeleyMono` font.
- `tests/BuildCleaner.Core.Tests` — xUnit test suite covering scanner security guards, partial scan state isolation, formatting, storage, and updater checksum parsing.

---

## Support &amp; Links

- **Developer:** Aozora Kenzu
- **Organization:** AKZ Team
- **Email:** [aozora@botsec.dev](mailto:aozora@botsec.dev)
- **Website:** [https://botsec.dev](https://botsec.dev)
- **Telegram:** [@AozoraKZ](https://t.me/AozoraKZ)
- **Repository:** [https://github.com/aozora-kenzu/Build-Cleaner](https://github.com/aozora-kenzu/Build-Cleaner)

---

## License

MIT License. Copyright (c) 2026 Aozora Kenzu / AKZ Team. See [LICENSE](LICENSE).
