# DeskPilot — Danh Sách Chức Năng

> **Quy ước trạng thái chức năng mới:**
>
> | Ký hiệu | Trạng thái | Ý nghĩa |
> |---|---|---|
> | 🔨 | **Đang làm** | Đang code, chưa xong |
> | 🔍 | **Đang kiểm tra** | Code xong, chờ user test & xác nhận |
> | ✅ | **Hoàn thành** | User đã kiểm tra OK |
>
> *Chức năng #1–#43 đã hoàn thành từ trước. Các chức năng mới từ #44 trở đi sẽ ghi kèm trạng thái.*

---

## A. DeskPilot.Client (Agent — Máy trạm nhân viên)

1. **Thu thập thông số phần cứng real-time** — Đọc CPU, RAM (% và GB), Disk (% và GB), trạng thái Print Spooler mỗi 3 giây qua `HardwareMonitorService`.

2. **Gửi heartbeat định kỳ lên Server** — Mỗi 3 giây gửi `MachineStatusDto` qua SignalR để Server theo dõi trạng thái online/offline.

3. **Hiển thị dashboard sức khỏe máy** — Giao diện WPF với các circular gauge (vòng tròn phần trăm) cho CPU, RAM, Disk và chỉ báo tổng quan sức khỏe (Hoạt động tốt / Cần kiểm tra).

4. **Báo lỗi nhanh 1-click** — Ba nút bấm gửi ticket ngay: "Kẹt máy in", "Mất mạng", "Máy chậm" — không cần nhập thêm thông tin.

5. **Báo lỗi tùy chỉnh** — Ô nhập văn bản tự do để mô tả sự cố chi tiết, hỗ trợ gửi bằng Enter.

6. **Tự chẩn đoán & sửa nhanh (Auto-Fix)** — Chạy tự động Runbook: Restart Print Spooler + Flush DNS, hiển thị kết quả từng bước.

7. **Nhận và thực thi lệnh từ xa** — Nhận lệnh từ IT Admin qua SignalR (`ExecuteCommand`), thực thi qua `RunbookExecutor`, báo kết quả ngược lại Server.

8. **Thông báo balloon khi IT gửi lệnh** — Hiển thị Windows notification (balloon tip) khi IT Admin thực thi lệnh từ xa trên máy.

9. **System Tray (khay hệ thống)** — Ẩn xuống System Tray khi đóng cửa sổ, double-click để mở lại; menu chuột phải có "Mở" và "Thoát".

10. **Auto-reconnect SignalR** — Tự động kết nối lại Server khi mất kết nối, với cơ chế retry.

---

## B. DeskPilot.Server (Backend)

11. **SignalR Hub (`SupportHub`)** — Hub trung tâm xử lý toàn bộ giao tiếp real-time giữa Client và Admin, phân luồng nhóm `admins` và `machine:{name}`.

12. **Xác thực API Key** — Hai API key riêng cho Admin và Agent, so sánh bằng `FixedTimeEquals` chống timing attack; middleware chặn sớm 401/403.

13. **Cache trạng thái máy trong RAM (`MachineStateCache`)** — Lưu nhanh trạng thái mới nhất của tất cả máy, phục vụ truy vấn tức thì không cần query DB.

14. **Background Service giám sát heartbeat** — `HeartbeatMonitorService` quét mỗi 5 giây, đánh dấu offline nếu máy không gửi heartbeat trong 15 giây, thông báo Admin.

15. **Ghi batch trạng thái máy xuống PostgreSQL** — Gom trạng thái dirty mỗi 30 giây rồi flush xuống DB, giảm tải write.

16. **Quản lý Ticket (CRUD)** — Tạo, lấy danh sách active, hoàn tất (resolve) ticket; ghi nhật ký khi đóng ticket; cột `ResolvedAt`.

17. **Quản lý Action Log** — Ghi nhật ký mỗi lệnh IT gửi xuống máy trạm; truy vấn 20 bản ghi gần nhất.

