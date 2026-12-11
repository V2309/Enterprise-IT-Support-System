using DeskPilot.Shared.DTO;
using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Threading;

namespace DeskPilot.Admin.Avalonia.ViewModels
{
    public partial class DashboardViewModel
    {
        public ObservableCollection<DeviceBorrowRecordDto> DeviceBorrows { get; set; } = new();

        private int _pendingBorrowCount;
        public int PendingBorrowCount
        {
            get => _pendingBorrowCount;
            set { _pendingBorrowCount = value; OnPropertyChanged(); }
        }

        private int _borrowingCount;
        public int BorrowingCount
        {
            get => _borrowingCount;
            set { _borrowingCount = value; OnPropertyChanged(); }
        }

        private int _overdueBorrowCount;
        public int OverdueBorrowCount
        {
            get => _overdueBorrowCount;
            set { _overdueBorrowCount = value; OnPropertyChanged(); }
        }

        private int _returnedCount;
        public int ReturnedCount
        {
            get => _returnedCount;
            set { _returnedCount = value; OnPropertyChanged(); }
        }

        public async Task LoadDeviceBorrowsAsync(string? status = null, string? department = null, bool? overdueOnly = null, string? search = null)
        {
            try
            {
                var list = await _apiClient.GetDeviceBorrowsAsync(status, department, overdueOnly, search);
                Dispatcher.UIThread.Invoke(() =>
                {
                    DeviceBorrows.Clear();
                    foreach (var b in list)
                    {
                        DeviceBorrows.Add(b);
                    }
                    UpdateBorrowKpiStats();
                });
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Lỗi tải DeviceBorrows: {ex.Message}");
            }
        }

        public void UpdateBorrowKpiStats()
        {
            PendingBorrowCount = DeviceBorrows.Count(x => x.Status == "Pending");
            BorrowingCount = DeviceBorrows.Count(x => x.Status == "Borrowing" && !x.IsOverdue);
            OverdueBorrowCount = DeviceBorrows.Count(x => x.IsOverdue);
            ReturnedCount = DeviceBorrows.Count(x => x.Status == "Returned");
        }

        public async Task<(bool Success, string? Error)> ApproveDeviceBorrowAsync(Guid id, ApproveBorrowRequest? req = null)
        {
            try
            {
                var res = await _apiClient.ApproveDeviceBorrowAsync(id, req);
                if (res.Success && res.Data != null)
                {
                    Dispatcher.UIThread.Invoke(() =>
                    {
                        var idx = DeviceBorrows.ToList().FindIndex(x => x.Id == id);
                        if (idx >= 0) DeviceBorrows[idx] = res.Data;
                        UpdateBorrowKpiStats();
                    });
                    _ = LoadDevicesAsync();
                    return (true, null);
                }
                return (false, res.ErrorMessage);
            }
            catch (Exception ex)
            {
                return (false, ex.Message);
            }
        }

        public async Task<(bool Success, string? Error)> RejectDeviceBorrowAsync(Guid id, string reason)
        {
            try
            {
                var res = await _apiClient.RejectDeviceBorrowAsync(id, new RejectBorrowRequest { Reason = reason });
                if (res.Success && res.Data != null)
                {
                    Dispatcher.UIThread.Invoke(() =>
                    {
                        var idx = DeviceBorrows.ToList().FindIndex(x => x.Id == id);
                        if (idx >= 0) DeviceBorrows[idx] = res.Data;
                        UpdateBorrowKpiStats();
                    });
                    return (true, null);
                }
                return (false, res.ErrorMessage);
            }
            catch (Exception ex)
            {
                return (false, ex.Message);
            }
        }

        public async Task<(bool Success, string? Error)> ReturnDeviceBorrowAsync(Guid id, ReturnDeviceRequest req)
        {
            try
            {
                var res = await _apiClient.ReturnDeviceAsync(id, req);
                if (res.Success && res.Data != null)
                {
                    Dispatcher.UIThread.Invoke(() =>
                    {
                        var idx = DeviceBorrows.ToList().FindIndex(x => x.Id == id);
                        if (idx >= 0) DeviceBorrows[idx] = res.Data;
                        UpdateBorrowKpiStats();
                    });
                    // Tải lại danh sách devices để cập nhật trạng thái thiết bị
                    _ = LoadDevicesAsync();
                    return (true, null);
                }
                return (false, res.ErrorMessage);
            }
            catch (Exception ex)
            {
                return (false, ex.Message);
            }
        }

        public async Task<(bool Success, string? Error)> DeleteDeviceBorrowAsync(Guid id)
        {
            try
            {
                var res = await _apiClient.DeleteDeviceBorrowAsync(id);
                if (res.Success)
                {
                    Dispatcher.UIThread.Invoke(() =>
                    {
                        var item = DeviceBorrows.FirstOrDefault(x => x.Id == id);
                        if (item != null) DeviceBorrows.Remove(item);
                        UpdateBorrowKpiStats();
                    });
                    return (true, null);
                }
                return (false, res.ErrorMessage);
            }
            catch (Exception ex)
            {
                return (false, ex.Message);
            }
        }
    }
}
