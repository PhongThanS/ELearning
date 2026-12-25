import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { act, fireEvent, render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import type { ReactNode } from "react";
import { createMemoryRouter, RouterProvider } from "react-router";
import i18n from "../../i18n";
import { AuthContext, type AuthContextValue } from "../../features/auth/useAuth";
import { EditContentTab } from "../../features/exams/EditContentTab";
import { MarkdownImportPage } from "../../features/questions/MarkdownImportPage";
import { QuestionEditorPage } from "../../features/questions/QuestionPages";
import { categoriesApi, examsApi, mediaApi, questionsApi } from "../../services/api";
import type { ExamDetail, MarkdownImportResult, MediaUrlMap, QuestionDetail, VersionDetail } from "../../types/api";
import { ToastProvider } from "./Feedback";
import { MarkdownView } from "./MarkdownView";
import { MediaUrls } from "./MediaUrls";

/** CS-304: MarkdownView có `memo` và dùng chung toàn hệ thống. Các ca này giữ cho nội dung vẫn đổi theo dữ liệu mới. */
const ID = "0f8fad5b-d9cb-469f-a165-70867728950e";
const IMAGE = `![hình](media:${ID})`;
const src = (name = "hình") => screen.getByRole("img", { name }).getAttribute("src");

describe("MarkdownView vẽ lại khi đầu vào đổi (CS-304)", () => {
  it("đổi nội dung, định dạng, chế độ inline", () => {
    const { container, rerender } = render(<MarkdownView content="**một** $x$" />);
    expect(container.querySelector("strong")).toHaveTextContent("một");
    rerender(<MarkdownView content="**hai** $y$" />);
    expect(container.querySelector("strong")).toHaveTextContent("hai");
    expect(container.querySelector("annotation")).toHaveTextContent("y");
    rerender(<MarkdownView content="**hai** $y$" inline />);
    expect(container.querySelector("span.md-inline")).not.toBeNull();
    rerender(<MarkdownView content="**hai** $y$" format="PLAIN" />);
    expect(container).toHaveTextContent("**hai** $y$");
    expect(container.querySelector(".katex")).toBeNull();
  });

  it("URL ảnh ký lại: qua prop media và qua MediaUrls bao ngoài", () => {
    const page = (value: MediaUrlMap | undefined, media?: MediaUrlMap) => (
      <MediaUrls value={value}><MarkdownView content={IMAGE} media={media} /></MediaUrls>
    );
    const { rerender } = render(page(undefined));
    expect(screen.queryByRole("img")).toBeNull();
    rerender(page({ [ID]: "/api/media/x?sig=1" }));
    expect(src()).toBe("/api/media/x?sig=1");
    rerender(page({ [ID]: "/api/media/x?sig=2" }));
    expect(src()).toBe("/api/media/x?sig=2");
    rerender(page({ [ID]: "/api/media/x?sig=2" }, { [ID]: "/api/media/x?sig=3" }));
    expect(src()).toBe("/api/media/x?sig=3");
    rerender(page(undefined));
    expect(screen.queryByRole("img")).toBeNull();
    expect(screen.getByText("(ảnh không hiển thị được)")).toBeInTheDocument();
  });

  it("đổi ngôn ngữ thì chữ bên trong đổi theo", async () => {
    i18n.addResourceBundle("en", "translation", { media: { unavailable: "(image unavailable)" } });
    try {
      render(<MarkdownView content={IMAGE} />);
      expect(screen.getByText("(ảnh không hiển thị được)")).toBeInTheDocument();
      await act(() => i18n.changeLanguage("en"));
      expect(screen.getByText("(image unavailable)")).toBeInTheDocument();
    } finally {
      await act(() => i18n.changeLanguage("vi"));
      i18n.removeResourceBundle("en", "translation");
    }
  });
});

function show(element: ReactNode, path = "/") {
  const router = createMemoryRouter([{ path: "/", element }, { path: "/admin/questions/:id", element }, { path: "*", element: null }], { initialEntries: [path] });
  return render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <AuthContext.Provider value={{ hasPermission: () => true } as unknown as AuthContextValue}>
        <ToastProvider><RouterProvider router={router} /></ToastProvider>
      </AuthContext.Provider>
    </QueryClientProvider>,
  );
}

