import { createContext, useContext, useMemo, type ReactNode } from "react";
import { ApiError } from "../../services/apiClient";
import { describeError } from "../../utils/errors";

export type ToastVariant = "success" | "danger" | "warning" | "info";

/** Nội dung có link thì dùng thẻ a mở tab mới: ToastProvider nằm ngoài Router. */
export const ToastContext = createContext<{ show: (text: ReactNode, variant?: ToastVariant, delayMs?: number) => void } | null>(null);

/** Trả cùng một object giữa các lần vẽ: nơi gọi đặt được vào deps của useCallback / useEffect mà không chạy lại. */
export function useToast() {
  const context = useContext(ToastContext);
  if (!context) {
    throw new Error("useToast phải nằm trong ToastProvider");
  }
  return useMemo(
    () => ({
      success: (text: string) => context.show(text, "success"),
      error: (error: unknown) =>
        context.show(error instanceof ApiError || error instanceof Error ? describeError(error) : String(error), "danger"),
      info: (text: ReactNode, delayMs?: number) => context.show(text, "info", delayMs),
    }),
    [context],
  );
}
