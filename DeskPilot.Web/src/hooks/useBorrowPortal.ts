"use client";

import { useCallback, useEffect, useMemo, useState } from "react";
import { BorrowRequest, Device, DeviceBorrowRecord } from "@/types/device";
import { borrowService } from "@/services/borrowService";
import { getErrorMessage } from "@/lib/errors";

const STORAGE_USER_KEY = "deskpilot_portal_user";

interface UseBorrowPortalOptions {
  user: string;
  machineId: string;
  onError: (message: string) => void;
}

export function useBorrowPortal({ user, machineId, onError }: UseBorrowPortalOptions) {
  const [selectedCategory, setSelectedCategory] = useState("all");
  const [searchQuery, setSearchQuery] = useState("");
  const [activeUser, setActiveUser] = useState(user);

  const [devices, setDevices] = useState<Device[]>([]);
  const [myBorrows, setMyBorrows] = useState<DeviceBorrowRecord[]>([]);
  const [loading, setLoading] = useState(true);
  const [loadingMyBorrows, setLoadingMyBorrows] = useState(false);

  useEffect(() => {
    if (user) {
      setActiveUser(user);
      try { localStorage.setItem(STORAGE_USER_KEY, user); } catch {}
    } else {
      try {
        const saved = localStorage.getItem(STORAGE_USER_KEY);
        if (saved) setActiveUser(saved);
      } catch {}
    }
  }, [user]);

  const updateActiveUser = useCallback((name: string) => {
    const trimmed = name.trim();
    setActiveUser(trimmed);
    try {
      if (trimmed) localStorage.setItem(STORAGE_USER_KEY, trimmed);
    } catch {}
  }, []);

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

  const fetchMyBorrows = useCallback(async (overrideUser?: string) => {
    const targetUser = (overrideUser ?? activeUser).trim();
    if (!targetUser) return;
    try {
      setLoadingMyBorrows(true);
      const data = await borrowService.getMyBorrows(targetUser, machineId);
      setMyBorrows(data);
    } catch (err: unknown) {
      console.error(err);
      onError(getErrorMessage(err, "Không thể tải danh sách phiếu mượn"));
    } finally {
      setLoadingMyBorrows(false);
    }
  }, [activeUser, machineId, onError]);

  useEffect(() => {
    fetchDevices();
  }, [fetchDevices]);

  useEffect(() => {
    if (activeUser) {
      fetchMyBorrows(activeUser);
    }
  }, [activeUser, fetchMyBorrows]);

  const submitBorrow = useCallback(
    async (payload: BorrowRequest) => {
      await borrowService.submitBorrowRequest(payload);
      if (payload.borrowerName) {
        updateActiveUser(payload.borrowerName);
      }
      await Promise.all([fetchDevices(), fetchMyBorrows(payload.borrowerName || activeUser)]);
    },
    [fetchDevices, fetchMyBorrows, updateActiveUser, activeUser]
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
        (d.model && d.model.toLowerCase().includes(q)) ||
        (d.specifications && d.specifications.toLowerCase().includes(q));
      return matchCategory && matchSearch;
    });
  }, [devices, selectedCategory, searchQuery]);

  const myActiveCount = useMemo(() => {
    return myBorrows.filter((b) => b.status === "Borrowing" || b.status === "Pending").length;
  }, [myBorrows]);

  return {
    devices,
    filteredDevices,
    myBorrows,
    activeUser,
    updateActiveUser,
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
