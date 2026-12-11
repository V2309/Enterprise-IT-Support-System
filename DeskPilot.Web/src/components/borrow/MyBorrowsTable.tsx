"use client";

import React, { useState } from "react";
import Link from "next/link";
import { DeviceBorrowRecord } from "@/types/device";
import { RefreshCw, Search } from "lucide-react";

interface MyBorrowsTableProps {
  borrows: DeviceBorrowRecord[];
  loading: boolean;
  onRefresh: () => void;
  userName: string;
  onLookupUser: (name: string) => void;
}

function StatusBadge({ b }: { b: DeviceBorrowRecord }) {
  if (b.status === "Pending") {
    return (
      <span className="inline-flex items-center gap-1.5 text-xs font-medium text-[#EA580C] bg-[#FFF7ED] px-2.5 py-1 rounded-full">
        <span className="w-1.5 h-1.5 rounded-full bg-[#F97316]" />
        Chờ IT duyệt
      </span>
    );
  }
  if (b.status === "Rejected") {
    return (
      <span className="inline-flex items-center gap-1.5 text-xs font-medium text-[#DC2626] bg-[#FEF2F2] px-2.5 py-1 rounded-full">
        <span className="w-1.5 h-1.5 rounded-full bg-[#DC2626]" />
        Đã từ chối
      </span>
    );
  }
  if (b.status === "Returned") {
    return (
      <span className="inline-flex items-center gap-1.5 text-xs font-medium text-[#059669] bg-[#ECFDF5] px-2.5 py-1 rounded-full">
        <span className="w-1.5 h-1.5 rounded-full bg-[#059669]" />
        Đã trả
      </span>
    );
  }
  if (b.isOverdue) {
    return (
      <span className="inline-flex items-center gap-1.5 text-xs font-medium text-[#DC2626] bg-[#FEF2F2] px-2.5 py-1 rounded-full">
        <span className="w-1.5 h-1.5 rounded-full bg-[#DC2626]" />
        Quá hạn
      </span>
    );
  }
  return (
    <span className="inline-flex items-center gap-1.5 text-xs font-medium text-[#111111] bg-[#F5F5F7] px-2.5 py-1 rounded-full">
      <span className="w-1.5 h-1.5 rounded-full bg-[#141414]" />
      Đang mượn
    </span>
  );
}

