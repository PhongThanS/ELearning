import type { ReactNode } from "react";
import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter, Route, Routes } from "react-router";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import i18n from "../../i18n";
import { studentApi, videosApi } from "../../services/api";
import { LessonWatchView, StudentVideoWatchPage, openLessonInNewTab } from "./VideoWatchPage";
import { ToastProvider } from "../../components/common/Feedback";
import type { StudentResult, VideoLesson } from "../../types/api";

const lesson = {
  id: "v1",
  title: "Giới hạn hàm số",
  videoUrl: "https://youtu.be/abcdefghijk",
  documentUrl: "https://drive.google.com/file/d/1234567890abcdef/view",
  classrooms: [],
} as unknown as VideoLesson;

function wrap(node: ReactNode) {
  return render(
    <QueryClientProvider client={new QueryClient()}>
      <ToastProvider>
        <MemoryRouter>{node}</MemoryRouter>
      </ToastProvider>
    </QueryClientProvider>,
  );
}

/** Iframe YouTube của bài (tiêu đề ở thanh trên cũng có title trùng tên bài). */
const videoFrame = () => screen.queryAllByTitle("Giới hạn hàm số").find((e) => e.tagName === "IFRAME");

describe("LessonWatchView", () => {
  afterEach(() => vi.restoreAllMocks());

  it("khung tài liệu luôn có liên kết mở trực tiếp (điện thoại có thể không xem được bản nhúng)", () => {
    wrap(<LessonWatchView video={lesson} />);

    const link = screen.getByRole("link", { name: "Mở tài liệu trong tab mới" });
    expect(link).toHaveAttribute("href", "https://drive.google.com/file/d/1234567890abcdef/view");
    expect(link).toHaveAttribute("target", "_blank");
    expect(screen.getByTitle("Tài liệu: Giới hạn hàm số")).toHaveAttribute("src", "https://drive.google.com/file/d/1234567890abcdef/preview");
    // Nạp không kèm cookie Google để không bị chuyển sang trang đăng nhập
    expect(screen.getByTitle("Tài liệu: Giới hạn hàm số")).toHaveAttribute("credentialless");
  });

  it("bật / tắt Video và Tài liệu như file thiết kế, luôn còn ít nhất một khung", async () => {
    wrap(<LessonWatchView video={lesson} />);
    const video = screen.getByRole("button", { name: "Video" });
    const doc = screen.getByRole("button", { name: "Tài liệu" });
    expect(video).toHaveAttribute("aria-pressed", "true");
    expect(doc).toHaveAttribute("aria-pressed", "true");

    await userEvent.click(video);
    expect(video).toHaveAttribute("aria-pressed", "false");
    expect(videoFrame()).toBeUndefined();

    // Tắt nốt tài liệu thì video tự bật lại
    await userEvent.click(doc);
    expect(doc).toHaveAttribute("aria-pressed", "false");
    expect(video).toHaveAttribute("aria-pressed", "true");
    expect(videoFrame()).toBeDefined();
    expect(screen.getByRole("button", { name: "Đóng" })).toBeInTheDocument();
  });

  it("học viên có thẻ Luyện đề trong khung bên phải", async () => {
    const withPractice = { ...lesson, practiceExams: [{ id: "e1", code: "L1", name: "Luyện giới hạn" }] } as unknown as VideoLesson;
    wrap(<LessonWatchView video={withPractice} student />);
    await userEvent.click(screen.getByRole("tab", { name: "Luyện đề" }));
    expect(screen.getByRole("heading", { name: "Luyện đề ngay cạnh video" })).toBeInTheDocument();
    expect(screen.getByRole("button", { name: /Bắt đầu luyện đề/ })).toBeInTheDocument();
  });

  it("mở từ nút Tài liệu PDF: tài liệu bật, video tắt; bật lại video được", async () => {
    const popup = vi.spyOn(window, "open").mockReturnValue(null);
    openLessonInNewTab("/student/videos", "v1", "document");
    const url = popup.mock.calls[0]![0] as string;
    openLessonInNewTab("/admin/videos", "v1");
    expect(popup).toHaveBeenLastCalledWith("/admin/videos/v1/watch", "_blank", "noopener");

    vi.spyOn(videosApi, "getForStudent").mockResolvedValue(lesson);
    render(
      <QueryClientProvider client={new QueryClient()}>
        <ToastProvider>
          <MemoryRouter initialEntries={[url]}>
            <Routes>
              <Route path="/student/videos/:id/watch" element={<StudentVideoWatchPage />} />
            </Routes>
          </MemoryRouter>
        </ToastProvider>
      </QueryClientProvider>,
    );
    const video = await screen.findByRole("button", { name: "Video" });
    expect(video).toHaveAttribute("aria-pressed", "false");
    expect(screen.getByRole("button", { name: "Tài liệu" })).toHaveAttribute("aria-pressed", "true");
    expect(videoFrame()).toBeUndefined();

    await userEvent.click(video);
    expect(videoFrame()).toBeDefined();
  });

  it("documentOnly nhưng bài không có tài liệu thì mở video như thường", () => {
    wrap(<LessonWatchView video={{ ...lesson, documentUrl: null } as unknown as VideoLesson} student documentOnly />);
    expect(videoFrame()).toBeDefined();
  });

  describe("nộp đề luyện trong khung", () => {
    const practiceExams = [{ id: "e1", code: "L1", name: "Luyện giới hạn" }];
    const submitPractice = async (video: VideoLesson, result: Partial<StudentResult> = { scoreVisible: false }) => {
      vi.spyOn(videosApi, "startPractice").mockResolvedValue({ examId: "e1", ready: true, alreadyAttempted: false } as never);
      vi.spyOn(studentApi, "start").mockResolvedValue({ attemptId: "a1" } as never);
      // Lượt đã kết thúc: khung chuyển ngay sang màn "Đã nộp bài"
      vi.spyOn(studentApi, "attempt").mockResolvedValue({ attemptId: "a1", status: "SUBMITTED" } as never);
      vi.spyOn(studentApi, "result").mockResolvedValue(result as StudentResult);
      wrap(<LessonWatchView video={video} student />);
      await userEvent.click(screen.getByRole("button", { name: "Luyện đề" }));
      expect(await screen.findByRole("heading", { name: "Đã nộp bài" })).toBeInTheDocument();
    };

    it("có nút Quay lại tài liệu; mở lại thẻ Luyện đề vẫn thấy kết quả", async () => {
      await submitPractice({ ...lesson, practiceExams } as unknown as VideoLesson);
      expect(screen.getByRole("link", { name: "Xem kết quả chi tiết" })).toBeInTheDocument();
      expect(screen.getByRole("button", { name: "Làm lại" })).toBeInTheDocument();

      await userEvent.click(screen.getByRole("button", { name: "Quay lại tài liệu" }));
      expect(screen.getByTitle("Tài liệu: Giới hạn hàm số")).toBeInTheDocument();

      await userEvent.click(screen.getByRole("tab", { name: "Luyện đề" }));
      expect(screen.getByRole("heading", { name: "Đã nộp bài" })).toBeInTheDocument();
    });

    it("bài không có tài liệu thì không có nút đó", async () => {
      await submitPractice({ ...lesson, documentUrl: null, practiceExams } as unknown as VideoLesson);
      expect(screen.queryByRole("button", { name: "Quay lại tài liệu" })).toBeNull();
    });

    const waitingForTeacher = () => screen.queryByText(i18n.t("result.pendingManual"));
    const hiddenByPolicy = () => screen.queryByText("Điểm sẽ hiện khi giáo viên cho phép xem.");

    it("bài có tự luận chờ chấm: ghi đang chờ chấm, không ghi chờ giáo viên cho phép xem (D-93)", async () => {
      await submitPractice({ ...lesson, practiceExams } as unknown as VideoLesson, { scoreVisible: false, pendingManualGrading: true });
      await vi.waitFor(() => expect(waitingForTeacher()).toBeInTheDocument());
      expect(hiddenByPolicy()).toBeNull();
    });

    it("điểm bị ẩn theo cài đặt của đề, không chờ chấm: giữ câu cũ", async () => {
      await submitPractice({ ...lesson, practiceExams } as unknown as VideoLesson, { scoreVisible: false, pendingManualGrading: false });
      await vi.waitFor(() => expect(hiddenByPolicy()).toBeInTheDocument());
      expect(waitingForTeacher()).toBeNull();
    });
  });
});
