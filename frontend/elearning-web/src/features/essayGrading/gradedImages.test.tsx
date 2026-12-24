import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter, Route, Routes } from "react-router";
import type { ReactNode } from "react";
import { ToastProvider } from "../../components/common/Feedback";
import i18n from "../../i18n";
import { adminApi } from "../../services/api";
import type { AdminAttemptDetail, ManualGradingItem } from "../../types/api";
import { ReviewQuestionView, type ReviewItem } from "../attempts/ReviewQuestionView";
import { AttemptAdminPage } from "../exams/ResultPages";
import { GradeCard } from "./GradeCard";

vi.mock("../auth/useAuth", () => ({ useAuth: () => ({ hasPermission: () => true }) }));

const title = () => i18n.t("answerImages.graded");
const images = [{ id: "i1", url: "/anh/goc-1", sizeBytes: 1000, order: 1 }, { id: "i2", url: "/anh/goc-2", sizeBytes: 1000, order: 2 }];
/** Chỉ trang 2 có chỗ cần chữa: `order` là số trang, không phải thứ tự trong danh sách. */
const gradedImages = [{ id: "g2", url: "/anh/chua-2", sizeBytes: 1000, order: 2 }];
const sources = (root: HTMLElement) => within(root).getAllByRole("img").map((img) => img.getAttribute("src"));

const show = (node: ReactNode, path = "/") =>
  render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <ToastProvider>
        <MemoryRouter initialEntries={[path]}>{node}</MemoryRouter>
      </ToastProvider>
    </QueryClientProvider>,
  );

afterEach(() => vi.restoreAllMocks());

describe("Bài đã chữa (D-95)", () => {
  const item = {
    attemptId: "a1", attemptQuestionId: "q1", userName: "an01", fullName: "Nguyễn An", attemptNumber: 1, questionOrder: 5,
    submittedAt: "2026-12-21T14:00:00Z", content: "Câu tự luận", contentFormat: "MARKDOWN", maxScore: 1.5, answerText: null, images,
    manualScore: 1, manualComment: null, manualGradedAt: "2026-12-22T14:00:00Z", theoryBasis: null, explanation: null, media: {},
  } as unknown as ManualGradingItem;
  const review: ReviewItem = {
    id: "q1", order: 5, content: "Câu tự luận", contentFormat: "MARKDOWN", type: "ESSAY", answerDataType: null, maxScore: 2, options: [], selectedOptions: [],
    answerText: null, correctOptions: [], acceptedAnswers: [], correctAnswerNumber: null, isCorrect: false, score: 1.5, isVoided: false,
    explanation: null, theoryBasis: null, manualComment: null, images,
  };

  it("thẻ chấm: khối riêng dưới ảnh bài làm, đúng số trang, phóng to được", async () => {
    show(<GradeCard examId="e1" item={{ ...item, gradedImages }} />);
    const block = screen.getByRole("region", { name: title() });
    expect(sources(block)).toEqual(["/anh/chua-2"]);
    expect(sources(document.body)).toEqual(["/anh/goc-1", "/anh/goc-2", "/anh/chua-2"]);
    await userEvent.click(within(block).getByRole("button", { name: i18n.t("answerImages.zoom", { page: 2 }) }));
    expect(sources(await screen.findByRole("dialog"))).toEqual(["/anh/chua-2"]);
  });

  it("trang kết quả: khối nằm ngay dưới ảnh bài làm", () => {
    render(<ReviewQuestionView q={{ ...review, gradedImages }} />);
    expect(sources(screen.getByText(title()).parentElement!)).toEqual(["/anh/chua-2"]);
    expect(sources(document.body)).toEqual(["/anh/goc-1", "/anh/goc-2", "/anh/chua-2"]);
  });

  it.each([undefined, null, []])("server không trả ảnh chữa (%j): không có khối, không để lộ là đã có ảnh", (none) => {
    show(<><GradeCard examId="e1" item={{ ...item, gradedImages: none }} /><ReviewQuestionView q={{ ...review, gradedImages: none }} /></>);
    expect(screen.queryByText(title())).toBeNull();
  });

  it("chi tiết lượt thi của giáo viên cũng hiện ảnh đã chữa", async () => {
    vi.spyOn(adminApi, "attempt").mockResolvedValue({
      attemptId: "a1", examId: "e1", examCode: "DE1", examName: "Đề 1", userName: "an01", fullName: "Nguyễn An", attemptNumber: 1, status: "SUBMITTED",
      totalScore: 1.5, maxScore: 2, percentage: 75, startedAt: "2026-12-21T13:00:00Z", submittedAt: "2026-12-21T14:00:00Z", media: {}, scoreHistories: [], events: [],
      answers: [{ ...review, attemptQuestionId: "q1", questionOrder: 1, isAnswered: true, manualScore: 1.5, options: [], gradedImages }],
    } as unknown as AdminAttemptDetail);
    show(<Routes><Route path="/admin/attempts/:attemptId" element={<AttemptAdminPage />} /></Routes>, "/admin/attempts/a1");
    expect(sources((await screen.findByText(title())).parentElement!)).toEqual(["/anh/chua-2"]);
  });
});
