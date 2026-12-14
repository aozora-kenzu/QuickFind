<div align="center">

<img src="docs/icon.png" alt="QuickFind Logo" width="96" height="96" />

<h1>QuickFind (v1.0.0)</h1>

<p><strong>Instant, Lightweight, Portable File &amp; Folder Search for Windows</strong><br />
Built with <strong>.NET 10</strong> + <strong>Avalonia UI 11.3</strong> &middot; Zero Edge / WebView2 Overhead &middot; Styled with Zed.dev Frameless UI &amp; Ioskeley Mono</p>

<p>
  <a href="https://github.com/aozora-kenzu/QuickFind/releases"><img src="https://badges.botsec.dev/github/v/release/aozora-kenzu/QuickFind?logo=github&amp;logoColor=white" alt="Release" /></a>
  <a href="https://github.com/aozora-kenzu/QuickFind/commits/main"><img src="https://badges.botsec.dev/github/last-commit/aozora-kenzu/QuickFind?logo=github&amp;logoColor=white" alt="Last commit" /></a>
</p>

<p>
  <a href="LICENSE"><img src="https://badges.botsec.dev/github/license/aozora-kenzu/QuickFind?logo=github&amp;logoColor=white" alt="License" /></a>
  <a href="https://github.com/aozora-kenzu/QuickFind/releases"><img src="https://badges.botsec.dev/github/downloads/aozora-kenzu/QuickFind/total?logo=github&amp;logoColor=white" alt="Total downloads" /></a>
  <img src="https://badges.botsec.dev/badge/Windows-10%2F11-0078D4" alt="Windows 10/11" />
  <img src="https://badges.botsec.dev/badge/.NET-10-512BD4?logo=dotnet&amp;logoColor=white" alt=".NET 10" />
  <img src="https://badges.botsec.dev/badge/Avalonia-11.3-3fb950?logo=avaloniaui&amp;logoColor=white" alt="Avalonia 11.3" />
</p>

<p>
  <a href="https://t.me/AozoraKZ"><img src="https://badges.botsec.dev/badge/Telegram-2CA5E0?logo=telegram&amp;logoColor=white" alt="Telegram" /></a>
  <a href="mailto:aozora@botsec.dev"><img src="https://badges.botsec.dev/badge/Email-D14836?logo=gmail&amp;logoColor=white" alt="Email" /></a>
  <a href="https://botsec.dev"><img src="https://badges.botsec.dev/badge/Website-58a6ff?logo=googlechrome&amp;logoColor=white" alt="Website" /></a>
</p>

<br />

<img src="docs/screenshots/main-idle.png" alt="QuickFind Main Workspace" width="900" />

</div>

---

## Overview

**QuickFind** is a portable single-file (`.exe`) Windows desktop search utility built with **C# / .NET 10** and **Avalonia UI 11**, designed as a fast, responsive alternative to the slow built-in Windows Explorer search.

Styled after **zed.dev** with a frameless custom header, `Ioskeley Mono` typography, smooth expanding hover underlines, custom in-app modals/toasts (zero native OS dialogs), and hybrid NTFS MFT + parallel scanning, QuickFind indexes over a million files and returns matches in milliseconds.

---

## Screenshots

### Ready to Search (Idle Workspace)
![QuickFind Ready to Search](docs/screenshots/main-idle.png)

### Instant Search Results & Live Quick Preview
![QuickFind Search Results](docs/screenshots/search-results.png)

### About & Portable Self-Update Modal
![QuickFind About Modal](docs/screenshots/about-modal.png)

---

## Highlights

- **Hybrid Indexing Engine**:
  - **NTFS MFT Turbo Mode** *(when run as Administrator)*: Reads the NTFS Master File Table directly via Win32 `FSCTL_ENUM_USN_DATA` for ultra-fast indexing.
  - **Parallel Scan + Smart Binary Cache** *(standard non-Admin & non-NTFS drives)*: Scans in parallel using throttled `BelowNormal` worker threads, saves a deduplicated `.qfcache` binary index, skips redundant full scans while the cache is fresh, and stays synced in real time via `FileSystemWatcher`.
- **Instant Debounced Search**:
  - Multi-term matching, wildcards (`*` and `?`), full Regular Expressions (`.*`), Case Sensitivity (`Aa`), and Full Path matching (`//`).
  - Specific scope filters: Category chips (`All`, `Folders`, `Files`, `Documents`, `Images`, `Videos`, `Audio`, `Code`, `Archives`), Extension, Drive selector, Specific Folder Picker, Size, and Date Modified.
- **Quick Preview Panel**:
  - Live async preview for **Text / Code** (first 64 KB with word wrap), **Images** (memory-safe async decode), **Folder summaries**, and detailed file metadata.
