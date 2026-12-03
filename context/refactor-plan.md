# DeskPilot — Kế Hoạch Tối Ưu Code & Chia Nhỏ Module

> **Trạng thái tổng thể:**
> - **Giai đoạn 1 (Ưu tiên Cao):** ✅ Hoàn thành
> - **Giai đoạn 2 (Ưu tiên Trung bình):** ✅ Hoàn thành
> - **Giai đoạn 3 (Ưu tiên Thấp):** ✅ Hoàn thành (giữ nguyên `DeskPilot.Admin` WPF cũ)

---

## Giai đoạn 1 — Ưu tiên Cao (Sửa lỗi tiềm ẩn & tách các file quá lớn)

### 1.1 `DeskPilot.Server`
- [x] Tách `Services/Agent/GeminiAiAgentService.cs` (743 dòng) thành:
  - `Services/Agent/GeminiHttpClient.cs`: HTTP transport, gửi API key qua header `x-goog-api-key`, tải ảnh Vision an toàn.
  - `Services/Agent/GeminiToolLoop.cs`: Vòng lặp `functionCall` / `functionResponse` dùng chung + `BuildToolSchema`, `TryGetInt`.
  - `Services/Agent/ClientSupportAgent.cs`: Prompt & tools cho L1 Support Client.
  - `Services/Agent/AdminCopilotAgent.cs`: Prompt & tools cho Admin Copilot.
  - `Services/Agent/AdminActionDispatcher.cs`: Thực thi `ExecuteCommand` / `ResolveTicket` / `CreateMaintenance` + broadcast SignalR (dùng chung với `SupportHub`).
- [x] Tách `Hubs/SupportHub.cs` (336 dòng):
  - `Services/Chat/ChatDispatchService.cs`: Gom validate, fallback `[Hình ảnh]`, lưu DB và broadcast cho cả `SendChatMessage` & `ReplyChatMessage`.
  - `Services/Agent/AiChatOrchestrator.cs`: Tách `TriggerAiSupportReplyAsync` và **sửa lỗi so sánh `DateTime.Now` với `SentAt` (UTC)** sang `DateTime.UtcNow`.
- [x] Gia cố `Services/DeviceBorrowService.cs`: Kiểm tra `DeviceStatus.InStock` khi mượn, `BorrowStatus.Borrowing` khi trả, và hoàn trạng thái thiết bị khi xóa phiếu mượn.

### 1.2 `DeskPilot.Shared`
- [x] Tạo `Formatting/SimpleMarkdownParser.cs` (parse heading, bullet, bold `**`, inline code `` ` `` thành AST/tokens dùng chung cho cả Client WPF và Admin Avalonia).

### 1.3 `DeskPilot.Client`
- [x] Tạo `Services/ClientSettings.cs`: Đọc `IConfiguration` 1 lần tại `App.xaml.cs`.
- [x] Tạo `Services/ChatMediaUploadService.cs`: Tách upload ảnh khỏi `SignalRClientService.cs`, tái sử dụng `HttpClient`, dùng `HubHeaders.ApiKey`.
- [x] Tách `Views/Controls/ChatOverlayControl.xaml(.cs)` + `ViewModels/ChatViewModel.cs`: Thay `AddChatMessageBubble` (~195 dòng dựng UI bằng C#) bằng `ItemsControl` + `DataTemplate`, dùng `SimpleMarkdownParser`.

### 1.4 `DeskPilot.Admin.Avalonia`
- [x] Tách `Views/AiCopilot/AiCopilotDrawer.axaml(.cs)` + `ViewModels/AiCopilotViewModel.cs` khỏi `MainWindow.axaml(.cs)`, dùng `SimpleMarkdownParser`.
- [x] Tạo `Services/SupportHubService.cs`: Tách `HubConnection` và vòng lặp auto-reconnect ra khỏi `DashboardViewModel`.

### 1.5 `DeskPilot.Web`
- [x] Tạo `src/hooks/useBorrowPortal.ts` & `src/hooks/useToast.ts` (tách khỏi `src/app/borrow/page.tsx`, fix `useEffect` dependency `machineId` và dọn timer toast).
- [x] Tạo `src/constants/borrow.ts`, `src/hooks/useBorrowForm.ts`, `src/components/ui/Modal.tsx` (tách khỏi `BorrowModal.tsx`, thay `window.alert` bằng inline validation, kiểm tra giới hạn 14 ngày, hỗ trợ `ESC`/backdrop close).

---

## Giai đoạn 2 — Ưu tiên Trung bình (Giảm lặp code & chuẩn hóa MVVM)

- **`DeskPilot.Server`:** `Services/Common/EnumParser.cs`, `DateTimeExtensions.cs`, `Services/Devices/DeviceMapper.cs`.
- **`DeskPilot.Client`:** `Views/Controls/CircularGaugeControl.xaml(.cs)`, `Views/Controls/DashboardView.xaml(.cs)`, `Services/TrayIconService.cs`, đồng bộ token `Styles/DesignSystem.xaml`.
- **`DeskPilot.Admin.Avalonia`:** Chia `AdminApiClient.cs` thành `ApiClientBase.cs` + client theo domain; chia `DashboardViewModel` thành ViewModel riêng theo từng màn hình; `Helpers/ComboBoxHelper.cs`; tách modal card thành `Views/*/Dialogs/*.axaml`.
- **`DeskPilot.Web`:** Gom mapping loại thiết bị dùng chung giữa `CategoryFilter` & `DeviceCard`; bổ sung tab chuyển đổi mobile trong `Header.tsx`.

---

## Giai đoạn 3 — Ưu tiên Thấp (Làm sạch & dọn code thừa)

- **`DeskPilot.Server`:** Dùng `EF.Functions.ILike` cho search PostgreSQL; chuyển path bypass trong `Security/ApiKeyAuth.cs` sang endpoint metadata.
- **`DeskPilot.Client`:** Tách `CommandResult` khỏi `RunbookExecutor.cs`; chuyển field `static` trong `HardwareMonitorService.cs` sang instance field và log lỗi.
- **`DeskPilot.Admin.Avalonia` & `Shared`:** Chuyển hex colors (`StatusBgColor`, `StatusFgColor`...) sang Avalonia `IValueConverter` (giữ tương thích nếu `DeskPilot.Admin` WPF cũ còn dùng, không xóa `DeskPilot.Admin`).
- **`DeskPilot.Web`:** Dọn unused imports, xử lý `resultCount` ở `SearchBar.tsx`, bỏ `any` ở `catch`.
