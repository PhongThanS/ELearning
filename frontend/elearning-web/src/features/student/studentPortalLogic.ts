import type { StudentExamItem, StudentHistoryItem } from "../../types/api";

/** Nhãn đánh giá theo điểm thang 10 (D-75): < 5 Chưa đạt, < 7 Đạt, ≤ 8 Khá, < 9 Tốt, còn lại Xuất sắc. */
export function evaluateScore(score10: number): { label: string; variant: string } {
  if (score10 < 5) return { label: "Chưa đạt", variant: "danger" };
  if (score10 < 7) return { label: "Đạt", variant: "secondary" };
  if (score10 <= 8) return { label: "Khá", variant: "warning" };
  if (score10 < 9) return { label: "Tốt", variant: "success" };
  return { label: "Xuất sắc", variant: "primary" };
}

/** Điểm thang 10 của một lượt đã được xem điểm, null khi chưa được xem. */
export function score10(item: Pick<StudentHistoryItem, "scoreVisible" | "percentage">): number | null {
  return item.scoreVisible && item.percentage != null ? Math.round(item.percentage * 10) / 100 : null;
}

/**
 * Bảng điểm theo đề ở trang Thông tin: các lượt đã nộp và được xem điểm, nộp trong tháng (yyyy-MM, giờ Việt Nam).
 * Mỗi đề giữ lượt nộp gần nhất.
 */
export function scoredExamsInMonth(items: StudentHistoryItem[], month: string): StudentHistoryItem[] {
  const seen = new Set<string>();
  return [...items]
    .filter((h) => h.submittedAt && score10(h) != null && vnMonth(h.submittedAt) === month)
    .sort((a, b) => b.submittedAt!.localeCompare(a.submittedAt!))
    .filter((h) => (seen.has(h.examId) ? false : (seen.add(h.examId), true)));
}

function vnMonth(iso: string): string {
  return new Date(new Date(iso).getTime() + 7 * 3600_000).toISOString().slice(0, 7);
}

export type AssignedState = "TODO" | "DONE" | "OVERDUE" | "UPCOMING";

/** Trạng thái một đề được giao: đã làm (có lượt), quá hạn (hết hạn mà chưa làm), sắp mở, hoặc cần làm. */
export function assignedState(exam: StudentExamItem): AssignedState {
  if (exam.usedAttempts > 0 && !exam.inProgressAttemptId) return "DONE";
  if (exam.availability === "ENDED" || exam.availability === "CLOSED") return "OVERDUE";
  if (exam.availability === "NOT_STARTED") return "UPCOMING";
  return "TODO";
}

/** Hạn nộp còn dưới 3 ngày (tô đỏ như thiết kế). */
export function deadlineNear(endAt: string | null, now = Date.now()): boolean {
  if (!endAt) return false;
  const left = new Date(endAt).getTime() - now;
  return left > 0 && left < 3 * 24 * 3600_000;
}

/** 12 tháng gần nhất (yyyy-MM), mới nhất trước. */
export function recentMonths(current: string, count = 12): string[] {
  const [y, m] = current.split("-").map(Number) as [number, number];
  return Array.from({ length: count }, (_, i) => {
    const d = new Date(Date.UTC(y, m - 1 - i, 1));
    return d.toISOString().slice(0, 7);
  });
}

export function monthLabel(month: string): string {
  const [y, m] = month.split("-");
  return `Tháng ${Number(m)} / ${y}`;
}
