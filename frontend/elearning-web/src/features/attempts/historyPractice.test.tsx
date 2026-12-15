import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter, Route, Routes } from "react-router";
import "../../i18n";
import { studentApi } from "../../services/api";
import { PracticeAttemptButton } from "./StudentPages";

describe("PracticeAttemptButton", () => {
  it("creates one practice exam for the attempt and opens it", async () => {
    const create = vi.spyOn(studentApi, "createAttemptPractice").mockResolvedValue({ examId: "e1", name: "Luyện", questionCount: 10, reused: false });
    vi.spyOn(studentApi, "start").mockResolvedValue({ attemptId: "new" } as never);
    render(
      <QueryClientProvider client={new QueryClient()}>
        <MemoryRouter>
          <Routes>
            <Route path="/" element={<PracticeAttemptButton attemptId="a1" />} />
            <Route path="/student/attempts/new" element={<p>đang làm đề mới</p>} />
          </Routes>
        </MemoryRouter>
      </QueryClientProvider>,
    );

    await userEvent.click(screen.getByRole("button", { name: "Tạo đề luyện câu sai" }));

    expect(await screen.findByText("đang làm đề mới")).toBeInTheDocument();
    expect(create).toHaveBeenCalledWith("a1");
  });
});
