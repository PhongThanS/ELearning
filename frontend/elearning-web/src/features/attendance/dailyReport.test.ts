import { describe, expect, it } from "vitest";
import {
  commentParts,
  formatReportDate,
  formatReportScore,
  mergeCommentCells,
  orderReportRows,
  sortReportRows,
  splitVietnameseName,
  type DailyReportRow,
} from "./dailyReport";

const row = (key: string, level: number | null, groupComment: string, ownComment: string, score: number | null = null): DailyReportRow => ({
  key,
  order: 0,
  lastName: "Nguyễn",
  firstName: key,
  score,
  attendance: "Có mặt",
  level,
  groupComment,
  ownComment,
});

describe("báo cáo học tập ngày", () => {
  it("tách họ và tên đệm / tên theo chữ cuối", () => {
    expect(splitVietnameseName("Nguyễn Thị Minh Hà")).toEqual(["Nguyễn Thị Minh", "Hà"]);
    expect(splitVietnameseName("  Hà   Thùy  Dung ")).toEqual(["Hà Thùy", "Dung"]);
    expect(splitVietnameseName("Linh")).toEqual(["", "Linh"]);
  });

  it("định dạng điểm hai chữ số thập phân và ngày dd/MM/yyyy", () => {
    expect(formatReportScore(10)).toBe("10,00");
    expect(formatReportScore(9.5)).toBe("9,50");
    expect(formatReportScore(null)).toBe("—");
    expect(formatReportDate("2026-11-16")).toBe("16/11/2026");
  });

  it("xếp điểm cao → thấp, chưa có điểm xuống cuối, cùng điểm theo tên", () => {
    const rows = [
      { firstName: "Phúc", lastName: "Nguyễn An", score: 8.5 },
      { firstName: "Bình", lastName: "Trần", score: null },
      { firstName: "Linh", lastName: "Tạ Phương", score: 10 },
      { firstName: "Dung", lastName: "Hà Thùy", score: 10 },
    ];
    expect(sortReportRows(rows).map((r) => r.firstName)).toEqual(["Dung", "Linh", "Phúc", "Bình"]);
  });

  it("nhận xét: chỉ một loại thì ghi thẳng, có cả hai thì tách chung / riêng", () => {
    expect(commentParts({ groupComment: "Nhóm làm tốt", ownComment: "" })).toEqual([{ text: "Nhóm làm tốt" }]);
    expect(commentParts({ groupComment: " ", ownComment: "Thiếu bài 2" })).toEqual([{ text: "Thiếu bài 2" }]);
    expect(commentParts({ groupComment: "Nhóm làm tốt", ownComment: "Thiếu bài 2" })).toEqual([
      { label: "Nhận xét chung:", text: "Nhóm làm tốt" },
      { label: "Nhận xét riêng:", text: "Thiếu bài 2" },
    ]);
    expect(commentParts({ groupComment: "", ownComment: "" })).toEqual([]);
  });

  it("gộp ô nhận xét chung cho học sinh liền nhau cùng nhóm, không có nhận xét riêng", () => {
    const rows = [
      row("A", 1, "Tốt", ""),
      row("B", 1, "Tốt", ""),
      row("C", 1, "Tốt", "Cần cẩn thận"),
      row("D", 2, "Khá", ""),
      row("E", null, "", ""),
      row("F", null, "", ""),
    ];
    const cells = mergeCommentCells(rows);
    expect(cells.map((c) => c?.rowSpan ?? 0)).toEqual([2, 0, 1, 1, 1, 1]);
    expect(cells[0]!.parts).toEqual([{ text: "Tốt" }]);
    expect(cells[2]!.parts.map((p) => p.label)).toEqual(["Nhận xét chung:", "Nhận xét riêng:"]);
  });

  it("xếp theo nhóm để gộp được ô: trong nhóm, học sinh không có nhận xét riêng đứng trước, rồi theo điểm", () => {
    const rows = [
      row("Riêng", 1, "Tốt", "Có ý riêng", 10),
      row("KhôngNhóm", null, "", "", 10),
      row("Nhóm2", 2, "Khá", "", 9),
      row("Chung8", 1, "Tốt", "", 8),
      row("Chung9", 1, "Tốt", "", 9),
    ];
    expect(orderReportRows(rows, true).map((r) => r.key)).toEqual(["Chung9", "Chung8", "Riêng", "Nhóm2", "KhôngNhóm"]);
    expect(mergeCommentCells(orderReportRows(rows, true)).map((c) => c?.rowSpan ?? 0)).toEqual([2, 0, 1, 1, 1]);
  });
});
