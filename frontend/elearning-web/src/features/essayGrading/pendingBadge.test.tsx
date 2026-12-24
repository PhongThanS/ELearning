import { QueryClient, QueryClientProvider, focusManager } from "@tanstack/react-query";
import { act, render, screen, waitFor } from "@testing-library/react";
import { RouterProvider, createMemoryRouter } from "react-router";
import { AdminLayout } from "../../layouts/Layouts";
import { Permissions } from "../../constants/permissions";
import { adminApi } from "../../services/api";
import type { EssayGradingOverview } from "../../types/api";
import { AuthContext, type AuthContextValue } from "../auth/useAuth";
import { EssayGradingExamPage, EssayGradingPage, EssayGradingStudentPage } from "./EssayGradingPages";

vi.mock("../../app/pageLoaders", () => ({ prefetchPages: () => undefined }));

/** Mở menu quản trị thật với cấu hình query như App.tsx; `server.pending` là số bài chờ chấm trên máy chủ. */
function open(server: { pending: number; fails?: boolean }, role = "TEACHER") {
  const count = vi.spyOn(adminApi, "essayGradingPendingCount").mockImplementation(async () => {
    if (server.fails) throw new Error("mất mạng");
    return server.pending;
  });
  vi.spyOn(adminApi, "essayGrading").mockImplementation(
    async (): Promise<EssayGradingOverview> => ({
      examCount: 1, submissionCount: 3, pendingCount: server.pending, gradedCount: 3 - server.pending, seesAllClasses: true,
      exams: {
        items: [{ examId: "e1", code: "11.HK1", name: "Đề HK1", endAt: null, submissionCount: 3, essayQuestionCount: 1, gradedCount: 3 - server.pending }],
        page: 1, pageSize: 20, totalCount: 1, totalPages: 1,
      },
    }),
  );
  const none = { items: [], page: 1, pageSize: 20, totalCount: 0, totalPages: 0 };
  vi.spyOn(adminApi, "manualGrading").mockResolvedValue(none);
  vi.spyOn(adminApi, "essayGradingStudents").mockImplementation(async () => ({
    examId: "e1", code: "11.HK1", name: "Đề HK1", endAt: null, submissionCount: 3, essayQuestionCount: 1, pendingCount: server.pending, gradedCount: 0, students: none,
  }));
  const auth = {
    status: "authenticated",
    user: { id: "t1", userName: "colan", fullName: "Cô Lan", roles: [role], permissions: [Permissions.AttemptGrade] },
    hasPermission: (p: string) => p === Permissions.AttemptGrade,
    hasRole: (r: string) => r === role,
  } as unknown as AuthContextValue;
  const router = createMemoryRouter(
    [
      {
        path: "/admin",
        element: <AdminLayout />,
        children: [
          { path: "essay-grading", element: <EssayGradingPage /> },
          { path: "essay-grading/:examId", element: <EssayGradingExamPage /> },
          { path: "essay-grading/:examId/students/:userId", element: <EssayGradingStudentPage /> },
          { path: "*", element: <p>Trang khác</p> },
        ],
      },
    ],
    { initialEntries: ["/admin/khac"] },
  );
  render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false, staleTime: 30_000, refetchOnWindowFocus: false } } })}>
      <AuthContext.Provider value={auth}>
        <RouterProvider router={router} />
      </AuthContext.Provider>
    </QueryClientProvider>,
  );
  return { router, count };
}

const badge = (value: number) => screen.findByTitle(`${value} bài chờ chấm`);
const waitingOnPage = () => document.querySelector(".eg-stat-value.is-pending")?.textContent;

describe("số đỏ nhắc chấm tự luận luôn khớp máy chủ (D-92)", () => {
  afterEach(() => {
    focusManager.setFocused(undefined);
    vi.useRealTimers();
    vi.restoreAllMocks();
  });

  it("học sinh nộp bài sau khi giáo viên mở menu: mở trang Chấm tự luận thì số đỏ bằng ô Chưa chấm", async () => {
    const server = { pending: 0 };
    const { router, count } = open(server);
    await waitFor(() => expect(count).toHaveBeenCalled());
    server.pending = 1;
    await act(() => router.navigate("/admin/essay-grading"));
    await waitFor(() => expect(waitingOnPage()).toBe("1"));
    expect(await badge(1)).toBeInTheDocument();
  });

  it("rời trang rồi mở lại ngay: cả hai số đều mới", async () => {
    const server = { pending: 1 };
    const { router } = open(server);
    await act(() => router.navigate("/admin/essay-grading"));
    await waitFor(() => expect(waitingOnPage()).toBe("1"));
    await act(() => router.navigate("/admin/khac"));
    server.pending = 2;
    await act(() => router.navigate("/admin/essay-grading"));
    await waitFor(() => expect(waitingOnPage()).toBe("2"));
    expect(await badge(2)).toBeInTheDocument();
  });

  it.each(["/admin/essay-grading/e1", "/admin/essay-grading/e1/students/u1"])("mở %s cũng hỏi lại số ngay", async (path) => {
    const server = { pending: 0 };
    const { router, count } = open(server);
    await waitFor(() => expect(count).toHaveBeenCalled());
    server.pending = 1;
    await act(() => router.navigate(path));
    expect(await badge(1)).toBeInTheDocument();
  });

  it("tab đang ẩn thì không hỏi", async () => {
    vi.useFakeTimers();
    const { count } = open({ pending: 1 });
    await act(() => vi.advanceTimersByTimeAsync(1_000));
    act(() => focusManager.setFocused(false));
    count.mockClear();
    await act(() => vi.advanceTimersByTimeAsync(5 * 60_000));
    expect(count).not.toHaveBeenCalled();
  });

  it("quay lại tab trình duyệt thì hỏi lại ngay", async () => {
    const server = { pending: 0 };
    const { count } = open(server);
    await waitFor(() => expect(count).toHaveBeenCalled());
    act(() => focusManager.setFocused(false));
    server.pending = 2;
    act(() => focusManager.setFocused(true));
    expect(await badge(2)).toBeInTheDocument();
  });

  it("để yên trang: số mới hiện trong vòng 1 phút, kể cả khi lần hỏi trước bị lỗi", async () => {
    vi.useFakeTimers();
    const server = { pending: 3, fails: true };
    open(server);
    await act(() => vi.advanceTimersByTimeAsync(1_000));
    expect(screen.queryByTitle(/bài chờ chấm$/)).toBeNull();
    server.fails = false;
    await act(() => vi.advanceTimersByTimeAsync(60_000));
    expect(screen.getByTitle("3 bài chờ chấm")).toHaveTextContent("3");
  });

  it.each(["TEACHER", "ASSISTANT", "TEACHING_ASSISTANT", "ADMIN"])("%s có quyền chấm thì thấy số đỏ", async (role) => {
    open({ pending: 4 }, role);
    expect(await badge(4)).toHaveTextContent("4");
  });
});
