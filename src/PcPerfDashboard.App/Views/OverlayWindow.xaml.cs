using System.Windows;
using System.Windows.Input;
using PcPerfDashboard.App.ViewModels;

namespace PcPerfDashboard.App.Views;

public partial class OverlayWindow : Window
{
    private readonly OverlayControlViewModel _vm;

    public OverlayWindow(OverlayControlViewModel vm)
    {
        InitializeComponent();
        _vm = vm;
        DataContext = vm;
    }

    private void Border_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left)
            DragMove();
    }

    private void CloseOverlay_Click(object sender, RoutedEventArgs e) => _vm.HideOverlay();
}
