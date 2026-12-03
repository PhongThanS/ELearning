import { describe, expect, it } from "vitest";
import { attendanceReportSubtitle, buildAttendanceReport, type AttendanceReportStudent } from "./attendanceReport";

const students: AttendanceReportStudent[] = [
  { order: 1, fullName: "An", status: "UNEXCUSED" },
  { order: 2, fullName: "Bình", status: null },
  { order: 3, fullName: "Châu", status: "LATE" },
  { order: 4, fullName: "Dũng", status: "PRESENT" },
  { order: 5, fullName: "Hà", status: "ONLINE" },
];

describe("báo cáo điểm danh đầu giờ", () => {
  it("xếp Đúng giờ → Online → Đi muộn → Vắng → Chưa điểm danh, chia đều 2 bảng (bảng trái nhiều hơn khi lẻ)", () => {
    const data = buildAttendanceReport(students, { sortByStatus: true, onlyRecorded: false });
    expect(data.rows.map((r) => r.fullName)).toEqual(["Dũng", "Hà", "Châu", "An", "Bình"]);
    expect(data.rows.map((r) => r.order)).toEqual([1, 2, 3, 4, 5]);
    expect(data.right[0]!.order).toBe(4);
    expect(data.left.map((r) => r.fullName)).toEqual(["Dũng", "Hà", "Châu"]);
    expect(data.right.map((r) => r.fullName)).toEqual(["An", "Bình"]);
  });

  it("đếm theo cả lớp: tham gia = đúng giờ + đi muộn + online; lọc chỉ học sinh đã điểm danh", () => {
    const data = buildAttendanceReport(students, { sortByStatus: false, onlyRecorded: true });
    expect(data.rows.map((r) => r.fullName)).toEqual(["An", "Châu", "Dũng", "Hà"]);
    expect(data.rows.map((r) => r.order)).toEqual([1, 2, 3, 4]);
    expect(data.counts).toEqual({ PRESENT: 1, LATE: 1, ONLINE: 1, EXCUSED: 0, UNEXCUSED: 1 });
    expect(data.attended).toBe(3);
    expect(data.total).toBe(5);
    expect(data.recorded).toBe(4);
    expect(attendanceReportSubtitle({ className: "10A1", dateLabel: "Thứ Ba, 01/12/2026", time: "07:45", footerNote: "" }, data, true)).toBe(
      "Thứ Ba, 01/12/2026 • Cập nhật lúc 07:45 • Tham gia: 3/5 HS (Hiển thị 4 HS đã điểm danh)",
    );
  });
});
