"use client";

import React, { useEffect } from "react";

interface ModalProps {
  isOpen: boolean;
  onClose: () => void;
  titleId?: string;
  maxWidthClassName?: string;
  children: React.ReactNode;
}

export function Modal({
  isOpen,
  onClose,
  titleId,
  maxWidthClassName = "max-w-lg",
  children,
}: ModalProps) {
  useEffect(() => {
    if (!isOpen) return;

    const handleKeyDown = (e: KeyboardEvent) => {
      if (e.key === "Escape") {
        onClose();
      }
    };

    window.addEventListener("keydown", handleKeyDown);
    return () => window.removeEventListener("keydown", handleKeyDown);
  }, [isOpen, onClose]);

  if (!isOpen) return null;

  return (
    <div
      role="dialog"
      aria-modal="true"
      aria-labelledby={titleId}
      onClick={(e) => {
        if (e.target === e.currentTarget) {
          onClose();
        }
      }}
      className="fixed inset-0 z-50 flex items-center justify-center p-4 bg-slate-900/40 backdrop-blur-sm"
    >
      <div
        className={`bg-white rounded-xl border border-slate-200 ${maxWidthClassName} w-full shadow-2xl overflow-hidden animate-in fade-in zoom-in-95 duration-150`}
      >
        {children}
      </div>
    </div>
  );
}
