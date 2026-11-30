<p align="center">
  <img src="assets/logo.png" alt="PC Performance Dashboard Logo" width="96" height="96" />
</p>

<h1 align="center">PC Performance Dashboard</h1>

<p align="center">
  A lightweight, real-time Windows hardware monitoring, gaming telemetry, diagnostics, and benchmarking desktop suite built with .NET 8 and WPF.
</p>

<p align="center">
  <strong>Version:</strong> v1.0.0 &nbsp;•&nbsp;
  <strong>Platform:</strong> Windows 10 / 11 (x64) &nbsp;•&nbsp;
  <strong>Runtime:</strong> .NET 8 Desktop &nbsp;•&nbsp;
  Made by <a href="https://github.com/KingPlutoRequiem"><strong>KingPlutoRequiem</strong></a>
</p>

---

## Overview

**PC Performance Dashboard** is an open-source Windows desktop application designed to monitor system hardware, track gaming performance, inspect running processes, and diagnose thermal or resource issues with minimal CPU, RAM, and disk overhead.

It never fabricates sensor values—when a hardware sensor or driver metric is unavailable or requires Windows Administrator privileges, the interface clearly states why.

## Screenshots

> Add your PNG files into [`assets/screenshots/`](assets/screenshots/HOW_TO_ADD_SCREENSHOTS.md) and uncomment the sections below before publishing.

<!--
### System Overview & Hardware Monitoring
| System Overview | CPU Monitoring |
| :---: | :---: |
| ![System Overview](assets/screenshots/overview.png) | ![CPU Monitoring](assets/screenshots/cpu.png) |

| Multi-GPU Monitoring | Memory & Top Processes |
| :---: | :---: |
| ![GPU Monitoring](assets/screenshots/gpu.png) | ![Memory Monitoring](assets/screenshots/memory.png) |

| Storage Drives | Network Activity |
| :---: | :---: |
| ![Storage Monitoring](assets/screenshots/storage.png) | ![Network Monitoring](assets/screenshots/network.png) |

### Gaming Command Center
| Gaming Hub | FPS & Frametime (1% / 0.1% Lows) |
| :---: | :---: |
| ![Gaming Hub](assets/screenshots/gaming-hub.png) | ![FPS & Frametime](assets/screenshots/fps-frametime.png) |

| Floating Performance Overlay | Benchmark Center |
| :---: | :---: |
| ![Performance Overlay](assets/screenshots/overlay.png) | ![Benchmark Center](assets/screenshots/benchmarks.png) |

### System, History & Settings
| System Health & Diagnostics | Process Inspector |
| :---: | :---: |
| ![System Health](assets/screenshots/system-health.png) | ![Processes](assets/screenshots/processes.png) |

| 24-Hour Performance History | Settings & Guided Onboarding |
| :---: | :---: |
| ![Performance History](assets/screenshots/history.png) | ![Settings](assets/screenshots/settings.png) |
-->

## Key Features

### Hardware Monitoring
- **CPU**: Model identification, physical core & logical thread utilization, real-time clock speed, base/max clock, package power, package & per-core temperatures (where supported), and utilization/temp/clock history graphs.
- **GPU (Multi-GPU)**: Independent tracking of dedicated (NVIDIA/AMD/Intel Arc) and integrated GPUs, utilization, core & hotspot temperatures, VRAM usage/total, core & memory clocks, power draw, fan RPM/percentage (including Zero-RPM detection), and per-GPU history charts.
- **Memory (RAM)**: Physical in-use, available, cached, committed memory, commit limit, page file usage, configured memory speed/type, installed DIMM modules, and top memory-consuming processes.
- **Storage**: Drive letter, physical model, media type (`NVMe SSD`, `SSD`, `HDD`), capacity/free space, live read/write throughput, activity percentage, response latency (`ms`), and SMART temperature (where supported).
- **Network**: Per-adapter and aggregated download/upload throughput, link speed, connection status, and total transferred data.
- **Fans & Temperatures**: Aggregated sensor overview with source attribution and level indicators.

### Gaming Command Center
- **Gaming Hub**: Scans Steam and Epic Games manifests plus manually registered `.exe` games; tracks per-game session duration and hardware averages without assuming arbitrary executables are games.
- **FPS & Frametime Analytics**: Reads live 3D game FPS and frame times from **RivaTuner Statistics Server (`RTSSSharedMemoryV2`)** when RTSS is running, computing **1% Low** and **0.1% Low** FPS directly from actual frame-time samples.
- **Floating Performance Overlay**: Always-on-top, draggable, resizable HUD with **Compact**, **Gaming**, and **Advanced** layouts, adjustable opacity, and optional auto-activation when a registered game launches.
- **Benchmark Center**: Repeatable, cancellable CPU (multi-core SHA-256), GPU (Direct2D/WPF 720p rasterization pass), Memory (32 MB sequential copy), and Storage (64 MB write-through & read) benchmarks with persisted history.

