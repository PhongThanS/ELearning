import { useLayoutEffect } from "react";

/**
 * Ghi khu vực đang mở vào `<body data-portal>` để CSS riêng của từng khu vực (styles-shell.css) áp được cả cho hộp thoại,
 * vì hộp thoại gắn thẳng vào body. Trang đăng nhập không đặt nên giữ giao diện cũ.
 */
export function usePortal(portal: "admin" | "student") {
  useLayoutEffect(() => {
    document.body.dataset.portal = portal;
    return () => {
      delete document.body.dataset.portal;
    };
  }, [portal]);
}
