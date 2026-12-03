# Tài Liệu Kiến Trúc Hệ Thống DeskPilot

Tài liệu này cung cấp sơ đồ kiến trúc hệ thống **DeskPilot (Enterprise IT Support System)** theo phong cách trực quan, tối giản, có sự tham gia của người dùng (End-User & IT Admin), được biên soạn và kiểm chứng toàn diện bằng **Archify**.

---

## 1. Sơ Đồ Kiến Trúc Hệ Thống (Architecture Diagram)

> **Mở sơ đồ tương tác hoàn chỉnh (Interactive HTML):** [architecture.html](file:///d:/Projects/DeskPilot/context/docs/architecture.html)  
> *Sơ đồ tương tác tích hợp **Guided Views** (chuyển đổi góc nhìn nhanh), chế độ Dark/Light, bật/tắt Motion, Semantic Passport từng thành phần và liên kết trực tiếp đến mã nguồn.*

### Bản vẽ tĩnh (Light Theme)
![DeskPilot Architecture Light](architecture-light.svg)

### Bản vẽ tĩnh (Dark Theme)
![DeskPilot Architecture Dark](architecture-dark.svg)

---

## 2. Các Tầng Kiến Trúc & Thành Phần Chính

### A. Đối Tượng Người Dùng (External Actors)
* **Nhân viên văn phòng (Máy trạm Windows):** Người sử dụng máy trạm trong doanh nghiệp, theo dõi cảnh báo từ khay hệ thống, báo lỗi nhanh 1-click hoặc chat trực tiếp với IT khi gặp sự cố máy in, mạng hay phần mềm.
* **Kỹ thuật viên IT (IT Support Admin):** Đội ngũ quản trị kỹ thuật, theo dõi dashboard sức khỏe toàn bộ dàn máy theo thời gian thực, tiếp nhận xử lý ticket và phát lệnh khắc phục sự cố từ xa.

### B. Môi Trường Máy Trạm (Client Endpoints)
* **DeskPilot Client (WPF Agent - .NET 10):** Chạy ngầm dưới System Tray, thu thập metrics CPU/RAM/Disk mỗi 3 giây, gửi heartbeat qua kết nối WebSocket SignalR và tiếp nhận lệnh điều khiển.
  * *Mã nguồn:* [SignalRClientService.cs](file:///d:/Projects/DeskPilot/DeskPilot.Client/Services/SignalRClientService.cs)
* **Runbook Executor:** Module thực thi tự động các kịch bản can thiệp hệ thống máy trạm như Restart Print Spooler, Flush DNS theo chỉ thị từ Admin hoặc tự chẩn đoán cục bộ.
  * *Mã nguồn:* [RunbookExecutor.cs](file:///d:/Projects/DeskPilot/DeskPilot.Client/Services/RunbookExecutor.cs)

### C. Giao Diện Điều Hành IT (Management UI)
* **DeskPilot Admin (WPF / Avalonia Dashboard):** Bàn làm việc trung tâm của kỹ thuật viên IT: hiển thị telemetry máy trạm, nhận cảnh báo thời gian thực, phân phối lệnh sửa lỗi từ xa, quản lý tài sản IT và lịch bảo trì định kỳ.
  * *Mã nguồn:* [DashboardViewModel.cs](file:///d:/Projects/DeskPilot/DeskPilot.Admin/ViewModels/DashboardViewModel.cs)

### D. Hạ Tầng Máy Chủ DeskPilot (Server & Services - Docker)
* **SupportHub SignalR (WebSocket Bus :5000):** Trung tâm điều phối truyền thông thời gian thực hai chiều giữa Client, Server và Admin. Định tuyến theo nhóm kết nối máy trạm (`machine:{name}`) và nhóm IT Admin (`admins`).
  * *Mã nguồn:* [SupportHub.cs](file:///d:/Projects/DeskPilot/DeskPilot.Server/Hubs/SupportHub.cs)
* **Backend API Server (ASP.NET Core Minimal API):** Máy chủ API trung tâm xử lý nghiệp vụ quản trị danh mục thiết bị, công cụ, lịch bảo trì, nhật ký hành động (action logs) và mượn trả thiết bị.
  * *Mã nguồn:* [Program.cs](file:///d:/Projects/DeskPilot/DeskPilot.Server/Program.cs)
* **Machine State Cache (RAM Store):** Lưu trữ tức thời metrics phần cứng và trạng thái online/offline của hàng trăm máy trạm trong RAM, giảm tải tối đa cho cơ sở dữ liệu.
  * *Mã nguồn:* [Program.cs (Line 35)](file:///d:/Projects/DeskPilot/DeskPilot.Server/Program.cs#L35)
* **Heartbeat Monitor (HostedService):** Tiến trình chạy ngầm quét kiểm tra timeout máy trạm mỗi 5 giây (>15s đánh dấu ngoại tuyến) và định kỳ gom ghi dữ liệu xuống database mỗi 30 giây.
  * *Mã nguồn:* [HeartbeatMonitorService.cs](file:///d:/Projects/DeskPilot/DeskPilot.Server/Services/Background/HeartbeatMonitorService.cs)
* **PostgreSQL Database (Docker :5432):** Cơ sở dữ liệu quan hệ chính (EF Core + Npgsql snake_case), lưu trữ máy trạm, tickets, nhật ký action logs, thiết bị, công cụ, lịch bảo trì và chat.
  * *Mã nguồn:* [AppDbContext.cs](file:///d:/Projects/DeskPilot/DeskPilot.Server/Data/AppDbContext.cs)
* **API Key Security (X-Api-Key):** Kiểm soát truy cập bảo vệ REST API và WebSocket với 2 vai trò `Admin` và `Agent`, sử dụng `CryptographicOperations.FixedTimeEquals` chống tấn công timing.
  * *Mã nguồn:* [ApiKeyAuth.cs](file:///d:/Projects/DeskPilot/DeskPilot.Server/Security/ApiKeyAuth.cs)

### E. Dịch Vụ Đám Mây Mở Rộng
* **ImageKit CDN (Cloud Media Storage):** Lưu trữ và phân phối hình ảnh minh chứng sự cố hoặc ảnh tài sản IT trong các phiên chat kỹ thuật.
  * *Mã nguồn:* [Program.cs](file:///d:/Projects/DeskPilot/DeskPilot.Server/Program.cs#L44-L47)

---

## 3. Các Chế Độ Xem (Guided Views) Trong Sơ Đồ Tương Tác

Tại góc trên bên trái của [architecture.html](file:///d:/Projects/DeskPilot/context/docs/architecture.html), bạn có thể click chọn 3 chế độ xem theo ngữ cảnh:
1. **(01) Toàn bộ kiến trúc:** Xem toàn cảnh các phân vùng người dùng, máy trạm, máy chủ và cơ sở dữ liệu.
2. **(02) Giám sát & Điều khiển:** Làm nổi bật luồng tương tác giữa Nhân viên $\leftrightarrow$ Client Agent $\leftrightarrow$ SignalR Hub $\leftrightarrow$ IT Admin.
3. **(03) Quản trị & Lưu trữ:** Tập trung vào luồng REST API, xác thực API Key, đồng bộ PostgreSQL và ImageKit CDN.
