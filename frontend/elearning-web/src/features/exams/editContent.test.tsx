import { QueryClient, QueryClientProvider, useQuery } from "@tanstack/react-query";
import { act, render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { RouterProvider, createMemoryRouter } from "react-router";
import { ToastProvider } from "../../components/common/Feedback";
import { ApiError } from "../../services/apiClient";
import { examsApi } from "../../services/api";
import type { ExamDetail, VersionDetail, VersionQuestion } from "../../types/api";
import { buildKey, initialKey, isKeyChanged } from "./answerKey";
import { EditContentTab } from "./EditContentTab";
import { VersionBuilderPage } from "./VersionBuilderPage";

const auth = vi.hoisted(() => ({ denied: [] as string[] }));
vi.mock("../auth/useAuth", () => ({ useAuth: () => ({ hasPermission: (p: string) => !auth.denied.includes(p) }) }));

const options = (correct: string[], codes = ["A", "B", "C", "D"]) =>
  codes.map((optionCode, displayOrder) => ({ optionCode, content: `Ý ${optionCode}`, isCorrect: correct.includes(optionCode), displayOrder }));

const question = (order: number, patch: Partial<VersionQuestion>): VersionQuestion =>
  ({
    id: `q${order}`, order, sourceQuestionId: null, sourceCode: null, sourceChanged: false, content: `Đề câu ${order}`, contentFormat: "MARKDOWN",
    questionType: "SINGLE_CHOICE", answerDataType: null, score: 1, isVoided: false, options: [], acceptedAnswers: [], correctAnswerNumber: null,
    numericTolerance: null, poolRuleId: null, ...patch,
  }) as VersionQuestion;

const q1 = question(1, { options: options(["A"]) });
const q2 = question(2, { questionType: "TRUE_FALSE", options: options(["A", "B"]) });
const q3 = question(3, { questionType: "FILL_IN", answerDataType: "NUMBER", correctAnswerNumber: 3.5, numericTolerance: 0 });
const q4 = question(4, { questionType: "ESSAY" });

const version = {
  id: "v1", versionNumber: 1, status: "PUBLISHED", shuffleQuestions: false, shuffleOptions: false, poolRules: [], media: {}, questionCount: 4, maxScore: 4,
  durationMinutes: 45, questions: [q1, q2, q3, q4],
} as unknown as VersionDetail;

const exam = {
  id: "e1", code: "DE1", name: "Đề một", status: "PUBLISHED", publishedVersionId: "v1", draftVersionId: null,
  versions: [{ id: "v1", versionNumber: 1, status: "PUBLISHED" }],
} as unknown as ExamDetail;

const summary = { correctionId: "x", affectedAttempts: 3, changedResults: 1 };

/** Như trang thật: đề lấy từ bộ nhớ đệm nên tải lại đề là tab nhận dữ liệu mới. */
function LiveTab() {
  const query = useQuery({ queryKey: ["exam", "e1"], queryFn: () => examsApi.get("e1") });
  return query.data ? <EditContentTab exam={query.data} /> : null;
}

function show(v: VersionDetail = version, e: ExamDetail = exam, path = "/") {
  vi.spyOn(examsApi, "get").mockResolvedValue(e);
  vi.spyOn(examsApi, "version").mockResolvedValue(v);
  const router = createMemoryRouter(
    [
      { path: "/", element: <EditContentTab exam={e} /> },
      { path: "/exams/:id/versions/:versionId", element: <VersionBuilderPage /> },
      { path: "/live", element: <LiveTab /> },
      { path: "/other", element: <p>Trang khác</p> },
    ],
    { initialEntries: [path] },
  );
  render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false, staleTime: Infinity } } })}>
      <ToastProvider>
        <RouterProvider router={router} />
      </ToastProvider>
    </QueryClientProvider>,
  );
  return router;
}

const card = (order: number) => screen.findByRole("article", { name: `Câu ${order}` });
const saveButton = () => screen.getByRole("button", { name: /Lưu & chấm lại/ });

async function confirmSave(reason?: string) {
  await userEvent.click(saveButton());
  const dialog = await screen.findByRole("dialog");
  if (reason) await userEvent.type(within(dialog).getByRole("textbox"), reason);
  return dialog;
}

