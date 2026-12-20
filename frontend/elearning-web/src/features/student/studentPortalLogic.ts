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

export interface HistorySort {
  key: "score" | "evaluation";
  desc: boolean;
}

/**
 * Sắp xếp lịch sử thi theo Điểm (thang 10) hoặc Đánh giá (Đang làm < chưa có điểm < Chưa đạt < … < Xuất sắc).
 * Dòng không có điểm luôn nằm cuối khi sắp theo điểm; cùng giá trị thì giữ thứ tự mới nhất trước.
 */
export function sortHistory(items: StudentHistoryItem[], key: HistorySort["key"], desc: boolean): StudentHistoryItem[] {
  const rank = (h: StudentHistoryItem): number | null => {
    const s = score10(h);
    if (key === "score") return s;
    if (h.status === "IN_PROGRESS") return -2;
    if (s == null) return -1;
    return ["Chưa đạt", "Đạt", "Khá", "Tốt", "Xuất sắc"].indexOf(evaluateScore(s).label);
  };
  return items
    .map((h, i) => ({ h, i, v: rank(h) }))
    .sort((a, b) => {
      if (a.v == null || b.v == null) return a.v == null && b.v == null ? a.i - b.i : a.v == null ? 1 : -1;
      return a.v === b.v ? a.i - b.i : desc ? b.v - a.v : a.v - b.v;
    })
    .map((x) => x.h);
}

/** Ngày (yyyy-MM-dd, giờ Việt Nam) của một thời điểm ISO. */
export function vnDay(iso: string): string {
  return new Date(new Date(iso).getTime() + 7 * 3600_000).toISOString().slice(0, 10);
}

/**
 * Video của một buổi học (nhật ký học tập, D-75): bài giảng tạo cùng ngày buổi học (giờ Việt Nam),
 * hoặc có tên bắt đầu bằng ngày đó dạng dd/MM/yyyy như cách giáo viên đặt tên ("13/12/2026 - 2K11T1 - …").
 */
export function videosForSession<T extends { title: string; createdAt: string }>(videos: T[], sessionDate: string): T[] {
  const [y, m, d] = sessionDate.split("-");
  const prefix = `${d}/${m}/${y}`;
  return videos.filter((v) => vnDay(v.createdAt) === sessionDate || v.title.trim().startsWith(prefix));
}
