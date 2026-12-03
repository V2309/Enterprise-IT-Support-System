using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using DeskPilot.Shared;
using DeskPilot.Shared.DTO;

namespace DeskPilot.Admin.Avalonia.Helpers;

public interface IPagedListState : INotifyPropertyChanged
{
    int CurrentPage { get; }
    int TotalPages { get; }
    int TotalItems { get; }
    int SelectedCount { get; }
    bool HasSelection { get; }
    bool CanGoPrevious { get; }
    bool CanGoNext { get; }
    string PageInfoText { get; }
    string PageCounterText { get; }
    string SelectedBadgeText { get; }
    string BulkActionLabel { get; }
    bool ShowBulkAction { get; }

    void GoPrevious();
    void GoNext();
    void ClearSelection();
    void SetAllOnPageSelected(bool selected);
}

public class SelectableRow<T> : INotifyPropertyChanged
{
    private readonly Action? _onSelectionChanged;
    private bool _isSelected;

    public SelectableRow(T item, Action? onSelectionChanged = null)
    {
        Item = item;
        _onSelectionChanged = onSelectionChanged;
    }

    public T Item { get; }

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (_isSelected != value)
            {
                _isSelected = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsSelected)));
                _onSelectionChanged?.Invoke();
            }
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}

// Concrete non-generic row wrappers for Avalonia compiled bindings (x:DataType)
public sealed class DeviceRow(DeviceDto item, Action onChanged) : SelectableRow<DeviceDto>(item, onChanged);
public sealed class ToolRow(ToolDto item, Action onChanged) : SelectableRow<ToolDto>(item, onChanged);
public sealed class MaintenanceRow(MaintenanceScheduleDto item, Action onChanged) : SelectableRow<MaintenanceScheduleDto>(item, onChanged);
public sealed class BorrowRow(DeviceBorrowRecordDto item, Action onChanged) : SelectableRow<DeviceBorrowRecordDto>(item, onChanged);
public sealed class TicketRow(TicketDto item, Action onChanged) : SelectableRow<TicketDto>(item, onChanged);
public sealed class ActionLogRow(ActionLogDto item, Action onChanged) : SelectableRow<ActionLogDto>(item, onChanged);

/// <summary>
/// Shared pagination + multi-select state (default 10 items per page) synchronized with an ObservableCollection.
/// </summary>
public class PagedListState<T, TRow> : IPagedListState where TRow : SelectableRow<T>
{
    private readonly ObservableCollection<T> _source;
    private readonly Func<T, Action, TRow> _rowFactory;
    private readonly int _pageSize;
    private int _currentPage = 1;

    public PagedListState(
        ObservableCollection<T> source,
        Func<T, Action, TRow> rowFactory,
        int pageSize = 10,
        bool showBulkAction = true,
        string bulkActionLabel = "Xóa đã chọn")
    {
        _source = source;
        _rowFactory = rowFactory;
        _pageSize = Math.Max(1, pageSize);
        ShowBulkAction = showBulkAction;
        BulkActionLabel = bulkActionLabel;

        _source.CollectionChanged += OnSourceCollectionChanged;
        RebuildPage();
    }

    public ObservableCollection<TRow> PagedItems { get; } = new();

    public bool ShowBulkAction { get; }
    public string BulkActionLabel { get; }

    public int CurrentPage
    {
        get => _currentPage;
        private set
        {
            if (_currentPage != value)
            {
                _currentPage = value;
                OnPropertyChanged();
            }
        }
    }

    public int TotalItems => _source.Count;
    public int TotalPages => Math.Max(1, (int)Math.Ceiling(_source.Count / (double)_pageSize));
    public bool CanGoPrevious => CurrentPage > 1;
    public bool CanGoNext => CurrentPage < TotalPages;
    public int SelectedCount => PagedItems.Count(r => r.IsSelected);
    public bool HasSelection => ShowBulkAction && SelectedCount > 0;
    public string SelectedBadgeText => $"Đã chọn {SelectedCount} dòng";
    public string PageCounterText => $"Trang {CurrentPage} / {TotalPages}";

    public string PageInfoText
    {
        get
        {
            if (_source.Count == 0) return "0 bản ghi";
            int start = (CurrentPage - 1) * _pageSize + 1;
            int end = Math.Min(CurrentPage * _pageSize, _source.Count);
            return $"Hiển thị {start}–{end} / {_source.Count} bản ghi";
        }
    }

    public void GoPrevious()
    {
        if (!CanGoPrevious) return;
        CurrentPage--;
        RebuildPage();
    }

    public void GoNext()
    {
        if (!CanGoNext) return;
        CurrentPage++;
        RebuildPage();
    }

    public void ResetToFirstPage()
    {
        CurrentPage = 1;
        RebuildPage();
    }

    public void ClearSelection() => SetAllOnPageSelected(false);

    public void SetAllOnPageSelected(bool selected)
    {
        foreach (var row in PagedItems)
        {
            row.IsSelected = selected;
        }
        NotifySelectionChanged();
    }

    public List<T> GetSelectedItems() => PagedItems.Where(r => r.IsSelected).Select(r => r.Item).ToList();

    private void OnSourceCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (CurrentPage > TotalPages) CurrentPage = TotalPages;
        RebuildPage();
    }

    private void RebuildPage()
    {
        if (CurrentPage > TotalPages) _currentPage = TotalPages;
        if (CurrentPage < 1) _currentPage = 1;

        PagedItems.Clear();
        foreach (var item in _source.Skip((_currentPage - 1) * _pageSize).Take(_pageSize))
        {
            PagedItems.Add(_rowFactory(item, NotifySelectionChanged));
        }

        OnPropertyChanged(nameof(CurrentPage));
        OnPropertyChanged(nameof(TotalItems));
        OnPropertyChanged(nameof(TotalPages));
        OnPropertyChanged(nameof(CanGoPrevious));
        OnPropertyChanged(nameof(CanGoNext));
        OnPropertyChanged(nameof(PageInfoText));
        OnPropertyChanged(nameof(PageCounterText));
        NotifySelectionChanged();
    }

    private void NotifySelectionChanged()
    {
        OnPropertyChanged(nameof(SelectedCount));
        OnPropertyChanged(nameof(HasSelection));
        OnPropertyChanged(nameof(SelectedBadgeText));
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
