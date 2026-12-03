import type { Metadata } from "next";
import "./globals.css";

export const metadata: Metadata = {
  title: "DeskPilot Self-Service Portal - Đăng Ký Mượn Thiết Bị IT",
  description: "Cổng thông tin tự phục vụ dành cho nhân viên: đăng ký mượn laptop, máy chiếu, thiết bị CNTT văn phòng.",
};

export default function RootLayout({
  children,
}: Readonly<{
  children: React.ReactNode;
}>) {
  return (
    <html lang="vi">
      <body className="min-h-screen bg-slate-50 text-slate-900 antialiased">
        {children}
      </body>
    </html>
  );
}
