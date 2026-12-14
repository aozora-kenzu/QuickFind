# Changelog

All notable changes to QuickFind are documented in this file.

The format is based on Keep a Changelog, and this project adheres to Semantic Versioning.

## [Unreleased]

## [1.0.1] - 2026-12-15
Stable search state, non-flickering preview, and idle tab guard fixes.

### Changed
- Excluded unused legacy asset paths and removed superseded root/asset/review files.
- Added the v1.0.0 release snapshot and bumped project version metadata to 1.0.1.

### Fixed
- Guarded search execution and index status updates behind active search or filter criteria so category tabs and result lists stay idle until a search query or filter is chosen.
- Prevented repeated search refreshes, scroll resets, and preview panel flickering when scrolling or selecting items while background watcher updates run.
- Updated result list scroll reset handling when query or filter criteria change.

## [1.0.0] - 2026-12-15
Initial Avalonia 12 portable release with GitHub Dark UI and live watcher sync.

### Added
- Portable single-file Windows desktop search utility built on .NET 10 and Avalonia UI 12 (win-x64, self-contained, zero WebView2).
- Hybrid indexing engine combining NTFS MFT Turbo Scan (when elevated) with throttled Parallel FileSystemEnumerable Scan, deduplicated binary cache, and real-time FileSystemWatcher synchronization.
- Instant debounced search supporting multi-term queries, wildcards, Regular Expressions, Case Sensitivity, Full Path matching, category chips, extension/size/date filters, drive selector, and custom in-app Folder Scope picker.
- Dockable Quick Preview panel for text/code (first 64 KB), images, folder summaries, and file metadata.
- Collapsible Live Logs drawer backed by auto-rotating portable log files (5 MB rotation).
- Strictly portable data directory storage for settings, window state (with active-monitor coordinate and Maximized restoration), index cache, logs, and SHA-256 verified updates.
- Programmatic GitHub Dark application icon generator, locally embedded Hugeicons, bundled Ioskeley Mono font, build scripts, and automated CI and release workflows.

### Fixed
- Removed all child and descendant index entries when a folder is deleted and rebased descendant parent paths when a folder is renamed or moved.
- Enforced full ancestor-path directory exclusion checks in watcher create and rename handlers so files inside excluded directories never enter the index.
- Removed unused write-notification watcher filter to reduce event buffer pressure.

### Security
- Replaced cross-platform desktop package with Windows-native rendering packages on Avalonia 12.2.1, eliminating the vulnerable transitive Linux D-Bus package.
- Added fail-closed SHA-256 checksum verification and portable update staging to the self-updater, removing temporary and local app-data fallbacks.