export function MyBorrowsTable({
  borrows,
  loading,
  onRefresh,
  userName,
  onLookupUser,
}: MyBorrowsTableProps) {
  const [nameInput, setNameInput] = useState(userName);

  const handleSearch = (e: React.FormEvent) => {
    e.preventDefault();
    if (nameInput.trim()) {
      onLookupUser(nameInput.trim());
    }
  };

  return (
    <div className="bg-white border border-[#EBEBEF] rounded-[20px] overflow-hidden shadow-[0_1px_2px_rgba(0,0,0,0.03)]">
      <div className="px-6 py-4 border-b border-[#F1F1F4] flex flex-col sm:flex-row sm:items-center justify-between gap-3">
        <div>
          <h2 className="font-bold text-base text-[#111111]">
            Phiếu mượn của {userName || "bạn"}
          </h2>
          <p className="text-xs text-[#71717A] mt-0.5">
            Theo dõi trạng thái phê duyệt từ IT, hạn trả và lịch sử bàn giao
          </p>
        </div>

        <div className="flex items-center gap-2">
          <form onSubmit={handleSearch} className="flex items-center gap-1.5">
            <div className="relative">
              <Search
                className="w-3.5 h-3.5 text-[#71717A] absolute left-3 top-1/2 -translate-y-1/2 pointer-events-none"
                aria-hidden="true"
              />
              <input
                type="text"
                value={nameInput}
                onChange={(e) => setNameInput(e.target.value)}
                placeholder="Nhập họ tên..."
                aria-label="Tra cứu phiếu theo họ tên"
                className="pl-8 pr-3 py-2 text-xs bg-[#F5F5F7] border border-transparent focus:bg-white focus:border-[#141414] rounded-full focus:outline-none w-44 transition-colors duration-200"
              />
            </div>
            <button
              type="submit"
              className="text-xs font-medium bg-[#141414] hover:bg-[#F97316] text-white px-4 py-2 rounded-full cursor-pointer transition-colors duration-200"
            >
              Tra cứu
            </button>
          </form>

          <button
            type="button"
            onClick={onRefresh}
            className="inline-flex items-center gap-1.5 text-xs font-medium text-[#111111] bg-[#F5F5F7] hover:bg-[#EAEAEF] px-3.5 py-2 rounded-full cursor-pointer transition-colors duration-200"
          >
            <RefreshCw className={`w-3.5 h-3.5 ${loading ? "animate-spin" : ""}`} aria-hidden="true" />
            <span>Làm mới</span>
          </button>
        </div>
      </div>

      {borrows.length === 0 ? (
        <div className="py-14 px-4 text-center">
          <p className="text-sm font-bold text-[#111111]">Chưa có phiếu mượn nào</p>
          <p className="text-xs text-[#71717A] mt-1">
            Chọn thiết bị ở Kho thiết bị để đăng ký mượn hoặc nhập họ tên vào ô tra cứu phía trên.
          </p>
        </div>
      ) : (
        <div className="overflow-x-auto">
          <table className="w-full text-left text-xs">
            <thead className="bg-[#FAFAFB] text-[11px] font-medium text-[#71717A] uppercase tracking-wider border-b border-[#F1F1F4]">
              <tr>
                <th className="px-6 py-3.5">Thiết bị</th>
                <th className="px-6 py-3.5">Ngày gửi</th>
                <th className="px-6 py-3.5">Hạn trả</th>
                <th className="px-6 py-3.5">Mục đích / Phản hồi</th>
                <th className="px-6 py-3.5">Trạng thái</th>
              </tr>
            </thead>
            <tbody className="divide-y divide-[#F1F1F4]">
              {borrows.map((b) => (
                <tr key={b.id} className="hover:bg-[#FAFAFB] transition-colors duration-150">
                  <td className="px-6 py-4">
                    <Link
                      href={`/device/${encodeURIComponent(b.deviceCode)}`}
                      className="font-bold text-[#111111] hover:text-[#F97316] cursor-pointer block transition-colors"
                    >
                      {b.deviceName}
                    </Link>
                    <span className="text-[11px] font-mono text-[#71717A]">{b.deviceCode}</span>
                  </td>
                  <td className="px-6 py-4 font-mono text-[#52525B]">
                    {new Date(b.borrowDate).toLocaleDateString("vi-VN")}
                  </td>
                  <td className="px-6 py-4 font-mono">
                    {b.expectedReturnDate ? (
                      <span className={b.isOverdue ? "text-[#DC2626] font-bold" : "text-[#111111]"}>
                        {new Date(b.expectedReturnDate).toLocaleDateString("vi-VN")}
                      </span>
                    ) : (
                      <span className="text-[#A1A1AA]">—</span>
                    )}
                  </td>
                  <td className="px-6 py-4 text-[#52525B] max-w-xs">
                    <div className="truncate">{b.purpose || "Công tác"}</div>
                    {b.status === "Rejected" && b.rejectionReason && (
                      <div className="text-[11px] text-[#DC2626] mt-0.5 font-medium">
                        Lý do: {b.rejectionReason}
                      </div>
                    )}
                    {b.approvedBy && b.status !== "Pending" && (
                      <div className="text-[11px] text-[#A1A1AA] mt-0.5">
                        Xử lý bởi: {b.approvedBy}
                      </div>
                    )}
                  </td>
                  <td className="px-6 py-4">
                    <StatusBadge b={b} />
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </div>
  );
}
