import type { TimesheetSheet } from "../../types/api";
import { BUSINESS_TIME_ZONE } from "../../utils/format";

/** Thứ trong tuần của thời khóa biểu (1 = Thứ 2 … 7 = Chủ nhật). */
export const WEEK_DAYS = [
  { value: 1, short: "T2", label: "Thứ 2" },
  { value: 2, short: "T3", label: "Thứ 3" },
  { value: 3, short: "T4", label: "Thứ 4" },
  { value: 4, short: "T5", label: "Thứ 5" },
  { value: 5, short: "T6", label: "Thứ 6" },
  { value: 6, short: "T7", label: "Thứ 7" },
  { value: 7, short: "CN", label: "Chủ nhật" },
] as const;

export const SHEETS: { value: TimesheetSheet; label: string; hint: string }[] = [
  { value: "THCS", label: "Chấm công THCS", hint: "Số ca chính khối THCS mỗi ngày" },
  { value: "THPT", label: "Chấm công THPT", hint: "Số ca chính khối THPT mỗi ngày" },
  { value: "TC", label: "Tăng cường", hint: "Số ca tăng cường mỗi ngày" },
];

export const ROLE_LABEL: Record<string, string> = {
  TEACHER: "Giáo viên",
  TEACHING_ASSISTANT: "Trợ giảng",
  ADMIN: "Quản trị",
};

export const formatVnd = (amount: number) => `${Math.round(amount).toLocaleString("vi-VN")} đ`;

export const formatShifts = (value: number) => value.toLocaleString("vi-VN", { maximumFractionDigits: 2 });

/** Đọc số tiền gõ tay: "300.000", "300,000", "300000" → 300000. */
export function parseMoney(text: string): number | null {
  const digits = text.replace(/[^\d-]/g, "");
  if (digits === "" || digits === "-") return null;
  const n = Number(digits);
  return Number.isFinite(n) ? n : null;
}

/**
 * Chuẩn hóa ô chấm công giống backend: "1,5" → "1.5", "x" → "X", "tc" → "TC" (không dùng ở bảng Tăng cường).
 * Trả "" cho ô trống, null cho giá trị không hợp lệ.
 */
export function normalizeCell(raw: string, sheet: TimesheetSheet): string | null {
  const text = raw.trim();
  if (text === "") return "";
  if (text.toLowerCase() === "x") return "X";
  if (text.toLowerCase() === "tc") return sheet === "TC" ? null : "TC";
  const n = Number(text.replace(",", "."));
  if (!Number.isFinite(n) || n < 0 || n > 10 || Math.round(n * 100) !== n * 100) return null;
  return String(n);
}

/** Hiển thị ô: số dùng dấu phẩy thập phân kiểu Việt Nam. */
export const displayCell = (value: string) => (/^\d/.test(value) ? value.replace(".", ",") : value);

/** Thứ (T2…CN) của một ngày yyyy-MM-dd. */
export function weekdayShort(date: string): string {
  const d = new Date(`${date}T00:00:00`).getDay();
  return d === 0 ? "CN" : `T${d + 1}`;
}

export const isWeekend = (date: string) => [0, 6].includes(new Date(`${date}T00:00:00`).getDay());

export interface YearMonth {
  year: number;
  month: number;
}

const businessDate = new Intl.DateTimeFormat("en-CA", { timeZone: BUSINESS_TIME_ZONE, year: "numeric", month: "2-digit", day: "2-digit" });

/** Hôm nay (yyyy-MM-dd) theo giờ Việt Nam như App:BusinessTimeZone của server, không theo UTC hay múi giờ của máy. */
export function businessToday(now: Date = new Date()): string {
  const parts = Object.fromEntries(businessDate.formatToParts(now).map((p) => [p.type, p.value]));
  return `${parts.year}-${parts.month}-${parts.day}`;
}

export function currentYearMonth(): YearMonth {
  const [year = 1970, month = 1] = businessToday().split("-").map(Number);
  return { year, month };
}

export function shiftMonth(ym: YearMonth, delta: number): YearMonth {
  const d = new Date(ym.year, ym.month - 1 + delta, 1);
  return { year: d.getFullYear(), month: d.getMonth() + 1 };
}

/** Chữ cái đầu của họ và tên (ô tròn cạnh tên, giống template): "Đinh Thị Ngọc Huyền" → "ĐH". */
export function initials(fullName: string): string {
  const parts = fullName.trim().split(/\s+/).filter(Boolean);
  if (parts.length === 0) return "?";
  const first = parts[0]![0] ?? "";
  const last = parts.length > 1 ? (parts[parts.length - 1]![0] ?? "") : "";
  return (first + last).toUpperCase();
}

const AVATAR_TONES = ["indigo", "sky", "green", "amber", "violet", "pink", "teal", "blue"] as const;
export const avatarTone = (index: number) => AVATAR_TONES[index % AVATAR_TONES.length]!;

/** Chức danh trên bảng hệ số lương (như template); để trống = theo vai trò tài khoản. */
export const TITLE_OPTIONS = ["Trợ giảng", "Trợ giảng chính", "Giáo viên đứng lớp"];

/** Chức danh khi chưa đặt riêng: theo vai trò tài khoản. */
export const roleTitle = (roles: string[]) => (roles.includes("TEACHER") ? "Giáo viên" : "Trợ giảng");

/** Ngày yyyy-MM-dd theo giờ máy (không đổi sang UTC để khỏi lệch ngày). */
export function isoDate(d: Date): string {
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, "0")}-${String(d.getDate()).padStart(2, "0")}`;
}

function parseIso(iso: string): Date {
  const [y = 1970, m = 1, d = 1] = iso.split("-").map(Number);
  return new Date(y, m - 1, d);
}

/** Thứ 2 của tuần chứa ngày <c>date</c> (yyyy-MM-dd). */
export function mondayOf(date: Date | string): string {
  const d = typeof date === "string" ? parseIso(date) : new Date(date);
  d.setDate(d.getDate() - ((d.getDay() + 6) % 7));
  return isoDate(d);
}

/** Cộng số ngày vào ngày yyyy-MM-dd. */
export function addDays(iso: string, days: number): string {
  const d = parseIso(iso);
  d.setDate(d.getDate() + days);
  return isoDate(d);
}

/** "07/12" của thứ <c>dayOfWeek</c> (1 = T2 … 7 = CN) trong tuần <c>weekStart</c>. */
export function dayOfWeekDate(weekStart: string, dayOfWeek: number): string {
  const d = parseIso(addDays(weekStart, dayOfWeek - 1));
  return `${String(d.getDate()).padStart(2, "0")}/${String(d.getMonth() + 1).padStart(2, "0")}`;
}

/** "07/12 – 13/12/2026". */
export function weekRangeLabel(weekStart: string): string {
  return `${dayOfWeekDate(weekStart, 1)} – ${dayOfWeekDate(weekStart, 7)}/${parseIso(addDays(weekStart, 6)).getFullYear()}`;
}
