import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter } from "react-router";
import { ToastProvider } from "../../components/common/Feedback";
import { practiceRoomApi } from "../../services/api";
import type { PracticeRoomExam, PracticeSection } from "../../types/api";
import { ExamPickerModal } from "./ExamPickerModal";
import { moveItem, toggleSelection } from "./practiceRoomLogic";

vi.mock("../auth/useAuth", () => ({ useAuth: () => ({ hasPermission: () => false }) }));

const section: PracticeSection = {
  id: "s1",
  name: "Toán 12",
  description: null,
  isActive: true,
  sortOrder: 0,
  examCount: 1,
  parentId: null,
  rowVersion: "AA==",
};

const exam = (id: string, patch: Partial<PracticeRoomExam> = {}): PracticeRoomExam => ({
  examId: id,
  code: `DE-${id}`,
  name: `Đề ${id}`,
  kind: "PRACTICE",
  status: "PUBLISHED",
  accessMode: "PUBLIC",
  assignmentCount: 0,
  categoryName: null,
  startAt: null,
  endAt: null,
  added: false,
  position: null,
  otherSections: [],
  ...patch,
});

describe("practiceRoomLogic", () => {
  it("chọn dừng ở giới hạn, bỏ chọn luôn được", () => {
    const picked = toggleSelection(new Set(["a"]), ["b", "c"], true, 2);
    expect([...picked]).toEqual(["a", "b"]);
    expect([...toggleSelection(picked, ["a", "x"], false, 2)]).toEqual(["b"]);
  });

  it("đổi chỗ với hàng xóm, ra ngoài danh sách thì giữ nguyên", () => {
    expect(moveItem([1, 2, 3], 1, -1)).toEqual([2, 1, 3]);
    expect(moveItem([1, 2, 3], 1, 1)).toEqual([1, 3, 2]);
    expect(moveItem([1, 2, 3], 0, -1)).toEqual([1, 2, 3]);
    expect(moveItem([1, 2, 3], 2, 1)).toEqual([1, 2, 3]);
  });
});

describe("ExamPickerModal", () => {
  afterEach(() => vi.restoreAllMocks());

  it("chọn nhiều đề rồi thêm một lần; đề đã có trong mục không chọn lại được", async () => {
    vi.spyOn(practiceRoomApi, "candidates").mockResolvedValue({
      items: [
        exam("1", { added: true, otherSections: ["HSA"] }),
        exam("2", { accessMode: "ASSIGNED" }),
        exam("3"),
      ],
      page: 1,
      pageSize: 20,
      totalCount: 3,
      totalPages: 1,
    });
    const add = vi.spyOn(practiceRoomApi, "addExams").mockResolvedValue({ changed: 2, examCount: 3 });
    const onClose = vi.fn();
    render(
      <QueryClientProvider client={new QueryClient()}>
        <ToastProvider>
          <MemoryRouter>
            <ExamPickerModal section={section} onClose={onClose} />
          </MemoryRouter>
        </ToastProvider>
      </QueryClientProvider>,
    );

    expect(await screen.findByRole("checkbox", { name: "Chọn đề Đề 1" })).toBeDisabled();
    expect(screen.getByText("Đã trong mục")).toBeInTheDocument();
    expect(screen.getByText("Chưa gán cho ai: học sinh không thấy")).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Thêm 0 đề vào mục" })).toBeDisabled();

    await userEvent.click(screen.getByRole("checkbox", { name: "Chọn cả trang" }));
    await userEvent.click(screen.getByRole("button", { name: "Thêm 2 đề vào mục" }));

    expect(add).toHaveBeenCalledWith("s1", ["2", "3"]);
    await vi.waitFor(() => expect(onClose).toHaveBeenCalled());
  });
});
