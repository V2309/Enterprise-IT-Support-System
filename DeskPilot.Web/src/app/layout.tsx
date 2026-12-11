import type { Metadata } from "next";
import { Roboto } from "next/font/google";
import "./globals.css";

const roboto = Roboto({
  subsets: ["latin", "latin-ext", "vietnamese"],
  weight: ["400", "500", "700"],
  variable: "--font-roboto",
  display: "swap",
});

export const metadata: Metadata = {
  title: "DeskPilot — Cổng Mượn Thiết Bị & Tra Cứu QR",
  description:
    "Cổng tự phục vụ tài sản CNTT nội bộ: đăng ký mượn thiết bị, theo dõi phê duyệt IT và tra cứu mã QR thiết bị.",
};

export default function RootLayout({
  children,
}: Readonly<{
  children: React.ReactNode;
}>) {
  return (
    <html lang="vi" className={roboto.variable}>
      <body className="min-h-screen bg-[#F5F5F7] text-[#111111] font-sans antialiased">
        {children}
      </body>
    </html>
  );
}
