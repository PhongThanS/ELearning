import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { act, render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter } from "react-router";
import { ToastProvider } from "../../components/common/Feedback";
import { authApi, payrollApi, payrollLockApi, timetableApi } from "../../services/api";
import { apiClient, refreshSession, tokenStore } from "../../services/apiClient";
import { payrollLock } from "../../services/payrollLock";
import { userSession } from "../../services/userSession";
import type { AuthResponse, MyPayslip, PayrollTeacher, Payslip, Timetable, TimesheetMonth } from "../../types/api";
import { AuthProvider } from "../auth/AuthContext";
import { AuthContext, useAuth, type AuthContextValue } from "../auth/useAuth";
import { MyTeachingPage } from "./MyTeachingPage";
import { PayrollGate } from "./PayrollGate";
import { PayrollPage } from "./PayrollPage";

const teacher: PayrollTeacher = {
  id: "gv", userName: "gv", fullName: "Nguyễn Văn Giáo", roles: ["TEACHER"], isActive: true, mainRate: 200000, tcRate: 100000, title: null, note: null, hasCustomRate: false, baseSalary: 0,
};
const payslip: Payslip = {
  teacherId: "gv", userName: "gv", fullName: "Nguyễn Văn Giáo", title: null, thcsShifts: 0, thptShifts: 0, substituteShifts: 0, tcShifts: 0, leaveDays: 0,
  mainRate: 200000, tcRate: 100000, thcsAmount: 0, thptAmount: 0, tcAmount: 0, bonus: 0, total: 0, note: null, baseSalary: 0,
};
const days = ["2026-12-01", "2026-12-02", "2026-12-03"];

const show = (page: React.ReactNode) =>
  render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <AuthContext.Provider value={{ hasPermission: () => true } as unknown as AuthContextValue}>
        <ToastProvider>
          <MemoryRouter>{page}</MemoryRouter>
        </ToastProvider>
      </AuthContext.Provider>
    </QueryClientProvider>,
  );
/** Lâu hơn thời gian chờ tự lưu (700ms) để thấy được các lần tự gửi lại. */
const settle = () => act(() => new Promise((r) => setTimeout(r, 1200)));

