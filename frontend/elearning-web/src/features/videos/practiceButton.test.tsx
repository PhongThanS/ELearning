import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter } from "react-router";
import { ToastProvider } from "../../components/common/Feedback";
import { videosApi } from "../../services/api";
import type { VideoLesson } from "../../types/api";
import { PracticeButton } from "./PracticeButton";

const video = {
  id: "v1",
  title: "Giới hạn hàm số",
  practiceExams: [
    { id: "e1", code: "DL1", name: "Đề luyện 1" },
    { id: "e2", code: "DL2", name: "Đề luyện 2" },
  ],
} as unknown as VideoLesson;

describe("PracticeButton", () => {
  it("video có nhiều đề: chọn đề rồi mới bắt đầu", async () => {
    const start = vi.spyOn(videosApi, "startPractice").mockResolvedValue({
      examId: "e2", examCode: "DL2", examName: "Đề luyện 2", alreadyAttempted: false, attemptCount: 0, ready: true,
    });
    render(
      <QueryClientProvider client={new QueryClient()}>
        <ToastProvider>
          <MemoryRouter>
            <PracticeButton video={video} />
          </MemoryRouter>
        </ToastProvider>
      </QueryClientProvider>,
    );

    await userEvent.click(screen.getByRole("button", { name: "Luyện đề (2)" }));
    expect(start).not.toHaveBeenCalled();
    await userEvent.click(await screen.findByRole("button", { name: "Đề luyện 2" }));

    expect(start).toHaveBeenCalledWith("v1", "e2", false);
  });
});
