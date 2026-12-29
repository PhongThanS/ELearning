import type { TFunction } from "i18next";
import { questionsApi } from "../../services/api";
import type { DuplicateCheckResult, QuestionInput, QuestionMatch } from "../../types/api";

/** Kiểm tra trùng lúc lưu chờ tối đa 3 giây, quá thì lưu luôn (D-104). */
export const DUPLICATE_CHECK_TIMEOUT_MS = 3000;

/** Giống hệt, khác đáp án hoặc chỉ khác hoa thường: phải hỏi lại trước khi lưu. "Cùng dạng" chỉ báo nhẹ. */
export const isStrongMatch = (match: QuestionMatch) => match.kind === "EXACT" || match.kind === "ANSWER_CONFLICT" || match.kind === "CASE_ONLY";

/** Cách gọi câu khác trong cùng file: trang nhập Markdown đếm theo câu, hộp thoại Excel đếm theo dòng. */
export type FileRef = (fileIndex: number) => string;

/** Câu chữ của một cảnh báo. Chỉ hai màn nhập file truyền `fileRef`; ở đó không có bước lưu từng câu nên không nhắc "trước khi lưu". */
export function duplicateText(t: TFunction, match: QuestionMatch, fileRef?: FileRef): string {
  const inFile = match.source === "FILE";
  const ref = inFile
    ? (fileRef?.(match.fileIndex ?? 0) ?? "")
    : t(match.isActive === false ? "duplicates.ref.bankInactive" : "duplicates.ref.bank", { code: match.code });
  if (match.imageCheck === "UNKNOWN") {
    return t(`duplicates.textImageUnknown.${match.kind}`, { ref });
  }
  if (match.kind === "CASE_ONLY" && fileRef) {
    return t("duplicates.text.CASE_ONLY_IMPORT", { ref });
  }
  return t(`duplicates.text.${match.kind}${inFile && match.kind === "EXACT" ? "_FILE" : ""}`, { ref });
}

/**
 * Hỏi server câu sắp lưu có giống câu nào trong kho. Lỗi hoặc quá giờ thì trả null: cảnh báo không bao giờ được chặn việc
 * lưu. Tự đếm giờ thay vì chỉ dựa vào timeout của Axios, vì gặp 401 thì request được refresh rồi gửi lại, lâu hơn 3 giây.
 */
export async function checkDuplicates(id: string | undefined, body: QuestionInput): Promise<DuplicateCheckResult | null> {
  let timer: ReturnType<typeof setTimeout> | undefined;
  const expired = new Promise<null>((resolve) => {
    timer = setTimeout(() => resolve(null), DUPLICATE_CHECK_TIMEOUT_MS);
  });
  try {
    return await Promise.race([questionsApi.duplicateCheck(id, body, DUPLICATE_CHECK_TIMEOUT_MS), expired]);
  } catch {
    return null;
  } finally {
    clearTimeout(timer);
  }
}