/** C1: server báo lỗi lưu thì trang tự gửi lại liên tục (154 lần / giây) và thông báo lỗi phủ màn hình. */
describe.each([
  {
    name: "Chấm công & lương",
    spy: () => vi.spyOn(payrollApi, "saveCells"),
    cell: (n: number) => `Nguyễn Văn Giáo ngày ${n}`,
    sent: (n: number, value: string) => ({ teacherId: "gv", date: days[n - 1], sheet: "THCS", value }),
    open: async (): Promise<void> => {
      show(<PayrollPage />);
      await userEvent.click(await screen.findByRole("button", { name: /Khối THCS/ }));
    },
  },
  {
    name: "Lịch dạy & lương của tôi",
    spy: () => vi.spyOn(payrollApi, "saveMyCells"),
    cell: (n: number) => `Ca THCS ngày ${n}`,
    sent: (n: number, value: string) => ({ date: days[n - 1], sheet: "THCS", value }),
    open: async (): Promise<void> => void show(<MyTeachingPage />),
  },
])("$name: lỗi khi tự lưu ô chấm công (C1)", ({ spy, cell, sent, open }) => {
  beforeEach(() => {
    vi.useFakeTimers({ now: new Date("2026-12-17T03:00:00Z"), toFake: ["Date"] });
    vi.spyOn(payrollApi, "month").mockResolvedValue({ year: 2026, month: 12, days, teachers: [teacher], cells: [], adjustments: [], defaults: { mainRate: 200000, tcRate: 100000 } } as TimesheetMonth);
    vi.spyOn(payrollApi, "summary").mockResolvedValue({ year: 2026, month: 12, rows: [payslip], totalMainShifts: 0, totalTcShifts: 0, totalSubstituteShifts: 0, totalPayroll: 0 });
    vi.spyOn(payrollApi, "mine").mockResolvedValue({ year: 2026, month: 12, payslip, days: [], canEdit: true } as MyPayslip);
    vi.spyOn(timetableApi, "mine").mockImplementation((w) => Promise.resolve({ weekStart: w, shifts: [], slots: [], layout: { days: [1], thcsRooms: [], thptRooms: [] } } as unknown as Timetable));
  });
  afterEach(() => {
    vi.useRealTimers();
    vi.restoreAllMocks();
  });

  it("chỉ gửi một lần, báo một lần, giữ số vừa gõ và bấm Thử lại thì lưu được", async () => {
    const save = spy().mockRejectedValue(new Error("Mất kết nối"));
    await open();
    await userEvent.type(await screen.findByLabelText(cell(1)), "2");
    await userEvent.tab();
    await settle();
    expect(save).toHaveBeenCalledTimes(1);
    expect(screen.getAllByText("Mất kết nối")).toHaveLength(1);
    expect(screen.getByText("Lỗi lưu")).toBeInTheDocument();
    expect(screen.getByLabelText(cell(1))).toHaveValue("2");

    save.mockImplementation((_y: number, _m: number, cells: unknown[]) => Promise.resolve({ saved: cells.length, cells }) as never);
    await userEvent.click(screen.getByRole("button", { name: "Thử lại" }));
    expect(await screen.findByText("Đã lưu")).toBeInTheDocument();
    expect(save).toHaveBeenCalledTimes(2);
    expect(save).toHaveBeenLastCalledWith(2026, 12, [sent(1, "2")]);
    expect(screen.getByLabelText(cell(1))).toHaveValue("2");
  });

  it("sửa lại ô trong lúc lần lưu trước chưa xong rồi bị lỗi: gửi số mới, không gửi lại số cũ", async () => {
    let fail: (e: Error) => void = () => undefined;
    const save = spy().mockImplementationOnce(() => new Promise((_, reject) => (fail = reject)) as never);
    save.mockImplementation((_y: number, _m: number, cells: unknown[]) => Promise.resolve({ saved: cells.length, cells }) as never);
    await open();
    const input = await screen.findByLabelText(cell(1));
    await userEvent.type(input, "2");
    await userEvent.tab();
    await waitFor(() => expect(save).toHaveBeenCalledTimes(1), { timeout: 2000 });
    await userEvent.clear(input);
    await userEvent.type(input, "1");
    await userEvent.tab();
    await act(async () => fail(new Error("Mất kết nối")));
    await settle();
    expect(save).toHaveBeenCalledTimes(2);
    expect(save).toHaveBeenLastCalledWith(2026, 12, [sent(1, "1")]);
    expect(input).toHaveValue("1");
  });

  it("sửa lại ô trong lúc đang lưu: chờ lần trước xong mới gửi; lần trước lỗi thì không kẹt ở Lỗi lưu (BUG-01)", async () => {
    let fail: (e: Error) => void = () => undefined;
    const save = spy().mockImplementationOnce(() => new Promise((_, reject) => (fail = reject)) as never);
    save.mockImplementation((_y: number, _m: number, cells: unknown[]) => Promise.resolve({ saved: cells.length, cells }) as never);
    await open();
    const input = await screen.findByLabelText(cell(1));
    await userEvent.type(input, "2");
    await userEvent.tab();
    await waitFor(() => expect(save).toHaveBeenCalledTimes(1), { timeout: 2000 });
    await userEvent.clear(input);
    await userEvent.type(input, "1");
    await userEvent.tab();
    await settle();
    expect(save).toHaveBeenCalledTimes(1);
    expect(screen.getByText("Chờ lưu…")).toBeInTheDocument();
    await act(async () => fail(new Error("Mất kết nối")));
    expect(await screen.findByText("Đã lưu")).toBeInTheDocument();
    expect(save).toHaveBeenCalledTimes(2);
    expect(save).toHaveBeenLastCalledWith(2026, 12, [sent(1, "1")]);
    expect(screen.queryByText("Lỗi lưu")).not.toBeInTheDocument();
    expect(screen.queryByText("Mất kết nối")).not.toBeInTheDocument();
    expect(input).toHaveValue("1");
  });

  it("một ô lưu lỗi khi ô khác đang chờ: lần gửi sau gồm cả hai ô, không ô nào bị bỏ sót", async () => {
    let fail: (e: Error) => void = () => undefined;
    const save = spy().mockImplementationOnce(() => new Promise((_, reject) => (fail = reject)) as never);
    save.mockImplementation((_y: number, _m: number, cells: unknown[]) => Promise.resolve({ saved: cells.length, cells }) as never);
    await open();
    await userEvent.type(await screen.findByLabelText(cell(1)), "2");
    await userEvent.tab();
    await waitFor(() => expect(save).toHaveBeenCalledTimes(1), { timeout: 2000 });
    await userEvent.type(screen.getByLabelText(cell(3)), "1");
    await userEvent.tab();
    await settle();
    await act(async () => fail(new Error("Mất kết nối")));
    expect(await screen.findByText("Đã lưu")).toBeInTheDocument();
    expect(save).toHaveBeenCalledTimes(2);
    expect(save.mock.lastCall![2]).toHaveLength(2);
    expect(save.mock.lastCall![2]).toEqual(expect.arrayContaining([sent(1, "2"), sent(3, "1")]));
  });

  /** QA-1: hai lần lưu cùng ô chạy song song, xong ngược thứ tự thì server giữ số cũ mà trang báo "Đã lưu" với số mới. */
  it("lần lưu đầu chậm: số server giữ sau cùng đúng bằng số trên màn hình", async () => {
    const server: Record<string, string> = {};
    type Sent = { date: string; value: string };
    const write = (cells: Sent[]) => {
      cells.forEach((c) => (server[c.date] = c.value));
      return { saved: cells.length, cells };
    };
    let finish: () => void = () => undefined;
    const save = spy().mockImplementationOnce(((_y: number, _m: number, cells: Sent[]) => new Promise((resolve) => (finish = () => resolve(write(cells))))) as never);
    save.mockImplementation(((_y: number, _m: number, cells: Sent[]) => Promise.resolve(write(cells))) as never);
    await open();
    const input = await screen.findByLabelText(cell(1));
    await userEvent.type(input, "2");
    await userEvent.tab();
    await waitFor(() => expect(save).toHaveBeenCalledTimes(1), { timeout: 2000 });
    await userEvent.clear(input);
    await userEvent.type(input, "1");
    await userEvent.tab();
    await settle();
    await act(async () => finish());
    await waitFor(() => expect(save).toHaveBeenCalledTimes(2));
    expect(await screen.findByText("Đã lưu")).toBeInTheDocument();
    expect(input).toHaveValue("1");
    expect(server["2026-12-01"]).toBe("1");
  });

  /** QA-1 vòng 2: mỗi lần gõ khi đang lưu lại xếp thêm một lượt, máy chủ lỗi thì gửi lại chừng ấy lần. */
  it.each([
    { name: "sửa cùng một ô", cells: [1, 1, 1], last: () => [sent(1, "3")] },
    { name: "sửa ba ô khác nhau", cells: [1, 2, 3], last: () => [sent(2, "2"), sent(3, "3"), sent(1, "1")] },
  ])("gõ nhiều lần khi lần đầu chưa xong rồi máy chủ lỗi ($name): chỉ gửi thêm một lần, báo một lần", async ({ cells, last }) => {
    let fail: (e: Error) => void = () => undefined;
    const save = spy().mockImplementationOnce(() => new Promise((_, reject) => (fail = reject)) as never);
    save.mockRejectedValue(new Error("Mất kết nối"));
    await open();
    await screen.findByLabelText(cell(1));
    for (const [i, n] of cells.entries()) {
      await userEvent.clear(screen.getByLabelText(cell(n)));
      await userEvent.type(screen.getByLabelText(cell(n)), String(i + 1));
      await userEvent.tab();
      await settle();
    }
    expect(save).toHaveBeenCalledTimes(1);
    await act(async () => fail(new Error("Mất kết nối")));
    await settle();
    expect(save).toHaveBeenCalledTimes(2);
    expect(save).toHaveBeenLastCalledWith(2026, 12, last());
    expect(screen.getAllByText("Mất kết nối")).toHaveLength(1);
    expect(screen.getByText("Lỗi lưu")).toBeInTheDocument();
  }, 10_000);
});