18. **Điều phối lệnh từ xa** — Nhận lệnh từ Admin → validate → ghi log → chuyển tiếp đúng nhóm máy đích → nhận và phát kết quả.

19. **REST API Controllers** — 6 controller cung cấp endpoint CRUD:
    - `GET/POST/PUT/DELETE api/machines`
    - `GET/POST api/tickets`, `POST api/tickets/{id}/resolve`
    - `GET api/action-logs`
    - `GET/POST/PUT/DELETE api/devices`
    - `GET/POST/PUT/DELETE api/tools`
    - `GET/POST/PUT/DELETE api/maintenance`

20. **Quản lý Thiết bị (Devices)** — CRUD thiết bị IT (máy tính, laptop, máy in, màn hình, thiết bị mạng, ngoại vi, server) với thông tin: mã, serial, model, hãng, IP, MAC, phòng ban, người sử dụng, trạng thái, ngày mua, bảo hành.

21. **Quản lý Công cụ (Tools)** — CRUD công cụ/script IT với phân loại (Hệ thống, Mạng, Máy in, Bảo trì, Bảo mật, Chẩn đoán), version, author, trạng thái active/inactive.

22. **Quản lý Kế hoạch Bảo trì (Maintenance)** — CRUD lịch bảo trì định kỳ: loại bảo trì (vệ sinh, cập nhật, quét virus, sao lưu, kiểm tra mạng, kiểm tra toàn diện), tần suất (1 lần / tuần / tháng / quý / 6 tháng / năm), gán kỹ thuật viên, cảnh báo quá hạn (overdue).

23. **EF Core + PostgreSQL + snake_case** — Database sử dụng Npgsql với convention snake_case, cấu hình entity tách riêng trong `Data/Configuration/`, migration tự động.

24. **Docker hóa** — Dockerfile + docker-compose.yml, cấu hình `.env`, hỗ trợ auto-migrate khi khởi động.

---

## C. DeskPilot.Admin (Dashboard — IT Admin)

25. **Giao diện SPA-like (Single Page Application)** — Điều hướng giữa 7 tab (Chat, Dashboard, Tickets, Logs, Devices, Tools, Maintenance) mà không reload, cache View để giữ trạng thái cuộn.

26. **Dashboard giám sát dàn máy** — Hiển thị toàn bộ máy trạm với trạng thái Online/Offline, thông số CPU/RAM/Disk real-time, đếm số máy online/offline.

27. **Lịch sử metrics theo biểu đồ** — Lưu và hiển thị lịch sử 30 điểm dữ liệu gần nhất cho mỗi máy (RAM, CPU, Disk).

28. **Live Feed (dòng thời gian sự kiện)** — Hiển thị real-time các sự kiện: ticket mới, máy offline, lệnh gửi, kết quả thực thi, ticket hoàn tất — có tag màu phân biệt.

29. **Tìm kiếm & lọc máy trạm** — Tìm kiếm theo tên máy hoặc tên user; lọc theo phòng ban từ sidebar.

30. **Quản lý Ticket** — Xem danh sách ticket đang mở, hoàn tất (resolve) ticket với dialog xác nhận.

31. **Gửi lệnh điều khiển từ xa** — Chọn máy → gửi lệnh (RestartSpooler, FlushDns) → nhận kết quả và hiển thị modal thành công/thất bại.

32. **Xem nhật ký thao tác (Action Logs)** — Danh sách 20 lệnh can thiệp gần nhất, cập nhật real-time khi có lệnh mới.

33. **Quản lý Thiết bị** — Giao diện CRUD thiết bị qua REST API: thêm/sửa/xóa, lọc theo phòng ban/trạng thái/loại, tìm kiếm.

34. **Quản lý Công cụ** — Giao diện CRUD công cụ IT: thêm/sửa/xóa, lọc theo loại/trạng thái, tìm kiếm.

