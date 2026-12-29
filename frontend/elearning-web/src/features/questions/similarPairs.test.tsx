import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { act, render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { createMemoryRouter, RouterProvider } from "react-router";
import { ToastProvider } from "../../components/common/Feedback";
import { fail, fakeServer, ok, type FakeReply } from "../../test/fakeServer";
import type { QuestionDetail, SimilarPairDetail, SimilarPairSide, VariantGroup } from "../../types/api";
import { AuthContext, type AuthContextValue } from "../auth/useAuth";
import { QuestionEditorPage } from "./QuestionPages";
import { SimilarPairsPage } from "./SimilarPairsPage";

const side = (code: string, patch: Partial<QuestionDetail> = {}, more: Partial<SimilarPairSide> = {}): SimilarPairSide => ({
  question: {
    id: `id-${code}`, code, categoryId: null, categoryName: "Hàm số", difficulty: "LEVEL2", tags: ["ôn thi"], partialScoring: false, content: `Đề của ${code}`,
    contentFormat: "MARKDOWN", questionType: "SINGLE_CHOICE", answerDataType: null, explanation: `Giải ${code}`, theoryBasis: null, acceptedAnswers: [],
    options: [{ optionCode: "A", content: "Một", isCorrect: true }, { optionCode: "B", content: "Hai", isCorrect: false }],
    correctAnswerNumber: null, numericTolerance: null, caseSensitive: false, ignoreAccent: false, isActive: true, createdAt: "2026-12-01T02:00:00Z", updatedAt: null,
    rowVersion: `rv-${code}`, media: {}, variantGroupId: null, variantGroupSize: null, ...patch,
  },
  createdByName: "Cô Lan",
  usage: { draftExams: [], draftExamCount: 0, publishedExamCount: 0 },
  ...more,
});
/** Cặp n gồm câu Pn và Qn. */
const pair = (n: number, patch: Partial<SimilarPairDetail> = {}): SimilarPairDetail => ({
  id: `p${n}`, kind: "EXACT", similarity: 100, imageCheck: "NONE", left: side(`P${n}`), right: side(`Q${n}`), ...patch,
});

/** Kho giả: xử lý xong thì cặp rời danh sách, như server thật. */
let pairs: SimilarPairDetail[];
let progress: { totalQuestions: number; processedQuestions: number; openPairs: number };
let onAction: (url: string) => FakeReply | Promise<FakeReply> | undefined;
let server: ReturnType<typeof fakeServer>;
const PAGE = 20;

function listReply(params: { page?: number }): FakeReply {
  const page = params.page ?? 1;
  const row = ({ question: q }: SimilarPairSide) => ({
    id: q.id, code: q.code, contentPreview: q.content, questionType: q.questionType, categoryName: q.categoryName, isActive: q.isActive,
  });
  return ok({
    items: pairs.slice((page - 1) * PAGE, page * PAGE).map((p) => ({ ...p, left: row(p.left), right: row(p.right) })),
    page, pageSize: PAGE, totalCount: pairs.length, totalPages: Math.ceil(pairs.length / PAGE),
  });
}

beforeEach(() => {
  pairs = [];
  progress = { totalQuestions: 10, processedQuestions: 10, openPairs: 0 };
  onAction = () => undefined;
  server = fakeServer(async (config) => {
    const url = config.url ?? "";
    if (url === "/questions/similar-pairs") return listReply(config.params as { page?: number });
    if (url === "/questions/similar-pairs/status") return ok(progress);
    if (config.method === "get" && url.startsWith("/questions/similar-pairs/")) {
      const found = pairs.find((p) => p.id === url.split("/").pop());
      return found ? ok(found) : fail(404, "SIMILAR_PAIR_NOT_FOUND");
    }
    if (config.method !== "get") {
      const custom = await onAction(url);
      if (custom) return custom;
      const ids = url === "/questions/variant-groups" ? (JSON.parse(String(config.data)) as { questionIds: string[] }).questionIds : [];
      pairs = pairs.filter((p) => !url.includes(`/${p.id}/`) && !ids.includes(p.left.question.id));
      return ok({ groupId: "g1", size: 2 });
    }
    return ok({ items: [], page: 1, pageSize: 100, totalCount: 0, totalPages: 0 });
  });
});
afterEach(() => server.restore());

const actions = () =>
  server.calls.filter((c) => c.method !== "get").map((c) => ({ method: c.method, url: c.url, body: c.data ? (JSON.parse(String(c.data)) as unknown) : undefined }));
const listCalls = () => server.calls.filter((c) => c.url === "/questions/similar-pairs").map((c) => c.params as Record<string, unknown>);

function show(search = "", denied: string[] = []) {
  const router = createMemoryRouter([{ path: "/admin/questions/duplicates", element: <SimilarPairsPage /> }, { path: "*", element: <div>Trang khác</div> }], {
    initialEntries: [`/admin/questions/duplicates${search}`],
  });
  render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false, staleTime: 30_000 } } })}>
      <ToastProvider>
        <AuthContext.Provider value={{ hasPermission: (p: string) => !denied.includes(p) } as unknown as AuthContextValue}>
          <RouterProvider router={router} />
        </AuthContext.Provider>
      </ToastProvider>
    </QueryClientProvider>,
  );
  return router;
}
/** Bấm như người dùng thật: chờ nút bấm được (cặp vừa hiện ra thì nút còn khóa nửa giây, BUG-04). */
const click = async (name: string | RegExp) => {
  await waitFor(() => expect(screen.getByRole("button", { name })).toBeEnabled());
  await userEvent.click(screen.getByRole("button", { name }));
};
const pairShown = (n: number) => screen.findByRole("heading", { name: `Câu P${n} và câu Q${n}` });
const openPair = async (n: number) => {
  await click(`Xem cặp P${n} và Q${n}`);
  await pairShown(n);
};

