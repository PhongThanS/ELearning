import { describe, expect, it } from "vitest";
import type { Category } from "../../types/api";
import { normalizeTag, tagOptions } from "./TagPicker";

const cat = (code: string, name: string) => ({ id: code, code, name }) as Category;

describe("TagPicker", () => {
  it("chuẩn hóa tag như backend", () => {
    expect(normalizeTag("  Hàm   Số  Bậc Hai ")).toBe("hàm số bậc hai");
  });

  it("gợi ý tên chuyên đề và tag đã dùng, bỏ tag đã chọn, trùng hoặc quá dài", () => {
    const options = tagOptions(
      [cat("HS", "Hàm số"), cat("HH", "Hình học"), cat("HS2", "hàm SỐ"), cat("LONG", "x".repeat(51))],
      ["hình học", "oop"],
      ["hàm số"],
    );
    expect(options.map((o) => o.value)).toEqual(["hình học", "oop"]);
    expect(options[0]).toMatchObject({ label: "Hình học", sublabel: "Chuyên đề" });
  });
});
