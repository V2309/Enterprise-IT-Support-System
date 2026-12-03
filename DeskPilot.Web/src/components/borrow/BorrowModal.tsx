"use client";

import React from "react";
import { Device, BorrowRequest } from "@/types/device";
import { X, Laptop } from "lucide-react";
import { Modal } from "@/components/ui/Modal";
import { useBorrowForm } from "@/hooks/useBorrowForm";
import {
  BORROW_PURPOSES,
  DEPARTMENTS,
  QUICK_DURATION_DAYS,
} from "@/constants/borrow";

interface BorrowModalProps {
  device: Device;
  isOpen: boolean;
  onClose: () => void;
  onSubmit: (payload: BorrowRequest) => Promise<void>;
  defaultUser: string;
  defaultDept: string;
  machineId?: string;
}

export function BorrowModal({
  device,
  isOpen,
  onClose,
  onSubmit,
  defaultUser,
  defaultDept,
  machineId,
}: BorrowModalProps) {
  const {
    borrowerName,
    setBorrowerName,
    borrowerDepartment,
    setBorrowerDepartment,
    borrowerPhone,
    setBorrowerPhone,
    borrowerEmail,
    setBorrowerEmail,
    borrowDate,
    setBorrowDate,
    expectedReturnDate,
    setExpectedReturnDate,
    purpose,
    setPurpose,
    notes,
    setNotes,
    submitting,
    errors,
    clearFieldError,
    handleQuickDuration,
    handleSubmit,
  } = useBorrowForm({
    deviceId: device.id,
    defaultUser,
    defaultDept,
    machineId,
    onSubmit,
    onClose,
  });

  return (
    <Modal isOpen={isOpen} onClose={onClose} titleId="borrow-modal-title">
      {/* Header */}
      <div className="px-4 py-3 border-b border-slate-200 flex items-center justify-between bg-slate-50/70">
        <div className="flex items-center gap-2">
          <div className="w-7 h-7 rounded bg-slate-900 text-white flex items-center justify-center">
            <Laptop className="w-3.5 h-3.5" />
          </div>
          <div>
            <h3 id="borrow-modal-title" className="font-semibold text-xs text-slate-900">
              Đăng ký mượn thiết bị
            </h3>
            <p className="text-[10px] font-mono text-slate-500">{device.deviceCode}</p>
          </div>
        </div>
        <button
          type="button"
          onClick={onClose}
          aria-label="Đóng"
          className="text-slate-400 hover:text-slate-600 p-1 rounded-md hover:bg-slate-100 transition-colors"
        >
          <X className="w-4 h-4" />
        </button>
      </div>

      {/* Device summary & Form */}
      <div className="p-4 pb-0">
        <div className="bg-slate-50 border border-slate-200 rounded-lg p-2.5 mb-3 flex items-start justify-between">
          <div>
            <h4 className="font-semibold text-xs text-slate-900">{device.name}</h4>
            <p className="text-[11px] font-mono text-slate-500 mt-0.5">
              {device.specifications || device.model || "Cấu hình chuẩn văn phòng"}
            </p>
          </div>
          <span className="font-mono text-[10px] text-emerald-700 bg-emerald-50 border border-emerald-200 px-1.5 py-0.5 rounded font-bold">
            In Stock
          </span>
        </div>

        {errors.form && (
          <div
            role="alert"
            className="mb-3 rounded-lg border border-rose-200 bg-rose-50 px-3 py-2 text-xs text-rose-700"
          >
            {errors.form}
          </div>
        )}

        <form onSubmit={handleSubmit} noValidate className="space-y-3 text-xs">
          {/* Row 1: Name & Dept */}
          <div className="grid grid-cols-2 gap-2.5">
            <div>
              <label htmlFor="borrower-name" className="block font-medium text-slate-700 mb-1">
                Người mượn (*)
              </label>
              <input
                id="borrower-name"
                type="text"
                required
                value={borrowerName}
                onChange={(e) => {
                  setBorrowerName(e.target.value);
                  clearFieldError("borrowerName");
                }}
                className="w-full bg-white border border-slate-200 rounded-lg px-2.5 py-1.5 text-slate-800 focus:outline-none focus:ring-1 focus:ring-slate-900 focus:border-slate-900"
                placeholder="Nguyễn Văn A"
              />
              {errors.borrowerName && (
                <p className="mt-1 text-[11px] text-rose-600">{errors.borrowerName}</p>
              )}
            </div>
            <div>
              <label htmlFor="borrower-dept" className="block font-medium text-slate-700 mb-1">
                Phòng ban (*)
              </label>
              <select
                id="borrower-dept"
                value={borrowerDepartment}
                onChange={(e) => {
                  setBorrowerDepartment(e.target.value);
                  clearFieldError("borrowerDepartment");
                }}
                className="w-full bg-white border border-slate-200 rounded-lg px-2.5 py-1.5 text-slate-800 focus:outline-none focus:ring-1 focus:ring-slate-900 focus:border-slate-900"
              >
                {DEPARTMENTS.map((dept) => (
                  <option key={dept} value={dept}>
                    {dept}
                  </option>
                ))}
              </select>
              {errors.borrowerDepartment && (
                <p className="mt-1 text-[11px] text-rose-600">{errors.borrowerDepartment}</p>
              )}
            </div>
          </div>

          {/* Row 2: Phone & Email */}
          <div className="grid grid-cols-2 gap-2.5">
            <div>
              <label htmlFor="borrower-phone" className="block font-medium text-slate-700 mb-1">
                Số điện thoại
              </label>
              <input
                id="borrower-phone"
                type="text"
                value={borrowerPhone}
                onChange={(e) => setBorrowerPhone(e.target.value)}
                className="w-full bg-white border border-slate-200 rounded-lg px-2.5 py-1.5 text-slate-800 focus:outline-none focus:ring-1 focus:ring-slate-900 focus:border-slate-900"
                placeholder="0912..."
              />
            </div>
            <div>
              <label htmlFor="borrower-email" className="block font-medium text-slate-700 mb-1">
                Email nội bộ
              </label>
              <input
                id="borrower-email"
                type="email"
                value={borrowerEmail}
                onChange={(e) => setBorrowerEmail(e.target.value)}
                className="w-full bg-white border border-slate-200 rounded-lg px-2.5 py-1.5 text-slate-800 focus:outline-none focus:ring-1 focus:ring-slate-900 focus:border-slate-900"
                placeholder="user@company.com"
              />
            </div>
          </div>

          {/* Row 3: Dates + Quick pills */}
          <div className="grid grid-cols-2 gap-2.5">
            <div>
              <label htmlFor="borrow-date" className="block font-medium text-slate-700 mb-1">
                Ngày bắt đầu
              </label>
              <input
                id="borrow-date"
                type="date"
                value={borrowDate}
                onChange={(e) => {
                  setBorrowDate(e.target.value);
                  clearFieldError("borrowDate");
                  clearFieldError("expectedReturnDate");
                }}
                className="w-full bg-white border border-slate-200 rounded-lg px-2.5 py-1.5 text-slate-800 focus:outline-none focus:ring-1 focus:ring-slate-900 focus:border-slate-900"
              />
              {errors.borrowDate && (
                <p className="mt-1 text-[11px] text-rose-600">{errors.borrowDate}</p>
              )}
            </div>
            <div>
              <label htmlFor="expected-return-date" className="block font-medium text-slate-700 mb-1">
                Ngày hẹn trả
              </label>
              <input
                id="expected-return-date"
                type="date"
                value={expectedReturnDate}
                min={borrowDate}
                onChange={(e) => {
                  setExpectedReturnDate(e.target.value);
                  clearFieldError("expectedReturnDate");
                }}
                className="w-full bg-white border border-slate-200 rounded-lg px-2.5 py-1.5 text-slate-800 focus:outline-none focus:ring-1 focus:ring-slate-900 focus:border-slate-900"
              />
              {errors.expectedReturnDate && (
                <p className="mt-1 text-[11px] text-rose-600">{errors.expectedReturnDate}</p>
              )}
            </div>
          </div>

          {/* Quick duration selection */}
          <div className="flex items-center gap-1.5 pt-0.5">
            <span className="text-[11px] text-slate-400">Hẹn trả sau:</span>
            {QUICK_DURATION_DAYS.map((days) => (
              <button
                type="button"
                key={days}
                onClick={() => handleQuickDuration(days)}
                className="text-[10px] font-medium bg-slate-100 hover:bg-slate-200 text-slate-700 px-2 py-0.5 rounded transition-colors"
              >
                +{days} ngày
              </button>
            ))}
          </div>

          {/* Purpose */}
          <div>
            <label htmlFor="borrow-purpose" className="block font-medium text-slate-700 mb-1">
              Mục đích mượn
            </label>
            <select
              id="borrow-purpose"
              value={purpose}
              onChange={(e) => setPurpose(e.target.value)}
              className="w-full bg-white border border-slate-200 rounded-lg px-2.5 py-1.5 text-slate-800 focus:outline-none focus:ring-1 focus:ring-slate-900 focus:border-slate-900"
            >
              {BORROW_PURPOSES.map((p) => (
                <option key={p} value={p}>
                  {p === "Khác" ? "Khác..." : p}
                </option>
              ))}
            </select>
          </div>

          {/* Notes */}
          <div>
            <label htmlFor="borrow-notes" className="block font-medium text-slate-700 mb-1">
              Ghi chú thêm
            </label>
            <textarea
              id="borrow-notes"
              rows={2}
              value={notes}
              onChange={(e) => setNotes(e.target.value)}
              placeholder="Cần kèm sạc, chuột, túi chống sốc..."
              className="w-full bg-white border border-slate-200 rounded-lg px-2.5 py-1.5 text-slate-800 focus:outline-none focus:ring-1 focus:ring-slate-900 focus:border-slate-900 resize-none"
            />
          </div>

          {/* Footer buttons */}
          <div className="pt-3 border-t border-slate-100 flex items-center justify-end gap-2 pb-4">
            <button
              type="button"
              onClick={onClose}
              className="px-3.5 py-1.5 rounded-lg text-slate-600 hover:bg-slate-100 font-medium transition-colors"
            >
              Hủy
            </button>
            <button
              type="submit"
              disabled={submitting}
              className="px-4 py-1.5 rounded-lg bg-slate-900 hover:bg-slate-800 text-white font-semibold transition-colors disabled:opacity-50"
            >
              {submitting ? "Đang gửi..." : "Xác nhận mượn"}
            </button>
          </div>
        </form>
      </div>
    </Modal>
  );
}