describe("danh sách cặp câu trùng (AC-20)", () => {
  it("mặc định chỉ hỏi cặp chưa xử lý từ 80%, hiện đúng thứ tự server trả; phần trăm chỉ có ở loại Gần giống", async () => {
    pairs = [pair(1, { kind: "ANSWER_CONFLICT" }), pair(2), pair(3, { kind: "CASE_ONLY" }), pair(4, { kind: "SAME_FORM", imageCheck: "DIFFERENT" }), pair(5, { kind: "SIMILAR", similarity: 87 })];
    show();
    const rows = within(await screen.findByRole("table")).getAllByRole("row").slice(1).map((r) => r.textContent);
    expect(rows).toHaveLength(5);
    expect(rows[0]).toContain("Giống nhau nhưng khác đáp án");
    expect(rows[1]).toContain("Trùng hoàn toàn");
    expect(rows[2]).toContain("Chỉ khác chữ hoa, chữ thường");
    expect(rows[3]).toContain("Hình của hai câu khác nhau.");
    expect(rows[4]).toContain("Giống 87%");
    expect(rows.slice(0, 4).join()).not.toContain("%");
    expect(listCalls()).toEqual([{ status: "OPEN", minSimilarity: 80, page: 1, pageSize: 20 }]);
  });

  it("đổi bộ lọc: gửi đúng tham số, về trang 1 và giữ trên URL", async () => {
    pairs = Array.from({ length: 25 }, (_, i) => pair(i + 1));
    const router = show("?page=2");
    await screen.findByRole("table");
    await userEvent.selectOptions(screen.getByLabelText("Loại cặp"), "SIMILAR");
    await userEvent.selectOptions(screen.getByLabelText("Độ giống của loại Gần giống"), "90");
    await userEvent.selectOptions(screen.getByLabelText("Loại câu"), "ESSAY");
    await userEvent.type(screen.getByRole("textbox", { name: "Tìm theo mã hoặc nội dung..." }), "P1{Enter}");
    await waitFor(() =>
      expect(listCalls().at(-1)).toEqual({ kind: "SIMILAR", minSimilarity: 90, questionType: "ESSAY", status: "OPEN", keyword: "P1", page: 1, pageSize: 20 }));
    expect(router.state.location.search).toBe("?kind=SIMILAR&questionType=ESSAY&keyword=P1&minSimilarity=90");
    await click("Bỏ bộ lọc");
    expect(router.state.location.search).toBe("");
    expect(screen.getByRole("textbox", { name: "Tìm theo mã hoặc nội dung..." })).toHaveValue("");
  });

  it("cặp đã xử lý: không gửi ngưỡng, để tìm lại được cặp giống dưới 80%", async () => {
    pairs = [pair(1, { kind: "SIMILAR", similarity: 72 })];
    show();
    await screen.findByRole("table");
    await userEvent.selectOptions(screen.getByLabelText("Trạng thái"), "NOT_DUPLICATE");
    await waitFor(() => expect(listCalls().at(-1)).toEqual({ status: "NOT_DUPLICATE", page: 1, pageSize: 20, minSimilarity: undefined }));
    expect(screen.getByLabelText("Độ giống của loại Gần giống")).toBeDisabled();
  });

  it("giá trị lạ trên URL thì bỏ qua", async () => {
    show("?kind=XXX&minSimilarity=5&status=ABC&page=-3");
    await screen.findByText("Không còn cặp câu nào cần xem.");
    expect(listCalls()).toEqual([{ status: "OPEN", minSimilarity: 80, page: 1, pageSize: 20 }]);
  });

  it("dữ liệu so trùng chưa tính xong: hiện tiến độ", async () => {
    progress = { totalQuestions: 300, processedQuestions: 120, openPairs: 0 };
    show();
    expect(await screen.findByText("Đang chuẩn bị dữ liệu so trùng (120/300 câu), kết quả có thể chưa đủ.")).toBeInTheDocument();
  });

  it("danh sách trống nhưng còn cặp dưới ngưỡng: không nói là đã hết", async () => {
    progress.openPairs = 3;
    show();
    expect(await screen.findByText("Còn 3 cặp chưa xử lý nằm ngoài bộ lọc.")).toBeInTheDocument();
    expect(screen.queryByText("Không còn cặp câu nào cần xem.")).toBeNull();
  });
});