35. **Quản lý Kế hoạch Bảo trì** — Giao diện CRUD lịch bảo trì: thêm/sửa/xóa/hoàn tất, lọc theo trạng thái/phòng ban/thiết bị/quá hạn.

36. **Windows Toast Notification** — Bắn thông báo Windows khi có ticket mới kèm âm thanh cảnh báo.

37. **Cảnh báo ngưỡng tài nguyên** — Tự động cảnh báo khi máy trạm vượt ngưỡng CPU/RAM/Disk.

38. **In-app Modal Dialog** — Hệ thống modal overlay đa năng (Info, Success, Warning, Error, Confirm) thay thế MessageBox cũ.

39. **Auto-reconnect SignalR** — Kết nối lại tự động với retry progressive (0s, 2s, 5s, 10s), fallback sang vòng lặp retry vô hạn khi auto-reconnect bỏ cuộc.

---

## D. DeskPilot.Shared (Thư viện dùng chung)

40. **DTO với INotifyPropertyChanged** — `MachineStatusDto` implement INPC để WPF tự cập nhật UI khi dữ liệu thay đổi.

41. **HubProtocol (RemoteCommands + HubHeaders)** — Định nghĩa tập lệnh hợp lệ (RestartSpooler, FlushDns) với normalize alias; header xác thực dùng chung.

42. **Timezone conversion** — DTO tự động chuyển đổi UTC → Local time khi hiển thị trên giao diện.

43. **DeviceDto / ToolDto / MaintenanceScheduleDto** — DTO đầy đủ với computed properties hiển thị tiếng Việt, màu sắc trạng thái, cờ cảnh báo quá hạn.

---

## E. Chức Năng Mới

