export type DeviceType =
  | "Computer"
  | "Laptop"
  | "Monitor"
  | "Printer"
  | "NetworkDevice"
  | "Peripheral"
  | "Server"
  | (string & {});

export type BorrowStatus =
  | "Pending"
  | "Borrowing"
  | "Returned"
  | "Rejected"
  | "Overdue"
  | (string & {});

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
  approvedBy?: string;
  approvedAt?: string;
  rejectionReason?: string;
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

export interface MaintenanceSummary {
  id: string;
  title: string;
  maintenanceType: string;
  maintenanceTypeDisplay?: string;
  status: string;
  statusDisplay?: string;
  scheduledDate: string;
  lastPerformedDate?: string;
  assignedTechnician?: string;
  resultSummary?: string;
}

export interface PublicDeviceDetail {
  device: Device;
  hasPendingBorrow: boolean;
  recentBorrows: DeviceBorrowRecord[];
  recentMaintenances: MaintenanceSummary[];
}

export interface PublicReportIssueRequest {
  reporterName: string;
  department?: string;
  description: string;
}