describe("xử lý một cặp", () => {
  it("hiện hai câu cạnh nhau đủ thông tin; tắt câu bên phải rồi tự mở cặp kế tiếp (AC-22)", async () => {
    pairs = [pair(1), pair(2, { right: side("Q2", {}, { usage: { draftExams: [], draftExamCount: 0, publishedExamCount: 2 } }) }), pair(3)];
    show();
    await openPair(2);
    const right = within(screen.getByRole("region", { name: "Q2" }));
    for (const text of ["Đề của Q2", "Một", "Đáp án đúng", "Giải Q2", "Hàm số", "Mức 2", "ôn thi", "Cô Lan", "2 đề đã phát hành"]) {
      expect(right.getByText(text)).toBeInTheDocument();
    }
    await click("Tắt câu Q2");
    expect(await pairShown(3)).toHaveFocus();
    expect(actions()).toEqual([
      { method: "post", url: "/questions/similar-pairs/p2/deactivate", body: { questionId: "id-Q2", leftRowVersion: "rv-P2", rightRowVersion: "rv-Q2" } },
    ]);
    expect(screen.getByText("Đã tắt câu Q2.")).toBeInTheDocument();
  });

  it("câu nằm trong đề nháp: nêu tên đề trước khi xác nhận, Hủy thì không tắt (AC-23)", async () => {
    const usage = { draftExams: [{ id: "e1", name: "Đề giữa kỳ" }, { id: "e2", name: "Đề 15 phút" }], draftExamCount: 5, publishedExamCount: 0 };
    pairs = [pair(1, { left: side("P1", {}, { usage }) })];
    show();
    await openPair(1);
    await click("Tắt câu P1");
    const dialog = within(await screen.findByRole("dialog"));
    expect(dialog.getByText("Câu P1 đang có trong 5 đề nháp: Đề giữa kỳ, Đề 15 phút và 3 đề khác. Tắt câu không gỡ câu khỏi các đề này.")).toBeInTheDocument();
    await userEvent.click(dialog.getByRole("button", { name: "Hủy" }));
    await waitFor(() => expect(screen.queryByRole("dialog")).toBeNull());
    expect(actions()).toEqual([]);
    await click("Tắt câu P1");
    // Nhấn Enter hai lần liền: chỉ tắt một lần
    const confirm = within(await screen.findByRole("dialog")).getByRole("button", { name: "Tắt câu này" });
    await waitFor(() => expect(confirm).toBeEnabled());
    confirm.focus();
    await userEvent.keyboard("{Enter}{Enter}");
    await screen.findByText("Không còn cặp câu nào cần xem.");
    expect(actions()).toHaveLength(1);
  });

  it("chỉ khác hoa thường: tô nổi chỗ khác ở cả hai câu và phải xác nhận mới tắt (AC-49)", async () => {
    pairs = [pair(1, { kind: "CASE_ONLY", left: side("P1", { content: "Kiểu gen AA" }), right: side("Q1", { content: "Kiểu gen Aa" }) })];
    show();
    await openPair(1);
    const marks = (code: string) => [...screen.getByRole("region", { name: code }).querySelectorAll("mark")].map((m) => m.textContent);
    expect(marks("P1")).toEqual(["A"]);
    expect(marks("Q1")).toEqual(["a"]);
    await click("Tắt câu Q1");
    const dialog = within(await screen.findByRole("dialog"));
    expect(dialog.getByText("Hai câu khác nhau ở chữ hoa, chữ thường và có thể là hai câu khác nhau. Vẫn tắt câu Q1?")).toBeInTheDocument();
    expect(actions()).toEqual([]);
    await waitFor(() => expect(dialog.getByRole("button", { name: "Tắt câu này" })).toBeEnabled());
    await userEvent.click(dialog.getByRole("button", { name: "Tắt câu này" }));
    await waitFor(() => expect(actions()).toHaveLength(1));
  });

  it("cùng dạng: hai câu chưa có nhóm thì đưa vào nhóm luôn, không hỏi (AC-26)", async () => {
    pairs = [pair(1, { kind: "SAME_FORM" })];
    show();
    await openPair(1);
    await click("Cùng dạng");
    expect(await screen.findByText("Đã đưa hai câu vào một nhóm biến thể (2 câu).")).toBeInTheDocument();
    expect(actions()).toEqual([{ method: "post", url: "/questions/variant-groups", body: { questionIds: ["id-P1", "id-Q1"], merge: false } }]);
  });

  it("hai câu ở hai nhóm: hỏi gộp kèm số câu mỗi nhóm (AC-26)", async () => {
    pairs = [pair(1, { left: side("P1", { variantGroupId: "g1", variantGroupSize: 3 }), right: side("Q1", { variantGroupId: "g2", variantGroupSize: 5 }) })];
    show();
    await openPair(1);
    await click("Cùng dạng");
    expect(await screen.findByText("Gộp hai nhóm (3 câu và 5 câu)?")).toBeInTheDocument();
    expect(actions()).toEqual([]);
    await click("Gộp nhóm");
    await waitFor(() => expect(actions()).toEqual([{ method: "post", url: "/questions/variant-groups", body: { questionIds: ["id-P1", "id-Q1"], merge: true } }]));
  });

  it("người khác vừa đưa hai câu vào hai nhóm: tải lại rồi hỏi gộp với số câu mới", async () => {
    pairs = [pair(1)];
    show();
    await openPair(1);
    onAction = () => {
      pairs = [pair(1, { left: side("P1", { variantGroupId: "g1", variantGroupSize: 4 }), right: side("Q1", { variantGroupId: "g2", variantGroupSize: 2 }) })];
      return fail(409, "VARIANT_GROUP_MERGE_REQUIRED");
    };
    await click("Cùng dạng");
    expect(await screen.findByText("Gộp hai nhóm (4 câu và 2 câu)?")).toBeInTheDocument();
  });

  it("không trùng: đánh dấu rồi sang cặp kế; ở bộ lọc đã đánh dấu thì bỏ được (AC-25)", async () => {
    pairs = [pair(1), pair(2)];
    show();
    await openPair(1);
    await click("Không trùng");
    await pairShown(2);
    expect(actions()).toEqual([{ method: "post", url: "/questions/similar-pairs/p1/not-duplicate", body: { leftRowVersion: "rv-P1", rightRowVersion: "rv-Q1" } }]);
  });

  it("cặp đã đánh dấu không trùng: chỉ có nút bỏ đánh dấu", async () => {
    pairs = [pair(1)];
    show("?status=NOT_DUPLICATE&pair=p1");
    await pairShown(1);
    expect(screen.queryByRole("button", { name: /Tắt câu|Cùng dạng|^Không trùng/ })).toBeNull();
    await click("Bỏ đánh dấu không trùng");
    expect(await screen.findByText("Không có cặp câu nào khớp bộ lọc.")).toBeInTheDocument();
    expect(actions()).toEqual([{ method: "delete", url: "/questions/similar-pairs/p1/not-duplicate", body: undefined }]);
  });

  it("người khác đã tắt một câu: báo, tải lại danh sách và mở cặp kế (AC-24)", async () => {
    pairs = [pair(1), pair(2)];
    show();
    await openPair(1);
    onAction = () => {
      pairs = [pair(2)];
      return fail(409, "PAIR_ALREADY_RESOLVED");
    };
    await click("Tắt câu P1");
    expect(await screen.findByText("Cặp câu này đã có người xử lý.")).toBeInTheDocument();
    await pairShown(2);
    expect(listCalls().length).toBeGreaterThan(1);
  });

  it("câu vừa được người khác sửa: ở lại cặp này với nội dung mới, không tự xử lý lại", async () => {
    pairs = [pair(1), pair(2)];
    show();
    await openPair(1);
    onAction = () => {
      pairs = [pair(1, { left: side("P1", { content: "Đề đã sửa", rowVersion: "rv-new" }) }), pair(2)];
      return fail(409, "CONCURRENCY_CONFLICT");
    };
    await click("Tắt câu P1");
    expect(await screen.findByText("Đề đã sửa")).toBeInTheDocument();
    onAction = () => undefined;
    await click("Tắt câu P1");
    await pairShown(2);
    expect(actions().at(-1)!.body).toMatchObject({ leftRowVersion: "rv-new" });
  });

  it("cặp không còn (404): báo và cho sang cặp kế", async () => {
    pairs = [pair(1)];
    show("?pair=p9");
    expect(await screen.findByText("Cặp này không còn: câu đã bị xóa hoặc vừa được sửa.")).toBeInTheDocument();
    await click("Xem cặp kế tiếp");
    await pairShown(1);
  });

  it("xử lý cặp cuối trang: cặp từ trang sau dồn lên được mở tiếp", async () => {
    pairs = Array.from({ length: 21 }, (_, i) => pair(i + 1));
    show();
    await openPair(20);
    await click("Không trùng");
    await pairShown(21);
  });

  it("bỏ qua: sang cặp kế không gọi thao tác nào; qua cả trang sau; hết thì về danh sách", async () => {
    pairs = Array.from({ length: 21 }, (_, i) => pair(i + 1));
    const router = show();
    await openPair(19);
    await click("Bỏ qua, xem cặp kế tiếp");
    await pairShown(20);
    await click("Bỏ qua, xem cặp kế tiếp");
    await pairShown(21);
    expect(router.state.location.search).toBe("?page=2&pair=p21");
    await click("Bỏ qua, xem cặp kế tiếp");
    expect(await screen.findByRole("table")).toBeInTheDocument();
    expect(actions()).toEqual([]);
  });

  it.each([
    ["một cặp mới", 1, "?page=2&pair=p21"],
    ["đúng một trang cặp mới", 20, "?page=3&pair=p21"],
  ])("BUG-06: %s chen lên trên đẩy cặp đang xem sang trang sau: bỏ qua vẫn sang cặp chưa xem", async (_, added, search) => {
    pairs = Array.from({ length: 21 }, (_, i) => pair(i + 1));
    const router = show();
    await openPair(20);
    pairs = [...Array.from({ length: added }, (_, i) => pair(100 + i)), ...pairs];
    await click("Bỏ qua, xem cặp kế tiếp");
    await pairShown(21);
    expect(router.state.location.search).toBe(search);
    // Nút ở cặp mới dùng được
    await click("Không trùng");
    await waitFor(() => expect(actions().map((a) => a.url)).toEqual(["/questions/similar-pairs/p21/not-duplicate"]));
  });

  it("BUG-06: trang sau chỉ còn chính cặp đang xem: bỏ qua thì về danh sách", async () => {
    pairs = Array.from({ length: 21 }, (_, i) => pair(i + 1));
    show();
    await openPair(20);
    // Người khác xử lý cặp 21, đồng thời có cặp mới chen lên đầu
    pairs = [pair(100), ...pairs.slice(0, 20)];
    await click("Bỏ qua, xem cặp kế tiếp");
    expect(await screen.findByRole("button", { name: "Xem cặp P20 và Q20" })).toBeInTheDocument();
  });

  it("xử lý hết trang cuối: lùi về trang còn cặp", async () => {
    pairs = Array.from({ length: 21 }, (_, i) => pair(i + 1));
    const router = show("?page=2");
    await openPair(21);
    await click("Không trùng");
    await waitFor(() => expect(router.state.location.search).toBe(""));
    expect(await screen.findByRole("button", { name: "Xem cặp P1 và Q1" })).toBeInTheDocument();
  });

  it("rời trang khi thao tác chưa xong: không bị kéo về", async () => {
    pairs = [pair(1), pair(2)];
    let reply: (value: FakeReply) => void = () => undefined;
    onAction = () => new Promise<FakeReply>((resolve) => (reply = resolve));
    const router = show();
    await openPair(1);
    await click("Không trùng");
    await act(() => router.navigate("/khac"));
    await act(async () => reply(ok(null)));
    await screen.findByText("Đã đánh dấu không trùng.");
    await waitFor(() => expect(listCalls()).toHaveLength(2));
    await act(() => new Promise((resolve) => setTimeout(resolve, 50)));
    expect(router.state.location).toMatchObject({ pathname: "/khac", search: "" });
  });

  it("chỉ có quyền xem: xem được cặp, không có nút thao tác (AC-29)", async () => {
    pairs = [pair(1), pair(2)];
    show("", ["Question.Update"]);
    await openPair(1);
    expect(screen.getAllByRole("button").map((b) => b.textContent)).toEqual(["← Danh sách cặp", "Bỏ qua, xem cặp kế tiếp"]);
  });

  it("hai câu đã cùng nhóm: không còn thao tác, chỉ cách tách nhóm", async () => {
    const group = { variantGroupId: "g1", variantGroupSize: 2 };
    pairs = [pair(1, { left: side("P1", group), right: side("Q1", group) })];
    show("?status=SAME_GROUP&pair=p1");
    await pairShown(1);
    expect(screen.getByText(/Bỏ khỏi nhóm/)).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: /Tắt câu|Cùng dạng|Không trùng/ })).toBeNull();
  });
});

