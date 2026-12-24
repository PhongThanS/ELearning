import { businessToday, type YearMonth } from "../payroll/payrollShared";

/** Độ dài tối đa của nội dung phiếu (LedgerEntry.MaxContentLength ở backend). */
export const MAX_CONTENT_LENGTH = 300;

/** Giới hạn của StudentContact ở backend. */
export const MAX_PARENT_NAME_LENGTH = 200;
export const MAX_PHONE_LENGTH = 20;

/** Cùng quy tắc với StudentContact.IsValidPhone ở backend. */
export function isValidPhone(phone: string): boolean {
  return phone.length <= MAX_PHONE_LENGTH && /^[\d+ .-]+$/.test(phone) && phone.replace(/\D/g, "").length >= 8;
}

/** Ngày mặc định của phiếu mới: hôm nay theo giờ Việt Nam; đang xem tháng khác thì lấy ngày 1 của tháng đó. */
export function defaultEntryDate(ym: YearMonth, now?: Date): string {
  const today = businessToday(now);
  const prefix = `${ym.year}-${String(ym.month).padStart(2, "0")}`;
  return today.startsWith(prefix) ? today : `${prefix}-01`;
}

/** Tháng đã qua (trước tháng hiện tại theo giờ Việt Nam). */
export function isPastMonth({ year, month }: YearMonth, now?: Date): boolean {
  return `${year}-${String(month).padStart(2, "0")}` < businessToday(now).slice(0, 7);
}

/** Ghép lớp vào nội dung phiếu thu: "Thu học phí tháng 12 — lớp 2K10T1". Nội dung đã có đúng mã lớp thì giữ nguyên. */
export function contentWithClass(content: string, classCode: string): string {
  const text = content.trim();
  if (!classCode || !text) return text;
  const code = classCode.toLowerCase();
  const words = text.toLowerCase().split(/[^\p{L}\p{N}._-]+/u);
  return words.some((w) => w === code || w.replace(/^[._-]+|[._-]+$/g, "") === code) ? text : `${text} — lớp ${classCode}`;
}
