import { useCallback, useEffect, useRef, useState } from "react";
import { useLocation } from "react-router";

/** Từ cỡ này menu trái đứng cố định, không còn là ngăn trượt (khớp styles-shell.css). */
const FIXED_FROM = "(min-width: 1200px)";

/**
 * Ngăn trượt của menu quản trị trên iPad và điện thoại: đóng khi bấm nền, nhấn Esc, chọn mục (kể cả mục đang mở)
 * hoặc khi màn hình đủ rộng để menu đứng cố định. Mở thì đưa tiêu điểm vào menu, đóng thì trả về nút mở.
 */
export function useDrawer() {
  const [open, setOpen] = useState(false);
  const toggleRef = useRef<HTMLButtonElement>(null);
  const drawerRef = useRef<HTMLElement>(null);
  const { key } = useLocation();
  const close = useCallback(() => setOpen(false), []);

  useEffect(() => setOpen(false), [key]);

  useEffect(() => {
    if (!open) return;
    const toggle = toggleRef.current;
    document.body.dataset.sideOpen = "true";
    drawerRef.current?.querySelector<HTMLElement>("a.active, a, button")?.focus();
    const onKey = (e: KeyboardEvent) => {
      // Ctrl+K mở ô tìm nhanh: nhường chỗ cho hộp thoại đó
      if (e.key === "Escape" || ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === "k")) setOpen(false);
    };
    const wide = window.matchMedia?.(FIXED_FROM);
    window.addEventListener("keydown", onKey);
    wide?.addEventListener("change", close);
    return () => {
      delete document.body.dataset.sideOpen;
      window.removeEventListener("keydown", onKey);
      wide?.removeEventListener("change", close);
      toggle?.focus();
    };
  }, [open, close]);

  return { open, setOpen, close, toggleRef, drawerRef };
}
