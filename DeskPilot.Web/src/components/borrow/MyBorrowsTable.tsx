"use client";

import React from "react";
import { DeviceBorrowRecord } from "@/types/device";
import { CheckCircle2, AlertCircle, Clock, RefreshCw, Laptop } from "lucide-react";

interface MyBorrowsTableProps {
  borrows: DeviceBorrowRecord[];
  loading: boolean;
  onRefresh: () => void;
  userName: string;
}

export function MyBorrowsTable({
  borrows,
  loading,
  onRefresh,
  userName,
}: MyBorrowsTableProps) {
  return (
    <div className="bg-white border border-slate-200 rounded-xl overflow-hidden shadow-sm">
      {/* Header bar */}
      <div className="px-4 py-3 border-b border-slate-200 flex items-center justify-between bg-slate-50/60">
        <div>
          <h3 className="font-semibold text-xs text-slate-900">Thiết bị mượn của {userName || "bạn"}</h3>
          <p className="text-[11px] text-slate-400">
            Theo dõi trạng thái và thời hạn hoàn trả thiết bị CNTT
          </p>
        </div>
        <button
          onClick={onRefresh}
          className="inline-flex items-center gap-1 text-xs text-slate-600 hover:text-slate-900 bg-white border border-slate-200 hover:bg-slate-50 px-2.5 py-1 rounded-md transition-colors"
        >
          <RefreshCw className={`w-3 h-3 ${loading ? "animate-spin" : ""}`} />
          <span>Làm mới</span>
        </button>
      </div>

      {borrows.length === 0 ? (
        <div className="p-8 text-center">
          <div className="w-10 h-10 rounded-full bg-slate-100 text-slate-400 flex items-center justify-center mx-auto mb-2">
            <Laptop className="w-5 h-5" />
          </div>
          <p className="text-xs font-semibold text-slate-800">Bạn chưa mượn thiết bị nào</p>
          <p className="text-[11px] text-slate-400 mt-0.5">
            Chọn thiết bị từ tab &quot;Kho thiết bị&quot; để đăng ký mượn khi cần công tác hoặc dự án.
          </p>
        </div>
      ) : (
        <div className="overflow-x-auto">
          <table className="w-full text-left text-xs">
            <thead className="bg-slate-50 text-[11px] font-bold text-slate-500 uppercase border-b border-slate-200">
              <tr>
                <th className="px-4 py-2.5">Thiết bị</th>
                <th className="px-4 py-2.5">Ngày mượn</th>
                <th className="px-4 py-2.5">Hạn trả</th>
                <th className="px-4 py-2.5">Mục đích</th>
                <th className="px-4 py-2.5">Trạng thái</th>
              </tr>
            </thead>
            <tbody className="divide-y divide-slate-100">
              {borrows.map((b) => (
                <tr key={b.id} className="hover:bg-slate-50/80 transition-colors">
                  <td className="px-4 py-3">
                    <div className="font-semibold text-slate-900">{b.deviceName}</div>
                    <div className="text-[10px] font-mono text-slate-500">{b.deviceCode}</div>
                  </td>
                  <td className="px-4 py-3 font-mono text-[11px] text-slate-600">
                    {new Date(b.borrowDate).toLocaleDateString("vi-VN")}
                  </td>
                  <td className="px-4 py-3 font-mono text-[11px]">
                    {b.expectedReturnDate ? (
                      <span className={b.isOverdue ? "text-rose-600 font-bold" : "text-slate-700"}>
                        {new Date(b.expectedReturnDate).toLocaleDateString("vi-VN")}
                      </span>
                    ) : (
                      <span className="text-slate-400">Không thời hạn</span>
                    )}
                  </td>
                  <td className="px-4 py-3 text-slate-600 max-w-xs truncate">
                    {b.purpose || "Công tác"}
                  </td>
                  <td className="px-4 py-3">
                    {b.status === "Returned" ? (
                      <span className="inline-flex items-center gap-1 bg-emerald-50 text-emerald-700 border border-emerald-200 px-2 py-0.5 rounded text-[10px] font-semibold">
                        <CheckCircle2 className="w-3 h-3 text-emerald-600" />
                        Đã trả
                      </span>
                    ) : b.isOverdue ? (
                      <span className="inline-flex items-center gap-1 bg-rose-50 text-rose-700 border border-rose-200 px-2 py-0.5 rounded text-[10px] font-semibold">
                        <AlertCircle className="w-3 h-3 text-rose-600" />
                        Quá hạn
                      </span>
                    ) : (
                      <span className="inline-flex items-center gap-1 bg-blue-50 text-blue-700 border border-blue-200 px-2 py-0.5 rounded text-[10px] font-semibold">
                        <Clock className="w-3 h-3 text-blue-600" />
                        Đang mượn
                      </span>
                    )}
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
