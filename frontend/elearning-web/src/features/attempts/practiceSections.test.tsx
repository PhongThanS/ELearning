import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter, Route, Routes } from "react-router";
import { studentApi } from "../../services/api";
import type { StudentExamItem } from "../../types/api";
import { StudentExamsPage, StudentPracticeSectionPage } from "./StudentPages";

vi.mock("../auth/useAuth", () => ({ useAuth: () => ({ user: { fullName: "An" }, hasPermission: () => false }) }));

const exam = (n: number): StudentExamItem => ({
  examId: `e${n}`,
  code: `DE-${n}`,
  name: `Đề số ${n}`,
  kind: "PRACTICE",
  startAt: null,
  endAt: null,
  durationMinutes: 0,
  questionCount: 5,
  maxAttempts: 0,
  usedAttempts: 0,
  remainingAttempts: 0,
  inProgressAttemptId: null,
  availability: "AVAILABLE",
  officialScore: null,
});

/** Mục có 20 đề; trả đúng một trang như server. */
function mockPracticeRoom() {
  vi.spyOn(studentApi, "practiceRoom").mockResolvedValue([
    { id: "s1", name: "Toán 10", description: null, examCount: 20, parentId: null },
  ]);
  return vi.spyOn(studentApi, "exams").mockImplementation(async (q) => {
    const { page, pageSize } = q as { page: number; pageSize: number };
    const all = Array.from({ length: 20 }, (_, i) => exam(i + 1));
    return { items: all.slice((page - 1) * pageSize, page * pageSize), page, pageSize, totalCount: 20, totalPages: Math.ceil(20 / pageSize) };
  });
}

function renderAt(path: string) {
  render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <MemoryRouter initialEntries={[path]}>
        <Routes>
          <Route path="/student/exams" element={<StudentExamsPage />} />
          <Route path="/student/exams/sections/:sectionId" element={<StudentPracticeSectionPage />} />
        </Routes>
      </MemoryRouter>
    </QueryClientProvider>,
  );
}

describe("Phòng luyện của học sinh", () => {
  afterEach(() => vi.restoreAllMocks());

  it("thẻ đề tính điểm không giới hạn giờ không bị gọi là đề luyện tập (BUG-D01)", async () => {
    mockPracticeRoom().mockResolvedValue({ items: [{ ...exam(1), kind: "GRADED" }, exam(2)], page: 1, pageSize: 9, totalCount: 2, totalPages: 1 });
    renderAt("/student/exams/sections/s1");

    expect(await screen.findByText(/^Không giới hạn thời gian ·/)).toBeInTheDocument();
    expect(screen.getByText(/^Không giới hạn thời gian \(Đề luyện tập\) ·/)).toBeInTheDocument();
  });

  it("mỗi mục là một ô; bấm ô mở trang riêng của mục, 9 đề mỗi trang", async () => {
    const exams = mockPracticeRoom();
    renderAt("/student/exams");

    expect(await screen.findByRole("heading", { level: 2, name: "Toán 10" })).toBeInTheDocument();
    expect(screen.queryByText("Đề số 1")).not.toBeInTheDocument();

    await userEvent.click(screen.getByRole("link", { name: "Mở mục Toán 10" }));

    expect(await screen.findByRole("heading", { level: 1, name: "Toán 10" })).toBeInTheDocument();
    expect(await screen.findByText("Đề số 9")).toBeInTheDocument();
    expect(screen.queryByText("Đề số 10")).not.toBeInTheDocument();
    expect(exams).toHaveBeenLastCalledWith({ page: 1, pageSize: 9, sectionId: "s1", keyword: undefined });

    await userEvent.click(screen.getByRole("button", { name: "Trang sau" }));
    expect(await screen.findByText("Đề số 10")).toBeInTheDocument();
  });

  it("mục có mục con: hiện ô các mục con (và ô Đề chung); vào mục con mới ra danh sách đề", async () => {
    vi.spyOn(studentApi, "practiceRoom").mockResolvedValue([
      { id: "s1", name: "Toán 10", description: null, examCount: 1, parentId: null },
      { id: "c1", name: "Đề GK1", description: null, examCount: 2, parentId: "s1" },
    ]);
    const exams = vi.spyOn(studentApi, "exams").mockImplementation(async (q) => {
      const { sectionId } = q as { sectionId: string };
      const items = sectionId === "c1" ? [exam(21), exam(22)] : [exam(1)];
      return { items, page: 1, pageSize: 9, totalCount: items.length, totalPages: 1 };
    });
    renderAt("/student/exams/sections/s1");

    expect(await screen.findByRole("heading", { level: 2, name: "Đề GK1" })).toBeInTheDocument();
    expect(screen.getByRole("heading", { level: 2, name: "Đề chung" })).toBeInTheDocument();
    expect(screen.queryByText("Đề số 1")).not.toBeInTheDocument();
    expect(exams).not.toHaveBeenCalled();

    await userEvent.click(screen.getByRole("link", { name: "Mở mục Đề GK1" }));
    expect(await screen.findByText("Đề số 22")).toBeInTheDocument();
    expect(exams).toHaveBeenLastCalledWith({ page: 1, pageSize: 9, sectionId: "c1", keyword: undefined });
  });

  it("mục không tồn tại thì báo không tìm thấy", async () => {
    mockPracticeRoom();
    renderAt("/student/exams/sections/khong-co");

    expect(await screen.findByText("Không tìm thấy mục này.")).toBeInTheDocument();
  });
});
