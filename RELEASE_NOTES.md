# PC Performance Dashboard v1.0.0

Made by **[KingPlutoRequiem](https://github.com/KingPlutoRequiem)**

## Highlights

- **Hybrid Real-Time Hardware Monitoring**: CPU (total, per-core, per-thread, clocks, MSR temp/power when elevated), Multi-GPU (prioritizes discrete GPUs over integrated graphics; utilization, core/hotspot temps, VRAM, clocks, power, fan RPM including Zero-RPM), RAM (used, available, cached, committed, page file, DIMMs), Storage (`NVMe SSD`/`SSD`/`HDD`, capacity, R/W MB/s, activity %, response latency), and Network (per-adapter & aggregated speeds).
- **Gaming Command Center**:
  - **Gaming Hub**: Steam & Epic Games manifest detection + manual `.exe` registration + session tracking.
  - **FPS & Frametime**: Live `RTSSSharedMemoryV2` capture with Average, Min, Max, **1% Low**, and **0.1% Low** FPS computed from real frame-time samples.
  - **Floating Performance Overlay**: Always-on-top, draggable, resizable HUD (`Compact`, `Gaming`, `Advanced`).
  - **Benchmark Center**: Repeatable, cancellable CPU, GPU (Direct2D/WPF), Memory, and Storage benchmarks.
- **System Health, Alerts, Help & 24h History**: Diagnostic health statuses (`Healthy`, `Normal`, `Warning`, `Critical`, `PartialData`, `Unavailable`), Quiet Mode alerts, searchable Help Center & Metric Glossary (`F1`), 12-step guided onboarding tour, interactive zoom/hover charts, and CSV/JSON export.
- **On-Demand Windows UAC Elevation**: Standard user by default (`asInvoker`) with **Run as Administrator** handover when MSR/SuperIO/SMART sensors are needed.

## Downloads

- **`PcPerfDashboard-v1.0.0-win-x64-portable.zip`** — Lightweight package (~2.8 MB); requires [.NET 8 Desktop Runtime (x64)](https://dotnet.microsoft.com/download/dotnet/8.0).
- **`PcPerfDashboard-v1.0.0-win-x64-standalone.zip`** — Self-contained package; includes .NET 8 runtime (no prerequisites required).
- **`SHA256SUMS.txt`** — SHA-256 checksums for verification.

> **Note**: Binaries are currently **unsigned** (no Authenticode certificate). Windows SmartScreen may show an unrecognized app prompt on first launch.
