"use client";

import React from "react";
import { DEVICE_CATEGORY_IDS, DEVICE_TYPE_META } from "@/constants/borrow";

export const CATEGORIES = DEVICE_CATEGORY_IDS.map((id) => ({
  id,
  ...DEVICE_TYPE_META[id],
}));

interface CategoryFilterProps {
  selectedCategory: string;
  onSelectCategory: (id: string) => void;
  deviceCounts?: Record<string, number>;
}

export function CategoryFilter({
  selectedCategory,
  onSelectCategory,
  deviceCounts = {},
}: CategoryFilterProps) {
  return (
    <div className="flex items-center gap-1 overflow-x-auto pb-1 scrollbar-none">
      {CATEGORIES.map((cat) => {
        const Icon = cat.icon;
        const isSelected = selectedCategory === cat.id;
        const count = deviceCounts[cat.id];

        return (
          <button
            key={cat.id}
            onClick={() => onSelectCategory(cat.id)}
            className={`inline-flex items-center gap-1.5 px-3 py-1.5 rounded-lg text-xs font-semibold whitespace-nowrap transition-all border ${
              isSelected
                ? "bg-slate-900 text-white border-slate-900 shadow-sm"
                : "bg-white text-slate-600 border-slate-200 hover:bg-slate-50 hover:text-slate-900"
            }`}
          >
            <Icon className="w-3.5 h-3.5" />
            <span>{cat.label}</span>
            {count !== undefined && count > 0 && (
              <span
                className={`text-[10px] font-mono px-1 rounded ${
                  isSelected ? "bg-white/20 text-white" : "bg-slate-100 text-slate-500"
                }`}
              >
                {count}
              </span>
            )}
          </button>
        );
      })}
    </div>
  );
}
