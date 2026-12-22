import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter } from "react-router";
import { ToastProvider } from "../../components/common/Feedback";
import { Permissions } from "../../constants/permissions";
import { classesApi, rolesApi, usersApi } from "../../services/api";
import { ApiError } from "../../services/apiClient";
import type { Classroom, Paged, Role, UserListItem, UserWithPassword } from "../../types/api";
import { AuthContext, type AuthContextValue } from "../auth/useAuth";
import { RolesPage, UsersPage } from "./IdentityPages";

const users = [
  { id: "u1", userName: "an", email: "an@example.test", fullName: "Nguyễn Văn An", isActive: true, isLockedOut: false, roles: ["STUDENT"], lastLoginAt: null, createdAt: "2026-01-01T00:00:00Z", classes: [{ id: "c1", code: "2K10T1", name: "Toán 10 nâng cao" }] },
  { id: "u2", userName: "tro", email: "tro@example.test", fullName: "Trần Thị Trợ", isActive: true, isLockedOut: false, roles: ["TEACHING_ASSISTANT"], lastLoginAt: null, createdAt: "2026-01-01T00:00:00Z", classes: [] },
] as UserListItem[];
const roles = [
  { id: "r-s", code: "STUDENT", name: "Học viên" },
  { id: "r-t", code: "TEACHER", name: "Giáo viên" },
] as Role[];
const created = { user: { id: "new", userName: "10.N.V.An" }, temporaryPassword: "tam-123" } as UserWithPassword;

function setup(page: React.ReactNode, permissions: string[] = Object.values(Permissions)) {
  render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <AuthContext.Provider value={{ user: { id: "me" }, hasPermission: (p: string) => permissions.includes(p) } as unknown as AuthContextValue}>
        <ToastProvider>
          <MemoryRouter>{page}</MemoryRouter>
        </ToastProvider>
      </AuthContext.Provider>
    </QueryClientProvider>,
  );
}

beforeEach(() => {
  // jsdom không có scrollIntoView (danh sách của SearchableSelect gọi khi rê chuột)
  Element.prototype.scrollIntoView = () => undefined;
  vi.spyOn(usersApi, "list").mockResolvedValue({ items: users, page: 1, pageSize: 18, totalCount: 2, totalPages: 1 } as Paged<UserListItem>);
  vi.spyOn(usersApi, "getRegistrationSetting").mockResolvedValue({ allowSelfRegistration: true });
  vi.spyOn(classesApi, "listAll").mockResolvedValue([{ id: "c1", code: "2K10T1", name: "Toán 10 nâng cao", isActive: true, studentCount: 1 }] as Classroom[]);
  vi.spyOn(rolesApi, "list").mockResolvedValue(roles.map((r) => ({ ...r, permissions: [], isActive: true, isSystem: true })));
  vi.spyOn(rolesApi, "permissions").mockResolvedValue([]);
});
afterEach(() => void vi.restoreAllMocks());

describe("danh sách người dùng (AC-310, AC-311)", () => {
  it("ghi mã lớp, TRỢ GIẢNG, để trống khi không có lớp", async () => {
    setup(<UsersPage />);
    const tag = await screen.findByRole("link", { name: "2K10T1" });
    expect(tag).toHaveAttribute("title", "Toán 10 nâng cao");
    expect(tag).toHaveAttribute("href", "/admin/classes/c1");
    const row = within(screen.getByText("Trần Thị Trợ").closest("tr")!);
    expect(row.getByText("TRỢ GIẢNG")).toBeInTheDocument();
    expect(row.getAllByRole("cell").find((c) => c.dataset.label === "Lớp học")).toBeEmptyDOMElement();
    expect(screen.getByText("Học sinh có thể tự tạo tài khoản ở trang đăng nhập.")).toBeInTheDocument();
  });

  it("mở trang xếp theo họ tên tăng dần, bấm cột Người dùng thì đổi chiều", async () => {
    setup(<UsersPage />);
    await screen.findByText("Nguyễn Văn An");
    expect(usersApi.list).toHaveBeenLastCalledWith(expect.objectContaining({ sortBy: "fullName", sortDir: "asc" }));
    await userEvent.click(screen.getByRole("button", { name: /^Người dùng/ }));
    await waitFor(() => expect(usersApi.list).toHaveBeenLastCalledWith(expect.objectContaining({ sortBy: "fullName", sortDir: "desc" })));
  });
});

