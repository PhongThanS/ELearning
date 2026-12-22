import i18n from "../../i18n";
import type { MyPayslip, SchoolLevel, Timetable, TimetableSlot } from "../../types/api";
import { formatWeekdayDate } from "../../utils/format";
import { addDays, formatShifts, formatVnd, mondayOf, type YearMonth } from "./payrollShared";

/** Số tiền có thể âm: dấu trừ "−" như thiết kế; <c>plus</c> = thêm dấu + khi dương. */
export function signedVnd(amount: number, plus = false): string {
  const n = Math.round(amount);
  return `${n < 0 ? "−" : plus && n > 0 ? "+" : ""}${formatVnd(Math.abs(n))}`;
}

/** Thứ 2 của mọi tuần có ngày thuộc tháng (4–6 tuần, kể cả tuần vắt qua hai tháng). */
export function weeksOfMonth({ year, month }: YearMonth): string[] {
  const mm = String(month).padStart(2, "0");
  const last = `${year}-${mm}-${String(new Date(year, month, 0).getDate()).padStart(2, "0")}`;
  const weeks: string[] = [];
  for (let w = mondayOf(`${year}-${mm}-01`); w <= last; w = addDays(w, 7)) weeks.push(w);
  return weeks;
}

export interface TaughtRow {
  key: string;
  date: string;
  weekday: string;
  /** Lớp (lấy từ thời khóa biểu) hoặc khối khi không khớp được. */
  title: string;
  /** Ca và phòng, kèm số ca khi khác số lớp tìm được. */
  detail: string;
  kind: "main" | "tc";
}

/**
 * "Các ngày có ca dạy": ngày và số ca lấy từ bảng chấm công (căn cứ tính lương), mỗi bảng một dòng, mới nhất trước.
 * Lớp, ca, phòng lấy thêm từ thời khóa biểu khi khớp ngày, khối và loại ca; thời khóa biểu có nhiều lớp hơn số ca đã chấm
 * thì không biết dạy lớp nào nên chỉ ghi khối và số ca. Nghỉ (X) và vắng (0) không vào danh sách.
 */
export function taughtRows(days: MyPayslip["days"], weeks: Timetable[]): TaughtRow[] {
  const slotsByDate = new Map<string, { slot: TimetableSlot; shift: string }[]>();
  for (const week of weeks) {
    for (const slot of week.slots) {
      const date = addDays(slot.weekStart, slot.dayOfWeek - 1);
      const shift = week.shifts.find((s) => s.code === slot.shiftCode)?.label ?? slot.shiftCode;
      slotsByDate.set(date, [...(slotsByDate.get(date) ?? []), { slot, shift }]);
    }
  }

  return [...days]
    .sort((a, b) => b.date.localeCompare(a.date))
    .flatMap((day) => {
      const slots = slotsByDate.get(day.date) ?? [];
      const cells: { sheet: SchoolLevel | "TC"; value: string | null }[] = [
        { sheet: "THCS", value: day.thcs },
        { sheet: "THPT", value: day.thpt },
        { sheet: "TC", value: day.tc },
      ];
      // Ô "TC" ở bảng khối nào đã nhận ca tăng cường của khối đó thì bảng Tăng cường không nhận lại
      const inlineTc = cells.filter((c) => c.sheet !== "TC" && c.value === "TC").map((c) => c.sheet);
      return cells.flatMap(({ sheet, value }): TaughtRow[] => {
        const inline = value === "TC";
        const shifts = inline ? 1 : Number(value ?? 0);
        if (!(shifts > 0)) return [];
        const isTc = inline || sheet === "TC";
        const found = slots.filter(({ slot }) => slot.isTc === isTc && (sheet === "TC" ? !inlineTc.includes(slot.level) : slot.level === sheet));
        const count = i18n.t("myPay.shiftCount", { shifts: formatShifts(shifts) });
        const known = found.length > 0 && found.length <= Math.ceil(shifts);
        return [
          {
            key: `${day.date}-${sheet}`,
            date: day.date,
            weekday: formatWeekdayDate(`${day.date}T00:00:00Z`).weekday,
            title: known ? [...new Set(found.map((f) => f.slot.className))].join(", ") : sheet === "TC" ? i18n.t("myPay.tcShifts") : i18n.t("myPay.levelName", { level: sheet }),
            detail: known
              ? [...found.map((f) => [f.shift, f.slot.room].filter(Boolean).join(" · ")), ...(found.length === shifts ? [] : [count])].join("; ")
              : count,
            kind: isTc ? "tc" : "main",
          },
        ];
      });
    });
}
