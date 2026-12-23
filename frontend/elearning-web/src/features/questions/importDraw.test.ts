import { describe, expect, it } from "vitest";
import type { MarkdownImportQuestion, QuestionDifficulty, QuestionType } from "../../types/api";
import { buildDrawGroups, defaultDrawInput, evaluateDraw, type DrawMode } from "./importDraw";

const q = (questionType: QuestionType, difficulty: QuestionDifficulty | null, score: number | null) =>
  ({ question: { questionType, difficulty }, score }) as MarkdownImportQuestion;
const many = (n: number, ...args: Parameters<typeof q>) => Array.from({ length: n }, () => q(...args));

const file = [
  ...many(12, "SINGLE_CHOICE", "LEVEL1", 0.2),
  ...many(4, "TRUE_FALSE", "LEVEL2", 1),
  ...many(3, "FILL_IN", null, null),
  ...many(2, "ESSAY", "LEVEL2", 1),
];

const evaluate = (mode: DrawMode, inputs: Record<string, { draw: string; score: string }> = {}, questions = file) =>
  evaluateDraw(buildDrawGroups(questions, mode, "GRADED").groups, (g) => inputs[g.key] ?? defaultDrawInput(g, mode));

describe("nhóm bốc từ file (D-81)", () => {
  it("chung cả file: bỏ tự luận, điểm khác nhau thì không điền sẵn", () => {
    const { groups, skippedEssays } = buildDrawGroups(file, "ALL", "GRADED");
    expect(groups).toEqual([{ key: "ALL", questionType: null, difficulty: null, available: 19, commonScore: null }]);
    expect(skippedEssays).toBe(2);
  });

  it("theo loại câu: có dòng Tự luận khi đề tính điểm, không có khi luyện tập", () => {
    const graded = buildDrawGroups(file, "TYPE", "GRADED").groups;
    expect(graded.map((g) => [g.questionType, g.available, g.commonScore])).toEqual([
      ["SINGLE_CHOICE", 12, 0.2], ["TRUE_FALSE", 4, 1], ["FILL_IN", 3, null], ["ESSAY", 2, 1],
    ]);
    expect(buildDrawGroups(file, "TYPE", "PRACTICE").groups.some((g) => g.questionType === "ESSAY")).toBe(false);
  });

  it("theo mức độ: bỏ tự luận và đếm câu chưa đặt mức", () => {
    const { groups, unleveled } = buildDrawGroups(file, "LEVEL", "GRADED");
    expect(groups.map((g) => [g.difficulty, g.available])).toEqual([["LEVEL1", 12], ["LEVEL2", 4]]);
    expect(unleveled).toBe(3);
  });
});

describe("kiểm tra số câu bốc", () => {
  it("mặc định chung cả file 10 câu, file ít câu thì lấy hết", () => {
    expect(evaluate("ALL", {}, many(200, "SINGLE_CHOICE", null, 1))).toMatchObject({
      questionCount: 10, totalScore: 10, rules: [{ questionType: null, difficulties: [], drawCount: 10, scorePerQuestion: 1 }],
    });
    expect(evaluate("ALL", {}, many(6, "SINGLE_CHOICE", null, 1)).questionCount).toBe(6);
  });

  it("dòng 0 câu không tạo quy tắc; chưa bốc câu nào thì không có quy tắc", () => {
    expect(evaluate("TYPE").rules).toBeNull();
    const result = evaluate("TYPE", { SINGLE_CHOICE: { draw: "5", score: "0,2" }, TRUE_FALSE: { draw: "2", score: "1" } });
    expect(result.rules).toEqual([
      { questionType: "SINGLE_CHOICE", difficulties: [], drawCount: 5, scorePerQuestion: 0.2 },
      { questionType: "TRUE_FALSE", difficulties: [], drawCount: 2, scorePerQuestion: 1 },
    ]);
    expect(result.totalScore).toBe(3);
  });

  it.each([
    [{ draw: "13", score: "0,2" }, "DRAW_TOO_MANY"],
    [{ draw: "5", score: "" }, "SCORE_REQUIRED"],
    [{ draw: "1.5", score: "1" }, "DRAW_INVALID"],
    [{ draw: "-1", score: "1" }, "DRAW_INVALID"],
  ])("%o → %s, khóa nút nhập", (input, error) => {
    const result = evaluate("TYPE", { SINGLE_CHOICE: input });
    expect(result.rows[0]!.error).toBe(error);
    expect(result.rules).toBeNull();
  });
});
