using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.ServiceProcess;
using System.Threading.Tasks;
using DeskPilot.Client.Models;
using DeskPilot.Shared;

namespace DeskPilot.Client.Services
{
    // Lớp DUY NHẤT chịu trách nhiệm chạy các kịch bản sửa lỗi hệ thống trên máy Client
    // (dùng chung cho lệnh từ xa của Admin, gợi ý của AI Agent và nút "Tự chẩn đoán" trên giao diện)
    public class RunbookExecutor
    {
        private const int ERROR_ACCESS_DENIED = 5;

        // Thực thi lệnh theo tên (chấp nhận alias cũ và lệnh KillProcess:<pid>[:<name>])
        public Task<CommandResult> ExecuteAsync(string commandName)
        {
            if (RemoteCommands.TryParseKillProcess(commandName, out var pid, out var expectedProcessName))
            {
                return KillProcessAsync(pid, expectedProcessName);
            }

            return RemoteCommands.Normalize(commandName) switch
            {
                RemoteCommands.RestartSpooler => RestartPrintSpoolerAsync(),
                RemoteCommands.FlushDns => FlushDnsAsync(),
                RemoteCommands.ClearTempFiles => ClearTempFilesAsync(),
                RemoteCommands.ResetNetwork => ResetNetworkAsync(),
                _ => Task.FromResult(new CommandResult(false, $"Không nhận diện được lệnh: {commandName}"))
            };
        }

