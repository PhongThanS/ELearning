import { describe, expect, it } from "vitest";
import { sumScores } from "../../utils/score";
import { distributeScores } from "./scoreBalance";

const ids = (n: number) => Array.from({ length: n }, (_, i) => `q${i + 1}`);

function split(total: number, fixed: number, pools: { id: string; drawCount: number }[] = []) {
  const result = distributeScores(total, ids(fixed), pools);
  if ("error" in result) throw new Error(result.error);
  return result;
}

describe("chia đều theo tổng điểm (D-82, AC-19)", () => {
  it("10 điểm, 30 câu: 10 câu đầu 0,34 và 20 câu sau 0,33, tổng đúng 10", () => {
    const { scores, total } = split(10, 30);
    const list = ids(30).map((id) => scores[id]!);
    expect(list.slice(0, 10).every((s) => s === 0.34)).toBe(true);
    expect(list.slice(10).every((s) => s === 0.33)).toBe(true);
    expect(total).toBe(10);
    expect(sumScores(list.map((score) => ({ score })))).toBe(10);
  });

  it("40 câu mỗi câu 0,25; 50 câu mỗi câu 0,2", () => {
    expect(new Set(Object.values(split(10, 40).scores))).toEqual(new Set([0.25]));
    expect(new Set(Object.values(split(10, 50).scores))).toEqual(new Set([0.2]));
  });

  it("pool bốc 3 câu: 3,33 mỗi câu, tổng thật 9,99", () => {
    expect(split(10, 0, [{ id: "p", drawCount: 3 }])).toEqual({ scores: { p: 3.33 }, total: 9.99 });
  });

  it("câu cố định và pool: chỉ câu cố định nhận phần dư", () => {
    // 1000 : 7 = 142 dư 6, chỉ có 2 câu cố định nhận phần dư
    expect(split(10, 2, [{ id: "p", drawCount: 5 }])).toEqual({ scores: { q1: 1.43, q2: 1.43, p: 1.42 }, total: 9.96 });
  });

  it("báo khi không có câu, tổng quá nhỏ hoặc quá lớn", () => {
    expect(distributeScores(10, [], [])).toEqual({ error: "NO_QUESTIONS" });
    expect(distributeScores(0.29, ids(30), [])).toEqual({ error: "TOO_SMALL" });
    expect(distributeScores(500, ids(2), [])).toEqual({ error: "TOO_LARGE" });
    expect(distributeScores(200, ids(2), [])).toEqual({ scores: { q1: 100, q2: 100 }, total: 200 });
  });
});
