import i18n from "../../i18n";
import type { Paged, StudentExamItem, StudentHistoryItem } from "../../types/api";

/** Màu nhãn trạng thái của cổng học viên theo file thiết kế, xem .sp-badge trong student-portal.css. */
export type BadgeTone = "green" | "red" | "blue" | "orange" | "purple" | "gray";

/** Nhãn đánh giá theo điểm thang 10 (D-75): < 5 Chưa đạt, < 7 Đạt, ≤ 8 Khá, < 9 Tốt, còn lại Xuất sắc. */
export function evaluateScore(score10: number): { label: string; tone: BadgeTone } {
  const { key, tone } = EVALUATIONS[evaluationLevel(score10)]!;
  return { label: i18n.t(`studentPortal.evaluations.${key}`), tone };
}

/** Các mức đánh giá, từ thấp đến cao. */
const EVALUATIONS: { key: string; tone: BadgeTone }[] = [
  { key: "failed", tone: "red" },
  { key: "passed", tone: "blue" },
  { key: "fair", tone: "orange" },
  { key: "good", tone: "green" },
  { key: "excellent", tone: "purple" },
];

function evaluationLevel(score10: number): number {
  if (score10 < 5) return 0;
  if (score10 < 7) return 1;
  if (score10 <= 8) return 2;
  return score10 < 9 ? 3 : 4;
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

export type AssignedState = "DOING" | "TODO" | "UPCOMING" | "OVERDUE" | "DONE";

/** Thứ tự nhóm trạng thái ở trang Các đề được giao: việc cần làm lên đầu. */
const STATE_ORDER: AssignedState[] = ["DOING", "TODO", "UPCOMING", "OVERDUE", "DONE"];

/**
 * Trạng thái một đề được giao. Đã nộp tính cả lượt trên phiên bản cũ của đề (latestAttemptId):
 * phát hành phiên bản mới không biến bài đã nộp thành "Chưa làm". Lượt bị hủy không nằm trong hai trường này.
 */
export function assignedState(exam: StudentExamItem): AssignedState {
  if (exam.inProgressAttemptId) return "DOING";
  if (exam.usedAttempts > 0 || exam.latestAttemptId) return "DONE";
  if (exam.availability === "ENDED" || exam.availability === "CLOSED") return "OVERDUE";
  if (exam.availability === "NOT_STARTED") return "UPCOMING";
  return "TODO";
}

/** "Cần làm" = Chưa làm + Đang làm: số ở trang Các đề được giao và ở ô trong Phòng luyện dùng chung hàm này. */
export function needsAction(exam: StudentExamItem): boolean {
  const state = assignedState(exam);
  return state === "TODO" || state === "DOING";
}

/** Đã nộp phiên bản cũ nhưng chưa làm phiên bản đang phát hành, và đề vẫn mở. */
export function canDoNewVersion(exam: StudentExamItem): boolean {
  return assignedState(exam) === "DONE" && exam.usedAttempts === 0 && exam.availability === "AVAILABLE";
}

export interface DueDisplay {
  kind: "DATE" | "CLOSED" | "NONE";
  tone: "warn" | "over" | null;
}

/** Ô Hạn nộp: cam khi còn phải làm, đỏ khi quá hạn; đề bị đóng tay trước hạn (hoặc không có hạn) ghi "Đã đóng". */
export function dueDisplay(exam: StudentExamItem, now = Date.now()): DueDisplay {
  const state = assignedState(exam);
  if (state === "OVERDUE" && exam.availability === "CLOSED" && (!exam.endAt || Date.parse(exam.endAt) > now)) {
    return { kind: "CLOSED", tone: "over" };
  }
  if (!exam.endAt) return { kind: "NONE", tone: null };
  return { kind: "DATE", tone: state === "OVERDUE" ? "over" : needsAction(exam) ? "warn" : null };
}

/**
 * Sắp đề được giao theo nhóm trạng thái. Trong nhóm: Đang làm / Chưa làm hạn gần trước, Sắp mở giờ mở gần trước,
 * Quá hạn mới qua hạn trước (đề không có mốc nằm cuối), bằng nhau thì theo tên; Đã nộp giữ thứ tự API trả về.
 */
export function sortAssigned(exams: StudentExamItem[]): StudentExamItem[] {
  const time = (iso: string | null) => (iso ? Date.parse(iso) : null);
  return exams
    .map((exam, index) => ({ exam, index, state: assignedState(exam) }))
    .sort((a, b) => {
      if (a.state !== b.state) return STATE_ORDER.indexOf(a.state) - STATE_ORDER.indexOf(b.state);
      if (a.state === "DONE") return a.index - b.index;
      const x = time(a.state === "UPCOMING" ? a.exam.startAt : a.exam.endAt);
      const y = time(b.state === "UPCOMING" ? b.exam.startAt : b.exam.endAt);
      if (x !== y) {
        if (x === null) return 1;
        if (y === null) return -1;
        return a.state === "OVERDUE" ? y - x : x - y;
      }
      return a.exam.name.localeCompare(b.exam.name, "vi") || a.index - b.index;
    })
    .map((r) => r.exam);
}

const searchText = (text: string) => text.normalize("NFC").toLocaleLowerCase("vi");

/** Ô tìm ở trang Các đề được giao: khớp mã, tên đề hoặc tên chuyên đề. */
export function matchesAssigned(exam: StudentExamItem, keyword: string): boolean {
  const key = searchText(keyword.trim());
  return !key || [exam.code, exam.name, exam.categoryName ?? ""].some((text) => searchText(text).includes(key));
}

/**
 * Tải lần lượt các trang của một danh sách tới hết, hoặc tới maxPages (truncated = còn trang chưa tải).
 * Một trang lỗi thì cả lần tải lỗi, để màn hình không hiện danh sách thiếu. Dữ liệu đổi giữa hai lần tải có thể làm
 * một dòng nằm ở cả hai trang nên bỏ dòng trùng theo khóa.
 */
export async function loadAllPages<T>(
  load: (page: number) => Promise<Paged<T>>,
  keyOf: (item: T) => string,
  maxPages = Number.POSITIVE_INFINITY,
): Promise<{ items: T[]; truncated: boolean }> {
  const items = new Map<string, T>();
  let page = 1;
  for (;;) {
    const data = await load(page);
    for (const item of data.items) {
      if (!items.has(keyOf(item))) items.set(keyOf(item), item);
    }
    const more = page < data.totalPages && data.items.length > 0;
    if (!more || page >= maxPages) return { items: [...items.values()], truncated: more };
    page++;
  }
}

/** Nhãn hạng ở bảng xếp hạng tháng: ba hạng đầu có huy chương; đồng hạng thì cùng nhãn. */
export function rankLabel(rank: number): string {
  const medal = ["🥇", "🥈", "🥉"][rank - 1];
  return medal ? `${medal} ${i18n.t("studentPortal.rank", { rank })}` : `#${rank}`;
}

/** Các tháng gần nhất (yyyy-MM), mới nhất trước. */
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
    return evaluationLevel(s);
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
