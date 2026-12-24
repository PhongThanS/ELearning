import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { ToastProvider } from "../../components/common/Feedback";
import { accountingApi } from "../../services/api";
import type { AccountingOverview, TuitionHistory, TuitionMonth, TuitionPaymentInput } from "../../types/api";
import { AccountingPage } from "./AccountingPage";
import { contentWithClass, defaultEntryDate, isPastMonth, isValidPhone } from "./accountingLogic";

const levels = { level1: 1600000, level2: 1300000, level3: 1100000 };
const overview = (year: number, month: number): AccountingOverview => ({
  year, month, levels,
  summary: { due: 1600000, collected: 0, outstanding: 1600000, expense: 850000, ledgerIncome: 0, studentCount: 1, debtorCount: 1 },
  classes: [{ code: "2K10T1", name: "Toán 10T1", studentCount: 1, paidCount: 0, due: 1600000, collected: 0 }],
  students: [{ id: "s1", fullName: "Nguyễn Văn An", userName: "an", classCodes: ["2K10T1"], discountLevel: 1, fee: 1600000, feeOverridden: false, isPaid: false, owedMonths: [12], note: null, paidDate: null, method: null, paymentNote: null }],
  ledger: [],
});
const month = (m: number, patch: Partial<TuitionMonth> = {}): TuitionMonth => ({ year: 2026, month: m, fee: 1600000, feeOverride: null, isPaid: false, paidDate: null, method: null, note: null, ...patch });
const history = (discountLevel: number): TuitionHistory => ({
  studentId: "s1", fullName: "Nguyễn Văn An", userName: "an", classCodes: ["2K10T1"], discountLevel, note: null, parentName: null, parentPhone: null, levels,
  months: [month(10, { isPaid: true, paidDate: "2026-10-05", method: "Tiền mặt" }), month(11), month(12)],
});

function setup(now = "2026-12-17T03:00:00Z", student: Partial<AccountingOverview["students"][number]> = {}) {
  vi.useFakeTimers({ now: new Date(now), toFake: ["Date"] });
  vi.spyOn(accountingApi, "overview").mockImplementation((y, m) => {
    const o = overview(y, m);
    return Promise.resolve({ ...o, students: o.students.map((s) => ({ ...s, ...student })) });
  });
  if (!vi.isMockFunction(accountingApi.history)) {
    const patch = { isPaid: student.isPaid ?? false, paidDate: student.paidDate ?? null, method: student.method ?? null, note: student.paymentNote ?? null };
    const h = history(1);
    vi.spyOn(accountingApi, "history").mockResolvedValue({ ...h, months: h.months.map((x) => (x.month === 12 ? { ...x, ...patch } : x)) });
  }
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  render(
    <QueryClientProvider client={client}>
      <ToastProvider>
        <AccountingPage />
      </ToastProvider>
    </QueryClientProvider>,
  );
  return client;
}

afterEach(() => {
  vi.useRealTimers();
  vi.restoreAllMocks();
});

