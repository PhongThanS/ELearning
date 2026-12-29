import { act, cleanup, render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { RouterProvider, createMemoryRouter } from "react-router";
import { AuthContext, type AuthContextValue } from "../features/auth/useAuth";
import { Permissions } from "../constants/permissions";
import { adminApi, questionReportsApi } from "../services/api";
import { fail, fakeServer } from "../test/fakeServer";
import { AdminLayout, PlayerLayout, PublicLayout, StudentLayout } from "./Layouts";

vi.mock("../app/pageLoaders", () => ({ prefetchPages: () => undefined }));
// jsdom không tính CSS: chỉ kiểm tra trạng thái đóng mở, còn kích thước do TESTER đo trên trình duyệt

const auth = (permissions: string[], roles: string[]) =>
  ({
    status: "authenticated",
    user: { id: "u1", userName: "user1", fullName: "Nguyễn Văn An", email: "a@example.test", roles, permissions },
    hasPermission: (p: string) => permissions.includes(p),
    hasRole: (r: string) => roles.includes(r),
    logout: async () => undefined,
  }) as unknown as AuthContextValue;

function setup(path: string, value: AuthContextValue) {
  const router = createMemoryRouter(
    [
      { path: "/admin", element: <AdminLayout />, children: [{ path: "*", element: <p>Nội dung</p> }] },
      { path: "/student", element: <StudentLayout />, children: [{ path: "*", element: <p>Nội dung</p> }] },
      { path: "/player", element: <PlayerLayout />, children: [{ path: "*", element: <p>Làm bài</p> }] },
    ],
    { initialEntries: [path] },
  );
  render(
    <QueryClientProvider client={new QueryClient()}>
      <AuthContext.Provider value={value}>
        <RouterProvider router={router} />
      </AuthContext.Provider>
    </QueryClientProvider>,
  );
  return router;
}

const HR = [Permissions.PayrollManage, Permissions.TimetableManage, Permissions.AccountingManage];
const menu = () => screen.getByRole("navigation", { name: "Menu quản trị" });
const links = () => within(menu()).getAllByRole("link").map((a) => a.textContent);

describe("menu quản trị (AC-103)", () => {
  it("nhóm Nhân sự xếp đúng thứ tự thiết kế", () => {
    setup("/admin/payroll", auth(HR, ["TEACHER"]));
    expect(within(menu()).getByText("Nhân sự")).toBeInTheDocument();
    expect(links()).toEqual(["Chấm công & lương", "Thời khóa biểu", "Lịch dạy & lương của tôi", "Kế toán"]);
  });

  it("thiếu quyền thì mục ẩn, tiêu đề nhóm và thứ tự còn lại giữ nguyên", () => {
    setup("/admin/my-teaching", auth([Permissions.AccountingManage], ["TEACHER"]));
    expect(within(menu()).getByText("Nhân sự")).toBeInTheDocument();
    expect(links()).toEqual(["Lịch dạy & lương của tôi", "Kế toán"]);
  });
});

describe("menu Rà câu trùng (D-107)", () => {
  it("tạm ẩn, kể cả khi có quyền xem câu hỏi", () => {
    setup("/admin/questions/duplicates", auth([Permissions.QuestionView], ["TEACHER"]));
    expect(within(menu()).queryByRole("link", { name: "Rà câu trùng" })).toBeNull();
    expect(within(menu()).queryByRole("link", { name: "Nhập đề từ file" })).toBeNull();
  });
});

describe("số đỏ Chấm tự luận trên menu (D-90)", () => {
  afterEach(() => vi.restoreAllMocks());

  it("nằm dưới Phòng luyện như ảnh mẫu, có số bài chờ chấm; mở trang con vẫn sáng", async () => {
    vi.spyOn(adminApi, "essayGradingPendingCount").mockResolvedValue(16);
    vi.spyOn(questionReportsApi, "openCount").mockResolvedValue(0);
    setup("/admin/essay-grading/e1", auth([Permissions.PracticeRoomManage, Permissions.QuestionReportManage, Permissions.AttemptGrade], []));
    expect(await within(menu()).findByTitle("16 bài chờ chấm")).toHaveTextContent("16");
    expect(links()).toEqual(["Phòng luyện", "Chấm tự luận16", "Câu hỏi bị báo lỗi"]);
    expect(within(menu()).getByRole("link", { current: "page" })).toHaveTextContent("Chấm tự luận");
  });

  it("hết bài chờ hoặc API lỗi thì không có số, menu vẫn dùng được", async () => {
    for (const reply of [() => Promise.resolve(0), () => Promise.reject(new Error("lỗi"))]) {
      const count = vi.spyOn(adminApi, "essayGradingPendingCount").mockImplementation(reply);
      setup("/admin/essay-grading", auth([Permissions.AttemptGrade], ["TEACHER"]));
      await vi.waitFor(() => expect(count).toHaveBeenCalled());
      expect(within(menu()).getByRole("link", { name: "Chấm tự luận" })).toBeInTheDocument();
      cleanup();
    }
  });

  it("không có quyền chấm thì không có mục menu và không gọi API", () => {
    const count = vi.spyOn(adminApi, "essayGradingPendingCount").mockResolvedValue(3);
    setup("/admin/my-teaching", auth([Permissions.AttemptView, Permissions.ResultView], ["TEACHER"]));
    expect(within(menu()).queryByText("Chấm tự luận")).toBeNull();
    expect(count).not.toHaveBeenCalled();
  });
});

describe("ngăn trượt của menu (AC-104)", () => {
  const open = async () => {
    await userEvent.click(screen.getByRole("button", { name: "Mở menu" }));
    expect(document.body.dataset.sideOpen).toBe("true");
  };
  const expectClosed = () => {
    expect(document.body.dataset.sideOpen).toBeUndefined();
    expect(document.querySelector(".admin-sidebar-backdrop")).toBeNull();
  };

  it("đóng bằng nền mờ và phím Esc, tiêu điểm về nút mở", async () => {
    setup("/admin/payroll", auth(HR, []));
    await open();
    expect(menu()).toContainElement(document.activeElement as HTMLElement);
    await userEvent.click(document.querySelector(".admin-sidebar-backdrop")!);
    expectClosed();
    expect(screen.getByRole("button", { name: "Mở menu" })).toHaveFocus();

    await open();
    await userEvent.keyboard("{Escape}");
    expectClosed();
  });

  it("đóng khi chọn mục, kể cả mục đang mở", async () => {
    const router = setup("/admin/payroll", auth(HR, []));
    await open();
    await userEvent.click(within(menu()).getByRole("link", { name: "Kế toán" }));
    expectClosed();
    expect(router.state.location.pathname).toBe("/admin/accounting");
    await open();
    await userEvent.click(within(menu()).getByRole("link", { name: "Kế toán" }));
    expectClosed();
  });
});

describe("cổng học viên (AC-401, AC-402)", () => {
  it("bốn mục, mục đang mở được đánh dấu, có vai trò dưới tên", () => {
    setup("/student/exams", auth([], ["STUDENT"]));
    const nav = screen.getByRole("navigation", { name: "Menu học viên" });
    expect(within(nav).getAllByRole("link").map((a) => a.textContent)).toEqual(["Thông tin", "Phòng luyện", "Video bài giảng", "Lịch sử thi"]);
    expect(within(nav).getByRole("link", { current: "page" })).toHaveTextContent("Phòng luyện");
    expect(document.querySelector(".user-menu-role")).toHaveTextContent("Học viên");
    expect(document.body.dataset.portal).toBe("student");
  });

  it("trang làm bài không có menu; rời khu vực thì gỡ dấu trên body", async () => {
    const router = setup("/player/1", auth([], ["STUDENT"]));
    expect(screen.queryByRole("navigation")).not.toBeInTheDocument();
    expect(document.body.dataset.portal).toBe("student");
    await act(() => router.navigate("/admin/payroll"));
    expect(document.body.dataset.portal).toBe("admin");
  });
});

describe("trang đăng nhập (CS-108)", () => {
  it("khung trang không gọi API nào: người chưa đăng nhập chỉ nhận 401 và tốn giới hạn theo IP", async () => {
    const server = fakeServer(() => fail(401, "TOKEN_INVALID"));
    const router = createMemoryRouter([{ path: "/login", element: <PublicLayout />, children: [{ index: true, element: <p>Form</p> }] }], {
      initialEntries: ["/login"],
    });
    render(
      <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
        <RouterProvider router={router} />
      </QueryClientProvider>,
    );
    await act(async () => {
      await new Promise((resolve) => setTimeout(resolve, 50));
    });
    server.restore();
    expect(screen.getByText("Form")).toBeInTheDocument();
    expect(server.urls()).toEqual([]);
  });
});
