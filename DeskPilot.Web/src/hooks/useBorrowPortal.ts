"use client";

import { useCallback, useEffect, useMemo, useState } from "react";
import { BorrowRequest, Device, DeviceBorrowRecord } from "@/types/device";
import { borrowService } from "@/services/borrowService";
import { getErrorMessage } from "@/lib/errors";

interface UseBorrowPortalOptions {
  user: string;
  machineId: string;
  onError: (message: string) => void;
}

export function useBorrowPortal({ user, machineId, onError }: UseBorrowPortalOptions) {
  const [selectedCategory, setSelectedCategory] = useState("all");
  const [searchQuery, setSearchQuery] = useState("");

  const [devices, setDevices] = useState<Device[]>([]);
  const [myBorrows, setMyBorrows] = useState<DeviceBorrowRecord[]>([]);
  const [loading, setLoading] = useState(true);
  const [loadingMyBorrows, setLoadingMyBorrows] = useState(false);

  const fetchDevices = useCallback(async () => {
    try {
      setLoading(true);
      const data = await borrowService.getAvailableDevices();
      setDevices(data);
    } catch (err: unknown) {
      console.error(err);
      onError(getErrorMessage(err, "Không thể tải danh sách thiết bị"));
    } finally {
      setLoading(false);
    }
  }, [onError]);

  const fetchMyBorrows = useCallback(async () => {
    if (!user) return;
    try {
      setLoadingMyBorrows(true);
      const data = await borrowService.getMyBorrows(user, machineId);
      setMyBorrows(data);
    } catch (err: unknown) {
      console.error(err);
      onError(getErrorMessage(err, "Không thể tải danh sách thiết bị đang mượn"));
    } finally {
      setLoadingMyBorrows(false);
    }
  }, [user, machineId, onError]);

  useEffect(() => {
    fetchDevices();
    if (user) {
      fetchMyBorrows();
    }
  }, [fetchDevices, fetchMyBorrows, user]);

  const submitBorrow = useCallback(
    async (payload: BorrowRequest) => {
      await borrowService.submitBorrowRequest(payload);
      await Promise.all([fetchDevices(), fetchMyBorrows()]);
    },
    [fetchDevices, fetchMyBorrows]
  );

  const categoryCounts = useMemo(() => {
    const counts: Record<string, number> = { all: devices.length };
    devices.forEach((d) => {
      counts[d.deviceType] = (counts[d.deviceType] || 0) + 1;
    });
    return counts;
  }, [devices]);

  const filteredDevices = useMemo(() => {
    const q = searchQuery.toLowerCase().trim();
    return devices.filter((d) => {
      const matchCategory = selectedCategory === "all" || d.deviceType === selectedCategory;
      const matchSearch =
        !q ||
        d.name.toLowerCase().includes(q) ||
        d.deviceCode.toLowerCase().includes(q) ||
        (d.specifications && d.specifications.toLowerCase().includes(q));
      return matchCategory && matchSearch;
    });
  }, [devices, selectedCategory, searchQuery]);

  const myActiveCount = useMemo(() => {
    return myBorrows.filter((b) => b.status === "Borrowing").length;
  }, [myBorrows]);

  return {
    devices,
    filteredDevices,
    myBorrows,
    loading,
    loadingMyBorrows,
    selectedCategory,
    setSelectedCategory,
    searchQuery,
    setSearchQuery,
    categoryCounts,
    myActiveCount,
    fetchDevices,
    fetchMyBorrows,
    submitBorrow,
  };
}
