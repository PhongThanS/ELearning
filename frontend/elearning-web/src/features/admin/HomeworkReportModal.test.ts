import { describe, expect, it } from "vitest";
import type { HomeworkReportStudent } from "../../types/api";
import { formatFixed, formatShort, keepOrder, parseFinalScore, scoreTone } from "./HomeworkReportModal";

describe("bảng tổng hợp BTVN", () => {
  it("đọc ô KT tháng: 0–10, dấu phẩy hoặc chấm, tối đa 2 chữ số thập phân; trống = xóa", () => {
    expect(parseFinalScore("8,5")).toBe(8.5);
    expect(parseFinalScore("10")).toBe(10);
    expect(parseFinalScore(" 7.25 ")).toBe(7.25);
    expect(parseFinalScore("")).toBeNull();
    expect(parseFinalScore("10,5")).toBeUndefined();
    expect(parseFinalScore("8,555")).toBeUndefined();
    expect(parseFinalScore("abc")).toBeUndefined();
  });

  it("định dạng điểm và tô màu ô điểm buổi", () => {
    expect(formatFixed(9.5)).toBe("9,50");
    expect(formatFixed(null)).toBe("—");
    expect(formatShort(9.5)).toBe("9,5");
    expect(formatShort(9)).toBe("9");
    expect(scoreTone(8.5)).toBe("good");
    expect(scoreTone(7)).toBe("fair");
    expect(scoreTone(6.9)).toBe("low");
    expect(scoreTone(null)).toBe("missing");
  });

  it("giữ thứ tự dòng cũ sau khi lưu KT, dòng mới xuống cuối", () => {
    const row = (userId: string) => ({ userId }) as HomeworkReportStudent;
    expect(keepOrder([row("c"), row("a"), row("b")], ["a", "b"]).map((s) => s.userId)).toEqual(["a", "b", "c"]);
  });
});
