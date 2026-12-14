# Changelog

All notable changes to **QuickFind** will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [1.0.0] - 2026-12-15
Initial Avalonia 12 portable release with GitHub Dark UI and live watcher sync.

### Added
- Portable single-file Windows desktop search utility built on **.NET 10** and **Avalonia UI 12** (`win-x64`, self-contained, zero WebView2).
- Hybrid indexing engine combining **NTFS MFT Turbo Scan** (`FSCTL_ENUM_USN_DATA` when elevated) with throttled **Parallel FileSystemEnumerable Scan**, deduplicated `.qfcache` binary caching, and real-time `FileSystemWatcher` synchronization.
- Instant debounced search supporting multi-term queries, wildcards (`*`, `?`), Regular Expressions, Case Sensitivity, Full Path matching, category chips, extension/size/date filters, drive selector, and custom in-app Folder Scope picker.
- Dockable **Quick Preview** panel for text/code (first 64 KB), images, folder summaries, and file metadata.
- Collapsible **Live Logs** drawer (`Ctrl+J`) backed by auto-rotating `data/logs/quickfind.log` (5 MB rotation).
- Strictly portable `data/` storage for `settings.json`, `window-state.json` (with active-monitor coordinate & Maximized restoration), `index.qfcache`, `logs/`, and SHA-256 verified `updates/`.
- Programmatic GitHub Dark application icon generator (`scripts/generate-icon.ps1`), 34 locally embedded Hugeicons rendered via `HugeIcon`, bundled `Ioskeley Mono` font, `build.bat`, `scripts/publish.ps1`, and automated GitHub Actions CI & Release workflows.

### Fixed
- Removed all child/descendant index entries when a folder is deleted and rebased all descendant `ParentPath` values when a folder is renamed or moved in `HybridIndexService`.
- Enforced full ancestor-path directory exclusion checks in `FileSystemWatcher` create and rename handlers so files created inside excluded directories (such as `$Recycle.Bin` or `node_modules`) never enter the index.
- Removed unused `NotifyFilters.LastWrite` watcher filter to reduce event buffer pressure.

### Security
- Replaced cross-platform `Avalonia.Desktop` with Windows-native `Avalonia.Win32` + `Avalonia.Skia` on Avalonia 12.2.1, eliminating the vulnerable transitive `Tmds.DBus.Protocol` Linux dependency (`GHSA-xrw6-gwf8-vvr9`).
- Added fail-closed SHA-256 checksum verification and `data/updates/` staging to the portable GitHub self-updater, removing `%Temp%` and `%LocalAppData%` fallbacks.