describe("ngày mặc định của phiếu thu – chi theo giờ Việt Nam", () => {
  const dec = { year: 2026, month: 12 };
  it.each([
    ["00:00 ngày 22", "2026-12-21T17:00:00Z", dec, "2026-12-22"],
    ["06:59 ngày 22 (UTC còn ngày 21)", "2026-12-21T23:59:00Z", dec, "2026-12-22"],
    ["07:00 ngày 22", "2026-12-22T00:00:00Z", dec, "2026-12-22"],
    ["01:00 ngày 1/12, xem tháng 12", "2026-11-30T18:00:00Z", dec, "2026-12-01"],
    ["01:00 ngày 1/12, xem tháng 11 (UTC còn 30/11)", "2026-11-30T18:00:00Z", { year: 2026, month: 11 }, "2026-11-01"],
    ["xem tháng khác", "2026-12-17T03:00:00Z", { year: 2026, month: 9 }, "2026-09-01"],
  ])("%s", (_name, now, ym, expected) => expect(defaultEntryDate(ym, new Date(now))).toBe(expected));

  it("mở trang lúc 02:00 sáng ngày 1/1: đúng tháng mới và ngày mới", async () => {
    setup("2026-12-31T19:00:00Z");
    expect(await screen.findByRole("heading", { name: "KẾ TOÁN THÁNG 1/2027" })).toBeInTheDocument();
    await userEvent.click(screen.getByRole("button", { name: /Thêm phiếu thu \/ chi/ }));
    expect(await screen.findByLabelText("Ngày")).toHaveValue("2027-01-01");
  });

  it("mở phiếu lúc 02:00 sáng ngày 22 không bị lùi về ngày 21", async () => {
    setup("2026-12-21T19:00:00Z");
    await userEvent.click(await screen.findByRole("button", { name: /Thêm phiếu thu \/ chi/ }));
    expect(await screen.findByLabelText("Ngày")).toHaveValue("2026-12-22");
  });

  it("tháng đã qua tính theo giờ Việt Nam", () => {
    const now = new Date("2026-11-30T18:00:00Z");
    expect(isPastMonth({ year: 2026, month: 11 }, now)).toBe(true);
    expect(isPastMonth({ year: 2026, month: 12 }, now)).toBe(false);
  });
});

describe("lớp trên phiếu thu (AC-304)", () => {
  it("chỉ ghép khi nội dung chưa có đúng mã lớp", () => {
    expect(contentWithClass(" Thu học phí tháng 12 ", "2K10T1")).toBe("Thu học phí tháng 12 — lớp 2K10T1");
    expect(contentWithClass("Thu lớp 2k10t1.", "2K10T1")).toBe("Thu lớp 2k10t1.");
    expect(contentWithClass("Thu lớp 2K10T12", "2K10T1")).toBe("Thu lớp 2K10T12 — lớp 2K10T1");
    expect(contentWithClass("Thu học phí", "")).toBe("Thu học phí");
    expect(contentWithClass("  ", "2K10T1")).toBe("");
  });

  const open = async (content: string) => {
    setup();
    await screen.findByText("2K10T1");
    await userEvent.click(screen.getByRole("button", { name: /Thêm phiếu thu \/ chi/ }));
    await userEvent.click(await screen.findByLabelText("Nội dung"));
    await userEvent.paste(content);
    await userEvent.type(screen.getByLabelText("Số tiền (đ)"), "1200000");
  };

  it("chọn lớp thì lưu kèm tên lớp vào Nội dung", async () => {
    const create = vi.spyOn(accountingApi, "createLedger").mockResolvedValue({ id: "l", date: "2026-12-17", kind: "INCOME", content: "", amount: 1, createdByName: null });
    await open("Thu học phí tháng 12");
    await userEvent.selectOptions(screen.getByLabelText("Lớp (nếu là học phí)"), "2K10T1");
    await userEvent.click(screen.getByRole("button", { name: "Lưu phiếu" }));
    expect(create).toHaveBeenCalledWith({ date: "2026-12-17", kind: "INCOME", content: "Thu học phí tháng 12 — lớp 2K10T1", amount: 1200000 });
  });

  it("phiếu chi không có ô lớp và không ghép lớp đã chọn trước đó", async () => {
    const create = vi.spyOn(accountingApi, "createLedger").mockResolvedValue({ id: "l", date: "2026-12-17", kind: "EXPENSE", content: "", amount: 1, createdByName: null });
    await open("Mua giấy");
    await userEvent.selectOptions(screen.getByLabelText("Lớp (nếu là học phí)"), "2K10T1");
    await userEvent.selectOptions(screen.getByLabelText("Loại"), "Phiếu chi");
    expect(screen.queryByLabelText("Lớp (nếu là học phí)")).not.toBeInTheDocument();
    await userEvent.click(screen.getByRole("button", { name: "Lưu phiếu" }));
    expect(create).toHaveBeenCalledWith(expect.objectContaining({ kind: "EXPENSE", content: "Mua giấy" }));
  });

  it("quá 300 ký tự sau khi ghép lớp thì báo và không lưu được", async () => {
    await open("a".repeat(295));
    expect(screen.getByRole("button", { name: "Lưu phiếu" })).toBeEnabled();
    await userEvent.selectOptions(screen.getByLabelText("Lớp (nếu là học phí)"), "2K10T1");
    expect(screen.getByText(/tối đa 300/)).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Lưu phiếu" })).toBeDisabled();
  });
});

