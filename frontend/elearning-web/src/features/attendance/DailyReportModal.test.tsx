import { render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { ToastProvider } from "../../components/common/Feedback";
import { DailyReportModal, type DailyReportStudent } from "./DailyReportModal";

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

const student = (id: string, over: Partial<DailyReportStudent> = {}): DailyReportStudent => ({
  studentId: id,
  fullName: `Lê ${id}`,
  inClass: true,
  status: "PRESENT",
  homeworkScore: null,
  assessmentScore: null,
  groupComment: null,
  note: null,
  ...over,
});

const renderReport = (students: DailyReportStudent[], notes = { topic: "", nextHomework: "", deadline: "", parentNote: "" }) =>
  render(
    <ToastProvider>
      <DailyReportModal show onHide={() => undefined} className="2K10T1" date="2026-12-23" notes={notes} onNotes={() => undefined} students={students} />
    </ToastProvider>,
  );

const bodyRows = () => within(screen.getByRole("table")).getAllByRole("row").slice(1);

describe("báo cáo học tập ngày theo thiết kế (AC-115, AC-116, AC-117c)", () => {
  beforeEach(() => localStorage.clear());

  it("học sinh chưa điểm danh có dòng 'Chưa điểm danh', học sinh ngoài lớp không có dòng", () => {
    renderReport([student("An"), student("Bình", { status: null }), student("Chi", { inClass: false })]);
    expect(bodyRows()).toHaveLength(2);
    expect(within(bodyRows()[1]!).getByText("Chưa điểm danh")).toBeInTheDocument();
  });

  it("'Chỉ học sinh có điểm' giữ người có điểm BTVN hoặc KTĐG và bỏ đoạn đang chọn", async () => {
    renderReport([student("An", { homeworkScore: 8 }), student("Bình", { assessmentScore: 0 }), student("Chi")]);
    await userEvent.click(screen.getByRole("button", { name: "Chọn dòng 3" }));
    await userEvent.click(screen.getByLabelText("Chỉ học sinh có điểm"));
    expect(bodyRows().map((r) => within(r).getByText(/^Lê /).textContent)).toEqual(["Lê An", "Lê Bình"]);
    expect(screen.getByRole("button", { name: "Chụp đoạn đã chọn" })).toBeDisabled();
  });

  it("'Chỉ học sinh đã điểm danh' bỏ em chưa điểm danh, vẫn giữ em vắng; dùng chung được với 'Chỉ học sinh có điểm'", async () => {
    renderReport([student("An", { homeworkScore: 8 }), student("Bình", { status: null, homeworkScore: 9 }), student("Chi", { status: "EXCUSED" })]);
    const names = () => bodyRows().map((r) => within(r).getByText(/^Lê /).textContent);
    await userEvent.click(screen.getByLabelText("Chỉ học sinh đã điểm danh"));
    expect(names()).toEqual(["Lê An", "Lê Chi"]);
    await userEvent.click(screen.getByLabelText("Chỉ học sinh có điểm"));
    expect(names()).toEqual(["Lê An"]);
  });

  it("cột ĐIỂM KTĐG đứng trước ĐIỂM BTVN, điểm nằm đúng cột", () => {
    renderReport([student("An", { homeworkScore: 9, assessmentScore: 8 })]);
    const titles = screen.getAllByRole("columnheader").map((h) => h.textContent);
    expect(titles.indexOf("ĐIỂM KTĐG")).toBe(titles.indexOf("ĐIỂM BTVN") - 1);
    const cells = within(bodyRows()[0]!).getAllByRole("cell").map((c) => c.textContent);
    expect(cells[titles.indexOf("ĐIỂM KTĐG")]).toBe("8,00");
    expect(cells[titles.indexOf("ĐIỂM BTVN")]).toBe("9,00");
  });

  it("Hạn nộp, Chú ý chỉ có dòng khi đang có dữ liệu", () => {
    const view = renderReport([student("An")]);
    expect(screen.getByLabelText("NỘI DUNG:")).toBeInTheDocument();
    expect(screen.queryByLabelText("HẠN NỘP:")).not.toBeInTheDocument();
    expect(screen.queryByLabelText("CHÚ Ý:")).not.toBeInTheDocument();
    view.unmount();
    renderReport([student("An")], { topic: "", nextHomework: "", deadline: "Thứ 7", parentNote: "Mang máy tính" });
    expect(screen.getByLabelText("HẠN NỘP:")).toHaveValue("Thứ 7");
    expect(screen.getByLabelText("CHÚ Ý:")).toHaveValue("Mang máy tính");
  });

  it("ô nhóm gộp có tên và nhận xét riêng; xem trước một đoạn không nêu tên em ngoài đoạn", async () => {
    const group = { level: 1, groupComment: "Cả nhóm tốt" };
    renderReport([student("An", { ...group, note: "Riêng An" }), student("Bình", { ...group, note: "Riêng Bình" }), student("Chi", group)]);
    expect(screen.getAllByRole("listitem").map((l) => l.textContent)).toEqual(["Lê An: Riêng An", "Lê Bình: Riêng Bình", "Cả nhóm tốt"]);

    await userEvent.click(screen.getByRole("button", { name: "Chọn dòng 2" }));
    await userEvent.click(screen.getByRole("button", { name: "Chọn dòng 3" }));
    await userEvent.click(screen.getByRole("button", { name: "Chụp đoạn đã chọn (2 → 3)" }));
    expect(bodyRows()).toHaveLength(2);
    expect(screen.queryByText(/Riêng An/)).not.toBeInTheDocument();
    expect(screen.getAllByRole("listitem").map((l) => l.textContent)).toEqual(["Lê Bình: Riêng Bình", "Cả nhóm tốt"]);
  });
});
