using PcPerfDashboard.Core.Models;

namespace PcPerfDashboard.Core.Services;

public static class FormatHelpers
{
    public static string FormatBytes(double bytes)
    {
        if (bytes < 0) bytes = 0;
        string[] units = ["B", "KB", "MB", "GB", "TB"];
        int order = 0;
        while (bytes >= 1024 && order < units.Length - 1)
        {
            order++;
            bytes /= 1024.0;
        }
        return order == 0 ? $"{bytes:F0} {units[order]}" : $"{bytes:F1} {units[order]}";
    }

    public static string FormatBytesPerSec(double bytesPerSec, NetworkSpeedUnit unit = NetworkSpeedUnit.BytesPerSec)
    {
        if (bytesPerSec < 0) bytesPerSec = 0;
        if (unit == NetworkSpeedUnit.BitsPerSec)
        {
            double bits = bytesPerSec * 8.0;
            string[] bitUnits = ["bps", "Kbps", "Mbps", "Gbps"];
            int o = 0;
            while (bits >= 1000 && o < bitUnits.Length - 1)
            {
                o++;
                bits /= 1000.0;
            }
            return $"{bits:F1} {bitUnits[o]}";
        }

        string[] byteUnits = ["B/s", "KB/s", "MB/s", "GB/s"];
        int order = 0;
        while (bytesPerSec >= 1024 && order < byteUnits.Length - 1)
        {
            order++;
            bytesPerSec /= 1024.0;
        }
        return order == 0 ? $"{bytesPerSec:F0} {byteUnits[order]}" : $"{bytesPerSec:F1} {byteUnits[order]}";
    }

    public static double ConvertTemperature(double celsius, TemperatureUnit unit) =>
        unit == TemperatureUnit.Fahrenheit ? (celsius * 9.0 / 5.0) + 32.0 : celsius;

    public static string FormatTemperature(double? celsius, TemperatureUnit unit)
    {
        if (!celsius.HasValue) return "N/A";
        double val = ConvertTemperature(celsius.Value, unit);
        string suffix = unit == TemperatureUnit.Fahrenheit ? "°F" : "°C";
        return $"{val:F1}{suffix}";
    }

    public static TemperatureLevel ClassifyTemperature(double? celsius)
    {
        if (!celsius.HasValue) return TemperatureLevel.Unavailable;
        return celsius.Value switch
        {
            < 60 => TemperatureLevel.Normal,
            < 75 => TemperatureLevel.Warm,
            < 88 => TemperatureLevel.High,
            _ => TemperatureLevel.Critical
        };
    }

    public static string FormatUptime(TimeSpan uptime)
    {
        if (uptime.TotalDays >= 1)
            return $"{(int)uptime.TotalDays}d {uptime.Hours:D2}h {uptime.Minutes:D2}m {uptime.Seconds:D2}s";
        return $"{uptime.Hours:D2}h {uptime.Minutes:D2}m {uptime.Seconds:D2}s";
    }
}
