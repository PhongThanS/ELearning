import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter } from "react-router";
import { ToastProvider } from "../../components/common/Feedback";
import { studentApi, videosApi } from "../../services/api";
import type { VideoLesson } from "../../types/api";
import { StudentVideoPages } from "./StudentVideoPages";

describe("Video bài giảng của học viên", () => {
  afterEach(() => vi.restoreAllMocks());

  it("bảy cột, ghi chú dưới tên bài; Tài liệu PDF mở màn xem chỉ có tài liệu; tìm khi ngừng gõ", async () => {
    vi.spyOn(studentApi, "categories").mockResolvedValue([]);
    vi.spyOn(studentApi, "classes").mockResolvedValue([]);
    const list = vi.spyOn(videosApi, "listForStudent").mockResolvedValue({
      items: [
        {
          id: "v1", title: "Giới hạn", description: "Xem kỹ phần 2", createdAt: "2026-12-10T03:00:00Z", classrooms: [], isActive: true,
          videoUrl: "https://youtu.be/abcdefghijk", documentUrl: "https://drive.google.com/file/d/1234567890abcdef/view",
        } as unknown as VideoLesson,
      ],
      page: 1, pageSize: 20, totalCount: 1, totalPages: 1,
    });
    const popup = vi.spyOn(window, "open").mockReturnValue(null);
    const { container } = render(
      <QueryClientProvider client={new QueryClient()}>
        <ToastProvider>
          <MemoryRouter><StudentVideoPages /></MemoryRouter>
        </ToastProvider>
      </QueryClientProvider>,
    );

    expect(await screen.findByText("Xem kỹ phần 2")).toHaveClass("video-note-line");
    expect(screen.getAllByRole("columnheader").map((h) => h.textContent)).toEqual([
      "STT", "Ngày", "Tên bài", "Xem video", "Link tài liệu", "Link BTVN", "Đề luyện",
    ]);
    // Ba ô lọc có biểu tượng thư mục, lớp, lịch; ô tháng vẫn đọc được tên
    expect([...container.querySelectorAll(".sp-sel > .bi")].map((i) => i.classList[1])).toEqual(["bi-folder", "bi-bank", "bi-calendar3"]);
    expect(screen.getByRole("combobox", { name: "Lọc theo tháng" })).toBeInTheDocument();
    await userEvent.click(screen.getByRole("button", { name: /Tài liệu PDF/ }));
    expect(popup).toHaveBeenLastCalledWith("/student/videos/v1/watch?open=document", "_blank", "noopener");
    await userEvent.click(screen.getByRole("button", { name: /Xem video/ }));
    expect(popup).toHaveBeenLastCalledWith("/student/videos/v1/watch", "_blank", "noopener");

    await userEvent.type(screen.getByRole("searchbox"), "abc");
    await vi.waitFor(() => expect(list).toHaveBeenLastCalledWith(expect.objectContaining({ keyword: "abc", page: 1 })));
    expect(list.mock.calls.filter(([q]) => q?.keyword)).toHaveLength(1);
  });
});
