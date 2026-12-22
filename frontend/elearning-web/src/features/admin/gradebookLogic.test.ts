import { describe, expect, it } from "vitest";
import type { ClassGradebookStudent } from "../../types/api";
import { cellAverage, filterStudents, score, sessionLabel, sortStudents, topRank } from "./gradebookLogic";

const student = (over: Partial<ClassGradebookStudent>): ClassGradebookStudent => ({
  userId: "u",
  userName: "hs",
  fullName: "Nguyễn Văn An",
  order: 1,
  cells: [],
  sessionAverage: null,
  finalScore: null,
  monthScore: null,
  rank: null,
  absences: 0,
  ...over,
});

describe("bảng điểm lớp (D-74)", () => {
  it("nhãn buổi có thứ và ngày", () => {
    expect(sessionLabel("2026-11-03")).toBe("T3 03/11");
    expect(sessionLabel("2026-11-08")).toBe("CN 08/11");
  });

  it("điểm một buổi = TB KTĐG và BTVN có điểm, buổi vắng không có điểm", () => {
    expect(cellAverage({ status: "PRESENT", assessmentScore: 6, homeworkScore: 9 })).toBe(7.5);
    expect(cellAverage({ status: "LATE", assessmentScore: null, homeworkScore: 8 })).toBe(8);
    expect(cellAverage({ status: "UNEXCUSED", assessmentScore: 6, homeworkScore: null })).toBeNull();
    expect(cellAverage(null)).toBeNull();
  });

  it("định dạng điểm dấu phẩy", () => {
    expect(score(9.333)).toBe("9,33");
    expect(score(8, true)).toBe("8,00");
    expect(score(null)).toBe("—");
  });

  it("AC-120: hạng trống do đồng hạng ở trên khác với lớp chưa đủ người có hạng", () => {
    const ranked = (...ranks: (number | null)[]) => ranks.map((rank, i) => student({ userId: String(i), rank }));
    expect(topRank(ranked(1, 1, 3), 1).winners).toHaveLength(2);
    expect(topRank(ranked(1, 1, 3), 2)).toEqual({ winners: [], tied: true });
    expect(topRank(ranked(1, 1, 3), 3)).toMatchObject({ winners: [{ userId: "2" }], tied: false });
    expect(topRank(ranked(1, 1, 1), 3)).toEqual({ winners: [], tied: true });
    expect(topRank(ranked(1, 2, null), 3)).toEqual({ winners: [], tied: false });
    expect(topRank(ranked(null), 1)).toEqual({ winners: [], tied: false });
  });

  it("lọc và xếp theo hạng (chưa có hạng xuống cuối)", () => {
    const list = [
      student({ userId: "a", order: 1, monthScore: 4, rank: 3, absences: 2 }),
      student({ userId: "b", order: 2, fullName: "Trần Bình", monthScore: 9, finalScore: 9, rank: 1 }),
      student({ userId: "c", order: 3, monthScore: null }),
      student({ userId: "d", order: 4, monthScore: 8, rank: 2 }),
    ];
    expect(sortStudents(list, true).map((s) => s.userId)).toEqual(["b", "d", "a", "c"]);
    expect(sortStudents(list, false).map((s) => s.userId)).toEqual(["a", "b", "c", "d"]);
    expect(filterStudents(list, "", "low").map((s) => s.userId)).toEqual(["a"]);
    expect(filterStudents(list, "", "absent").map((s) => s.userId)).toEqual(["a"]);
    expect(filterStudents(list, "", "noFinal").map((s) => s.userId)).toEqual(["a", "c", "d"]);
    expect(filterStudents(list, "bình", "all").map((s) => s.userId)).toEqual(["b"]);
  });
});
