"use client";

import React, { useCallback, useEffect, useState } from "react";
import Link from "next/link";
import { useParams } from "next/navigation";
import { ArrowLeft, AlertTriangle, Laptop, QrCode, X } from "lucide-react";
import { BorrowRequest, PublicDeviceDetail } from "@/types/device";
import { borrowService } from "@/services/borrowService";
import { getErrorMessage } from "@/lib/errors";
import { useToast } from "@/hooks/useToast";
import { Toast } from "@/components/ui/Toast";
import { Modal } from "@/components/ui/Modal";
import { BorrowModal } from "@/components/borrow/BorrowModal";

export default function DeviceQrDetailPage() {
  const params = useParams<{ code: string }>();
  const code = decodeURIComponent(params?.code || "");

  const [detail, setDetail] = useState<PublicDeviceDetail | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  const [showBorrowModal, setShowBorrowModal] = useState(false);
  const [showReportModal, setShowReportModal] = useState(false);
  const [reporterName, setReporterName] = useState("");
  const [reporterDept, setReporterDept] = useState("Kỹ thuật");
  const [issueDesc, setIssueDesc] = useState("");
  const [submittingIssue, setSubmittingIssue] = useState(false);
  const [pageUrl, setPageUrl] = useState("");

  const { toastMessage, toastType, showToast, dismissToast } = useToast();

  useEffect(() => {
    if (typeof window !== "undefined") {
      setPageUrl(window.location.href);
      try {
        const saved = localStorage.getItem("deskpilot_portal_user");
        if (saved) setReporterName(saved);
      } catch {}
    }
  }, []);

  const loadDevice = useCallback(async () => {
    if (!code) return;
    try {
      setLoading(true);
      setError(null);
      const data = await borrowService.getPublicDeviceByCode(code);
      setDetail(data);
    } catch (err: unknown) {
      setError(getErrorMessage(err, `Không tìm thấy thiết bị với mã '${code}'.`));
    } finally {
      setLoading(false);
    }
  }, [code]);

  useEffect(() => {
    loadDevice();
  }, [loadDevice]);

  const handleSubmitBorrow = async (payload: BorrowRequest) => {
    await borrowService.submitBorrowRequest(payload);
    showToast("Đã gửi yêu cầu mượn. Phiếu đang chờ IT phê duyệt.", "success");
    await loadDevice();
  };

  const handleSubmitIssue = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!issueDesc.trim()) {
      showToast("Vui lòng nhập mô tả lỗi thiết bị.", "error");
      return;
    }
    try {
      setSubmittingIssue(true);
      const res = await borrowService.reportDeviceIssue(code, {
        reporterName: reporterName.trim() || "Nhân viên (QR)",
        department: reporterDept.trim(),
        description: issueDesc.trim(),
      });
      setShowReportModal(false);
      setIssueDesc("");
      showToast(`Đã gửi phiếu báo hỏng #${res.id} tới bộ phận IT.`, "success");
    } catch (err: unknown) {
      showToast(getErrorMessage(err, "Không thể gửi báo hỏng."), "error");
    } finally {
      setSubmittingIssue(false);
    }
  };

  const device = detail?.device;
  const canBorrow = device?.status === "InStock" && !detail?.hasPendingBorrow;
  const qrImageUrl = pageUrl
    ? `https://api.qrserver.com/v1/create-qr-code/?size=200x200&margin=8&data=${encodeURIComponent(pageUrl)}`
    : "";

  return (
    <div className="min-h-screen bg-[#F5F5F7] text-[#111111]">
      <Toast message={toastMessage} type={toastType} onClose={dismissToast} />

      <header className="sticky top-0 z-30 bg-white/90 backdrop-blur-md border-b border-[#EBEBEF]">
        <div className="max-w-5xl mx-auto px-4 sm:px-6 h-16 flex items-center justify-between">
          <Link
            href="/borrow"
            className="inline-flex items-center gap-2 text-xs font-medium text-[#111111] bg-[#F5F5F7] hover:bg-[#EAEAEF] px-3.5 py-2 rounded-full cursor-pointer transition-colors duration-200"
          >
            <ArrowLeft className="w-3.5 h-3.5" aria-hidden="true" />
            <span>Kho thiết bị</span>
          </Link>

          <span className="font-mono text-xs font-medium text-[#EA580C] bg-[#FFF7ED] px-3 py-1 rounded-full">
            {code}
          </span>
        </div>
      </header>

      <main className="max-w-5xl mx-auto px-4 sm:px-6 py-8 space-y-6">
        {loading ? (
          <div className="bg-white border border-[#EBEBEF] rounded-[20px] p-12 text-center text-sm text-[#71717A]">
            Đang tải thông tin thiết bị <span className="font-mono font-bold text-[#111111]">{code}</span>...
          </div>
        ) : error || !device ? (
          <div className="bg-white border border-[#EBEBEF] rounded-[20px] p-10 text-center space-y-3">
            <h2 className="text-base font-bold text-[#111111]">Không tìm thấy thiết bị</h2>
            <p className="text-xs text-[#71717A] max-w-md mx-auto">{error}</p>
            <Link
              href="/borrow"
              className="inline-flex items-center gap-1.5 text-xs font-medium bg-[#141414] hover:bg-[#F97316] text-white px-4 py-2.5 rounded-full cursor-pointer transition-colors duration-200"
            >
              <ArrowLeft className="w-3.5 h-3.5" aria-hidden="true" />
              Quay lại kho thiết bị
            </Link>
          </div>
        ) : (
          <>
            <section className="bg-white border border-[#EBEBEF] rounded-[20px] p-6 shadow-[0_1px_2px_rgba(0,0,0,0.03)]">
              <div className="flex flex-col md:flex-row gap-6 justify-between">
                <div className="flex-1 space-y-5">
                  <div className="space-y-1.5">
                    <div className="flex flex-wrap items-center gap-2">
                      <span className="font-mono text-xs font-medium text-[#52525B] bg-[#F5F5F7] px-2.5 py-0.5 rounded-full">
                        {device.deviceCode}
                      </span>
                      <span className="text-xs text-[#71717A]">
                        {device.deviceTypeDisplay || device.deviceType}
                      </span>
                      <span className="text-[#D4D4D8]">·</span>
                      {detail.hasPendingBorrow ? (
                        <span className="inline-flex items-center gap-1.5 text-xs font-medium text-[#EA580C] bg-[#FFF7ED] px-2.5 py-0.5 rounded-full">
                          <span className="w-1.5 h-1.5 rounded-full bg-[#F97316]" />
                          Đang chờ IT duyệt
                        </span>
                      ) : device.status === "InStock" ? (
                        <span className="inline-flex items-center gap-1.5 text-xs font-medium text-[#059669] bg-[#ECFDF5] px-2.5 py-0.5 rounded-full">
                          <span className="w-1.5 h-1.5 rounded-full bg-[#059669]" />
                          Sẵn sàng cho mượn
                        </span>
                      ) : (
                        <span className="text-xs font-medium text-[#52525B] bg-[#F5F5F7] px-2.5 py-0.5 rounded-full">
                          {device.statusDisplay || device.status}
                        </span>
                      )}
                    </div>

                    <h1 className="text-2xl font-bold tracking-tight text-[#111111]">
                      {device.name}
                    </h1>
                    <p className="text-xs text-[#71717A]">
                      {[device.manufacturer, device.model].filter(Boolean).join(" · ") || "Thiết bị CNTT"}
                    </p>
                  </div>

                  <dl className="grid grid-cols-2 sm:grid-cols-4 gap-3 text-xs">
                    <div className="bg-[#F5F5F7] rounded-2xl p-3.5">
                      <dt className="text-[11px] text-[#71717A]">Phòng ban</dt>
                      <dd className="font-bold text-[#111111] mt-1 truncate">
                        {device.department || "Kho IT"}
                      </dd>
                    </div>
                    <div className="bg-[#F5F5F7] rounded-2xl p-3.5">
                      <dt className="text-[11px] text-[#71717A]">Người giữ</dt>
                      <dd className="font-bold text-[#111111] mt-1 truncate">
                        {device.assignedTo || "Kho IT"}
                      </dd>
                    </div>
                    <div className="bg-[#F5F5F7] rounded-2xl p-3.5">
                      <dt className="text-[11px] text-[#71717A]">Serial</dt>
                      <dd className="font-mono font-medium text-[#111111] mt-1 truncate">
                        {device.serialNumber || "—"}
                      </dd>
                    </div>
                    <div className="bg-[#F5F5F7] rounded-2xl p-3.5">
                      <dt className="text-[11px] text-[#71717A]">Địa chỉ IP</dt>
                      <dd className="font-mono font-medium text-[#111111] mt-1 truncate">
                        {device.ipAddress || "—"}
                      </dd>
                    </div>
                  </dl>

                  {device.specifications && (
                    <div className="text-xs bg-[#F5F5F7] rounded-2xl p-3.5">
                      <span className="text-[#71717A] font-medium block mb-1">Thông số kỹ thuật</span>
                      <p className="font-mono text-[#111111] leading-relaxed">{device.specifications}</p>
                    </div>
                  )}

                  <div className="flex flex-wrap items-center gap-2.5 pt-1">
                    <button
                      type="button"
                      disabled={!canBorrow}
                      onClick={() => setShowBorrowModal(true)}
                      className={`inline-flex items-center gap-2 text-xs font-medium px-5 py-2.5 rounded-full transition-colors duration-200 ${
                        canBorrow
                          ? "bg-[#141414] hover:bg-[#F97316] text-white cursor-pointer"
                          : "bg-[#F5F5F7] text-[#A1A1AA] cursor-not-allowed"
                      }`}
                    >
                      <Laptop className="w-4 h-4" aria-hidden="true" />
                      <span>
                        {canBorrow
                          ? "Đăng ký mượn thiết bị"
                          : detail.hasPendingBorrow
                          ? "Đang chờ IT duyệt"
                          : "Không sẵn sàng cho mượn"}
                      </span>
                    </button>

                    <button
                      type="button"
                      onClick={() => setShowReportModal(true)}
                      className="inline-flex items-center gap-2 text-xs font-medium bg-[#FEF2F2] hover:bg-[#FEE2E2] text-[#DC2626] px-5 py-2.5 rounded-full cursor-pointer transition-colors duration-200"
                    >
                      <AlertTriangle className="w-4 h-4" aria-hidden="true" />
                      <span>Báo hỏng nhanh</span>
                    </button>
                  </div>
                </div>

                <div className="flex flex-col items-center justify-center bg-[#F5F5F7] rounded-2xl p-4 md:w-48 flex-shrink-0">
                  {qrImageUrl ? (
                    // eslint-disable-next-line @next/next/no-img-element
                    <img
                      src={qrImageUrl}
                      alt={`Mã QR thiết bị ${device.deviceCode}`}
                      className="w-36 h-36 bg-white p-2 rounded-xl"
                    />
                  ) : (
                    <div className="w-36 h-36 bg-white rounded-xl flex items-center justify-center">
                      <QrCode className="w-8 h-8 text-[#D4D4D8]" aria-hidden="true" />
                    </div>
                  )}
                  <span className="font-mono text-xs font-bold text-[#111111] mt-2.5">
                    {device.deviceCode}
                  </span>
                </div>
              </div>
            </section>

            <div className="grid grid-cols-1 lg:grid-cols-2 gap-5">
              <section className="bg-white border border-[#EBEBEF] rounded-[20px] overflow-hidden shadow-[0_1px_2px_rgba(0,0,0,0.03)]">
                <div className="px-6 py-4 border-b border-[#F1F1F4]">
                  <h2 className="text-sm font-bold text-[#111111]">
                    Lịch sử mượn / trả gần đây
                  </h2>
                </div>
                {detail.recentBorrows.length === 0 ? (
                  <p className="text-xs text-[#71717A] py-8 text-center">Chưa có lịch sử mượn trả.</p>
                ) : (
                  <div className="divide-y divide-[#F1F1F4]">
                    {detail.recentBorrows.map((b) => (
                      <div key={b.id} className="px-6 py-3.5 flex items-center justify-between gap-3">
                        <div className="min-w-0">
                          <div className="text-xs font-bold text-[#111111] truncate">
                            {b.borrowerName}{" "}
                            <span className="text-[#71717A] font-normal">· {b.borrowerDepartment}</span>
                          </div>
                          <div className="text-[11px] text-[#71717A] mt-0.5 font-mono">
                            {new Date(b.borrowDate).toLocaleDateString("vi-VN")}
                            {b.purpose && <span className="font-sans"> · {b.purpose}</span>}
                          </div>
                        </div>
                        <span className="text-[11px] font-medium px-2.5 py-0.5 rounded-full bg-[#F5F5F7] text-[#111111] flex-shrink-0">
                          {b.displayStatus || b.status}
                        </span>
                      </div>
                    ))}
                  </div>
                )}
              </section>

              <section className="bg-white border border-[#EBEBEF] rounded-[20px] overflow-hidden shadow-[0_1px_2px_rgba(0,0,0,0.03)]">
                <div className="px-6 py-4 border-b border-[#F1F1F4]">
                  <h2 className="text-sm font-bold text-[#111111]">
                    Lịch sử bảo trì gần đây
                  </h2>
                </div>
                {detail.recentMaintenances.length === 0 ? (
                  <p className="text-xs text-[#71717A] py-8 text-center">Chưa có lịch sử bảo trì.</p>
                ) : (
                  <div className="divide-y divide-[#F1F1F4]">
                    {detail.recentMaintenances.map((m) => (
                      <div key={m.id} className="px-6 py-3.5 flex items-center justify-between gap-3">
                        <div className="min-w-0">
                          <div className="text-xs font-bold text-[#111111] truncate">{m.title}</div>
                          <div className="text-[11px] text-[#71717A] mt-0.5 font-mono">
                            {new Date(m.scheduledDate).toLocaleDateString("vi-VN")}
                            {m.assignedTechnician && <span className="font-sans"> · {m.assignedTechnician}</span>}
                          </div>
                        </div>
                        <span className="text-[11px] font-medium px-2.5 py-0.5 rounded-full bg-[#F5F5F7] text-[#111111] flex-shrink-0">
                          {m.statusDisplay || m.status}
                        </span>
                      </div>
                    ))}
                  </div>
                )}
              </section>
            </div>
          </>
        )}
      </main>

      {device && showBorrowModal && (
        <BorrowModal
          device={device}
          isOpen={showBorrowModal}
          onClose={() => setShowBorrowModal(false)}
          onSubmit={handleSubmitBorrow}
          defaultUser={reporterName}
          defaultDept={reporterDept}
          machineId={device.deviceCode}
        />
      )}

      <Modal
        isOpen={showReportModal}
        onClose={() => setShowReportModal(false)}
        titleId="report-issue-title"
      >
        <div className="px-6 py-4 border-b border-[#F1F1F4] flex items-center justify-between">
          <div>
            <h3 id="report-issue-title" className="text-sm font-bold text-[#111111]">
              Báo hỏng thiết bị — {code}
            </h3>
            <p className="text-xs text-[#71717A] mt-0.5">
              Phiếu sự cố sẽ được gửi trực tiếp tới IT Admin
            </p>
          </div>
          <button
            type="button"
            onClick={() => setShowReportModal(false)}
            aria-label="Đóng hộp thoại"
            className="text-[#71717A] hover:text-[#111111] p-1.5 rounded-full hover:bg-[#F5F5F7] cursor-pointer"
          >
            <X className="w-4 h-4" />
          </button>
        </div>

        <form onSubmit={handleSubmitIssue} className="p-6 space-y-4">
          <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
            <div>
              <label htmlFor="qr-reporter" className="block text-xs font-medium text-[#111111] mb-1">
                Họ tên người báo
              </label>
              <input
                id="qr-reporter"
                type="text"
                value={reporterName}
                onChange={(e) => setReporterName(e.target.value)}
                placeholder="Nguyễn Văn A"
                required
                className="w-full px-3.5 py-2 text-xs bg-[#F5F5F7] border border-transparent focus:bg-white focus:border-[#141414] rounded-xl focus:outline-none"
              />
            </div>
            <div>
              <label htmlFor="qr-dept" className="block text-xs font-medium text-[#111111] mb-1">
                Phòng ban
              </label>
              <input
                id="qr-dept"
                type="text"
                value={reporterDept}
                onChange={(e) => setReporterDept(e.target.value)}
                placeholder="Kế toán / Kỹ thuật..."
                className="w-full px-3.5 py-2 text-xs bg-[#F5F5F7] border border-transparent focus:bg-white focus:border-[#141414] rounded-xl focus:outline-none"
              />
            </div>
          </div>

          <div>
            <label htmlFor="qr-desc" className="block text-xs font-medium text-[#111111] mb-1">
              Mô tả tình trạng lỗi (*)
            </label>
            <textarea
              id="qr-desc"
              rows={4}
              value={issueDesc}
              onChange={(e) => setIssueDesc(e.target.value)}
              placeholder="VD: Không lên nguồn, màn hình bị sọc, kẹt giấy..."
              required
              className="w-full px-3.5 py-2.5 text-xs bg-[#F5F5F7] border border-transparent focus:bg-white focus:border-[#141414] rounded-xl focus:outline-none"
            />
          </div>

          <div className="flex justify-end gap-2 pt-2">
            <button
              type="button"
              onClick={() => setShowReportModal(false)}
              className="text-xs font-medium text-[#111111] bg-[#F5F5F7] hover:bg-[#EAEAEF] px-4 py-2 rounded-full cursor-pointer transition-colors"
            >
              Hủy
            </button>
            <button
              type="submit"
              disabled={submittingIssue}
              className="text-xs font-medium bg-[#DC2626] hover:bg-red-700 text-white px-5 py-2 rounded-full cursor-pointer transition-colors disabled:opacity-50"
            >
              {submittingIssue ? "Đang gửi..." : "Gửi báo hỏng"}
            </button>
          </div>
        </form>
      </Modal>
    </div>
  );
}
