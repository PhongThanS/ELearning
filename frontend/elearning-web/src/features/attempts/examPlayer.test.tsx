import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter, Route, Routes } from "react-router";
import { ToastProvider } from "../../components/common/Feedback";
import { studentApi } from "../../services/api";
import type { Attempt, AttemptQuestion } from "../../types/api";
import { EmbeddedExamPlayer, ExamPlayerPage } from "./ExamPlayerPage";

const question = (order: number, over: Partial<AttemptQuestion> = {}): AttemptQuestion => ({
  id: `q${order}`, order, content: `Nội dung câu ${order}`, contentFormat: "PLAIN", type: "SINGLE_CHOICE", answerDataType: null, score: 1,
  options: [{ code: "A", content: "một" }, { code: "B", content: "hai" }],
  answer: { selectedOptions: [], answerText: null, isMarkedForReview: false, clientSeq: 0 },
  ...over,
} as AttemptQuestion);

const attempt = (): Attempt => ({
  attemptId: "a1", examId: "e1", examName: "Đề thử", attemptNumber: 1, status: "IN_PROGRESS", resumed: false,
  startedAt: new Date().toISOString(), serverTime: new Date().toISOString(), expiredAt: new Date(Date.now() + 3600_000).toISOString(),
  questions: [question(1), question(2, { answer: { selectedOptions: ["A"], answerText: null, isMarkedForReview: true, clientSeq: 1 } }), question(3)],
} as Attempt);

function setup(embedded = false, over: Partial<Attempt> = {}) {
  vi.spyOn(studentApi, "attempt").mockResolvedValue({ ...attempt(), ...over });
  vi.spyOn(studentApi, "events").mockResolvedValue({ accepted: 0 });
  vi.spyOn(studentApi, "questionTimes").mockResolvedValue({ updated: 0 });
  vi.spyOn(studentApi, "saveAnswers").mockImplementation(async (_id, answers) => ({
    serverTime: new Date().toISOString(), expiredAt: new Date(Date.now() + 3600_000).toISOString(),
    answers: answers.map((a) => ({ questionId: a.questionId, clientSeq: a.clientSeq })),
  }) as never);
  const onFinished = vi.fn();
  render(
    <QueryClientProvider client={new QueryClient()}>
      <ToastProvider>
        <MemoryRouter initialEntries={["/student/attempts/a1"]}>
          <Routes>
            <Route path="/student/attempts/:attemptId" element={embedded ? <EmbeddedExamPlayer attemptId="a1" onFinished={onFinished} /> : <ExamPlayerPage />} />
            <Route path="/student/results/a1" element={<p>trang kết quả</p>} />
          </Routes>
        </MemoryRouter>
      </ToastProvider>
    </QueryClientProvider>,
  );
  return { onFinished };
}

describe("Trang làm bài", () => {
  beforeEach(() => window.sessionStorage.clear());
  afterEach(() => vi.restoreAllMocks());

  it.each([
    ["GRADED", "Không giới hạn thời gian"],
    ["PRACTICE", "Luyện tập tự do (Không giới hạn thời gian)"],
  ] as const)("đề %s không giới hạn giờ ghi đúng nhãn (BUG-D01)", async (kind, label) => {
    setup(false, { kind, expiredAt: new Date(Date.now() + 365 * 24 * 3600_000).toISOString() });
    expect(await screen.findByText(label)).toBeInTheDocument();
  });

  it.each([false, true])("danh sách câu hiện sẵn, không cần bấm nút mở (nhúng cạnh video: %s)", async (embedded) => {
    setup(embedded);
    const side = await screen.findByRole("complementary", { name: "Danh sách câu" });
    expect(screen.queryByRole("button", { name: "Danh sách câu" })).toBeNull();
    const marked = within(side).getByRole("listitem", { name: "Câu 2, Đã trả lời, Đánh dấu xem lại" });
    expect(marked).toHaveTextContent("⚑");

    await userEvent.click(marked);
    expect(screen.getByText("Nội dung câu 2")).toBeInTheDocument();
    expect(marked).toHaveAttribute("aria-current", "step");
    expect(marked).toHaveTextContent("⚑");
  });

  it("ô câu mang đủ trạng thái để tô màu; bật Đánh dấu xem lại thì ô câu đang mở có cờ (D-83)", async () => {
    setup();
    const side = await screen.findByRole("complementary", { name: "Danh sách câu" });
    const cell = (order: number) => within(side).getByRole("listitem", { name: new RegExp(`^Câu ${order},`) });
    expect(cell(1)).toHaveClass("is-current");
    expect(cell(2)).toHaveClass("is-answered", "is-marked");
    expect(cell(3)).not.toHaveClass("is-answered");
    expect(cell(3)).not.toHaveClass("is-marked");

    const mark = screen.getByRole("checkbox", { name: "Đánh dấu xem lại" });
    expect(mark.closest(".player-mark")).not.toBeNull();
    await userEvent.click(mark);
    expect(cell(1)).toHaveClass("is-current", "is-marked");
    expect(cell(1)).toHaveTextContent("⚑");
  });

  it("hộp nộp bài nhận màu của màn làm bài và chỉ nhấn con số câu còn trống (D-83)", async () => {
    setup();
    await userEvent.click(await screen.findByRole("button", { name: "Nộp bài" }));
    const dialog = await screen.findByRole("dialog");
    expect(dialog).toHaveClass("player-modal");
    expect(within(dialog).getByText("2")).toHaveClass("player-missing");
    expect(within(dialog).getByRole("button", { name: "Làm tiếp" })).toHaveClass("btn-outline-primary");
    expect(within(dialog).getByRole("button", { name: "Nộp bài" })).toHaveClass("btn-success", "btn-strong");
  });

  it("hộp nộp bài: số câu đã làm, số câu trống, câu đánh dấu; Làm tiếp thì chưa nộp", async () => {
    const submit = vi.spyOn(studentApi, "submit").mockResolvedValue({} as never);
    setup();
    await userEvent.click(await screen.findByRole("button", { name: "Nộp bài" }));
    const dialog = await screen.findByRole("dialog");
    expect(within(dialog).getByText("Nộp bài?")).toBeInTheDocument();
    expect(dialog).toHaveTextContent("Bạn đã trả lời 1/3 câu, còn 2 câu bỏ trống.");
    expect(dialog).toHaveTextContent("Còn 1 câu đang đánh dấu xem lại.");
    expect(dialog).not.toHaveTextContent(/email/i);

    await userEvent.click(within(dialog).getByRole("button", { name: "Làm tiếp" }));
    await vi.waitFor(() => expect(screen.queryByRole("dialog")).toBeNull());
    expect(submit).not.toHaveBeenCalled();

    await userEvent.click(screen.getByRole("button", { name: "Nộp bài" }));
    await userEvent.click(within(await screen.findByRole("dialog")).getByRole("button", { name: "Nộp bài" }));
    expect(await screen.findByText("trang kết quả")).toBeInTheDocument();
    expect(submit).toHaveBeenCalledTimes(1);
  });

  it("trả lời đủ thì không ghi câu bỏ trống", async () => {
    setup();
    await userEvent.click(await screen.findByRole("radio", { name: /một/ }));
    await userEvent.click(screen.getByRole("listitem", { name: /Câu 3/ }));
    await userEvent.click(screen.getByRole("radio", { name: /hai/ }));
    await userEvent.click(screen.getByRole("button", { name: "Nộp bài" }));
    const dialog = await screen.findByRole("dialog");
    expect(dialog).toHaveTextContent("Bạn đã trả lời 3/3 câu.");
    expect(dialog).not.toHaveTextContent("bỏ trống");
  });
});
