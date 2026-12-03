import type { LucideIcon } from "lucide-react";
import { Cpu, HardDrive, Laptop, Monitor, Printer, Wifi } from "lucide-react";

export interface DeviceTypeMeta {
  label: string;
  icon: LucideIcon;
}

export const DEVICE_TYPE_META: Record<string, DeviceTypeMeta> = {
  all: { label: "Tất cả", icon: Cpu },
  Laptop: { label: "Laptop", icon: Laptop },
  Monitor: { label: "Màn hình", icon: Monitor },
  Printer: { label: "Máy in / Chiếu", icon: Printer },
  NetworkDevice: { label: "Thiết bị mạng", icon: Wifi },
  Peripheral: { label: "Phụ kiện", icon: HardDrive },
};

export const DEVICE_CATEGORY_IDS = [
  "all",
  "Laptop",
  "Monitor",
  "Printer",
  "NetworkDevice",
  "Peripheral",
] as const;

export function getDeviceTypeIcon(deviceType: string): LucideIcon {
  return DEVICE_TYPE_META[deviceType]?.icon ?? Cpu;
}

export const DEPARTMENTS = [
  "Kỹ thuật",
  "Kế toán",
  "Kinh doanh",
  "Nhân sự",
  "Marketing",
  "Ban Giám Đốc",
] as const;

export const DEFAULT_DEPARTMENT = "Kỹ thuật";

export const BORROW_PURPOSES = [
  "Đi công tác / Hội thảo",
  "Làm việc từ xa (Work from home)",
  "Họp khách hàng / Thuyết trình",
  "Kiểm thử phần mềm / Chạy dự án",
  "Máy chính đang bảo trì sửa chữa",
  "Khác",
] as const;

export const DEFAULT_BORROW_PURPOSE = "Đi công tác / Hội thảo";

export const QUICK_DURATION_DAYS = [1, 3, 7, 14] as const;
export const DEFAULT_BORROW_DAYS = 3;
export const MAX_BORROW_DAYS = 14;

export const DEFAULT_INITIAL_CONDITION = "Hoạt động tốt, đầy đủ phụ kiện";
export const DEFAULT_HANDLED_BY = "Web Portal";