beforeEach(() => {
  auth.denied = [];
});
afterEach(() => vi.restoreAllMocks());

describe("answerKey", () => {
  it("Đúng / Sai nhiều mệnh đề giữ đáp án của từng mệnh đề, cho phép không mệnh đề nào đúng", () => {
    expect(buildKey(q2, { ...initialKey(q2), codes: ["B", "C"] })).toEqual({ body: { correctOptionCodes: ["B", "C"] } });
    expect(buildKey(q2, { ...initialKey(q2), codes: [] })).toEqual({ body: { correctOptionCodes: [] } });
  });

  it("Đúng / Sai kiểu cũ và chọn một phải có đúng một đáp án", () => {
    const classic = question(9, { questionType: "TRUE_FALSE", options: options(["TRUE"], ["TRUE", "FALSE"]) });
    expect(buildKey(classic, { ...initialKey(classic), codes: [] })).toEqual({ error: "pickOne" });
    expect(buildKey(classic, { ...initialKey(classic), codes: ["FALSE"] })).toEqual({ body: { correctOptionCodes: ["FALSE"] } });
  });

  it("đáp án số nhận dấu phẩy, từ chối chữ; trả về như cũ thì không tính là sửa", () => {
    expect(buildKey(q3, { ...initialKey(q3), number: "2,25", tolerance: "0,01" })).toEqual({ body: { correctAnswerNumber: 2.25, numericTolerance: 0.01 } });
    expect(buildKey(q3, { ...initialKey(q3), number: "abc" })).toEqual({ error: "numberInvalid" });
    expect(buildKey(q3, { ...initialKey(q3), tolerance: "-1" })).toEqual({ error: "toleranceInvalid" });
    expect(isKeyChanged(q3, { ...initialKey(q3), number: "3.50" })).toBe(false);
    expect(isKeyChanged(q3, { ...initialKey(q3), number: "3,6" })).toBe(true);
  });
});

