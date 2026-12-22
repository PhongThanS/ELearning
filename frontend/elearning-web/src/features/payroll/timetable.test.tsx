import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { ToastProvider } from "../../components/common/Feedback";
import { classesApi, timetableApi } from "../../services/api";
import type { Classroom, StaffMember, TimetableSlot } from "../../types/api";
import { TimetablePage } from "./TimetablePage";

const slot = (s: Partial<TimetableSlot>): TimetableSlot => ({
  id: "s1", weekStart: "2026-12-14", dayOfWeek: 1, shiftCode: "C5", level: "THPT", isTc: false, subject: null, className: "2K10T1", room: "Tầng 4",
  teacherId: null, teacherName: null, assistant1Id: null, assistant1Name: null, assistant2Id: null, assistant2Name: null, ...s,
});

describe("Thời khóa biểu (AC-314, AC-315)", () => {
  beforeEach(() => {
    // jsdom không có scrollIntoView (danh sách của SearchableSelect gọi khi rê chuột)
    Element.prototype.scrollIntoView = () => undefined;
    vi.useFakeTimers({ now: new Date("2026-12-17T03:00:00Z"), toFake: ["Date"] });
    vi.spyOn(timetableApi, "get").mockResolvedValue({
      weekStart: "2026-12-14",
      shifts: [{ code: "C5", label: "Ca 5", time: "18:15 – 20:15" }],
      slots: [slot({}), slot({ id: "s2", className: "2K9T1", level: "THCS" })],
      layout: { days: [1, 2], thcsRooms: ["Tầng 4"], thptRooms: ["Tầng 4"] },
    });
    vi.spyOn(timetableApi, "staff").mockResolvedValue([] as StaffMember[]);
    vi.spyOn(classesApi, "listAll").mockResolvedValue([{ id: "c1", code: "2K10T2", name: "Toán 10T2", isActive: true }] as Classroom[]);
    render(
      <QueryClientProvider client={new QueryClient()}>
        <ToastProvider>
          <TimetablePage />
        </ToastProvider>
      </QueryClientProvider>,
    );
  });
  afterEach(() => {
    vi.useRealTimers();
    vi.restoreAllMocks();
  });

  it("mở ở khối THPT; xem theo khung giờ ghi lớp và phòng trên một dòng", async () => {
    const cls = await screen.findByText("2K10T1");
    expect(screen.queryByText("2K9T1")).not.toBeInTheDocument();
    expect(cls.parentElement).toHaveTextContent(/^2K10T1$/);
    await userEvent.click(screen.getByRole("button", { name: /Theo khung giờ/ }));
    expect(screen.getByText("2K10T1").parentElement).toHaveTextContent("2K10T1· Tầng 4");
  });

  it("hộp thoại Thêm lịch theo khối, chọn Ca tăng cường thì gửi isTc", async () => {
    const create = vi.spyOn(timetableApi, "create").mockResolvedValue(slot({ isTc: true }));
    await screen.findByText("2K10T1");
    await userEvent.click(screen.getByRole("button", { name: /Thêm lịch THPT/ }));
    const dialog = await screen.findByRole("dialog");
    expect(within(dialog).getByRole("heading", { name: "Thêm lịch THPT" })).toBeInTheDocument();
    expect(within(dialog).getByRole("option", { name: "Thứ 2 14/12" })).toBeInTheDocument();
    expect(within(dialog).getByRole("option", { name: "Ca 5 · 18:15 – 20:15" })).toBeInTheDocument();
    await userEvent.click(dialog.querySelector("#slot-class")!);
    await userEvent.click(await within(dialog).findByText("Toán 10T2"));
    await userEvent.selectOptions(within(dialog).getByLabelText("Loại ca"), "Ca tăng cường");
    await userEvent.click(within(dialog).getByRole("button", { name: "Lưu" }));
    expect(create).toHaveBeenCalledWith(expect.objectContaining({ level: "THPT", isTc: true, className: "Toán 10T2", dayOfWeek: 1, shiftCode: "C5", weekStart: "2026-12-14" }));
  });
});
