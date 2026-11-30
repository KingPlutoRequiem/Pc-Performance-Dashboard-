using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Principal;
using PcPerfDashboard.Core.Interfaces;

namespace PcPerfDashboard.Core.Services;

public enum ElevationAttemptResult
{
    AlreadyElevated,
    LaunchedElevatedProcess,
    CancelledByUser,
    Failed
}

public sealed record PrivilegeDiagnostics(
    bool IsElevated,
    bool IsElevationAvailable,
    string CurrentLevelText,
    string DetailsText);

public static class PrivilegeService
{
    private const int ErrorCancelled = 1223;
    private const int TokenElevationType = 18;

    [DllImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetTokenInformation(
        IntPtr TokenHandle,
        int TokenInformationClass,
        out int TokenInformation,
        int TokenInformationLength,
        out int ReturnLength);

    public static bool IsCurrentProcessElevated()
    {
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            var principal = new WindowsPrincipal(identity);
            return principal.IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch
        {
            return false;
        }
    }

    public static bool CanElevateWithUac()
    {
        if (IsCurrentProcessElevated()) return false;
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            if (GetTokenInformation(identity.Token, TokenElevationType, out int elevType, sizeof(int), out _))
            {
                // 1 = Default (standard user, UAC split-token not present; UAC over-the-shoulder still possible)
                // 2 = Full (already elevated)
                // 3 = Limited (split-token admin waiting for UAC consent)
                return elevType is 1 or 3;
            }
        }
        catch { /* ignore */ }
        return true;
    }

    public static PrivilegeDiagnostics GetDiagnostics(bool hasPermissionLimitedSensors)
    {
        bool elevated = IsCurrentProcessElevated();
        bool canElevate = !elevated && CanElevateWithUac();
        string level = elevated ? "Administrator (Elevated)" : "Standard User";
        string details = elevated
            ? "Running with Administrator privileges. Kernel MSR/Ring0, SuperIO fan, and SMART sensors are enabled if supported by your hardware/firmware."
            : (hasPermissionLimitedSensors
                ? "Running as Standard User. Some sensors (CPU package temp/power, motherboard fans, SMART temps) require Administrator privileges."
                : "Running as Standard User. Core monitoring is active; elevate only if you need MSR/SuperIO/SMART sensors.");

        return new PrivilegeDiagnostics(elevated, canElevate, level, details);
    }

    /// <summary>
    /// Requests standard Windows UAC elevation using ShellExecute 'runas' without bypassing security prompts.
    /// </summary>
    public static ElevationAttemptResult TryRestartAsAdministrator(
        string? safePageArgument,
        bool minimized,
        IDiagnosticLogger logger,
        Action? beforeLaunchCleanup = null)
    {
        if (IsCurrentProcessElevated())
            return ElevationAttemptResult.AlreadyElevated;

        string? exePath = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(exePath) || !File.Exists(exePath))
        {
            logger.Error("Privilege", "Cannot locate current executable path for elevation.");
            return ElevationAttemptResult.Failed;
        }

        var args = new List<string> { "--elevated-handover" };
        if (!string.IsNullOrWhiteSpace(safePageArgument) && safePageArgument.All(char.IsLetterOrDigit))
        {
            args.Add("--page");
            args.Add(safePageArgument);
        }
        if (minimized) args.Add("--minimized");

        try
        {
            beforeLaunchCleanup?.Invoke();

            var psi = new ProcessStartInfo
            {
                FileName = exePath,
                Arguments = string.Join(" ", args),
                UseShellExecute = true,
                Verb = "runas",
                WorkingDirectory = AppContext.BaseDirectory
            };

            var proc = Process.Start(psi);
            if (proc is null)
            {
                logger.Warn("Privilege", "Elevation launch returned null process.");
                return ElevationAttemptResult.Failed;
            }

            logger.Info("Privilege", "Launched elevated instance via Windows UAC.");
            return ElevationAttemptResult.LaunchedElevatedProcess;
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == ErrorCancelled)
        {
            logger.Info("Privilege", "User cancelled Windows UAC elevation prompt.");
            return ElevationAttemptResult.CancelledByUser;
        }
        catch (Exception ex)
        {
            logger.Error("Privilege", "Failed to restart with administrator privileges.", ex);
            return ElevationAttemptResult.Failed;
        }
    }
}
