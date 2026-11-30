using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using PcPerfDashboard.Core.Interfaces;
using PcPerfDashboard.Core.Models;

namespace PcPerfDashboard.Core.Services;

public sealed class GamingHubService
{
    private readonly IDiagnosticLogger _logger;
    private readonly ISettingsService _settings;
    private readonly string _sessionsPath;
    private readonly List<InstalledGameInfo> _games = [];
    private readonly List<GamingSessionRecord> _sessions = [];

    // Active session accumulator
    private InstalledGameInfo? _activeGame;
    private DateTime _sessionStartUtc;
    private int _samples;
    private double _sumCpu;
    private double _sumGpu;
    private double _sumRam;
    private double _sumFps;
    private int _fpsSamples;
    private double _lastOnePctLow;
    private double _peakCpuTemp;
    private double _peakGpuTemp;

    public InstalledGameInfo? ActiveGame => _activeGame;
    public TimeSpan ActiveDuration => _activeGame is not null ? DateTime.UtcNow - _sessionStartUtc : TimeSpan.Zero;

    public GamingHubService(IDiagnosticLogger logger, ISettingsService settings, string? baseDirectory = null)
    {
        _logger = logger;
        _settings = settings;
        string appDir = baseDirectory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "PcPerfDashboard");
        Directory.CreateDirectory(appDir);
        _sessionsPath = Path.Combine(appDir, "gaming_sessions.json");
        LoadSessions();
    }

    public IReadOnlyList<InstalledGameInfo> GetGames() => _games;
    public IReadOnlyList<GamingSessionRecord> GetSessions() => _sessions.OrderByDescending(s => s.StartedUtc).ToList();

    public IReadOnlyList<InstalledGameInfo> ScanInstalledGames()
    {
        _games.Clear();
        ScanSteamGames();
        ScanEpicGames();
        LoadCustomGames();
        _logger.Info("GamingHub", $"Scan complete: {_games.Count} game(s) registered.");
        return _games;
    }

    public void AddManualGame(string exePath, string? displayName = null)
    {
        if (string.IsNullOrWhiteSpace(exePath) || !File.Exists(exePath)) return;
        var cfg = _settings.Current.Clone();
        if (!cfg.CustomGamePaths.Contains(exePath, StringComparer.OrdinalIgnoreCase))
        {
            cfg.CustomGamePaths.Add(exePath);
            _settings.Save(cfg);
        }

        string name = string.IsNullOrWhiteSpace(displayName) ? Path.GetFileNameWithoutExtension(exePath) : displayName.Trim();
        if (!_games.Any(g => string.Equals(g.ExecutablePath, exePath, StringComparison.OrdinalIgnoreCase)))
        {
            _games.Add(new InstalledGameInfo(
                $"manual:{exePath.ToLowerInvariant()}",
                name,
                "Manual",
                Path.GetDirectoryName(exePath) ?? "",
                exePath,
                Path.GetFileNameWithoutExtension(exePath),
                true));
        }
    }

    public void RemoveManualGame(string exePath)
    {
        var cfg = _settings.Current.Clone();
        cfg.CustomGamePaths.RemoveAll(p => string.Equals(p, exePath, StringComparison.OrdinalIgnoreCase));
        _settings.Save(cfg);
        _games.RemoveAll(g => g.IsManual && string.Equals(g.ExecutablePath, exePath, StringComparison.OrdinalIgnoreCase));
    }

    private DateTime _lastProcessScanUtc = DateTime.MinValue;
    private bool _lastGameRunning;

    /// <summary>
    /// Checks running processes against registered games (never assumes arbitrary .exe files are games).
    /// Throttles process enumeration when idle to minimize CPU overhead.
    /// </summary>
    public bool UpdateSessionFromTelemetry(SystemSnapshot snapshot, out bool gameJustStarted)
    {
        gameJustStarted = false;
        if (_games.Count == 0) return false;

        var now = DateTime.UtcNow;
        bool shouldScan = _activeGame is not null || (now - _lastProcessScanUtc).TotalSeconds >= 3;
        InstalledGameInfo? matched = _activeGame;

        if (shouldScan)
        {
            _lastProcessScanUtc = now;
            matched = null;
            try
            {
                foreach (var game in _games)
                {
                    if (string.IsNullOrEmpty(game.ExecutableName)) continue;
                    var procs = Process.GetProcessesByName(game.ExecutableName);
                    bool any = procs.Length > 0;
                    foreach (var p in procs) p.Dispose();
                    if (any)
                    {
                        matched = game;
                        break;
                    }
                }
            }
            catch { /* ignore */ }
        }

        _lastGameRunning = matched is not null;

        if (matched is not null)
        {
            if (_activeGame?.Id != matched.Id)
            {
                if (_activeGame is not null) EndActiveSession();
                StartSession(matched);
                gameJustStarted = true;
            }

            _samples++;
            _sumCpu += snapshot.Cpu?.TotalLoadPercent ?? 0;
            _sumGpu += snapshot.Gpus.FirstOrDefault()?.UtilizationPercent.Value ?? 0;
            _sumRam += snapshot.Memory?.UsagePercent ?? 0;
            if (snapshot.Cpu?.Temperature.Value is double ct && ct > _peakCpuTemp) _peakCpuTemp = ct;
            if (snapshot.Gpus.FirstOrDefault()?.Temperature.Value is double gt && gt > _peakGpuTemp) _peakGpuTemp = gt;
            if (snapshot.Fps?.CurrentFps is double fps && fps > 0)
            {
                _sumFps += fps;
                _fpsSamples++;
                if (snapshot.Fps.OnePercentLowFps is double low) _lastOnePctLow = low;
            }
            return true;
        }
        else if (_activeGame is not null)
        {
            EndActiveSession();
        }

        return false;
    }

    public void StartManualSession(InstalledGameInfo game) => StartSession(game);

    public void EndActiveSession()
    {
        if (_activeGame is null) return;
        var ended = DateTime.UtcNow;
        double dur = (ended - _sessionStartUtc).TotalSeconds;
        if (dur >= 3 && _samples > 0)
        {
            _sessions.Add(new GamingSessionRecord(
                Guid.NewGuid(),
                _activeGame.Name,
                _activeGame.Platform,
                _sessionStartUtc,
                ended,
                dur,
                _sumCpu / _samples,
                _sumGpu / _samples,
                _peakCpuTemp,
                _peakGpuTemp,
                _fpsSamples > 0 ? _sumFps / _fpsSamples : 0,
                _lastOnePctLow,
                _sumRam / _samples));
            SaveSessions();
        }
        _activeGame = null;
    }

    private void StartSession(InstalledGameInfo game)
    {
        _activeGame = game;
        _sessionStartUtc = DateTime.UtcNow;
        _samples = 0;
        _sumCpu = _sumGpu = _sumRam = _sumFps = 0;
        _fpsSamples = 0;
        _lastOnePctLow = 0;
        _peakCpuTemp = _peakGpuTemp = 0;
        _logger.Info("GamingHub", $"Started tracking gaming session: {game.Name}");
    }

    private void LoadCustomGames()
    {
        foreach (string path in _settings.Current.CustomGamePaths)
        {
            if (File.Exists(path))
            {
                _games.Add(new InstalledGameInfo(
                    $"manual:{path.ToLowerInvariant()}",
                    Path.GetFileNameWithoutExtension(path),
                    "Manual",
                    Path.GetDirectoryName(path) ?? "",
                    path,
                    Path.GetFileNameWithoutExtension(path),
                    true));
            }
        }
    }

    private void ScanSteamGames()
    {
        try
        {
            string? steamPath = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string
                             ?? Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath", null) as string;
            if (string.IsNullOrEmpty(steamPath) || !Directory.Exists(steamPath)) return;

            var libraries = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string normalizedMain = Path.GetFullPath(steamPath).TrimEnd('\\', '/');
            libraries.Add(normalizedMain);

            string vdfPath = Path.Combine(normalizedMain, "steamapps", "libraryfolders.vdf");
            if (File.Exists(vdfPath))
            {
                string content = File.ReadAllText(vdfPath);
                foreach (Match m in Regex.Matches(content, "\"path\"\\s+\"([^\"]+)\""))
                {
                    string rawLib = m.Groups[1].Value.Replace(@"\\", @"\");
                    if (Directory.Exists(rawLib))
                    {
                        libraries.Add(Path.GetFullPath(rawLib).TrimEnd('\\', '/'));
                    }
                }
            }

            var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string lib in libraries)
            {
                string appsDir = Path.Combine(lib, "steamapps");
                if (!Directory.Exists(appsDir)) continue;

                foreach (string acf in Directory.EnumerateFiles(appsDir, "appmanifest_*.acf"))
                {
                    string text = File.ReadAllText(acf);
                    string appId = Regex.Match(text, "\"appid\"\\s+\"(\\d+)\"").Groups[1].Value;
                    string name = Regex.Match(text, "\"name\"\\s+\"([^\"]+)\"").Groups[1].Value;
                    string installDir = Regex.Match(text, "\"installdir\"\\s+\"([^\"]+)\"").Groups[1].Value;

                    if (string.IsNullOrWhiteSpace(name) || name.Contains("Proton", StringComparison.OrdinalIgnoreCase) || name.Contains("Steamworks", StringComparison.OrdinalIgnoreCase))
                        continue;

                    string id = $"steam:{appId}";
                    if (!seenIds.Add(id)) continue;

                    string fullDir = Path.Combine(appsDir, "common", installDir);
                    string? exe = FindPrimaryExe(fullDir, name);
                    _games.Add(new InstalledGameInfo(
                        id,
                        name,
                        "Steam",
                        fullDir,
                        exe,
                        exe is not null ? Path.GetFileNameWithoutExtension(exe) : null,
                        false));
                }
            }
        }
        catch (Exception ex)
        {
            _logger.Warn("GamingHub", $"Steam scan failed: {ex.Message}");
        }
    }

    private void ScanEpicGames()
    {
        try
        {
            string manifestsDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                "Epic", "EpicGamesLauncher", "Data", "Manifests");
            if (!Directory.Exists(manifestsDir)) return;

            foreach (string file in Directory.EnumerateFiles(manifestsDir, "*.item"))
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(file));
                var root = doc.RootElement;
                string name = root.TryGetProperty("DisplayName", out var dn) ? dn.GetString() ?? "" : "";
                string installLoc = root.TryGetProperty("InstallLocation", out var il) ? il.GetString() ?? "" : "";
                string launchExe = root.TryGetProperty("LaunchExecutable", out var le) ? le.GetString() ?? "" : "";
                string appName = root.TryGetProperty("AppName", out var an) ? an.GetString() ?? name : name;

                if (string.IsNullOrWhiteSpace(name)) continue;
                string? exePath = !string.IsNullOrEmpty(launchExe) ? Path.Combine(installLoc, launchExe) : FindPrimaryExe(installLoc, name);

                _games.Add(new InstalledGameInfo(
                    $"epic:{appName}",
                    name,
                    "Epic Games",
                    installLoc,
                    exePath,
                    exePath is not null ? Path.GetFileNameWithoutExtension(exePath) : null,
                    false));
            }
        }
        catch (Exception ex)
        {
            _logger.Warn("GamingHub", $"Epic Games scan failed: {ex.Message}");
        }
    }

    private static string? FindPrimaryExe(string dir, string gameName)
    {
        if (!Directory.Exists(dir)) return null;
        try
        {
            var exes = Directory.EnumerateFiles(dir, "*.exe", SearchOption.TopDirectoryOnly)
                .Where(f => !f.Contains("unins", StringComparison.OrdinalIgnoreCase) &&
                            !f.Contains("crash", StringComparison.OrdinalIgnoreCase) &&
                            !f.Contains("redist", StringComparison.OrdinalIgnoreCase))
                .ToList();
            if (exes.Count == 0) return null;
            return exes.FirstOrDefault(e => Path.GetFileNameWithoutExtension(e).Contains(gameName.Split(' ')[0], StringComparison.OrdinalIgnoreCase))
                ?? exes[0];
        }
        catch
        {
            return null;
        }
    }

    private void LoadSessions()
    {
        try
        {
            if (File.Exists(_sessionsPath))
            {
                var loaded = JsonSerializer.Deserialize<List<GamingSessionRecord>>(File.ReadAllText(_sessionsPath));
                if (loaded is not null) _sessions.AddRange(loaded.TakeLast(100));
            }
        }
        catch (Exception ex)
        {
            _logger.Warn("GamingHub", $"Could not load gaming sessions: {ex.Message}");
        }
    }

    private void SaveSessions()
    {
        try
        {
            var trimmed = _sessions.TakeLast(100).ToList();
            File.WriteAllText(_sessionsPath, JsonSerializer.Serialize(trimmed, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception ex)
        {
            _logger.Warn("GamingHub", $"Could not save gaming sessions: {ex.Message}");
        }
    }
}
