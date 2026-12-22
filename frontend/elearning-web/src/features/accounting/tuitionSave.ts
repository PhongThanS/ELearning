import { accountingApi } from "../../services/api";
import type { TuitionHistory, TuitionLevels, TuitionPaymentInput } from "../../types/api";
import type { YearMonth } from "../payroll/payrollShared";

/**
 * API ghi đè cả bản ghi, còn giao diện chỉ sửa một ô. Gõ ô này rồi bấm ngay ô khác tạo hai lệnh lưu liền nhau, nên không được
 * dựng nội dung từ dữ liệu đang hiện (BUG-A06). Mọi lệnh lưu học phí chạy lần lượt (cùng scope), mỗi lệnh đọc bản mới nhất rồi chỉ thay phần vừa sửa.
 */
export const TUITION_SCOPE = { id: "accounting-tuition" };

export async function savePayment(studentId: string, at: YearMonth, view: YearMonth, patch: Partial<TuitionPaymentInput>): Promise<TuitionHistory> {
  const { months } = await accountingApi.history(studentId, view.year, view.month);
  const m = months.find((x) => x.year === at.year && x.month === at.month);
  if (!m) throw new Error(`Không tìm thấy học phí tháng ${at.month}/${at.year}.`);
  return accountingApi.updatePayment(studentId, at.year, at.month, view, {
    isPaid: m.isPaid,
    feeOverride: m.feeOverride,
    paidDate: m.paidDate,
    method: m.method,
    note: m.note,
    ...patch,
  });
}

export async function saveProfile(studentId: string, view: YearMonth, patch: Partial<{ discountLevel: number; note: string | null }>): Promise<TuitionHistory> {
  const h = await accountingApi.history(studentId, view.year, view.month);
  return accountingApi.updateProfile(studentId, view.year, view.month, { discountLevel: h.discountLevel, note: h.note, ...patch });
}

export async function saveLevel(view: YearMonth, patch: Partial<TuitionLevels>): Promise<TuitionLevels> {
  const { levels } = await accountingApi.overview(view.year, view.month);
  return accountingApi.saveLevels({ ...levels, ...patch });
}
