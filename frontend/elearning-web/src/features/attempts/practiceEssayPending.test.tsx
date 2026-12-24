import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter, Route, Routes } from "react-router";
import { ToastProvider } from "../../components/common/Feedback";
import i18n from "../../i18n";
import { studentApi } from "../../services/api";
import type { Attempt, ReviewQuestion, StudentAttemptSummary, StudentExamDetail, StudentHistoryItem, StudentResult } from "../../types/api";
import { ExamPlayerPage } from "./ExamPlayerPage";
import { HistoryPage, ResultPage, StudentExamDetailPage } from "./StudentPages";

const EXAM = "01a2a26e-3231-7b3b-b2c1-3e85eb6cc0df";

/** Lượt luyện chờ chấm, đúng như server trả: không có tổng điểm, không có phần xem lại, có điểm phần tự chấm. */
const pending: StudentResult = {
  attemptId: "a2", examId: EXAM, examName: "Đề luyện VD", attemptNumber: 2, status: "SUBMITTED", submitReason: "STUDENT",
  startedAt: "2026-12-24T01:00:00Z", submittedAt: "2026-12-24T02:00:00Z", durationSeconds: 3600,
  scoreVisible: false, totalScore: null, maxScore: null, percentage: null, correctCount: null, totalQuestion: 2, passed: null,
  reviewAvailable: false, reviewAvailableAt: null, questions: null, pendingManualGrading: true, media: {}, autoScore: 6, autoMaxScore: 7,
};

const essay = (score: number, over: Partial<ReviewQuestion> = {}): ReviewQuestion => ({
  id: "q1", order: 1, content: "Trình bày lời giải", contentFormat: "PLAIN", type: "ESSAY", answerDataType: null, options: [], selectedOptions: [],
  answerText: "Bài làm", isCorrect: score === 3, isVoided: false, score, maxScore: 3, explanation: null, ...over,
} as unknown as ReviewQuestion);

const scored = (essayScore: number, over: Partial<ReviewQuestion> = {}): StudentResult => ({
  ...pending, scoreVisible: true, totalScore: 6 + essayScore, maxScore: 10, percentage: (6 + essayScore) * 10, correctCount: 1, passed: true,
  reviewAvailable: true, questions: [essay(essayScore, over)], pendingManualGrading: false,
});

function open(path: string) {
  render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <ToastProvider>
        <MemoryRouter initialEntries={[path]}>
          <Routes>
            <Route path="/student/results/:attemptId" element={<ResultPage />} />
            <Route path="/student/exams/:examId" element={<StudentExamDetailPage />} />
            <Route path="/student/history" element={<HistoryPage />} />
            <Route path="/student/attempts/:attemptId" element={<ExamPlayerPage />} />
          </Routes>
        </MemoryRouter>
      </ToastProvider>
    </QueryClientProvider>,
  );
}

function openResult(result: StudentResult) {
  vi.spyOn(studentApi, "result").mockResolvedValue(result);
  vi.spyOn(studentApi, "questionReports").mockResolvedValue([]);
  open("/student/results/a2");
}

