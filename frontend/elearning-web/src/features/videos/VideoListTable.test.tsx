import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import type { VideoLesson } from "../../types/api";
import { VideoListTable } from "./VideoListTable";

const video = (over: Partial<VideoLesson>) =>
  ({
    id: "v1", title: "Hàm số bậc hai", description: "Xem kỹ ví dụ 3", createdAt: "2026-12-10T02:00:00Z", isActive: true,
    documentUrl: "https://drive.google.com/file/d/1AbCdEfGhIjKlMnOpQrStUvWxYz012345/view", homeworkUrl: null, categoryName: null, classrooms: [],
    ...over,
  }) as unknown as VideoLesson;

const base = { page: 1, pageSize: 20, totalCount: 1, onWatch: () => undefined };

describe("VideoListTable", () => {
  it("mặc định (quản trị) giữ cột Ghi chú và hộp xem PDF", () => {
    const { container } = render(<VideoListTable {...base} videos={[video({})]} />);
    expect(screen.getByRole("columnheader", { name: "Ghi chú" })).toBeInTheDocument();
    expect(container.querySelector(".video-note-line")).toBeNull();
    expect(container.querySelector(".video-list-stack")).toBeNull();
  });

  it("trang học viên: ghi chú dưới tên bài, bấm tài liệu gọi onOpenDocument", async () => {
    const onOpenDocument = vi.fn();
    const v = video({});
    const { container } = render(<VideoListTable {...base} videos={[v]} noteUnderTitle stackOnMobile onOpenDocument={onOpenDocument} />);
    expect(screen.queryByRole("columnheader", { name: "Ghi chú" })).not.toBeInTheDocument();
    expect(container.querySelector(".video-title-cell .video-note-line")).toHaveTextContent("Xem kỹ ví dụ 3");
    await userEvent.click(screen.getByRole("button", { name: "Tài liệu PDF" }));
    expect(onOpenDocument).toHaveBeenCalledWith(v);
  });

  it("link tài liệu không phải Google Drive thì không có nút", () => {
    render(<VideoListTable {...base} videos={[video({ documentUrl: "https://example.com/a.pdf" })]} noteUnderTitle onOpenDocument={() => undefined} />);
    expect(screen.queryByRole("button", { name: "Tài liệu PDF" })).not.toBeInTheDocument();
  });
});
