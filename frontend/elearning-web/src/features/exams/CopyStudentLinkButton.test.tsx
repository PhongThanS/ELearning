import { render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { ToastProvider } from "../../components/common/Feedback";
import { CopyStudentLinkButton, studentExamLink } from "./CopyStudentLinkButton";

const renderButton = (props: Parameters<typeof CopyStudentLinkButton>[0]) =>
  render(
    <ToastProvider>
      <CopyStudentLinkButton {...props} />
    </ToastProvider>,
  );

describe("Sao chép link đề cho học sinh", () => {
  it("link là trang đề phía học sinh", () => {
    expect(studentExamLink({ examId: "e1", slug: "De-HK2-Toan-12" }, "https://sclass.vn")).toBe("https://sclass.vn/student/exams/De-HK2-Toan-12");
    // Chưa có địa chỉ theo tên thì dùng mã đề (D-91)
    expect(studentExamLink({ examId: "e1", slug: null }, "https://sclass.vn")).toBe("https://sclass.vn/student/exams/e1");
  });

  it("chép link vào bộ nhớ tạm; đề chỉ cho người được gán thì nhắc thêm", async () => {
    const user = userEvent.setup();
    const write = vi.spyOn(navigator.clipboard, "writeText").mockResolvedValue();
    renderButton({ examId: "e1", slug: "De-1", status: "PUBLISHED", accessMode: "ASSIGNED" });

    await user.click(screen.getByRole("button", { name: "Sao chép link cho học sinh" }));

    await waitFor(() => expect(write).toHaveBeenCalledWith(`${window.location.origin}/student/exams/De-1`));
    expect(await screen.findByText(/Đã sao chép link đề/)).toBeInTheDocument();
    expect(screen.getByText(/chỉ dành cho người được gán/)).toBeInTheDocument();
  });

  it("đề nháp thì khóa nút", () => {
    renderButton({ examId: "e1", slug: null, status: "DRAFT", accessMode: "PUBLIC", compact: true });
    expect(screen.getByRole("button", { name: "Sao chép link cho học sinh" })).toBeDisabled();
  });
});
