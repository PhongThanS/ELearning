import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { ToastProvider } from "../../components/common/Feedback";
import { classesApi, timetableApi } from "../../services/api";
import { ApiError } from "../../services/apiClient";
import type { TimetableSlot } from "../../types/api";
import { TimetablePage } from "./TimetablePage";

const slot = (id: string, className: string): TimetableSlot => ({
  id, weekStart: "2026-12-21", dayOfWeek: 1, shiftCode: "C5", level: "THPT", isTc: false, subject: null, className, room: null,
  teacherId: null, teacherName: null, assistant1Id: null, assistant1Name: null, assistant2Id: null, assistant2Name: null,
});

/** Lịch trong CSDL giả, khóa theo tuần. */
let db: Record<string, TimetableSlot[]>;

function show() {
  render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false, staleTime: 30_000 } } })}>
      <ToastProvider>
        <TimetablePage />
      </ToastProvider>
    </QueryClientProvider>,
  );
}

beforeEach(() => {
  vi.useFakeTimers({ now: new Date("2026-12-23T03:00:00Z"), toFake: ["Date"] });
  db = {};
  vi.spyOn(timetableApi, "get").mockImplementation(async (week) => ({
    weekStart: week,
    shifts: [{ code: "C5", label: "Ca 5", time: "18:15 – 20:15" }],
    slots: [...(db[week] ?? [])],
    layout: { days: [1], thcsRooms: [], thptRooms: ["P.1"] },
  }));
  vi.spyOn(timetableApi, "staff").mockResolvedValue([]);
  vi.spyOn(classesApi, "listAll").mockResolvedValue([]);
});
afterEach(() => {
  vi.useRealTimers();
  vi.restoreAllMocks();
});

describe("mở tuần trống (D-88)", () => {
  it("người khác vừa chép xong nên start-week trả 0: vẫn hiện lịch đã chép (BUG-FE-03)", async () => {
    vi.spyOn(timetableApi, "startWeek").mockImplementation(async (week) => {
      db[week] = [slot("s1", "2K10T1")];
      return 0;
    });
    show();
    expect(await screen.findByText("2K10T1")).toBeInTheDocument();
  });

  it("start-week lỗi thì vẫn mở được tuần trống", async () => {
    vi.spyOn(timetableApi, "startWeek").mockRejectedValue(new ApiError(500, "X", "Lỗi", [], null));
    show();
    expect(await screen.findByRole("button", { name: /Khối THPT 0/ })).toBeInTheDocument();
    expect(screen.queryByRole("alert")).toBeNull();
  });

  it("xem tuần sau trong hộp Sao chép rồi mở tuần đó: vẫn nhờ chép lịch, không giữ bản trống", async () => {
    db["2026-12-21"] = [slot("s1", "2K10T1")];
    const start = vi.spyOn(timetableApi, "startWeek").mockImplementation(async (week) => {
      db[week] = [slot("s2", "2K10T9")];
      return 1;
    });
    show();
    await screen.findByText("2K10T1");
    await userEvent.click(screen.getByRole("button", { name: /Sao chép tuần/ }));
    const dialog = await screen.findByRole("dialog");
    await waitFor(() => expect(timetableApi.get).toHaveBeenCalledWith("2026-12-28"));
    await userEvent.click(within(dialog).getByRole("button", { name: "Hủy" }));
    await waitFor(() => expect(screen.queryByRole("dialog")).toBeNull());
    await userEvent.click(screen.getByRole("button", { name: /Tuần sau/ }));
    expect(await screen.findByText("2K10T9")).toBeInTheDocument();
    expect(start).toHaveBeenCalledWith("2026-12-28");
  });
});

describe("xóa các lớp chưa gán phòng (BUG-FE-01)", () => {
  it("lỗi một phần: báo lỗi và lưới hiện đúng lớp còn lại; bấm lại thì xóa nốt", async () => {
    const week = "2026-12-21";
    db[week] = [slot("s1", "2K10T1"), slot("s2", "2K10T2"), slot("s3", "2K10T3")];
    let broken = true;
    const remove = vi.spyOn(timetableApi, "remove").mockImplementation(async (id) => {
      if (id === "s2" && broken) throw new ApiError(409, "CONFLICT", "Dữ liệu vừa bị thay đổi.", [], null);
      // Lệnh cuối về muộn hơn lệnh lỗi: lưới phải chờ nó xong mới tải lại
      if (id === "s3") await new Promise((resolve) => setTimeout(resolve, 50));
      if (!db[week]!.some((s) => s.id === id)) throw new ApiError(404, "NOT_FOUND", "Không tìm thấy ca trong thời khóa biểu.", [], null);
      db[week] = db[week]!.filter((s) => s.id !== id);
    });
    show();
    await screen.findByText("2K10T1");
    // Khối "Chưa gán phòng" nằm sau các phòng đã khai báo
    await userEvent.click(screen.getAllByRole("button", { name: "Xóa phòng" }).at(-1)!);
    const dialog = await screen.findByRole("dialog");
    await userEvent.click(within(dialog).getByRole("button", { name: "Xóa" }));
    expect(await within(dialog).findByRole("alert")).toBeInTheDocument();
    await waitFor(() => expect(screen.queryByText("2K10T1")).toBeNull());
    await waitFor(() => expect(screen.queryByText("2K10T3")).toBeNull());
    expect(screen.getByText("2K10T2")).toBeInTheDocument();

    broken = false;
    await userEvent.click(within(dialog).getByRole("button", { name: "Xóa" }));
    expect(await screen.findByText("Đã xóa các lớp chưa gán phòng.")).toBeInTheDocument();
    await waitFor(() => expect(screen.queryByText("2K10T2")).toBeNull());
    expect(remove).toHaveBeenCalledTimes(6);
  });
});
