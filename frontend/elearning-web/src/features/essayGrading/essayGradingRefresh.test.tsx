import { QueryClient, QueryClientProvider, useQuery } from "@tanstack/react-query";
import { render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { RouterProvider, createMemoryRouter } from "react-router";
import type { ReactNode } from "react";
import { ToastProvider } from "../../components/common/Feedback";
import { adminApi, examsApi } from "../../services/api";
import type { ExamDetail, VersionDetail } from "../../types/api";
import { AttemptActionDialogs } from "../exams/AttemptActionDialogs";
import { EditContentTab } from "../exams/EditContentTab";
import { VersionBuilderPage } from "../exams/VersionBuilderPage";
import { PendingEssaysBadge } from "./PendingEssaysBadge";

vi.mock("../auth/useAuth", () => ({ useAuth: () => ({ hasPermission: () => true }) }));
afterEach(() => vi.restoreAllMocks());

const version = {
  id: "v1", versionNumber: 1, status: "PUBLISHED", poolRules: [], media: {}, questionCount: 1, maxScore: 1, durationMinutes: 45,
  questions: [{
    id: "q1", order: 1, sourceQuestionId: null, sourceCode: null, sourceChanged: false, content: "Đề câu 1", contentFormat: "MARKDOWN", questionType: "ESSAY",
    answerDataType: null, score: 1, isVoided: false, options: [], acceptedAnswers: [], correctAnswerNumber: null, numericTolerance: null, poolRuleId: null,
  }],
} as unknown as VersionDetail;
const exam = {
  id: "e1", code: "DE1", name: "Đề một", status: "PUBLISHED", publishedVersionId: "v1", draftVersionId: null,
  versions: [{ id: "v1", versionNumber: 1, status: "PUBLISHED" }],
} as unknown as ExamDetail;

/** Danh sách câu của trang chấm đang mở. */
function Queue() {
  const query = useQuery({ queryKey: ["manual-grading", "e1", "PENDING", 1], queryFn: () => adminApi.manualGrading("e1", {}) });
  return <p>Còn {query.data?.totalCount} câu</p>;
}

function show(node: ReactNode, pending: () => number) {
  vi.spyOn(adminApi, "essayGradingPendingCount").mockImplementation(async () => pending());
  vi.spyOn(adminApi, "manualGrading").mockImplementation(async () => ({ items: [], page: 1, pageSize: 10, totalCount: pending(), totalPages: 1 }));
  const router = createMemoryRouter(
    [{ path: "/exams/:id/versions/:versionId", element: <><PendingEssaysBadge /><Queue />{node}</> }],
    { initialEntries: ["/exams/e1/versions/v1"] },
  );
  render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false, staleTime: Infinity } } })}>
      <ToastProvider>
        <RouterProvider router={router} />
      </ToastProvider>
    </QueryClientProvider>,
  );
}

describe("số chờ chấm làm mới ngay (AC-06, D-90)", () => {
  it("hủy lượt thi", async () => {
    let pending = 2;
    vi.spyOn(adminApi, "cancel").mockImplementation(async () => {
      pending = 1;
      return {} as never;
    });
    show(<AttemptActionDialogs attemptId="a1" action="cancel" onClose={() => undefined} />, () => pending);
    expect(await screen.findByTitle("2 bài chờ chấm")).toBeInTheDocument();
    const dialog = screen.getByRole("dialog");
    await userEvent.type(within(dialog).getByRole("textbox"), "Thi nhầm đề");
    await userEvent.click(within(dialog).getAllByRole("button").at(-1)!);
    expect(await screen.findByTitle("1 bài chờ chấm")).toBeInTheDocument();
    expect(await screen.findByText("Còn 1 câu")).toBeInTheDocument();
  });

  // Trang phiên bản đề: trang Câu hỏi bị báo lỗi dẫn tới đây để hủy câu
  it.each([
    ["tab Sửa nội dung", <EditContentTab key="tab" exam={exam} />, true],
    ["trang phiên bản đề", <VersionBuilderPage key="page" />, false],
  ])("hủy câu tự luận ở %s", async (_, node, savesLater) => {
    let pending = 1;
    vi.spyOn(examsApi, "get").mockResolvedValue(exam);
    vi.spyOn(examsApi, "version").mockResolvedValue(version);
    const cancel = vi.spyOn(examsApi, "voidQuestion").mockImplementation(async () => {
      pending = 0;
      return { correctionId: "x", affectedAttempts: 1, changedResults: 1 } as never;
    });
    show(node, () => pending);
    expect(await screen.findByTitle("1 bài chờ chấm")).toBeInTheDocument();
    await userEvent.click(await screen.findByRole("button", { name: /Hủy câu/ }));
    if (savesLater) await userEvent.click(screen.getByRole("button", { name: /Lưu & chấm lại/ }));
    const dialog = await screen.findByRole("dialog");
    await userEvent.type(within(dialog).getByRole("textbox"), "Đề sai");
    await userEvent.click(within(dialog).getAllByRole("button").at(-1)!);
    await waitFor(() => expect(cancel).toHaveBeenCalled());
    await waitFor(() => expect(screen.queryByTitle(/bài chờ chấm/)).toBeNull());
    expect(await screen.findByText("Còn 0 câu")).toBeInTheDocument();
  });
});
