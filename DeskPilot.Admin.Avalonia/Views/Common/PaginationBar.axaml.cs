using System;
using Avalonia.Controls;
using Avalonia.Interactivity;
using DeskPilot.Admin.Avalonia.Helpers;

namespace DeskPilot.Admin.Avalonia.Views.Common;

public partial class PaginationBar : UserControl
{
    public event EventHandler? BulkActionRequested;

    public PaginationBar()
    {
        InitializeComponent();
    }

    private void BtnPrevious_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is IPagedListState pager) pager.GoPrevious();
    }

    private void BtnNext_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is IPagedListState pager) pager.GoNext();
    }

    private void BtnClearSelection_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is IPagedListState pager) pager.ClearSelection();
    }

    private void BtnBulkAction_Click(object? sender, RoutedEventArgs e)
    {
        BulkActionRequested?.Invoke(this, EventArgs.Empty);
    }
}
