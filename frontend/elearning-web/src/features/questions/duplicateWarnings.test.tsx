import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { act, fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { createMemoryRouter, RouterProvider } from "react-router";
import { ToastProvider } from "../../components/common/Feedback";
import i18n from "../../i18n";
import { categoriesApi, questionsApi } from "../../services/api";
import { fail, fakeServer, ok, type FakeReply } from "../../test/fakeServer";
import type { MarkdownImportQuestion, MarkdownImportResult, QuestionDetail, QuestionImportResult, QuestionMatch } from "../../types/api";
import { AuthContext, type AuthContextValue } from "../auth/useAuth";
import { duplicateText } from "./duplicateCheck";
import { MarkdownImportPage } from "./MarkdownImportPage";
import { QuestionImportDialog } from "./QuestionImportDialog";
import { QuestionEditorPage } from "./QuestionPages";

const bank = (patch: Partial<QuestionMatch> = {}): QuestionMatch => ({
  source: "BANK", questionId: "q9", code: "12.HS-01-000009", isActive: true, fileIndex: null, kind: "EXACT", imageCheck: "NONE", ...patch,
});
const inFile = (fileIndex: number, patch: Partial<QuestionMatch> = {}) => bank({ source: "FILE", questionId: null, code: null, isActive: null, fileIndex, ...patch });

function show(path: string, element: React.ReactNode, denied: string[] = []) {
  const router = createMemoryRouter([{ path, element }, { path: "*", element: <div>Trang khác</div> }], { initialEntries: [path.replace(":id", "q1")] });
  render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <ToastProvider>
        <AuthContext.Provider value={{ hasPermission: (p: string) => !denied.includes(p) } as unknown as AuthContextValue}>
          <RouterProvider router={router} />
        </AuthContext.Provider>
      </ToastProvider>
    </QueryClientProvider>,
  );
  return router;
}

const emptyPage = { items: [], page: 1, pageSize: 100, totalCount: 0, totalPages: 0 };

afterEach(() => void vi.restoreAllMocks());

describe("câu chữ cảnh báo trùng (D-104)", () => {
  const text = (match: QuestionMatch) => duplicateText(i18n.t, match, (n) => i18n.t("duplicates.ref.row", { value: n }));
  it.each([
    [bank(), "Giống hệt câu 12.HS-01-000009."],
    [bank({ isActive: false }), "Giống hệt câu 12.HS-01-000009 (đang tắt)."],
    [bank({ kind: "ANSWER_CONFLICT" }), "Giống câu 12.HS-01-000009 nhưng khác đáp án. Kiểm tra lại đáp án."],
    [bank({ kind: "SAME_FORM" }), "Cùng dạng với câu 12.HS-01-000009, chỉ khác số liệu."],
    [bank({ imageCheck: "UNKNOWN" }), "Lời giống câu 12.HS-01-000009, chưa so được hình."],
    [inFile(7), "Giống dòng 7 trong file này."],
    [bank({ kind: "CASE_ONLY" }), "Giống câu 12.HS-01-000009, chỉ khác chữ hoa, chữ thường."],
    [bank({ kind: "CASE_ONLY", imageCheck: "UNKNOWN" }), "Lời giống câu 12.HS-01-000009, chỉ khác chữ hoa, chữ thường, chưa so được hình."],
    [inFile(7, { kind: "CASE_ONLY" }), "Giống dòng 7 trong file này, chỉ khác chữ hoa, chữ thường."],
  ])("%#: %o", (match, expected) => expect(text(match)).toBe(expected));

  it("soạn tay: câu chỉ khác hoa thường nhắc so kỹ trước khi lưu (AC-51)", () => {
    expect(duplicateText(i18n.t, bank({ kind: "CASE_ONLY" }))).toBe("Giống câu 12.HS-01-000009, chỉ khác chữ hoa, chữ thường. So kỹ trước khi lưu.");
  });
});

