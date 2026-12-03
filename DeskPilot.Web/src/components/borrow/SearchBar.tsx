"use client";

import React from "react";
import { Search, X } from "lucide-react";

interface SearchBarProps {
  value: string;
  onChange: (val: string) => void;
  resultCount: number;
}

export function SearchBar({ value, onChange, resultCount }: SearchBarProps) {
  return (
    <div className="flex items-center gap-2">
      <div className="relative flex items-center flex-1 sm:flex-initial">
        <Search className="w-3.5 h-3.5 text-slate-400 absolute left-3 pointer-events-none" />
        <input
          type="text"
          placeholder="Tìm thiết bị theo tên, mã, cấu hình..."
          value={value}
          onChange={(e) => onChange(e.target.value)}
          className="w-full sm:w-72 bg-white border border-slate-200 rounded-lg pl-8 pr-8 py-1.5 text-xs text-slate-800 placeholder-slate-400 focus:outline-none focus:ring-1 focus:ring-slate-900 focus:border-slate-900 transition-all"
        />
        {value && (
          <button
            type="button"
            onClick={() => onChange("")}
            aria-label="Xóa tìm kiếm"
            className="absolute right-2.5 text-slate-400 hover:text-slate-600 p-0.5"
          >
            <X className="w-3 h-3" />
          </button>
        )}
      </div>
      {value.trim().length > 0 && (
        <span className="text-[11px] font-mono text-slate-500 bg-slate-100 border border-slate-200 px-2 py-1 rounded-md whitespace-nowrap">
          {resultCount} kết quả
        </span>
      )}
    </div>
  );
}
