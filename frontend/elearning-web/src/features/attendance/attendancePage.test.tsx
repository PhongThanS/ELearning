import { render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { createMemoryRouter, RouterProvider } from "react-router";
import type { AttendanceSession } from "../../types/api";
import { ToastProvider } from "../../components/common/Feedback";
import { attendanceApi } from "../../services/api";
import { AttendancePage } from "./AttendancePage";

vi.mock("../auth/useAuth", () => ({ useAuth: () => ({ hasPermission: () => false, hasAnyPermission: () => false }) }));

const entry = (id: string, over: object = {}) => ({
  studentId: id,
  fullName: `Lê ${id}`,
  userName: id,
  inClass: true,
  status: "PRESENT",
  homeworkStatus: null,
  homeworkScore: null,
  assessmentScore: null,
  note: null,
  level: null,
  needsAttention: false,
  studentPhone: null,
  parentName: null,
  parentPhone: null,
  ...over,
});

const session = (over: object = {}) =>
  ({
    classroomId: "c1",
    classroomCode: "2K10T1",
    classroomName: "2K10T1",
    sessionDate: "2026-12-22",
    topic: null,
    nextHomework: null,
    homeworkDeadline: null,
    parentNote: null,
    levelComments: ["Nhóm một tốt", null, null, null, null],
    combinesComments: true,
    rowVersion: null,
    updatedAt: null,
    students: [entry("An", { level: 1, note: "Riêng của An" }), entry("Bình", { note: "Riêng của Bình" }), entry("Chi", { status: "LATE" })],
    ...over,
  }) as unknown as AttendanceSession;

function setup(data: AttendanceSession) {
  vi.spyOn(attendanceApi, "classes").mockResolvedValue([
    { id: "c1", code: "2K10T1", name: "2K10T1", schoolYear: null, studentCount: 3, isActive: true, homeroomTeacherName: null },
  ] as unknown as Awaited<ReturnType<typeof attendanceApi.classes>>);
  vi.spyOn(attendanceApi, "session").mockResolvedValue(data);
  const save = vi.spyOn(attendanceApi, "save").mockResolvedValue(data as unknown as Awaited<ReturnType<typeof attendanceApi.save>>);
  const router = createMemoryRouter([{ path: "*", element: <AttendancePage /> }], { initialEntries: ["/admin/attendance?class=c1&date=2026-12-22"] });
  render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <ToastProvider>
        <RouterProvider router={router} />
      </ToastProvider>
    </QueryClientProvider>,
  );
  return save;
}

describe("trang Điểm danh theo thiết kế", () => {
  afterEach(() => vi.restoreAllMocks());

  it("AC-111, AC-112: thanh thống kê 4 ô lọc được, ba nút chính, các nút còn lại trong 'Thao tác khác'", async () => {
    setup(session());
    await screen.findByText("Lê An");
    const stats = [...document.querySelectorAll<HTMLElement>(".att-stat")];
    expect(stats.map((s) => s.firstChild?.textContent)).toEqual(["Sĩ số", "Đi muộn", "Vắng có phép", "Vắng không phép"]);
    const late = stats[1]!;
    await userEvent.click(late);
    expect(late).toHaveAttribute("aria-pressed", "true");
    expect(screen.queryByText("Lê An")).not.toBeInTheDocument();

    expect(screen.getByRole("button", { name: "Báo cáo điểm danh" })).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Báo cáo học tập (Gộp nhóm)" })).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Làm mới ngày này" })).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Xuất Excel" })).not.toBeInTheDocument();
    await userEvent.click(screen.getByRole("button", { name: "Thao tác khác" }));
    for (const name of ["Tất cả có mặt", "100% Đạt BTVN", "Báo cáo Zalo PH", "Xuất Excel", "Phím tắt"])
      expect(screen.getByRole("button", { name })).toBeInTheDocument();
  });

  it("AC-113: Hạn nộp và Chú ý ẩn khi chưa có dữ liệu, bấm thì mở; đang có dữ liệu thì tự mở", async () => {
    setup(session());
    await screen.findByLabelText("Nội dung buổi học");
    expect(screen.queryByLabelText("Hạn nộp BTVN")).not.toBeInTheDocument();
    await userEvent.click(screen.getByRole("button", { name: "Thêm hạn nộp, chú ý" }));
    expect(screen.getByLabelText("Hạn nộp BTVN")).toBeInTheDocument();
  });

  it("AC-113: buổi có sẵn hạn nộp thì phần mở thêm tự mở", async () => {
    setup(session({ homeworkDeadline: "Thứ 7" }));
    expect(await screen.findByLabelText("Hạn nộp BTVN")).toHaveValue("Thứ 7");
  });

  it("AC-117b: buổi mới, học sinh đã chọn nhóm vẫn sửa được nhận xét riêng", async () => {
    const save = setup(session());
    const note = await screen.findByDisplayValue("Riêng của An");
    expect(note).toBeEnabled();
    await userEvent.type(note, "!");
    await waitFor(() => expect(save).toHaveBeenCalled(), { timeout: 5000 });
    expect(JSON.stringify(save.mock.calls.at(-1))).toContain("Riêng của An!");
  });

  it("AC-117a: buổi cũ, ô của học sinh đã chọn nhóm khóa và hiện nhận xét nhóm; lưu lại vẫn gửi nhận xét riêng đang ẩn", async () => {
    const save = setup(session({ combinesComments: false }));
    const row = (await screen.findByText("Lê An")).closest("tr")!;
    expect(within(row).getByDisplayValue("Nhóm một tốt")).toBeDisabled();
    expect(screen.queryByDisplayValue("Riêng của An")).not.toBeInTheDocument();
    // Học sinh chưa chọn nhóm không đổi
    expect(screen.getByDisplayValue("Riêng của Bình")).toBeEnabled();

    await userEvent.selectOptions(within(row).getByDisplayValue("Có mặt"), "LATE");
    await waitFor(() => expect(save).toHaveBeenCalled(), { timeout: 5000 });
    expect(save.mock.calls.at(-1)![2].records).toEqual([expect.objectContaining({ studentId: "An", status: "LATE", note: "Riêng của An" })]);
  });
});
