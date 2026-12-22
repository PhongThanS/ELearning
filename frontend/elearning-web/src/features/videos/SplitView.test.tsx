import { fireEvent, render, screen } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { SPLIT_STORAGE_KEY, SplitView, clampSplit, splitTemplate } from "./SplitView";

describe("SplitView", () => {
  beforeEach(() => window.localStorage.clear());
  afterEach(() => vi.restoreAllMocks());

  it("giới hạn tỉ lệ trong 15–85%", () => {
    expect(clampSplit(3)).toBe(15);
    expect(clampSplit(99)).toBe(85);
    expect(clampSplit(42.345)).toBe(42.3);
  });

  it("mỗi khung có kích thước tối thiểu để kéo nhỏ lại không bị che mất", () => {
    expect(splitTemplate(15, false)).toBe("1fr / minmax(240px, 15fr) auto minmax(240px, 85fr)");
    expect(splitTemplate(85, true)).toBe("minmax(160px, 85fr) auto minmax(160px, 15fr) / 1fr");
  });

  it("co giãn bằng phím mũi tên, Home / End và nhấp đúp để chia đều", () => {
    render(<SplitView label="Thanh chia" first={<p>Video</p>} second={<p>Tài liệu</p>} />);
    const handle = screen.getByRole("separator", { name: "Thanh chia" });
    expect(handle).toHaveAttribute("aria-valuenow", "50");

    fireEvent.keyDown(handle, { key: "ArrowRight" });
    expect(handle).toHaveAttribute("aria-valuenow", "55");
    fireEvent.keyDown(handle, { key: "Home" });
    expect(handle).toHaveAttribute("aria-valuenow", "15");
    fireEvent.doubleClick(handle);
    expect(handle).toHaveAttribute("aria-valuenow", "50");
    expect(screen.getByText("Video")).toBeInTheDocument();
    expect(screen.getByText("Tài liệu")).toBeInTheDocument();
  });

  const open = () => {
    const { unmount } = render(<SplitView label="Thanh chia" first={<p>Video</p>} second={<p>Tài liệu</p>} />);
    return { handle: screen.getByRole("separator", { name: "Thanh chia" }), unmount };
  };

  it("nhớ tỉ lệ sau khi đóng và mở lại; nhấp đúp về 50 và nhớ 50", () => {
    const first = open();
    for (let i = 0; i < 4; i++) fireEvent.keyDown(first.handle, { key: "ArrowRight" });
    expect(first.handle).toHaveAttribute("aria-valuenow", "70");
    first.unmount();

    const second = open();
    expect(second.handle).toHaveAttribute("aria-valuenow", "70");
    fireEvent.doubleClick(second.handle);
    second.unmount();

    expect(open().handle).toHaveAttribute("aria-valuenow", "50");
  });

  it.each(["abc", "", " ", "NaN", "null", "{}", "-5", "0", "999", "Infinity"])("giá trị lưu hỏng (%j) thì về 50", (saved) => {
    window.localStorage.setItem(SPLIT_STORAGE_KEY, saved);
    expect(open().handle).toHaveAttribute("aria-valuenow", "50");
  });

  it("trình duyệt chặn lưu trữ thì vẫn mở và chỉnh được", () => {
    vi.spyOn(Storage.prototype, "getItem").mockImplementation(() => { throw new Error("chặn"); });
    vi.spyOn(Storage.prototype, "setItem").mockImplementation(() => { throw new Error("chặn"); });
    const { handle } = open();
    expect(handle).toHaveAttribute("aria-valuenow", "50");
    fireEvent.keyDown(handle, { key: "ArrowLeft" });
    expect(handle).toHaveAttribute("aria-valuenow", "45");
  });
});
