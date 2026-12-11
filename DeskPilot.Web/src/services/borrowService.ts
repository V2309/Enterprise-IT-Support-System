import { apiClient } from "./apiClient";
import {
  Device,
  DeviceBorrowRecord,
  BorrowRequest,
  PublicDeviceDetail,
  PublicReportIssueRequest,
} from "@/types/device";

export const borrowService = {
  /**
   * Lấy danh sách thiết bị trong kho sẵn sàng cho mượn
   */
  async getAvailableDevices(deviceType?: string, search?: string): Promise<Device[]> {
    const params = new URLSearchParams();
    if (deviceType && deviceType !== "all") {
      params.append("deviceType", deviceType);
    }
    if (search && search.trim()) {
      params.append("search", search.trim());
    }

    const res = await apiClient.get<Device[]>(
      `/api/device-borrows/available-devices${params.toString() ? `?${params.toString()}` : ""}`
    );
    return res.data;
  },

  /**
   * Lấy danh sách phiếu mượn của nhân viên
   */
  async getMyBorrows(user: string, machineId?: string): Promise<DeviceBorrowRecord[]> {
    const params = new URLSearchParams();
    params.append("user", user);
    if (machineId) {
      params.append("machineId", machineId);
    }

    const res = await apiClient.get<DeviceBorrowRecord[]>(
      `/api/device-borrows/my?${params.toString()}`
    );
    return res.data;
  },

  /**
   * Gửi yêu cầu đăng ký mượn thiết bị mới (trạng thái Pending chờ IT duyệt)
   */
  async submitBorrowRequest(payload: BorrowRequest): Promise<DeviceBorrowRecord> {
    const res = await apiClient.post<DeviceBorrowRecord>("/api/device-borrows", payload);
    return res.data;
  },

  /**
   * Tra cứu công khai thông tin thiết bị + lịch sử mượn/bảo trì qua mã QR
   */
  async getPublicDeviceByCode(code: string): Promise<PublicDeviceDetail> {
    const res = await apiClient.get<PublicDeviceDetail>(
      `/api/devices/public/${encodeURIComponent(code.trim())}`
    );
    return res.data;
  },

  /**
   * Gửi báo hỏng nhanh sau khi quét QR thiết bị (tạo Ticket real-time gửi IT Admin)
   */
  async reportDeviceIssue(code: string, payload: PublicReportIssueRequest): Promise<{ id: number }> {
    const res = await apiClient.post<{ id: number }>(
      `/api/devices/public/${encodeURIComponent(code.trim())}/report-issue`,
      payload
    );
    return res.data;
  },
};