describe("Chấm công & lương: rời bảng khi lần lưu trước chưa xong", () => {
  type Sent = { date: string; value: string };
  let unlock: string;
  let unlocks = 0;
  let tokens: (string | null)[];
  let finish: () => void;
  let save: ReturnType<typeof vi.spyOn>;

  beforeEach(async () => {
    vi.useFakeTimers({ now: new Date("2026-12-17T03:00:00Z"), toFake: ["Date"] });
    vi.spyOn(payrollApi, "month").mockResolvedValue({ year: 2026, month: 12, days, teachers: [teacher], cells: [], adjustments: [], defaults: { mainRate: 200000, tcRate: 100000 } } as TimesheetMonth);
    vi.spyOn(payrollApi, "summary").mockResolvedValue({ year: 2026, month: 12, rows: [payslip], totalMainShifts: 0, totalTcShifts: 0, totalSubstituteShifts: 0, totalPayroll: 0 });
    vi.spyOn(payrollLockApi, "status").mockResolvedValue({ hasPassword: true } as never);
    tokens = [];
    save = vi.spyOn(payrollApi, "saveCells").mockImplementation(((_y: number, _m: number, cells: Sent[]) => {
      tokens.push(payrollLock.token());
      const result = { saved: cells.length, cells };
      return tokens.length === 1 ? new Promise((resolve) => (finish = () => resolve(result))) : Promise.resolve(result);
    }) as never);
    // Mỗi lần mở khóa server cấp một token khác
    unlock = `token-${++unlocks}`;
    payrollLock.set(unlock);
  });
  afterEach(() => {
    payrollLock.set(null);
    vi.useRealTimers();
    vi.restoreAllMocks();
  });

  const editTwice = async () => {
    await userEvent.click(await screen.findByRole("button", { name: /Khối THCS/ }));
    const input = await screen.findByLabelText("Nguyễn Văn Giáo ngày 1");
    await userEvent.type(input, "2");
    await userEvent.tab();
    await waitFor(() => expect(save).toHaveBeenCalledTimes(1), { timeout: 2000 });
    await userEvent.clear(input);
    await userEvent.type(input, "1");
    await userEvent.tab();
  };

  it("đổi tab: bảng khác cũng phải chờ, số mới gửi sau số cũ", async () => {
    show(<PayrollPage />);
    await editTwice();
    await userEvent.click(screen.getByRole("button", { name: /Khối THPT/ }));
    await userEvent.type(await screen.findByLabelText("Nguyễn Văn Giáo ngày 1"), "3");
    await userEvent.tab();
    await settle();
    expect(save).toHaveBeenCalledTimes(1);
    await act(async () => finish());
    await waitFor(() => expect(save).toHaveBeenCalledTimes(3));
    expect(save.mock.calls.map((c: unknown[]) => (c[2] as { sheet: string; value: string }[]).map((x) => `${x.sheet}=${x.value}`))).toEqual([["THCS=2"], ["THCS=1"], ["THPT=3"]]);
  });

  it("rời trang: giữ mật khẩu cấp 2 tới khi số cuối gửi xong rồi mới khóa", async () => {
    const view = show(<PayrollGate><PayrollPage /></PayrollGate>);
    await editTwice();
    view.unmount();
    await settle();
    expect(payrollLock.isUnlocked()).toBe(true);
    await act(async () => finish());
    await waitFor(() => expect(payrollLock.isUnlocked()).toBe(false));
    expect(save).toHaveBeenCalledTimes(2);
    expect(tokens).toEqual([unlock, unlock]);
  });

  /** QA-1 vòng 2: nút khóa bỏ token sau đúng 1 giây nên số gõ sau bị máy chủ từ chối. */
  it("bấm nút khóa khi đang lưu chậm: số cuối vẫn gửi được rồi mới khóa", async () => {
    show(<PayrollGate><PayrollPage /></PayrollGate>);
    await editTwice();
    await userEvent.click(screen.getByRole("button", { name: "Khóa lại" }));
    await settle();
    expect(payrollLock.isUnlocked()).toBe(true);
    await act(async () => finish());
    await waitFor(() => expect(payrollLock.isUnlocked()).toBe(false));
    expect(save).toHaveBeenCalledTimes(2);
    expect(tokens).toEqual([unlock, unlock]);
  });

  it("bấm nút khóa rồi rời trang, vào lại ngay: vẫn khóa", async () => {
    const view = show(<PayrollGate><p>Bảng lương</p></PayrollGate>);
    await userEvent.click(screen.getByRole("button", { name: "Khóa lại" }));
    view.unmount();
    show(<PayrollGate><p>Bảng lương</p></PayrollGate>);
    await settle();
    expect(payrollLock.isUnlocked()).toBe(false);
  });
});

