import type { QuestionPairKind } from "../../types/api";

/** Thứ tự nặng trước, giống thứ tự server xếp danh sách (docs/02-nghiep-vu.md). */
export const PAIR_KINDS: QuestionPairKind[] = ["ANSWER_CONFLICT", "EXACT", "CASE_ONLY", "SAME_FORM", "SIMILAR"];

/** Màu nhãn của từng loại cặp. */
export const KIND_VARIANT: Record<QuestionPairKind, { bg: string; text?: string }> = {
  ANSWER_CONFLICT: { bg: "danger" },
  EXACT: { bg: "warning", text: "dark" },
  CASE_ONLY: { bg: "warning-subtle", text: "dark" },
  SAME_FORM: { bg: "info-subtle", text: "dark" },
  SIMILAR: { bg: "light", text: "dark" },
};
