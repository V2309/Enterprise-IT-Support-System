using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using DeskPilot.Shared.DTO;

namespace DeskPilot.Admin.Avalonia.Helpers;

/// <summary>
/// Parses CSV / JSON files into DeviceUpsertRequest and ToolUpsertRequest lists,
/// and provides ready-to-fill CSV templates.
/// </summary>
public static class CsvImportParser
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public static List<DeviceUpsertRequest> ParseDevicesFile(string filePath)
    {
        var ext = Path.GetExtension(filePath).ToLowerInvariant();
        var content = File.ReadAllText(filePath, Encoding.UTF8);

        if (ext == ".json")
        {
            return JsonSerializer.Deserialize<List<DeviceUpsertRequest>>(content, JsonOptions)
                ?? new List<DeviceUpsertRequest>();
        }

        var rows = ParseCsvRows(content);
        if (rows.Count < 2) return new List<DeviceUpsertRequest>();

        var headers = MapHeaders(rows[0]);
        var list = new List<DeviceUpsertRequest>();

        for (int i = 1; i < rows.Count; i++)
        {
            var row = rows[i];
            if (row.All(string.IsNullOrWhiteSpace)) continue;

            list.Add(new DeviceUpsertRequest
            {
                DeviceCode = GetField(row, headers, "devicecode", "code", "ma_thiet_bi") ?? string.Empty,
                Name = GetField(row, headers, "name", "ten_thiet_bi") ?? string.Empty,
                DeviceType = GetField(row, headers, "devicetype", "type", "loai") ?? "Computer",
                SerialNumber = GetField(row, headers, "serialnumber", "serial"),
                Model = GetField(row, headers, "model"),
                Manufacturer = GetField(row, headers, "manufacturer", "hang"),
                IpAddress = GetField(row, headers, "ipaddress", "ip"),
                MacAddress = GetField(row, headers, "macaddress", "mac"),
                Department = GetField(row, headers, "department", "phong_ban"),
                AssignedTo = GetField(row, headers, "assignedto", "nguoi_dung"),
                Status = GetField(row, headers, "status", "trang_thai") ?? "InUse",
                Specifications = GetField(row, headers, "specifications", "cau_hinh"),
                Notes = GetField(row, headers, "notes", "ghi_chu"),
                PurchaseDate = ParseDate(GetField(row, headers, "purchasedate", "ngay_mua")),
                WarrantyExpiry = ParseDate(GetField(row, headers, "warrantyexpiry", "bao_hanh"))
            });
        }

        return list;
    }

    public static List<ToolUpsertRequest> ParseToolsFile(string filePath)
    {
        var ext = Path.GetExtension(filePath).ToLowerInvariant();
        var content = File.ReadAllText(filePath, Encoding.UTF8);

        if (ext == ".json")
        {
            return JsonSerializer.Deserialize<List<ToolUpsertRequest>>(content, JsonOptions)
                ?? new List<ToolUpsertRequest>();
        }

        var rows = ParseCsvRows(content);
        if (rows.Count < 2) return new List<ToolUpsertRequest>();

        var headers = MapHeaders(rows[0]);
        var list = new List<ToolUpsertRequest>();

        for (int i = 1; i < rows.Count; i++)
        {
            var row = rows[i];
            if (row.All(string.IsNullOrWhiteSpace)) continue;

            var isActiveRaw = GetField(row, headers, "isactive", "active", "kich_hoat");
            bool isActive = string.IsNullOrWhiteSpace(isActiveRaw)
                || !bool.TryParse(isActiveRaw, out var parsed)
                || parsed;

            list.Add(new ToolUpsertRequest
            {
                Code = GetField(row, headers, "code", "ma_cong_cu") ?? string.Empty,
                Name = GetField(row, headers, "name", "ten_cong_cu") ?? string.Empty,
                Category = GetField(row, headers, "category", "danh_muc") ?? "System",
                Description = GetField(row, headers, "description", "mo_ta") ?? string.Empty,
                CommandOrScript = GetField(row, headers, "commandorscript", "command", "script", "lenh") ?? string.Empty,
                DefaultParameters = GetField(row, headers, "defaultparameters", "params"),
                Version = GetField(row, headers, "version") ?? "1.0.0",
                Author = GetField(row, headers, "author", "tac_gia") ?? "IT Admin",
                IsActive = isActive
            });
        }

        return list;
    }

    public static string GetSampleDevicesCsv() =>
        "DeviceCode,Name,DeviceType,Department,Status,SerialNumber,Model,Manufacturer,IpAddress,AssignedTo,Notes\r\n" +
        "PC-KT-01,Máy tính Kế toán 01,Computer,Kế toán,InUse,SN-DELL-001,OptiPlex 7010,Dell,192.168.1.101,Nguyễn Văn A,Máy văn phòng\r\n" +
        "LAP-KD-02,Laptop Kinh doanh 02,Laptop,Kinh doanh,InStock,SN-LEN-002,ThinkPad T14,Lenovo,,Trần Thị B,Dự phòng\r\n";

    public static string GetSampleToolsCsv() =>
        "Code,Name,Category,Description,CommandOrScript,DefaultParameters,Version,Author,IsActive\r\n" +
        "CLEAR_TEMP,Dọn file tạm Windows,Maintenance,Xóa thư mục %TEMP% giải phóng ổ C,Remove-Item \"$env:TEMP\\*\" -Recurse -Force,,1.0.0,IT Admin,true\r\n" +
        "PING_GW,Kiểm tra Gateway nội bộ,Network,Ping kiểm tra kết nối tới Gateway,ping 192.168.1.1 -n 4,,1.0.0,IT Admin,true\r\n";

    private static Dictionary<string, int> MapHeaders(List<string> headerRow)
    {
        var map = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < headerRow.Count; i++)
        {
            var key = headerRow[i].Trim().TrimStart('\uFEFF').Replace(" ", "").ToLowerInvariant();
            if (!string.IsNullOrEmpty(key) && !map.ContainsKey(key))
            {
                map[key] = i;
            }
        }
        return map;
    }

    private static string? GetField(List<string> row, Dictionary<string, int> headers, params string[] keys)
    {
        foreach (var key in keys)
        {
            if (headers.TryGetValue(key, out int idx) && idx < row.Count)
            {
                var val = row[idx].Trim();
                return string.IsNullOrEmpty(val) ? null : val;
            }
        }
        return null;
    }

    private static DateTime? ParseDate(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        if (DateTime.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var dt))
            return dt.ToUniversalTime();
        return null;
    }

    private static List<List<string>> ParseCsvRows(string content)
    {
        var rows = new List<List<string>>();
        var currentRow = new List<string>();
        var sb = new StringBuilder();
        bool inQuotes = false;

        for (int i = 0; i < content.Length; i++)
        {
            char c = content[i];
            if (inQuotes)
            {
                if (c == '"')
                {
                    if (i + 1 < content.Length && content[i + 1] == '"')
                    {
                        sb.Append('"');
                        i++;
                    }
                    else
                    {
                        inQuotes = false;
                    }
                }
                else
                {
                    sb.Append(c);
                }
            }
            else
            {
                if (c == '"')
                {
                    inQuotes = true;
                }
                else if (c == ',')
                {
                    currentRow.Add(sb.ToString());
                    sb.Clear();
                }
                else if (c == '\r' || c == '\n')
                {
                    if (c == '\r' && i + 1 < content.Length && content[i + 1] == '\n') i++;
                    currentRow.Add(sb.ToString());
                    sb.Clear();
                    rows.Add(currentRow);
                    currentRow = new List<string>();
                }
                else
                {
                    sb.Append(c);
                }
            }
        }

        if (sb.Length > 0 || currentRow.Count > 0)
        {
            currentRow.Add(sb.ToString());
            rows.Add(currentRow);
        }

        return rows;
    }
}
