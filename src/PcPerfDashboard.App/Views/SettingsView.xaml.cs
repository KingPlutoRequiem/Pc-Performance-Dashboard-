using System.Diagnostics;
using System.Windows.Controls;
using System.Windows.Navigation;

namespace PcPerfDashboard.App.Views;

public partial class SettingsView : UserControl
{
    public SettingsView() => InitializeComponent();

    private void AuthorLink_RequestNavigate(object sender, RequestNavigateEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true });
        }
        catch
        {
            // Ignore browser launch failures
        }
        e.Handled = true;
    }
}
