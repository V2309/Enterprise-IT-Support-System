"use client";

import React from "react";
import Link from "next/link";
import { ArrowUpRight, QrCode } from "lucide-react";
import { Device } from "@/types/device";
import { getDeviceTypeIcon } from "@/constants/borrow";

interface DeviceCardProps {
  device: Device;
  onBorrow: (device: Device) => void;
}

export function DeviceCard({ device, onBorrow }: DeviceCardProps) {
  const Icon = getDeviceTypeIcon(device.deviceType);

  return (
    <article className="bg-white rounded-[20px] border border-[#EBEBEF] p-5 flex flex-col justify-between shadow-[0_1px_2px_rgba(0,0,0,0.03)] hover:shadow-[0_8px_24px_rgba(0,0,0,0.06)] hover:border-[#DCDCE2] transition-all duration-200">
      <div>
        {/* Top Meta Row */}
        <div className="flex items-center justify-between gap-2 mb-4">
          <div className="flex items-center gap-2.5 min-w-0">
            <div className="w-9 h-9 rounded-full bg-[#F5F5F7] text-[#141414] flex items-center justify-center flex-shrink-0">
              <Icon className="w-4 h-4" aria-hidden="true" />
            </div>
            <span className="font-mono text-xs font-medium text-[#52525B] bg-[#F5F5F7] px-2.5 py-1 rounded-full">
              {device.deviceCode}
            </span>
          </div>

          <span className="inline-flex items-center gap-1.5 text-[11px] font-medium text-[#EA580C] bg-[#FFF7ED] px-2.5 py-1 rounded-full">
            <span className="w-1.5 h-1.5 rounded-full bg-[#F97316]" />
            Sẵn sàng
          </span>
        </div>

        {/* Title & Subtitle */}
        <h3
          className="font-bold text-[15px] text-[#111111] truncate leading-snug"
          title={device.name}
        >
          {device.name}
        </h3>
        <p className="text-xs text-[#71717A] truncate mt-1">
          {[device.manufacturer, device.model].filter(Boolean).join(" · ") || "Thiết bị CNTT"}
        </p>

        {/* Specifications */}
        {device.specifications && (
          <p className="mt-3.5 text-xs text-[#52525B] bg-[#F5F5F7] rounded-xl px-3 py-2.5 line-clamp-2 leading-relaxed">
            {device.specifications}
          </p>
        )}
      </div>

      {/* Pill Actions */}
      <div className="pt-4 mt-5 border-t border-[#F1F1F4] flex items-center justify-between gap-2">
        <Link
          href={`/device/${encodeURIComponent(device.deviceCode)}`}
          className="inline-flex items-center gap-1.5 text-xs font-medium text-[#141414] bg-[#F5F5F7] hover:bg-[#EAEAEF] px-3.5 py-2 rounded-full cursor-pointer transition-colors duration-200 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-[#141414]"
        >
          <QrCode className="w-3.5 h-3.5 text-[#71717A]" aria-hidden="true" />
          <span>Chi tiết / QR</span>
        </Link>

        <button
          type="button"
          onClick={() => onBorrow(device)}
          className="inline-flex items-center gap-1.5 text-xs font-medium bg-[#141414] hover:bg-[#F97316] text-white px-4 py-2 rounded-full cursor-pointer transition-colors duration-200 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-[#F97316] focus-visible:ring-offset-1"
        >
          <span>Mượn ngay</span>
          <ArrowUpRight className="w-3.5 h-3.5" aria-hidden="true" />
        </button>
      </div>
    </article>
  );
}
