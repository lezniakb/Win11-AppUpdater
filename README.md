# Windows 11 Update Checker

A native C# / WPF (.NET 10) desktop update hub for **Windows 11** featuring a Fluent Dark/Light UI, hybrid application & portable tool updating, hardware driver scanning, read-only Windows 11 OS update detection, a fresh-install **Recommended Setup** profile, and detailed **System Information**.

> **Zero external NuGet dependencies** — compiles cleanly offline using native .NET 10, Win32 APIs (`srclient.dll`, `dwmapi.dll`), Registry, WMI, and Windows Update Agent (WUA) COM interop.

---

## Features

- **📦 Monitored Applications & Portable Tools**
  - Hybrid update engine combining **Windows Package Manager (`winget`)**, **GitHub Releases** (with zero-rate-limit redirect fallback + caching), and **official version feeds** (`nodejs.org`, `download.virtualbox.org`, `gyan.dev`).
  - Locale-independent `winget` table parser (works on English, Polish, German, and other Windows display languages).
  - Pre-configured for **WSL**, **FFmpeg**, **yt-dlp**, **Oracle VirtualBox**, **qBittorrent**, **Docker Desktop**, **Notepad++**, and **Ollama**, plus automatic detection of apps installed via external MSI/EXE installers (**HWiNFO64**, **OpenVPN**, **Node.js**, **OBS Studio**, **Audacity**, **MKVToolNix**, **CPU-Z**, **HWMonitor**, **CrystalDiskInfo**, **System Informer**, **NVIDIA Profile Inspector**, **7-Zip**, **Git**, etc.).
  - **Single-app verification**: updating one app refreshes only that entry's version in-place without reloading the whole table.
  - **Automatic User `PATH` management**: portable CLI tools (such as `ffmpeg` and `yt-dlp`) are automatically added and prioritized in your User `PATH` so new terminals always use the latest version.

- **📁 Folder Preparation & Exclusions Folder**
  - Missing or portable apps open a confirmation dialog proposing `C:\Tools\<AppName>` (customizable) and optional User `PATH` registration—nothing is created or downloaded until you click **Accept & Install**.
  - Configurable **Exclusions Folder** (default `C:\Tools\Exclusions`, set in **Options**) that is strictly never scanned—ideal for pinning older working versions when an update breaks something.

- **⚙ Drivers & Devices**
  - Full hardware driver inventory combining WMI (`Win32_PnPSignedDriver`) and Registry (`HKLM\SYSTEM\CurrentControlSet\Control\Class`), cross-checked against the **Windows Update Driver catalog (WUA)**, official GPU/vendor checks (**NVIDIA WHQL API**, **AMD**, **Intel**, **Realtek**, **ASUS**), and Microsoft Update Catalog lookup links.

- **🛡 System Restore Point Protection**
  - Prompts to create a Windows System Restore Point via `SrClient.dll` (`SRSetRestorePointW`) before updating drivers (and optionally before system-critical or standard apps), with a helper to enable System Protection on `C:` and an optional toggle to bypass Windows' 24-hour cooldown.

- **🔎 Discover Catalog**
  - Curated repository of 55+ apps across **System Monitoring**, **CPU Monitoring**, **GPU Monitoring**, **Cybersecurity**, **Gaming**, **Video & Encoding**, **Music & Audio**, **Virtualization & AI**, and **Utilities**, plus live **Search Winget Online**.

- **⭐ Recommended Setup (Fresh Windows 11 Profile)**
  - Includes a ready-to-import setup bundle at [`profiles/recommended-setup.json`](profiles/recommended-setup.json) covering all core, monitoring, encoding, cybersecurity, and dev utilities.
  - On a fresh Windows 11 installation, open **Recommended Setup** → **Import Profile** → select `profiles/recommended-setup.json` → **Select All Missing** → **⬇ Install Selected** (defaults missing portable tools to `C:\Tools\<AppName>` and adds CLI tools to `PATH`).

- **🔒 Windows 11 OS Updates (Strictly Read-Only)**
  - Detects pending Windows 11 OS updates and verifies recent Windows Update History via WUA COM in **strictly read-only mode**. Downloading, scheduling, and installing OS updates are permanently disabled and excluded.

- **💻 System Info**
  - Displays OS Edition/Build/Uptime/Secure Boot, CPU, GPU (with true 64-bit VRAM detection), RAM + individual DIMMs, Motherboard & BIOS, Storage disks/volumes, Network adapters, and Audio devices, with one-click **Copy All System Info** and **Copy Summary** buttons.

- **🪵 Verbose Diagnostics & Logs**
  - Color-coded live **Activity Log** drawer, full **Error Details Dialog** (command, exit code in hex, stdout/stderr, stack trace), and persistent daily logs in `%LocalAppData%\Win11UpdateChecker\logs\`.

- **⚡ Strictly On-Demand & Always Elevated**
  - Launches with a single UAC prompt (`requireAdministrator` manifest) and runs only while open—no background services, scheduled tasks, or tray daemons.

---

## Requirements

- **Windows 11** (64-bit)
- **.NET 10 SDK** (to build from source) or **.NET 10 Desktop Runtime** (to run prebuilt binaries)
- **Windows Package Manager (`winget`)** (pre-installed on Windows 11)

## Quick Start

```powershell
git clone https://github.com/<your-username>/Win11UpdateChecker.git
cd Win11UpdateChecker
dotnet build Win11UpdateChecker.sln -c Release
```

Or simply double-click **`Run-Win11UpdateChecker.bat`** (it automatically builds the Release binary if not already built, then launches the app).

## Project Structure

```text
Win11UpdateChecker/
├── .github/workflows/build.yml        # Windows CI Release build workflow
├── profiles/
│   └── recommended-setup.json         # Exportable fresh-install Recommended Setup profile
├── Run-Win11UpdateChecker.bat         # Convenience build-if-needed & launch script
├── Win11UpdateChecker.sln
└── Win11UpdateChecker/
    ├── app.manifest                   # requireAdministrator + PerMonitorV2 DPI
    ├── Converters/                    # Status & log-level value converters
    ├── Models/                        # AppEntry, DriverEntry, CatalogApp, SystemInfo, Settings
    ├── Services/                      # AppDiscovery, KnownAppsResolver, Winget, VersionCheck,
    │                                  # AppInstaller, DriverScanner, WindowsUpdate (RO),
    │                                  # RestorePoint, SystemInfo, DiagnosticLogger, Theme
    ├── Themes/                        # Fluent DarkTheme, LightTheme, SharedStyles
    ├── ViewModels/                    # MainViewModel & ObservableObject / RelayCommands
    └── Views/                         # RestorePoint, PrepareInstall, DiscoveredApps,
                                       # CustomApp, ErrorDetails dialogs
```

## License

MIT License — see [LICENSE](LICENSE).