describe("trang Kế toán", () => {
  it("đổi tháng, xuất Excel đúng tháng đang chọn; Tổng chi không gồm lương (AC-303, 305, 317)", async () => {
    const exportFile = vi.spyOn(accountingApi, "export").mockResolvedValue(undefined);
    setup();
    expect(await screen.findByText("Tổng chi (sổ thu – chi)")).toBeInTheDocument();
    expect(screen.queryByText(/gồm lương/)).not.toBeInTheDocument();
    expect(screen.getByRole("group", { name: "Chọn tháng" })).toHaveClass("kt-month");
    await userEvent.selectOptions(screen.getByLabelText("Tháng"), "11");
    expect(screen.getByRole("heading", { name: "KẾ TOÁN THÁNG 11/2026" })).toBeInTheDocument();
    await waitFor(() => expect(accountingApi.overview).toHaveBeenLastCalledWith(2026, 11));
    await userEvent.click(screen.getByRole("button", { name: "Xuất Excel" }));
    expect(exportFile).toHaveBeenCalledWith(2026, 11);
  });

  it("thông báo có số tiền khi sửa mức CK và học phí (AC-320)", async () => {
    const saveLevels = vi.spyOn(accountingApi, "saveLevels").mockResolvedValue(levels);
    vi.spyOn(accountingApi, "updatePayment").mockResolvedValue(history(1));
    setup();
    await userEvent.click(await screen.findByRole("button", { name: "Học viên (1)" }));
    const level = screen.getByLabelText("Học phí mức 2");
    await userEvent.clear(level);
    await userEvent.type(level, "1350000{Enter}");
    expect(await screen.findByText("Đã cập nhật mức 2 = 1.350.000 đ")).toBeInTheDocument();
    expect(saveLevels).toHaveBeenCalledWith({ ...levels, level2: 1350000 });
    const fee = screen.getByLabelText("Học phí của Nguyễn Văn An");
    await userEvent.clear(fee);
    await userEvent.type(fee, "1200000{Enter}");
    expect(await screen.findByText("Đã sửa học phí tháng 12 — 1.200.000 đ")).toBeInTheDocument();
  });

  /** BUG-A05: API ghi đè cả bản ghi của tháng, bảng Học viên từng gửi null nên mất ngày thu, hình thức và ghi chú. */
  it.each([
    ["sửa học phí", { isPaid: true, feeOverride: 1200000 }],
    ["đổi sang Chưa thu", { isPaid: false, feeOverride: null }],
  ])("%s ở bảng Học viên giữ ngày thu, hình thức, ghi chú của tháng", async (action, change) => {
    const update = vi.spyOn(accountingApi, "updatePayment").mockResolvedValue(history(1));
    setup(undefined, { isPaid: true, owedMonths: [], note: "Ghi chú chung", paidDate: "2026-12-05", method: "Tiền mặt", paymentNote: "Mẹ đóng hộ" });
    await userEvent.click(await screen.findByRole("button", { name: "Học viên (1)" }));
    if (action === "sửa học phí") {
      const fee = screen.getByLabelText("Học phí của Nguyễn Văn An");
      await userEvent.clear(fee);
      await userEvent.type(fee, "1200000{Enter}");
    } else {
      await userEvent.click(within(screen.getByText("Nguyễn Văn An").closest("tr")!).getByRole("button", { name: "Đã thu" }));
    }
    await waitFor(() =>
      expect(update).toHaveBeenCalledWith("s1", 2026, 12, { year: 2026, month: 12 }, { ...change, paidDate: "2026-12-05", method: "Tiền mặt", note: "Mẹ đóng hộ" }),
    );
  });

  const openHistory = async (level: number) => {
    vi.spyOn(accountingApi, "history").mockResolvedValue(history(level));
    setup();
    await userEvent.click(await screen.findByRole("button", { name: "Học viên (1)" }));
    await userEvent.click(screen.getByText("Nguyễn Văn An"));
    return screen.findByRole("dialog");
  };

  it("lịch sử: tháng cũ chưa thu gợi ý Quá hạn, tháng hiện tại Chưa thu (AC-318)", async () => {
    const dialog = await openHistory(1);
    expect(await within(dialog).findByLabelText("Ghi chú tháng 11/2026")).toHaveAttribute("placeholder", "Quá hạn");
    expect(within(dialog).getByLabelText("Ghi chú tháng 12/2026")).toHaveAttribute("placeholder", "Chưa thu");
    expect(within(dialog).getByLabelText("Ghi chú tháng 10/2026")).toHaveAttribute("placeholder", "Ghi chú…");
  });

  it("học viên miễn phí sửa được ghi chú tháng, học phí vẫn khóa (AC-319)", async () => {
    const update = vi.spyOn(accountingApi, "updatePayment").mockResolvedValue(history(0));
    const dialog = await openHistory(0);
    const note = await within(dialog).findByLabelText("Ghi chú tháng 11/2026");
    within(dialog).getAllByTitle("Sửa học phí tháng này").forEach((i) => expect(i).toBeDisabled());
    expect(within(dialog).queryByTitle("Bấm để đổi")).not.toBeInTheDocument();
    await userEvent.type(note, "Con giáo viên");
    await userEvent.tab();
    expect(update).toHaveBeenCalledWith("s1", 2026, 11, { year: 2026, month: 12 }, { isPaid: false, feeOverride: null, paidDate: null, method: null, note: "Con giáo viên" });
  });
});

