"use client";

import React, { Suspense, useCallback, useMemo, useState } from "react";
import Link from "next/link";
import { useRouter, useSearchParams } from "next/navigation";
import {
  ArrowRight,
  ClipboardList,
  Laptop,
  PackageCheck,
  QrCode,
  Search,
  AlertCircle,
  Clock,
  CheckCircle2,
  Radio,
  X,
} from "lucide-react";
import { BorrowRequest, Device } from "@/types/device";
import { DEVICE_CATEGORY_IDS, DEVICE_TYPE_META } from "@/constants/borrow";
import { useToast } from "@/hooks/useToast";
import { useBorrowPortal } from "@/hooks/useBorrowPortal";

import { Toast } from "@/components/ui/Toast";
import { DeviceGrid } from "@/components/borrow/DeviceGrid";
import { MyBorrowsTable } from "@/components/borrow/MyBorrowsTable";
import { BorrowModal } from "@/components/borrow/BorrowModal";

function BorrowAppShell() {
  const router = useRouter();
  const searchParams = useSearchParams();
  const machineId = searchParams.get("machineId") || "";
  const paramUser = searchParams.get("user") || "";
  const paramDept = searchParams.get("dept") || "";

  const [activeTab, setActiveTab] = useState<"catalog" | "my-borrows">("catalog");
  const [selectedDevice, setSelectedDevice] = useState<Device | null>(null);
  const [qrCodeInput, setQrCodeInput] = useState("");

  const { toastMessage, toastType, showToast, dismissToast } = useToast();
  const handlePortalError = useCallback(
    (message: string) => showToast(message, "error"),
    [showToast]
  );

  const {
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
    fetchMyBorrows,
    submitBorrow,
  } = useBorrowPortal({
    user: paramUser,
    machineId,
    onError: handlePortalError,
  });

  const stats = useMemo(() => {
    const pending = myBorrows.filter((b) => b.status === "Pending").length;
    const borrowing = myBorrows.filter((b) => b.status === "Borrowing" && !b.isOverdue).length;
    const overdue = myBorrows.filter((b) => b.isOverdue).length;
    return { pending, borrowing, overdue };
  }, [myBorrows]);

  const handleSubmitBorrow = async (payload: BorrowRequest) => {
    await submitBorrow(payload);
    showToast("Đã gửi yêu cầu mượn. Phiếu đang chờ IT phê duyệt.", "success");
    setActiveTab("my-borrows");
  };

  const handleQuickQrJump = (e: React.FormEvent) => {
    e.preventDefault();
    const code = qrCodeInput.trim();
    if (!code) return;
    router.push(`/device/${encodeURIComponent(code)}`);
  };

  return (
    <div className="min-h-screen bg-[#F5F5F7] text-[#111111] flex">
      <Toast message={toastMessage} type={toastType} onClose={dismissToast} />

      {/* ================= DESKTOP SIDEBAR ================= */}
      <aside className="hidden lg:flex lg:flex-col w-64 bg-white border-r border-[#EBEBEF] sticky top-0 h-screen flex-shrink-0">
        {/* Brand */}
        <div className="h-16 px-5 flex items-center gap-3">
          <Link href="/borrow" className="flex items-center gap-2.5 cursor-pointer">
            <div className="w-9 h-9 rounded-full bg-[#F97316] text-white flex items-center justify-center shadow-sm shadow-orange-500/25">
              <Laptop className="w-4 h-4" aria-hidden="true" />
            </div>
            <div>
              <div className="font-bold text-[15px] text-[#111111] leading-tight">
                DeskPilot
              </div>
              <div className="text-[11px] text-[#71717A] leading-tight">
                IT Asset Portal
              </div>
            </div>
          </Link>
        </div>

        {/* Navigation */}
        <div className="flex-1 overflow-y-auto px-3.5 py-4 space-y-6">
          <div>
            <div className="px-3 mb-2 text-[11px] font-medium uppercase tracking-wider text-[#A1A1AA]">
              Điều hướng
            </div>
            <nav className="space-y-1" aria-label="Điều hướng chính">
              <button
                type="button"
                onClick={() => setActiveTab("catalog")}
                className={`w-full flex items-center justify-between px-4 py-2.5 rounded-full text-sm font-medium cursor-pointer transition-colors duration-200 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-[#141414] ${
                  activeTab === "catalog"
                    ? "bg-[#141414] text-white"
                    : "text-[#52525B] hover:bg-[#F5F5F7] hover:text-[#111111]"
                }`}
              >
                <span className="inline-flex items-center gap-2.5">
                  <PackageCheck className="w-4 h-4" aria-hidden="true" />
                  <span>Kho thiết bị</span>
                </span>
                <span
                  className={`text-xs font-medium px-2 py-0.5 rounded-full ${
                    activeTab === "catalog"
                      ? "bg-white/15 text-white"
                      : "bg-[#F5F5F7] text-[#52525B]"
                  }`}
                >
                  {devices.length}
                </span>
              </button>

              <button
                type="button"
                onClick={() => setActiveTab("my-borrows")}
                className={`w-full flex items-center justify-between px-4 py-2.5 rounded-full text-sm font-medium cursor-pointer transition-colors duration-200 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-[#141414] ${
                  activeTab === "my-borrows"
                    ? "bg-[#141414] text-white"
                    : "text-[#52525B] hover:bg-[#F5F5F7] hover:text-[#111111]"
                }`}
              >
                <span className="inline-flex items-center gap-2.5">
                  <ClipboardList className="w-4 h-4" aria-hidden="true" />
                  <span>Phiếu của tôi</span>
                </span>
                {myActiveCount > 0 ? (
                  <span className="text-[11px] font-bold bg-[#F97316] text-white px-2 py-0.5 rounded-full">
                    {myActiveCount}
                  </span>
                ) : (
                  <span
                    className={`text-xs font-medium px-2 py-0.5 rounded-full ${
                      activeTab === "my-borrows"
                        ? "bg-white/15 text-white"
                        : "bg-[#F5F5F7] text-[#71717A]"
                    }`}
                  >
                    0
                  </span>
                )}
              </button>
            </nav>
          </div>

          {/* Sidebar Categories */}
          <div>
            <div className="px-3 mb-2 text-[11px] font-medium uppercase tracking-wider text-[#A1A1AA]">
              Danh mục thiết bị
            </div>
            <div className="space-y-1">
              {DEVICE_CATEGORY_IDS.map((id) => {
                const meta = DEVICE_TYPE_META[id];
                const Icon = meta.icon;
                const count = categoryCounts[id] ?? 0;
                const isSelected = activeTab === "catalog" && selectedCategory === id;

                return (
                  <button
                    key={id}
                    type="button"
                    onClick={() => {
                      setActiveTab("catalog");
                      setSelectedCategory(id);
                    }}
                    className={`w-full flex items-center justify-between px-3.5 py-2 rounded-full text-xs font-medium cursor-pointer transition-colors duration-200 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-[#F97316] ${
                      isSelected
                        ? "bg-[#FFF7ED] text-[#EA580C] font-semibold"
                        : "text-[#52525B] hover:bg-[#F5F5F7] hover:text-[#111111]"
                    }`}
                  >
                    <span className="inline-flex items-center gap-2.5">
                      <Icon className="w-3.5 h-3.5" aria-hidden="true" />
                      <span>{meta.label}</span>
                    </span>
                    <span
                      className={`text-[11px] font-medium ${
                        isSelected ? "text-[#EA580C]" : "text-[#A1A1AA]"
                      }`}
                    >
                      {count}
                    </span>
                  </button>
                );
              })}
            </div>
          </div>
        </div>

        {/* Bottom Employee Card */}
        <div className="p-3.5 border-t border-[#F1F1F4]">
          <div className="flex items-center gap-3 bg-[#F5F5F7] rounded-2xl px-3 py-2.5">
            <div className="w-9 h-9 rounded-full bg-[#141414] text-white font-bold text-xs flex items-center justify-center flex-shrink-0">
              {activeUser ? activeUser.charAt(0).toUpperCase() : "NV"}
            </div>
            <div className="min-w-0 flex-1">
              <div className="text-xs font-bold text-[#111111] truncate">
                {activeUser || "Nhân viên"}
              </div>
              <div className="text-[11px] text-[#71717A] truncate">
                {paramDept || machineId || "Self-Service"}
              </div>
            </div>
          </div>
        </div>
      </aside>

      {/* ================= MAIN WORKSPACE ================= */}
      <div className="flex-1 flex flex-col min-w-0">
        {/* Top Toolbar */}
        <header className="sticky top-0 z-30 bg-[#F5F5F7]/90 backdrop-blur-md border-b border-[#EBEBEF]">
          <div className="px-4 sm:px-6 h-16 flex items-center justify-between gap-3">
            {/* Mobile Brand */}
            <div className="flex lg:hidden items-center gap-2">
              <div className="w-8 h-8 rounded-full bg-[#F97316] text-white flex items-center justify-center">
                <Laptop className="w-4 h-4" aria-hidden="true" />
              </div>
              <span className="font-bold text-sm text-[#111111]">DeskPilot</span>
            </div>

            {/* Pill Search */}
            <div className="hidden sm:flex items-center flex-1 max-w-md relative">
              <Search
                className="w-4 h-4 text-[#71717A] absolute left-3.5 pointer-events-none"
                aria-hidden="true"
              />
              <input
                type="text"
                value={searchQuery}
                onChange={(e) => {
                  setSearchQuery(e.target.value);
                  if (activeTab !== "catalog") setActiveTab("catalog");
                }}
                placeholder="Tìm thiết bị theo tên, mã, cấu hình..."
                aria-label="Tìm kiếm thiết bị"
                className="w-full pl-10 pr-8 py-2 text-xs bg-white border border-[#EBEBEF] rounded-full text-[#111111] placeholder:text-[#A1A1AA] focus:outline-none focus:border-[#141414] transition-colors duration-200"
              />
              {searchQuery && (
                <button
                  type="button"
                  onClick={() => setSearchQuery("")}
                  aria-label="Xóa từ khóa tìm kiếm"
                  className="absolute right-3 text-[#71717A] hover:text-[#111111] cursor-pointer"
                >
                  <X className="w-3.5 h-3.5" />
                </button>
              )}
            </div>

            {/* Pill QR Lookup */}
            <form onSubmit={handleQuickQrJump} className="flex items-center gap-2">
              <div className="relative">
                <QrCode
                  className="w-3.5 h-3.5 text-[#F97316] absolute left-3.5 top-1/2 -translate-y-1/2 pointer-events-none"
                  aria-hidden="true"
                />
                <input
                  type="text"
                  value={qrCodeInput}
                  onChange={(e) => setQrCodeInput(e.target.value)}
                  placeholder="Mã QR (VD: PC-KT-001)"
                  aria-label="Nhập mã thiết bị QR"
                  className="pl-9 pr-3 py-2 text-xs font-mono bg-white border border-[#EBEBEF] rounded-full text-[#111111] placeholder:text-[#A1A1AA] focus:outline-none focus:border-[#141414] w-44 sm:w-52 transition-colors duration-200"
                />
              </div>
              <button
                type="submit"
                className="inline-flex items-center gap-1.5 text-xs font-medium bg-[#141414] hover:bg-[#F97316] text-white px-4 py-2 rounded-full cursor-pointer transition-colors duration-200"
              >
                <span className="hidden sm:inline">Tra cứu QR</span>
                <ArrowRight className="w-3.5 h-3.5" aria-hidden="true" />
              </button>
            </form>
          </div>

          {/* Mobile Tabs */}
          <div className="lg:hidden px-4 pb-2.5 flex items-center gap-2">
            <button
              type="button"
              onClick={() => setActiveTab("catalog")}
              className={`px-3.5 py-1.5 rounded-full text-xs font-medium cursor-pointer transition-colors ${
                activeTab === "catalog"
                  ? "bg-[#141414] text-white"
                  : "bg-white text-[#52525B]"
              }`}
            >
              Kho thiết bị ({devices.length})
            </button>
            <button
              type="button"
              onClick={() => setActiveTab("my-borrows")}
              className={`px-3.5 py-1.5 rounded-full text-xs font-medium cursor-pointer transition-colors ${
                activeTab === "my-borrows"
                  ? "bg-[#141414] text-white"
                  : "bg-white text-[#52525B]"
              }`}
            >
              Phiếu của tôi ({myActiveCount})
            </button>
          </div>
        </header>

        {/* Main Content */}
        <main className="px-4 sm:px-6 py-5 w-full space-y-5">
          {/* Page Header Row (Steadi Overview Style) */}
          <div className="flex flex-col sm:flex-row sm:items-end justify-between gap-3">
            <div>
              <h1 className="text-2xl sm:text-[28px] font-bold tracking-tight text-[#111111] leading-tight">
                {activeTab === "catalog" ? "Kho Thiết Bị CNTT" : "Phiếu Mượn Của Tôi"}
              </h1>
              <p className="text-xs sm:text-sm text-[#71717A] mt-1">
                {activeTab === "catalog"
                  ? "Chọn thiết bị sẵn có để gửi yêu cầu phê duyệt IT hoặc quét mã QR để xem lịch sử."
                  : "Theo dõi tiến độ duyệt yêu cầu, thời hạn trả và lịch sử bàn giao thiết bị."}
              </p>
            </div>

            <div className="inline-flex items-center gap-1.5 text-xs font-medium text-[#52525B] bg-white border border-[#EBEBEF] px-3 py-1.5 rounded-full self-start sm:self-auto">
              <Radio className="w-3.5 h-3.5 text-[#F97316]" aria-hidden="true" />
              <span>Cập nhật trực tiếp</span>
            </div>
          </div>

          {/* 4-Card KPI Strip (Steadi Bento Rhythm: 3 White + 1 Obsidian Dark Card) */}
          <section
            aria-label="Tổng quan trạng thái"
            className="grid grid-cols-2 lg:grid-cols-4 gap-4"
          >
            <div className="bg-white border border-[#EBEBEF] rounded-[20px] p-5 shadow-[0_1px_2px_rgba(0,0,0,0.03)]">
              <div className="flex items-center gap-2.5 text-xs font-medium text-[#52525B]">
                <span className="w-7 h-7 rounded-full bg-[#F5F5F7] flex items-center justify-center text-[#111111]">
                  <CheckCircle2 className="w-3.5 h-3.5" aria-hidden="true" />
                </span>
                <span>Sẵn sàng trong kho</span>
              </div>
              <p className="text-3xl font-bold text-[#111111] tracking-tight mt-3">
                {devices.length}
              </p>
              <span className="inline-flex items-center gap-1 text-[11px] font-medium text-[#EA580C] bg-[#FFF7ED] px-2 py-0.5 rounded-full mt-2">
                Có thể đăng ký mượn
              </span>
            </div>

            <div className="bg-white border border-[#EBEBEF] rounded-[20px] p-5 shadow-[0_1px_2px_rgba(0,0,0,0.03)]">
              <div className="flex items-center gap-2.5 text-xs font-medium text-[#52525B]">
                <span className="w-7 h-7 rounded-full bg-[#FFF7ED] flex items-center justify-center text-[#EA580C]">
                  <Clock className="w-3.5 h-3.5" aria-hidden="true" />
                </span>
                <span>Phiếu chờ duyệt</span>
              </div>
              <p className="text-3xl font-bold text-[#111111] tracking-tight mt-3">
                {stats.pending}
              </p>
              <span className="inline-flex items-center gap-1 text-[11px] font-medium text-[#71717A] bg-[#F5F5F7] px-2 py-0.5 rounded-full mt-2">
                Đang chờ IT xác nhận
              </span>
            </div>

            <div className="bg-white border border-[#EBEBEF] rounded-[20px] p-5 shadow-[0_1px_2px_rgba(0,0,0,0.03)]">
              <div className="flex items-center gap-2.5 text-xs font-medium text-[#52525B]">
                <span className="w-7 h-7 rounded-full bg-[#F5F5F7] flex items-center justify-center text-[#111111]">
                  <Laptop className="w-3.5 h-3.5" aria-hidden="true" />
                </span>
                <span>Đang mượn</span>
              </div>
              <p className="text-3xl font-bold text-[#111111] tracking-tight mt-3">
                {stats.borrowing}
              </p>
              <span className="inline-flex items-center gap-1 text-[11px] font-medium text-[#71717A] bg-[#F5F5F7] px-2 py-0.5 rounded-full mt-2">
                Đã bàn giao
              </span>
            </div>

            {/* Obsidian Highlight Card */}
            <div className="bg-[#141414] text-white rounded-[20px] p-5 shadow-[0_4px_16px_rgba(0,0,0,0.12)]">
              <div className="flex items-center gap-2.5 text-xs font-medium text-white/75">
                <span className="w-7 h-7 rounded-full bg-white/10 flex items-center justify-center text-[#F97316]">
                  <AlertCircle className="w-3.5 h-3.5" aria-hidden="true" />
                </span>
                <span>Quá hạn hẹn trả</span>
              </div>
              <p className="text-3xl font-bold text-white tracking-tight mt-3">
                {stats.overdue}
              </p>
              <span className="inline-flex items-center gap-1 text-[11px] font-medium text-[#F97316] bg-white/10 px-2 py-0.5 rounded-full mt-2">
                {stats.overdue > 0 ? "Cần hoàn trả sớm" : "Tất cả đúng hạn"}
              </span>
            </div>
          </section>

          {/* Primary Content */}
          {activeTab === "catalog" ? (
            <section className="space-y-4">
              <div className="flex flex-col sm:flex-row sm:items-center justify-between gap-2">
                <div className="flex items-center gap-2.5">
                  <h2 className="text-base font-bold text-[#111111]">
                    {DEVICE_TYPE_META[selectedCategory]?.label ?? "Tất cả thiết bị"}
                  </h2>
                  <span className="text-xs font-medium text-[#71717A] bg-white border border-[#EBEBEF] px-2.5 py-0.5 rounded-full">
                    {filteredDevices.length} thiết bị
                  </span>
                </div>

                <div className="lg:hidden">
                  <select
                    value={selectedCategory}
                    onChange={(e) => setSelectedCategory(e.target.value)}
                    aria-label="Chọn danh mục thiết bị"
                    className="w-full sm:w-48 px-3.5 py-2 text-xs font-medium bg-white border border-[#EBEBEF] rounded-full text-[#111111] focus:outline-none focus:border-[#141414]"
                  >
                    {DEVICE_CATEGORY_IDS.map((id) => (
                      <option key={id} value={id}>
                        {DEVICE_TYPE_META[id].label} ({categoryCounts[id] ?? 0})
                      </option>
                    ))}
                  </select>
                </div>
              </div>

              <DeviceGrid
                devices={filteredDevices}
                loading={loading}
                onBorrow={(device) => setSelectedDevice(device)}
              />
            </section>
          ) : (
            <section>
              <MyBorrowsTable
                borrows={myBorrows}
                loading={loadingMyBorrows}
                onRefresh={() => fetchMyBorrows()}
                userName={activeUser}
                onLookupUser={(name) => {
                  updateActiveUser(name);
                  fetchMyBorrows(name);
                }}
              />
            </section>
          )}
        </main>
      </div>

      {selectedDevice && (
        <BorrowModal
          device={selectedDevice}
          isOpen={!!selectedDevice}
          onClose={() => setSelectedDevice(null)}
          onSubmit={handleSubmitBorrow}
          defaultUser={activeUser}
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
        <div className="min-h-screen flex items-center justify-center bg-[#F5F5F7] text-[#71717A] text-sm">
          Đang tải DeskPilot Portal...
        </div>
      }
    >
      <BorrowAppShell />
    </Suspense>
  );
}
