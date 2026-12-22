import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter, useLocation } from "react-router";
import { ToastProvider } from "../../components/common/Feedback";
import { questionReportsApi } from "../../services/api";
import { QuestionReportsPage } from "./QuestionReportsPage";

vi.mock("../auth/useAuth", () => ({ useAuth: () => ({ hasPermission: () => true }) }));

const row = (n: number, patch: object) => ({
  examQuestionId: `q${n}`, examId: "e1", examVersionId: "v1", examCode: "DE1", examName: "Đề một", versionNumber: 1, questionOrder: n, contentPreview: `Câu hỏi ${n}`,
  questionType: "SINGLE_CHOICE", sourceQuestionId: null, isVoided: false, reportCount: 3, openCount: 0, resolvedCount: 0, lastReportedAt: "2026-12-20T14:00:00Z", reasons: ["WRONG_ANSWER"], ...patch,
});
const rows = [row(1, { openCount: 2 }), row(2, { resolvedCount: 1 }), row(3, {})];

function Location() {
  const { pathname, search, hash, state } = useLocation();
  return <output>{JSON.stringify({ url: pathname + search + hash, state })}</output>;
}

function show(items: object[] = rows, url = "/admin/question-reports?status=ALL&keyword=abc") {
  const list = vi.spyOn(questionReportsApi, "list").mockResolvedValue({ items, page: 1, pageSize: 20, totalCount: items.length, totalPages: 1 } as never);
  vi.spyOn(questionReportsApi, "get").mockResolvedValue({
    summary: rows[0], content: "Nội dung", contentFormat: "MARKDOWN", answerDataType: null, score: 1, options: [], acceptedAnswers: [], correctAnswerNumber: null,
    explanation: null, theoryBasis: null, reports: [], media: {},
  } as never);
  render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <ToastProvider>
        <MemoryRouter initialEntries={[url]}>
          <QuestionReportsPage />
          <Location />
        </MemoryRouter>
      </ToastProvider>
    </QueryClientProvider>,
  );
  return list;
}

afterEach(() => vi.restoreAllMocks());

describe("QuestionReportsPage", () => {
  it("cột cuối theo kết luận: Kiểm tra, Đã sửa, Không lỗi", async () => {
    show();
    const cells = Array.from((await screen.findByText(/Câu hỏi 1/)).closest("tbody")!.rows).map((r) => r.cells[r.cells.length - 1]!.textContent);
    expect(cells).toEqual(["Kiểm tra", "Đã sửa", "Không lỗi"]);
  });

  it("nút sửa đáp án mở đúng câu của phiên bản bị báo và quay lại đúng bộ lọc", async () => {
    const list = show();
    expect(list).toHaveBeenCalledWith(expect.objectContaining({ keyword: "abc", status: undefined }));
    await userEvent.click(await screen.findByRole("button", { name: "Kiểm tra" }));
    const dialog = await screen.findByRole("dialog");
    expect(await within(dialog).findByRole("button", { name: "Câu không lỗi" })).toBeInTheDocument();
    expect(within(dialog).getByRole("button", { name: "Đã sửa xong" })).toBeInTheDocument();
    await userEvent.click(within(dialog).getByRole("link", { name: "Sửa đáp án / hủy câu" }));
    const location = JSON.parse(screen.getByRole("status", { hidden: true, name: "" }).textContent!) as { url: string; state: { backTo: string } };
    await waitFor(() => expect(location.url).toBe("/admin/exams/e1/versions/v1#cau-q1"));
    expect(location.state.backTo).toBe("/admin/question-reports?status=ALL&keyword=abc");
  });

  it("không có câu chờ xử lý thì báo trống", async () => {
    show([], "/admin/question-reports");
    expect(await screen.findByText("Không có câu hỏi nào đang chờ xử lý.")).toBeInTheDocument();
  });
});
