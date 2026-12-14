import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { ToastProvider } from "../../components/common/Feedback";
import { examsApi } from "../../services/api";
import type { Assignments, ExamDetail } from "../../types/api";
import { ClassReviewPolicies } from "./ClassReviewPolicies";

vi.mock("../auth/useAuth", () => ({ useAuth: () => ({ hasPermission: () => true }) }));

const exam = { id: "e1", publishedReviewPolicy: "NEVER", maxAttempts: 1, endAt: null, kind: "GRADED" } as unknown as ExamDetail;

const classroom = { id: "c1", code: "10A1", name: "Toán 10A1", schoolYear: null, studentCount: 30, reviewPolicy: null };

const assignments: Assignments = {
  accessMode: "ASSIGNED",
  groups: [],
  users: [],
  classrooms: [classroom],
};

describe("ClassReviewPolicies", () => {
  it("mở đáp án cho một lớp và đặt lại theo đề", async () => {
    vi.spyOn(examsApi, "assignments").mockResolvedValue(assignments);
    const set = vi.spyOn(examsApi, "setClassroomReviewPolicy").mockImplementation((_id, _classroomId, reviewPolicy) =>
      Promise.resolve({ ...assignments, classrooms: [{ ...classroom, reviewPolicy }] }),
    );
    render(
      <QueryClientProvider client={new QueryClient()}>
        <ToastProvider>
          <ClassReviewPolicies exam={exam} />
        </ToastProvider>
      </QueryClientProvider>,
    );

    const select = await screen.findByRole("combobox", { name: "Xem đáp án của lớp 10A1" });
    expect(select).toHaveDisplayValue("Theo đề (Không cho xem lại)");

    await userEvent.selectOptions(select, "AFTER_SUBMIT");
    expect(set).toHaveBeenLastCalledWith("e1", "c1", "AFTER_SUBMIT");

    await userEvent.selectOptions(select, "");
    expect(set).toHaveBeenLastCalledWith("e1", "c1", null);
  });
});