/** QA-1 vòng 2: hàng chờ sống qua đăng xuất nên số của người trước được gửi bằng phiên của người sau. */
describe("Lịch dạy & lương của tôi: đổi người khi lần lưu trước chưa xong", () => {
  const session = (id: string, token = id) =>
    ({ accessToken: token, expiresAt: "2026-12-17T04:00:00Z", user: { id, userName: id, email: "", fullName: id, roles: ["TEACHING_ASSISTANT"], permissions: [], mustChangePassword: false } }) as AuthResponse;
  function App() {
    const { user, login, logout } = useAuth();
    return user ? (
      <>
        <button onClick={() => void logout()}>Đăng xuất {user.id}</button>
        <MyTeachingPage />
      </>
    ) : (
      <button onClick={() => void login("B", "x", false)}>Đăng nhập B</button>
    );
  }
  let tokens: (string | null)[];
  let finish: () => void;
  let refresh: ReturnType<typeof vi.spyOn>;

  beforeEach(async () => {
    vi.useFakeTimers({ now: new Date("2026-12-17T03:00:00Z"), toFake: ["Date"] });
    vi.spyOn(payrollApi, "mine").mockResolvedValue({ year: 2026, month: 12, payslip, days: [], canEdit: true } as MyPayslip);
    vi.spyOn(timetableApi, "mine").mockImplementation((w) => Promise.resolve({ weekStart: w, shifts: [], slots: [], layout: { days: [1], thcsRooms: [], thptRooms: [] } } as unknown as Timetable));
    vi.spyOn(authApi, "login").mockResolvedValue(session("B"));
    vi.spyOn(authApi, "logout").mockResolvedValue(undefined);
    refresh = vi.spyOn(apiClient, "post").mockResolvedValue({ data: { data: session("A") } });
    tokens = [];
    vi.spyOn(payrollApi, "saveMyCells").mockImplementation(((_y: number, _m: number, cells: unknown[]) => {
      tokens.push(tokenStore.get());
      const result = { saved: cells.length, cells };
      return tokens.length === 1 ? new Promise((resolve) => (finish = () => resolve(result))) : Promise.resolve(result);
    }) as never);
    render(
      <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
        <AuthProvider>
          <ToastProvider>
            <MemoryRouter>
              <App />
            </MemoryRouter>
          </ToastProvider>
        </AuthProvider>
      </QueryClientProvider>,
    );
    await edit("2");
    await waitFor(() => expect(tokens).toEqual(["A"]), { timeout: 2000 });
    await edit("1");
  });
  afterEach(() => {
    userSession.setUser(null);
    tokenStore.set(null);
    vi.useRealTimers();
    vi.restoreAllMocks();
  });
  const edit = async (value: string) => {
    const input = await screen.findByLabelText("Ca THCS ngày 1");
    await userEvent.clear(input);
    await userEvent.type(input, value);
    await userEvent.tab();
  };

  it.each([
    { name: "số đã vào hàng chờ", wait: true },
    { name: "số vừa gõ, chưa tới lúc tự lưu", wait: false },
  ])("đăng xuất, người khác đăng nhập ($name): bỏ số đang chờ, người sau vẫn lưu được số của mình", async ({ wait }) => {
    if (wait) await settle();
    payrollLock.set("mat-khau-cap-2-cua-A");
    await userEvent.click(screen.getByRole("button", { name: "Đăng xuất A" }));
    expect(payrollLock.isUnlocked()).toBe(false);
    await userEvent.click(await screen.findByRole("button", { name: "Đăng nhập B" }));
    expect(await screen.findByLabelText("Ca THCS ngày 1")).toHaveValue("");
    await act(async () => finish());
    await settle();
    expect(tokens).toEqual(["A"]);

    await edit("3");
    await waitFor(() => expect(tokens).toEqual(["A", "B"]), { timeout: 2000 });
    expect(payrollApi.saveMyCells).toHaveBeenLastCalledWith(2026, 12, [{ date: days[0], sheet: "THCS", value: "3" }]);
  });

  it("làm mới token của cùng một người: số đang chờ vẫn được gửi", async () => {
    refresh.mockResolvedValue({ data: { data: session("A", "A-moi") } });
    await act(async () => void (await refreshSession()));
    await settle();
    await act(async () => finish());
    await waitFor(() => expect(tokens).toEqual(["A", "A-moi"]));
  });

  it("làm mới token nhận về phiên của người khác (đổi người ở tab khác): bỏ số đang chờ", async () => {
    await settle();
    refresh.mockResolvedValue({ data: { data: session("B") } });
    await act(async () => void (await refreshSession()));
    await act(async () => finish());
    await settle();
    expect(tokens).toEqual(["A"]);
  });
});

