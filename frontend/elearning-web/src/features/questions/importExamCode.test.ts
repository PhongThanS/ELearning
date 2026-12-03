import { describe, expect, it } from "vitest";
import { importExamCode } from "./importExamCode";

describe("mã đề khi nhập đề từ file", () => {
  const now = new Date(2026, 11, 3, 23, 9);

  it("dùng @code trong file nếu hợp lệ", () => {
    expect(importExamCode("VECTO-01", now)).toBe("VECTO-01");
    expect(importExamCode("  VECTO-01 ", now)).toBe("VECTO-01");
  });

  it("file không có mã hoặc mã sai định dạng thì tự đặt theo ngày giờ", () => {
    expect(importExamCode(null, now)).toBe("DE-20261203-2309");
    expect(importExamCode("", now)).toBe("DE-20261203-2309");
    expect(importExamCode("Đề vectơ 1", now)).toBe("DE-20261203-2309");
  });

  it("mã đã trùng đề khác thì thêm hậu tố", () => {
    expect(importExamCode("VECTO-01", now, 1)).toBe("VECTO-01-2");
    expect(importExamCode(null, now, 2)).toBe("DE-20261203-2309-3");
  });
});
