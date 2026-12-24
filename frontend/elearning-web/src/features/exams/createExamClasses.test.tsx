import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter } from "react-router";
import { ToastProvider } from "../../components/common/Feedback";
import { categoriesApi, classesApi, examsApi, questionsApi } from "../../services/api";
import { CreateExamModal, VersionSettingsFields } from "./ExamPages";

vi.mock("../auth/useAuth", () => ({ useAuth: () => ({ hasPermission: () => true }) }));

const page = <T,>(items: T[]) => ({ items, page: 1, pageSize: 100, totalCount: items.length, totalPages: 1 });

describe("VersionSettingsFields", () => {
  it.each([true, false])("công tắc Giáo viên chấm tự luận bị khóa khi phiên bản không sửa được, practice=%s (D-93)", (practice) => {
    const value = {
      durationMinutes: 50, passPercentage: 70, scoreVisibility: "IMMEDIATE", reviewPolicy: "AFTER_SUBMIT", shuffleQuestions: false,
      shuffleOptions: false, hintsEnabled: true, maxHints: null, essayGradingMode: "MANUAL",
    } as const;
    render(<VersionSettingsFields value={value} onChange={() => {}} practice={practice} disabled />);
    expect(screen.getByLabelText("Giáo viên chấm tự luận")).toBeChecked();
    expect(screen.getByLabelText("Giáo viên chấm tự luận")).toBeDisabled();
  });
});

describe("CreateExamModal", () => {
  it("picks classes in the audience box and assigns them to the new exam", async () => {
    vi.spyOn(categoriesApi, "listAll").mockResolvedValue(page([]) as never);
    vi.spyOn(questionsApi, "list").mockResolvedValue(page([]) as never);
    vi.spyOn(classesApi, "list").mockResolvedValue(page([{ id: "c1", code: "L11A", name: "Lớp 11A" }]) as never);
    vi.spyOn(examsApi, "create").mockResolvedValue({ id: "e1", draftVersionId: "v1" } as never);
    const assign = vi.spyOn(examsApi, "setAssignments").mockResolvedValue({} as never);
    render(
      <QueryClientProvider client={new QueryClient()}>
        <ToastProvider>
          <MemoryRouter>
            <CreateExamModal show onHide={() => {}} />
          </MemoryRouter>
        </ToastProvider>
      </QueryClientProvider>,
    );

    await userEvent.click(screen.getByRole("button", { name: "Người được thi" }));
    await userEvent.click(await screen.findByRole("checkbox", { name: "L11A — Lớp 11A" }));
    await userEvent.type(screen.getByLabelText(/^Mã/), "DE-1");
    await userEvent.type(screen.getByLabelText(/^Tên/), "Đề một");
    await userEvent.click(screen.getByRole("button", { name: "Tạo đề thi" }));

    await waitFor(() => expect(assign).toHaveBeenCalledWith("e1", { groupIds: [], userIds: [], classroomIds: ["c1"] }));
    // Nhiều thao tác gõ / bấm trong popup: chạy cả bộ test song song thì có thể quá 5 giây mặc định
  }, 20_000);

  it("mặc định: mọi học viên, 50 phút, đạt 70%, hiện điểm và đáp án ngay sau khi nộp", async () => {
    vi.spyOn(categoriesApi, "listAll").mockResolvedValue(page([]) as never);
    vi.spyOn(questionsApi, "list").mockResolvedValue(page([]) as never);
    vi.spyOn(classesApi, "list").mockResolvedValue(page([]) as never);
    const create = vi.spyOn(examsApi, "create").mockResolvedValue({ id: "e2", draftVersionId: "v2" } as never);
    render(
      <QueryClientProvider client={new QueryClient()}>
        <ToastProvider>
          <MemoryRouter>
            <CreateExamModal show onHide={() => {}} />
          </MemoryRouter>
        </ToastProvider>
      </QueryClientProvider>,
    );

    await userEvent.type(screen.getByLabelText(/^Mã/), "DE-2");
    await userEvent.type(screen.getByLabelText(/^Tên/), "Đề hai");
    await userEvent.click(screen.getByRole("button", { name: "Tạo đề thi" }));

    await waitFor(() => expect(create).toHaveBeenCalled());
    expect(create.mock.calls[0]![0]).toMatchObject({
      kind: "GRADED",
      accessMode: "PUBLIC",
      maxAttempts: 1,
      durationMinutes: 50,
      passPercentage: 70,
      scoreVisibility: "IMMEDIATE",
      reviewPolicy: "AFTER_SUBMIT",
      essayGradingMode: "MANUAL",
    });
  }, 20_000);

  it("đề luyện: có công tắc Giáo viên chấm tự luận, mặc định bật, tắt thì gửi NONE (D-93)", async () => {
    vi.spyOn(categoriesApi, "listAll").mockResolvedValue(page([]) as never);
    vi.spyOn(questionsApi, "list").mockResolvedValue(page([]) as never);
    vi.spyOn(classesApi, "list").mockResolvedValue(page([]) as never);
    const create = vi.spyOn(examsApi, "create").mockResolvedValue({ id: "e3", draftVersionId: "v3" } as never);
    create.mockClear();
    render(
      <QueryClientProvider client={new QueryClient()}>
        <ToastProvider>
          <MemoryRouter>
            <CreateExamModal show onHide={() => {}} />
          </MemoryRouter>
        </ToastProvider>
      </QueryClientProvider>,
    );

    await userEvent.type(screen.getByLabelText(/^Mã/), "DE-3");
    await userEvent.type(screen.getByLabelText(/^Tên/), "Đề ba");
    await userEvent.click(screen.getByRole("radio", { name: /^Đề luyện/ }));
    const essayGrading = () => screen.getByLabelText("Giáo viên chấm tự luận");
    expect(essayGrading()).toBeChecked();
    await userEvent.click(screen.getByRole("button", { name: "Tạo đề thi" }));
    await waitFor(() => expect(create).toHaveBeenCalledTimes(1));
    expect(create.mock.calls[0]![0]).toMatchObject({ kind: "PRACTICE", essayGradingMode: "MANUAL" });

    // Đổi loại đề qua lại không tự đổi công tắc
    await userEvent.click(essayGrading());
    await userEvent.click(screen.getByRole("radio", { name: /^Đề tính điểm/ }));
    await userEvent.click(screen.getByRole("radio", { name: /^Đề luyện/ }));
    expect(essayGrading()).not.toBeChecked();
    await userEvent.click(screen.getByRole("button", { name: "Tạo đề thi" }));
    await waitFor(() => expect(create).toHaveBeenCalledTimes(2));
    expect(create.mock.calls[1]![0]).toMatchObject({ kind: "PRACTICE", essayGradingMode: "NONE" });
  }, 20_000);
});
