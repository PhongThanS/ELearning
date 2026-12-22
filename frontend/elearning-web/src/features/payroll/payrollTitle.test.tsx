import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter } from "react-router";
import { ToastProvider } from "../../components/common/Feedback";
import { payrollApi } from "../../services/api";
import type { PayrollTeacher, Payslip, TimesheetMonth } from "../../types/api";
import { AuthContext, type AuthContextValue } from "../auth/useAuth";
import { PayrollPage } from "./PayrollPage";

const teacher = (id: string, fullName: string, role: string): PayrollTeacher => ({
  id, userName: id, fullName, roles: [role], isActive: true, mainRate: 200000, tcRate: 100000, title: null, note: null, hasCustomRate: false, baseSalary: 0,
});
const teachers = [teacher("gv", "Nguyễn Văn Giáo", "TEACHER"), teacher("tg", "Trần Thị Trợ", "TEACHING_ASSISTANT")];
const payslip = (t: PayrollTeacher): Payslip => ({
  teacherId: t.id, userName: t.userName, fullName: t.fullName, title: t.title, thcsShifts: 0, thptShifts: 0, substituteShifts: 0, tcShifts: 0, leaveDays: 0,
  mainRate: 200000, tcRate: 100000, thcsAmount: 0, thptAmount: 0, tcAmount: 0, bonus: 0, total: 0, note: null, baseSalary: 0,
});

/** BUG 14a: giáo viên chưa đặt chức danh bị ghi "Trợ giảng", sửa đơn giá rồi Lưu ghi luôn chức danh sai vào dữ liệu. */
describe("chức danh chưa đặt lấy theo vai trò (AC-316)", () => {
  beforeEach(() => {
    vi.spyOn(payrollApi, "month").mockResolvedValue({ year: 2026, month: 12, days: [], teachers, cells: [], adjustments: [], defaults: { mainRate: 200000, tcRate: 100000 } } as TimesheetMonth);
    vi.spyOn(payrollApi, "summary").mockResolvedValue({ year: 2026, month: 12, rows: teachers.map(payslip), totalMainShifts: 0, totalTcShifts: 0, totalSubstituteShifts: 0, totalPayroll: 0 });
    render(
      <QueryClientProvider client={new QueryClient()}>
        <AuthContext.Provider value={{ hasPermission: () => true } as unknown as AuthContextValue}>
          <ToastProvider>
            <MemoryRouter>
              <PayrollPage />
            </MemoryRouter>
          </ToastProvider>
        </AuthContext.Provider>
      </QueryClientProvider>,
    );
  });
  afterEach(() => void vi.restoreAllMocks());

  it("bảng tổng hợp ghi đúng vai trò", async () => {
    expect((await screen.findByText("Nguyễn Văn Giáo")).nextElementSibling).toHaveTextContent(/^Giáo viên$/);
    expect(screen.getByText("Trần Thị Trợ").nextElementSibling).toHaveTextContent(/^Trợ giảng$/);
  });

  it("sửa đơn giá rồi Lưu không ghi chức danh", async () => {
    const save = vi.spyOn(payrollApi, "saveRate").mockResolvedValue(teachers[0]!);
    await userEvent.click(await screen.findByRole("button", { name: /Chỉnh sửa bảng hệ số/ }));
    expect(screen.getByLabelText("Chức danh Nguyễn Văn Giáo")).toHaveDisplayValue("Giáo viên (theo vai trò)");
    const rate = screen.getByLabelText("Lương ca chính Nguyễn Văn Giáo");
    await userEvent.clear(rate);
    await userEvent.type(rate, "250000");
    await userEvent.click(within(rate.closest("tr")!).getByRole("button", { name: "Lưu" }));
    expect(save).toHaveBeenCalledWith("gv", expect.objectContaining({ mainRate: 250000, title: null }));
  });
});
