import { render } from "@testing-library/react";
import { MarkdownView } from "../../components/common/MarkdownView";
import { markCaseDifferences } from "./caseDiff";

const q = (content: string, ...options: string[]) => ({ content, options });

/** Chữ được tô nổi khi hiển thị, và toàn bộ chữ người dùng thấy. */
function shown(content: string, format: "MARKDOWN" | "PLAIN" = "MARKDOWN") {
  const { container, unmount } = render(<MarkdownView content={content} format={format} marks />);
  const result = { marks: [...container.querySelectorAll("mark")].map((m) => m.textContent), text: container.textContent?.trim() };
  unmount();
  return result;
}

describe("tô nổi chữ khác hoa thường (AC-49)", () => {
  it.each([
    ["Kiểu gen AA", "Kiểu gen Aa", ["A"], ["a"]],
    ["Khối lượng của Co", "Khối lượng của CO", ["o"], ["O"]],
    ["Tính  tổng S.", "tính tổng s", ["T", "S"], ["t", "s"]],
    // Nhãn đầu câu, chữ đậm và khoảng trắng khác nhau không làm lệch chỗ tô
    ["CÂU 5: Kiểu gen **AA** là gì?", "Kiểu gen Aa là gì", ["A"], ["a"]],
    ["Ở người, **Đ**ột biến", "Ở người, đột biến", ["Đ"], ["đ"]],
    // Công thức, mã nguồn và link không bị đụng tới
    ["Cho $\\sin A$ và `Aa` xem [tại đây](https://a.vn/Bc) X", "Cho $\\sin A$ và `Aa` xem [tại đây](https://a.vn/Bc) x", ["X"], ["x"]],
    ["Giá trị của S khi $x=5$", "Giá trị của s khi 5", ["S"], ["s"]],
  ])("%s | %s", (left, right, leftMarks, rightMarks) => {
    const marked = markCaseDifferences(q(left), q(right));
    for (const format of ["MARKDOWN", "PLAIN"] as const) {
      expect(shown(marked.left.content, format).marks).toEqual(leftMarks);
      expect(shown(marked.right.content, format).marks).toEqual(rightMarks);
    }
  });

  it("chỉ thêm phần tô nổi, chữ hiển thị giữ nguyên và công thức vẫn dựng được", () => {
    const left = "Cho $x^2$. Kiểu gen _AA_ là:";
    const marked = markCaseDifferences(q(left), q("Cho $x^2$. Kiểu gen _Aa_ là:")).left.content;
    expect(shown(marked).text).toBe(shown(left).text);
    const { container } = render(<MarkdownView content={marked} marks />);
    expect(container.querySelector(".katex")).not.toBeNull();
    expect(container.querySelector("em mark")).toHaveTextContent("A");
  });

  it("phương án đảo thứ tự: ghép đúng phương án giống nhau trước", () => {
    const marked = markCaseDifferences(q("X", "AA", "Aa", "aa", "Bình thường"), q("X", "bình thường", "aa", "AA", "Aa"));
    expect(marked.left.options.map((o) => shown(o).marks)).toEqual([[], [], [], ["B"]]);
    expect(marked.right.options.map((o) => shown(o).marks)).toEqual([["b"], [], [], []]);
  });
});
