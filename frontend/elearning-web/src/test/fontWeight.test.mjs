// File .mjs vì cần đọc file bằng node:fs, còn cấu hình TypeScript của src/ không có kiểu của Node.
import { readFileSync, readdirSync } from "node:fs";

// Arial 800–900 trên Windows bị thay bằng Arial Black (thiếu chữ tiếng Việt), chữ bị lẫn font: chỉ dùng tối đa 700.
// Đọc thẳng file: vitest trả về chuỗi rỗng khi import CSS.
const TOO_BOLD = [/font-weight:\s*(?:[89]00|bolder)/i, /fontWeight[:=]\s*\{?["']?[89]00/, /["'`][89]00 [\d.$]/, /\bfw-bolder\b/];

describe("độ đậm của chữ", () => {
  it("không chỗ nào dùng chữ đậm trên 700", () => {
    const files = readdirSync("src", { recursive: true, encoding: "utf8" })
      .filter((path) => /\.(css|scss|tsx?)$/.test(path) && !/\.test\.tsx?$/.test(path))
      .map((path) => ({ path, text: readFileSync(`src/${path}`, "utf8") }));
    expect(files.filter((f) => f.path.endsWith(".css") && f.text.includes("font-weight")).length).toBeGreaterThan(10);
    expect(files.filter((f) => TOO_BOLD.some((rule) => rule.test(f.text))).map((f) => f.path)).toEqual([]);
  });
});
