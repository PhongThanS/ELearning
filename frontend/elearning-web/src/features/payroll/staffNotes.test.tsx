import { render, screen } from "@testing-library/react";
import type { PayrollTeacher, TimesheetMonth } from "../../types/api";
import { StaffNotes } from "./StaffNotes";

const teachers = [
  { id: "t1", fullName: "Nguyễn Văn An" },
  { id: "t2", fullName: "Trần Thị Bình" },
] as unknown as PayrollTeacher[];

const month = {
  year: 2026,
  month: 12,
  teachers,
  adjustments: [
    { teacherId: "t1", substituteShifts: 0, bonus: 0, note: "7/12 làm thay ca lớp 10T3" },
    { teacherId: "t2", substituteShifts: 1, bonus: 0, note: null },
  ],
} as unknown as TimesheetMonth;

describe("StaffNotes", () => {
  it("chỉ liệt kê người có ghi chú", () => {
    render(<StaffNotes month={month} teachers={teachers} />);

    expect(screen.getByText("7/12 làm thay ca lớp 10T3")).toBeInTheDocument();
    expect(screen.getByText("Nguyễn Văn An")).toBeInTheDocument();
    expect(screen.queryByText("Trần Thị Bình")).not.toBeInTheDocument();
  });

  it("báo khi chưa có ghi chú", () => {
    render(<StaffNotes month={{ ...month, adjustments: [] }} teachers={teachers} />);

    expect(screen.getByText("Chưa có ghi chú nào.")).toBeInTheDocument();
  });
});
