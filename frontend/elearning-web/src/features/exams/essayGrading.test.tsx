import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter } from "react-router";
import type { ReactNode } from "react";
import { ToastProvider } from "../../components/common/Feedback";
import { adminApi, studentApi } from "../../services/api";
import type { AdminAttemptDetail, AdminAttemptRow, ManualGradingItem, StudentResult } from "../../types/api";
import { ReviewQuestionView, type ReviewItem } from "../attempts/ReviewQuestionView";
import { SubmittedCard } from "../attempts/SubmittedCard";
import { AttemptAnswersModal } from "./AttemptAnswersModal";
import { ManualGradingTab } from "./ManualGradingTab";
import { SubmissionEmailCell } from "./SubmissionEmailCell";

const auth = vi.hoisted(() => ({ canGrade: true }));
vi.mock("../auth/useAuth", () => ({ useAuth: () => ({ hasPermission: () => auth.canGrade }) }));

const show = (node: ReactNode) =>
  render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <ToastProvider>
        <MemoryRouter>{node}</MemoryRouter>
      </ToastProvider>
    </QueryClientProvider>,
  );

const images = [{ id: "i1", url: "/api/attempt-images/i1?s=x", sizeBytes: 1000, order: 1 }];

beforeEach(() => {
  auth.canGrade = true;
});
afterEach(() => vi.restoreAllMocks());