describe("BUG-04: bấm hai lần liền không xử lý cặp chưa xem", () => {
  /** Lần bấm thứ hai của một cú bấm đúp: trúng nút ngay khi nó vừa hiện ra. */
  const clickAtOnce = (name: string) => act(() => screen.getByRole("button", { name }).click());
  const settle = () => act(() => new Promise((resolve) => setTimeout(resolve, 100)));

  it("bấm đúp Xem hai câu: chỉ mở cặp, không tắt câu nằm dưới con trỏ", async () => {
    pairs = [pair(1), pair(2)];
    show();
    await openPair(1);
    clickAtOnce("Tắt câu Q1");
    await settle();
    expect(actions()).toEqual([]);
    expect(screen.getByRole("heading", { name: "Câu P1 và câu Q1" })).toBeInTheDocument();
    // Sau đó nút dùng được bình thường
    await click("Tắt câu Q1");
    await pairShown(2);
    expect(actions()).toHaveLength(1);
  });

  it.each([
    ["Tắt câu này", (n: number) => `Tắt câu Q${n}`],
    ["Không trùng", () => "Không trùng"],
    ["Cùng dạng", () => "Cùng dạng"],
    ["Bỏ qua", () => "Bỏ qua, xem cặp kế tiếp"],
  ])("bấm hai lần %s: cặp kế mở ra nhưng không bị xử lý theo", async (_, name) => {
    pairs = [pair(1), pair(2), pair(3)];
    show();
    await openPair(1);
    await click(name(1));
    await pairShown(2);
    const sent = actions().length;
    clickAtOnce(name(2));
    await settle();
    expect(actions()).toHaveLength(sent);
    expect(screen.getByRole("heading", { name: "Câu P2 và câu Q2" })).toBeInTheDocument();
  });

  it("hai lần bấm gần như cùng lúc: một request, không báo lỗi đã có người xử lý", async () => {
    pairs = [pair(1), pair(2)];
    show();
    await openPair(1);
    const button = screen.getByRole("button", { name: "Tắt câu Q1" });
    await waitFor(() => expect(button).toBeEnabled());
    act(() => {
      button.click();
      button.click();
    });
    await pairShown(2);
    await settle();
    expect(actions()).toHaveLength(1);
  });

  it("bấm hai lần khi phải xác nhận: không trúng luôn nút xác nhận vừa hiện ra", async () => {
    pairs = [pair(1, { kind: "CASE_ONLY" })];
    show();
    await openPair(1);
    await click("Tắt câu Q1");
    const confirm = within(await screen.findByRole("dialog")).getByRole("button", { name: "Tắt câu này" });
    act(() => confirm.click());
    await settle();
    expect(actions()).toEqual([]);
  });

  it("câu vừa được người khác sửa: lần bấm thứ hai không xử lý nội dung mới chưa xem", async () => {
    pairs = [pair(1), pair(2)];
    show();
    await openPair(1);
    onAction = () => {
      pairs = [pair(1, { left: side("P1", { content: "Đề đã sửa", rowVersion: "rv-new" }) }), pair(2)];
      return fail(409, "CONCURRENCY_CONFLICT");
    };
    await click("Tắt câu P1");
    await screen.findByText("Đề đã sửa");
    clickAtOnce("Tắt câu P1");
    await settle();
    expect(actions()).toHaveLength(1);
  });

  it("thao tác lỗi thì bấm lại được", async () => {
    pairs = [pair(1), pair(2)];
    show();
    await openPair(1);
    onAction = () => fail(500, "INTERNAL_ERROR");
    await click("Không trùng");
    await waitFor(() => expect(actions()).toHaveLength(1));
    onAction = () => undefined;
    await click("Không trùng");
    await pairShown(2);
  });
});

