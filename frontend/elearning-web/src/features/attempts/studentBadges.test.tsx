import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen } from "@testing-library/react";
import type { ReactNode } from "react";
import { MemoryRouter, Route, Routes } from "react-router";
import "../../i18n";
import { studentApi } from "../../services/api";
import { ReportQuestionButton } from "../questionReports/StudentQuestionReports";
import { CategoryScoreCard } from "./CategoryScoreCard";
import { StudentPracticeSectionPage } from "./StudentPages";

vi.mock("../auth/useAuth", () => ({ useAuth: () => ({ user: { fullName: "An" }, hasPermission: () => false }) }));

const renderWith = (node: ReactNode) =>
  render(<QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>{node}</QueryClientProvider>);

/** Nhãn của học viên không dùng chữ trắng / chữ cam trên nền vàng, xanh trời (N3, N4, N5). */
describe("nhãn đủ tương phản", () => {
  afterEach(() => vi.restoreAllMocks());

  it("N3: điểm chuyên đề tô theo thang của cột Đánh giá", async () => {
    const row = (categoryId: string, averagePercentage: number) => ({ categoryId, categoryName: categoryId, parentName: null, examCount: 1, averagePercentage, bestPercentage: 95 });
    vi.spyOn(studentApi, "categoryScores").mockResolvedValue([row("a", 60), row("b", 70), row("c", 40)] as never);
    renderWith(<CategoryScoreCard />);

    expect(await screen.findByText("6")).toHaveClass("sp-badge", "b-blue");
    expect(screen.getByText("7")).toHaveClass("b-orange");
    expect(screen.getByText("4")).toHaveClass("b-red");
    expect(screen.getAllByText("9,5")[0]).toHaveClass("b-purple");
  });

  it('N4: "Đang làm dở" và "Đề luyện" dùng chữ tối', async () => {
    vi.spyOn(studentApi, "practiceRoom").mockResolvedValue([{ id: "s1", name: "Toán 10", description: null, examCount: 1, parentId: null }]);
    const exam = { examId: "e1", code: "D1", name: "Đề 1", kind: "PRACTICE", startAt: null, endAt: null, durationMinutes: 0, questionCount: 5, maxAttempts: 0, usedAttempts: 0, remainingAttempts: 0, inProgressAttemptId: "a1", availability: "IN_PROGRESS", officialScore: null };
    vi.spyOn(studentApi, "exams").mockResolvedValue({ items: [exam], page: 1, pageSize: 9, totalCount: 1, totalPages: 1 } as never);
    renderWith(
      <MemoryRouter initialEntries={["/s/s1"]}>
        <Routes>
          <Route path="/s/:sectionId" element={<StudentPracticeSectionPage />} />
        </Routes>
      </MemoryRouter>,
    );

    expect(await screen.findByText("Đang làm dở")).toHaveClass("bg-warning", "text-dark");
    expect(screen.getByText("Đề luyện")).toHaveClass("bg-info", "text-dark");
  });

  it('N5: nút "Đã báo lỗi" có nền vàng đặc thay cho chữ cam', () => {
    render(<ReportQuestionButton order={1} report={{ id: "r", questionOrder: 1, reason: "TYPO", note: null, status: "OPEN", resolutionNote: null } as never} onReport={() => {}} />);
    const button = screen.getByRole("button", { name: "Đã báo lỗi" });
    expect(button).toHaveClass("btn-warning");
    expect(button).not.toHaveClass("btn-outline-warning");
  });
});
