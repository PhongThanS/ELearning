import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { RouterProvider, createMemoryRouter, useLocation } from "react-router";
import { ToastProvider } from "../../components/common/Feedback";
import { Permissions } from "../../constants/permissions";
import { adminApi } from "../../services/api";
import { ApiError } from "../../services/apiClient";
import type { EssayGradingOverview, EssayGradingStudents, ManualGradingItem, Paged } from "../../types/api";
import { AdminHome, EssayLinkRedirect, RequirePermission } from "../auth/guards";
import { AuthContext, type AuthContextValue } from "../auth/useAuth";
import { ManualGradingTab } from "../exams/ManualGradingTab";
import { EssayGradingExamPage, EssayGradingPage, EssayGradingStudentPage } from "./EssayGradingPages";
import { PendingEssaysBadge } from "./PendingEssaysBadge";

const auth = (permissions: string[], roles: string[] = []) =>
  ({
    status: "authenticated",
    user: { id: "t1", userName: "colan", fullName: "Cô Lan", roles, permissions },
    hasPermission: (p: string) => permissions.includes(p),
    hasRole: (r: string) => roles.includes(r),
  }) as unknown as AuthContextValue;

const Where = () => {
  const location = useLocation();
  return <p data-testid="where">{location.pathname + location.search}</p>;
};

function open(path: string, value = auth([Permissions.AttemptGrade], ["TEACHER"])) {
  const router = createMemoryRouter(
    [
      { path: "/admin", element: <AdminHome /> },
      { path: "/admin/essay-grading", element: <EssayGradingPage /> },
      { path: "/admin/essay-grading/:examId", element: <EssayGradingExamPage /> },
      { path: "/admin/essay-grading/:examId/students/:userId", element: <EssayGradingStudentPage /> },
      {
        path: "/admin/exams/:id/results",
        element: (
          <EssayLinkRedirect>
            <RequirePermission permission={Permissions.ExamView}>
              <ManualGradingTab examId="e1" />
            </RequirePermission>
          </EssayLinkRedirect>
        ),
      },
      { path: "*", element: <Where /> },
    ],
    { initialEntries: [path] },
  );
  render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false, staleTime: 30_000 } } })}>
      <ToastProvider>
        <AuthContext.Provider value={value}>
          <PendingEssaysBadge />
          <RouterProvider router={router} />
        </AuthContext.Provider>
      </ToastProvider>
    </QueryClientProvider>,
  );
  return router;
}

const paged = <T,>(items: T[], over: Partial<Paged<T>> = {}): Paged<T> => ({
  items, page: 1, pageSize: 20, totalCount: items.length, totalPages: items.length ? 1 : 0, ...over,
});

