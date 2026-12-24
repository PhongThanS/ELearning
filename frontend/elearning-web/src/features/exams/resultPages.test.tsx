import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { RouterProvider, createMemoryRouter } from "react-router";
import { ToastProvider } from "../../components/common/Feedback";
import { adminApi, examsApi } from "../../services/api";
import type { AdminAnswer, ResultMatrix } from "../../types/api";
import { answerState, correctAnswerText, formatQuestionTime, studentAnswerText } from "./answerText";
import { correctRateColor } from "./ResultMatrixTable";
import { ExamResultsPage } from "./ResultPages";

const auth = vi.hoisted(() => ({ granted: null as string[] | null }));
vi.mock("../auth/useAuth", () => ({ useAuth: () => ({ hasPermission: (p: string) => auth.granted === null || auth.granted.includes(p) }) }));

const page = <T,>(items: T[]) => ({ items, page: 1, pageSize: 100, totalCount: items.length, totalPages: 1 });

const matrix = {
  versionId: "v1",
  versions: [{ versionId: "v1", versionNumber: 1, resultCount: 2 }],
  questions: [
    { examQuestionId: "q1", order: 1, type: "SINGLE_CHOICE", isVoided: false, contentPreview: "Câu một", attemptCount: 2, correctCount: 1, averageTimeSeconds: 72 },
    { examQuestionId: "q2", order: 2, type: "SINGLE_CHOICE", isVoided: true, contentPreview: "Câu hai", attemptCount: 2, correctCount: 2, averageTimeSeconds: 10 },
    { examQuestionId: "q3", order: 3, type: "ESSAY", isVoided: false, contentPreview: "Câu ba", attemptCount: 1, correctCount: null, averageTimeSeconds: null },
  ],
  rows: page([
    { attemptId: "a1", userId: "u1", userName: "an01", fullName: "Nguyễn An", attemptNumber: 1, submittedAt: "2026-12-20T14:00:00Z", durationSeconds: 600, totalScore: 7.5, maxScore: 10,
      cells: [{ state: "CORRECT", timeSpentSeconds: 72 }, { state: "CORRECT", timeSpentSeconds: 10 }, { state: "ESSAY", timeSpentSeconds: 0 }] },
    { attemptId: "a2", userId: "u2", userName: "binh01", fullName: "Trần Bình", attemptNumber: 1, submittedAt: "2026-12-20T14:00:00Z", durationSeconds: 600, totalScore: 5, maxScore: 10,
      cells: [{ state: "BLANK", timeSpentSeconds: null }, { state: "WRONG", timeSpentSeconds: 9 }, null] },
  ]),
} as unknown as ResultMatrix;

function show(url = "/admin/exams/e1/results", kind = "GRADED") {
  vi.spyOn(examsApi, "get").mockResolvedValue({ id: "e1", code: "DE1", name: "Đề một", kind, retakeScoringPolicy: "HIGHEST", versions: [], publishedVersionId: null, draftVersionId: null } as never);
  vi.spyOn(examsApi, "answerKeyCorrections").mockResolvedValue([]);
  vi.spyOn(adminApi, "results").mockResolvedValue(page([]) as never);
  vi.spyOn(adminApi, "questionStats").mockResolvedValue([]);
  const load = vi.spyOn(adminApi, "resultMatrix").mockResolvedValue(matrix);
  const router = createMemoryRouter([{ path: "/admin/exams/:id/results", element: <ExamResultsPage /> }], { initialEntries: [url] });
  render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <ToastProvider>
        <RouterProvider router={router} />
      </ToastProvider>
    </QueryClientProvider>,
  );
  return load;
}

beforeEach(() => {
  auth.granted = null;
});
afterEach(() => vi.restoreAllMocks());

