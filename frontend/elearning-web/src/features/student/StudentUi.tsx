import { useEffect, useRef, useState, type ReactNode } from "react";
import type { BadgeTone } from "./studentPortalLogic";
import "./student-portal.css";

/** Nhãn trạng thái của cổng học viên (màu theo file thiết kế). `dot`: có chấm màu phía trước. */
export function SpBadge({ tone, dot = false, children }: { tone: BadgeTone; dot?: boolean; children: ReactNode }) {
  return <span className={`sp-badge b-${tone}${dot ? " dot" : ""}`}>{children}</span>;
}

/** Ô tìm kiếm của cổng học viên: không có nút bấm, trang tự lọc theo chữ đang gõ. */
export function SearchField({ value, onChange, placeholder }: { value: string; onChange: (value: string) => void; placeholder: string }) {
  return (
    <div className="sp-search" role="search">
      <i className="bi bi-search" aria-hidden="true" />
      <input type="search" aria-label={placeholder} placeholder={placeholder} value={value} onChange={(e) => onChange(e.target.value)} />
    </div>
  );
}

/**
 * Ô tìm gọi API: ngừng gõ `delay` ms mới báo từ khóa ra ngoài, để không gửi một yêu cầu cho mỗi phím.
 * `value` đổi từ bên ngoài (bấm Quay lại của trình duyệt) thì ô cập nhật theo.
 */
export function LiveSearch({ value, onSearch, placeholder, delay = 300 }: {
  value: string;
  onSearch: (value: string) => void;
  placeholder: string;
  delay?: number;
}) {
  const [text, setText] = useState(value);
  // Từ khóa đã báo ra ngoài: phân biệt value do chính ô này đổi với value đổi từ bên ngoài
  const sent = useRef(value);
  const callback = useRef(onSearch);
  useEffect(() => {
    callback.current = onSearch;
  }, [onSearch]);

  useEffect(() => {
    if (value !== sent.current) {
      sent.current = value;
      setText(value);
    }
  }, [value]);

  useEffect(() => {
    const next = text.trim();
    if (next === sent.current) return;
    const timer = window.setTimeout(() => {
      sent.current = next;
      callback.current(next);
    }, delay);
    return () => window.clearTimeout(timer);
  }, [text, delay]);

  return <SearchField value={text} onChange={setText} placeholder={placeholder} />;
}
