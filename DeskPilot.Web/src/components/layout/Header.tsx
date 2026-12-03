"use client";

import React from "react";
import { Laptop } from "lucide-react";

type HeaderTab = "catalog" | "my-borrows";

interface HeaderProps {
  user: string;
  machineId: string;
  dept: string;
  activeTab: HeaderTab;
  onTabChange: (tab: HeaderTab) => void;
  availableCount: number;
  myActiveCount: number;
}

interface TabSwitcherProps {
  activeTab: HeaderTab;
  onTabChange: (tab: HeaderTab) => void;
  availableCount: number;
  myActiveCount: number;
  fullWidth?: boolean;
}

function TabSwitcher({
  activeTab,
  onTabChange,
  availableCount,
  myActiveCount,
  fullWidth = false,
}: TabSwitcherProps) {
  return (
    <div
      className={`flex items-center bg-slate-100 p-0.5 rounded-lg border border-slate-200/80 ${
        fullWidth ? "w-full" : ""
      }`}
    >
      <button
        type="button"
        onClick={() => onTabChange("catalog")}
        className={`px-3 py-1.5 rounded-md text-xs font-semibold transition-all flex items-center justify-center gap-1.5 ${
          fullWidth ? "flex-1" : ""
        } ${
          activeTab === "catalog"
            ? "bg-white text-slate-900 shadow-sm"
            : "text-slate-600 hover:text-slate-900"
        }`}
      >
        <span>Kho thiết bị</span>
        <span className="text-[10px] bg-slate-100 text-slate-600 font-mono font-bold px-1.5 py-0.2 rounded">
          {availableCount}
        </span>
      </button>
      <button
        type="button"
        onClick={() => onTabChange("my-borrows")}
        className={`px-3 py-1.5 rounded-md text-xs font-semibold transition-all flex items-center justify-center gap-1.5 ${
          fullWidth ? "flex-1" : ""
        } ${
          activeTab === "my-borrows"
            ? "bg-white text-slate-900 shadow-sm"
            : "text-slate-600 hover:text-slate-900"
        }`}
      >
        <span>Đang mượn</span>
        {myActiveCount > 0 ? (
          <span className="text-[10px] bg-blue-600 text-white font-mono font-bold px-1.5 py-0.2 rounded">
            {myActiveCount}
          </span>
        ) : (
          <span className="text-[10px] text-slate-400 font-mono">0</span>
        )}
      </button>
    </div>
  );
}

export function Header({
  user,
  machineId,
  dept,
  activeTab,
  onTabChange,
  availableCount,
  myActiveCount,
}: HeaderProps) {
  return (
    <header className="sticky top-0 z-40 bg-white border-b border-slate-200">
      <div className="max-w-7xl mx-auto px-4 sm:px-6 h-14 flex items-center justify-between">
        {/* Left: Brand & Title */}
        <div className="flex items-center gap-6">
          <div className="flex items-center gap-2.5">
            <div className="w-8 h-8 rounded-lg bg-blue-600 flex items-center justify-center text-white shadow-sm">
              <Laptop className="w-4 h-4" />
            </div>
            <div className="flex items-center gap-2">
              <span className="font-bold text-sm tracking-tight text-slate-900">DeskPilot</span>
              <span className="text-[11px] font-medium text-slate-400">/</span>
              <span className="text-xs font-semibold text-slate-700">Mượn Thiết Bị</span>
            </div>
          </div>

          {/* Nav Tabs - Desktop */}
          <div className="hidden sm:flex">
            <TabSwitcher
              activeTab={activeTab}
              onTabChange={onTabChange}
              availableCount={availableCount}
              myActiveCount={myActiveCount}
            />
          </div>
        </div>

        {/* Right: User & Machine Pill */}
        <div className="flex items-center gap-2">
          <div className="flex items-center gap-2 bg-slate-50 border border-slate-200 rounded-lg px-2.5 py-1 text-xs text-slate-700">
            <div className="w-5 h-5 rounded-full bg-blue-100 text-blue-700 font-bold flex items-center justify-center text-[10px]">
              {user ? user.charAt(0).toUpperCase() : "U"}
            </div>
            <div className="flex items-center gap-1.5">
              <span className="font-semibold text-slate-900">{user || "Nhân viên"}</span>
              {dept && <span className="text-[11px] text-slate-400">· {dept}</span>}
            </div>
            {machineId && (
              <span className="font-mono text-[10px] bg-slate-200/70 text-slate-600 px-1.5 py-0.5 rounded">
                {machineId}
              </span>
            )}
          </div>
        </div>
      </div>

      {/* Nav Tabs - Mobile (<640px) */}
      <div className="sm:hidden border-t border-slate-100 px-4 py-2 bg-slate-50/70">
        <TabSwitcher
          activeTab={activeTab}
          onTabChange={onTabChange}
          availableCount={availableCount}
          myActiveCount={myActiveCount}
          fullWidth
        />
      </div>
    </header>
  );
}