describe("soạn câu: kiểm tra trùng trước khi lưu", () => {
  const question = {
    id: "q1", code: "Q000001", categoryId: null, difficulty: null, tags: [], partialScoring: false, content: "Thủ đô của Việt Nam?", contentFormat: "MARKDOWN",
    questionType: "FILL_IN", answerDataType: "TEXT", explanation: null, theoryBasis: null, options: [], acceptedAnswers: ["Hà Nội"],
    correctAnswerNumber: null, numericTolerance: null, caseSensitive: false, ignoreAccent: false, isActive: true, rowVersion: "AAAA", media: {},
  } as unknown as QuestionDetail;

  let server: ReturnType<typeof fakeServer>;
  const saves = () => server.calls.filter((c) => c.method === "put");
  const sentContent = () => (JSON.parse(String(saves()[0]!.data)) as { content: string }).content;

  /** Chạy qua Axios thật để thời gian chờ và lỗi HTTP đúng như lúc dùng. */
  async function open(check: FakeReply | Promise<FakeReply>, denied: string[] = [], saving?: Promise<FakeReply>) {
    server = fakeServer((config) => {
      if (config.url?.endsWith("/duplicate-check")) return check;
      if (config.method === "put" && saving) return saving;
      if (config.url === "/questions/q1") return ok(question);
      return ok(config.url === "/questions/tags" ? [] : emptyPage);
    });
    const router = show("/admin/questions/:id/edit", <QuestionEditorPage />, denied);
    await userEvent.click(await screen.findByRole("tab", { name: /Nội dung/ }));
    const content = screen.getByLabelText("Nội dung", { selector: "textarea" });
    await userEvent.type(content, " Sửa");
    return { router, content };
  }
  const clickSave = () => userEvent.click(screen.getByRole("button", { name: "Lưu" }));
  afterEach(() => server.restore());

  it("không giống câu nào: lưu luôn, API kiểm tra nhận đúng câu đang sửa", async () => {
    await open(ok({ ready: true, total: 0, matches: [] }));
    await clickSave();
    await waitFor(() => expect(saves()).toHaveLength(1));
    expect(server.urls()).toContain("/questions/q1/duplicate-check");
    expect(screen.queryByRole("dialog")).toBeNull();
  });

  it("trùng hoàn toàn: Quay lại sửa không lưu và giữ nội dung; Vẫn lưu thì lưu được (AC-11)", async () => {
    const { content } = await open(ok({ ready: true, total: 7, matches: [bank(), bank({ questionId: "q8", code: "Q8", kind: "ANSWER_CONFLICT" })] }));
    await clickSave();
    const dialog = within(await screen.findByRole("dialog", { name: "Câu này đã có trong ngân hàng" }));
    expect(dialog.getByText(/Giống hệt câu 12\.HS-01-000009\./)).toBeInTheDocument();
    expect(dialog.getByText(/Giống câu Q8 nhưng khác đáp án/)).toBeInTheDocument();
    expect(dialog.getByText("Và 5 câu khác.")).toBeInTheDocument();
    expect(dialog.getByRole("link", { name: "Mở câu Q8" })).toHaveAttribute("target", "_blank");
    await userEvent.click(dialog.getByRole("button", { name: "Quay lại sửa" }));
    await waitFor(() => expect(screen.queryByRole("dialog")).toBeNull());
    expect(saves()).toHaveLength(0);
    expect(content).toHaveValue("Thủ đô của Việt Nam? Sửa");

    await clickSave();
    await userEvent.click(await screen.findByRole("button", { name: "Vẫn lưu" }));
    await waitFor(() => expect(saves()).toHaveLength(1));
    expect(sentContent()).toBe("Thủ đô của Việt Nam? Sửa");
  });

  it("chỉ khác chữ hoa, chữ thường: vẫn hỏi trước khi lưu, tiêu đề không khẳng định câu đã có", async () => {
    await open(ok({ ready: true, total: 2, matches: [bank({ kind: "CASE_ONLY" }), bank({ questionId: "q8", kind: "SAME_FORM" })] }));
    await clickSave();
    const dialog = within(await screen.findByRole("dialog", { name: "Có câu gần như giống hệt trong ngân hàng" }));
    expect(dialog.getByText(/chỉ khác chữ hoa, chữ thường\. So kỹ trước khi lưu\./)).toBeInTheDocument();
    expect(saves()).toHaveLength(0);
    await userEvent.click(dialog.getByRole("button", { name: "Vẫn lưu" }));
    await waitFor(() => expect(saves()).toHaveLength(1));
  });

  it("BUG-02: nhấn Enter hai lần liền trên Vẫn lưu, API lưu chậm: chỉ lưu một lần", async () => {
    let reply: (value: FakeReply) => void = () => undefined;
    const saving = new Promise<FakeReply>((resolve) => (reply = resolve));
    await open(ok({ ready: true, total: 1, matches: [bank()] }), [], saving);
    await clickSave();
    (await screen.findByRole("button", { name: "Vẫn lưu" })).focus();
    // Hộp thoại đang mờ dần vẫn còn trên trang và vẫn nhận phím
    await userEvent.keyboard("{Enter}{Enter}");
    await waitFor(() => expect(saves()).toHaveLength(1));
    reply(ok(question));
    expect(await screen.findByText("Đã lưu thay đổi.")).toBeInTheDocument();
    expect(saves()).toHaveLength(1);
  });

  it("không có quyền xem kho: nêu mã câu, không có link", async () => {
    await open(ok({ ready: true, total: 1, matches: [bank()] }), ["Question.View"]);
    await clickSave();
    const dialog = within(await screen.findByRole("dialog"));
    expect(dialog.getByText(/12\.HS-01-000009/)).toBeInTheDocument();
    expect(dialog.queryByRole("link")).toBeNull();
  });

  it("chỉ cùng dạng: lưu luôn rồi báo nhẹ kèm link", async () => {
    await open(ok({ ready: true, total: 1, matches: [bank({ kind: "SAME_FORM" })] }));
    await clickSave();
    expect(await screen.findByText(/Cùng dạng với câu 12\.HS-01-000009, chỉ khác số liệu\./)).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Mở câu 12.HS-01-000009" })).toHaveAttribute("href", "/admin/questions/q9/edit");
    expect(saves()).toHaveLength(1);
    expect(screen.queryByRole("dialog")).toBeNull();
  });

  it("thêm câu mới: kiểm tra không kèm mã câu, lưu xong sang trang sửa vẫn còn thông báo cùng dạng", async () => {
    server = fakeServer((config) => {
      if (config.url === "/questions/duplicate-check") return ok({ ready: true, total: 3, matches: [bank({ kind: "SAME_FORM" })] });
      if (config.url === "/questions") return ok(question);
      return ok(config.url === "/questions/tags" ? [] : emptyPage);
    });
    const router = show("/admin/questions/create", <QuestionEditorPage />);
    await userEvent.type(screen.getByLabelText("Nội dung", { selector: "textarea" }), "Tính 1 + 2");
    await clickSave();
    expect(await screen.findByText(/Cùng dạng với câu 12\.HS-01-000009/)).toBeInTheDocument();
    expect(screen.getByText("Và 2 câu khác.")).toBeInTheDocument();
    expect(router.state.location.pathname).toBe("/admin/questions/q1/edit");
    expect(server.calls.filter((c) => c.method === "post").map((c) => c.url)).toEqual(["/questions/duplicate-check", "/questions"]);
  });

  it("API kiểm tra lỗi: vẫn lưu, không báo lỗi (AC-12)", async () => {
    await open(fail(500, "INTERNAL_ERROR"));
    await clickSave();
    await waitFor(() => expect(saves()).toHaveLength(1));
    expect(await screen.findByText("Đã lưu thay đổi.")).toBeInTheDocument();
    // Chỉ có thông báo lưu xong (Toast cũng mang role alert), không có khung hay thông báo lỗi
    expect(screen.getAllByRole("alert")).toHaveLength(1);
  });

  it("API kiểm tra chậm quá 3 giây: vẫn lưu, gồm cả phần gõ thêm trong lúc chờ (AC-12)", async () => {
    const { content } = await open("hang");
    await clickSave();
    expect(screen.getByRole("button", { name: "Đang kiểm tra trùng…" })).toBeDisabled();
    await userEvent.type(content, " thêm");
    expect(saves()).toHaveLength(0);
    await waitFor(() => expect(saves()).toHaveLength(1), { timeout: 4000 });
    expect(sentContent()).toBe("Thủ đô của Việt Nam? Sửa thêm");
  }, 10_000);

  it("rời trang trong lúc chờ kiểm tra: vẫn lưu và không bị kéo về trang cũ", async () => {
    let reply: (value: FakeReply) => void = () => undefined;
    const { router } = await open(new Promise<FakeReply>((resolve) => (reply = resolve)));
    await clickSave();
    await act(() => router.navigate("/khac"));
    expect(await screen.findByText("Trang khác")).toBeInTheDocument();
    reply(ok({ ready: true, total: 1, matches: [bank()] }));
    await waitFor(() => expect(saves()).toHaveLength(1));
    expect(await screen.findByText(/Giống hệt câu 12\.HS-01-000009/)).toBeInTheDocument();
    expect(router.state.location.pathname).toBe("/khac");
  });
});

