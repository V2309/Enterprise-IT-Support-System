export type DeviceType =
  | "Laptop"
  | "Monitor"
  | "Printer"
  | "NetworkDevice"
  | "Peripheral"
  | (string & {});

export type BorrowStatus = "Borrowing" | "Returned" | "Overdue" | (string & {});

export interface Device {
  id: string;
  deviceCode: string;
  name: string;
  deviceType: DeviceType;
  deviceTypeDisplay?: string;
  serialNumber?: string;
  model?: string;
  manufacturer?: string;
  ipAddress?: string;
  department?: string;
  assignedTo?: string;
  status: string;
  statusDisplay?: string;
  specifications?: string;
  notes?: string;
}

export interface DeviceBorrowRecord {
  id: string;
  deviceId: string;
  deviceCode: string;
  deviceName: string;
  deviceType: DeviceType;
  serialNumber?: string;
  model?: string;
  borrowerName: string;
  borrowerDepartment: string;
  borrowerPhone?: string;
  borrowerEmail?: string;
  machineId?: string;
  borrowDate: string;
  expectedReturnDate?: string;
  actualReturnDate?: string;
  status: BorrowStatus;
  displayStatus?: string;
  isOverdue?: boolean;
  purpose?: string;
  initialCondition?: string;
  returnCondition?: string;
  handledBy?: string;
  receivedBy?: string;
  notes?: string;
  createdAt: string;
}

export interface BorrowRequest {
  deviceId: string;
  borrowerName: string;
  borrowerDepartment: string;
  borrowerPhone?: string;
  borrowerEmail?: string;
  machineId?: string;
  borrowDate: string;
  expectedReturnDate?: string;
  purpose?: string;
  initialCondition?: string;
  handledBy?: string;
  notes?: string;
}
