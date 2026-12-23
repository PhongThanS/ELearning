import { createContext, useContext, useMemo } from "react";
import { ApiError } from "../../services/apiClient";
import { describeError } from "../../utils/errors";

export type ToastVariant = "success" | "danger" | "warning" | "info";

export const ToastContext = createContext<{ show: (text: string, variant?: ToastVariant) => void } | null>(null);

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
      info: (text: string) => context.show(text, "info"),
    }),
    [context],
  );
}
