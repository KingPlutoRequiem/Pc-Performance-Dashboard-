using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace PcPerfDashboard.App.Services;

public sealed class TrayIconService : IDisposable
{
    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    private readonly NotifyIcon _notifyIcon;
    private readonly Icon _trayIcon;
    private readonly IntPtr _hIcon;
    private readonly ToolStripMenuItem _pauseItem;

    public event Action? RestoreRequested;
    public event Action? PauseToggleRequested;
    public event Action? ExitRequested;

    public TrayIconService()
    {
        (_trayIcon, _hIcon) = CreateAppTrayIcon();

        var menu = new ContextMenuStrip();
        menu.Items.Add("Open Dashboard", null, (_, _) => RestoreRequested?.Invoke());
        _pauseItem = new ToolStripMenuItem("Pause Monitoring", null, (_, _) => PauseToggleRequested?.Invoke());
        menu.Items.Add(_pauseItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Exit", null, (_, _) => ExitRequested?.Invoke());

        _notifyIcon = new NotifyIcon
        {
            Icon = _trayIcon,
            Text = "PC Performance Dashboard",
            ContextMenuStrip = menu,
            Visible = true
        };
        _notifyIcon.DoubleClick += (_, _) => RestoreRequested?.Invoke();
    }

    public void UpdateSummary(string summary, bool isPaused)
    {
        // NotifyIcon.Text is limited to 63 chars on older Windows or 127 chars on Win10/11
        string text = summary.Length > 63 ? summary[..63] : summary;
        _notifyIcon.Text = text;
        _pauseItem.Text = isPaused ? "Resume Monitoring" : "Pause Monitoring";
    }

    public void ShowBalloon(string title, string message, ToolTipIcon icon = ToolTipIcon.Warning)
    {
        _notifyIcon.ShowBalloonTip(3500, title, message, icon);
    }

    private static (Icon, IntPtr) CreateAppTrayIcon()
    {
        using var bmp = new Bitmap(32, 32);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.Transparent);

        using var bgBrush = new SolidBrush(Color.FromArgb(22, 27, 34));
        g.FillEllipse(bgBrush, 1, 1, 30, 30);

        using var ringPen = new Pen(Color.FromArgb(59, 130, 246), 3f);
        g.DrawArc(ringPen, 4, 4, 24, 24, 135, 270);

        using var needlePen = new Pen(Color.FromArgb(16, 185, 129), 2.5f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawLine(needlePen, 16, 17, 22, 10);

        IntPtr hIcon = bmp.GetHicon();
        return (Icon.FromHandle(hIcon), hIcon);
    }

    public void Dispose()
    {
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        _trayIcon.Dispose();
        if (_hIcon != IntPtr.Zero) DestroyIcon(_hIcon);
    }
}