/**
 * BUG-A06: gõ một ô rồi bấm thẳng ô khác tạo hai lệnh lưu liền nhau; lệnh sau từng dựng từ dữ liệu cũ nên xóa mất ô vừa sửa.
 * Server giả ghi đè cả bản ghi như API thật và trả lời chậm.
 */
describe("hai lần sửa liền nhau không ghi đè nhau (BUG-A06)", () => {
  let server: TuitionHistory;
  const slow = <T,>(value: () => T, ms = 60) => new Promise<T>((resolve) => setTimeout(() => resolve(value()), ms));
  const december = () => server.months.find((m) => m.month === 12)!;

  const start = async () => {
    server = history(1);
    vi.spyOn(accountingApi, "history").mockImplementation(() => slow(() => structuredClone(server)));
    vi.spyOn(accountingApi, "updatePayment").mockImplementation((_id, _y, m, _view, body: TuitionPaymentInput) =>
      slow(() => {
        const fee = body.feeOverride ?? server.levels.level1;
        server = { ...server, months: server.months.map((x) => (x.month === m ? { ...x, ...body, fee } : x)) };
        return structuredClone(server);
      }),
    );
    vi.spyOn(accountingApi, "updateProfile").mockImplementation((_id, _y, _m, body) =>
      slow(() => {
        server = { ...server, ...body };
        return structuredClone(server);
      }),
    );
    setup();
    vi.mocked(accountingApi.overview).mockImplementation((y, m) =>
      slow(() => {
        const o = overview(y, m);
        const d = december();
        return {
          ...o,
          levels: server.levels,
          students: o.students.map((s) => ({
            ...s, discountLevel: server.discountLevel, note: server.note, fee: d.fee, feeOverridden: d.feeOverride !== null, isPaid: d.isPaid, paidDate: d.paidDate, method: d.method, paymentNote: d.note,
          })),
        };
      }),
    );
    await userEvent.click(await screen.findByRole("button", { name: "Học viên (1)" }));
  };

  it("bảng Học viên: sửa học phí rồi bấm ngay Chưa thu", async () => {
    await start();
    const fee = screen.getByLabelText("Học phí của Nguyễn Văn An");
    await userEvent.clear(fee);
    await userEvent.type(fee, "777000");
    await userEvent.click(screen.getByRole("button", { name: "Chưa thu" }));
    expect(await screen.findByRole("button", { name: "Đã thu" })).toBeInTheDocument();
    expect(december()).toMatchObject({ feeOverride: 777000, isPaid: true });
    expect(screen.getByLabelText("Học phí của Nguyễn Văn An")).toHaveValue("777.000");
  });

  it("bảng Học viên: gõ ghi chú rồi đổi ngay mức CK", async () => {
    await start();
    await userEvent.type(screen.getByLabelText("Ghi chú của Nguyễn Văn An"), "Đóng chậm");
    await userEvent.selectOptions(screen.getByLabelText("Mức CK của Nguyễn Văn An"), "2");
    await waitFor(() => expect(server.discountLevel).toBe(2));
    expect(server.note).toBe("Đóng chậm");
  });

  it("lịch sử: gõ ghi chú tháng rồi bấm ngay Chưa thu", async () => {
    await start();
    await userEvent.click(screen.getByText("Nguyễn Văn An"));
    const dialog = await screen.findByRole("dialog");
    const note = await within(dialog).findByLabelText("Ghi chú tháng 12/2026");
    await userEvent.type(note, "Mẹ đóng hộ");
    await userEvent.click(within(note.closest("tr")!).getByRole("button", { name: "Chưa thu" }));
    await waitFor(() => expect(december().isPaid).toBe(true));
    expect(december().note).toBe("Mẹ đóng hộ");
  });

  it("sửa liền hai mức CK thì giữ cả hai", async () => {
    await start();
    vi.spyOn(accountingApi, "saveLevels").mockImplementation((body) =>
      slow(() => {
        server = { ...server, levels: body };
        return body;
      }, 500),
    );
    for (const [level, value] of [["2", "1350000"], ["3", "1150000"]] as const) {
      const box = screen.getByLabelText(`Học phí mức ${level}`);
      await userEvent.clear(box);
      await userEvent.type(box, value);
    }
    await userEvent.tab();
    await waitFor(() => expect(server.levels.level3).toBe(1150000), { timeout: 3000 });
    expect(server.levels).toEqual({ level1: 1600000, level2: 1350000, level3: 1150000 });
  });
});

