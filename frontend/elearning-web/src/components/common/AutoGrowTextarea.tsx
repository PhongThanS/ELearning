import { useEffect, useLayoutEffect, useRef, type ComponentProps } from "react";

/** Đặt chiều cao vừa nội dung; 2px là viền trên và viền dưới. */
function fit(el: HTMLTextAreaElement | null) {
  if (!el) return;
  el.style.height = "auto";
  el.style.height = `${el.scrollHeight + 2}px`;
}

/** Ô nhập nhiều dòng tự cao theo nội dung (D-76); `rows` là chiều cao nhỏ nhất. Đổi bề rộng cột cũng tính lại. */
export function AutoGrowTextarea({ className = "form-control form-control-sm", style, ...props }: ComponentProps<"textarea">) {
  const ref = useRef<HTMLTextAreaElement>(null);
  useLayoutEffect(() => fit(ref.current), [props.value]);
  useEffect(() => {
    const el = ref.current;
    if (!el || typeof ResizeObserver === "undefined") return;
    let width = el.offsetWidth;
    const observer = new ResizeObserver(() => {
      if (el.offsetWidth === width) return;
      width = el.offsetWidth;
      fit(el);
    });
    observer.observe(el);
    return () => observer.disconnect();
  }, []);
  return <textarea ref={ref} className={className} style={{ overflow: "hidden", resize: "none", ...style }} {...props} />;
}
