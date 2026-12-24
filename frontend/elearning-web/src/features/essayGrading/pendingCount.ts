import { useEffect } from "react";
import { useQueryClient } from "@tanstack/react-query";

export const PENDING_COUNT_KEY = ["essay-grading", "pending-count"] as const;

/** Số đỏ trên menu và trang tổng cùng hỏi lại theo nhịp này, và ngay khi quay lại tab trình duyệt (App.tsx tắt mặc định). */
export const PENDING_REFRESH = { refetchInterval: 60_000, refetchOnWindowFocus: "always" } as const;

/** Trang tổng vừa tải số mới hơn menu: đưa luôn sang số đỏ để hai nơi không lệch nhau (D-92). */
export function useSyncPendingCount(count: number | undefined, updatedAt: number) {
  const queryClient = useQueryClient();
  useEffect(() => {
    if (count === undefined) return;
    const shown = queryClient.getQueryState(PENDING_COUNT_KEY)?.dataUpdatedAt ?? 0;
    if (updatedAt >= shown) queryClient.setQueryData(PENDING_COUNT_KEY, count, { updatedAt });
  }, [count, updatedAt, queryClient]);
}

/** Mở trang chấm của một đề hoặc một học sinh: hỏi lại số đỏ ngay, không chờ nhịp 1 phút (D-92). */
export function useRefreshPendingCount(pageId: string) {
  const queryClient = useQueryClient();
  useEffect(() => {
    // Menu đang hỏi dở (vừa tải trang) thì dùng luôn lần hỏi đó
    void queryClient.invalidateQueries({ queryKey: PENDING_COUNT_KEY }, { cancelRefetch: false });
  }, [pageId, queryClient]);
}
