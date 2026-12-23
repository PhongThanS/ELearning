import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import type { ReactNode } from "react";
import { MemoryRouter, Route, Routes } from "react-router";
import { ToastProvider } from "../../components/common/Feedback";
import { categoriesApi, examsApi, questionSetsApi, questionsApi } from "../../services/api";
import type { PoolRule, VersionDetail, VersionQuestion } from "../../types/api";
import { ApiError } from "../../services/apiClient";
import { PoolRulesCard } from "./PoolRulesCard";
import { ScoreBalanceCard } from "./ScoreBalanceCard";
import type { VersionChange } from "./versionChange";
import { VersionBuilderPage } from "./VersionBuilderPage";

vi.mock("../auth/useAuth", () => ({ useAuth: () => ({ hasPermission: () => true }) }));

const show = (node: ReactNode) =>
  render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <ToastProvider>{node}</ToastProvider>
    </QueryClientProvider>,
  );

const question = (order: number, over: Partial<VersionQuestion> = {}) =>
  ({ id: `q${order}`, order, questionType: "SINGLE_CHOICE", score: 0, poolRuleId: null, ...over }) as VersionQuestion;
const rule = (over: Partial<PoolRule> = {}) =>
  ({
    id: "r1", order: 1, categoryIds: [], categoryNames: [], difficulties: [], tags: [], questionType: null, drawCount: 5, scorePerQuestion: 1, candidateCount: 200,
    questionSetId: null, questionSetName: null, ...over,
  }) as PoolRule;
const version = (questions: VersionQuestion[], poolRules: PoolRule[] = [], over: Partial<VersionDetail> = {}) =>
  ({ id: "v1", status: "DRAFT", questions, poolRules, essayGradingMode: "MANUAL", missingScoreCount: 0, ...over }) as VersionDetail;

/** Chạy ngay lời gọi API như mutation thật; lỗi thì không gọi onSuccess. */
const change: VersionChange = {
  isPending: false,
  mutate: (run, options) => void run().then(() => options?.onSuccess?.(), (e: unknown) => options?.onError?.(e)),
};

afterEach(() => void vi.restoreAllMocks());

