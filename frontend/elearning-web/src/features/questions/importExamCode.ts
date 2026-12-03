/** Mã đề hợp lệ theo backend (ExamRules.CodePattern): 2–100 ký tự chữ không dấu, số, chấm, gạch dưới, gạch ngang. */
const EXAM_CODE_PATTERN = /^[A-Za-z0-9._-]{2,100}$/;

/**
 * Mã đề cho đề tạo từ file nhập. File có dòng \`@code\` hợp lệ thì dùng nó; không có (nhập đề nhanh) hay sai định dạng
 * thì tự đặt "DE-yyyyMMdd-HHmm" theo giờ máy. \`attempt\` > 0 (mã đã trùng đề khác) thì thêm hậu tố "-2", "-3"…
 */
export function importExamCode(fileCode: string | null | undefined, now: Date, attempt = 0): string {
  const trimmed = fileCode?.trim() ?? "";
  const pad = (n: number) => String(n).padStart(2, "0");
  const base = EXAM_CODE_PATTERN.test(trimmed)
    ? trimmed.slice(0, 95)
    : `DE-${now.getFullYear()}${pad(now.getMonth() + 1)}${pad(now.getDate())}-${pad(now.getHours())}${pad(now.getMinutes())}`;
  return attempt > 0 ? `${base}-${attempt + 1}` : base;
}
