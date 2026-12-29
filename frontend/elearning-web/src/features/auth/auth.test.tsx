import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { MemoryRouter, Route, Routes, useLocation } from "react-router";
import type { ReactNode } from "react";
import { ApiError } from "../../services/apiClient";
import { AuthContext, resolveLoginRedirect, type AuthContextValue } from "./useAuth";
import { LoginPage } from "./AuthPages";
import { RequireAuth, RequirePermission } from "./guards";

function renderWithAuth(ui: ReactNode, auth: Partial<AuthContextValue>, initialPath = "/") {
  const value: AuthContextValue = {
    status: "anonymous",
    user: null,
    sessionEnd: null,
    login: vi.fn(),
    logout: vi.fn(),
    applySession: vi.fn(),
    retrySession: vi.fn(),
    hasPermission: () => false,
    hasRole: () => false,
    ...auth,
  };
  return render(
    <QueryClientProvider client={new QueryClient()}>
      <AuthContext.Provider value={value}>
        <MemoryRouter initialEntries={[initialPath]}>{ui}</MemoryRouter>
      </AuthContext.Provider>
    </QueryClientProvider>,
  );
}

const user = {
  id: "u1",
  userName: "student01",
  email: "s@test.vn",
  fullName: "Học Viên",
  roles: ["STUDENT"],
  permissions: [],
  mustChangePassword: false,
};

describe("LoginPage", () => {
  it("báo lỗi validation khi để trống", async () => {
    renderWithAuth(<LoginPage />, {});
    await userEvent.click(screen.getByRole("button", { name: "Đăng nhập" }));
    expect(await screen.findByText("Vui lòng nhập tên đăng nhập.")).toBeInTheDocument();
  });

  it("hiển thị thông điệp theo mã lỗi INVALID_CREDENTIALS", async () => {
    const login = vi.fn().mockRejectedValue(new ApiError(401, "INVALID_CREDENTIALS", "x", [], null));
    renderWithAuth(<LoginPage />, { login });

    await userEvent.type(screen.getByLabelText("Tên đăng nhập hoặc email"), "student01");
    await userEvent.type(screen.getByLabelText("Mật khẩu"), "sai");
    await userEvent.click(screen.getByRole("button", { name: "Đăng nhập" }));

    expect(login).toHaveBeenCalledWith("student01", "sai", false);
    expect(await screen.findByText("Tên đăng nhập hoặc mật khẩu không đúng.")).toBeInTheDocument();
  });

  it("Ghi nhớ đăng nhập: mặc định không tích; lần sau giữ lựa chọn, không lưu mật khẩu ở trình duyệt (D-108)", async () => {
    localStorage.clear();
    const login = vi.fn().mockResolvedValue(user);
    const view = renderWithAuth(<LoginPage />, { login });
    const remember = screen.getByLabelText("Ghi nhớ đăng nhập");
    expect(remember).not.toBeChecked();

    await userEvent.type(screen.getByLabelText("Tên đăng nhập hoặc email"), "student01");
    await userEvent.type(screen.getByLabelText("Mật khẩu"), "BiMat@2026");
    await userEvent.click(remember);
    await userEvent.click(screen.getByRole("button", { name: "Đăng nhập" }));
    expect(login).toHaveBeenCalledWith("student01", "BiMat@2026", true);

    view.unmount();
    renderWithAuth(<LoginPage />, { login });
    expect(screen.getByLabelText("Ghi nhớ đăng nhập")).toBeChecked();
    expect(JSON.stringify({ ...localStorage })).not.toMatch(/BiMat|student01/);
    localStorage.clear();
  });
});

const student = (id: string) => ({ id, roles: ["STUDENT"], permissions: [] as string[] });
const admin = (id: string) => ({ id, roles: ["ADMIN"], permissions: ["Exam.View"] });

describe("resolveLoginRedirect", () => {
  it("học viên đăng nhập trên tab đang mở trang quản trị → về trang chủ của học viên, không hiện 'không có quyền'", () => {
    expect(resolveLoginRedirect({ from: "/admin/videos", userId: null }, student("u1"))).toBe("/");
    expect(resolveLoginRedirect({ from: "/admin", userId: null }, student("u1"))).toBe("/");
  });

  it("quản trị viên quay lại đúng trang quản trị; trang học viên thì về trang chủ", () => {
    expect(resolveLoginRedirect({ from: "/admin/videos?page=2", userId: null }, admin("a1"))).toBe("/admin/videos?page=2");
    expect(resolveLoginRedirect({ from: "/student/exams", userId: null }, admin("a1"))).toBe("/");
    expect(resolveLoginRedirect({ from: "/profile", userId: null }, admin("a1"))).toBe("/profile");
  });

  it("không có trang cũ → trang chủ", () => {
    expect(resolveLoginRedirect(null, student("u1"))).toBe("/");
  });

  it("deep link lúc chưa đăng nhập → quay lại trang đó", () => {
    expect(resolveLoginRedirect({ from: "/student/exams/1", userId: null }, student("u1"))).toBe("/student/exams/1");
  });

  it("phiên hết hạn, cùng người đăng nhập lại → quay lại trang đang xem", () => {
    expect(resolveLoginRedirect({ from: "/student/results/9", userId: "u1" }, student("u1"))).toBe("/student/results/9");
  });

  it("phiên hết hạn nhưng người khác đăng nhập → trang chủ", () => {
    expect(resolveLoginRedirect({ from: "/student/results/9", userId: "u1" }, admin("admin"))).toBe("/");
  });
});

describe("route guards", () => {
  const routes = (
    <Routes>
      <Route path="/login" element={<div>trang đăng nhập</div>} />
      <Route path="/change-password" element={<div>đổi mật khẩu</div>} />
      <Route element={<RequireAuth />}>
        <Route path="/secret" element={<div>nội dung bí mật</div>} />
        <Route path="/admin" element={<RequirePermission permission="User.View"><div>quản trị</div></RequirePermission>} />
      </Route>
    </Routes>
  );

  it("chưa đăng nhập → chuyển tới /login", () => {
    renderWithAuth(routes, { status: "anonymous" }, "/secret");
    expect(screen.getByText("trang đăng nhập")).toBeInTheDocument();
  });

  it("vừa chủ động đăng xuất → tới /login không kèm trang cũ", () => {
    const LoginProbe = () => {
      const location = useLocation();
      return <div>state: {JSON.stringify(location.state)}</div>;
    };
    renderWithAuth(
      <Routes>
        <Route path="/login" element={<LoginProbe />} />
        <Route element={<RequireAuth />}>
          <Route path="/secret" element={<div>nội dung bí mật</div>} />
        </Route>
      </Routes>,
      { status: "anonymous", sessionEnd: { reason: "LOGOUT" } },
      "/secret",
    );
    expect(screen.getByText("state: null")).toBeInTheDocument();
  });

  it("phải đổi mật khẩu → chuyển tới /change-password", () => {
    renderWithAuth(routes, { status: "authenticated", user: { ...user, mustChangePassword: true } }, "/secret");
    expect(screen.getByText("đổi mật khẩu")).toBeInTheDocument();
  });

  it("thiếu permission → báo không có quyền", () => {
    renderWithAuth(routes, { status: "authenticated", user }, "/admin");
    expect(screen.getByText("Bạn không có quyền truy cập trang này.")).toBeInTheDocument();
  });

  it("đủ quyền → hiển thị trang", () => {
    renderWithAuth(routes, { status: "authenticated", user, hasPermission: (p) => p === "User.View" }, "/admin");
    expect(screen.getByText("quản trị")).toBeInTheDocument();
  });
});
