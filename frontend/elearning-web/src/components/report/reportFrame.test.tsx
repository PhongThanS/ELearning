import { useState } from "react";
import { render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { ToastProvider } from "../common/Feedback";
import { ReportFrame, RowMarkButton } from "./ReportFrame";
import { NO_MARKS, nextMarks, useRowRange, type RowRange } from "./rowRange";

describe("nextMarks", () => {
  it("lần 1 đánh dấu dòng bắt đầu, lần 2 dòng kết thúc, lần 3 bắt đầu đoạn mới", () => {
    const first = nextMarks(NO_MARKS, 2);
    expect(first).toEqual({ a: 2, b: null });
    const second = nextMarks(first, 5);
    expect(second).toEqual({ a: 2, b: 5 });
    expect(nextMarks(second, 1)).toEqual({ a: 1, b: null });
  });

  it("bấm ngược từ dưới lên thì tự đổi chỗ, bấm lại dòng bắt đầu thì bỏ chọn", () => {
    expect(nextMarks({ a: 5, b: null }, 2)).toEqual({ a: 2, b: 5 });
    expect(nextMarks({ a: 5, b: null }, 5)).toEqual(NO_MARKS);
  });
});

const names = ["An", "Bình", "Chi", "Dũng"];

function Demo({ onRender }: { onRender: (range: RowRange | null) => void }) {
  const selection = useRowRange();
  const [render] = useState(() => (range: RowRange | null) => {
    onRender(range);
    return Promise.reject(new Error("không vẽ trong test"));
  });
  return (
    <ReportFrame title="Báo cáo" onHide={() => undefined} selection={selection} rowCount={names.length} render={render} fileName="bao-cao">
      {({ preview }) => (
        <table>
          <tbody>
            {names.map((name, row) =>
              preview && (row < preview.from || row > preview.to) ? null : (
                <tr key={name}>
                  <td>{name}</td>
                  {!preview && (
                    <td>
                      <RowMarkButton selection={selection} row={row} />
                    </td>
                  )}
                </tr>
              ),
            )}
          </tbody>
        </table>
      )}
    </ReportFrame>
  );
}

describe("ReportFrame", () => {
  const setup = () => {
    const onRender = vi.fn();
    render(
      <ToastProvider>
        <Demo onRender={onRender} />
      </ToastProvider>,
    );
    return onRender;
  };

  it("chụp toàn bộ khi chưa chọn đoạn; nút chụp đoạn bị khóa", async () => {
    const onRender = setup();
    expect(screen.getByRole("button", { name: "Chụp đoạn đã chọn" })).toBeDisabled();
    await userEvent.click(screen.getByRole("button", { name: "Chụp toàn bộ" }));
    expect(onRender).toHaveBeenCalledWith(null);
  });

  it("chỉ đánh dấu một dòng thì chụp đúng dòng đó", async () => {
    const onRender = setup();
    await userEvent.click(screen.getByRole("button", { name: "Chọn dòng 3" }));
    await userEvent.click(screen.getByRole("button", { name: /Chụp đoạn đã chọn/ }));
    expect(within(screen.getByRole("table")).getAllByRole("row").map((r) => r.textContent)).toEqual(["Chi"]);
    await userEvent.click(screen.getByRole("button", { name: "Chụp ảnh gửi Zalo" }));
    expect(onRender).toHaveBeenLastCalledWith({ from: 2, to: 2 });
  });

  it("chọn đoạn, xem trước đúng các dòng, chụp đúng đoạn rồi quay lại", async () => {
    const onRender = setup();
    await userEvent.click(screen.getByRole("button", { name: "Chọn dòng 3" }));
    expect(screen.getByText(/Đã chọn dòng 3, chọn tiếp dòng kết thúc/)).toBeInTheDocument();
    await userEvent.click(screen.getByRole("button", { name: "Chọn dòng 2" }));
    await userEvent.click(screen.getByRole("button", { name: "Chụp đoạn đã chọn (2 → 3)" }));

    expect(screen.getByText("Xem trước ảnh sẽ chụp: tiêu đề + dòng 2 → 3 (2/4 học sinh)")).toBeInTheDocument();
    const table = within(screen.getByRole("table"));
    expect(table.getAllByRole("row").map((r) => r.textContent)).toEqual(["Bình", "Chi"]);

    await userEvent.click(screen.getByRole("button", { name: "Chụp ảnh gửi Zalo" }));
    expect(onRender).toHaveBeenLastCalledWith({ from: 1, to: 2 });
    await userEvent.click(screen.getByRole("button", { name: "Quay lại" }));
    expect(screen.getAllByRole("row")).toHaveLength(4);
  });

  it("mặc định tông xanh đậm; tone green đổi khung và nút đóng, không đổi nội dung", () => {
    const frame = (tone?: "green") => (
      <ToastProvider>
        <ReportFrame title="Báo cáo" tone={tone} onHide={() => undefined} render={() => Promise.reject(new Error("không vẽ"))} fileName="bao-cao">
          {() => <p>Nội dung</p>}
        </ReportFrame>
      </ToastProvider>
    );
    const { rerender } = render(frame());
    const box = document.querySelector(".rpt-box")!;
    expect(box).not.toHaveClass("rpt-green");
    expect(box.querySelector(".btn-close")).toHaveClass("btn-close-white");

    rerender(frame("green"));
    expect(document.querySelector(".rpt-box")).toHaveClass("rpt-green");
    expect(document.querySelector(".rpt-box .btn-close")).not.toHaveClass("btn-close-white");
    expect(screen.getByText("Nội dung")).toBeInTheDocument();
  });
});
