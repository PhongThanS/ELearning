import type { ExamKind, MarkdownImportQuestion, PoolRuleInput, QuestionDifficulty, QuestionType } from "../../types/api";
import { parseScore, scoreText, sumScores } from "../../utils/score";

/** Cách bốc câu từ file vừa đẩy (D-81): chung cả file, theo loại câu, theo mức độ. Các nhóm không chồng nhau. */
export type DrawMode = "ALL" | "TYPE" | "LEVEL";

export interface DrawGroup {
  key: string;
  questionType: QuestionType | null;
  difficulty: QuestionDifficulty | null;
  /** Số câu trong file mà quy tắc của nhóm bốc được. */
  available: number;
  /** Mọi câu của nhóm ghi cùng một @score thì là điểm đó, ngược lại null. */
  commonScore: number | null;
}

export interface DrawInput {
  draw: string;
  score: string;
}

export type DrawRowError = "DRAW_INVALID" | "DRAW_TOO_MANY" | "SCORE_REQUIRED";

/** Quy tắc pool sẽ tạo; questionSetId chỉ có sau khi nhập file. */
export type ImportDrawRule = Pick<PoolRuleInput, "difficulties" | "questionType" | "drawCount" | "scorePerQuestion">;

const DEFAULT_DRAW = 10;
const TYPE_ORDER: QuestionType[] = ["SINGLE_CHOICE", "MULTIPLE_CHOICE", "TRUE_FALSE", "FILL_IN", "ESSAY"];
const LEVEL_ORDER = Array.from({ length: 10 }, (_, i) => `LEVEL${i + 1}` as QuestionDifficulty);

function commonScore(questions: readonly MarkdownImportQuestion[]): number | null {
  const first = questions[0]?.score ?? null;
  return first !== null && questions.every((q) => q.score === first) ? first : null;
}

/**
 * Chia câu của file thành các nhóm bốc. Câu tự luận chỉ bốc được khi chọn riêng loại Tự luận trong đề tính điểm (quy tắc
 * không chọn loại câu thì server bỏ qua tự luận); câu chưa đặt mức không bốc được theo mức độ.
 */
export function buildDrawGroups(questions: readonly MarkdownImportQuestion[], mode: DrawMode, kind: ExamKind): { groups: DrawGroup[]; skippedEssays: number; unleveled: number } {
  const essays = questions.filter((q) => q.question?.questionType === "ESSAY").length;
  const autoGraded = questions.filter((q) => q.question && q.question.questionType !== "ESSAY");
  const group = (key: string, items: readonly MarkdownImportQuestion[], criteria: Partial<Pick<DrawGroup, "questionType" | "difficulty">> = {}): DrawGroup => ({
    key,
    questionType: criteria.questionType ?? null,
    difficulty: criteria.difficulty ?? null,
    available: items.length,
    commonScore: commonScore(items),
  });
  if (mode === "TYPE") {
    const types = TYPE_ORDER.filter((type) => type !== "ESSAY" || kind === "GRADED");
    const groups = types
      .map((type) => group(type, questions.filter((q) => q.question?.questionType === type), { questionType: type }))
      .filter((g) => g.available > 0);
    return { groups, skippedEssays: kind === "GRADED" ? 0 : essays, unleveled: 0 };
  }
  if (mode === "LEVEL") {
    const groups = LEVEL_ORDER
      .map((level) => group(level, autoGraded.filter((q) => q.question?.difficulty === level), { difficulty: level }))
      .filter((g) => g.available > 0);
    return { groups, skippedEssays: essays, unleveled: autoGraded.filter((q) => !q.question?.difficulty).length };
  }
  return { groups: autoGraded.length > 0 ? [group("ALL", autoGraded)] : [], skippedEssays: essays, unleveled: 0 };
}

/** Giá trị điền sẵn: chung cả file bốc 10 câu (file ít hơn thì lấy hết), hai cách kia để 0. */
export function defaultDrawInput(group: DrawGroup, mode: DrawMode): DrawInput {
  return { draw: String(mode === "ALL" ? Math.min(DEFAULT_DRAW, group.available) : 0), score: scoreText(group.commonScore) };
}

export interface DrawRow {
  group: DrawGroup;
  input: DrawInput;
  draw: number;
  error: DrawRowError | null;
}

/** Kiểm tra các dòng trước khi gửi gì lên server; `rules` null khi còn lỗi hoặc chưa bốc câu nào. */
export function evaluateDraw(groups: readonly DrawGroup[], inputOf: (group: DrawGroup) => DrawInput): { rows: DrawRow[]; questionCount: number; totalScore: number; rules: ImportDrawRule[] | null } {
  const rules: ImportDrawRule[] = [];
  const rows = groups.map((group): DrawRow => {
    const input = inputOf(group);
    const text = input.draw.trim();
    const draw = text === "" ? 0 : /^\d{1,4}$/.test(text) ? Number(text) : null;
    if (draw === null) {
      return { group, input, draw: 0, error: "DRAW_INVALID" };
    }
    if (draw === 0) {
      return { group, input, draw, error: null };
    }
    const score = parseScore(input.score);
    if (score !== null) {
      rules.push({ difficulties: group.difficulty ? [group.difficulty] : [], questionType: group.questionType, drawCount: draw, scorePerQuestion: score });
    }
    return { group, input, draw, error: draw > group.available ? "DRAW_TOO_MANY" : score === null ? "SCORE_REQUIRED" : null };
  });
  return {
    rows,
    questionCount: rows.reduce((sum, r) => sum + r.draw, 0),
    totalScore: sumScores(rules.map((r) => ({ score: r.scorePerQuestion, count: r.drawCount }))),
    rules: rules.length > 0 && rows.every((r) => r.error === null) ? rules : null,
  };
}