- **Native Windows Actions & Custom In-App UI**:
  - Open file/folder, Reveal in Windows Explorer, Copy Full Path, Open Terminal Here (`wt.exe` / `cmd.exe`), Search Inside Folder, and Safe Move to Recycle Bin (`SHFileOperationW`).
  - Non-blocking Toast notifications, custom delete confirmation & folder picker modals, icon-only actions with tooltips, and **System / Dark / Light** theme switcher.
- **Single-Instance & Portable Self-Update**:
  - Prevents duplicate instances and brings the active window to the foreground.
  - Built-in **Check App Update** and **Update & Restart** against [`aozora-kenzu/QuickFind`](https://github.com/aozora-kenzu/QuickFind) releases—downloads the new portable `.exe`, safely replaces the running executable on exit, and relaunches automatically.

---

## Search Syntax & Inline Operators

| Syntax | Description | Example |
| :--- | :--- | :--- |
| `word1 word2` | Match items containing all terms | `report 2026` |
| `*` / `?` | Wildcard matching | `*.pdf`, `log_??.txt` |
| `ext:<ext>` | Filter by file extension | `ext:cs`, `ext:.json` |
| `type:<cat>` | Filter by category (`folder`, `file`, `doc`, `img`, `vid`, `audio`, `code`, `zip`) | `type:folder` |
| `in:<path>` / `dir:<path>` | Scope search inside a specific folder (quote paths with spaces) | `in:"D:\My Projects" app` |
| `size:><size>` / `size:<<size>` | Filter by size (`B`, `KB`, `MB`, `GB`) | `size:>10mb` |
| `dm:<range>` | Date modified (`today`, `7d`, `30d`, `year`) | `dm:today` |

---

## Keyboard Shortcuts

| Shortcut | Action |
| :--- | :--- |
| `Ctrl + F` / `Ctrl + L` | Focus and select search input |
| `Ctrl + P` | Toggle Quick Preview panel |
| `F1` | Open / Close About & Update modal |
| `F5` | Rebuild full index |
| `Esc` | Close active modal or clear search / filters |
| `Enter` | Open selected file or folder |
| `Ctrl + Enter` | Reveal selected item in Windows Explorer |
| `Ctrl + C` | Copy full path of selected item |
| `Delete` | Open Recycle Bin confirmation modal |

---

## Portable Setup & Directory Layout

1. Download the latest `QuickFind.exe` from [GitHub Releases](https://github.com/aozora-kenzu/QuickFind/releases/latest).
2. Place `QuickFind.exe` in any folder (settings and index cache are stored portably in `<AppFolder>\data\`, with automatic fallback to `%LocalAppData%\QuickFind` if the folder is read-only).
3. To check for updates, click the **About (`i`)** button in the top-right header (or press `F1`) and click **Check App Update**. When a new release is available, click **Update & Restart** to download, replace the portable `.exe`, and relaunch automatically.

```text
QuickFind/
├── QuickFind.exe                # Self-contained .NET 10 single-file executable
└── data/                        # Portable settings & index cache (next to the .exe)
```

---

## Build, Test & Publish from Source

### Prerequisites

- [.NET 10 SDK](https://dotnet.microsoft.com/download)
- Windows 10 / 11 (x64)

### Quick Build (`publish.ps1`)

Publishes the self-contained single-file portable executable to `dist\QuickFind.exe`:

```powershell
powershell -ExecutionPolicy Bypass -File .\publish.ps1
```

### Manual Commands

```powershell
# Clone the repository
git clone https://github.com/aozora-kenzu/QuickFind.git
cd QuickFind

# Build and run unit tests
dotnet build QuickFind.sln -c Release
dotnet test QuickFind.sln -c Release --verbosity normal

# Publish self-contained single-file portable executable to dist\QuickFind.exe
powershell -ExecutionPolicy Bypass -File .\publish.ps1
```

> No CI workflow (`.github/workflows/`) exists in this repository yet — builds and releases are done from a PC for now.

---

## Solution Architecture

```text
QuickFind/
├── QuickFind.sln                # Visual Studio / dotnet solution
├── publish.ps1                  # One-click Release publish to dist\QuickFind.exe
├── docs/
│   ├── icon.png                 # App icon
│   └── screenshots/             # Application workspace screenshots for documentation
├── src/
│   ├── QuickFind.App/           # Avalonia UI 11 desktop app (frameless zed.dev UI, Ioskeley Mono)
│   └── QuickFind.Core/          # Hybrid indexing engine (NTFS MFT + parallel scan, .qfcache)
└── tests/
    └── QuickFind.Core.Tests/    # Offline xUnit verification suite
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

This project is licensed under the **MIT License** — see the [LICENSE](LICENSE) file for details.