describe("trang soạn câu: khung Nhóm biến thể", () => {
  const question = side("P1", { variantGroupId: "g1", variantGroupSize: 2 }).question;
  const group: VariantGroup = {
    groupId: "g1", size: 2,
    questions: [question, side("Q1", { isActive: false }).question].map((q) => ({ id: q.id, code: q.code, contentPreview: q.content, questionType: q.questionType, categoryName: null, isActive: q.isActive })),
  };

  function open(existing: QuestionDetail, denied: string[] = []) {
    server.restore();
    server = fakeServer((config) => {
      if (config.url?.endsWith("/variant-group")) return ok(config.method === "get" ? group : null);
      if (config.url?.endsWith("/duplicate-check")) return ok({ ready: true, total: 0, matches: [] });
      if (config.url === `/questions/${existing.id}`) return ok(existing);
      return ok(config.url === "/questions/tags" ? [] : { items: [], page: 1, pageSize: 100, totalCount: 0, totalPages: 0 });
    });
    const router = createMemoryRouter([{ path: "/admin/questions/:id/edit", element: <QuestionEditorPage /> }], { initialEntries: [`/admin/questions/${existing.id}/edit`] });
    render(
      <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
        <ToastProvider>
          <AuthContext.Provider value={{ hasPermission: (p: string) => !denied.includes(p) } as unknown as AuthContextValue}>
            <RouterProvider router={router} />
          </AuthContext.Provider>
        </ToastProvider>
      </QueryClientProvider>,
    );
  }

  it("liệt kê câu cùng nhóm; bỏ khỏi nhóm giữ phần đang soạn và vẫn lưu được (AC-26)", async () => {
    open(question);
    expect(await screen.findByText("Các câu trong nhóm chỉ khác số liệu. Đề bốc ngẫu nhiên lấy tối đa một câu mỗi nhóm.")).toBeInTheDocument();
    expect(await screen.findByRole("link", { name: "Q1" })).toHaveAttribute("target", "_blank");
    expect(screen.queryByRole("link", { name: "P1" })).toBeNull();
    await userEvent.click(screen.getByRole("tab", { name: /Nội dung/ }));
    await userEvent.type(screen.getByLabelText("Nội dung", { selector: "textarea" }), " thêm");

    await click("Bỏ khỏi nhóm");
    const dialog = within(await screen.findByRole("dialog"));
    expect(dialog.getByText(/Nhóm chỉ còn một câu nên sẽ được giải tán\./)).toBeInTheDocument();
    await userEvent.click(dialog.getByRole("button", { name: "Bỏ khỏi nhóm" }));
    expect(await screen.findByText("Đã bỏ câu khỏi nhóm biến thể.")).toBeInTheDocument();
    expect(screen.queryByText("Nhóm biến thể")).toBeNull();

    await click("Lưu");
    await waitFor(() => expect(server.calls.some((c) => c.method === "put")).toBe(true));
    expect(JSON.parse(String(server.calls.find((c) => c.method === "put")!.data))).toMatchObject({ content: "Đề của P1 thêm", rowVersion: "rv-P1" });
  });

  it("chỉ có quyền xem: thấy nhóm, không có nút", async () => {
    open(question, ["Question.Update"]);
    await screen.findByRole("link", { name: "Q1" });
    expect(screen.queryByRole("button", { name: "Bỏ khỏi nhóm" })).toBeNull();
  });

  it("câu không thuộc nhóm nào: không có khung và không gọi API nhóm", async () => {
    open(side("P1").question);
    await screen.findByRole("button", { name: "Lưu" });
    expect(screen.queryByText("Nhóm biến thể")).toBeNull();
    expect(server.urls().some((u) => u?.endsWith("/variant-group"))).toBe(false);
  });
});
