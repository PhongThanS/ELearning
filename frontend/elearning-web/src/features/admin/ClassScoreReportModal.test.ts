import { describe, expect, it } from "vitest";
import { averageTone, currentMonth, formatScore10 } from "./ClassScoreReportModal";

describe("báo cáo điểm trung bình", () => {
  it("định dạng điểm thang 10 với 2 chữ số, dấu phẩy", () => {
    expect(formatScore10(8.5)).toBe("8,50");
    expect(formatScore10(null)).toBe("—");
  });

  it("tô màu ĐTB theo mức", () => {
    expect(averageTone(9)).toBe("is-good");
    expect(averageTone(7)).toBe("is-fair");
    expect(averageTone(5)).toBe("is-mid");
    expect(averageTone(4.99)).toBe("is-low");
    expect(averageTone(null)).toBe("is-none");
  });

  it("tháng mặc định dạng yyyy-MM", () => {
    expect(currentMonth(new Date(2026, 0, 15))).toBe("2026-01");
  });
});
