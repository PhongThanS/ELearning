import type { Timetable, TimetableSlot } from "../../types/api";
import { businessToday, currentYearMonth } from "./payrollShared";
import { signedVnd, taughtRows, weeksOfMonth } from "./myTeaching";

const slot = (s: Partial<TimetableSlot>) =>
  ({ id: "s", weekStart: "2026-12-14", dayOfWeek: 4, shiftCode: "CA5", level: "THPT", isTc: false, className: "2K10T1", room: "Tầng 4", ...s }) as TimetableSlot;
const week = (weekStart: string, slots: Partial<TimetableSlot>[]): Timetable => ({
  weekStart,
  shifts: [
    { code: "CA5", label: "Ca 5", time: null },
    { code: "CA7", label: "Ca 7", time: null },
  ],
  slots: slots.map((s) => slot({ weekStart, ...s })),
  layout: { days: [], thcsRooms: [], thptRooms: [] },
});
const day = (date: string, cells: { thcs?: string; thpt?: string; tc?: string }) => ({ date, thcs: null, thpt: null, tc: null, ...cells });
const brief = (rows: ReturnType<typeof taughtRows>) => rows.map((r) => [r.date, r.title, r.detail, r.kind]);

describe("ngày theo giờ Việt Nam", () => {
  afterEach(() => void vi.useRealTimers());

  it.each([
    ["2026-12-21T17:00:00Z", "2026-12-22"], // 00:00 ngày 22
    ["2026-12-21T23:59:59Z", "2026-12-22"], // 06:59 ngày 22, UTC vẫn là ngày 21
    ["2026-12-22T16:59:59Z", "2026-12-22"], // 23:59 ngày 22
    ["2026-12-31T19:00:00Z", "2027-01-01"],
  ])("%s là ngày %s", (now, expected) => expect(businessToday(new Date(now))).toBe(expected));

  it("rạng sáng ngày 1 thì tháng hiện tại là tháng mới", () => {
    vi.useFakeTimers({ now: new Date("2026-12-31T19:00:00Z"), toFake: ["Date"] });
    expect(currentYearMonth()).toEqual({ year: 2027, month: 1 });
  });
});

describe("các ngày có ca dạy (AC-307)", () => {
  it("lấy mọi tuần của tháng, kể cả tuần vắt qua hai tháng", () => {
    expect(weeksOfMonth({ year: 2026, month: 12 })).toEqual(["2026-11-30", "2026-12-07", "2026-12-14", "2026-12-21", "2026-12-28"]);
    expect(weeksOfMonth({ year: 2027, month: 2 })).toHaveLength(4);
    expect(weeksOfMonth({ year: 2026, month: 8 })).toHaveLength(6);
  });

  it("mới nhất trước, lớp và phòng lấy từ thời khóa biểu cùng ngày, chỉ có ngày của bảng chấm công", () => {
    const weeks = [week("2026-11-30", [{ dayOfWeek: 1, className: "THÁNG 11" }, { dayOfWeek: 2 }]), week("2026-12-14", [{ dayOfWeek: 4, shiftCode: "CA7", room: null }])];
    expect(brief(taughtRows([day("2026-12-01", { thpt: "1" }), day("2026-12-17", { thpt: "1" })], weeks))).toEqual([
      ["2026-12-17", "2K10T1", "Ca 7", "main"],
      ["2026-12-01", "2K10T1", "Ca 5 · Tầng 4", "main"],
    ]);
  });

  it("nghỉ, vắng, ô trống không vào danh sách; ô TC là 1 ca tăng cường; mỗi bảng một dòng", () => {
    const rows = taughtRows([day("2026-12-15", { thcs: "X", thpt: "0" }), day("2026-12-16", { thcs: "TC", thpt: "1.5", tc: "2" })], []);
    expect(brief(rows)).toEqual([
      ["2026-12-16", "Khối THCS", "1 ca", "tc"],
      ["2026-12-16", "Khối THPT", "1,5 ca", "main"],
      ["2026-12-16", "Ca tăng cường", "2 ca", "tc"],
    ]);
    expect(rows[0]!.weekday).toBe("Thứ Tư");
  });

  it("khác khối hoặc khác loại ca thì không lấy lớp của thời khóa biểu", () => {
    const weeks = [week("2026-12-14", [{ level: "THCS" }, { isTc: true, className: "TC1" }])];
    expect(brief(taughtRows([day("2026-12-17", { thpt: "1" })], weeks))).toEqual([["2026-12-17", "Khối THPT", "1 ca", "main"]]);
  });

  it("số lớp ít hơn số ca thì ghi thêm số ca; nhiều hơn thì không đoán lớp", () => {
    const weeks = [week("2026-12-14", [{}, { shiftCode: "CA7", className: "2K11T2", room: "Tầng 7" }])];
    expect(brief(taughtRows([day("2026-12-17", { thpt: "2" })], weeks))).toEqual([["2026-12-17", "2K10T1, 2K11T2", "Ca 5 · Tầng 4; Ca 7 · Tầng 7", "main"]]);
    expect(brief(taughtRows([day("2026-12-17", { thpt: "3" })], weeks))[0]![2]).toBe("Ca 5 · Tầng 4; Ca 7 · Tầng 7; 3 ca");
    expect(brief(taughtRows([day("2026-12-17", { thpt: "1" })], weeks))).toEqual([["2026-12-17", "Khối THPT", "1 ca", "main"]]);
  });

  it("một lịch tăng cường không gắn cho cả ô TC lẫn bảng Tăng cường", () => {
    const weeks = [week("2026-12-14", [{ isTc: true }])];
    expect(brief(taughtRows([day("2026-12-17", { thpt: "TC", tc: "1" })], weeks))).toEqual([
      ["2026-12-17", "2K10T1", "Ca 5 · Tầng 4", "tc"],
      ["2026-12-17", "Ca tăng cường", "1 ca", "tc"],
    ]);
  });
});

it("số tiền có dấu như thiết kế", () => {
  expect([signedVnd(400000, true), signedVnd(-100000), signedVnd(0, true), signedVnd(-0)]).toEqual(["+400.000 đ", "−100.000 đ", "0 đ", "0 đ"]);
});