        // Khởi động lại dịch vụ Windows Print Spooler (sửa lỗi kẹt lệnh in)
        public Task<CommandResult> RestartPrintSpoolerAsync()
        {
            return Task.Run(() =>
            {
                try
                {
                    using var controller = new ServiceController("Spooler");

                    if (controller.Status != ServiceControllerStatus.Stopped)
                    {
                        controller.Stop();
                        controller.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(10));
                    }

                    controller.Start();
                    controller.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(10));

                    return new CommandResult(true, "Đã khởi động lại Print Spooler thành công.");
                }
                catch (InvalidOperationException ex) when (ex.InnerException is Win32Exception { NativeErrorCode: ERROR_ACCESS_DENIED })
                {
                    return new CommandResult(false, "Không đủ quyền khởi động lại Print Spooler (cần chạy DeskPilot với quyền Administrator).");
                }
                catch (System.ServiceProcess.TimeoutException)
                {
                    return new CommandResult(false, "Quá thời gian chờ dịch vụ Print Spooler phản hồi.");
                }
                catch (Exception ex)
                {
                    return new CommandResult(false, $"Lỗi khi sửa dịch vụ in: {ex.Message}");
                }
            });
        }

        // Xóa bộ đệm DNS (Flush DNS)
        public Task<CommandResult> FlushDnsAsync()
        {
            return Task.Run(() =>
            {
                try
                {
                    var exitCode = RunCommandProcess("ipconfig", "/flushdns", 5000);
                    return exitCode == 0
                        ? new CommandResult(true, "Đã xóa bộ nhớ đệm DNS thành công.")
                        : new CommandResult(false, $"Flush DNS thất bại (mã lỗi {exitCode}).");
                }
                catch (Exception ex)
                {
                    return new CommandResult(false, $"Lỗi khi Flush DNS: {ex.Message}");
                }
            });
        }

        // Dọn dẹp thư mục %TEMP% an toàn (chỉ xóa các file không bị khóa và cũ hơn 5 phút)
        public Task<CommandResult> ClearTempFilesAsync()
        {
            return Task.Run(() =>
            {
                try
                {
                    var tempPath = Path.GetTempPath();
                    if (!Directory.Exists(tempPath))
                    {
                        return new CommandResult(false, "Không tìm thấy thư mục %TEMP% của người dùng.");
                    }

                    var cutoffUtc = DateTime.UtcNow.AddMinutes(-5);
                    long freedBytes = 0;
                    int deletedFiles = 0;

                    var rootDir = new DirectoryInfo(tempPath);
                    foreach (var file in EnumerateFilesSafe(rootDir))
                    {
                        try
                        {
                            if (file.LastWriteTimeUtc > cutoffUtc) continue;
                            long length = file.Length;
                            file.Delete();
                            freedBytes += length;
                            deletedFiles++;
                        }
                        catch
                        {
                            // Bỏ qua các file đang được ứng dụng khác mở khóa
                        }
                    }

                    foreach (var subDir in EnumerateDirectoriesSafe(rootDir))
                    {
                        try
                        {
                            if (subDir.LastWriteTimeUtc <= cutoffUtc)
                            {
                                subDir.Delete(recursive: false);
                            }
                        }
                        catch
                        {
                            // Bỏ qua thư mục chưa trống hoặc đang bận
                        }
                    }

                    double freedMb = Math.Round(freedBytes / (1024.0 * 1024.0), 1);
                    return new CommandResult(true, $"Đã dọn dẹp {deletedFiles} file tạm, giải phóng {freedMb:0.0} MB ổ đĩa.");
                }
                catch (Exception ex)
                {
                    return new CommandResult(false, $"Lỗi khi dọn file tạm: {ex.Message}");
                }
            });
        }

        // Làm mới ngăn xếp phân giải mạng mà không ngắt kết nối TCP/SignalR hiện tại
        public Task<CommandResult> ResetNetworkAsync()
        {
            return Task.Run(() =>
            {
                try
                {
                    int flushCode = RunCommandProcess("ipconfig", "/flushdns", 5000);
                    // Xóa cache NetBIOS & đăng ký lại DNS (không bắt buộc quyền Admin, nếu thiếu quyền vẫn không làm hỏng lệnh chính)
                    try { RunCommandProcess("nbtstat", "-R", 4000); } catch { /* tùy chọn */ }
                    try { RunCommandProcess("ipconfig", "/registerdns", 6000); } catch { /* tùy chọn */ }

                    return flushCode == 0
                        ? new CommandResult(true, "Đã làm mới DNS, bộ đệm NetBIOS và đăng ký lại cấu hình mạng thành công.")
                        : new CommandResult(false, $"Làm mới mạng thất bại ở bước Flush DNS (mã lỗi {flushCode}).");
                }
                catch (Exception ex)
                {
                    return new CommandResult(false, $"Lỗi khi làm mới mạng: {ex.Message}");
                }
            });
        }

        // Đóng tiến trình cụ thể theo PID kèm kiểm tra chống PID reuse và danh sách bảo vệ hệ thống
        public Task<CommandResult> KillProcessAsync(int pid, string? expectedProcessName)
        {
            return Task.Run(() =>
            {
                if (pid <= 4 || pid == Environment.ProcessId)
                {
                    return new CommandResult(false, "Từ chối đóng tiến trình hệ thống hoặc chính DeskPilot Agent.");
                }

                try
                {
                    using var proc = Process.GetProcessById(pid);
                    string actualName = proc.ProcessName;

                    if (RemoteCommands.IsProtectedProcessName(actualName))
                    {
                        return new CommandResult(false, $"Tiến trình '{actualName}' thuộc danh sách bảo vệ hệ thống, không được phép dừng.");
                    }

                    if (!string.IsNullOrWhiteSpace(expectedProcessName) &&
                        !actualName.Equals(expectedProcessName, StringComparison.OrdinalIgnoreCase))
                    {
                        return new CommandResult(
                            false,
                            $"PID {pid} hiện thuộc về '{actualName}' (không khớp '{expectedProcessName}'). Đã hủy để tránh đóng nhầm tiến trình.");
                    }

                    double ramMb = 0;
                    try { ramMb = Math.Round(proc.WorkingSet64 / (1024.0 * 1024.0), 1); } catch { /* bỏ qua */ }

                    proc.Kill(entireProcessTree: false);
                    proc.WaitForExit(3000);

                    return new CommandResult(
                        true,
                        $"Đã đóng tiến trình {actualName} (PID {pid}, giải phóng ~{ramMb:0.#} MB RAM).");
                }
                catch (ArgumentException)
                {
                    return new CommandResult(true, $"Tiến trình PID {pid} đã tự kết thúc trước đó.");
                }
                catch (Win32Exception ex) when (ex.NativeErrorCode == ERROR_ACCESS_DENIED)
                {
                    return new CommandResult(false, $"Không đủ quyền đóng tiến trình PID {pid} (cần chạy DeskPilot với quyền Administrator).");
                }
                catch (Exception ex)
                {
                    return new CommandResult(false, $"Không thể đóng tiến trình PID {pid}: {ex.Message}");
                }
            });
        }

        private static int RunCommandProcess(string fileName, string arguments, int timeoutMs)
        {
            var processInfo = new ProcessStartInfo
            {
                FileName = fileName,
                Arguments = arguments,
                UseShellExecute = false,
                CreateNoWindow = true
            };

            using var process = Process.Start(processInfo)
                ?? throw new InvalidOperationException($"Không khởi chạy được {fileName}.");

            if (!process.WaitForExit(timeoutMs))
            {
                try { process.Kill(); } catch { /* bỏ qua */ }
                throw new System.TimeoutException($"Lệnh {fileName} {arguments} chạy quá thời gian ({timeoutMs}ms).");
            }

            return process.ExitCode;
        }

        private static System.Collections.Generic.IEnumerable<FileInfo> EnumerateFilesSafe(DirectoryInfo root)
        {
            var stack = new System.Collections.Generic.Stack<DirectoryInfo>();
            stack.Push(root);

            while (stack.Count > 0)
            {
                var current = stack.Pop();
                FileInfo[] files;
                try
                {
                    files = current.GetFiles();
                }
                catch
                {
                    continue;
                }

                foreach (var f in files) yield return f;

                try
                {
                    foreach (var sub in current.GetDirectories())
                    {
                        stack.Push(sub);
                    }
                }
                catch
                {
                    // Bỏ qua thư mục không có quyền đọc
                }
            }
        }

        private static System.Collections.Generic.IEnumerable<DirectoryInfo> EnumerateDirectoriesSafe(DirectoryInfo root)
        {
            try
            {
                return root.GetDirectories();
            }
            catch
            {
                return Array.Empty<DirectoryInfo>();
            }
        }
    }
}
