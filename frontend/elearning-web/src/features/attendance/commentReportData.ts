import type { AttendanceHistoryItem, AttendanceStatus, AttendanceStudentHistory } from "../../types/api";
import { formatWeekdayDate } from "../../utils/format";

/** Tông màu của báo cáo nhận xét tháng: xanh đậm (quản trị) và xanh ngọc (cổng học viên). */
export type MonthlyReportTone = "navy" | "teal";

/** Số trên thẻ Điểm tháng / bảng điểm lớp do server tính; truyền vào để báo cáo khớp tuyệt đối. */
export interface MonthlyReportScores {
  finalScore: number | null;
  assessmentAverage?: number | null;
  homeworkAverage?: number | null;
}

/** Buổi đã điểm danh. */
export type MarkedSession = AttendanceHistoryItem & { status: AttendanceStatus };

export interface MonthlyCommentReportData {
  /** Buổi học sinh được điểm danh, mới nhất trước. */
  rows: MarkedSession[];
  sessions: number;
  present: number;
  absent: number;
  assessmentAverage: number | null;
  homeworkAverage: number | null;
  finalScore: number | null;
}

const ABSENT: ReadonlySet<AttendanceStatus | null> = new Set<AttendanceStatus | null>(["EXCUSED", "UNEXCUSED"]);

/** Trung bình làm tròn 2 số lẻ, 5 làm tròn lên như server; cộng bằng số nguyên để không lệch do số thực. */
function average(scores: (number | null | undefined)[]): number | null {
  const list = scores.filter((s): s is number => s != null);
  if (!list.length) return null;
  return Math.round(list.reduce((sum, s) => sum + Math.round(s * 100), 0) / list.length) / 100;
}

/**
 * Số liệu của báo cáo: Số buổi = buổi có điểm danh; Có mặt = có mặt + đi muộn + online (D-31); hai điểm trung bình
 * bỏ buổi vắng, cùng cách tính với thẻ Điểm tháng (StudentInsightsService.GetMonthSummaryAsync).
 */
export function buildMonthlyCommentReport(history: AttendanceStudentHistory, scores: MonthlyReportScores): MonthlyCommentReportData {
  const rows = history.items.filter((i): i is MarkedSession => i.status !== null).sort((a, b) => b.sessionDate.localeCompare(a.sessionDate));
  const absent = rows.filter((i) => ABSENT.has(i.status)).length;
  const counted = history.items.filter((i) => !ABSENT.has(i.status));
  return {
    rows,
    sessions: rows.length,
    present: rows.length - absent,
    absent,
    assessmentAverage: scores.assessmentAverage !== undefined ? scores.assessmentAverage : average(counted.map((i) => i.assessmentScore)),
    homeworkAverage: scores.homeworkAverage !== undefined ? scores.homeworkAverage : average(counted.map((i) => i.homeworkScore)),
    finalScore: scores.finalScore,
  };
}

export interface ColorSet {
  border: string;
  fg: string;
  bg: string;
}

/** Nhãn điểm danh trên báo cáo tháng (file thiết kế, rp-att). */
export const REPORT_ATTENDANCE: Record<AttendanceStatus, ColorSet & { label: string }> = {
  PRESENT: { label: "Đúng giờ", border: "#22c55e", fg: "#15803d", bg: "#f0fdf4" },
  LATE: { label: "Đi muộn", border: "#f59e0b", fg: "#b45309", bg: "#fffbeb" },
  ONLINE: { label: "Online", border: "#a78bfa", fg: "#6d28d9", bg: "#f5f3ff" },
  EXCUSED: { label: "Vắng có phép", border: "#60a5fa", fg: "#1d4ed8", bg: "#eff6ff" },
  UNEXCUSED: { label: "Vắng không phép", border: "#f87171", fg: "#b91c1c", bg: "#fef2f2" },
};

export type ReportPillKey = "sessions" | "present" | "absent" | "assessmentAverage" | "homeworkAverage" | "finalScore";

const PILL_COLORS: Record<ReportPillKey, ColorSet> = {
  sessions: { border: "#5eead4", fg: "#0f766e", bg: "#f0fdfa" },
  present: { border: "#86efac", fg: "#15803d", bg: "#f0fdf4" },
  absent: { border: "#fca5a5", fg: "#b91c1c", bg: "#fef2f2" },
  assessmentAverage: { border: "#c4b5fd", fg: "#6d28d9", bg: "#f5f3ff" },
  homeworkAverage: { border: "#93c5fd", fg: "#1d4ed8", bg: "#eff6ff" },
  finalScore: { border: "#fdba74", fg: "#c2410c", bg: "#fff7ed" },
};

export const formatReportScore = (score: number | null | undefined) => (score == null ? "—" : String(score).replace(".", ","));

/** Sáu nhãn số liệu theo thứ tự hiện ra; dùng chung cho màn hình và ảnh. */
export function reportPills(data: MonthlyCommentReportData, tone: MonthlyReportTone): { key: ReportPillKey; value: string; colors: ColorSet }[] {
  const values: Record<ReportPillKey, string> = {
    sessions: String(data.sessions),
    present: String(data.present),
    absent: String(data.absent),
    assessmentAverage: formatReportScore(data.assessmentAverage),
    homeworkAverage: formatReportScore(data.homeworkAverage),
    finalScore: formatReportScore(data.finalScore),
  };
  return (Object.keys(values) as ReportPillKey[]).map((key) => ({
    key,
    value: values[key],
    colors: key === "sessions" && tone === "navy" ? { border: "#93a5d6", fg: "#0c2363", bg: "#eef2fb" } : PILL_COLORS[key],
  }));
}

/** Điểm dưới 5 tô đỏ. */
export const isLowScore = (score: number | null | undefined) => score != null && score < 5;

/** "2026-12-17" → { day: "17/12/2026", weekday: "Thứ Năm" }. */
export const reportDay = (sessionDate: string) => formatWeekdayDate(`${sessionDate}T00:00:00+07:00`);

const timeFormatter = new Intl.DateTimeFormat("vi-VN", { timeZone: "Asia/Ho_Chi_Minh", hour: "2-digit", minute: "2-digit", hour12: false });

/** "15:46, 17/12/2026" theo giờ Việt Nam. */
export const formatUpdatedAt = (at: Date) => `${timeFormatter.format(at)}, ${formatWeekdayDate(at.toISOString()).day}`;

/** Tên file ảnh, không có phần mở rộng. */
export const monthlyReportFileName = (h: AttendanceStudentHistory) =>
  `bao-cao-nhan-xet-${h.userName}-${h.year}-${String(h.month).padStart(2, "0")}`;
