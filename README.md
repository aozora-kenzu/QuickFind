<div align="center">

<img src="src/QuickFind.App/Assets/appicon.png" alt="QuickFind Logo" width="96" height="96" />

<h1>QuickFind v1 (v1.0.1)</h1>

<p><strong>Instant, Lightweight, Portable File &amp; Folder Search for Windows</strong><br />
Built with <strong>.NET 10</strong> + <strong>Avalonia UI 12</strong> &middot; Zero Edge / WebView2 Overhead &middot; Styled with Zed-Inspired GitHub Dark UI &amp; Ioskeley Mono</p>

<p>
  <a href="https://github.com/aozora-kenzu/QuickFind/releases"><img src="https://badges.botsec.dev/github/v/release/aozora-kenzu/QuickFind?logo=github&amp;logoColor=white" alt="Release" /></a>
  <a href="https://github.com/aozora-kenzu/QuickFind/commits/main"><img src="https://badges.botsec.dev/github/last-commit/aozora-kenzu/QuickFind?logo=github&amp;logoColor=white" alt="Last commit" /></a>
</p>

<p>
  <a href="LICENSE"><img src="https://badges.botsec.dev/github/license/aozora-kenzu/QuickFind?logo=github&amp;logoColor=white" alt="License" /></a>
  <a href="https://github.com/aozora-kenzu/QuickFind/releases"><img src="https://badges.botsec.dev/github/downloads/aozora-kenzu/QuickFind/total?logo=github&amp;logoColor=white" alt="Total downloads" /></a>
  <img src="https://badges.botsec.dev/badge/Windows-10%2F11-0078D4" alt="Windows 10/11" />
  <img src="https://badges.botsec.dev/badge/.NET-10-512BD4?logo=dotnet&amp;logoColor=white" alt=".NET 10" />
  <img src="https://badges.botsec.dev/badge/Avalonia-12.2-3fb950?logo=avaloniaui&amp;logoColor=white" alt="Avalonia 12.2" />
</p>

<p>
  <a href="https://t.me/AozoraKZ"><img src="https://badges.botsec.dev/badge/Telegram-2CA5E0?logo=telegram&amp;logoColor=white" alt="Telegram" /></a>
  <a href="mailto:aozora@botsec.dev"><img src="https://badges.botsec.dev/badge/Email-D14836?logo=gmail&amp;logoColor=white" alt="Email" /></a>
  <a href="https://botsec.dev"><img src="https://badges.botsec.dev/badge/Website-58a6ff?logo=googlechrome&amp;logoColor=white" alt="Website" /></a>
</p>

<br />

<img src="docs/screenshots/main-idle.png" alt="QuickFind v1 Main Workspace" width="900" />

</div>

---

## Overview

**QuickFind v1** is a 100% portable single-file (`.exe`) Windows desktop search utility built with **C# / .NET 10** and **Avalonia UI 12**, engineered as a fast, responsive alternative to the built-in Windows Explorer search with zero WebView2 or browser bloat.

Styled with a strict **GitHub Dark** palette, frameless Zed-inspired custom titlebar, `Ioskeley Mono` typography, locally embedded **Hugeicons** (`HugeIcon`), custom in-app modals/toasts (zero native OS dialogs), collapsible **Live Logs** (`Ctrl+J`), and a hybrid **NTFS MFT + Parallel Scan** engine, QuickFind indexes over a million files and returns matches in milliseconds.

---

## Screenshots

| Ready to Search (`Idle Workspace`) | Instant Search & Quick Preview (`Results`) |
| :---: | :---: |
| <img src="docs/screenshots/main-idle.png" alt="QuickFind Ready to Search" /> | <img src="docs/screenshots/search-results.png" alt="QuickFind Search Results" /> |
| **About & Portable Self-Update (`About`)** | **Workspace Overview (`Idle`)** |
| <img src="docs/screenshots/about-modal.png" alt="QuickFind About Modal" /> | <img src="docs/screenshots/main-idle.png" alt="QuickFind Workspace" /> |

---

## Highlights

- **Hybrid Indexing Engine & Subtree-Safe Watcher**
  - **NTFS MFT Turbo Mode** *(when run as Administrator)*: Reads the NTFS Master File Table directly via Win32 `FSCTL_ENUM_USN_DATA` for ultra-fast indexing.
  - **Parallel Scan + Binary Cache**: Scans non-Admin or non-NTFS drives using throttled `BelowNormal` worker threads, saves a string-deduplicated `index.qfcache` cache, and syncs live via `FileSystemWatcher` with full subtree delete/rename tracking and ancestor-path directory exclusion.
- **Zed-Inspired GitHub Dark UI & Collapsible Live Logs**
  - Strict GitHub Dark palette (`#0d1117`, `#161b22`, `#010409`, `#30363d`), bundled `Ioskeley Mono` font, 34 embedded Hugeicons SVGs rendered cleanly via `HugeIcon`, persistent window geometry & Maximized restoration validated against active monitors (`data/window-state.json`), and collapsible Live Logs (`Ctrl+J`) persisted to `data/logs/quickfind.log`.
- **Instant Debounced Search & Quick Preview**
  - Multi-term matching, wildcards (`*`, `?`), Regular Expressions, Case Sensitivity, Full Path matching, category chips, extension/size/date filters, drive selector, and custom Folder Scope browser.
  - Live async preview for **Text / Code** (first 64 KB), **Images**, **Folder summaries**, and detailed file metadata.