describe("Cân đối điểm (D-82)", () => {
  it("chia đều: câu cố định nhận phần dư, chỉ lưu khi bấm Áp dụng và lưu một lần", async () => {
    const save = vi.spyOn(examsApi, "updateScores").mockResolvedValue({} as never);
    show(<ScoreBalanceCard examId="e1" change={change} version={version([question(2), question(1), question(3, { poolRuleId: "r1" })], [rule()])} />);
    expect(screen.getByTestId("score-balance-total")).toHaveTextContent("Tổng 5 điểm");
    expect(screen.getByRole("button", { name: "Áp dụng" })).toBeDisabled();
    await userEvent.click(screen.getByRole("button", { name: "Chia đều theo tổng điểm" }));
    expect(screen.getByTestId("score-balance-total")).toHaveTextContent("Tổng 9,96 điểm");
    expect(save).not.toHaveBeenCalled();
    await userEvent.click(screen.getByRole("button", { name: "Áp dụng" }));
    expect(save).toHaveBeenCalledExactlyOnceWith("e1", "v1", {
      questions: [{ examQuestionId: "q1", score: 1.43 }, { examQuestionId: "q2", score: 1.43 }],
      poolRules: [{ poolRuleId: "r1", scorePerQuestion: 1.42 }],
    });
  });

  it("đặt một điểm cho cả loại câu; điểm sai thì khóa nút; dòng không đổi thì không gửi", async () => {
    const save = vi.spyOn(examsApi, "updateScores").mockResolvedValue({} as never);
    show(<ScoreBalanceCard examId="e1" change={change} version={version([question(1), question(2), question(3, { questionType: "TRUE_FALSE", score: 1 })])} />);
    const input = screen.getAllByRole("textbox")[0]!;
    await userEvent.type(input, "0,125");
    expect(screen.getByRole("button", { name: "Áp dụng" })).toBeDisabled();
    await userEvent.clear(input);
    await userEvent.type(input, "0,2");
    expect(screen.getByTestId("score-balance-total")).toHaveTextContent("Tổng 1,4 điểm");
    await userEvent.click(screen.getByRole("button", { name: "Áp dụng" }));
    expect(save).toHaveBeenCalledWith("e1", "v1", { questions: [{ examQuestionId: "q1", score: 0.2 }, { examQuestionId: "q2", score: 0.2 }], poolRules: [] });
  });

  it("phiên bản không chấm tự luận: bỏ qua câu tự luận", async () => {
    show(<ScoreBalanceCard examId="e1" change={change} version={version([question(1), question(2, { questionType: "ESSAY" })], [], { essayGradingMode: "NONE" })} />);
    await userEvent.click(screen.getByRole("button", { name: "Chia đều theo tổng điểm" }));
    expect(screen.getByTestId("score-balance-total")).toHaveTextContent("Tổng 10 điểm");
    expect(screen.getByText(/Không gồm 1 câu tự luận/)).toBeInTheDocument();
  });

  it("phiên bản không chấm tự luận: quy tắc pool Tự luận không vào tổng, không được chia điểm và không gửi lên", async () => {
    const save = vi.spyOn(examsApi, "updateScores").mockResolvedValue({} as never);
    const rules = [rule({ drawCount: 4 }), rule({ id: "r2", order: 2, questionType: "ESSAY", drawCount: 2, scorePerQuestion: 3 })];
    const { unmount } = show(<ScoreBalanceCard examId="e1" change={change} version={version([], rules, { essayGradingMode: "NONE" })} />);
    expect(screen.getByTestId("score-balance-total")).toHaveTextContent("Tổng 4 điểm");
    expect(screen.queryByText(/^Pool 2/)).not.toBeInTheDocument();
    expect(screen.getByText(/Không gồm 1 quy tắc pool tự luận/)).toBeInTheDocument();
    await userEvent.click(screen.getByRole("button", { name: "Chia đều theo tổng điểm" }));
    expect(screen.getByTestId("score-balance-total")).toHaveTextContent("Tổng 10 điểm");
    await userEvent.click(screen.getByRole("button", { name: "Áp dụng" }));
    expect(save).toHaveBeenCalledWith("e1", "v1", { questions: [], poolRules: [{ poolRuleId: "r1", scorePerQuestion: 2.5 }] });
    unmount();
    // Phiên bản chấm tay thì vẫn tính
    show(<ScoreBalanceCard examId="e1" change={change} version={version([], rules)} />);
    expect(screen.getByTestId("score-balance-total")).toHaveTextContent("Tổng 10 điểm");
    expect(screen.getByText(/^Pool 2/)).toBeInTheDocument();
  });

  it("lưu lỗi thường: giữ số đang sửa để lưu lại", async () => {
    vi.spyOn(examsApi, "updateScores").mockRejectedValue(new Error("mất mạng"));
    show(<ScoreBalanceCard examId="e1" change={change} version={version([question(1)])} />);
    await userEvent.type(screen.getAllByRole("textbox")[0]!, "0,2");
    await userEvent.click(screen.getByRole("button", { name: "Áp dụng" }));
    expect(screen.getAllByRole("textbox")[0]).toHaveValue("0,2");
  });
});