/** Máy chủ giả giữ trạng thái: An làm 2 câu tự luận chưa chấm, Bình đã chấm xong. */
function fakeServer({ seesAllClasses = false } = {}) {
  const questions = ["q1", "q2"].map(
    (id, i) =>
      ({
        attemptId: "a1", attemptQuestionId: id, userId: "u1", userName: "an01", fullName: "Nguyễn An", attemptNumber: 1, questionOrder: i + 5,
        submittedAt: "2026-12-21T14:00:00Z", content: `Câu tự luận ${i + 1}`, contentFormat: "MARKDOWN", maxScore: 1.5, answerText: null, images: [],
        manualScore: null, manualComment: null, manualGradedAt: null, theoryBasis: null, explanation: null, media: {},
      }) as unknown as ManualGradingItem,
  );
  const graded = () => questions.filter((q) => q.manualScore !== null).length;
  const pending = () => (graded() < questions.length ? 1 : 0);
  const exam = () => ({
    examId: "e1", code: "10.HK1-BTPT", name: "Đề HK1 Toán 10", endAt: "2026-12-20T16:59:00Z", submissionCount: 2, essayQuestionCount: 3, gradedCount: 2 - pending(),
  });
  vi.spyOn(adminApi, "essayGradingPendingCount").mockImplementation(async () => pending());
  const overview = vi.spyOn(adminApi, "essayGrading").mockImplementation(
    async (): Promise<EssayGradingOverview> => ({
      examCount: 1, submissionCount: 2, pendingCount: pending(), gradedCount: 2 - pending(), seesAllClasses, exams: paged([exam()]),
    }),
  );
  const students = vi.spyOn(adminApi, "essayGradingStudents").mockImplementation(async (_, q): Promise<EssayGradingStudents> => {
    const an = { userId: "u1", userName: "an01", fullName: "Nguyễn An", submittedAt: "2026-12-21T14:00:00Z", attemptCount: 2, questionCount: 2, gradedQuestionCount: graded() };
    const binh = { ...an, userId: "u2", userName: "binh02", fullName: "Trần Bình", attemptCount: 1, gradedQuestionCount: 2 };
    const rows = [an, binh].filter((s) => q!.status === "ALL" || (s.gradedQuestionCount < s.questionCount) === (q!.status === "PENDING"));
    return { ...exam(), pendingCount: pending(), students: paged(rows) };
  });
  const list = vi.spyOn(adminApi, "manualGrading").mockImplementation(async (_, q) =>
    paged(questions.filter((x) => q!.status === "ALL" || (x.manualScore === null) === (q!.status === "PENDING")).map((x) => ({ ...x }))),
  );
  const grade = vi.spyOn(adminApi, "manualGrade").mockImplementation(async (attemptId, id, score) => {
    questions.find((q) => q.attemptQuestionId === id)!.manualScore = score;
    return { attemptId, totalScore: 8, maxScore: 10, percentage: 80, passed: true, pendingManualCount: questions.length - graded() };
  });
  return { overview, students, list, grade };
}

