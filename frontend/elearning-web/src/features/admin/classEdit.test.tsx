import { render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import type { Classroom } from "../../types/api";
import { ToastProvider } from "../../components/common/Feedback";
import { classesApi } from "../../services/api";
import { ApiError } from "../../services/apiClient";
import { ClassEditModal } from "./ClassEditModal";
import { classCodeFromName } from "./classCode";

const cls = (id: string, name: string, over: Partial<Classroom> = {}) =>
  ({
    id, code: name, name, schoolYear: "2026-2027", startDate: "2026-09-01", endDate: null, description: "Ghi chú", isActive: true,
    studentCount: 20, examCount: 0, createdAt: "2026-09-01T00:00:00Z", rowVersion: `v-${id}`, homeroomTeacherId: "t1", ...over,
  }) as Classroom;

function setup() {
  const list = vi.spyOn(classesApi, "listAll").mockResolvedValue([cls("1", "2K10T1"), cls("2", "2K10T2")]);
  const onAllClasses = vi.fn();
  render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <ToastProvider>
        <ClassEditModal onHide={() => undefined} onAllClasses={onAllClasses} />
      </ToastProvider>
    </QueryClientProvider>,
  );
  return { list, onAllClasses };
}

describe("mã lớp suy từ tên", () => {
  it("bỏ dấu, khoảng trắng thành gạch nối, bỏ ký tự lạ", () => {
    expect(classCodeFromName(" 2K10T4 ")).toBe("2K10T4");
    expect(classCodeFromName("Toán Đại số 10")).toBe("Toan-Dai-so-10");
    expect(classCodeFromName("10A1 (tối)")).toBe("10A1-toi");
    expect(classCodeFromName("x".repeat(80))).toHaveLength(50);
    expect(classCodeFromName("A")).toBeNull();
    expect(classCodeFromName("- -")).toBeNull();
  });
});

describe("popup Chỉnh sửa lớp học (AC-118, AC-119)", () => {
  afterEach(() => vi.restoreAllMocks());

  it("đổi tên gửi đủ thông tin cũ của lớp kèm rowVersion, tên trùng thì chặn", async () => {
    const update = vi.spyOn(classesApi, "update").mockResolvedValue(cls("1", "2K10T9"));
    setup();
    const input = await screen.findByLabelText("Tên lớp 2K10T1");
    await userEvent.clear(input);
    await userEvent.type(input, "2k10t2{Enter}");
    expect(screen.getByRole("alert")).toHaveTextContent("Lớp 2k10t2 đã tồn tại.");
    expect(update).not.toHaveBeenCalled();

    await userEvent.clear(input);
    await userEvent.type(input, "2K10T9");
    await userEvent.click(screen.getAllByRole("button", { name: "Đổi tên" })[0]!);
    await waitFor(() =>
      expect(update).toHaveBeenCalledWith("1", {
        name: "2K10T9", schoolYear: "2026-2027", startDate: "2026-09-01", endDate: null, description: "Ghi chú", homeroomTeacherId: "t1",
        isActive: true, rowVersion: "v-1",
      }),
    );
  });

  it("người khác vừa sửa lớp thì báo và tải lại danh sách", async () => {
    vi.spyOn(classesApi, "update").mockRejectedValue(new ApiError(409, "CONCURRENCY_CONFLICT", "x", [], null));
    const { list } = setup();
    await userEvent.type(await screen.findByLabelText("Tên lớp 2K10T1"), "b{Enter}");
    expect(await screen.findByText(/Lớp vừa được người khác sửa/)).toBeInTheDocument();
    await waitFor(() => expect(list).toHaveBeenCalledTimes(2));
  });

  it("xóa phải hỏi lại; server từ chối thì hiện lý do, lớp còn nguyên", async () => {
    const remove = vi.spyOn(classesApi, "remove").mockRejectedValue(new ApiError(409, "CLASS_IN_USE", "Lớp đã có buổi điểm danh.", [], null));
    setup();
    await screen.findByLabelText("Tên lớp 2K10T1");
    await userEvent.click(screen.getAllByRole("button", { name: "Xóa" })[0]!);
    expect(remove).not.toHaveBeenCalled();
    await userEvent.click(screen.getByRole("button", { name: "Hủy" }));
    await userEvent.click(screen.getAllByRole("button", { name: "Xóa" })[0]!);
    await userEvent.click(screen.getByRole("button", { name: "Chắc chắn xóa?" }));
    expect(remove).toHaveBeenCalledWith("1");
    expect(await screen.findByText("Lớp đã có buổi điểm danh.")).toBeInTheDocument();
    expect(screen.getByLabelText("Tên lớp 2K10T1")).toBeInTheDocument();
  });

  it("tạo lớp mới dùng mã suy từ tên; có lối sang danh sách đầy đủ", async () => {
    const create = vi.spyOn(classesApi, "create").mockResolvedValue(cls("3", "Toán 10"));
    const { onAllClasses } = setup();
    await screen.findByLabelText("Tên lớp 2K10T1");
    await userEvent.type(screen.getByLabelText("Tạo lớp mới"), "Toán 10{Enter}");
    await waitFor(() => expect(create).toHaveBeenCalledWith(expect.objectContaining({ code: "Toan-10", name: "Toán 10" })));
    await userEvent.click(screen.getByRole("button", { name: "Xem danh sách lớp đầy đủ" }));
    expect(onAllClasses).toHaveBeenCalled();
  });
});
