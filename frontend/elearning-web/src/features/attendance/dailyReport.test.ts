import { describe, expect, it } from "vitest";
import {
  formatReportDate,
  formatReportScore,
  mergeCommentCells,
  orderReportRows,
  reportColumns,
  sortReportRows,
  splitVietnameseName,
  wrap,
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

  const own = (name: string, text: string) => ({ name: `Nguyễn ${name}`, text });

  it("AC-117c: cả nhóm chung một ô, nhận xét riêng kèm tên từng em rồi tới nhận xét chung", () => {
    const rows = [row("A", 1, "Tốt", ""), row("B", 1, "Tốt", "Cần cẩn thận"), row("C", 1, " Tốt ", "Thiếu bài 2"), row("D", 2, "Khá", "")];
    expect(mergeCommentCells(rows)).toEqual([
      { rowSpan: 3, items: [own("B", "Cần cẩn thận"), own("C", "Thiếu bài 2"), { text: "Tốt" }] },
      null,
      null,
      { rowSpan: 1, items: [{ text: "Khá" }] },
    ]);
  });

  it("AC-117c: không ai có nhận xét riêng thì ô chung chỉ có nhận xét nhóm", () => {
    expect(mergeCommentCells([row("A", 1, "Tốt", ""), row("B", 1, "Tốt", " ")])).toEqual([{ rowSpan: 2, items: [{ text: "Tốt" }] }, null]);
  });

  it("AC-117c: nhóm chưa có nhận xét chung và học sinh chưa phân nhóm thì không gộp, mỗi em nhận xét riêng", () => {
    const rows = [row("A", 1, "", "Riêng A"), row("B", 1, " ", ""), row("C", null, "", "Riêng C"), row("D", null, "", "")];
    expect(mergeCommentCells(rows)).toEqual([
      { rowSpan: 1, items: [{ text: "Riêng A" }] },
      { rowSpan: 1, items: [] },
      { rowSpan: 1, items: [{ text: "Riêng C" }] },
      { rowSpan: 1, items: [] },
    ]);
  });

  it("AC-117c: chụp một đoạn thì ô chỉ nêu tên các em trong đoạn", () => {
    const rows = [row("A", 1, "Tốt", "Riêng A"), row("B", 1, "Tốt", "Riêng B"), row("C", 1, "Tốt", "Riêng C")];
    expect(mergeCommentCells(rows.slice(1))).toEqual([{ rowSpan: 2, items: [own("B", "Riêng B"), own("C", "Riêng C"), { text: "Tốt" }] }, null]);
  });

  it("xếp theo nhóm rồi theo điểm; học sinh có nhận xét riêng không bị đẩy xuống cuối nhóm", () => {
    const rows = [
      row("KhôngNhóm", null, "", "", 10),
      row("Nhóm2", 2, "Khá", "", 9),
      row("Chung8", 1, "Tốt", "", 8),
      row("Riêng", 1, "Tốt", "Có ý riêng", 10),
      row("Chung9", 1, "Tốt", "", 9),
    ];
    expect(orderReportRows(rows, true).map((r) => r.key)).toEqual(["Riêng", "Chung9", "Chung8", "Nhóm2", "KhôngNhóm"]);
    expect(mergeCommentCells(orderReportRows(rows, true)).map((c) => c?.rowSpan ?? 0)).toEqual([3, 0, 0, 1, 1]);
    expect(orderReportRows(rows, false).map((r) => r.key)).toEqual(["Chung8", "Riêng", "Chung9", "Nhóm2", "KhôngNhóm"]);
  });

  it("ngắt dòng: phần đầu dòng đã có chữ (tên in đậm) thì dòng thứ nhất ngắn lại", () => {
    // Mỗi ký tự rộng 1
    const ctx = { measureText: (t: string) => ({ width: t.length }) } as unknown as CanvasRenderingContext2D;
    expect(wrap(ctx, "aaa bbb ccc", 7)).toEqual(["aaa bbb", "ccc"]);
    expect(wrap(ctx, "aaa bbb ccc", 7, 4)).toEqual(["aaa", "bbb ccc"]);
    expect(wrap(ctx, "aaaaa bb", 7, 4)).toEqual(["", "aaaaa", "bb"]);
    expect(wrap(ctx, "abcdefghij", 7, 4)).toEqual(["", "abcdefg", "hij"]);
  });
});

describe("cột điểm của ảnh báo cáo", () => {
  const keys = (o: { showHomework: boolean; showAssessment: boolean }) => reportColumns(o).map((c) => c.key);
  const total = (o: { showHomework: boolean; showAssessment: boolean }) => reportColumns(o).reduce((s, c) => s + c.width, 0);

  it("ẩn cột điểm thì bỏ cột đó, nhận xét rộng ra, tổng chiều rộng giữ nguyên", () => {
    expect(keys({ showHomework: true, showAssessment: true })).toEqual(["order", "fullName", "attendance", "score", "assessment", "comment"]);
    expect(keys({ showHomework: false, showAssessment: true })).toEqual(["order", "fullName", "attendance", "assessment", "comment"]);
    expect(keys({ showHomework: true, showAssessment: false })).toEqual(["order", "fullName", "attendance", "score", "comment"]);
    expect(keys({ showHomework: false, showAssessment: false })).toEqual(["order", "fullName", "attendance", "comment"]);
    const both = reportColumns({ showHomework: true, showAssessment: true }).at(-1)!.width;
    const none = reportColumns({ showHomework: false, showAssessment: false }).at(-1)!.width;
    expect(none).toBeGreaterThan(both);
    expect(total({ showHomework: false, showAssessment: false })).toBe(total({ showHomework: true, showAssessment: true }));
  });
});
