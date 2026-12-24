import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { createMemoryRouter, RouterProvider } from "react-router";
import { ToastProvider } from "../../components/common/Feedback";
import { categoriesApi, examsApi, questionsApi } from "../../services/api";
import type { MarkdownImportQuestion, MarkdownImportResult } from "../../types/api";
import { MarkdownImportPage } from "./MarkdownImportPage";

const auth = vi.hoisted(() => ({ denied: [] as string[] }));
vi.mock("../auth/useAuth", () => ({ useAuth: () => ({ hasPermission: (p: string) => !auth.denied.includes(p) }) }));

const question = (index: number, score: number | null): MarkdownImportQuestion => ({
  index, line: index * 10, label: String(index), part: null, questionId: null, code: null, score, issues: [],
  question: {
    code: null, categoryId: null, content: `Nội dung ${index}`, contentFormat: "MARKDOWN", questionType: "SINGLE_CHOICE", answerDataType: null, explanation: null,
    theoryBasis: null, options: [], acceptedAnswers: null, correctAnswerNumber: null, numericTolerance: null, caseSensitive: false, ignoreAccent: false,
    difficulty: null, partialScoring: false, tags: null,
  },
});

const preview = (scores: (number | null)[]): MarkdownImportResult => ({
  dryRun: true, imported: false, questionSetId: null, categoryId: null, totalQuestions: scores.length, validQuestions: scores.length,
  totalScore: scores.reduce<number>((a, b) => a + (b ?? 0), 0), fileIssues: [], missingImages: [], questions: scores.map((s, i) => question(i + 1, s)),
  exam: { title: "Chuyên đề hàm số", code: null, durationMinutes: null, categoryCode: null, description: null, instructions: null },
});

/** Mở trang, chọn file, chọn "Import đề thi" và mở hộp thoại Import. */
async function openDialog(scores: (number | null)[], essays: number[] = []) {
  const result = preview(scores);
  for (const q of result.questions) if (q.question && essays.includes(q.index)) q.question.questionType = "ESSAY";
  const importMarkdown = vi.spyOn(questionsApi, "importMarkdown").mockImplementation((body) =>
    Promise.resolve(body.dryRun ? result : { ...result, dryRun: false, imported: true, questionSetId: "set1", questions: result.questions.map((q) => ({ ...q, questionId: `id${q.index}` })) }),
  );
  vi.spyOn(categoriesApi, "listAll").mockResolvedValue({ items: [], page: 1, pageSize: 100, totalCount: 0, totalPages: 0 });
  const router = createMemoryRouter([{ path: "/import", element: <MarkdownImportPage /> }, { path: "*", element: null }], { initialEntries: ["/import"] });
  render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <ToastProvider>
        <RouterProvider router={router} />
      </ToastProvider>
    </QueryClientProvider>,
  );
  const file = new File(["@format: elearning-exam/1"], "chuyen-de.md");
  file.text = () => Promise.resolve("@format: elearning-exam/1");
  fireEvent.change(screen.getByLabelText("1. File đề (.md)"), { target: { files: [file] } });
  await userEvent.click(screen.getByRole("radio", { name: /Import đề thi/ }));
  const open = screen.getByRole("button", { name: "Import" });
  await waitFor(() => expect(open).toBeEnabled());
  await userEvent.click(open);
  const dialog = within(await screen.findByRole("dialog"));
  const realImports = () => importMarkdown.mock.calls.filter(([body]) => !body.dryRun);
  return { dialog, router, realImports };
}