describe("nhập Excel: bảng dòng có cảnh báo", () => {
  const row = (rowNumber: number, duplicates: QuestionMatch[] = [], duplicateTotal = duplicates.length) => ({
    rowNumber, code: null, questionType: "SINGLE_CHOICE" as const, contentPreview: `Câu dòng ${rowNumber}`, issues: [], duplicates, duplicateTotal,
  });

  async function check(result: Partial<QuestionImportResult>) {
    const checked: QuestionImportResult = { dryRun: true, imported: false, totalRows: 3, validRows: 3, importedCount: 0, rows: [], ...result };
    const api = vi.spyOn(questionsApi, "import").mockImplementation((_, dryRun) =>
      Promise.resolve(dryRun ? checked : { ...checked, dryRun: false, imported: true, importedCount: 3, rows: [] }));
    show("/", <QuestionImportDialog show onHide={() => undefined} />);
    fireEvent.change(screen.getByLabelText(/File Excel/), { target: { files: [new File(["x"], "cau-hoi.xlsx")] } });
    await userEvent.click(screen.getByRole("button", { name: "Kiểm tra" }));
    await screen.findByText(/Cả 3 dòng hợp lệ/);
    return api;
  }

  it("mọi dòng hợp lệ: vẫn hiện dòng trùng và vẫn import được (AC-15)", async () => {
    const api = await check({
      duplicateCheckReady: true, duplicateCount: 2,
      rows: [row(2), row(3, [bank({ isActive: false })], 6), row(4, [inFile(2)])],
    });
    const table = within(screen.getByRole("table", { name: "Dòng có cảnh báo" }));
    expect(table.getAllByRole("row")).toHaveLength(3);
    expect(table.getByText(/Giống hệt câu 12\.HS-01-000009 \(đang tắt\)\./)).toBeInTheDocument();
    expect(table.getByText("Và 5 câu khác.")).toBeInTheDocument();
    expect(table.getByText("Giống dòng 2 trong file này.")).toBeInTheDocument();
    expect(screen.getByText("2 câu có thể trùng")).toBeInTheDocument();
    await userEvent.click(screen.getByRole("button", { name: "Import 3 câu" }));
    await waitFor(() => expect(api.mock.calls.map((c) => c[1])).toEqual([true, false]));
  });

  it("câu trong kho chỉ khác hoa thường: có cảnh báo, không có chữ của màn soạn tay (AC-51)", async () => {
    await check({ duplicateCheckReady: true, duplicateCount: 1, rows: [row(2, [bank({ kind: "CASE_ONLY" })])] });
    expect(screen.getByRole("table", { name: "Dòng có cảnh báo" })).toHaveTextContent("Giống câu 12.HS-01-000009, chỉ khác chữ hoa, chữ thường.");
    expect(screen.queryByText(/trước khi lưu/)).toBeNull();
  });

  it("không có câu trùng, dữ liệu so trùng chưa xong: chỉ ghi chú", async () => {
    await check({ duplicateCheckReady: false, duplicateCount: 0, rows: [row(2), row(3), row(4)] });
    expect(screen.queryByRole("table")).toBeNull();
    expect(screen.getByText(/Đang chuẩn bị dữ liệu so trùng/)).toBeInTheDocument();
  });

  it("server chưa trả các trường so trùng: hiện như trước", async () => {
    await check({ rows: [{ rowNumber: 2, code: null, questionType: null, contentPreview: "", issues: [] }] });
    expect(screen.queryByRole("table")).toBeNull();
    expect(screen.queryByText(/so trùng/)).toBeNull();
  });
});