describe("Hai người cùng lưu điểm (409 CONCURRENCY_CONFLICT)", () => {
  it("báo người dùng, tải lại phiên bản và hiện điểm mới nhất thay cho số đang sửa", async () => {
    const page = { items: [], page: 1, pageSize: 100, totalCount: 0, totalPages: 0 };
    vi.spyOn(categoriesApi, "listAll").mockResolvedValue(page);
    vi.spyOn(questionsApi, "tags").mockResolvedValue([]);
    vi.spyOn(questionsApi, "list").mockResolvedValue(page);
    vi.spyOn(questionSetsApi, "list").mockResolvedValue(page);
    vi.spyOn(examsApi, "get").mockResolvedValue({ id: "e1", code: "DE1", name: "Đề một", kind: "GRADED", publishedVersionId: null } as never);
    const detail = (score: number) =>
      version([question(1, { score, content: "Câu một", contentFormat: "MARKDOWN", options: [], acceptedAnswers: [] })], [], { versionNumber: 1, questionCount: 1, maxScore: score, durationMinutes: 50 });
    const load = vi.spyOn(examsApi, "version").mockResolvedValueOnce(detail(1)).mockResolvedValue(detail(0.5));
    vi.spyOn(examsApi, "updateScores").mockRejectedValue(new ApiError(409, "CONCURRENCY_CONFLICT", "x", [], null));
    show(
      <MemoryRouter initialEntries={["/admin/exams/e1/versions/v1"]}>
        <Routes>
          <Route path="/admin/exams/:id/versions/:versionId" element={<VersionBuilderPage />} />
        </Routes>
      </MemoryRouter>,
    );
    const row = await screen.findByLabelText(/^Điểm mỗi câu: /);
    await userEvent.clear(row);
    await userEvent.type(row, "0,2");
    await userEvent.click(screen.getByRole("button", { name: "Áp dụng" }));
    expect(await screen.findByText(/Người khác vừa sửa phiên bản này/)).toBeInTheDocument();
    await waitFor(() => expect(screen.getByLabelText(/^Điểm mỗi câu: /)).toHaveValue("0,5"));
    expect(screen.getByLabelText("Điểm câu 1")).toHaveValue("0,5");
    expect(load).toHaveBeenCalledTimes(2);
  }, 20_000);
});

describe("Pool từ ngân hàng nhỏ (D-81)", () => {
  const setup = () => {
    // jsdom không có scrollIntoView (SearchableSelect cuộn tới mục đang chọn)
    Element.prototype.scrollIntoView = vi.fn();
    vi.spyOn(categoriesApi, "listAll").mockResolvedValue({ items: [], page: 1, pageSize: 100, totalCount: 0, totalPages: 0 });
    vi.spyOn(questionsApi, "tags").mockResolvedValue([]);
    vi.spyOn(questionSetsApi, "list").mockResolvedValue({
      items: [{ id: "s1", name: "Chuyên đề hàm số", sourceFileName: "a.md", questionCount: 200, createdAt: "2026-12-23T02:00:00Z", createdByName: "Admin" }],
      page: 1, pageSize: 100, totalCount: 1, totalPages: 1,
    });
  };

  it("thêm quy tắc theo file đã đẩy; ô điểm trống thì chưa thêm được; server từ chối thì giữ nguyên ô đã nhập", async () => {
    setup();
    const add = vi.spyOn(examsApi, "addPoolRule").mockRejectedValueOnce(new Error("không đủ câu")).mockResolvedValue({} as never);
    show(<PoolRulesCard examId="e1" version={version([])} canEdit change={change} />);
    const submit = screen.getByRole("button", { name: "Thêm quy tắc" });
    expect(submit).toBeDisabled();
    await userEvent.click(screen.getAllByRole("combobox").find((el) => el.id === "pool-question-set")!);
    await userEvent.click(await screen.findByRole("option", { name: /Chuyên đề hàm số/ }));
    const score = screen.getByLabelText("Điểm mỗi câu");
    await userEvent.type(score, "0,2");
    await userEvent.click(submit);
    expect(add).toHaveBeenLastCalledWith("e1", "v1", {
      categoryIds: [], difficulties: [], tags: [], questionType: null, drawCount: 5, scorePerQuestion: 0.2, questionSetId: "s1",
    });
    expect(score).toHaveValue("0,2");
    await userEvent.click(submit);
    await waitFor(() => expect(score).toHaveValue(""));
  }, 20_000);

  it("cột Tiêu chí ghi tên ngân hàng nhỏ", () => {
    setup();
    show(<PoolRulesCard examId="e1" version={version([], [rule({ questionSetId: "s1", questionSetName: "Chuyên đề hàm số" })])} canEdit={false} change={change} />);
    expect(screen.getByText("Ngân hàng nhỏ “Chuyên đề hàm số”")).toBeInTheDocument();
  });
});