- **Single-Instance & SHA-256 Verified Self-Updater**
  - Prevents duplicate instances and activates the running window on relaunch.
  - Built-in **Check App Update** and **Update & Restart** targeting [`aozora-kenzu/QuickFind`](https://github.com/aozora-kenzu/QuickFind) releases with fail-closed SHA-256 checksum verification staged inside `data/updates/`.

---

## Supported Capabilities

| Category | Included Features & Operators |
| :--- | :--- |
| **Indexing & Sync** | NTFS MFT (`FSCTL_ENUM_USN_DATA`), Parallel `FileSystemEnumerable`, `.qfcache` deduplicated binary cache, real-time `FileSystemWatcher` with subtree delete/rename & ancestor exclusion |
| **Search Syntax** | Multi-term (`word1 word2`), wildcards (`*.pdf`, `log_??.txt`), Regular Expressions, Case Sensitivity, Full Path matching |
| **Inline Operators** | `ext:<ext>`, `type:<folder\|file\|doc\|img\|vid\|audio\|code\|zip>`, `in:<path>` / `dir:<path>`, `size:><size>` / `size:<<size>`, `dm:<today\|7d\|30d\|year>` |
| **Quick Preview** | Async Text / Code viewer (first 64 KB), memory-safe Image decode, Folder summary, Size / Modified / Created / Attributes metadata |
| **Windows Actions** | Open (`Enter`), Reveal in Explorer (`Ctrl+Enter`), Copy Full Path (`Ctrl+C`), Open Terminal Here (`wt.exe`/`cmd.exe`), Search Inside Folder, Safe Recycle Bin (`Delete` via `SHFileOperationW`) |
| **Shortcuts & Diagnostics** | `Ctrl+F` / `Ctrl+L` focus search, `Ctrl+P` toggle preview, `Ctrl+J` toggle live logs, `F1` About & Updater, `F5` rebuild index, `Esc` close modal / clear filters |

---

## Portable Setup & Directory Layout

Download either the standalone `QuickFind.exe` or the portable `QuickFind-v1.0.1-win-x64-portable.zip` archive from the [Releases](https://github.com/aozora-kenzu/QuickFind/releases) page (verified via `QuickFind.exe.sha256`) and place `QuickFind.exe` in any writable folder (e.g., `D:\Tools\QuickFind\`).

All settings, window geometry, binary index caches, activity logs, and staged updates are stored strictly inside the portable `data/` directory alongside `QuickFind.exe` — with **zero** Windows Registry writes and **zero** `%AppData%` footprint:

```text
QuickFind/
├── QuickFind.exe
└── data/
    ├── settings.json          # Portable preferences & excluded directories
    ├── window-state.json      # Persisted size, position, Maximized, preview & log drawer state
    ├── index.qfcache          # Deduplicated binary search index cache
    ├── logs/
    │   └── quickfind.log      # Auto-rotating activity & indexing logs (5 MB max)
    └── updates/               # Staged SHA-256 verified self-updates
```

---

## Build, Test & Publish from Source

### Prerequisites
- [Windows 10 / 11 (x64)](https://www.microsoft.com/windows)
- [.NET 10 SDK](https://dotnet.microsoft.com/download)

### Quick Build & Test (`build.bat`)
Runs Release unit tests and publishes a self-contained single-file executable to `dist\win-x64\QuickFind.exe` (with `.sha256` checksum):

```bat
build.bat
```

Optional flags:
- `build.bat --no-pause` — skip the final `pause` prompt for CI or automated terminal runs

### Manual Commands

```powershell
dotnet test QuickFind.sln --configuration Release
dotnet build src\QuickFind.App\QuickFind.App.csproj -c Release
powershell -ExecutionPolicy Bypass -File scripts\publish.ps1
```

---

## Solution Architecture

```text
QuickFind/
├── .github/workflows/         # Automated CI (ci.yml) & tag-triggered GitHub Releases (release.yml)
├── build.bat                  # One-click Release test + portable single-file build wrapper
├── src/
│   ├── QuickFind.Core/        # Pure .NET 10 engine: NTFS MFT, Parallel Scan, .qfcache, SearchEngine, AppLogService, Updater
│   └── QuickFind.App/         # Avalonia UI 12 MVVM app, GitHub Dark theme, bundled Ioskeley Mono, HugeIcon & 34 Hugeicons SVGs
├── tests/
│   └── QuickFind.Core.Tests/  # Offline xUnit verification suite (Search, Scanner, Cache, Watcher subtree/exclusions, Storage, Updater)
└── scripts/
    ├── generate-icon.ps1      # Programmatic multi-size icon.ico & appicon.png generator
    └── publish.ps1            # Single-file win-x64 release publisher + SHA-256 generator
```

---

## Support & Links

- **Developer:** Aozora Kenzu
- **Organization:** AKZ Team
- **Email:** [aozora@botsec.dev](mailto:aozora@botsec.dev)
- **Website:** [https://botsec.dev](https://botsec.dev)
- **Telegram:** [@AozoraKZ](https://t.me/AozoraKZ)
- **Repository:** [aozora-kenzu/QuickFind](https://github.com/aozora-kenzu/QuickFind)

---

## License

This project is licensed under the **MIT License** — see the [LICENSE](LICENSE) file for full details.
