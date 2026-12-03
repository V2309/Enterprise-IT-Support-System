"use client";

import React from "react";
import { Device } from "@/types/device";
import { DeviceCard } from "./DeviceCard";
import { Cpu } from "lucide-react";

interface DeviceGridProps {
  devices: Device[];
  loading: boolean;
  onBorrow: (device: Device) => void;
}

export function DeviceGrid({ devices, loading, onBorrow }: DeviceGridProps) {
  if (loading) {
    return (
      <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-3 xl:grid-cols-4 gap-3">
        {[1, 2, 3, 4, 5, 6, 7, 8].map((i) => (
          <div
            key={i}
            className="bg-white border border-slate-200 rounded-xl p-3.5 h-44 animate-pulse"
          />
        ))}
      </div>
    );
  }

  if (devices.length === 0) {
    return (
      <div className="bg-white border border-slate-200 rounded-xl p-8 text-center my-4">
        <div className="w-10 h-10 rounded-full bg-slate-100 text-slate-400 flex items-center justify-center mx-auto mb-2">
          <Cpu className="w-5 h-5" />
        </div>
        <p className="text-xs font-semibold text-slate-800">Không tìm thấy thiết bị phù hợp</p>
        <p className="text-[11px] text-slate-400 mt-0.5">
          Tất cả thiết bị trong nhóm này hiện đã được mượn hoặc đang bảo trì.
        </p>
      </div>
    );
  }

  return (
    <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-3 xl:grid-cols-4 gap-3">
      {devices.map((device) => (
        <DeviceCard key={device.id} device={device} onBorrow={onBorrow} />
      ))}
    </div>
  );
}