describe("tạo người dùng (AC-312)", () => {
  const open = async (permissions?: string[]) => {
    setup(<UsersPage />, permissions);
    await userEvent.click(await screen.findByRole("button", { name: "Tạo mới" }));
    return within(await screen.findByRole("dialog"));
  };
  const fill = async (dialog: Awaited<ReturnType<typeof open>>) => {
    await userEvent.type(dialog.getByLabelText("Họ tên *"), "Nguyễn Văn An");
    await userEvent.type(dialog.getByLabelText("Tên đăng nhập *"), "10.N.V.An");
    await userEvent.type(dialog.getByLabelText("Email *"), "an@example.test");
    await userEvent.click(document.getElementById("new-user-class")!);
    await userEvent.click(await dialog.findByText("Toán 10 nâng cao"));
  };

  it("đúng thứ tự ô; ô Lớp học chỉ hiện với học viên và người có quyền quản lý lớp", async () => {
    const dialog = await open();
    const roleBox = await dialog.findByLabelText("TEACHER — Giáo viên");
    const labels = Array.from(document.querySelectorAll(".modal label.form-label, .modal legend")).map((l) => l.textContent);
    expect(labels).toEqual(["Họ tên *", "Tên đăng nhập *", "Email *", "Mật khẩu", "Vai trò (mặc định STUDENT)", "Lớp học"]);
    await userEvent.click(roleBox);
    expect(dialog.queryByText("Lớp học")).not.toBeInTheDocument();
    await userEvent.click(dialog.getByLabelText("STUDENT — Học viên"));
    expect(dialog.getByText("Lớp học")).toBeInTheDocument();
  });

  it("thiếu Class.Manage thì không có ô Lớp học", async () => {
    const dialog = await open(Object.values(Permissions).filter((p) => p !== Permissions.ClassManage));
    expect(dialog.queryByText("Lớp học")).not.toBeInTheDocument();
  });

  it("lưu thì tạo tài khoản, xếp vào lớp và hiện mật khẩu tạm", async () => {
    vi.spyOn(usersApi, "create").mockResolvedValue(created);
    const add = vi.spyOn(classesApi, "addStudents").mockResolvedValue({} as Classroom);
    const dialog = await open();
    await fill(dialog);
    await userEvent.click(dialog.getByRole("button", { name: "Lưu" }));
    expect(await screen.findByText("tam-123")).toBeInTheDocument();
    expect(add).toHaveBeenCalledWith("c1", ["new"]);
  });

  it("xếp lớp lỗi: báo tài khoản đã tạo, bấm Lưu lại chỉ xếp lớp chứ không tạo trùng", async () => {
    const create = vi.spyOn(usersApi, "create").mockResolvedValue(created);
    const add = vi.spyOn(classesApi, "addStudents").mockRejectedValueOnce(new ApiError(500, "X", "Lỗi máy chủ.", [], null)).mockResolvedValue({} as Classroom);
    const dialog = await open();
    await fill(dialog);
    await userEvent.click(dialog.getByRole("button", { name: "Lưu" }));
    expect(await dialog.findByText(/nhưng chưa xếp được vào lớp/)).toBeInTheDocument();
    expect(dialog.getByLabelText("Tên đăng nhập *")).toBeDisabled();
    expect(screen.queryByText("tam-123")).not.toBeInTheDocument();
    await userEvent.click(dialog.getByRole("button", { name: "Lưu" }));
    expect(await screen.findByText("tam-123")).toBeInTheDocument();
    expect(create).toHaveBeenCalledTimes(1);
    expect(add).toHaveBeenCalledTimes(2);
  });

  it("đóng hộp thoại sau khi xếp lớp lỗi vẫn hiện mật khẩu tạm", async () => {
    vi.spyOn(usersApi, "create").mockResolvedValue(created);
    vi.spyOn(classesApi, "addStudents").mockRejectedValue(new ApiError(500, "X", "Lỗi máy chủ.", [], null));
    const dialog = await open();
    await fill(dialog);
    await userEvent.click(dialog.getByRole("button", { name: "Lưu" }));
    await dialog.findByText(/nhưng chưa xếp được vào lớp/);
    await userEvent.click(dialog.getByText("Đóng"));
    expect(await screen.findByText("tam-123")).toBeInTheDocument();
  });
});

it("hộp thoại tạo vai trò dùng đúng nhãn và gợi ý (AC-313)", async () => {
  setup(<RolesPage />);
  await userEvent.click(await screen.findByRole("button", { name: "Tạo mới" }));
  expect(await screen.findByLabelText("Mã vai trò *")).toHaveAttribute("placeholder", "VD: KE_TOAN");
  expect(screen.getByLabelText("Tên hiển thị *")).toBeInTheDocument();
  expect(screen.getByRole("button", { name: "Lưu" })).toBeInTheDocument();
});