describe("phụ huynh trong popup lịch sử (D-97)", () => {
  let server: TuitionHistory;

  const open = async (parent: Partial<TuitionHistory> = {}) => {
    server = { ...history(1), ...parent };
    vi.spyOn(accountingApi, "history").mockImplementation(() => Promise.resolve(structuredClone(server)));
    const update = vi.spyOn(accountingApi, "updateParent").mockImplementation((studentId, body) => {
      server = {
        ...server,
        ...(body.parentName !== undefined && { parentName: body.parentName || null }),
        ...(body.parentPhone !== undefined && { parentPhone: body.parentPhone || null }),
      };
      const { parentName, parentPhone } = server;
      return new Promise((resolve) => setTimeout(() => resolve({ studentId, parentName, parentPhone }), 60));
    });
    const client = setup();
    await userEvent.click(await screen.findByRole("button", { name: "Học viên (1)" }));
    await userEvent.click(screen.getByText("Nguyễn Văn An"));
    const name = await screen.findByLabelText("Tên phụ huynh");
    return { client, update, name, phone: screen.getByLabelText("SĐT phụ huynh") };
  };

  it("hiện dữ liệu đã có; rời ô mà không đổi thì không gọi API", async () => {
    const { update, name, phone } = await open({ parentName: "Mẹ Lan", parentPhone: "0912 345 678" });
    expect(name).toHaveValue("Mẹ Lan");
    expect(phone).toHaveValue("0912 345 678");
    await userEvent.click(name);
    await userEvent.type(phone, " ");
    await userEvent.tab();
    expect(update).not.toHaveBeenCalled();
  });

  it("gõ hai ô liền nhau: mỗi ô một lệnh, không ghi đè nhau, không tải lại bảng tháng", async () => {
    const { update, name, phone } = await open();
    const loads = vi.mocked(accountingApi.overview).mock.calls.length;
    const reads = vi.mocked(accountingApi.history).mock.calls.length;
    await userEvent.type(name, " Bố Hùng ");
    await userEvent.type(phone, "0987654321{Enter}");
    await waitFor(() => expect(update.mock.calls).toEqual([["s1", { parentName: "Bố Hùng" }], ["s1", { parentPhone: "0987654321" }]]));
    await waitFor(() => expect(screen.getByLabelText("Tên phụ huynh")).toHaveValue("Bố Hùng"));
    expect(screen.getByLabelText("SĐT phụ huynh")).toHaveValue("0987654321");
    expect(server).toMatchObject({ parentName: "Bố Hùng", parentPhone: "0987654321" });
    expect(accountingApi.overview).toHaveBeenCalledTimes(loads);
    expect(accountingApi.history).toHaveBeenCalledTimes(reads);
  });

  it("số điện thoại sai thì báo và không gửi; xóa trắng thì lưu rỗng", async () => {
    const { update, phone } = await open({ parentPhone: "0912345678" });
    await userEvent.clear(phone);
    await userEvent.type(phone, "09abc");
    await userEvent.tab();
    expect(phone).toHaveClass("is-invalid");
    expect(screen.getAllByText(/Chưa lưu: số điện thoại/).length).toBeGreaterThan(0);
    expect(update).not.toHaveBeenCalled();
    await userEvent.clear(phone);
    expect(phone).not.toHaveClass("is-invalid");
    await userEvent.tab();
    await waitFor(() => expect(update).toHaveBeenCalledWith("s1", { parentPhone: "" }));
  });

  it("đang gõ mà bấm Esc đóng popup vẫn lưu", async () => {
    const { update, name } = await open();
    await userEvent.type(name, "Mẹ Lan{Escape}");
    await waitFor(() => expect(update).toHaveBeenCalledWith("s1", { parentName: "Mẹ Lan" }));
  });

  it("lưu lỗi thì báo, giữ chữ đang gõ và rời ô lần nữa thì gửi lại", async () => {
    const { update, name } = await open();
    update.mockRejectedValueOnce(new Error("Mất kết nối"));
    await userEvent.type(name, "Mẹ Lan");
    await userEvent.tab();
    expect(await screen.findByText(/Mất kết nối/)).toBeInTheDocument();
    expect(name).toHaveValue("Mẹ Lan");
    await userEvent.click(name);
    await userEvent.tab();
    await waitFor(() => expect(update).toHaveBeenCalledTimes(2));
  });

  /** BUG-01: ô từng bị tạo lại khi lần lưu trước xong nên mất phần gõ thêm. Lệnh lưu chỉ trả lời khi test gọi `finish`. */
  describe("quay lại ô vừa sửa khi lần lưu trước chưa xong (BUG-01)", () => {
    const openHeld = async (parent?: Partial<TuitionHistory>) => {
      const opened = await open(parent);
      const reply = opened.update.getMockImplementation()!;
      const waiting: (() => void)[] = [];
      opened.update.mockImplementation(async (id, body) => {
        const result = reply(id, body);
        await new Promise<void>((resolve) => waiting.push(resolve));
        return result;
      });
      const finish = async () => {
        await waitFor(() => expect(waiting).toHaveLength(1));
        waiting.shift()!();
      };
      return { ...opened, finish };
    };

    it.each([
      ["Tên phụ huynh", "parentName", "Mẹ", " Lan"],
      ["SĐT phụ huynh", "parentPhone", "0912345678", "9"],
    ] as const)("%s: giữ và lưu phần gõ thêm", async (label, field, first, more) => {
      const { update, finish } = await openHeld();
      const box = screen.getByLabelText(label);
      await userEvent.type(box, first);
      await userEvent.tab();
      await userEvent.type(box, more);
      await finish();
      // Chờ kết quả lần đầu về tới màn hình
      await waitFor(() => expect(server[field]).toBe(first));
      await new Promise((resolve) => setTimeout(resolve, 100));
      expect(screen.getByLabelText(label)).toHaveValue(first + more);
      expect(screen.getByLabelText(label)).toHaveFocus();
      await userEvent.tab();
      await finish();
      await waitFor(() => expect(server[field]).toBe(first + more));
      expect(update.mock.calls).toEqual([["s1", { [field]: first }], ["s1", { [field]: first + more }]]);
      expect(screen.getByLabelText(label)).toHaveValue(first + more);
    });

    it("dừng gõ ngay sau dấu cách thì dấu cách không bị nuốt", async () => {
      const { name, finish } = await openHeld();
      await userEvent.type(name, "Mẹ");
      await userEvent.tab();
      await userEvent.type(name, " ");
      await finish();
      await new Promise((resolve) => setTimeout(resolve, 100));
      await userEvent.keyboard("Lan");
      expect(screen.getByLabelText("Tên phụ huynh")).toHaveValue("Mẹ Lan");
    });

    it("sửa về giá trị cũ khi đang lưu thì vẫn gửi; qua lại ô không sửa thì không gửi lại", async () => {
      const { update, name, finish } = await openHeld({ parentName: "Mẹ Lan" });
      await userEvent.type(name, " Anh");
      await userEvent.tab();
      await userEvent.click(name);
      await userEvent.tab();
      await userEvent.clear(name);
      await userEvent.type(name, "Mẹ Lan");
      await userEvent.tab();
      await finish();
      await finish();
      await waitFor(() => expect(server.parentName).toBe("Mẹ Lan"));
      expect(update.mock.calls).toEqual([["s1", { parentName: "Mẹ Lan Anh" }], ["s1", { parentName: "Mẹ Lan" }]]);
      expect(screen.getByLabelText("Tên phụ huynh")).toHaveValue("Mẹ Lan");
    });

    it("gõ thêm thành số sai: giữ chữ, báo lỗi, không gửi", async () => {
      const { update, phone, finish } = await openHeld();
      await userEvent.type(phone, "0912345678");
      await userEvent.tab();
      await userEvent.type(phone, "x");
      await userEvent.tab();
      await finish();
      await new Promise((resolve) => setTimeout(resolve, 100));
      expect(screen.getByLabelText("SĐT phụ huynh")).toHaveValue("0912345678x");
      expect(screen.getByLabelText("SĐT phụ huynh")).toHaveClass("is-invalid");
      expect(update).toHaveBeenCalledTimes(1);
    });
  });

  it("lưu xong rồi dữ liệu mới từ server về thì hai ô hiện dữ liệu mới", async () => {
    const { client, update, name, phone } = await open();
    await userEvent.type(name, "Mẹ Lan");
    await userEvent.type(phone, "0912345678");
    await userEvent.tab();
    await waitFor(() => expect(update).toHaveBeenCalledTimes(2));
    await new Promise((resolve) => setTimeout(resolve, 150));
    server = { ...server, parentName: "Bố Hùng", parentPhone: "0987654321" };
    await client.invalidateQueries({ queryKey: ["accounting", "history"] });
    await waitFor(() => expect(screen.getByLabelText("Tên phụ huynh")).toHaveValue("Bố Hùng"));
    expect(screen.getByLabelText("SĐT phụ huynh")).toHaveValue("0987654321");
    expect(update).toHaveBeenCalledTimes(2);
  });

  it("quy tắc số điện thoại giống backend", () => {
    expect(["0912345678", "+84 912.345-678", "12345678"].every(isValidPhone)).toBe(true);
    expect(["1234567", "0912 345 678a", "0".repeat(21), "(028)12345678"].some(isValidPhone)).toBe(false);
  });
});
