import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { act, render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter, Route, Routes } from "react-router";
import { ToastProvider } from "../../components/common/Feedback";
import { studentApi } from "../../services/api";
import type { Attempt, AttemptQuestion } from "../../types/api";
import { mediaUrlsIn } from "../../components/common/MediaUrls";
import { ExamPlayerPage } from "./ExamPlayerPage";

// Đếm số lần dựng Markdown + công thức: phần nặng nhất của trang làm bài
const markdown = vi.hoisted(() => ({ renders: 0 }));
vi.mock("react-markdown", () => ({
  default: ({ children }: { children: string }) => {
    markdown.renders += 1;
    return <span>{children}</span>;
  },
}));

const question = (order: number): AttemptQuestion => ({
  id: `q${order}`, order, content: `Nội dung câu ${order}`, contentFormat: "MARKDOWN", type: "SINGLE_CHOICE", answerDataType: null, score: 1,
  options: [{ code: "A", content: `một ${order}` }, { code: "B", content: `hai ${order}` }],
  answer: { selectedOptions: [], answerText: null, isMarkedForReview: false, clientSeq: 0 },
} as unknown as AttemptQuestion);

type SaveResponse = Awaited<ReturnType<typeof studentApi.saveAnswers>>;

function setup(expiresInMs = 3600_000) {
  const expiredAt = new Date(Date.now() + expiresInMs).toISOString();
  vi.spyOn(studentApi, "attempt").mockResolvedValue({
    attemptId: "a1", examId: "e1", examName: "Đề thử", attemptNumber: 1, status: "IN_PROGRESS", kind: "GRADED", resumed: false,
    startedAt: new Date().toISOString(), serverTime: new Date().toISOString(), expiredAt, questions: [question(1), question(2)],
  } as unknown as Attempt);
  vi.spyOn(studentApi, "events").mockResolvedValue({ accepted: 0 });
  vi.spyOn(studentApi, "questionTimes").mockResolvedValue({ updated: 0 });
  const pending: (() => void)[] = [];
  const save = vi.spyOn(studentApi, "saveAnswers").mockImplementation((_id, answers) => new Promise((resolve) => {
    pending.push(() => resolve({
      serverTime: new Date().toISOString(), expiredAt, answers: answers.map((a) => ({ questionId: a.questionId, applied: true, clientSeq: a.clientSeq })),
    } as SaveResponse));
  }));
  render(
    <QueryClientProvider client={new QueryClient()}>
      <ToastProvider>
        <MemoryRouter initialEntries={["/student/attempts/a1"]}>
          <Routes>
            <Route path="/student/attempts/:attemptId" element={<ExamPlayerPage />} />
            <Route path="/student/results/a1" element={<p>trang kết quả</p>} />
          </Routes>
        </MemoryRouter>
      </ToastProvider>
    </QueryClientProvider>,
  );
  return { save, respond: () => act(async () => pending.splice(0).forEach((r) => r())) };
}

describe("Trang làm bài phản hồi ngay, lưu chạy ngầm", () => {
  beforeEach(() => window.sessionStorage.clear());
  afterEach(() => vi.restoreAllMocks());

  it("chọn đáp án, lưu xong và đồng hồ chạy đều không dựng lại nội dung câu hỏi", async () => {
    const { save, respond } = setup();
    const option = await screen.findByRole("radio", { name: /một 1/ });
    const before = markdown.renders;

    await userEvent.click(option);
    expect(option).toBeChecked();
    await waitFor(() => expect(save).toHaveBeenCalledTimes(1));
    await respond();
    await act(() => new Promise((r) => setTimeout(r, 1100)));
    expect(markdown.renders).toBe(before);
    // Lưu bình thường thì không hiện nhãn trạng thái
    expect(screen.queryByText(/Đã lưu|Đang lưu|Chưa lưu/)).toBeNull();
  });

  it("server chưa trả lời vẫn sang câu khác và chọn tiếp được; câu sau được gửi khi lần lưu trước xong", async () => {
    const { save, respond } = setup();
    await userEvent.click(await screen.findByRole("radio", { name: /một 1/ }));
    await waitFor(() => expect(save).toHaveBeenCalledTimes(1));

    const side = screen.getByRole("complementary", { name: "Danh sách câu" });
    await userEvent.click(within(side).getByRole("listitem", { name: /^Câu 2,/ }));
    const second = screen.getByRole("radio", { name: /hai 2/ });
    await userEvent.click(second);
    expect(second).toBeChecked();

    await respond();
    await waitFor(() => expect(save).toHaveBeenCalledTimes(2));
    expect(save.mock.calls[1]![1]).toEqual([expect.objectContaining({ questionId: "q2", selectedOptions: ["B"] })]);
    await respond();
    expect(screen.queryByText(/Chưa lưu/)).toBeNull();
  });

  it("tải trước chỉ lấy hình có trong nội dung các câu kế tiếp", () => {
    const media = { "aa-1": "/api/media/aa-1?s=1", "bb-2": "/api/media/bb-2?s=2" };
    expect(mediaUrlsIn(["đề ![](media:AA-1)", "không hình"], media)).toEqual(["/api/media/aa-1?s=1"]);
    expect(mediaUrlsIn(["không hình"], media)).toEqual([]);
  });

  it("lưu lỗi thì báo chưa lưu, không báo đang lưu mãi", async () => {
    const { save } = setup();
    save.mockRejectedValue(new Error("lỗi"));
    await userEvent.click(await screen.findByRole("radio", { name: /một 1/ }));
    expect(await screen.findByText("Chưa lưu — đang thử lại", undefined, { timeout: 2000 })).toBeInTheDocument();
  });

  it("hết giờ thì gửi nốt đáp án chưa lưu rồi tự nộp", async () => {
    const { save, respond } = setup(1500);
    const submit = vi.spyOn(studentApi, "submit").mockResolvedValue({} as never);
    await userEvent.click(await screen.findByRole("radio", { name: /một 1/ }));
    await waitFor(() => expect(save).toHaveBeenCalled());
    await act(() => new Promise((r) => setTimeout(r, 1700)));
    expect(submit).not.toHaveBeenCalled();
    await respond();
    await waitFor(() => expect(submit).toHaveBeenCalledTimes(1));
    expect(await screen.findByText("trang kết quả")).toBeInTheDocument();
  });
});
