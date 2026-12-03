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
        public ObservableCollection<DeviceDto> Devices { get; set; } = new();

        public async Task LoadDevicesAsync(string? department = null, string? status = null, string? type = null, string? search = null)
        {
            try
            {
                var list = await _apiClient.GetDevicesAsync(department, status, type, search);
                Dispatcher.UIThread.Invoke(() =>
                {
                    Devices.Clear();
                    foreach (var d in list)
                    {
                        Devices.Add(d);
                    }
                });
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Lỗi tải Devices: {ex.Message}");
            }
        }

        public async Task<(bool Success, string? Error)> SaveDeviceAsync(Guid? id, DeviceUpsertRequest req)
        {
            try
            {
                if (id.HasValue && id.Value != Guid.Empty)
                {
                    var res = await _apiClient.UpdateDeviceAsync(id.Value, req);
                    if (res.Success && res.Data != null)
                    {
                        Dispatcher.UIThread.Invoke(() =>
                        {
                            var idx = Devices.ToList().FindIndex(x => x.Id == id.Value);
                            if (idx >= 0) Devices[idx] = res.Data;
                        });
                        return (true, null);
                    }
                    return (false, res.ErrorMessage);
                }
                else
                {
                    var res = await _apiClient.CreateDeviceAsync(req);
                    if (res.Success && res.Data != null)
                    {
                        Dispatcher.UIThread.Invoke(() =>
                        {
                            Devices.Insert(0, res.Data);
                        });
                        return (true, null);
                    }
                    return (false, res.ErrorMessage);
                }
            }
            catch (Exception ex)
            {
                return (false, ex.Message);
            }
        }

        public async Task<(bool Success, string? Error, BulkImportResultDto? Result)> ImportDevicesAsync(System.Collections.Generic.List<DeviceUpsertRequest> requests)
        {
            try
            {
                var res = await _apiClient.ImportDevicesAsync(requests);
                if (res.Success && res.Data != null)
                {
                    if (res.Data.ImportedCount > 0)
                    {
                        await LoadDevicesAsync();
                    }
                    return (true, null, res.Data);
                }
                return (false, res.ErrorMessage, null);
            }
            catch (Exception ex)
            {
                return (false, ex.Message, null);
            }
        }

        public async Task<(bool Success, string? Error)> DeleteDeviceAsync(Guid id)
        {
            try
            {
                var res = await _apiClient.DeleteDeviceAsync(id);
                if (res.Success)
                {
                    Dispatcher.UIThread.Invoke(() =>
                    {
                        var item = Devices.FirstOrDefault(x => x.Id == id);
                        if (item != null) Devices.Remove(item);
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