describe("nhập Markdown: cảnh báo từng câu", () => {
  const item = (index: number, patch: Partial<MarkdownImportQuestion> = {}): MarkdownImportQuestion => ({
    index, line: index * 10, label: String(index), part: null, questionId: null, code: null, score: 1, issues: [], duplicates: [], duplicateTotal: 0,
    question: {
      code: null, categoryId: null, content: `Nội dung ${index}`, contentFormat: "MARKDOWN", questionType: "SINGLE_CHOICE", answerDataType: null, explanation: null,
      theoryBasis: null, options: [], acceptedAnswers: null, correctAnswerNumber: null, numericTolerance: null, caseSensitive: false, ignoreAccent: false,
      difficulty: null, partialScoring: false, tags: null,
    },
    ...patch,
  });

  async function preview(questions: MarkdownImportQuestion[], markdown = "@format: elearning-exam/1") {
    const result: MarkdownImportResult = {
      dryRun: true, imported: false, questionSetId: null, categoryId: null, totalQuestions: questions.length, validQuestions: questions.length, totalScore: 1,
      fileIssues: [], missingImages: [], questions, duplicateCheckReady: true,
      duplicateCount: questions.filter((q) => q.duplicates?.some((d) => d.kind !== "SAME_FORM")).length,
      exam: { title: "Đề", code: null, durationMinutes: null, categoryCode: null, description: null, instructions: null },
    };
    const api = vi.spyOn(questionsApi, "importMarkdown").mockResolvedValue(result);
    vi.spyOn(categoriesApi, "listAll").mockResolvedValue(emptyPage);
    show("/import", <MarkdownImportPage />);
    const file = new File([markdown], "de.md");
    file.text = () => Promise.resolve(markdown);
    fireEvent.change(screen.getByLabelText("1. File đề (.md)"), { target: { files: [file] } });
    await screen.findByTestId("import-question-1");
    return api;
  }

  it("báo câu giống kho và giống câu trong file, lọc câu có cảnh báo, không khóa Import (AC-13)", async () => {
    await preview([
      item(1),
      item(2, { duplicates: [bank()], duplicateTotal: 1 }),
      item(3, { label: "1", part: "PHẦN II. Đúng sai", duplicates: [inFile(1)], duplicateTotal: 1 }),
      item(4, { label: "2", part: "PHẦN II. Đúng sai", duplicates: [bank({ kind: "SAME_FORM" })], duplicateTotal: 1 }),
      item(5, { label: "3", part: "PHẦN II. Đúng sai", duplicates: [inFile(4)], duplicateTotal: 1 }),
    ]);
    expect(screen.getByText("3 câu có thể trùng")).toBeInTheDocument();
    const card = (n: number) => within(screen.getByTestId(`import-question-${n}`));
    expect(card(2).getByRole("alert")).toHaveTextContent("Giống hệt câu 12.HS-01-000009.");
    expect(card(3).getByRole("alert")).toHaveTextContent("Giống câu thứ 1 trong file này.");
    // Nhãn đếm lại ở phần II: phải nói rõ là câu nào
    expect(card(5).getByRole("alert")).toHaveTextContent("Giống câu thứ 4 trong file này (Câu 2, PHẦN II).");
    // Cùng dạng: dòng chữ nhỏ, không phải khung vàng
    expect(card(4).queryByRole("alert")).toBeNull();
    expect(card(4).getByText(/Cùng dạng với câu/)).toHaveClass("small");

    await userEvent.click(screen.getByRole("checkbox", { name: "Chỉ hiện câu có cảnh báo (4)" }));
    expect(screen.getByTestId("import-question-1")).toHaveClass("d-none");
    expect(screen.getByTestId("import-question-2")).not.toHaveClass("d-none");

    await userEvent.click(screen.getByRole("radio", { name: /Import đề thi/ }));
    expect(screen.getByRole("button", { name: "Import" })).toBeEnabled();
  });

  it("câu trong kho chỉ khác hoa thường: có cảnh báo, không có chữ của màn soạn tay (AC-51)", async () => {
    await preview([item(1, { duplicates: [bank({ kind: "CASE_ONLY" })], duplicateTotal: 1 })]);
    expect(within(screen.getByTestId("import-question-1")).getByRole("alert")).toHaveTextContent("Giống câu 12.HS-01-000009, chỉ khác chữ hoa, chữ thường.");
    expect(screen.queryByText(/trước khi lưu/)).toBeNull();
  });

  it("BUG-03: mỗi phần đánh số lại từ 1 thì nêu rõ phần, kể cả khi số câu trùng số thứ tự trong file", async () => {
    await preview([
      item(1, { part: "PHẦN I. Trắc nghiệm" }),
      item(2, { label: "1", part: "PHẦN II. Đúng sai", duplicates: [inFile(1)], duplicateTotal: 1 }),
    ]);
    expect(within(screen.getByTestId("import-question-2")).getByRole("alert")).toHaveTextContent("Giống câu thứ 1 trong file này (Câu 1, PHẦN I).");
  });

  it("BUG-01: hàng nhãn và nút Import tự xuống dòng ở màn hẹp", async () => {
    // jsdom không tính bố cục nên chỉ khẳng định được lớp CSS; độ rộng thật đo trên trình duyệt
    await preview([item(1), item(2, { duplicates: [bank()], duplicateTotal: 1 })]);
    expect(screen.getByText("1 câu có thể trùng").parentElement).toHaveClass("flex-wrap");
  });

  it("đang lọc: câu còn lỗi vẫn hiện để sửa", async () => {
    await preview([
      item(1),
      item(2, { duplicates: [bank()], duplicateTotal: 1 }),
      item(3, { issues: [{ line: 30, field: null, code: "X", message: "Thiếu đáp án" }] }),
    ]);
    await userEvent.click(screen.getByRole("checkbox", { name: /Chỉ hiện câu có cảnh báo/ }));
    expect(screen.getByTestId("import-question-1")).toHaveClass("d-none");
    expect(screen.getByTestId("import-question-3")).not.toHaveClass("d-none");
  });

  it("lần kiểm tra gửi SHA-256 của ảnh chờ đang dùng (AC-14)", async () => {
    const api = await preview([item(1)], "@question:\n![](hinh-1.png)");
    expect(api.mock.lastCall![0].pendingImageHashes).toBeUndefined();
    fireEvent.change(screen.getByLabelText(/^2\. Hình trong đề/), { target: { files: [new File(["abc"], "hinh-1.png", { type: "image/png" })] } });
    await waitFor(() => expect(api).toHaveBeenCalledTimes(2));
    await screen.findByTestId("import-question-1");
    const body = api.mock.lastCall![0];
    const id = /media:(pending-[0-9a-z]+)/.exec(body.markdown)![1]!;
    expect(body.pendingImageHashes).toEqual({ [id]: "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad" });
  });
});
