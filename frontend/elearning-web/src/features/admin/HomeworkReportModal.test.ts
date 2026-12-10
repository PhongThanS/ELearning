import { describe, expect, it } from "vitest";
import { parseFinalScore } from "./HomeworkReportModal";

describe("ô điểm cuối tháng", () => {
  it("nhận số 0–10, dấu phẩy hoặc chấm, tối đa 2 chữ số thập phân; trống = xóa", () => {
    expect(parseFinalScore("8,5")).toBe(8.5);
    expect(parseFinalScore("10")).toBe(10);
    expect(parseFinalScore(" 7.25 ")).toBe(7.25);
    expect(parseFinalScore("")).toBeNull();
  });

  it("báo sai khi ngoài khoảng hoặc không phải số", () => {
    expect(parseFinalScore("10,5")).toBeUndefined();
    expect(parseFinalScore("8,555")).toBeUndefined();
    expect(parseFinalScore("abc")).toBeUndefined();
    expect(parseFinalScore("-1")).toBeUndefined();
  });
});