/** BUG-04: rời bảng khi chưa lưu xong rồi quay lại thì ô hiện số cũ và không tự cập nhật. */
describe.each([
  {
    name: "Chấm công & lương",
    cell: "Nguyễn Văn Giáo ngày 1",
    open: async (): Promise<void> => {
      show(<PayrollPage />);
      await userEvent.click(await screen.findByRole("button", { name: /Khối THCS/ }));
    },
  },
  { name: "Lịch dạy & lương của tôi", cell: "Ca THCS ngày 1", open: async (): Promise<void> => void show(<MyTeachingPage />) },
])("$name: rời bảng rồi quay lại (BUG-04)", ({ cell, open }) => {
  type Sent = { date: string; value: string };
  /** Số server đang giữ ở ngày 1 tháng 12. */
  let server: string;
  /** Lần lưu đang chờ trả lời: gọi để thành công, hoặc báo lỗi. */
  let reply: { ok: () => void; fail: () => void };

  beforeEach(async () => {
    vi.useFakeTimers({ now: new Date("2026-12-17T03:00:00Z"), toFake: ["Date"] });
    server = "2";
    const save = (_y: number, _m: number, cells: Sent[]) =>
      new Promise((resolve, reject) => {
        reply = {
          ok: () => {
            server = cells[0]!.value;
            resolve({ saved: cells.length, cells });
          },
          fail: () => reject(new Error("Mất kết nối")),
        };
      });
    vi.spyOn(payrollApi, "saveCells").mockImplementation(save as never);
    vi.spyOn(payrollApi, "saveMyCells").mockImplementation(save as never);
    vi.spyOn(payrollApi, "month").mockImplementation((year, month) =>
      Promise.resolve({ year, month, days: month === 12 ? days : ["2026-11-01"], teachers: [teacher], cells: month === 12 && server ? [{ teacherId: "gv", date: days[0], sheet: "THCS", value: server }] : [], adjustments: [], defaults: { mainRate: 200000, tcRate: 100000 } } as TimesheetMonth),
    );
    vi.spyOn(payrollApi, "summary").mockImplementation((year, month) => Promise.resolve({ year, month, rows: [payslip], totalMainShifts: 0, totalTcShifts: 0, totalSubstituteShifts: 0, totalPayroll: 0 }));
    vi.spyOn(payrollApi, "mine").mockImplementation((year, month) => Promise.resolve({ year, month, payslip, days: month === 12 && server ? [{ date: days[0], thcs: server, thpt: null, tc: null }] : [], canEdit: true } as MyPayslip));
    vi.spyOn(timetableApi, "mine").mockImplementation((w) => Promise.resolve({ weekStart: w, shifts: [], slots: [], layout: { days: [1], thcsRooms: [], thptRooms: [] } } as unknown as Timetable));
    await open();
    // Sửa 2 thành 1 rồi đổi tháng ngay, chưa tới lúc tự lưu
    const input = await screen.findByLabelText(cell);
    expect(input).toHaveValue("2");
    await userEvent.clear(input);
    await userEvent.type(input, "1");
    await userEvent.tab();
    await goToMonth("11");
    await waitFor(() => expect(screen.getByLabelText(cell)).toHaveValue(""));
  });
  afterEach(() => {
    vi.useRealTimers();
    vi.restoreAllMocks();
  });
  const goToMonth = (month: string) => userEvent.selectOptions(screen.getByLabelText("Tháng", { exact: true }), month);

  it("quay lại sau khi đã lưu xong: hiện số mới", async () => {
    await act(async () => reply.ok());
    await settle();
    await goToMonth("12");
    expect(await screen.findByLabelText(cell)).toHaveValue("1");
    await settle();
    expect(screen.getByLabelText(cell)).toHaveValue("1");
  });

  it("quay lại khi chưa lưu xong: hiện ngay số vừa gõ, lưu xong vẫn đúng", async () => {
    await goToMonth("12");
    expect(await screen.findByLabelText(cell)).toHaveValue("1");
    await act(async () => reply.ok());
    await settle();
    expect(server).toBe("1");
    expect(screen.getByLabelText(cell)).toHaveValue("1");
  });

  it("quay lại khi chưa lưu xong rồi lần lưu lỗi: báo lỗi và hiện số server đang giữ", async () => {
    await goToMonth("12");
    expect(await screen.findByLabelText(cell)).toHaveValue("1");
    await act(async () => reply.fail());
    await waitFor(() => expect(screen.getByLabelText(cell)).toHaveValue("2"));
    expect(screen.getAllByText("Mất kết nối")).toHaveLength(1);
  });

  it("quay lại, sửa thành đúng số cũ khi chưa lưu xong: vẫn gửi", async () => {
    await goToMonth("12");
    const input = await screen.findByLabelText(cell);
    await userEvent.clear(input);
    await userEvent.type(input, "2");
    await userEvent.tab();
    await act(async () => reply.ok());
    await waitFor(() => expect(server).toBe("1"));
    await settle();
    await act(async () => reply.ok());
    await settle();
    expect(server).toBe("2");
    expect(input).toHaveValue("2");
  });
});
