# Contributing to PC Performance Dashboard

Thank you for considering contributing!

## Development Prerequisites

- Windows 10 (1903+) or Windows 11 (x64)
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)

## Local Setup

```powershell
dotnet restore PcPerfDashboard.sln
dotnet build PcPerfDashboard.sln -c Release
dotnet test tests/PcPerfDashboard.Tests/PcPerfDashboard.Tests.csproj -c Release
```

## Architecture Guidelines

- **`src/PcPerfDashboard.Core`**: Keep all hardware monitoring, data models, settings persistence, FPS parsing, and diagnostics independent of WPF UI types.
- **`src/PcPerfDashboard.App`**: MVVM with `CommunityToolkit.Mvvm`. Avoid blocking calls on the UI thread.
- **`tests/PcPerfDashboard.Tests`**: Add xUnit tests for any new service logic, parser, or bug fix.

## Hardware & Accuracy Rules

1. **Never fabricate sensor readings.** Unavailable or permission-gated sensors must return `SensorValue.Unavailable(...)`.
2. **Never force Administrator privileges** via `requireAdministrator` unless strictly impossible otherwise; preserve standard-user operation.
3. **Never write sensitive personal data or credentials** to logs or configuration exports.

## Submitting Pull Requests

1. Fork the repository and create a feature/fix branch from `main`.
2. Follow `.editorconfig` formatting conventions.
3. Ensure `dotnet build` and `dotnet test` pass with zero errors.
4. Fill out the Pull Request template completely.