const noCategories = () => vi.spyOn(categoriesApi, "listAll").mockResolvedValue({ items: [], page: 1, pageSize: 100, totalCount: 0, totalPages: 0 });

describe("màn soạn và nhập đề vẫn cập nhật bản xem trước (CS-304)", () => {
  afterEach(() => void vi.restoreAllMocks());

  it("soạn câu hỏi: gõ chữ, chèn ảnh, xóa ảnh, tắt Markdown đều hiện ngay ở Xem trước", async () => {
    vi.spyOn(questionsApi, "get").mockResolvedValue({
      id: "q1", code: "Q1", categoryId: null, difficulty: null, tags: [], partialScoring: false, content: "Đề cũ $a$", contentFormat: "MARKDOWN",
      questionType: "SINGLE_CHOICE", answerDataType: null, explanation: null, theoryBasis: null, acceptedAnswers: [], correctAnswerNumber: null,
      options: [{ optionCode: "A", content: "$m$", isCorrect: true, displayOrder: 0 }, { optionCode: "B", content: "$n$", isCorrect: false, displayOrder: 1 }],
      numericTolerance: null, caseSensitive: false, ignoreAccent: false, isActive: true, rowVersion: "AAAA", media: {},
    } as unknown as QuestionDetail);
    noCategories();
    vi.spyOn(questionsApi, "tags").mockResolvedValue([]);
    vi.spyOn(mediaApi, "upload").mockResolvedValue({ id: ID.toUpperCase(), url: "/api/media/moi?sig=1", markdown: `![](media:${ID})` } as never);
    const { container } = show(<QuestionEditorPage />, "/admin/questions/q1");
    const preview = () => container.querySelector(".tab-pane .border.rounded.p-3.bg-white")!;

    await userEvent.click(await screen.findByRole("tab", { name: /Nội dung/ }));
    fireEvent.change(screen.getByDisplayValue("Đề cũ $a$"), { target: { value: "Đề mới $b$" } });
    expect(preview()).toHaveTextContent("Đề mới");
    expect(preview().querySelector("annotation")).toHaveTextContent("b");
    expect(preview()).not.toHaveTextContent("Đề cũ");

    const file = new File([new Uint8Array([1])], "a.png", { type: "image/png" });
    const picker = screen.getByLabelText("Chèn ảnh vào đề bài").parentElement!.querySelector('input[type="file"]')!;
    fireEvent.change(picker, { target: { files: [file] } });
    await waitFor(() => expect(preview().querySelector("img")).toHaveAttribute("src", "/api/media/moi?sig=1"));

    await userEvent.click(screen.getByTitle("Xóa ảnh này"));
    expect(preview().querySelector("img")).toBeNull();

    await userEvent.click(screen.getByLabelText(/Dùng Markdown/));
    expect(preview()).toHaveTextContent("Đề mới $b$");
  }, 20_000);

  it("nhập đề từ .md: thêm ảnh sau khi mở file thì ảnh hiện; thay ảnh cùng tên và sửa câu thì xem trước đổi theo", async () => {
    vi.stubGlobal("FileReader", class {
      result = ""; onload: (() => void) | null = null; onerror = null;
      readAsDataURL(file: File) { this.result = `data:image/png;base64,${file.size}`; queueMicrotask(() => this.onload?.()); }
    });
    noCategories();
    // Server giả: nội dung câu là dòng ngay sau "@content:" của file vừa gửi
    vi.spyOn(questionsApi, "importMarkdown").mockImplementation(({ markdown }) => Promise.resolve({
      dryRun: true, imported: false, questionSetId: null, categoryId: null, totalQuestions: 1, validQuestions: 1, totalScore: 1, fileIssues: [], missingImages: [],
      questions: [{
        index: 1, line: 2, label: "1", part: null, questionId: null, code: null, score: 1, issues: [],
        question: {
          code: null, categoryId: null, content: markdown.split("@content:\n")[1]!.split("\n")[0]!, contentFormat: "MARKDOWN", questionType: "SINGLE_CHOICE",
          answerDataType: null, explanation: null, theoryBasis: null, options: [], acceptedAnswers: null, correctAnswerNumber: null, numericTolerance: null,
          caseSensitive: false, ignoreAccent: false, difficulty: null, partialScoring: false, tags: null,
        },
      }],
      exam: { title: "T", code: null, durationMinutes: null, categoryCode: null, description: null, instructions: null },
    } as unknown as MarkdownImportResult));
    show(<MarkdownImportPage />);
    const text = "@format: elearning-exam/1\n@question: 1\n@content:\nCâu gốc ![hình](h1.png)\n";
    const md = new File([text], "de.md");
    md.text = () => Promise.resolve(text);
    fireEvent.change(screen.getByLabelText("1. File đề (.md)"), { target: { files: [md] } });
    expect(await screen.findByText(/Câu gốc/)).toBeInTheDocument();
    expect(screen.queryByRole("img", { name: "hình" })).toBeNull();

    const pick = (bytes: number) => fireEvent.change(screen.getByLabelText(/^2\. Hình trong đề/), { target: { files: [new File([new Uint8Array(bytes)], "h1.png", { type: "image/png" })] } });
    pick(3);
    await waitFor(() => expect(src()).toBe("data:image/png;base64,3"));
    pick(7);
    await waitFor(() => expect(src()).toBe("data:image/png;base64,7"));

    await userEvent.click(screen.getByRole("button", { name: "Sửa câu 1" }));
    fireEvent.change(screen.getByLabelText(/^Nội dung câu 1/), { target: { value: "@question: 1\n@content:\nCâu đã sửa $z$" } });
    await userEvent.click(screen.getByRole("button", { name: /Lưu và kiểm tra lại/ }));
    expect(await screen.findByText(/Câu đã sửa/)).toBeInTheDocument();
    expect(screen.queryByText(/Câu gốc/)).toBeNull();
    vi.unstubAllGlobals();
  }, 20_000);

  it("sửa chữ của đề đang phát hành: bản vẽ công thức dưới ô nhập đổi theo từng lần gõ", async () => {
    vi.spyOn(examsApi, "version").mockResolvedValue({
      id: "v1", versionNumber: 1, status: "PUBLISHED", shuffleQuestions: false, shuffleOptions: false, poolRules: [], media: {}, questionCount: 1, maxScore: 1, durationMinutes: 45,
      questions: [{
        id: "q1", order: 1, sourceQuestionId: null, sourceCode: null, sourceChanged: false, content: "Tính $a$", contentFormat: "MARKDOWN", questionType: "ESSAY",
        answerDataType: null, score: 1, isVoided: false, options: [], acceptedAnswers: [], correctAnswerNumber: null, numericTolerance: null, poolRuleId: null,
      }],
    } as unknown as VersionDetail);
    const exam = {
      id: "e1", code: "DE1", name: "Đề", status: "PUBLISHED", publishedVersionId: "v1", draftVersionId: null, versions: [{ id: "v1", versionNumber: 1, status: "PUBLISHED" }],
    } as unknown as ExamDetail;
    const { container } = show(<EditContentTab exam={exam} />);
    const input = await screen.findByDisplayValue("Tính $a$");
    fireEvent.change(input, { target: { value: "Tính $b+c$" } });
    expect(container.querySelector(".ed-preview annotation")).toHaveTextContent("b+c");
  });
});