describe("nhập đề từ file: ba cách nhập (D-81, D-82)", () => {
  beforeEach(() => {
    auth.denied = [];
  });
  afterEach(() => void vi.restoreAllMocks());

  it("bốc ngẫu nhiên: nhập file, tạo đề, thêm quy tắc theo ngân hàng nhỏ rồi mở trang soạn", async () => {
    const create = vi.spyOn(examsApi, "create").mockResolvedValue({ id: "e1", draftVersionId: "v1" } as never);
    const addRule = vi.spyOn(examsApi, "addPoolRule").mockResolvedValue({} as never);
    const { dialog, router, realImports } = await openDialog(Array.from({ length: 20 }, () => 1));
    await userEvent.click(dialog.getByRole("radio", { name: "Tạo đề bốc ngẫu nhiên từ file này" }));
    expect(dialog.getByTestId("import-draw-summary")).toHaveTextContent("Mỗi học viên làm 10 câu, tổng 10 điểm");
    await userEvent.click(dialog.getByRole("radio", { name: /^Luyện tập/ }));
    await userEvent.click(dialog.getByRole("button", { name: "Nhập và tạo đề thi" }));

    await waitFor(() => expect(router.state.location.pathname).toBe("/admin/exams/e1/versions/v1"));
    expect(realImports()).toHaveLength(1);
    expect(realImports()[0]![0]).toMatchObject({ fileName: "chuyen-de.md", forExam: true });
    expect(create.mock.calls[0]![0]).toMatchObject({ name: "Chuyên đề hàm số", kind: "PRACTICE" });
    expect(addRule).toHaveBeenCalledExactlyOnceWith("e1", "v1", {
      categoryIds: [], tags: [], difficulties: [], questionType: null, drawCount: 10, scorePerQuestion: 1, questionSetId: "set1",
    });
  }, 20_000);

  it("đề luyện bốc theo loại câu: có dòng Tự luận và gửi quy tắc loại Tự luận (D-93)", async () => {
    const create = vi.spyOn(examsApi, "create").mockResolvedValue({ id: "e1", draftVersionId: "v1" } as never);
    const addRule = vi.spyOn(examsApi, "addPoolRule").mockResolvedValue({} as never);
    const { dialog, router } = await openDialog([1, 1, 2, 2], [3, 4]);
    await userEvent.click(dialog.getByRole("radio", { name: "Tạo đề bốc ngẫu nhiên từ file này" }));
    await userEvent.click(dialog.getByRole("radio", { name: /^Luyện tập/ }));
    expect(dialog.getByText(/^Không gồm 2 câu tự luận\. Muốn bốc tự luận/)).toBeInTheDocument();
    await userEvent.click(dialog.getByRole("radio", { name: "Theo loại câu" }));
    expect(dialog.queryByText(/^Không gồm/)).toBeNull();
    const draw = dialog.getByLabelText("Số câu bốc: Tự luận");
    await userEvent.clear(draw);
    await userEvent.type(draw, "1");
    await userEvent.click(dialog.getByRole("button", { name: "Nhập và tạo đề thi" }));

    await waitFor(() => expect(router.state.location.pathname).toBe("/admin/exams/e1/versions/v1"));
    expect(create.mock.calls[0]![0]).toMatchObject({ kind: "PRACTICE" });
    expect(addRule).toHaveBeenCalledExactlyOnceWith("e1", "v1", expect.objectContaining({ questionType: "ESSAY", drawCount: 1, scorePerQuestion: 2 }));
  }, 20_000);

  it("bốc quá số câu có hoặc thiếu điểm: báo tại dòng, khóa nút, không gửi request nhập (AC-06)", async () => {
    const { dialog, realImports } = await openDialog([0.2, 0.5, null]);
    await userEvent.click(dialog.getByRole("radio", { name: "Tạo đề bốc ngẫu nhiên từ file này" }));
    const confirm = dialog.getByRole("button", { name: "Nhập và tạo đề thi" });
    // Điểm trong file khác nhau nên ô điểm trống
    expect(dialog.getByText(/^Nhập điểm mỗi câu từ/)).toBeInTheDocument();
    expect(confirm).toBeDisabled();
    await userEvent.type(dialog.getByLabelText("Điểm mỗi câu: Cả file"), "0,2");
    expect(confirm).toBeEnabled();
    const draw = dialog.getByLabelText("Số câu bốc: Cả file");
    await userEvent.clear(draw);
    await userEvent.type(draw, "4");
    expect(dialog.getByText(/^File chỉ có 3 câu/)).toBeInTheDocument();
    expect(confirm).toBeDisabled();
    // Chia đều: 10 điểm cho 3 câu bốc ra 3,33, tổng thật 9,99
    await userEvent.clear(draw);
    await userEvent.type(draw, "3");
    await userEvent.click(dialog.getByRole("button", { name: "Chia đều theo tổng điểm" }));
    expect(dialog.getByLabelText("Điểm mỗi câu: Cả file")).toHaveValue("3,33");
    expect(dialog.getByTestId("import-draw-summary")).toHaveTextContent("tổng 9,99 điểm");
    expect(realImports()).toHaveLength(0);
  }, 20_000);

  it("tạo đề gồm tất cả câu: gửi điểm riêng từng câu, câu không ghi điểm gửi null", async () => {
    vi.spyOn(examsApi, "create").mockResolvedValue({ id: "e1", draftVersionId: "v1" } as never);
    const add = vi.spyOn(examsApi, "addScoredQuestions").mockResolvedValue({} as never);
    const { dialog, router } = await openDialog([0.2, 0.5, null]);
    expect(dialog.getByRole("radio", { name: "Tạo đề gồm tất cả câu" })).toBeChecked();
    await userEvent.click(dialog.getByRole("button", { name: "Nhập và tạo đề thi" }));
    await waitFor(() => expect(router.state.location.pathname).toBe("/admin/exams/e1"));
    expect(add).toHaveBeenCalledWith("e1", "v1", [
      { questionId: "id1", score: 0.2 }, { questionId: "id2", score: 0.5 }, { questionId: "id3", score: null },
    ]);
  }, 20_000);

  it("thêm quy tắc lỗi: báo đã nhập xong câu và mở trang soạn của đề nháp", async () => {
    vi.spyOn(examsApi, "create").mockResolvedValue({ id: "e1", draftVersionId: "v1" } as never);
    vi.spyOn(examsApi, "addPoolRule").mockRejectedValue(new Error("mất mạng"));
    const { dialog, router, realImports } = await openDialog([1, 1]);
    await userEvent.click(dialog.getByRole("radio", { name: "Tạo đề bốc ngẫu nhiên từ file này" }));
    await userEvent.click(dialog.getByRole("button", { name: "Nhập và tạo đề thi" }));
    await waitFor(() => expect(router.state.location.pathname).toBe("/admin/exams/e1/versions/v1"));
    expect(screen.getByText(/Đã nhập xong 2 câu hỏi, không cần nhập lại file/)).toBeInTheDocument();
    expect(realImports()).toHaveLength(1);
  }, 20_000);

  it("không có quyền tạo đề: chỉ còn nhập vào kho", async () => {
    auth.denied = ["Exam.Create"];
    const { dialog } = await openDialog([1]);
    expect(dialog.getAllByRole("radio")).toHaveLength(1);
    expect(dialog.getByRole("radio", { name: "Chỉ nhập vào kho" })).toBeChecked();
    expect(dialog.getByRole("button", { name: "Nhập vào ngân hàng câu hỏi" })).toBeEnabled();
  }, 20_000);
});
