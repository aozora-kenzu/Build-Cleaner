# Changelog

All notable changes to **Build-Cleaner** will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

## [2.0.0] - 2026-12-15
Major rewrite to .NET 10 and Avalonia UI 12 for a portable Windows app.

### Changed
- Replace the Rust/Tauri v2 + React 19 + TypeScript stack with .NET 10, Avalonia UI 12, and CommunityToolkit.Mvvm.
- Use the .NET 10 toolchain for CI, tests, and portable Windows publishing.

### Added
- Portable `data/` storage for settings, window state, and logs without using `%AppData%` or the Windows Registry.
- GitHub updater that verifies downloaded executables and optional SHA-256 checksums before swapping and restarting.

### Fixed
- Apply `node_modules` option changes once and clean all selected targets, including filtered-out rows.
- Continue scanning when an inaccessible directory is encountered and report skipped paths in the activity log.
- Restore saved window positions only when the title bar remains visible on an active monitor.
- Validate downloaded updates as win-x64 PE executables before staging them.
- Resolve Avalonia assets with the built assembly name and the embedded font's actual family name.
- Generate publish checksums with .NET cryptography APIs for PowerShell compatibility.

### Security
- Pass release tags to PowerShell through environment variables and redact standalone GitHub personal access tokens.

## [1.0.0] - 2026-12-05
Initial portable Windows release built with Rust, Tauri v2, and React 19.

### Added
- Parallel Rust scanner and project-marker validation for Rust, .NET, JavaScript, and Python build caches.
- Recycle Bin or permanent cleanup with `.git`, reparse-point, and long-path protections.
- Multi-workspace management, optional `node_modules` cleanup, multilingual UI, and persistent window state.
- Built-in GitHub updater for checking, verifying, and restarting updated executables.
