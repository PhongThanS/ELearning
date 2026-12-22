import type { ExamDetail, QuestionContentRevision, VersionDetail, VersionOption, VersionQuestion } from "../../types/api";
import { buildKey, initialKey, isKeyChanged, type AnswerKeyBody, type AnswerKeyDraft, type AnswerKeyError } from "./answerKey";

/** Phần đã sửa của một câu trong tab "Sửa nội dung"; trường không có = chưa đụng tới. */
export interface QuestionEdit {
  key?: AnswerKeyDraft;
  content?: string;
  options?: Record<string, string>;
  void?: boolean;
}

export type EditErrorKey = AnswerKeyError | "contentRequired" | "optionRequired";

/** Ô nhập của trình duyệt đổi CRLF thành LF: không coi đó là sửa chữ. */
const sameText = (a: string, b: string) => a.replace(/\r\n/g, "\n") === b.replace(/\r\n/g, "\n");

export const isVoiding = (q: VersionQuestion, edit: QuestionEdit | undefined) => !q.isVoided && edit?.void === true;

export const isKeyEdited = (q: VersionQuestion, edit: QuestionEdit | undefined) => !q.isVoided && !!edit?.key && isKeyChanged(q, edit.key);

const isOptionEdited = (o: VersionOption, edit: QuestionEdit | undefined) =>
  edit?.options?.[o.optionCode] !== undefined && !sameText(edit.options[o.optionCode]!, o.content);

export function isTextEdited(q: VersionQuestion, edit: QuestionEdit | undefined): boolean {
  return (
    (edit?.content !== undefined && !sameText(edit.content, q.content)) ||
    q.options.some((o) => isOptionEdited(o, edit))
  );
}

export const isEdited = (q: VersionQuestion, edit: QuestionEdit | undefined) => isVoiding(q, edit) || isKeyEdited(q, edit) || isTextEdited(q, edit);

export interface KeyChange {
  question: VersionQuestion;
  body: AnswerKeyBody | null;
  void: boolean;
}

export interface SavePlan {
  /** Chấm lại ngay trên phiên bản đang chọn (D-11). */
  keys: KeyChange[];
  /** Đưa vào bản nháp mới (D-79). */
  texts: { question: VersionQuestion; revision: QuestionContentRevision }[];
  /** Câu đang hủy hoặc sắp hủy: thành câu bình thường trong bản nháp mới. */
  voidedOrders: number[];
  errors: Record<string, EditErrorKey>;
}

export function buildPlan(questions: VersionQuestion[], edits: Record<string, QuestionEdit>): SavePlan {
  const plan: SavePlan = { keys: [], texts: [], voidedOrders: [], errors: {} };
  for (const question of questions) {
    const edit = edits[question.id];
    const voiding = isVoiding(question, edit);
    if (question.isVoided || voiding) plan.voidedOrders.push(question.order);
    if (!edit) continue;

    let body: AnswerKeyBody | null = null;
    if (isKeyEdited(question, edit)) {
      const key = buildKey(question, edit.key ?? initialKey(question));
      if ("error" in key) {
        plan.errors[question.id] = key.error;
        continue;
      }
      body = key.body;
    }
    if (body || voiding) plan.keys.push({ question, body, void: voiding });

    if (isTextEdited(question, edit)) {
      const content = edit.content ?? question.content;
      // Chỉ gửi phương án đã đổi: phương án không gửi thì server giữ nguyên chữ cũ
      const options = question.options
        .filter((o) => isOptionEdited(o, edit))
        .map((o) => ({ optionCode: o.optionCode, content: edit.options![o.optionCode]! }));
      if (!content.trim()) plan.errors[question.id] = "contentRequired";
      else if (options.some((o) => !o.content.trim())) plan.errors[question.id] = "optionRequired";
      else plan.texts.push({ question, revision: { examQuestionId: question.id, content, options } });
    }
  }
  return plan;
}

export type TextLock = "permission" | "notPublished" | "shuffled" | "pool";

/** Lý do không sửa được chữ ở phiên bản này; null = sửa được. Server kiểm tra lại cùng điều kiện. */
export function textLock(version: VersionDetail, canUpdate: boolean): TextLock | null {
  if (version.status !== "PUBLISHED") return "notPublished";
  if (version.shuffleQuestions || version.shuffleOptions) return "shuffled";
  if (version.poolRules.length > 0 || version.questions.some((q) => q.poolRuleId !== null)) return "pool";
  return canUpdate ? null : "permission";
}

export type RevisionBlock = { reason: "draftExists"; draftVersionId: string } | { reason: "versionReplaced" };

/** Kiểm tra trước khi chấm lại: đã có bản nháp khác hoặc phiên bản không còn được dùng thì chưa lưu gì. */
export function revisionBlock(exam: ExamDetail, versionId: string): RevisionBlock | null {
  if (exam.draftVersionId) return { reason: "draftExists", draftVersionId: exam.draftVersionId };
  return exam.publishedVersionId === versionId ? null : { reason: "versionReplaced" };
}