### System & Reliability
- **System Health Center**: Evaluates thermals, memory pressure, storage capacity, sensor coverage, and monitoring errors with explicit statuses (`Healthy`, `Normal`, `Warning`, `Critical`, `Partial Data`, `Unavailable`).
- **Alerts & Quiet Mode**: Configurable thresholds for CPU/GPU temperature, RAM usage, and low disk space with cooldowns and tray alerts.
- **Performance History**: Bounded 24-hour ring buffer (`86,400` samples), selectable windows (`5m` to `24h`), interactive hover crosshair & wheel zoom, incremental CSV disk persistence, and CSV/JSON export.
- **Process Inspector**: Read-only process list with search, sorting, app icons, CPU%, RAM, Disk I/O, and scroll-position preservation.
- **Interactive First-Time Tutorial**: Welcome screen, 12-step guided tour, quick setup wizard, and section replay from Settings or `F1`.

---

## Administrator Privileges & Security Model

PC Performance Dashboard uses the **`asInvoker`** execution level in `app.manifest` and runs as a **Standard User** by default.

| Telemetry Category | Standard User | Administrator (UAC) |
| :--- | :---: | :---: |
| CPU Load (Total, Per-Core, Per-Thread) & Clock | Yes | Yes |
| GPU Telemetry (NVIDIA / AMD / Intel user-mode APIs) | Yes | Yes |
| RAM, Page File, Cached & Committed Memory | Yes | Yes |
| Storage Capacity, R/W MB/s, Activity %, Latency | Yes | Yes |
| Network Speeds, Processes & RTSS FPS | Yes | Yes |
| CPU Package/Core Temps & Package Power (MSR/Ring0) | No | Yes* |
| Motherboard SuperIO Fans & Restricted SMART Temps | Partial | Yes* |

*\*Some sensors may still be unavailable even with Administrator privileges depending on motherboard firmware, BIOS, or driver support.*

You can click **Run as Administrator** in the sidebar, **Settings**, or **System Health** at any time to elevate on demand through the standard Windows UAC prompt (`ShellExecute` `runas` verb).

---

## Requirements & Installation

- **OS**: Windows 10 (1903+) or Windows 11 (x64)
- **Runtime**: [.NET 8 Desktop Runtime (x64)](https://dotnet.microsoft.com/download/dotnet/8.0) (not needed if using the Standalone ZIP)

### Building from Source

```powershell
git clone <repository-url>
cd "Pc Performance Dashboard"
dotnet restore PcPerfDashboard.sln
dotnet build PcPerfDashboard.sln -c Release
dotnet test tests/PcPerfDashboard.Tests/PcPerfDashboard.Tests.csproj -c Release
dotnet run --project src/PcPerfDashboard.App/PcPerfDashboard.App.csproj -c Release
```

### Packaging a Local Release

```powershell
.\scripts\build-release.ps1 -Version "1.0.0"
```

> **Note on Code Signing**: Community release builds produced by the automated workflow are currently **unsigned** (not signed with a commercial EV/OV Authenticode certificate). Windows SmartScreen may prompt on first launch for unsigned executables.

---

## Configuration & Local Data

All user data stays strictly local under `%LocalAppData%\PcPerfDashboard\`:
- `settings.json` — Preferences, theme, alert thresholds, and custom game paths
- `history_session.csv` — Incremental performance history (bounded rotation)
- `gaming_sessions.json` — Recorded game sessions
- `benchmarks.json` — Benchmark run history
- `logs\diagnostics.log` — Rotating diagnostic logs (max 2 MB + `.old`)

---

## Troubleshooting & FAQ

- **Why do CPU temperature and package power show `Unavailable`?**
  - Reading CPU MSR/Ring0 registers on Windows requires Administrator privileges. Click **Run as Administrator** in the sidebar or **Settings** to elevate via UAC.
- **Why does FPS show `--`?**
  - In-game FPS and frame times are read from RivaTuner Statistics Server (`RTSSSharedMemoryV2`) without injecting DLLs. Ensure RTSS (included with MSI Afterburner) is running alongside your game.
- **How do I restart the onboarding tour?**
  - Press `F1`, click **`?`** in the title bar, or visit **Settings → Tutorial & Onboarding**.

---

## Security & Privacy

See [SECURITY.md](SECURITY.md). All monitoring runs locally with zero telemetry or cloud accounts.

## Contributing

See [CONTRIBUTING.md](CONTRIBUTING.md) and [CODE_OF_CONDUCT.md](CODE_OF_CONDUCT.md).

## Author

Made by **[KingPlutoRequiem](https://github.com/KingPlutoRequiem)**.

## License

License selection is pending repository owner confirmation (recommended: MIT or MPL-2.0; note that `LibreHardwareMonitorLib` is licensed under MPL-2.0).
