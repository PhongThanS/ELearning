import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { ToastProvider } from "../../components/common/Feedback";
import { DailyReportModal } from "./DailyReportModal";

const renderModal = () =>
  render(
    <ToastProvider>
      <DailyReportModal
        show
        onHide={() => undefined}
        className="2K10T1"
        date="2026-12-16"
        notes={{ topic: "", nextHomework: "", deadline: "", parentNote: "" }}
        onNotes={() => undefined}
        students={[
          {
            studentId: "s1",
            fullName: "Lê Hải An",
            inClass: true,
            status: "PRESENT",
            homeworkScore: 9,
            assessmentScore: 8,
            groupComment: null,
            note: null,
          },
        ]}
      />
    </ToastProvider>,
  );

describe("báo cáo học tập ngày: ẩn / hiện cột điểm", () => {
  beforeEach(() => localStorage.clear());

  it("mặc định hiện cả hai cột; bỏ tích thì ẩn cột tương ứng và nhớ lựa chọn", async () => {
    const view = renderModal();
    expect(
      screen.getByRole("columnheader", { name: "ĐIỂM BTVN" }),
    ).toBeInTheDocument();
    expect(
      screen.getByRole("columnheader", { name: "ĐIỂM KTĐG" }),
    ).toBeInTheDocument();

    await userEvent.click(screen.getByLabelText("Hiển thị cột điểm BTVN"));
    expect(
      screen.queryByRole("columnheader", { name: "ĐIỂM BTVN" }),
    ).not.toBeInTheDocument();
    expect(screen.queryByText("9,00")).not.toBeInTheDocument();
    expect(screen.getByText("8,00")).toBeInTheDocument();

    await userEvent.click(screen.getByLabelText("Hiển thị cột điểm KTĐG"));
    expect(
      screen.queryByRole("columnheader", { name: "ĐIỂM KTĐG" }),
    ).not.toBeInTheDocument();

    // Mở lại: vẫn giữ lựa chọn lần trước
    view.unmount();
    renderModal();
    expect(screen.getByLabelText("Hiển thị cột điểm BTVN")).not.toBeChecked();
    expect(screen.getByLabelText("Hiển thị cột điểm KTĐG")).not.toBeChecked();
  });
});
