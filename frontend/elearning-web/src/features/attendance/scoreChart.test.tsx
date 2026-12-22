import { render, screen } from "@testing-library/react";
import type { AttendanceStudentHistory } from "../../types/api";
import { ScoreChart } from "./MonthlyHistoryView";

/** Nhãn của điểm 10 từng nằm sát mép trên của SVG nên bị cắt mất nửa chữ. */
it("biểu đồ điểm: nhãn điểm 10 nằm trọn trong khung", () => {
  const items = [{ sessionDate: "2026-12-01", homeworkScore: 10 }] as AttendanceStudentHistory["items"];
  render(<ScoreChart history={{ items } as AttendanceStudentHistory} />);
  const label = screen.getAllByText("10").find((e) => e.getAttribute("font-weight") === "600")!;
  expect(Number(label.getAttribute("y"))).toBeGreaterThanOrEqual(Number(label.getAttribute("font-size")));
});
