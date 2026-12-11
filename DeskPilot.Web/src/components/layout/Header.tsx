"use client";

import React from "react";
import Link from "next/link";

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
    <header className="sticky top-0 z-40 bg-white border-b border-zinc-200">
      <div className="max-w-6xl mx-auto px-4 sm:px-6 h-14 flex items-center justify-between gap-4">
        {/* Left: Wordmark + Underline Nav */}
        <div className="flex items-center gap-8 h-full">
          <Link href="/borrow" className="flex items-center gap-2.5">
            <span className="w-6 h-6 rounded-md bg-zinc-900 text-white text-xs font-bold flex items-center justify-center tracking-tight">
              D
            </span>
            <span className="font-semibold text-sm tracking-tight text-zinc-900">
              DeskPilot
            </span>
          </Link>

          <nav className="hidden sm:flex items-center gap-1 h-full">
            <button
              type="button"
              onClick={() => onTabChange("catalog")}
              className={`relative h-full px-3 text-xs font-medium inline-flex items-center gap-2 transition-colors ${
                activeTab === "catalog"
                  ? "text-zinc-950"
                  : "text-zinc-500 hover:text-zinc-900"
              }`}
            >
              <span>Kho thiết bị</span>
              <span className="text-[11px] font-mono text-zinc-400">
                {availableCount}
              </span>
              {activeTab === "catalog" && (
                <span className="absolute bottom-0 left-3 right-3 h-0.5 bg-zinc-900" />
              )}
            </button>

            <button
              type="button"
              onClick={() => onTabChange("my-borrows")}
              className={`relative h-full px-3 text-xs font-medium inline-flex items-center gap-2 transition-colors ${
                activeTab === "my-borrows"
                  ? "text-zinc-950"
                  : "text-zinc-500 hover:text-zinc-900"
              }`}
            >
              <span>Phiếu của tôi</span>
              {myActiveCount > 0 && (
                <span className="text-[10px] font-mono font-semibold bg-zinc-900 text-white px-1.5 py-0.5 rounded">
                  {myActiveCount}
                </span>
              )}
              {activeTab === "my-borrows" && (
                <span className="absolute bottom-0 left-3 right-3 h-0.5 bg-zinc-900" />
              )}
            </button>
          </nav>
        </div>

        {/* Right: Quiet User Identity */}
        <div className="flex items-center gap-2 text-xs text-zinc-600">
          <span className="font-medium text-zinc-900">{user || "Nhân viên"}</span>
          {dept && <span className="text-zinc-400 hidden sm:inline">/ {dept}</span>}
          {machineId && (
            <span className="font-mono text-[11px] text-zinc-500 bg-zinc-100 px-1.5 py-0.5 rounded border border-zinc-200">
              {machineId}
            </span>
          )}
        </div>
      </div>

      {/* Mobile Nav */}
      <div className="sm:hidden border-t border-zinc-100 px-4 flex items-center gap-4 bg-white">
        <button
          type="button"
          onClick={() => onTabChange("catalog")}
          className={`py-2.5 text-xs font-medium border-b-2 transition-colors ${
            activeTab === "catalog"
              ? "border-zinc-900 text-zinc-950"
              : "border-transparent text-zinc-500"
          }`}
        >
          Kho thiết bị ({availableCount})
        </button>
        <button
          type="button"
          onClick={() => onTabChange("my-borrows")}
          className={`py-2.5 text-xs font-medium border-b-2 transition-colors ${
            activeTab === "my-borrows"
              ? "border-zinc-900 text-zinc-950"
              : "border-transparent text-zinc-500"
          }`}
        >
          Phiếu của tôi ({myActiveCount})
        </button>
      </div>
    </header>
  );
}
