import { describe, expect, it } from "vitest";
import { parseScore, scoreText, sumScores } from "./score";

describe("điểm một câu (D-82)", () => {
  it.each([
    ["0,2", 0.2], ["0.25", 0.25], ["0,01", 0.01], ["100", 100], [" 1 ", 1], ["0,29", 0.29],
    ["0", null], ["0,005", null], ["100,01", null], ["0.125", null], ["-1", null], ["1e1", null], ["abc", null], ["", null],
  ] as const)("đọc %s → %s", (text, expected) => {
    expect(parseScore(text)).toBe(expected);
  });

  it("chưa có điểm (0) thì ô để trống", () => {
    expect(scoreText(0)).toBe("");
    expect(scoreText(null)).toBe("");
    expect(scoreText(0.25)).toBe("0,25");
  });

  it("cộng không lệch số lẻ", () => {
    expect(sumScores([{ score: 0.1 }, { score: 0.2 }])).toBe(0.3);
    expect(sumScores([{ score: 0.2, count: 50 }])).toBe(10);
  });
});
