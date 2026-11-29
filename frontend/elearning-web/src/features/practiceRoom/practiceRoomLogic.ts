import type { QueryClient } from "@tanstack/react-query";

/** Khớp giới hạn của API: mỗi lần thêm / bỏ tối đa 100 đề. */
export const BATCH_LIMIT = 100;

/** Chọn / bỏ chọn một loạt id; khi chọn thì dừng ở giới hạn. Trả về tập mới. */
export function toggleSelection(
  current: ReadonlySet<string>,
  ids: string[],
  checked: boolean,
  limit: number = BATCH_LIMIT,
): ReadonlySet<string> {
  const next = new Set(current);
  for (const id of ids) {
    if (!checked) {
      next.delete(id);
    } else if (next.size < limit) {
      next.add(id);
    }
  }
  return next;
}

/** Đổi chỗ phần tử với hàng xóm (delta = -1 lên trước, +1 xuống sau); ra ngoài danh sách thì giữ nguyên. */
export function moveItem<T>(items: T[], index: number, delta: -1 | 1): T[] {
  const target = index + delta;
  if (index < 0 || index >= items.length || target < 0 || target >= items.length) {
    return items;
  }
  const next = [...items];
  [next[index], next[target]] = [next[target]!, next[index]!];
  return next;
}

export function invalidatePracticeRoom(queryClient: QueryClient): void {
  for (const key of ["practice-sections", "practice-exams", "practice-candidates"]) {
    void queryClient.invalidateQueries({ queryKey: [key] });
  }
}
