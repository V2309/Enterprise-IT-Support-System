using Avalonia.Controls;
using Avalonia.Interactivity;
using DeskPilot.Admin.Avalonia.ViewModels;

namespace DeskPilot.Admin.Avalonia.Views;

public partial class ActionLogsView : UserControl
{
    private DashboardViewModel? ViewModel => DataContext as DashboardViewModel;

    public ActionLogsView()
    {
        InitializeComponent();
    }

    private async void BtnRefresh_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel != null)
        {
            await ViewModel.LoadActionLogsAsync();
        }
    }
}
