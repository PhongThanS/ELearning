import type { ReactNode } from "react";
import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter } from "react-router";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { LessonWatchView } from "./VideoWatchPage";
import { ToastProvider } from "../../components/common/Feedback";
import type { VideoLesson } from "../../types/api";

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
});