const badge = () => screen.queryByTitle(/bài chờ chấm$/);
const saveFirst = async (score: string) => {
  await userEvent.type(screen.getAllByLabelText(/^Điểm \(tối đa/)[0]!, score);
  await userEvent.click(screen.getAllByRole("button", { name: "Lưu điểm" })[0]!);
};

afterEach(() => vi.restoreAllMocks());

describe("Chấm tự luận (D-90)", () => {
  it("trang tổng: bốn ô, bảng theo ảnh mẫu, ghi chú phạm vi lớp chủ nhiệm", async () => {
    fakeServer();
    open("/admin/essay-grading");
    const row = (await screen.findByText("Đề HK1 Toán 10")).closest("tr")!;
    expect(screen.getAllByRole("columnheader").map((h) => h.textContent)).toEqual([
      "STT", "Mã đề", "Tên đề", "Thời gian đóng", "Số học sinh nộp", "Số câu tự luận", "Số lượng đã chấm",
    ]);
    expect(within(row).getAllByRole("cell").map((c) => c.textContent)).toEqual(["1", "10.HK1-BTPT", "Đề HK1 Toán 10", "20/12/2026\u00a023:59", "2", "3", "1/2"]);
    expect([...document.querySelectorAll(".eg-stat")].map((s) => s.textContent)).toEqual(["Đề có bài nộp1", "Bài nộp2", "Chưa chấm1", "Đã chấm1"]);
    expect(screen.getByText(/Chỉ hiện học sinh các lớp bạn chủ nhiệm\./)).toBeInTheDocument();
    expect(badge()).toHaveTextContent("1");
  });

  it("quản trị thấy mọi lớp nên không có ghi chú phạm vi", async () => {
    fakeServer({ seesAllClasses: true });
    open("/admin/essay-grading");
    expect(await screen.findByText(/Chỉ tính học sinh có làm phần tự luận/)).not.toHaveTextContent("chủ nhiệm");
  });

  it("giáo viên chưa chủ nhiệm lớp nào: báo trống kèm ghi chú, không lỗi", async () => {
    fakeServer().overview.mockResolvedValue({ examCount: 0, submissionCount: 0, pendingCount: 0, gradedCount: 0, seesAllClasses: false, exams: paged([]) });
    open("/admin/essay-grading");
    expect(await screen.findByText("Chưa có bài tự luận nào được nộp.")).toBeInTheDocument();
    expect(screen.getByText(/Chỉ hiện học sinh các lớp bạn chủ nhiệm\./)).toBeInTheDocument();
  });

  it("tìm đề: gửi từ khóa sau khi ngừng gõ, về trang 1", async () => {
    const { overview } = fakeServer();
    open("/admin/essay-grading?page=1");
    await userEvent.type(await screen.findByRole("searchbox", { name: "Tìm mã đề, tên đề…" }), " toán 10 ");
    await waitFor(() => expect(overview).toHaveBeenLastCalledWith({ keyword: "toán 10", page: 1, pageSize: 20 }));
    expect(overview).toHaveBeenCalledTimes(2);
  });

  it("bấm đề → học sinh → bài; chấm hết thì số đỏ, danh sách và trang tổng đổi ngay", async () => {
    const { list, grade } = fakeServer();
    const router = open("/admin/essay-grading");
    // Bấm vào ô bất kỳ của hàng, không cần trúng tên
    await userEvent.click(await screen.findByText("1/2"));
    expect(router.state.location.pathname).toBe("/admin/essay-grading/e1");
    expect(await screen.findByText("Nguyễn An")).toBeInTheDocument();
    expect(screen.queryByText("Trần Bình")).toBeNull();
    expect(screen.getByText("0/2")).toBeInTheDocument();
    expect(screen.getByText(/2 lượt nộp/)).toBeInTheDocument();

    await userEvent.click(screen.getByRole("link", { name: "Nguyễn An" }));
    expect(await screen.findByRole("heading", { name: "Nguyễn An" })).toBeInTheDocument();
    expect(list).toHaveBeenLastCalledWith("e1", { status: "ALL", userId: "u1", page: 1, pageSize: 20 });
    expect(screen.getAllByRole("button", { name: "Lưu điểm" })).toHaveLength(2);
    // Chỉ có quyền chấm: không dẫn tới trang chi tiết lượt thi (cần Attempt.View)
    expect(screen.queryByRole("link", { name: "chi tiết lượt thi" })).toBeNull();

    // Còn câu khác chờ: số đỏ giữ nguyên, "đã chấm x / y" tăng
    await saveFirst("1,25");
    expect(grade).toHaveBeenLastCalledWith("a1", "q1", 1.25, null);
    expect(await screen.findByText(/^Đã chấm 1,25/)).toBeInTheDocument();
    expect(badge()).toHaveTextContent("1");
    await userEvent.click(screen.getByRole("link", { name: "← Đề HK1 Toán 10" }));
    expect(await screen.findByText("1/2")).toBeInTheDocument();

    // Câu cuối: em rời danh sách chờ, số đỏ tắt, trang tổng thành 2/2
    await userEvent.click(screen.getByRole("link", { name: "Nguyễn An" }));
    await screen.findAllByRole("button", { name: "Lưu điểm" });
    await userEvent.type(screen.getAllByLabelText(/^Điểm \(tối đa/)[1]!, "0");
    await userEvent.click(screen.getAllByRole("button", { name: "Lưu điểm" })[1]!);
    await waitFor(() => expect(badge()).toBeNull());
    await userEvent.click(screen.getByRole("link", { name: "← Đề HK1 Toán 10" }));
    expect(await screen.findByText("Không còn học sinh nào chờ chấm.")).toBeInTheDocument();
    await userEvent.click(screen.getByRole("link", { name: "← Chấm tự luận" }));
    expect(await screen.findByText("2/2")).toBeInTheDocument();
  });

  it("có Attempt.View thì có liên kết chi tiết lượt thi", async () => {
    fakeServer();
    open("/admin/essay-grading/e1/students/u1", auth([Permissions.AttemptGrade, Permissions.AttemptView]));
    expect((await screen.findAllByRole("link", { name: "chi tiết lượt thi" }))[0]).toHaveAttribute("href", "/admin/attempts/a1");
  });

  it("lọc học sinh theo trạng thái", async () => {
    const { students } = fakeServer();
    open("/admin/essay-grading/e1");
    await screen.findByText("Nguyễn An");
    await userEvent.click(screen.getByRole("button", { name: "Đã chấm" }));
    expect(await screen.findByText("Trần Bình")).toBeInTheDocument();
    expect(students).toHaveBeenLastCalledWith("e1", { status: "GRADED", keyword: undefined, page: 1, pageSize: 20 });
    expect(screen.queryByText("Nguyễn An")).toBeNull();
  });

  it("đề không tồn tại hoặc ngoài phạm vi: báo lỗi, có đường về trang tổng", async () => {
    fakeServer().students.mockRejectedValue(new ApiError(404, "EXAM_NOT_FOUND", "Không tìm thấy đề thi.", [], null));
    open("/admin/essay-grading/e9");
    expect(await screen.findByRole("alert")).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "← Chấm tự luận" })).toHaveAttribute("href", "/admin/essay-grading");
  });

  it("chấm từ tab trong trang đề cũng làm mới số đỏ", async () => {
    fakeServer();
    open("/admin/exams/e1/results?tab=essays", auth([Permissions.ExamView, Permissions.AttemptGrade]));
    await screen.findByText("Câu tự luận 1");
    expect(badge()).toHaveTextContent("1");
    await saveFirst("1");
    await waitFor(() => expect(screen.getAllByRole("button", { name: "Lưu điểm" })).toHaveLength(1));
    await saveFirst("1");
    await waitFor(() => expect(badge()).toBeNull());
  });

  it("tab trong trang đề: chấm xong câu cuối của trang cuối thì lùi về trang còn bài", async () => {
    const { list } = fakeServer();
    const item = (await adminApi.manualGrading("e1", { status: "ALL" })).items[0]!;
    let left = 11;
    list.mockImplementation(async (_, q) => {
      const page = Number(q!.page);
      const onPage = Math.max(0, Math.min(10, left - (page - 1) * 10));
      const items = Array.from({ length: onPage }, (_, i) => ({ ...item, attemptQuestionId: `p${page}-${i}` }));
      return paged(items, { page, pageSize: 10, totalCount: left, totalPages: Math.ceil(left / 10) });
    });
    vi.spyOn(adminApi, "manualGrade").mockImplementation(async (attemptId) => {
      left -= 1;
      return { attemptId, totalScore: 1, maxScore: 10, percentage: 10, passed: null, pendingManualCount: 0 };
    });
    open("/admin/exams/e1/results", auth([Permissions.ExamView, Permissions.AttemptGrade]));
    await userEvent.click(await screen.findByRole("button", { name: "Trang cuối" }));
    await waitFor(() => expect(screen.getAllByRole("button", { name: "Lưu điểm" })).toHaveLength(1));
    await saveFirst("1");
    await waitFor(() => expect(screen.getAllByRole("button", { name: "Lưu điểm" })).toHaveLength(10));
  });
});

