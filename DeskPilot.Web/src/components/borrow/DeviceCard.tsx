"use client";

import React from "react";
import { ArrowRight } from "lucide-react";
import { Device } from "@/types/device";
import { getDeviceTypeIcon } from "@/constants/borrow";

interface DeviceCardProps {
  device: Device;
  onBorrow: (device: Device) => void;
}

export function DeviceCard({ device, onBorrow }: DeviceCardProps) {
  const Icon = getDeviceTypeIcon(device.deviceType);

  return (
    <div className="bg-white border border-slate-200 rounded-xl p-3.5 flex flex-col justify-between hover:border-slate-300 hover:shadow-sm transition-all group">
      <div>
        {/* Top: Code & Status */}
        <div className="flex items-center justify-between gap-2 mb-2">
          <span className="font-mono text-[10px] font-bold text-slate-700 bg-slate-100 px-1.5 py-0.5 rounded border border-slate-200">
            {device.deviceCode}
          </span>
          <span className="inline-flex items-center gap-1 text-[10px] font-semibold text-emerald-700 bg-emerald-50 border border-emerald-200 px-1.5 py-0.2 rounded">
            <span className="w-1.5 h-1.5 rounded-full bg-emerald-500" />
            Có sẵn
          </span>
        </div>

        {/* Device Name & Icon */}
        <div className="flex items-start gap-2.5 mt-1">
          <div className="w-9 h-9 rounded-lg bg-slate-50 border border-slate-100 text-slate-700 group-hover:bg-slate-900 group-hover:text-white transition-colors flex items-center justify-center flex-shrink-0">
            <Icon className="w-4 h-4" />
          </div>
          <div className="min-w-0 flex-1">
            <h3 className="font-semibold text-xs text-slate-900 group-hover:text-blue-600 transition-colors truncate" title={device.name}>
              {device.name}
            </h3>
            <p className="text-[11px] text-slate-400 truncate">
              {device.model || device.manufacturer || "Thiết bị văn phòng"}
            </p>
          </div>
        </div>

        {/* Specifications snippet */}
        {device.specifications && (
          <div className="mt-2.5 bg-slate-50 border border-slate-100 rounded-lg p-2">
            <p className="text-[11px] font-mono text-slate-600 line-clamp-2 leading-tight">
              {device.specifications}
            </p>
          </div>
        )}
      </div>

      {/* Action button: Flush bottom */}
      <div className="pt-3 mt-3 border-t border-slate-100 flex items-center justify-between">
        <span className="text-[10px] text-slate-400">Tối đa 14 ngày</span>
        <button
          onClick={() => onBorrow(device)}
          className="inline-flex items-center gap-1 text-xs font-semibold bg-slate-900 hover:bg-slate-800 text-white px-3 py-1 rounded-lg transition-colors shadow-sm"
        >
          <span>Mượn</span>
          <ArrowRight className="w-3 h-3" />
        </button>
      </div>
    </div>
  );
}
