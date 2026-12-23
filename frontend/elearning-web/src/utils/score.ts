import { formatAnswerNumber } from "./format";

/** Điểm một câu trong đề (D-82): từ 0,01 đến 100, tối đa 2 chữ số thập phân. Khớp hàm kiểm tra của backend. */
export const MIN_SCORE = 0.01;
export const MAX_SCORE = 100;

/** Không dùng parseFloat: parseFloat("0,2") = 0 (docs/10-bay-ky-thuat.md mục 3). */
const TWO_DECIMALS = /^\d{1,6}([.,]\d{1,2})?$/;

/** Số không âm có tối đa 2 chữ số thập phân, nhận cả dấu phẩy lẫn dấu chấm; null nếu trống hoặc sai định dạng. */
export function parseTwoDecimals(text: string): number | null {
  const trimmed = text.trim();
  return TWO_DECIMALS.test(trimmed) ? Number(trimmed.replace(",", ".")) : null;
}

/** Điểm hợp lệ của một câu trong đề; null nếu ô trống hoặc ngoài khoảng cho phép. */
export function parseScore(text: string): number | null {
  const value = parseTwoDecimals(text);
  return value !== null && value >= MIN_SCORE && value <= MAX_SCORE ? value : null;
}

/** Điểm → chữ trong ô nhập ("0,25"). 0 / null là chưa có điểm: ô để trống. */
export function scoreText(score: number | null | undefined): string {
  return score ? formatAnswerNumber(score) : "";
}

/** Cộng điểm theo đơn vị 0,01 để không lệch số lẻ (0,1 + 0,2 phải ra 0,3). */
export function sumScores(parts: readonly { score: number; count?: number }[]): number {
  return parts.reduce((sum, p) => sum + Math.round(p.score * 100) * (p.count ?? 1), 0) / 100;
}
