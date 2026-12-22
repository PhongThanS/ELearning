import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { ToastProvider } from "../../components/common/Feedback";
import { payrollApi, timetableApi } from "../../services/api";
import { ApiError } from "../../services/apiClient";
import type { MyPayslip, Payslip, Timetable } from "../../types/api";
import { MyTeachingPage } from "./MyTeachingPage";

const payslip = (p: Partial<Payslip> = {}): Payslip => ({
  teacherId: "t1", userName: "gv", fullName: "GV", title: null, thcsShifts: 0, thptShifts: 22, substituteShifts: 2, tcShifts: 6, leaveDays: 1,
  mainRate: 200000, tcRate: 100000, thcsAmount: 0, thptAmount: 4800000, tcAmount: 600000, bonus: 400000, total: 5800000, note: null, baseSalary: 0, ...p,
});
const mine = (p: Partial<Payslip> = {}, rest: Partial<MyPayslip> = {}): MyPayslip => ({ year: 2026, month: 12, payslip: payslip(p), days: [], canEdit: false, ...rest });
const emptyWeek = (weekStart: string): Timetable => ({ weekStart, shifts: [{ code: "C1", label: "Ca 1", time: null }], slots: [], layout: { days: [1, 2], thcsRooms: [], thptRooms: [] } });

const setup = () =>
  render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <ToastProvider>
        <MyTeachingPage />
      </ToastProvider>
    </QueryClientProvider>,
  );
const row = async (name: string) => within((await screen.findByText(name, { selector: "td" })).closest("tr")!).getAllByRole("cell").map((c) => c.textContent);

describe("Lịch dạy & lương của tôi (AC-301, 302, 306, 308, 309)", () => {
  beforeEach(() => {
    vi.useFakeTimers({ now: new Date("2026-12-17T03:00:00Z"), toFake: ["Date"] });
    vi.spyOn(timetableApi, "mine").mockImplementation((w) => Promise.resolve(emptyWeek(w!)));
  });
  afterEach(() => {
    vi.useRealTimers();
    vi.restoreAllMocks();
  });

  it("đủ 6 khoản mục, tổng số ca gồm dạy thay và tăng cường, thực lĩnh đúng số API", async () => {
    vi.spyOn(payrollApi, "mine").mockResolvedValue(mine());
    setup();
    expect(await screen.findByRole("heading", { name: "PHIẾU LƯƠNG THÁNG 12/2026" })).toBeInTheDocument();
    expect(await row("Thưởng")).toEqual(["Thưởng", "", "", "+400.000 đ"]);
    expect(await row("Khấu trừ")).toEqual(["Khấu trừ", "", "", "0 đ"]);
    expect(await row("Ca chính khối THPT + dạy thay")).toEqual(["Ca chính khối THPT + dạy thay22 ca chính · 2 ca dạy thay", "24", "200.000 đ", "4.800.000 đ"]);
    expect(await row("Lương cứng")).toEqual(["Lương cứngTheo hợp đồng", "—", "—", "—"]);
    expect(await row("THỰC LĨNH")).toEqual(["THỰC LĨNH", "5.800.000 đ"]);
    expect(screen.getByText("Tổng số ca").nextElementSibling).toHaveTextContent("30");
    expect(screen.getByText("Tuần hiện tại")).toBeInTheDocument();
    expect(await screen.findByText("Tuần này chưa có lịch dạy.")).toBeInTheDocument();
    // Giáo viên không có bảng tự chấm công và ô ghi chú
    expect(screen.queryByText(/Bảng chấm công chi tiết/)).not.toBeInTheDocument();
    expect(screen.queryByLabelText("Ghi chú")).not.toBeInTheDocument();
  });

  it("thưởng âm nằm ở dòng Khấu trừ", async () => {
    vi.spyOn(payrollApi, "mine").mockResolvedValue(mine({ bonus: -100000, total: 5300000 }));
    setup();
    expect((await row("Khấu trừ"))[3]).toBe("−100.000 đ");
    expect((await row("Thưởng"))[3]).toBe("0 đ");
  });

  it("đổi tháng thì phiếu lương tải lại theo tháng đó", async () => {
    const api = vi.spyOn(payrollApi, "mine").mockImplementation((_y, m) => Promise.resolve(mine({ total: m * 1000000 })));
    setup();
    expect((await row("THỰC LĨNH"))[1]).toBe("12.000.000 đ");
    await userEvent.selectOptions(screen.getByLabelText("Tháng"), "11");
    expect(await screen.findByRole("heading", { name: "PHIẾU LƯƠNG THÁNG 11/2026" })).toBeInTheDocument();
    await waitFor(async () => expect((await row("THỰC LĨNH"))[1]).toBe("11.000.000 đ"));
    expect(api).toHaveBeenLastCalledWith(2026, 11);
  });

  it("trợ giảng có bảng tự chấm công và ghi chú nằm trên lịch dạy", async () => {
    vi.spyOn(payrollApi, "mine").mockResolvedValue(mine({ note: "Dạy thay ca Dung" }, { canEdit: true }));
    setup();
    const grid = await screen.findByText(/Bảng chấm công chi tiết tháng 12\/2026/);
    expect(screen.getByLabelText("Ghi chú")).toHaveValue("Dạy thay ca Dung");
    const schedule = screen.getByRole("heading", { name: "LỊCH DẠY" });
    expect(grid.compareDocumentPosition(schedule) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
  });

  it("không phải giáo viên / trợ giảng: báo chưa có bảng lương, vẫn thấy lịch dạy", async () => {
    vi.spyOn(payrollApi, "mine").mockRejectedValue(new ApiError(403, "FORBIDDEN", "Không có quyền", [], null));
    setup();
    expect(await screen.findByText(/chưa có vai trò Giáo viên \/ Trợ giảng/)).toBeInTheDocument();
    expect(screen.getByRole("heading", { name: "LỊCH DẠY" })).toBeInTheDocument();
    expect(await screen.findByText("Tuần này chưa có lịch dạy.")).toBeInTheDocument();
  });
});
