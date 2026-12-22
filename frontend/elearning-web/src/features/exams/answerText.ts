import { formatAnswerNumber } from "../../utils/format";
import type { AdminAnswer } from "../../types/api";
import { isClassicTrueFalse } from "./answerKey";

/** Thời gian làm một câu: phút:giây; "--" khi chưa mở câu hoặc chưa ghi nhận. */
export function formatQuestionTime(seconds: number | null | undefined): string {
  return seconds ? `${Math.floor(seconds / 60)}:${String(Math.floor(seconds % 60)).padStart(2, "0")}` : "--";
}

export type AnswerState = "ok" | "no" | "blank" | "essay";

export function answerState(a: Pick<AdminAnswer, "type" | "isCorrect" | "isAnswered">): AnswerState {
  if (a.type === "ESSAY") return "essay";
  return a.isCorrect ? "ok" : a.isAnswered ? "no" : "blank";
}

const optionCodes = (a: AdminAnswer) => (a.options ?? []).map((o) => o.optionCode);
const truth = (value: boolean | undefined) => (value === undefined ? "–" : value ? "Đ" : "S");

/** Lựa chọn Đúng / Sai cho từng mệnh đề: answerText dạng JSON { "A": true }, hoặc danh sách mã đã chọn là đúng. */
function readStatements(a: AdminAnswer): Record<string, boolean> {
  const text = a.answerText?.trim() ?? "";
  if (text.startsWith("{")) {
    try {
      return Object.fromEntries(Object.entries(JSON.parse(text) as Record<string, boolean>).map(([code, v]) => [code.toUpperCase(), v]));
    } catch {
      return {};
    }
  }
  if (a.selectedOptions.length > 0) return Object.fromEntries(optionCodes(a).map((code) => [code, a.selectedOptions.includes(code)]));
  const single = optionCodes(a);
  const value = text.toLowerCase();
  if (single.length === 1 && (value === "true" || value === "đúng")) return { [single[0]!]: true };
  if (single.length === 1 && (value === "false" || value === "sai")) return { [single[0]!]: false };
  return {};
}

/** Bài làm dạng một dòng chữ; null = bỏ trống. Mã phương án là mã gốc của đề, không theo thứ tự đã xáo. */
export function studentAnswerText(a: AdminAnswer): string | null {
  if (!a.isAnswered) return null;
  if (a.type === "TRUE_FALSE") {
    if (isClassicTrueFalse(a.type, optionCodes(a))) return a.selectedOptions[0] === "TRUE" ? "Đúng" : "Sai";
    const picked = readStatements(a);
    return optionCodes(a).map((code) => truth(picked[code.toUpperCase()])).join(" - ");
  }
  return a.type === "FILL_IN" || a.type === "ESSAY" ? a.answerText : [...a.selectedOptions].sort().join(", ");
}

/** Đáp án đúng dạng một dòng chữ; null với câu tự luận. */
export function correctAnswerText(a: AdminAnswer): string | null {
  switch (a.type) {
    case "ESSAY":
      return null;
    case "FILL_IN":
      return a.answerDataType === "NUMBER" ? formatAnswerNumber(a.correctAnswerNumber) : a.acceptedAnswers.join(" / ");
    case "TRUE_FALSE":
      if (isClassicTrueFalse(a.type, optionCodes(a))) return a.correctOptions[0] === "TRUE" ? "Đúng" : "Sai";
      return optionCodes(a).map((code) => truth(a.correctOptions.includes(code))).join(" - ");
    default:
      return a.correctOptions.join(", ");
  }
}
