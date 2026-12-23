import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter } from "react-router";
import { ToastProvider } from "../../components/common/Feedback";
import { categoriesApi, classesApi, videosApi } from "../../services/api";
import { AdminVideoPages } from "./AdminVideoPages";

/** C2: tải danh sách lỗi mà trang hiện "Chưa có video bài giảng nào", dễ tưởng mất dữ liệu. */
describe("Video bài giảng: tải danh sách lỗi", () => {
  afterEach(() => vi.restoreAllMocks());

  it("báo lỗi và cho tải lại, không hiện danh sách trống", async () => {
    const empty = { items: [], page: 1, pageSize: 100, totalCount: 0, totalPages: 0 };
    vi.spyOn(categoriesApi, "list").mockResolvedValue(empty);
    vi.spyOn(classesApi, "listAll").mockResolvedValue([]);
    const list = vi.spyOn(videosApi, "list").mockRejectedValue(new Error("Mất kết nối"));
    render(
      <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
        <ToastProvider>
          <MemoryRouter>
            <AdminVideoPages />
          </MemoryRouter>
        </ToastProvider>
      </QueryClientProvider>,
    );
    const alert = await screen.findByRole("alert");
    expect(alert).toBeInTheDocument();
    expect(screen.queryByText("Chưa có video bài giảng nào")).not.toBeInTheDocument();

    list.mockResolvedValue(empty);
    await userEvent.click(screen.getByRole("button", { name: "Tải lại" }));
    expect(await screen.findByText("Chưa có video bài giảng nào")).toBeInTheDocument();
    expect(screen.queryByRole("alert")).not.toBeInTheDocument();
  });
});