describe("chấm tay tự luận (D-80)", () => {
  const item = {
    attemptId: "a1", attemptQuestionId: "q1", userName: "an01", fullName: "Nguyễn An", attemptNumber: 1, questionOrder: 5,
    submittedAt: "2026-12-21T14:00:00Z", content: "Câu tự luận", contentFormat: "MARKDOWN", maxScore: 1.5, answerText: null, images,
    manualScore: null, manualComment: null, manualGradedAt: null, theoryBasis: null, explanation: null, media: {},
  } as unknown as ManualGradingItem;

  it("bài chỉ có ảnh hiện ảnh; nhận từ 0 đến điểm tối đa, tối đa 2 chữ số thập phân (D-82)", async () => {
    vi.spyOn(adminApi, "manualGrading").mockResolvedValue({ items: [item], page: 1, pageSize: 10, totalCount: 1, totalPages: 1 });
    const grade = vi.spyOn(adminApi, "manualGrade").mockResolvedValue({ pendingManualCount: 0, totalScore: 9, maxScore: 10, manualGradedAt: "2026-12-22T14:00:00Z" } as never);
    show(<ManualGradingTab examId="e1" />);
    expect(await screen.findByRole("img", { name: "Trang 1" })).toHaveAttribute("src", images[0]!.url);

    const score = screen.getByLabelText(/^Điểm \(tối đa/);
    for (const [text, ok] of [["1,6", false], ["0,333", false], ["-1", false], ["1e0", false], ["0", true], ["0.7", true], ["1,5", true], ["1,33", true]] as const) {
      grade.mockClear();
      await userEvent.clear(score);
      await userEvent.type(score, text);
      await userEvent.tab(); // rời ô là lưu (D-96)
      expect(score.matches(".is-invalid"), text).toBe(!ok);
      if (ok) await waitFor(() => expect(grade, text).toHaveBeenCalledTimes(1));
      else expect(grade, text).not.toHaveBeenCalled();
    }
    expect(grade).toHaveBeenLastCalledWith("a1", "q1", 1.33, null, "2026-12-22T14:00:00Z");
  });

  it("xem lại bài: có điểm và ảnh khi đã chấm, ghi chờ chấm khi chưa", () => {
    const q = {
      id: "q1", order: 5, content: "Câu tự luận", contentFormat: "MARKDOWN", type: "ESSAY", answerDataType: null, maxScore: 2, options: [],
      selectedOptions: [], answerText: null, correctOptions: [], acceptedAnswers: [], correctAnswerNumber: null, isCorrect: false, score: 1.5,
      isVoided: false, explanation: null, theoryBasis: null, manualComment: "Thiếu bước cuối", images,
    } as ReviewItem;
    const { rerender } = render(<ReviewQuestionView q={q} />);
    expect(screen.getByText(/1,5/)).toBeInTheDocument();
    expect(screen.getByRole("img", { name: "Trang 1" })).toBeInTheDocument();
    expect(screen.getByText("Thiếu bước cuối")).toBeInTheDocument();
    expect(screen.queryByText("Tự luận · không tính điểm")).toBeNull();
    expect(screen.queryByText("Sai")).toBeNull();
    rerender(<ReviewQuestionView q={{ ...q, score: null }} />);
    expect(screen.queryByText(/1,5/)).toBeNull();
    expect(screen.getByText(/chờ/i)).toBeInTheDocument();
  });

  it("hộp bài làm của bảng học sinh × câu hiện ảnh và điểm chấm tay", async () => {
    vi.spyOn(adminApi, "attempt").mockResolvedValue({
      attemptId: "a1", examCode: "DE1", totalScore: 8.5, maxScore: 10, startedAt: "2026-12-21T13:00:00Z", submittedAt: "2026-12-21T14:00:00Z", media: {},
      answers: [{
        attemptQuestionId: "q1", order: 1, questionOrder: 1, content: "Câu tự luận", type: "ESSAY", answerDataType: null, maxScore: 2, selectedOptions: [],
        answerText: null, isAnswered: true, correctOptions: [], acceptedAnswers: [], correctAnswerNumber: null, isCorrect: false, score: 1.5,
        manualScore: 1.5, isVoided: false, images,
      }],
    } as unknown as AdminAttemptDetail);
    show(<AttemptAnswersModal attempt={{ attemptId: "a1", name: "Nguyễn An" }} onHide={() => undefined} />);
    expect(await screen.findByText("Tự luận: 1,5 điểm")).toBeInTheDocument();
    expect(screen.getByText("1 ảnh")).toBeInTheDocument();
    expect(screen.getByRole("img", { name: "Trang 1" })).toBeInTheDocument();
  });
});

describe("Đã nộp bài (AC-503, AC-530)", () => {
  const result = { attemptId: "a1", submittedAt: "2026-12-21T14:00:00Z", autoScore: 5.5, autoMaxScore: 7, pendingManualGrading: true } as StudentResult;

  it("điểm phần tự động chấm, chờ chấm tự luận, tải bài; không nhắc tới email", async () => {
    const download = vi.spyOn(studentApi, "submissionFile").mockResolvedValue(undefined as never);
    const { container } = show(<SubmittedCard result={result} />);
    expect(screen.getByText("Đã nộp bài")).toBeInTheDocument();
    expect(screen.getByText(/^Điểm phần tự động chấm: 5,5/)).toBeInTheDocument();
    expect(screen.getByText("Tự luận chờ giáo viên chấm")).toBeInTheDocument();
    expect(container).not.toHaveTextContent(/email/i);
    await userEvent.click(screen.getByRole("button", { name: "Tải bài làm của tôi (.md)" }));
    expect(download).toHaveBeenCalledWith("a1");
  });

  it("chính sách ẩn điểm thì không có dòng điểm", () => {
    show(<SubmittedCard result={{ ...result, autoScore: null, autoMaxScore: null }} />);
    expect(screen.queryByText(/Điểm phần tự động chấm/)).toBeNull();
  });
});

describe("Email giáo viên ở tab Lượt thi (AC-524)", () => {
  const row = (over: Partial<AdminAttemptRow>) => ({ attemptId: "a1", status: "SUBMITTED", emailStatus: "FAILED", emailErrorCode: "SMTP_TIMEOUT", ...over }) as AdminAttemptRow;

  it("gửi lỗi: ghi lý do tiếng Việt và gửi lại được", async () => {
    const resend = vi.spyOn(adminApi, "resendSubmissionEmail").mockResolvedValue({ emailStatus: "PENDING", queuedCount: 2 });
    show(<SubmissionEmailCell attempt={row({})} />);
    expect(screen.getByText("Gửi lỗi")).toBeInTheDocument();
    expect(screen.getByText("Máy chủ mail không phản hồi")).toBeInTheDocument();
    await userEvent.click(screen.getByRole("button", { name: "Gửi lại" }));
    expect(resend).toHaveBeenCalledWith("a1");
    expect(await screen.findByText("Đã xếp hàng gửi lại cho 2 giáo viên.")).toBeInTheDocument();
  });

  it("đã gửi, chưa có email, hoặc không có quyền chấm thì không có nút gửi lại", () => {
    show(<SubmissionEmailCell attempt={row({ emailStatus: "SENT", emailErrorCode: null })} />);
    expect(screen.getByText("Đã gửi")).toBeInTheDocument();
    show(<SubmissionEmailCell attempt={row({ emailStatus: null, emailErrorCode: null })} />);
    auth.canGrade = false;
    show(<SubmissionEmailCell attempt={row({})} />);
    expect(screen.queryByRole("button", { name: "Gửi lại" })).toBeNull();
  });
});
