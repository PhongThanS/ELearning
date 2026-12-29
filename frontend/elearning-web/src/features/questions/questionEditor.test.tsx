import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { createMemoryRouter, RouterProvider } from "react-router";
import { ToastProvider } from "../../components/common/Feedback";
import { categoriesApi, questionsApi } from "../../services/api";
import type { QuestionDetail } from "../../types/api";
import { AuthContext, type AuthContextValue } from "../auth/useAuth";
import { QuestionEditorPage } from "./QuestionPages";

const base = {
  id: "q1", code: "Q000001", categoryId: null, difficulty: null, tags: [], partialScoring: false, content: "Thủ đô của Việt Nam?", contentFormat: "MARKDOWN",
  questionType: "FILL_IN", answerDataType: "TEXT", explanation: null, theoryBasis: null, options: [], acceptedAnswers: ["Hà Nội", "Ha Noi"],
  correctAnswerNumber: null, numericTolerance: null, caseSensitive: true, ignoreAccent: false, isActive: true, rowVersion: "AAAA", media: {},
} as unknown as QuestionDetail;

async function open(question: QuestionDetail) {
  vi.spyOn(questionsApi, "get").mockResolvedValue(question);
  const update = vi.spyOn(questionsApi, "update").mockResolvedValue(question);
  vi.spyOn(questionsApi, "duplicateCheck").mockResolvedValue({ ready: true, total: 0, matches: [] });
  vi.spyOn(categoriesApi, "listAll").mockResolvedValue({ items: [], page: 1, pageSize: 100, totalCount: 0, totalPages: 0 });
  const router = createMemoryRouter([{ path: "/admin/questions/:id", element: <QuestionEditorPage /> }, { path: "*", element: null }], { initialEntries: ["/admin/questions/q1"] });
  render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <AuthContext.Provider value={{ hasPermission: () => true } as unknown as AuthContextValue}>
        <ToastProvider>
          <RouterProvider router={router} />
        </ToastProvider>
      </AuthContext.Provider>
    </QueryClientProvider>,
  );
  await userEvent.click(await screen.findByRole("tab", { name: /Nội dung/ }));
  return update;
}

/** BUG-A07: mở tab Nội dung của câu điền chữ thì đáp án bị ép sang số, bấm Lưu nhận lỗi 400. */
describe("sửa câu điền đáp án", () => {
  afterEach(() => void vi.restoreAllMocks());

  it("câu điền chữ: sửa đề bài, đáp án chữ gửi lại nguyên vẹn", async () => {
    const update = await open(base);
    const content = screen.getByDisplayValue("Thủ đô của Việt Nam?");
    await userEvent.clear(content);
    await userEvent.type(content, "Thủ đô nước ta?");
    expect(screen.queryByLabelText(/Đáp án số/)).not.toBeInTheDocument();
    await userEvent.click(screen.getByRole("button", { name: /^Lưu/ }));
    await waitFor(() => expect(update).toHaveBeenCalled());
    expect(update.mock.calls[0]![1]).toMatchObject({
      content: "Thủ đô nước ta?", answerDataType: "TEXT", acceptedAnswers: ["Hà Nội", "Ha Noi"], correctAnswerNumber: null, numericTolerance: null, caseSensitive: true,
    });
    // Kho không còn mức điểm (D-82)
    expect(screen.queryByText(/điểm mặc định/i)).not.toBeInTheDocument();
    expect(update.mock.calls[0]![1]).not.toHaveProperty("defaultScore");
  });

  it("câu điền chữ: chủ động đổi sang đáp án số", async () => {
    const update = await open(base);
    await userEvent.click(screen.getByRole("button", { name: "Đổi sang đáp án số" }));
    await userEvent.type(screen.getByLabelText(/Đáp án số/), "3,5");
    await userEvent.click(screen.getByRole("button", { name: /^Lưu/ }));
    await waitFor(() => expect(update).toHaveBeenCalled());
    expect(update.mock.calls[0]![1]).toMatchObject({ answerDataType: "NUMBER", acceptedAnswers: [], correctAnswerNumber: 3.5 });
  });

  it("câu điền số vẫn sửa như cũ", async () => {
    const update = await open({ ...base, answerDataType: "NUMBER", acceptedAnswers: [], correctAnswerNumber: 3.5, numericTolerance: 0 });
    const answer = screen.getByLabelText(/Đáp án số/);
    expect(answer).toHaveValue("3,5");
    await userEvent.clear(answer);
    await userEvent.type(answer, "-2");
    await userEvent.click(screen.getByRole("button", { name: /^Lưu/ }));
    await waitFor(() => expect(update).toHaveBeenCalled());
    expect(update.mock.calls[0]![1]).toMatchObject({ answerDataType: "NUMBER", correctAnswerNumber: -2 });
  });
});