describe("đề luyện có câu tự luận do giáo viên chấm (D-93)", () => {
  beforeEach(() => window.sessionStorage.clear());
  afterEach(() => vi.restoreAllMocks());

  it("chờ chấm: có điểm phần tự chấm, chưa có tổng điểm, chưa xem lại được bài", async () => {
    openResult(pending);
    expect(await screen.findByText("Tự luận chờ giáo viên chấm")).toBeInTheDocument();
    expect(screen.getByText("Điểm phần tự động chấm: 6 / 7")).toBeInTheDocument();
    expect(screen.getByText(i18n.t("result.pendingManual"))).toBeInTheDocument();
    expect(screen.queryByText("Tỉ lệ")).toBeNull();
    expect(screen.queryByText("Đạt")).toBeNull();
    expect(screen.queryByText("Chưa đạt")).toBeNull();
    expect(screen.queryByText(i18n.t("result.reviewDetail"))).toBeNull();
    expect(screen.queryByText("Trình bày lời giải")).toBeNull();
    expect(screen.queryByRole("button", { name: i18n.t("result.practiceSimilar") })).toBeNull();
  });

  it("chấm xong: có tổng điểm và xem lại được bài kèm nhận xét", async () => {
    openResult(scored(2.5, { manualComment: "Thiếu kết luận" }));
    expect(await screen.findByText("8,5 / 10")).toBeInTheDocument();
    expect(screen.getByText("Đạt")).toBeInTheDocument();
    expect(screen.getByText("Trình bày lời giải")).toBeInTheDocument();
    expect(screen.getByText("Tự luận · 2,5/3 điểm")).toBeInTheDocument();
    expect(screen.getByText("Thiếu kết luận")).toBeInTheDocument();
    expect(screen.queryByText("Tự luận chờ giáo viên chấm")).toBeNull();
    expect(screen.queryByText(i18n.t("result.pendingManual"))).toBeNull();
  });

  it("bỏ trống hết tự luận: có điểm và xem lại ngay, tự luận 0 điểm", async () => {
    openResult(scored(0, { answerText: null }));
    expect(await screen.findByText("6 / 10")).toBeInTheDocument();
    expect(screen.getByText("Tự luận · 0/3 điểm")).toBeInTheDocument();
    expect(screen.queryByText("Tự luận chờ giáo viên chấm")).toBeNull();
  });

  it("lịch sử thi: lượt luyện chờ chấm ghi Đang chấm, có Xem kết quả, chưa có Luyện câu sai", async () => {
    const item: StudentHistoryItem = {
      attemptId: "a2", examId: EXAM, examCode: "DL1", examName: "Đề luyện VD", attemptNumber: 2, status: "SUBMITTED",
      startedAt: pending.startedAt, submittedAt: pending.submittedAt, scoreVisible: false, totalScore: null, maxScore: null,
      percentage: null, passed: null, pendingManualGrading: true,
    };
    vi.spyOn(studentApi, "history").mockImplementation(async (q) => {
      const items = (q as { kind: string }).kind === "PRACTICE" ? [item] : [];
      return { items, page: 1, pageSize: 20, totalCount: items.length, totalPages: items.length };
    });
    open("/student/history");
    const row = within((await screen.findByText("Đề luyện VD")).closest("tr")!);
    expect(row.getByText("Đang chấm")).toHaveClass("b-orange");
    expect(row.getByRole("link", { name: "Xem kết quả" })).toHaveAttribute("href", "/student/results/a2");
    expect(row.queryByRole("button", { name: "Luyện câu sai" })).toBeNull();
  });

  it("trang đề: lượt chờ chấm ghi Đang chấm, lượt trước vẫn có điểm, vẫn làm lại được", async () => {
    const attempt = (n: number, over: Partial<StudentAttemptSummary>): StudentAttemptSummary => ({
      attemptId: `a${n}`, attemptNumber: n, status: "SUBMITTED", startedAt: pending.startedAt, expiredAt: pending.startedAt, submittedAt: pending.submittedAt,
      scoreVisible: true, totalScore: 7, maxScore: 10, percentage: 70, passed: true, pendingManualGrading: false, ...over,
    });
    vi.spyOn(studentApi, "exam").mockResolvedValue({
      examId: EXAM, slug: null, code: "DL1", name: "Đề luyện VD", kind: "PRACTICE", startAt: null, endAt: null, durationMinutes: 0, questionCount: 2,
      maxAttempts: 0, usedAttempts: 2, remainingAttempts: 1, inProgressAttemptId: null, officialScore: 7, availability: "AVAILABLE",
      description: null, instructions: null, maxScore: 10, passPercentage: null,
      attempts: [attempt(2, { scoreVisible: false, totalScore: null, maxScore: null, percentage: null, passed: null, pendingManualGrading: true }), attempt(1, {})],
    } as StudentExamDetail);
    open(`/student/exams/${EXAM}`);
    expect(await screen.findByText("Đang chấm")).toBeInTheDocument();
    expect(screen.getByText("7 / 10")).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Bắt đầu làm bài" })).toBeEnabled();
  });

  it.each([[3, true], [0, false]] as const)("hộp nộp bài đề luyện, câu tự luận %s điểm: nhắc giáo viên chấm = %s", async (score, reminded) => {
    vi.spyOn(studentApi, "attempt").mockResolvedValue({
      attemptId: "a2", examId: EXAM, examName: "Đề luyện VD", kind: "PRACTICE", attemptNumber: 2, status: "IN_PROGRESS", resumed: false,
      startedAt: new Date().toISOString(), serverTime: new Date().toISOString(), expiredAt: new Date(Date.now() + 365 * 24 * 3600_000).toISOString(),
      questions: [{
        id: "q1", order: 1, content: "Trình bày lời giải", contentFormat: "PLAIN", type: "ESSAY", answerDataType: null, score, options: [], images: [],
        answer: { selectedOptions: [], answerText: null, isMarkedForReview: false, clientSeq: 0 },
      }],
    } as unknown as Attempt);
    vi.spyOn(studentApi, "events").mockResolvedValue({ accepted: 0 });
    vi.spyOn(studentApi, "questionTimes").mockResolvedValue({ updated: 0 });
    open("/student/attempts/a2");
    await screen.findByText("Trình bày lời giải");
    await userEvent.click(screen.getByRole("button", { name: "Nộp bài" }));
    const dialog = within(await screen.findByRole("dialog"));
    expect(dialog.queryAllByText("Phần tự luận sẽ được giáo viên chấm.")).toHaveLength(reminded ? 1 : 0);
  });
});
