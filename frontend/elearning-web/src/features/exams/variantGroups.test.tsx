import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen } from "@testing-library/react";
import { MemoryRouter, Route, Routes } from "react-router";
import { ToastProvider } from "../../components/common/Feedback";
import { fakeServer, ok } from "../../test/fakeServer";
import type { PoolRule, VersionDetail, VersionQuestion } from "../../types/api";
import { VersionBuilderPage } from "./VersionBuilderPage";

vi.mock("../auth/useAuth", () => ({ useAuth: () => ({ hasPermission: () => true }) }));

const rule = (over: Partial<PoolRule> = {}) =>
  ({
    id: `r${over.order ?? 1}`, order: 1, categoryIds: [], categoryNames: [], difficulties: [], tags: [], questionType: null, drawCount: 20, scorePerQuestion: 1,
    candidateCount: 35, distinctCandidateCount: 35, variantGroupsChanged: false, questionSetId: null, questionSetName: null, ...over,
  }) as PoolRule;
const question = (order: number, variantGroupId: string | null) =>
  ({
    id: `q${order}`, order, sourceCode: `S${order}`, content: `Câu ${order}`, contentFormat: "MARKDOWN", questionType: "SINGLE_CHOICE", score: 1, options: [], acceptedAnswers: [],
    poolRuleId: null, variantGroupId,
  }) as unknown as VersionQuestion;

let server: ReturnType<typeof fakeServer>;
afterEach(() => server.restore());

async function open(over: Partial<VersionDetail>) {
  const version = {
    id: "v1", versionNumber: 1, status: "DRAFT", questions: [], poolRules: [], questionCount: 0, maxScore: 0, durationMinutes: 45, missingScoreCount: 0,
    essayGradingMode: "MANUAL", poolVariantShortage: 0, rowVersion: "a", ...over,
  };
  server = fakeServer((config) => {
    if (config.url === "/exams/e1") return ok({ id: "e1", code: "DE1", name: "Đề 1", kind: "GRADED", categoryId: null, categoryName: null, publishedVersionId: null });
    if (config.url === "/exams/e1/versions/v1") return ok(version);
    return ok(config.url === "/questions/tags" ? [] : { items: [], page: 1, pageSize: 100, totalCount: 0, totalPages: 0 });
  });
  render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <ToastProvider>
        <MemoryRouter initialEntries={["/admin/exams/e1/versions/v1"]}>
          <Routes>
            <Route path="/admin/exams/:id/versions/:versionId" element={<VersionBuilderPage />} />
          </Routes>
        </MemoryRouter>
      </ToastProvider>
    </QueryClientProvider>,
  );
  await screen.findByRole("heading", { name: "Pool ngẫu nhiên" });
}

describe("trang soạn đề: nhóm biến thể (D-106)", () => {
  it("quy tắc thiếu câu khác nhóm: nhãn đỏ và số còn thiếu; không lặp lỗi của cả đề (AC-33)", async () => {
    await open({ poolRules: [rule({ distinctCandidateCount: 15 })], poolVariantShortage: 5 });
    expect(screen.getByText("35 câu ứng viên, 15 câu khác nhóm")).toHaveClass("bg-danger");
    expect(screen.getByText("Thiếu 5 câu khác nhóm biến thể.")).toBeInTheDocument();
    expect(screen.queryByText(/Các quy tắc pool dùng chung/)).toBeNull();
  });

  it("từng quy tắc đủ mà cả đề thiếu: báo một lỗi chung (AC-33)", async () => {
    await open({ poolRules: [rule({ distinctCandidateCount: 20 }), rule({ order: 2 })], poolVariantShortage: 3 });
    expect(screen.getByText(/Các quy tắc pool dùng chung nhóm biến thể: còn thiếu 3 câu khác nhóm\./)).toBeInTheDocument();
    expect(screen.queryByText(/^Thiếu/)).toBeNull();
    expect(screen.getByText("35 câu ứng viên")).not.toHaveClass("bg-danger");
  });

  it("nhóm trong ngân hàng đã đổi: nhắc bấm Làm mới (AC-36)", async () => {
    await open({ poolRules: [rule({ variantGroupsChanged: true })] });
    expect(screen.getByText("Nhóm biến thể đã thay đổi, bấm Làm mới.")).toBeInTheDocument();
  });

  it("thiếu cả câu ứng viên: chỉ nhãn đỏ như trước", async () => {
    await open({ poolRules: [rule({ candidateCount: 10, distinctCandidateCount: 8 })], poolVariantShortage: 12 });
    expect(screen.getByText("10 câu ứng viên, 8 câu khác nhóm")).toHaveClass("bg-danger");
    expect(screen.queryByText(/^Thiếu/)).toBeNull();
  });

  it("câu cố định cùng nhóm: nhắc đúng số thứ tự, không chặn", async () => {
    await open({ questions: [question(1, "g1"), question(2, null), question(3, "g1"), question(4, "g2")] });
    expect(screen.getByText("Câu 1, 3 cùng một nhóm biến thể, chỉ khác số liệu. Vẫn giữ được nếu bạn muốn.")).toBeInTheDocument();
  });

  it("phiên bản đã phát hành: không báo thiếu, không nhắc", async () => {
    await open({
      status: "PUBLISHED", poolRules: [rule({ distinctCandidateCount: 15, variantGroupsChanged: true })], poolVariantShortage: 5,
      questions: [question(1, "g1"), question(2, "g1")],
    });
    expect(screen.getByText("35 câu ứng viên, 15 câu khác nhóm")).not.toHaveClass("bg-danger");
    expect(screen.queryByText(/Thiếu|thiếu|đã thay đổi|cùng một nhóm/)).toBeNull();
  });
});
