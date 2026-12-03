import { apiClient } from "./apiClient";
import { Device, DeviceBorrowRecord, BorrowRequest } from "@/types/device";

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
   * Lấy danh sách thiết bị nhân viên đang hoặc đã mượn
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
   * Gửi yêu cầu đăng ký mượn thiết bị mới
   */
  async submitBorrowRequest(payload: BorrowRequest): Promise<DeviceBorrowRecord> {
    const res = await apiClient.post<DeviceBorrowRecord>("/api/device-borrows", payload);
    return res.data;
  },
};
