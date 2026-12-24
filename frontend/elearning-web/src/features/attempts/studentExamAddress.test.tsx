import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { RouterProvider, createMemoryRouter } from "react-router";
import type { MockInstance } from "vitest";
import { ToastProvider } from "../../components/common/Feedback";
import { studentApi, videosApi } from "../../services/api";
import { ApiError } from "../../services/apiClient";
import type { StudentExamDetail, VideoLesson } from "../../types/api";
import { PracticeButton } from "../videos/PracticeButton";
import { StudentExamDetailPage } from "./StudentPages";

const ID = "01a2a26e-3231-7b3b-b2c1-3e85eb6cc0df";
const SLUG = "De-HK2-Toan-12";

const detail = (over: Partial<StudentExamDetail> = {}) =>
  ({
    examId: ID, slug: SLUG, code: "DE1", name: "Đề HK2 Toán 12", kind: "PRACTICE", startAt: null, endAt: null, durationMinutes: 45, questionCount: 10, maxAttempts: 1,
    usedAttempts: 3, remainingAttempts: 1, inProgressAttemptId: null, officialScore: null, availability: "AVAILABLE", description: null, instructions: null, maxScore: 10,
    passPercentage: null, attempts: [], ...over,
  }) as unknown as StudentExamDetail;

const video = { id: "v1", practiceExams: [{ id: ID, name: "Đề HK2 Toán 12" }] } as unknown as VideoLesson;

function open(entries: string[]) {
  const router = createMemoryRouter(
    [
      { path: "/student/exams", element: <p>Phòng luyện</p> },
      { path: "/student/exams/:examId", element: <StudentExamDetailPage /> },
      { path: "/student/attempts/:id", element: <p>Làm bài</p> },
      { path: "/video", element: <PracticeButton video={video} /> },
    ],
    { initialEntries: entries },
  );
  const client = new QueryClient({ defaultOptions: { queries: { retry: false, staleTime: 30_000 } } });
  render(
    <QueryClientProvider client={client}>
      <ToastProvider>
        <RouterProvider router={router} />
      </ToastProvider>
    </QueryClientProvider>,
  );
  return router;
}

const title = () => screen.findByRole("heading", { name: "Đề HK2 Toán 12" });
let byId: MockInstance<typeof studentApi.exam>;
let bySlug: MockInstance<typeof studentApi.examBySlug>;

beforeEach(() => {
  byId = vi.spyOn(studentApi, "exam").mockResolvedValue(detail());
  bySlug = vi.spyOn(studentApi, "examBySlug").mockResolvedValue(detail());
});
afterEach(() => vi.restoreAllMocks());

describe("địa chỉ trang đề theo tên (D-91)", () => {
  it("mở bằng tên: gọi by-slug, bắt đầu làm bài bằng mã đề", async () => {
    const start = vi.spyOn(studentApi, "start").mockResolvedValue({ attemptId: "a1" } as never);
    const router = open([`/student/exams/${SLUG}`]);
    await title();
    expect(bySlug).toHaveBeenCalledWith(SLUG);
    expect(byId).not.toHaveBeenCalled();
    await userEvent.click(screen.getByRole("button", { name: "Bắt đầu làm bài" }));
    await userEvent.click(within(await screen.findByRole("dialog")).getAllByRole("button").at(-1)!);
    await waitFor(() => expect(router.state.location.pathname).toBe("/student/attempts/a1"));
    expect(start).toHaveBeenCalledWith(ID);
  });

  it("mở bằng mã: đổi địa chỉ sang tên, giữ query string, không tải lại; Quay lại một lần về trang trước", async () => {
    const router = open(["/student/exams", `/student/exams/${ID}?tu=zalo`]);
    await title();
    await waitFor(() => expect(router.state.location.pathname).toBe(`/student/exams/${SLUG}`));
    expect(router.state.location.search).toBe("?tu=zalo");
    expect(screen.getByRole("heading", { name: "Đề HK2 Toán 12" })).toBeInTheDocument();
    expect(byId).toHaveBeenCalledTimes(1);
    expect(bySlug).not.toHaveBeenCalled();
    await router.navigate(-1);
    expect(await screen.findByText("Phòng luyện")).toBeInTheDocument();
  });

  it("sai hoa / thường thì đổi về đúng dạng", async () => {
    const router = open([`/student/exams/${SLUG.toLowerCase()}`]);
    await title();
    await waitFor(() => expect(router.state.location.pathname).toBe(`/student/exams/${SLUG}`));
    expect(bySlug).toHaveBeenCalledTimes(1);
  });

  it("đề không có địa chỉ theo tên thì giữ nguyên mã", async () => {
    byId.mockResolvedValue(detail({ slug: null }));
    const router = open([`/student/exams/${ID}`]);
    await title();
    expect(router.state.location.pathname).toBe(`/student/exams/${ID}`);
  });

  it("tên không tồn tại hoặc đề ngoài quyền: báo lỗi như mã sai", async () => {
    bySlug.mockRejectedValue(new ApiError(404, "EXAM_NOT_FOUND", "Không tìm thấy đề thi.", [], null));
    open(["/student/exams/khong-co"]);
    expect(await screen.findByRole("alert")).toHaveTextContent("Không tìm thấy đề thi");
  });

  it("làm lại đề luyện từ video khi trang đề còn trong bộ nhớ: không hiện số lượt cũ", async () => {
    const router = open([`/student/exams/${ID}`]);
    expect(await screen.findByText(/đã làm 3 lần/)).toBeInTheDocument();
    await waitFor(() => expect(router.state.location.pathname).toBe(`/student/exams/${SLUG}`));
    await router.navigate("/video");

    byId.mockResolvedValue(detail({ usedAttempts: 0 }));
    bySlug.mockResolvedValue(detail({ usedAttempts: 0 }));
    vi.spyOn(videosApi, "startPractice").mockResolvedValue({ ready: true, alreadyAttempted: false, examId: ID, examName: "", attemptCount: 0 } as never);
    await userEvent.click(await screen.findByRole("button", { name: "Luyện đề" }));
    await waitFor(() => expect(router.state.location.pathname).toBe(`/student/exams/${SLUG}`));
    expect(screen.getByText(/đã làm 0 lần/)).toBeInTheDocument();
  });
});
