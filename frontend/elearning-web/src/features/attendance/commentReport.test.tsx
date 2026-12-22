import { render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { ToastProvider } from "../../components/common/Feedback";
import type { AttendanceHistoryItem, AttendanceStudentHistory } from "../../types/api";
import { MonthlyCommentReportModal } from "./MonthlyCommentReport";
import { buildMonthlyCommentReport, formatUpdatedAt, reportPills } from "./commentReportData";

const item = (over: Partial<AttendanceHistoryItem>): AttendanceHistoryItem => ({
  sessionDate: "2026-12-01",
  topic: "Hàm số",
  status: "PRESENT",
  homeworkStatus: null,
  homeworkScore: null,
  assessmentScore: null,
  note: null,
  ...over,
});

const history: AttendanceStudentHistory = {
  studentId: "s1",
  userName: "hs001",
  fullName: "Nguyễn Văn An",
  parentName: null,
  parentPhone: null,
  classroomName: "2K10T1",
  year: 2026,
  month: 12,
  averageScore: null,
  classRank: null,
  rankedCount: 0,
  items: [
    item({ sessionDate: "2026-12-01", homeworkScore: 8.5, assessmentScore: 4.5 }),
    item({ sessionDate: "2026-12-10", status: "ONLINE", homeworkScore: 9, note: "Thiếu bài 2\nCần ôn phân số" }),
    item({ sessionDate: "2026-12-08", status: "LATE", homeworkScore: 7 }),
    // Buổi vắng còn sót điểm cũ: server không tính vào trung bình
    item({ sessionDate: "2026-12-15", status: "UNEXCUSED", homeworkScore: 1, assessmentScore: 1 }),
    item({ sessionDate: "2026-12-17", status: null }),
  ],
};

describe("buildMonthlyCommentReport", () => {
  const data = buildMonthlyCommentReport(history, { finalScore: 8.25 });

  it("chỉ gồm buổi đã điểm danh, buổi mới nhất ở trên", () => {
    expect(data.rows.map((r) => r.sessionDate)).toEqual(["2026-12-15", "2026-12-10", "2026-12-08", "2026-12-01"]);
  });

  it("đếm buổi và tính trung bình bỏ buổi vắng, làm tròn 2 số lẻ", () => {
    expect(data).toMatchObject({ sessions: 4, present: 3, absent: 1, homeworkAverage: 8.17, assessmentAverage: 4.5, finalScore: 8.25 });
  });

  it("dùng số của server khi được truyền vào, kể cả null", () => {
    const fromServer = buildMonthlyCommentReport(history, { finalScore: null, homeworkAverage: 8.2, assessmentAverage: null });
    expect(fromServer).toMatchObject({ homeworkAverage: 8.2, assessmentAverage: null });
    expect(reportPills(fromServer, "navy").map((p) => p.value)).toEqual(["4", "3", "1", "—", "8,2", "—"]);
  });

  it("ghi giờ cập nhật theo giờ Việt Nam", () => {
    expect(formatUpdatedAt(new Date("2026-12-17T17:05:00Z"))).toBe("00:05, 18/12/2026");
  });
});

describe("MonthlyCommentReportModal", () => {
  const setup = (withCapture: boolean) => {
    const onHide = vi.fn();
    render(
      <ToastProvider>
        <MonthlyCommentReportModal history={history} scores={{ finalScore: null }} tone="navy" withCapture={withCapture} onHide={onHide} />
      </ToastProvider>,
    );
    return onHide;
  };

  it("hiện tiêu đề, 6 cột và giữ xuống dòng của nhận xét", () => {
    setup(true);
    expect(screen.getByRole("heading", { name: "BÁO CÁO NHẬN XÉT HỌC TẬP THÁNG 12/2026" })).toBeInTheDocument();
    expect(screen.getAllByRole("columnheader").map((h) => h.textContent)).toEqual([
      "NGÀY", "TÊN BÀI", "ĐIỂM DANH", "ĐIỂM ĐGĐG", "ĐIỂM BTVN", "NHẬN XÉT",
    ]);
    const row = screen.getByText("10/12/2026").closest("tr")!;
    expect(within(row).getByText("Thứ Năm")).toBeInTheDocument();
    expect(row.querySelector(".note")!.textContent).toBe("Thiếu bài 2\nCần ôn phân số");
    expect(screen.getByRole("button", { name: "Chụp ảnh gửi Zalo" })).toBeEnabled();
  });

  it("đóng bằng nút và phím Esc; cổng học viên không có nút chụp", async () => {
    const onHide = setup(false);
    expect(screen.queryByRole("button", { name: "Chụp ảnh gửi Zalo" })).not.toBeInTheDocument();
    await userEvent.click(screen.getByRole("button", { name: "Đóng" }));
    await userEvent.keyboard("{Escape}");
    expect(onHide).toHaveBeenCalledTimes(2);
  });
});
