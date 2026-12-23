import { MAX_SCORE } from "../../utils/score";

export type DistributeError = "NO_QUESTIONS" | "TOO_SMALL" | "TOO_LARGE";
export type Distribution = { scores: Record<string, number>; total: number } | { error: DistributeError };

/**
 * Chia đều tổng điểm (D-82), tính theo đơn vị 0,01. Mỗi câu nhận phần nguyên; phần dư cộng 0,01 cho các câu cố định đầu
 * tiên. Câu của cùng một quy tắc pool phải bằng điểm nhau nên không nhận phần dư: `total` trả về là tổng thật sau khi chia.
 *
 * @param fixedIds câu cố định, theo thứ tự trong đề
 * @param pools quy tắc pool và số câu bốc; điểm trả về theo id quy tắc là điểm mỗi câu
 */
export function distributeScores(total: number, fixedIds: readonly string[], pools: readonly { id: string; drawCount: number }[]): Distribution {
  const drawn = pools.reduce((sum, p) => sum + p.drawCount, 0);
  const count = fixedIds.length + drawn;
  if (count === 0) {
    return { error: "NO_QUESTIONS" };
  }
  const units = Math.round(total * 100);
  const base = Math.floor(units / count);
  if (base < 1) {
    return { error: "TOO_SMALL" };
  }
  const extra = Math.min(units - base * count, fixedIds.length);
  if (base + (extra > 0 ? 1 : 0) > MAX_SCORE * 100) {
    return { error: "TOO_LARGE" };
  }
  const scores: Record<string, number> = {};
  fixedIds.forEach((id, i) => {
    scores[id] = (base + (i < extra ? 1 : 0)) / 100;
  });
  for (const pool of pools) {
    scores[pool.id] = base / 100;
  }
  return { scores, total: (base * count + extra) / 100 };
}