describe("EditContentTab", () => {
  it("đổi đáp án và hủy câu: hỏi lý do một lần, gọi từng câu, không tạo bản nháp", async () => {
    const correct = vi.spyOn(examsApi, "correctAnswerKey").mockResolvedValue(summary);
    const cancel = vi.spyOn(examsApi, "voidQuestion").mockResolvedValue(summary);
    const revise = vi.spyOn(examsApi, "reviseContent");
    show();
    await userEvent.click(within(await card(1)).getByRole("radio", { name: /phương án B/ }));
    await userEvent.click(within(await card(4)).getByRole("button", { name: "Hủy câu" }));
    expect(screen.getByText("2 câu đã thay đổi")).toBeInTheDocument();
    const dialog = await confirmSave("Sai đáp án");
    expect(dialog).toHaveTextContent("1 câu đổi đáp án, 1 câu bị hủy");
    await userEvent.click(within(dialog).getByRole("button", { name: "Lưu & chấm lại" }));
    await waitFor(() => expect(cancel).toHaveBeenCalledWith("e1", "v1", "q4", "Sai đáp án"));
    expect(correct).toHaveBeenCalledWith("e1", "v1", "q1", { correctOptionCodes: ["B"], reason: "Sai đáp án" });
    expect(revise).not.toHaveBeenCalled();
  });

  it("sửa rồi trả về như cũ thì không tính là thay đổi", async () => {
    show();
    const first = await card(1);
    await userEvent.click(within(first).getByRole("radio", { name: /phương án B/ }));
    expect(within(first).getByText("Đã sửa")).toBeInTheDocument();
    await userEvent.click(within(first).getByRole("radio", { name: /phương án A/ }));
    expect(screen.getByText("Chưa có thay đổi")).toBeInTheDocument();
    expect(saveButton()).toBeDisabled();
  });

  it("một câu lỗi giữa chừng: câu đã lưu không gửi lại, câu lỗi còn nhãn, chưa tạo bản nháp", async () => {
    const correct = vi.spyOn(examsApi, "correctAnswerKey").mockResolvedValueOnce(summary).mockRejectedValueOnce(new ApiError(422, "X", "Không lưu được.", [], null));
    const revise = vi.spyOn(examsApi, "reviseContent");
    show();
    await userEvent.click(within(await card(1)).getByRole("radio", { name: /phương án B/ }));
    await userEvent.click(within(within(await card(2)).getByRole("group", { name: /mệnh đề a/ })).getByRole("button", { name: "Sai" }));
    await userEvent.type(screen.getByLabelText("Nội dung câu 3"), " mới");
    // Dữ liệu tải lại sau khi lưu đã có đáp án mới của câu 1
    vi.mocked(examsApi.version).mockResolvedValue({ ...version, questions: [{ ...q1, options: options(["B"]) }, q2, q3, q4] });
    const dialog = await confirmSave("Sửa");
    await userEvent.click(within(dialog).getByRole("button", { name: "Lưu & chấm lại" }));
    expect(await screen.findByText(/Câu 2 chưa lưu được: Không lưu được\./)).toBeInTheDocument();
    expect(screen.getByText("Đã lưu và chấm lại: câu 1.")).toBeInTheDocument();
    expect(revise).not.toHaveBeenCalled();
    expect(screen.getByLabelText("Nội dung câu 3")).toHaveValue("Đề câu 3 mới");
    await waitFor(() => expect(screen.getByText("2 câu đã thay đổi")).toBeInTheDocument());
    expect(within(await card(1)).queryByText("Đã sửa")).not.toBeInTheDocument();
    expect(correct).toHaveBeenCalledTimes(2);
  });

  it("sửa chữ: chỉ gửi câu và phương án đã đổi, không hỏi lý do, có liên kết tới bản nháp", async () => {
    const revise = vi.spyOn(examsApi, "reviseContent").mockResolvedValue({ ...version, id: "v2", versionNumber: 2, status: "DRAFT" });
    show({ ...version, questions: [q1, { ...q2, isVoided: true }, q3, q4] });
    await userEvent.type(await screen.findByLabelText("Nội dung phương án C của câu 1"), "!");
    const dialog = await confirmSave();
    expect(dialog).toHaveTextContent("học viên đã nộp sẽ có lượt làm mới");
    expect(dialog).toHaveTextContent("Câu đã hủy sẽ trở lại bình thường trong bản nháp: câu 2");
    expect(within(dialog).queryByRole("textbox")).not.toBeInTheDocument();
    await userEvent.click(within(dialog).getByRole("button", { name: "Tạo bản nháp" }));
    await waitFor(() =>
      expect(revise).toHaveBeenCalledWith("e1", "v1", [{ examQuestionId: "q1", content: "Đề câu 1", options: [{ optionCode: "C", content: "Ý C!" }] }]),
    );
    expect(await screen.findByRole("link", { name: "Mở bản nháp v2" })).toHaveAttribute("href", "/admin/exams/e1/versions/v2");
  });

  it("đã có bản nháp khác: báo ngay, chưa chấm lại gì, phần đang sửa còn nguyên", async () => {
    const correct = vi.spyOn(examsApi, "correctAnswerKey");
    show();
    await userEvent.click(within(await card(1)).getByRole("radio", { name: /phương án B/ }));
    await userEvent.type(screen.getByLabelText("Nội dung câu 1"), " mới");
    vi.mocked(examsApi.get).mockResolvedValue({ ...exam, draftVersionId: "v9" });
    await userEvent.click(saveButton());
    const dialog = await screen.findByRole("dialog");
    expect(dialog).toHaveTextContent("Chưa có gì được lưu hay chấm lại");
    expect(within(dialog).getByRole("link", { name: "Mở bản nháp" })).toHaveAttribute("href", "/admin/exams/e1/versions/v9");
    expect(correct).not.toHaveBeenCalled();
    expect(screen.getByLabelText("Nội dung câu 1")).toHaveValue("Đề câu 1 mới");
  });

  it("người khác phát hành v2 khi đang sửa v1: báo không lưu được, vẫn ở v1 và còn chữ đang gõ (BUG-B05)", async () => {
    const revise = vi.spyOn(examsApi, "reviseContent");
    show(version, exam, "/live");
    vi.mocked(examsApi.version).mockImplementation((_, id) => Promise.resolve({ ...version, id, versionNumber: id === "v2" ? 2 : 1 }));
    await userEvent.type(await screen.findByLabelText("Nội dung câu 1"), " mới");
    vi.mocked(examsApi.get).mockResolvedValue({
      ...exam,
      publishedVersionId: "v2",
      versions: [{ id: "v1", versionNumber: 1, status: "ARCHIVED" }, { id: "v2", versionNumber: 2, status: "PUBLISHED" }],
    } as unknown as ExamDetail);
    await userEvent.click(saveButton());
    const dialog = await screen.findByRole("dialog");
    expect(dialog).toHaveTextContent("Phiên bản này không còn là phiên bản đang dùng");
    expect(screen.getByLabelText("Phiên bản")).toHaveValue("v1");
    expect(screen.getByLabelText("Nội dung câu 1")).toHaveValue("Đề câu 1 mới");
    expect(revise).not.toHaveBeenCalled();
  });

  it("bấm đúp nút xác nhận chỉ gửi một lần (BUG-B02)", async () => {
    const correct = vi.spyOn(examsApi, "correctAnswerKey").mockResolvedValue(summary);
    show();
    await userEvent.click(within(await card(1)).getByRole("radio", { name: /phương án B/ }));
    const dialog = await confirmSave("Sửa");
    const button = within(dialog).getByRole("button", { name: "Lưu & chấm lại" });
    act(() => {
      button.click();
      button.click();
    });
    await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
    expect(correct).toHaveBeenCalledTimes(1);
  });

  it("phiên bản có xáo trộn: khóa ô chữ, vẫn sửa được đáp án", async () => {
    show({ ...version, shuffleOptions: true });
    expect(await screen.findByText(/có xáo trộn câu hỏi hoặc đáp án/)).toBeInTheDocument();
    expect(screen.getByLabelText("Nội dung câu 1")).toBeDisabled();
    expect(within(await card(1)).getByRole("radio", { name: /phương án B/ })).toBeEnabled();
  });

  it("thiếu quyền chấm lại: khóa đáp án, không có nút hủy câu", async () => {
    auth.denied = ["Exam.Regrade"];
    show();
    expect(within(await card(1)).getByRole("radio", { name: /phương án B/ })).toBeDisabled();
    expect(screen.queryByRole("button", { name: "Hủy câu" })).not.toBeInTheDocument();
  });

  it("rời trang khi chưa lưu thì hỏi lại", async () => {
    const ask = vi.spyOn(window, "confirm").mockReturnValue(false);
    const router = show();
    await userEvent.type(await screen.findByLabelText("Nội dung câu 1"), " mới");
    await router.navigate("/other");
    await waitFor(() => expect(ask).toHaveBeenCalledTimes(1));
    expect(screen.getByLabelText("Nội dung câu 1")).toHaveValue("Đề câu 1 mới");
    ask.mockReturnValue(true);
    await router.navigate("/other");
    expect(await screen.findByText("Trang khác")).toBeInTheDocument();
  });
});

describe("Sửa đáp án ở trang phiên bản", () => {
  // Lỗi cũ: câu Đúng / Sai nhiều mệnh đề hiện dạng chọn một, lưu lại là mất đáp án đúng của các mệnh đề khác
  it("câu Đúng / Sai nhiều mệnh đề giữ đáp án các mệnh đề không sửa", async () => {
    const correct = vi.spyOn(examsApi, "correctAnswerKey").mockResolvedValue(summary);
    const router = show();
    await router.navigate("/exams/e1/versions/v1");
    await userEvent.click((await screen.findAllByRole("button", { name: "Sửa đáp án" }))[1]!);
    const dialog = await screen.findByRole("dialog");
    await userEvent.click(within(within(dialog).getByRole("group", { name: /mệnh đề c/ })).getByRole("button", { name: "Đúng" }));
    await userEvent.type(within(dialog).getByRole("textbox"), "Sai ý c");
    await userEvent.click(within(dialog).getByRole("button", { name: "Lưu và chấm lại" }));
    await waitFor(() => expect(correct).toHaveBeenCalledWith("e1", "v1", "q2", { correctOptionCodes: ["A", "B", "C"], reason: "Sai ý c" }));
  });
});
