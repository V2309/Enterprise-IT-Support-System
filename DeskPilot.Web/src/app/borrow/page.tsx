"use client";

import React, { Suspense, useCallback, useState } from "react";
import { useSearchParams } from "next/navigation";
import { BorrowRequest, Device } from "@/types/device";
import { useToast } from "@/hooks/useToast";
import { useBorrowPortal } from "@/hooks/useBorrowPortal";

import { Header } from "@/components/layout/Header";
import { Toast } from "@/components/ui/Toast";
import { CategoryFilter } from "@/components/borrow/CategoryFilter";
import { SearchBar } from "@/components/borrow/SearchBar";
import { DeviceGrid } from "@/components/borrow/DeviceGrid";
import { MyBorrowsTable } from "@/components/borrow/MyBorrowsTable";
import { BorrowModal } from "@/components/borrow/BorrowModal";

function BorrowDashboard() {
  const searchParams = useSearchParams();
  const machineId = searchParams.get("machineId") || "";
  const paramUser = searchParams.get("user") || "";
  const paramDept = searchParams.get("dept") || "";

  const [activeTab, setActiveTab] = useState<"catalog" | "my-borrows">("catalog");
  const [selectedDevice, setSelectedDevice] = useState<Device | null>(null);

  const { toastMessage, toastType, showToast, dismissToast } = useToast();
  const handlePortalError = useCallback(
    (message: string) => showToast(message, "error"),
    [showToast]
  );

  const {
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
    fetchMyBorrows,
    submitBorrow,
  } = useBorrowPortal({
    user: paramUser,
    machineId,
    onError: handlePortalError,
  });

  const handleSubmitBorrow = async (payload: BorrowRequest) => {
    await submitBorrow(payload);
    showToast("Đã tạo phiếu mượn thiết bị thành công! IT đã nhận được thông tin.", "success");
  };

  return (
    <div className="min-h-screen bg-slate-50 text-slate-900 flex flex-col">
      <Toast message={toastMessage} type={toastType} onClose={dismissToast} />

      <Header
        user={paramUser}
        machineId={machineId}
        dept={paramDept}
        activeTab={activeTab}
        onTabChange={setActiveTab}
        availableCount={devices.length}
        myActiveCount={myActiveCount}
      />

      <main className="max-w-7xl mx-auto w-full px-4 sm:px-6 py-4 flex-1">
        {activeTab === "catalog" ? (
          <div className="space-y-3.5">
            <div className="flex flex-col sm:flex-row sm:items-center justify-between gap-2.5">
              <CategoryFilter
                selectedCategory={selectedCategory}
                onSelectCategory={setSelectedCategory}
                deviceCounts={categoryCounts}
              />
              <SearchBar
                value={searchQuery}
                onChange={setSearchQuery}
                resultCount={filteredDevices.length}
              />
            </div>

            <DeviceGrid
              devices={filteredDevices}
              loading={loading}
              onBorrow={(device) => setSelectedDevice(device)}
            />
          </div>
        ) : (
          <div className="space-y-3">
            <MyBorrowsTable
              borrows={myBorrows}
              loading={loadingMyBorrows}
              onRefresh={fetchMyBorrows}
              userName={paramUser}
            />
          </div>
        )}
      </main>

      {selectedDevice && (
        <BorrowModal
          device={selectedDevice}
          isOpen={!!selectedDevice}
          onClose={() => setSelectedDevice(null)}
          onSubmit={handleSubmitBorrow}
          defaultUser={paramUser}
          defaultDept={paramDept}
          machineId={machineId}
        />
      )}
    </div>
  );
}

export default function BorrowPage() {
  return (
    <Suspense
      fallback={
        <div className="min-h-screen flex items-center justify-center bg-slate-50 text-slate-500 text-xs font-mono">
          Loading portal...
        </div>
      }
    >
      <BorrowDashboard />
    </Suspense>
  );
}