describe("ExamResultsPage", () => {
  it.each([
    [["Report.View", "Exam.View"], "Thống kê câu hỏi"],
    [["Exam.View"], "Sửa nội dung"],
    [["Attempt.View", "Exam.View"], "Lượt thi"],
  ])("tài khoản không có Result.View mở tab đầu tiên được xem: %j", async (granted, title) => {
    auth.granted = granted;
    vi.spyOn(adminApi, "attempts").mockResolvedValue(page([]) as never);
    show();
    expect(await screen.findByRole("tab", { name: title })).toHaveAttribute("aria-selected", "true");
    expect(screen.queryByRole("tab", { name: "Kết quả" })).not.toBeInTheDocument();
  });

  it.each(["GRADED", "PRACTICE"])("đề %s: có tab Chấm tự luận kèm số câu chờ chấm khi có quyền chấm (D-93)", async (kind) => {
    auth.granted = ["Attempt.Grade"];
    const pending = vi.spyOn(adminApi, "manualGrading").mockResolvedValue({ ...page([]), totalCount: 3 } as never);
    show("/admin/exams/e1/results?tab=essays", kind);
    expect(await screen.findByRole("tab", { name: /^Chấm tự luận\s*3$/ })).toHaveAttribute("aria-selected", "true");
    expect(pending).toHaveBeenCalledWith("e1", expect.objectContaining({ status: "PENDING" }));
  });

  it("không có quyền chấm thì đề luyện không có tab Chấm tự luận và không gọi API chấm", async () => {
    auth.granted = ["Exam.View"];
    const pending = vi.spyOn(adminApi, "manualGrading").mockResolvedValue(page([]) as never);
    show("/admin/exams/e1/results?tab=essays", "PRACTICE");
    expect(await screen.findByRole("tab", { name: "Sửa nội dung" })).toHaveAttribute("aria-selected", "true");
    expect(screen.queryByRole("tab", { name: /Chấm tự luận/ })).not.toBeInTheDocument();
    expect(pending).not.toHaveBeenCalled();
  });

  it("tự lưu điểm không tải lại bảng kết quả và lượt thi ở tab khác; quay lại tab thì có số mới (D-96)", async () => {
    const attempts = vi.spyOn(adminApi, "attempts").mockResolvedValue(page([]) as never);
    const item = {
      attemptId: "a1", attemptQuestionId: "q3", userId: "u1", userName: "an01", fullName: "Nguyễn An", attemptNumber: 1, questionOrder: 3, content: "Câu ba",
      contentFormat: "MARKDOWN", maxScore: 2, images: [], manualScore: null, manualComment: null, manualGradedAt: null, media: {},
    };
    const list = vi.spyOn(adminApi, "manualGrading").mockResolvedValue(page([item]) as never);
    const grade = vi.spyOn(adminApi, "manualGrade").mockResolvedValue({ pendingManualCount: 0, totalScore: 9, maxScore: 10, manualGradedAt: "2026-12-24T05:00:00Z" } as never);
    show();
    await userEvent.click(await screen.findByRole("tab", { name: "Lượt thi" }));
    await userEvent.click(screen.getByRole("tab", { name: /^Chấm tự luận\s*1$/ }));
    await userEvent.type(await screen.findByLabelText(/^Điểm \(tối đa/), "2");
    const before = [vi.mocked(adminApi.results).mock.calls.length, attempts.mock.calls.length, list.mock.calls.length];
    await userEvent.tab();
    await screen.findByText(/Đã lưu lúc/);
    expect(grade).toHaveBeenCalledTimes(1);
    expect([vi.mocked(adminApi.results).mock.calls.length, attempts.mock.calls.length, list.mock.calls.length]).toEqual(before);
    // Số câu chờ trên tên tab tự trừ, không hỏi server
    expect(screen.getByRole("tab", { name: "Chấm tự luận" })).toBeInTheDocument();
    await userEvent.click(screen.getByRole("tab", { name: "Kết quả" }));
    await waitFor(() => expect(adminApi.results).toHaveBeenCalledTimes(before[0]! + 1));
  });

  it("bảng học sinh × câu: ký hiệu, câu hủy, tự luận, câu không gặp, hàng tổng", async () => {
    show("/admin/exams/e1/results?tab=stats");
    const table = within(await screen.findByRole("region", { name: "Bảng học sinh theo từng câu" }));
    const cells = (name: string) => within(table.getByRole("button", { name }).closest("tr")!).getAllByRole("cell").map((c) => c.textContent);
    expect(cells("Nguyễn An").slice(1, 4)).toEqual(["✓Đúng1:12", "HHủy0:10", "TLTự luận--"]);
    expect(cells("Trần Bình").slice(1, 4)).toEqual(["–Bỏ trống--", "HHủy0:09", ""]);
    const total = within(table.getByText("Số học sinh làm đúng").closest("tr")!).getAllByRole("cell").map((c) => c.textContent);
    expect(total.slice(1, 4)).toEqual(["1/2", "", ""]);
  });

  it("thống kê từng câu vẽ công thức; công thức bị API cắt dở thì bỏ, không hiện mã $ (C3)", async () => {
    const cut = `Tính ${"a ".repeat(80)}$u_1$ và $\\frac{x`.padEnd(200, "9");
    const stat = { type: "SINGLE_CHOICE", isVoided: false, attemptCount: 2, correctCount: 1, wrongCount: 1, blankCount: 0, correctRate: 50, optionDistribution: [] };
    show("/admin/exams/e1/results?tab=stats");
    vi.spyOn(adminApi, "questionStats").mockResolvedValue([
      { ...stat, examQuestionId: "q1", order: 1, contentPreview: "Cho **dãy** $(u_n)$ có\n$u_1 = 2$" },
      { ...stat, examQuestionId: "q2", order: 2, contentPreview: cut },
      { ...stat, examQuestionId: "q3", order: 3, contentPreview: "Vé giá 5$ một lượt" },
    ] as never);
    const cell = async (n: number) => within((await screen.findByRole("columnheader", { name: "Phân bố lựa chọn" })).closest("table")!).getAllByRole("row")[n]!.children[1]!;
    const first = await cell(1);
    expect(first.querySelectorAll(".katex")).toHaveLength(2);
    expect(first.textContent).not.toMatch(/\$|\*\*/);
    const second = await cell(2);
    expect(second.querySelectorAll(".katex")).toHaveLength(1);
    expect(second.textContent).toMatch(/và…$/);
    expect(second.textContent).not.toMatch(/\$|frac/);
    expect((await cell(3)).textContent).toContain("Vé giá 5$ một lượt");
  });

  it("bấm Điểm để đổi thứ tự trên toàn bộ dữ liệu", async () => {
    const load = show("/admin/exams/e1/results?tab=stats");
    await userEvent.click(await screen.findByRole("button", { name: /^Điểm/ }));
    await waitFor(() => expect(load).toHaveBeenLastCalledWith("e1", expect.objectContaining({ sortBy: "totalScore", sortDir: "asc", page: 1 })));
  });

  it("không có Attempt.View thì tên học sinh không bấm được", async () => {
    auth.granted = ["Result.View", "Exam.View"];
    show("/admin/exams/e1/results?tab=stats");
    expect(await screen.findByText("Nguyễn An")).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Nguyễn An" })).not.toBeInTheDocument();
  });

  it("menu lượt thi theo trạng thái, buộc nộp phải có lý do", async () => {
    const attempt = { userId: "u1", fullName: "Nguyễn An", userName: "an01", attemptNumber: 1, versionNumber: 1, startedAt: "2026-12-20T14:00:00Z", expiredAt: "2026-12-20T15:00:00Z", timeExtensionMinutes: 0, totalScore: null, maxScore: 10, eventCount: 0, submittedAt: null };
    vi.spyOn(adminApi, "attempts").mockResolvedValue(page([
      { ...attempt, attemptId: "a1", status: "IN_PROGRESS" },
      { ...attempt, attemptId: "a2", fullName: "Trần Bình", status: "CANCELLED" },
    ]) as never);
    const force = vi.spyOn(adminApi, "forceSubmit").mockResolvedValue({} as never);
    show("/admin/exams/e1/results?tab=attempts");
    await userEvent.click(await screen.findByRole("button", { name: "Thao tác với Trần Bình" }));
    expect(await screen.findByRole("link", { name: "Xem bài làm" })).toHaveAttribute("href", "/admin/attempts/a2");
    expect(screen.queryByRole("button", { name: /^(Gia hạn|Buộc nộp|Hủy lượt)$/ })).not.toBeInTheDocument();
    await userEvent.keyboard("{Escape}");
    await userEvent.click(screen.getByRole("button", { name: "Thao tác với Nguyễn An" }));
    await userEvent.click(await screen.findByRole("button", { name: "Buộc nộp" }));
    const dialog = await screen.findByRole("dialog");
    await userEvent.type(within(dialog).getByRole("textbox"), "Hết giờ");
    await userEvent.click(within(dialog).getByRole("button", { name: "Xác nhận" }));
    await waitFor(() => expect(force).toHaveBeenCalledWith("a1", "Hết giờ"));
  });
});

describe("bài làm dạng chữ", () => {
  const answer = (patch: Partial<AdminAnswer>) => ({ type: "SINGLE_CHOICE", isAnswered: true, isCorrect: false, selectedOptions: [], correctOptions: [], acceptedAnswers: [], answerText: null, options: [], ...patch }) as AdminAnswer;
  const opts = (...codes: string[]) => codes.map((optionCode) => ({ optionCode, content: optionCode, isCorrect: false }));

  it("Đúng / Sai nhiều mệnh đề đọc được cả hai kiểu lưu", () => {
    const base = { type: "TRUE_FALSE" as const, options: opts("A", "B", "C"), correctOptions: ["B"] };
    expect(studentAnswerText(answer({ ...base, answerText: '{"A":true,"B":false}' }))).toBe("Đ - S - –");
    expect(studentAnswerText(answer({ ...base, selectedOptions: ["A"] }))).toBe("Đ - S - S");
    expect(correctAnswerText(answer(base))).toBe("S - Đ - S");
    expect(studentAnswerText(answer({ type: "TRUE_FALSE", options: opts("TRUE", "FALSE"), selectedOptions: ["FALSE"] }))).toBe("Sai");
  });

  it("tự luận không tính đúng sai; bỏ trống khác với sai", () => {
    expect(answerState(answer({ type: "ESSAY" }))).toBe("essay");
    expect(answerState(answer({ isAnswered: false }))).toBe("blank");
    expect(studentAnswerText(answer({ isAnswered: false }))).toBeNull();
  });

  it("thời gian và ngưỡng màu 60% / 40%", () => {
    expect([formatQuestionTime(72), formatQuestionTime(0), formatQuestionTime(null)]).toEqual(["1:12", "--", "--"]);
    expect([correctRateColor(3, 5), correctRateColor(59, 100), correctRateColor(2, 5), correctRateColor(39, 100)]).toEqual(["#16a34a", "#d97706", "#d97706", "#dc2626"]);
  });
});
