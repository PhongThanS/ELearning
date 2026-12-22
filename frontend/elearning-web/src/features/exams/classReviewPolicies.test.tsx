import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter } from "react-router";
import { ToastProvider } from "../../components/common/Feedback";
import { ApiError } from "../../services/apiClient";
import { classesApi, examsApi, usersApi } from "../../services/api";
import type { AssignedClassroom, AssignedUser, Assignments, ExamDetail } from "../../types/api";
import { AssignmentTables } from "./AssignmentTables";

const auth = vi.hoisted(() => ({ denied: [] as string[] }));
vi.mock("../auth/useAuth", () => ({ useAuth: () => ({ hasPermission: (p: string) => !auth.denied.includes(p) }) }));

const exam = {
  id: "e1",
  status: "PUBLISHED",
  accessMode: "ASSIGNED",
  publishedReviewPolicy: "NEVER",
  maxAttempts: 1,
  endAt: null,
  kind: "GRADED",
} as unknown as ExamDetail;

const classroom: AssignedClassroom = {
  id: "c1", code: "10A1", name: "Toán 10A1", schoolYear: null, studentCount: 30, closeAt: "2099-01-01T14:00:00Z", reviewPolicy: null, rowVersion: "r1",
};
const user: AssignedUser = { id: "u1", userName: "an01", fullName: "Nguyễn An", classCodes: ["10A1", "10B"], closeAt: null, reviewPolicy: "NEVER", note: "ốm", rowVersion: "ru" };
const base: Assignments = { accessMode: "ASSIGNED", groups: [], users: [user], classrooms: [classroom], lastCloseAt: "2099-01-01T14:00:00Z", inProgressCount: 0 };

const page = <T,>(items: T[], totalCount = items.length) => ({ items, page: 1, pageSize: 20, totalCount, totalPages: 1 }) as never;

function show(assignments: Assignments = base, examPatch: Partial<ExamDetail> = {}, props: Partial<Parameters<typeof AssignmentTables>[0]> = {}) {
  vi.spyOn(examsApi, "assignments").mockResolvedValue(assignments);
  vi.spyOn(classesApi, "list").mockResolvedValue(page([{ id: "c1", code: "10A1", name: "Toán 10A1" }, { id: "c2", code: "10B", name: "Toán 10B" }]));
  render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <ToastProvider>
        <MemoryRouter>
          <AssignmentTables exam={{ ...exam, ...examPatch }} {...props} />
        </MemoryRouter>
      </ToastProvider>
    </QueryClientProvider>,
  );
}

const closeInput = (name: string) => screen.findByLabelText(`Giờ đóng đề của ${name}`) as Promise<HTMLInputElement>;
async function setClose(input: HTMLInputElement, value: string) {
  await userEvent.clear(input);
  if (value) await userEvent.type(input, value);
  await userEvent.tab();
}

beforeEach(() => {
  auth.denied = [];
});
afterEach(() => vi.restoreAllMocks());

