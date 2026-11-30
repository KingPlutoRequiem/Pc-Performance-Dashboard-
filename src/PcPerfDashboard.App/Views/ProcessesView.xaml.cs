using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using PcPerfDashboard.App.ViewModels;

namespace PcPerfDashboard.App.Views;

public partial class ProcessesView : UserControl
{
    private double _savedScrollOffset;

    public ProcessesView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.OldValue is ProcessesViewModel oldVm)
        {
            oldVm.BeforeProcessesUpdated -= SaveScroll;
            oldVm.AfterProcessesUpdated -= RestoreScroll;
        }
        if (e.NewValue is ProcessesViewModel newVm)
        {
            newVm.BeforeProcessesUpdated += SaveScroll;
            newVm.AfterProcessesUpdated += RestoreScroll;
        }
    }

    private void SaveScroll()
    {
        var sv = FindScrollViewer(ProcessGrid);
        if (sv is not null) _savedScrollOffset = sv.VerticalOffset;
    }

    private void RestoreScroll()
    {
        var sv = FindScrollViewer(ProcessGrid);
        if (sv is not null && _savedScrollOffset > 0)
            sv.ScrollToVerticalOffset(_savedScrollOffset);
    }

    private static ScrollViewer? FindScrollViewer(DependencyObject root)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is ScrollViewer sv) return sv;
            var found = FindScrollViewer(child);
            if (found is not null) return found;
        }
        return null;
    }
}
