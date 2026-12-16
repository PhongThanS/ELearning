import { describe, expect, it } from "vitest";
import { isSlowQuestion } from "./QuestionTimeBadge";

describe("nhắc làm lâu", () => {
  it("chỉ nhắc khi vượt ngưỡng và đã có số liệu", () => {
    expect(isSlowQuestion(61, 60)).toBe(true);
    expect(isSlowQuestion(60, 60)).toBe(false);
    expect(isSlowQuestion(null, 60)).toBe(false);
    expect(isSlowQuestion(900, null)).toBe(false);
  });
});