describe("đường vào trang chấm (D-90)", () => {
  it("liên kết trong email: không có Exam.View thì sang trang chấm của đúng đề", async () => {
    fakeServer();
    const router = open("/admin/exams/e1/results?tab=essays");
    expect(await screen.findByText("Nguyễn An")).toBeInTheDocument();
    expect(router.state.location.pathname).toBe("/admin/essay-grading/e1");
  });

  it("tab khác, hoặc không có quyền chấm, thì vẫn bị chặn", () => {
    fakeServer();
    const router = open("/admin/exams/e1/results?tab=attempts");
    expect(screen.getByRole("alert")).toBeInTheDocument();
    expect(router.state.location.pathname).toBe("/admin/exams/e1/results");
  });

  it("trang quản trị mặc định: giáo viên vẫn vào Điểm danh, chỉ có quyền chấm thì vào Chấm tự luận", async () => {
    fakeServer();
    open("/admin", auth([Permissions.AttemptGrade, Permissions.AttendanceTake, Permissions.ZaloSend], ["TEACHER"]));
    expect(await screen.findByTestId("where")).toHaveTextContent("/admin/attendance");
    const router = open("/admin", auth([Permissions.AttemptGrade]));
    expect(router.state.location.pathname).toBe("/admin/essay-grading");
  });
});
