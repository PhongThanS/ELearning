import { fireEvent, render, screen, within } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import { SearchableSelect, type SearchableOption } from "./SearchableSelect";

const LONG_DETAIL = "200 câu, đẩy lúc 23/12/2026 02:21, bt-200-cau.md";
const options: SearchableOption[] = [
  { value: "set", label: "BTVN chuyên đề 200 câu", sublabel: LONG_DETAIL },
  { value: "class", label: "Lớp 10A1", code: "L10A1", sublabel: "30 học viên" },
  { value: "plain", label: "Chưa phân loại" },
];

const show = (value: string) => {
  const onChange = vi.fn();
  render(<SearchableSelect value={value} onChange={onChange} options={options} />);
  return { trigger: screen.getByRole("combobox"), onChange };
};
const shrink = (el: HTMLElement) => Number(el.style.flexShrink || 1);

describe("SearchableSelect", () => {
  // jsdom không tính bố cục nên chỉ kiểm được quy tắc co; độ rộng thật đo bằng trình duyệt
  it("ô hẹp: dòng phụ dài bị cắt trước, không đẩy mất tên mục đang chọn", () => {
    const { trigger } = show("set");
    const label = within(trigger).getByText("BTVN chuyên đề 200 câu");
    const detail = within(trigger).getByText(`(${LONG_DETAIL})`);

    expect(detail).toHaveClass("text-truncate");
    expect(shrink(detail)).toBeGreaterThanOrEqual(1000 * shrink(label));
  });

  it("rê chuột vào ô thấy đủ mã, tên và dòng phụ", () => {
    const { trigger } = show("class");
    expect(within(trigger).getByTitle("L10A1 Lớp 10A1 (30 học viên)")).toBeInTheDocument();
  });

  it("mục không có mã, dòng phụ: chỉ hiện tên", () => {
    const { trigger } = show("plain");
    expect(within(trigger).getByTitle("Chưa phân loại")).toHaveTextContent(/^Chưa phân loại$/);
  });

  it("danh sách vẫn hiện đủ dòng phụ và tìm được theo dòng phụ", () => {
    const { trigger, onChange } = show("");
    fireEvent.click(trigger);
    fireEvent.change(screen.getByRole("textbox"), { target: { value: "bt-200-cau" } });

    const found = screen.getAllByRole("option");
    expect(found).toHaveLength(1);
    expect(found[0]).toHaveTextContent(`BTVN chuyên đề 200 câu(${LONG_DETAIL})`);
    fireEvent.click(found[0]!);
    expect(onChange).toHaveBeenCalledWith("set");
  });
});