44. ✅ **Chat IT Admin ↔ Nhân viên** — Nhân viên nhắn tin trực tiếp cho IT từ Client, IT Admin trả lời từ ChatView. Tin nhắn gửi qua SignalR, lưu lịch sử trong PostgreSQL, hiển thị real-time hai chiều. Không cần đăng nhập — dùng machine name + Windows username làm định danh. Giao diện tin nhắn bo góc, tự động cuộn, nút gửi icon tròn xanh dương mũi tên trắng, cách lề chống thanh cuộn đè nội dung.
45. ✅ **Gửi ảnh trong Chat qua ImageKit** — Hỗ trợ tải ảnh lên trong cuộc hội thoại từ cả Client và Agent máy trạm, tự động upload lên ImageKit CDN lưu trữ tại thư mục `/chat`, bảo mật private key ở Server. Hiển thị ảnh trực tiếp trong bong bóng chat, bấm vào ảnh sẽ mở Lightbox modal phóng to ảnh giữa màn hình với nền mờ (nhấn ESC hoặc bấm ra ngoài để đóng), không mở tab trình duyệt.
46. ✅ **Xem trước ảnh đính kèm (Preview Thumbnail) & Dán ảnh (Ctrl + V) trước khi gửi Chat** — Cho phép nhân viên và IT Admin chọn ảnh từ file hoặc dán ảnh chụp màn hình bằng `Ctrl + V`. Ảnh sẽ được hiển thị dạng thẻ thumbnail xem trước (preview) ngay phía trên ô nhập kèm nút X để hủy/đổi ảnh khác nếu chọn nhầm, người dùng có thể nhập thêm tin nhắn văn bản và chỉ khi bấm Gửi (hoặc Enter) thì ảnh mới được upload lên ImageKit và gửi đi cùng lúc.
47. 🔍 **Số tin nhắn chưa đọc (Unread Badge) & Âm thanh thông báo (Sound Notification)** — Hiển thị số lượng tin nhắn chưa đọc (badge đỏ) trên danh sách máy trạm tại Dashboard Admin và nút Chat trên Client, phát âm thanh cảnh báo nhẹ khi có tin nhắn mới gửi đến.
48. ✅ **AI L1 Support Agent trong Chat Client** — Tích hợp AI Agent vào khung Chat của Client để tự động tiếp nhận câu hỏi/ảnh lỗi (qua ImageKit Vision), đọc thông số máy trạm real-time từ `MachineStateCache`, chẩn đoán nguyên nhân, đề xuất chạy `RunbookExecutor` có nút xác nhận từ nhân viên và tự động leo thang (Escalate) thành Ticket gửi Admin khi cần.
49. ✅ **Admin AI Command Bar (Truy vấn & Ra lệnh bằng ngôn ngữ tự nhiên)** — Thanh lệnh AI trên `DeskPilot.Admin` cho phép IT Admin hỏi đáp, lọc danh sách máy/ticket/bảo trì, tạo lịch bảo trì hoặc đẩy lệnh khắc phục hàng loạt xuống Client bằng tiếng Việt tự nhiên qua Function Calling (có bước xác nhận trước khi thực thi).
50. ✅ **Import Thiết bị & Công cụ hàng loạt từ file (CSV / JSON)** — Cho phép IT Admin chọn file `.csv` hoặc `.json` để nhập hàng loạt Thiết bị (`Devices`) và Công cụ (`Tools`), tự động kiểm tra dữ liệu/trùng mã, hiển thị báo cáo số lượng thành công/bỏ qua/lỗi và hỗ trợ tải file mẫu.
51. ✅ **Phân trang dùng chung (10 dòng/trang) & Chọn nhiều dòng để xóa (Multi-Select Bulk Delete)** — Bổ sung control phân trang dùng chung (`PaginationBar` + `PagedListState`) hiển thị 10 bản ghi/trang cùng checkbox chọn từng dòng/chọn tất cả và nút xóa hàng loạt cho các màn hình danh sách (`Devices`, `Tools`, `Maintenance`, `DeviceBorrow`, `Tickets`, `ActionLogs`).
52. ✅ **Trang Tổng quan Bento Grid đối xứng (IT Command Center Overview)** — Thiết kế lại `DashboardView` theo bố cục Grid đối xứng chồng tầng gồm 4 thẻ KPI và các widget tổng hợp toàn bộ phân hệ (Máy trạm, Tickets, Action Logs, Devices, DeviceBorrow, Maintenance, Tools, Chat), giới hạn hiển thị 5 bản ghi mới nhất mỗi mục để tối ưu hiệu năng kèm nút điều hướng nhanh sang từng trang con.
53. ✅ **AI Agent Production Reliability, PostgreSQL Persistence & OpenAI Fallback** — Nâng cấp hệ thống AI Agent (`GeminiHttpClient`, `GeminiToolLoop`, `AdminActionDispatcher`, `AiChatOrchestrator`, `ClientSupportAgent`, `AdminCopilotAgent`) với: retry exponential backoff + jitter, per-attempt timeout, loop budget (thời gian, lỗi tool lặp lại, ngân sách token), khóa tuần tự theo máy, Idempotency + Agent Trace + Semantic Memory lưu bền vững xuống PostgreSQL (`ai_idempotency_records`, `ai_agent_traces`, `ai_memory_notes`), tab **Lịch sử Trace** trong `AiCopilotDrawer`, bộ unit test `DeskPilot.Tests`, và cơ chế tự động fallback sang **OpenAI (ChatGPT API)** khi Gemini quá tải/lỗi tạm thời (`OpenAiFallbackClient`).
54. ✅ **Remote Task Manager, Mở rộng Tập lệnh Runbook & Chẩn đoán Tiến trình bằng AI** — Thu thập real-time Top tiến trình ngốn CPU/RAM trên `DeskPilot.Client` kèm chống rò rỉ handle; mở rộng `RemoteCommands` (`ClearTempFiles`, `ResetNetwork`, `KillProcess:<pid>:<name>` có chặn tiến trình hệ thống trọng yếu & chống PID reuse); bổ sung hộp thoại **Task Manager & Lệnh từ xa** trực quan trên `DeskPilot.Admin.Avalonia`; tích hợp dữ liệu tiến trình vào `ClientSupportAgent` và `AdminCopilotAgent` để AI chẩn đoán chính xác ứng dụng gây đơ máy và đề xuất xử lý có xác nhận.
55. ✅ **Biểu đồ Phân tích trực quan trên Trang Tổng quan (Dashboard Analytics Charts)** — Bổ sung dải 3 biểu đồ vector tương tác ngay trên `DashboardView` gồm: **Biểu đồ Xu hướng Hoạt động IT 7 ngày gần nhất** (Lệnh can thiệp, Phiếu sự cố, Mượn thiết bị theo ngày với nút bật/tắt đường & hover crosshair), **Biểu đồ Donut Cơ cấu Trạng thái Thiết bị** có highlight hover hiển thị tỷ lệ %, và **Biểu đồ Cột Phân bố Hệ thống** hỗ trợ chuyển đổi 2 chế độ (`Thiết bị` theo danh mục | `Vận hành` theo Online/Offline/Tickets/Mượn trả/Quá hạn).
56. ✅ **Kho Kiến thức IT Nội bộ (Hybrid RAG — Gemini 768-dim Embedding + Okapi BM25 + SSE Streaming + Eval Suite)** — Hệ thống quản lý tài liệu hướng dẫn/SOP nội bộ (`knowledge_articles`, `knowledge_chunks` trên PostgreSQL lưu kèm `embedding_model` và `content_hash`); tự động tách đoạn bảo toàn tiêu đề mục (`TextChunker.ChunkWithHeadings`), tái sử dụng vector qua SHA-256 hash khi sửa bài và đồng bộ nền theo lô bằng chuẩn duy nhất `gemini-embedding-001` (`outputDimensionality=768`, `taskType` `RETRIEVAL_DOCUMENT`/`RETRIEVAL_QUERY`) kết hợp chỉ mục Okapi BM25 tiếng Việt không dấu + từ đồng nghĩa IT trên RAM (lỗi API tự rơi về keyword-only, không trộn chiều vector); lọc ngưỡng & cắt tỉa ngữ cảnh thông minh (`RagRelevance`) dùng chung cho `AskAsync`/`AskStreamAsync`, `ClientSupportAgent` và tool `search_knowledge_base` của `AdminCopilotAgent`; tích hợp Tavily Web Search dự phòng kèm cache 6h và lớp bảo vệ chặn rò rỉ câu hỏi thông số nội bộ ra Web; hỗ trợ trả lời **Streaming SSE** (`POST /api/knowledge/ask/stream`) trực tiếp trên tab **Kiến thức IT (RAG)** của `DeskPilot.Admin.Avalonia` và bộ kiểm thử đánh giá định lượng `KnowledgeRagEvalTests` (Recall@3, MRR, CorrectReject).
57. ✅ **Đăng nhập JWT & Phân quyền RBAC linh hoạt (`users`, `roles`, `user_roles`)** — Bổ sung hệ thống xác thực JWT Bearer kết hợp phân quyền theo vai trò & quyền chi tiết (Permission-based RBAC) với 3 bảng `users`, `roles`, `user_roles` trên PostgreSQL (giữ nguyên `AgentApiKey` cho máy trạm Client và tương thích ngược `AdminApiKey`); tự động seed 2 vai trò mặc định (`SuperAdmin`, `Technician`) và tài khoản quản trị khởi tạo; gắn `ExecutedByUserId` / `AssignedToUserId` / `ResolvedByUserId` thật vào `ActionLogs` và `Tickets` cùng tự động điền tên người đăng nhập trên các thao tác nghiệp vụ (Bảo trì, Mượn trả, Công cụ, Kiến thức IT, Chat, AI Copilot); hỗ trợ tạo/sửa vai trò và cấu hình quyền động qua API (`AuthController`, `UsersController`, `RolesController`); tích hợp màn hình Đăng nhập, đổi mật khẩu, ẩn/hiện thao tác theo quyền và tab **Quản lý Tài khoản & Vai trò** trên `DeskPilot.Admin.Avalonia`.
58. ✅ **Quy trình duyệt mượn thiết bị (`Pending → Borrowing / Rejected → Returned`), Mã QR Thiết bị & Redesign hiện đại `DeskPilot.Web`** — Nâng cấp `BorrowStatus` thêm trạng thái `Pending` (Chờ duyệt) và `Rejected` (Từ chối kèm lý do), lưu tên & ID người duyệt từ JWT, bổ sung API duyệt/từ chối phiếu mượn, tra cứu thiết bị theo mã QR (`GET /api/devices/public/{code}`) và báo hỏng nhanh qua QR (`POST /api/devices/public/{code}/report-issue`); bổ sung nút **Duyệt / Từ chối** trong `DeviceBorrowView` và **Xem / Tải mã QR** trong `DevicesView` trên `DeskPilot.Admin.Avalonia`; thiết kế lại toàn bộ `DeskPilot.Web` theo bố cục App Shell hiện đại (Sidebar + KPI Bento + font Roboto) cùng trang quét QR `/device/[code]` cho phép xem thông tin thiết bị, lịch sử mượn/bảo trì, đăng ký mượn hoặc báo hỏng nhanh.
59. ✅ **Xuất báo cáo tổng hợp IT (Excel/CSV & Báo cáo A4 In PDF)** — Bổ sung `ReportsController` & `ReportService` tính toán chỉ số vận hành (tổng Ticket, tỷ lệ giải quyết, thời gian xử lý trung bình MTTR, thống kê thiết bị, mượn trả, Action Logs theo kỳ 7/30/90 ngày hoặc toàn bộ); hỗ trợ xuất file `.csv` chuẩn UTF-8 BOM mở trực tiếp bằng Excel và xuất báo cáo HTML chuẩn A4 có sẵn nút In / Lưu PDF; tích hợp nút **Xuất báo cáo** ngay trên `DashboardView` của `DeskPilot.Admin.Avalonia`.
60. ✅ **Tự động nhắc lịch bảo trì & cảnh báo hết hạn bảo hành** — Bổ sung dịch vụ chạy nền `MaintenanceWarrantyReminderService` quét định kỳ các lịch bảo trì sắp đến hạn (trong 7 ngày) hoặc quá hạn và các thiết bị sắp hết hạn bảo hành (trong 30 ngày), tự động tạo Ticket nhắc việc chống trùng lặp và đẩy thông báo real-time tới IT Admin qua `SupportHub`; bổ sung API `POST /api/maintenance/run-reminders` và nút **Quét nhắc lịch** trên `MaintenanceView`.
61. 🔍 **Đánh giá hài lòng sau hỗ trợ (CSAT 1–5 sao cho IT & AI)** — Mở rộng bảng `tickets` thêm các cột `satisfaction_rating`, `satisfaction_comment`, `satisfaction_target`, `rated_at` (kèm migration `AddTicketCsatFields`); khi IT đóng Ticket (qua SignalR hoặc REST API), Server gửi sự kiện `TicketClosedForRating` xuống `DeskPilot.Client` để tự động bật hộp thoại đánh giá nhanh 1–5 sao (`CsatRatingWindow`) chọn đối tượng đánh giá (`IT Support` / `Trợ lý AI` / `Cả IT & AI`) và góp ý ngắn; đồng bộ kết quả real-time về `DeskPilot.Admin.Avalonia` qua `SubmitTicketRating` / `ReceiveTicketRating`, bổ sung API `GET /api/tickets/csat`, thẻ tổng hợp + tab **Đánh giá CSAT** trong `TicketsView` và tích hợp điểm CSAT vào báo cáo CSV/HTML A4.
62. 🔍 **Chụp màn hình từ xa có xin phép (Consent-based Remote Screenshot)** — Cho phép IT Admin bấm nút **Xem màn hình** từ `MachineTaskManagerDialog` hoặc **Xin xem màn hình** ngay trong `ChatView` (`RequestRemoteScreenshot` qua `SupportHub`, có ghi nhận Audit Log); `DeskPilot.Client` bật hộp thoại xin phép rõ ràng kèm cảnh báo quyền riêng tư và đếm ngược tự từ chối sau 60 giây (`ScreenshotConsentWindow`); khi nhân viên bấm **Đồng ý & Gửi ảnh**, Client đóng hộp thoại, chụp toàn bộ màn hình bằng Win32 GDI (`ScreenCaptureService`), tự động tải ảnh PNG lên ImageKit (`/screenshots`) qua `POST /api/machines/screenshot-upload` và trả kết quả về `DeskPilot.Admin.Avalonia` để tự động mở trình xem ảnh `RemoteScreenshotViewerDialog` (hỗ trợ mở trình duyệt / chụp lại).
63. 🔍 **SLA, Mức độ ưu tiên (Priority), Auto-Triage & Tự động phân công/leo thang Ticket** — Mở rộng bảng `tickets` thêm `priority` (`Critical`/`High`/`Medium`/`Low`), `category` (`Network`/`Printer`/`Hardware`/`Software`), `first_response_at`, `sla_due_at`, `sla_warning_sent_at`, `is_escalated`, `escalated_at`, `escalated_to_user_id`, `escalated_to_name`, `triage_source`; bổ sung chuyên môn (`specialties`) trên `users` và bảng chính sách `sla_policies` cấu hình phút SLA & thời gian cảnh báo theo từng mức ưu tiên (24/7); tự động phân loại Hybrid (Rule từ khóa tức thì + fallback AI khi mô tả mơ hồ) và tự động phân công kỹ thuật viên theo chuyên môn + ít tải nhất (Specialist Least-Loaded); tự ghi nhận `FirstResponseAt` khi IT nhận ticket/trả lời chat/gửi lệnh; dịch vụ nền `SlaMonitorService` cảnh báo sắp vi phạm SLA trước 15–30 phút và tự leo thang lên `SuperAdmin` khi quá hạn chưa xử lý xong; nâng cấp `TicketsView` và `UsersRolesView` trên `DeskPilot.Admin.Avalonia`.
64. 🔍 **Cảnh báo chủ động theo Rule, Tự phục hồi (Auto-Remediation) & Thông báo Email Outbound (kèm nhắc hạn trả thiết bị mượn)** — Bổ sung bảng `alert_rules` (seed sẵn 3 rule mẫu: Disk > 92% trong 5 phút → `ClearTempFiles`, CPU > 95% trong 3 phút → Tạo Ticket + Email, Print Spooler dừng > 60s → `RestartSpooler`), bảng `alert_events` (nhật ký cảnh báo & tự phục hồi), cờ `is_critical` trên `machines` (tự nhận diện thêm thiết bị `Server`) và kiến trúc kênh gửi thông báo mở rộng `notification_channels` (trước tiên triển khai đầy đủ kênh **Email SMTP** lưu PostgreSQL + fallback `appsettings.local.json`, kèm nút Gửi thử); dịch vụ nền `ProactiveAlertMonitorService` theo dõi ngưỡng kéo dài trên `MachineStateCache`, chạy lệnh tự phục hồi an toàn theo whitelist kèm cooldown và tự tạo Ticket nếu chưa khắc phục được; tích hợp cảnh báo Email khi máy quan trọng Offline trong `HeartbeatMonitorService`; mở rộng `MaintenanceWarrantyReminderService` tự động nhắc hạn trả thiết bị mượn (trước 1 ngày & khi quá hạn) qua Ticket + Email cho IT và gửi Email trực tiếp cho người mượn (`BorrowerEmail`); bổ sung tab **Cảnh báo & SLA** trên `DeskPilot.Admin.Avalonia`.
