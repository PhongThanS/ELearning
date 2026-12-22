import { NUMBER_PATTERN } from "../attempts/playerState";
import type { QuestionType, VersionQuestion } from "../../types/api";

/** Đáp án đang sửa của một câu: giữ nguyên chữ người dùng gõ, chỉ đổi sang số khi kiểm tra / gửi. */
export interface AnswerKeyDraft {
  codes: string[];
  /** Mỗi dòng một đáp án chấp nhận. */
  accepted: string;
  number: string;
  tolerance: string;
}

export interface AnswerKeyBody {
  correctOptionCodes?: string[];
  acceptedAnswers?: string[];
  correctAnswerNumber?: number;
  numericTolerance?: number;
}

export type AnswerKeyError = "pickOne" | "pickSome" | "textRequired" | "numberInvalid" | "toleranceInvalid";

/** Câu Đúng / Sai kiểu cũ: hai phương án cố định TRUE / FALSE (khớp TrueFalseGrader.IsClassic). */
export function isClassicTrueFalse(type: QuestionType, codes: string[]): boolean {
  return type === "TRUE_FALSE" && codes.length === 2 && codes.includes("TRUE") && codes.includes("FALSE");
}

export const isClassic = (q: VersionQuestion) => isClassicTrueFalse(q.questionType, q.options.map((o) => o.optionCode));

/** Đúng / Sai nhiều mệnh đề: mỗi mệnh đề có đáp án Đúng hoặc Sai riêng. */
export const isStatements = (q: VersionQuestion) => q.questionType === "TRUE_FALSE" && !isClassic(q);

export function initialKey(q: VersionQuestion): AnswerKeyDraft {
  const text = (value: number | null) => (value == null ? "" : String(value).replace(".", ","));
  return {
    codes: q.options.filter((o) => o.isCorrect).map((o) => o.optionCode),
    accepted: q.acceptedAnswers.join("\n"),
    number: text(q.correctAnswerNumber),
    tolerance: text(q.numericTolerance ?? 0),
  };
}

const lines = (text: string) => text.split("\n").map((a) => a.trim()).filter(Boolean);
const toNumber = (text: string) => (NUMBER_PATTERN.test(text.trim()) ? Number(text.trim().replace(",", ".")) : null);

/** Kiểm tra trước khi gửi (server vẫn kiểm tra lại) và dựng phần thân request, chưa có lý do. */
export function buildKey(q: VersionQuestion, draft: AnswerKeyDraft): { body: AnswerKeyBody } | { error: AnswerKeyError } {
  if (q.questionType === "FILL_IN") {
    if (q.answerDataType === "NUMBER") {
      const number = toNumber(draft.number);
      const tolerance = toNumber(draft.tolerance);
      if (number === null) return { error: "numberInvalid" };
      if (tolerance === null || tolerance < 0) return { error: "toleranceInvalid" };
      return { body: { correctAnswerNumber: number, numericTolerance: tolerance } };
    }
    const accepted = lines(draft.accepted);
    return accepted.length === 0 ? { error: "textRequired" } : { body: { acceptedAnswers: accepted } };
  }
  if (q.questionType === "MULTIPLE_CHOICE" && draft.codes.length === 0) return { error: "pickSome" };
  if (q.questionType !== "MULTIPLE_CHOICE" && !isStatements(q) && draft.codes.length !== 1) return { error: "pickOne" };
  // Giữ thứ tự phương án; Đúng / Sai nhiều mệnh đề có thể không có mệnh đề đúng nào
  return { body: { correctOptionCodes: q.options.map((o) => o.optionCode).filter((c) => draft.codes.includes(c)) } };
}

/** So theo giá trị: gõ rồi trả về như cũ thì không tính là đã sửa. */
export function isKeyChanged(q: VersionQuestion, draft: AnswerKeyDraft): boolean {
  if (q.questionType === "ESSAY") return false;
  const next = buildKey(q, draft);
  if ("error" in next) return true;
  const current = buildKey(q, initialKey(q));
  return "error" in current || JSON.stringify(current.body) !== JSON.stringify(next.body);
}

/** Câu sau khi server đã nhận đáp án mới: cập nhật ngay dữ liệu đang giữ để lần lưu sau không gửi lại câu này. */
export function applyKey(q: VersionQuestion, body: AnswerKeyBody): VersionQuestion {
  return {
    ...q,
    options: body.correctOptionCodes ? q.options.map((o) => ({ ...o, isCorrect: body.correctOptionCodes!.includes(o.optionCode) })) : q.options,
    acceptedAnswers: body.acceptedAnswers ?? q.acceptedAnswers,
    correctAnswerNumber: body.correctAnswerNumber ?? q.correctAnswerNumber,
    numericTolerance: body.numericTolerance ?? q.numericTolerance,
  };
}
