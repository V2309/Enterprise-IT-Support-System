"use client";

import React, { useEffect, useState } from "react";
import { BorrowRequest } from "@/types/device";
import { getErrorMessage } from "@/lib/errors";
import {
  DEFAULT_BORROW_DAYS,
  DEFAULT_BORROW_PURPOSE,
  DEFAULT_DEPARTMENT,
  DEFAULT_HANDLED_BY,
  DEFAULT_INITIAL_CONDITION,
  MAX_BORROW_DAYS,
} from "@/constants/borrow";

const MS_PER_DAY = 24 * 60 * 60 * 1000;

function formatLocalDateInput(date: Date): string {
  const year = date.getFullYear();
  const month = String(date.getMonth() + 1).padStart(2, "0");
  const day = String(date.getDate()).padStart(2, "0");
  return `${year}-${month}-${day}`;
}

function parseLocalDateInput(value: string): Date | null {
  if (!/^\d{4}-\d{2}-\d{2}$/.test(value)) return null;
  const [year, month, day] = value.split("-").map(Number);
  const parsed = new Date(year, month - 1, day);
  if (
    parsed.getFullYear() !== year ||
    parsed.getMonth() !== month - 1 ||
    parsed.getDate() !== day
  ) {
    return null;
  }
  return parsed;
}

function addDaysToDateInput(baseDateStr: string, days: number): string {
  const base = parseLocalDateInput(baseDateStr) ?? new Date();
  const next = new Date(base.getFullYear(), base.getMonth(), base.getDate() + days);
  return formatLocalDateInput(next);
}

export interface BorrowFormErrors {
  borrowerName?: string;
  borrowerDepartment?: string;
  borrowDate?: string;
  expectedReturnDate?: string;
  form?: string;
}

interface UseBorrowFormOptions {
  deviceId: string;
  defaultUser: string;
  defaultDept: string;
  machineId?: string;
  onSubmit: (payload: BorrowRequest) => Promise<void>;
  onClose: () => void;
}

export function useBorrowForm({
  deviceId,
  defaultUser,
  defaultDept,
  machineId,
  onSubmit,
  onClose,
}: UseBorrowFormOptions) {
  const [borrowerName, setBorrowerName] = useState(defaultUser);
  const [borrowerDepartment, setBorrowerDepartment] = useState(defaultDept || DEFAULT_DEPARTMENT);
  const [borrowerPhone, setBorrowerPhone] = useState("");
  const [borrowerEmail, setBorrowerEmail] = useState("");
  const [borrowDate, setBorrowDate] = useState(() => formatLocalDateInput(new Date()));
  const [expectedReturnDate, setExpectedReturnDate] = useState(() =>
    addDaysToDateInput(formatLocalDateInput(new Date()), DEFAULT_BORROW_DAYS)
  );
  const [purpose, setPurpose] = useState<string>(DEFAULT_BORROW_PURPOSE);
  const [notes, setNotes] = useState("");
  const [submitting, setSubmitting] = useState(false);
  const [errors, setErrors] = useState<BorrowFormErrors>({});

  useEffect(() => {
    const today = formatLocalDateInput(new Date());
    setBorrowerName(defaultUser);
    setBorrowerDepartment(defaultDept || DEFAULT_DEPARTMENT);
    setBorrowerPhone("");
    setBorrowerEmail("");
    setBorrowDate(today);
    setExpectedReturnDate(addDaysToDateInput(today, DEFAULT_BORROW_DAYS));
    setPurpose(DEFAULT_BORROW_PURPOSE);
    setNotes("");
    setErrors({});
  }, [deviceId, defaultUser, defaultDept]);

  const handleQuickDuration = (days: number) => {
    setExpectedReturnDate(addDaysToDateInput(borrowDate, days));
    setErrors((prev) => ({ ...prev, expectedReturnDate: undefined, form: undefined }));
  };

  const validate = (): BorrowFormErrors => {
    const nextErrors: BorrowFormErrors = {};

    if (!borrowerName.trim()) {
      nextErrors.borrowerName = "Vui lòng nhập họ tên người mượn.";
    }
    if (!borrowerDepartment.trim()) {
      nextErrors.borrowerDepartment = "Vui lòng chọn phòng ban.";
    }

    const start = parseLocalDateInput(borrowDate);
    if (!start) {
      nextErrors.borrowDate = "Ngày bắt đầu không hợp lệ.";
    }

    if (expectedReturnDate) {
      const end = parseLocalDateInput(expectedReturnDate);
      if (!end) {
        nextErrors.expectedReturnDate = "Ngày hẹn trả không hợp lệ.";
      } else if (start) {
        const diffDays = Math.round((end.getTime() - start.getTime()) / MS_PER_DAY);
        if (diffDays < 0) {
          nextErrors.expectedReturnDate = "Ngày hẹn trả phải từ ngày bắt đầu trở đi.";
        } else if (diffDays > MAX_BORROW_DAYS) {
          nextErrors.expectedReturnDate = `Thời gian mượn tối đa ${MAX_BORROW_DAYS} ngày.`;
        }
      }
    }

    return nextErrors;
  };

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    const validationErrors = validate();
    if (Object.keys(validationErrors).length > 0) {
      setErrors(validationErrors);
      return;
    }

    const parsedBorrowDate = parseLocalDateInput(borrowDate)!;
    const parsedReturnDate = expectedReturnDate
      ? parseLocalDateInput(expectedReturnDate)
      : null;

    try {
      setSubmitting(true);
      setErrors({});
      await onSubmit({
        deviceId,
        borrowerName: borrowerName.trim(),
        borrowerDepartment: borrowerDepartment.trim(),
        borrowerPhone: borrowerPhone.trim(),
        borrowerEmail: borrowerEmail.trim(),
        machineId: machineId || undefined,
        borrowDate: parsedBorrowDate.toISOString(),
        expectedReturnDate: parsedReturnDate ? parsedReturnDate.toISOString() : undefined,
        purpose,
        initialCondition: DEFAULT_INITIAL_CONDITION,
        handledBy: DEFAULT_HANDLED_BY,
        notes: notes.trim(),
      });
      onClose();
    } catch (err: unknown) {
      setErrors({ form: getErrorMessage(err, "Có lỗi xảy ra khi tạo phiếu mượn.") });
    } finally {
      setSubmitting(false);
    }
  };

  return {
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
    clearFieldError: (field: keyof BorrowFormErrors) =>
      setErrors((prev) => ({ ...prev, [field]: undefined, form: undefined })),
    handleQuickDuration,
    handleSubmit,
  };
}
