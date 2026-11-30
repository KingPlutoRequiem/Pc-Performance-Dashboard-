# Changelog

All notable changes to this project will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [1.0.0] - 2026-11-30

### Added
- Official **v1.0.0** stable release branding and version display across the main window, Settings, assembly metadata, and Windows manifest.
- Searchable **Help Center & Metric Glossary** (`F1` / `?`) with quick tour integration.
- Confirmation prompts for destructive history/settings/alert reset actions and keyboard focus indicators (`AccessibleFocusVisual`).
- Clickable **`Made by KingPlutoRequiem`** developer signature with periodic shine animation and Windows reduced-motion support.

## [0.9.0] - 2026-11-30

### Added
- **Core Hardware Telemetry**: Hybrid monitoring via `LibreHardwareMonitorLib` (`0.9.6`), Windows PDH `PerformanceCounter`s, Win32 `GlobalMemoryStatusEx` / `GetPerformanceInfo`, `MSFT_PhysicalDisk`, `NetworkInterface`, and one-time WMI hardware metadata.
- **Multi-GPU Support**: Prioritizes discrete GPUs over integrated graphics on Overview while allowing independent inspection of all detected GPUs.
- **Gaming Command Center**:
  - **Gaming Hub**: Steam & Epic Games manifest detection, manual `.exe` registration, deduplicated library scanning, and session tracking.
  - **FPS & Frametime**: Live `RTSSSharedMemoryV2` reader computing Average, Min, Max, 1% Low, and 0.1% Low FPS from real frame-time samples.
  - **Performance Overlay**: Floating, draggable, resizable always-on-top HUD (`Compact`, `Gaming`, `Advanced`).
  - **Benchmark Center**: Repeatable, cancellable CPU, GPU (Direct2D/WPF), Memory, and Storage benchmarks.
- **Diagnostics & Alerts**: System Health Center (`Healthy`, `Normal`, `Warning`, `Critical`, `PartialData`, `Unavailable`), configurable alert thresholds, Quiet Mode, and rotating diagnostic logs.
- **24-Hour History & Export**: Bounded `86,400`-sample ring buffer, interactive hover crosshair & wheel zoom, incremental CSV persistence, and CSV/JSON export.
- **On-Demand Windows Elevation**: `asInvoker` manifest with UAC `runas` elevation handover, single-instance mutex, and clear privilege diagnostics.
- **Onboarding**: First-run Welcome modal, 12-step guided tour, setup wizard, and section replay.