describe("AssignmentTables", () => {
  it("mở đáp án cho một lớp và đặt lại theo đề (D-65)", async () => {
    let row = classroom;
    const patch = vi.spyOn(examsApi, "updateAssignedClassroom").mockImplementation((_id, _classroomId, body) => {
      row = { ...row, ...body, rowVersion: `${body.rowVersion}+` };
      return Promise.resolve({ ...base, classrooms: [row] });
    });
    show();

    const select = await screen.findByRole("combobox", { name: "Xem đáp án của lớp 10A1" });
    expect(select).toHaveDisplayValue("Theo đề (Không cho xem lại)");

    await userEvent.selectOptions(select, "AFTER_SUBMIT");
    // Gửi đủ trường: đổi quyền xem lại không làm mất giờ riêng
    expect(patch).toHaveBeenLastCalledWith("e1", "c1", { closeAt: classroom.closeAt, reviewPolicy: "AFTER_SUBMIT", rowVersion: "r1" });

    await userEvent.selectOptions(select, "");
    await waitFor(() => expect(patch).toHaveBeenLastCalledWith("e1", "c1", { closeAt: classroom.closeAt, reviewPolicy: null, rowVersion: "r1+" }));
  });

  it("vẫn cảnh báo khi cho xem đáp án mà còn làm lại được, hoặc đề không có giờ đóng (D-65)", async () => {
    show(
      { ...base, users: [], classrooms: [
        { ...classroom, reviewPolicy: "AFTER_SUBMIT" },
        { ...classroom, id: "c2", code: "10B", closeAt: null, reviewPolicy: "AFTER_EXAM_END" },
        { ...classroom, id: "c3", code: "10C", reviewPolicy: "AFTER_LAST_ATTEMPT" },
      ] },
      { maxAttempts: 2 },
    );
    expect(await screen.findByText("Đề cho làm nhiều lượt: học viên lớp này xem được đáp án rồi làm lại.")).toBeInTheDocument();
    expect(screen.getByText("Đề chưa có thời điểm kết thúc nên lớp này sẽ không được mở.")).toBeInTheDocument();
    expect(screen.getByText(/Học viên dùng hết lượt là xem được đáp án ngay/)).toBeInTheDocument();
  });

  it("giờ đóng nhập theo giờ Việt Nam, gửi UTC; lỗi thì ô về giá trị cũ", async () => {
    const patch = vi.spyOn(examsApi, "updateAssignedClassroom").mockRejectedValue(new ApiError(400, "VALIDATION_FAILED", "Giờ sau giờ đóng chung.", [], null));
    show();
    const input = await closeInput("10A1");
    expect(input.value).toBe("2099-01-01T21:00");
    await setClose(input, "2099-01-01T20:30");
    expect(patch).toHaveBeenCalledWith("e1", "c1", { closeAt: "2099-01-01T13:30:00.000Z", reviewPolicy: null, rowVersion: "r1" });
    await waitFor(() => expect(input.value).toBe("2099-01-01T21:00"));
  });

  it("sửa ghi chú của học viên giữ nguyên giờ và quyền xem lại", async () => {
    const patch = vi.spyOn(examsApi, "updateAssignedUser").mockImplementation((_id, _userId, body) => Promise.resolve({ ...base, users: [{ ...user, ...body }] }));
    show();
    const note = await screen.findByLabelText("Ghi chú của an01");
    await userEvent.clear(note);
    await userEvent.type(note, "làm bù{Enter}");
    expect(patch).toHaveBeenCalledTimes(1);
    expect(patch).toHaveBeenCalledWith("e1", "u1", { closeAt: null, reviewPolicy: "NEVER", note: "làm bù", rowVersion: "ru" });
  });

  it("xung đột 409: báo và tải lại dòng", async () => {
    vi.spyOn(examsApi, "updateAssignedUser").mockRejectedValue(new ApiError(409, "CONCURRENCY_CONFLICT", "x", [], null));
    show();
    const note = await screen.findByLabelText("Ghi chú của an01");
    vi.mocked(examsApi.assignments).mockResolvedValue({ ...base, users: [{ ...user, note: "người khác sửa", rowVersion: "ru2" }] });
    await userEvent.type(note, "!{Enter}");
    await waitFor(() => expect(screen.getByLabelText("Ghi chú của an01")).toHaveValue("người khác sửa"));
    expect(screen.getByText("Dữ liệu đã được người khác cập nhật. Vui lòng tải lại.")).toBeInTheDocument();
  });

  it("đáp án đã mở: đặt giờ tương lai phải xác nhận, Hủy thì không gọi API", async () => {
    const past = "2020-01-01T14:00:00Z";
    const patch = vi.spyOn(examsApi, "updateAssignedClassroom").mockResolvedValue(base);
    show({ ...base, users: [], classrooms: [{ ...classroom, closeAt: past }], lastCloseAt: past });
    const input = await closeInput("10A1");
    await setClose(input, "2099-02-01T21:00");
    const dialog = await screen.findByRole("dialog");
    expect(dialog).toHaveTextContent("có thể đã có học viên xem đáp án");
    await userEvent.click(within(dialog).getByRole("button", { name: "Hủy" }));
    await waitFor(() => expect(input.value).toBe("2020-01-01T21:00"));
    expect(patch).not.toHaveBeenCalled();

    await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
    await setClose(input, "2099-02-01T21:00");
    await userEvent.click(within(await screen.findByRole("dialog")).getByRole("button", { name: "Xác nhận" }));
    await waitFor(() => expect(patch).toHaveBeenCalledTimes(1));
  });

  it("dòng thông tin đáp án: còn dòng không giờ đóng, còn lượt đang làm, đã có giờ", async () => {
    show({ ...base, lastCloseAt: null });
    expect(await screen.findByText(/chưa mở được vì còn lớp \/ học viên không có giờ đóng/)).toBeInTheDocument();
  });

  it("còn lượt đang làm thì ghi số lượt và có liên kết tab Lượt thi", async () => {
    show({ ...base, lastCloseAt: "2020-01-01T14:00:00Z", inProgressCount: 2 });
    expect(await screen.findByText(/đang chờ 2 lượt đang làm/)).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Xem lượt thi" })).toHaveAttribute("href", "/admin/exams/e1/results?tab=attempts");
  });

  it("đề công khai: vẫn hiện bảng, khóa ô giờ", async () => {
    show(base, { accessMode: "PUBLIC" });
    expect(await closeInput("10A1")).toBeDisabled();
    expect(screen.getByText(/danh sách gán chưa có hiệu lực/)).toBeInTheDocument();
  });

  it("chỉ còn gán cho nhóm: không báo nhầm là chưa gán cho ai", async () => {
    show({ ...base, users: [], classrooms: [], groups: [{ id: "g1", code: "NHOM1", name: "Nhóm 1", memberCount: 3 }] });
    expect(await screen.findByText(/Đề còn được gán cho nhóm: NHOM1/)).toBeInTheDocument();
    expect(screen.queryByText(/Chưa gán cho ai/)).not.toBeInTheDocument();
  });

  it("gán theo quyền: thiếu Exam.Assign không có nút gán, thiếu Exam.Update thì khóa ô", async () => {
    auth.denied = ["Exam.Assign", "Exam.Update"];
    show();
    expect(await closeInput("10A1")).toBeDisabled();
    expect(screen.getByLabelText("Ghi chú của an01")).toBeDisabled();
    expect(screen.queryByRole("button", { name: /gán/i })).not.toBeInTheDocument();
  });

  it("NO_ASSIGNMENTS khi bỏ dòng cuối: báo lỗi, dòng còn nguyên", async () => {
    vi.spyOn(examsApi, "unassignClassroom").mockRejectedValue(new ApiError(422, "NO_ASSIGNMENTS", "x", [], null));
    show({ ...base, users: [] });
    await userEvent.click(await screen.findByRole("button", { name: "Bỏ gán 10A1" }));
    expect(await screen.findByRole("alert")).toBeInTheDocument();
    expect(await closeInput("10A1")).toBeInTheDocument();
  });

  it("trùng họ tên: phải chọn đúng người, không gán bừa; gán người đầu tiên thì lưu luôn chế độ đang chờ", async () => {
    vi.spyOn(usersApi, "list").mockResolvedValue(page([
      { id: "u2", userName: "binh01", fullName: "Trần Bình" },
      { id: "u3", userName: "binh02", fullName: "Trần Bình" },
    ]));
    const assign = vi.spyOn(examsApi, "assignUser").mockResolvedValue(base);
    const mode = vi.spyOn(examsApi, "setAccessMode").mockResolvedValue(base);
    const saved = vi.fn();
    show({ ...base, users: [], classrooms: [] }, { accessMode: "PUBLIC" }, { pendingAccessMode: "ASSIGNED", onAccessSaved: saved });
    await userEvent.type(await screen.findByLabelText(/Nhập tên đăng nhập hoặc họ tên/), "Trần Bình{Enter}");
    const second = await screen.findByRole("button", { name: /binh02/ });
    expect(assign).not.toHaveBeenCalled();
    await userEvent.click(second);
    await waitFor(() => expect(saved).toHaveBeenCalled());
    expect(assign).toHaveBeenCalledWith("e1", "u3");
    expect(mode).toHaveBeenCalledWith("e1", "ASSIGNED");
  });

  it("đúng tên đăng nhập thì gán ngay; đã gán thì chỉ báo", async () => {
    const list = vi.spyOn(usersApi, "list").mockResolvedValue(page([{ id: "u2", userName: "binh01", fullName: "Trần Bình" }]));
    const assign = vi.spyOn(examsApi, "assignUser").mockResolvedValue(base);
    show();
    const input = await screen.findByLabelText(/Nhập tên đăng nhập hoặc họ tên/);
    await userEvent.type(input, "BINH01{Enter}");
    await waitFor(() => expect(assign).toHaveBeenCalledWith("e1", "u2"));
    list.mockResolvedValue(page([{ id: "u1", userName: "an01", fullName: "Nguyễn An" }]));
    await waitFor(() => expect(input).toHaveValue(""));
    await userEvent.type(input, "an01{Enter}");
    expect(await screen.findByText("Học viên này đã được gán")).toBeInTheDocument();
    expect(assign).toHaveBeenCalledTimes(1);
  });
});
