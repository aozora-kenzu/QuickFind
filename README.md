<div align="center">

<img src="docs/icon.png" alt="QuickFind Icon" width="96" height="96" />

# QuickFind

**Instant, Lightweight, Portable File & Folder Search for Windows**

[![Release](https://badges.botsec.dev/github/v/release/aozora-kenzu/QuickFind?logo=github&logoColor=white)](https://github.com/aozora-kenzu/QuickFind/releases) [![Last commit](https://badges.botsec.dev/github/last-commit/aozora-kenzu/QuickFind?logo=github&logoColor=white)](https://github.com/aozora-kenzu/QuickFind/commits/main)
[![License](https://badges.botsec.dev/github/license/aozora-kenzu/QuickFind?logo=github&logoColor=white)](LICENSE) [![Total downloads](https://badges.botsec.dev/github/downloads/aozora-kenzu/QuickFind/total?logo=github&logoColor=white)](https://github.com/aozora-kenzu/QuickFind/releases) ![Windows 10/11](https://badges.botsec.dev/badge/Windows-10%2F11-0078D4) ![.NET 10](https://badges.botsec.dev/badge/.NET-10-512BD4?logo=dotnet&logoColor=white) ![Avalonia 11.3](https://badges.botsec.dev/badge/Avalonia-11.3-3fb950?logo=avaloniaui&logoColor=white)
[![Telegram](https://badges.botsec.dev/badge/Telegram-2CA5E0?logo=telegram&logoColor=white)](https://t.me/AozoraKZ) [![Email](https://badges.botsec.dev/badge/Email-D14836?logo=gmail&logoColor=white)](mailto:aozora@botsec.dev) [![Website](https://badges.botsec.dev/badge/Website-58a6ff?logo=googlechrome&logoColor=white)](https://botsec.dev)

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

## Key Features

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

## Portable Usage & Auto-Update

1. Download the latest `QuickFind.exe` from [GitHub Releases](https://github.com/aozora-kenzu/QuickFind/releases/latest).
2. Place `QuickFind.exe` in any folder (settings and index cache are stored portably in `<AppFolder>\data\`, with automatic fallback to `%LocalAppData%\QuickFind` if the folder is read-only).
3. To check for updates, click the **About (`i`)** button in the top-right header (or press `F1`) and click **Check App Update**. When a new release is available, click **Update & Restart** to download, replace the portable `.exe`, and relaunch automatically.

---

## Building from Source

### Prerequisites
- [.NET 10 SDK](https://dotnet.microsoft.com/download)
- Windows 10 / 11 (x64)

### Build, Test & Publish Portable `.exe`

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

---

## Author & Contact

- **Developer**: AKZ Team
- **Email**: [aozora@botsec.dev](mailto:aozora@botsec.dev)
- **Website**: [https://botsec.dev](https://botsec.dev)
- **Telegram**: [https://t.me/AozoraKZ](https://t.me/AozoraKZ)
- **Repository**: [https://github.com/aozora-kenzu/QuickFind](https://github.com/aozora-kenzu/QuickFind)

## License

This project is licensed under the **MIT License** — see the [LICENSE](LICENSE) file for details.
