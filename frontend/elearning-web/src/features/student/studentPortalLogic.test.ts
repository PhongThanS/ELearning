import { describe, expect, it, vi } from "vitest";
import type { StudentExamItem, StudentHistoryItem } from "../../types/api";
import type { Paged } from "../../types/api";
import {
  assignedState,
  canDoNewVersion,
  dueDisplay,
  evaluateScore,
  loadAllPages,
  matchesAssigned,
  needsAction,
  rankLabel,
  recentMonths,
  scoredExamsInMonth,
  sortAssigned,
  sortHistory,
  videosForSession,
} from "./studentPortalLogic";

const item = (over: Partial<StudentHistoryItem>): StudentHistoryItem => ({
  attemptId: "a", examId: "e", examCode: "C", examName: "Đề", attemptNumber: 1, status: "SUBMITTED",
  startedAt: "2026-12-01T01:00:00Z", submittedAt: "2026-12-01T02:00:00Z", scoreVisible: true,
  totalScore: 8, maxScore: 10, percentage: 80, passed: true, pendingManualGrading: false, ...over,
});

const exam = (over: Partial<StudentExamItem>): StudentExamItem => ({
  examId: "e", code: "C", name: "Đề", startAt: null, endAt: null, durationMinutes: 30, questionCount: 10, maxAttempts: 1,
  usedAttempts: 0, remainingAttempts: 1, inProgressAttemptId: null, officialScore: null, availability: "AVAILABLE", ...over,
});

describe("studentPortalLogic", () => {
  it("evaluates scores like the design (8,0 Khá, 8,4 Tốt, 9,5 Xuất sắc)", () => {
    expect([4.9, 6, 8, 8.4, 9.5].map((s) => evaluateScore(s).label)).toEqual(["Chưa đạt", "Đạt", "Khá", "Tốt", "Xuất sắc"]);
    expect([4.99, 5, 6.99, 7, 8, 8.01, 8.99, 9].map((s) => evaluateScore(s).tone)).toEqual(
      ["red", "blue", "blue", "orange", "orange", "green", "green", "purple"],
    );
  });

  it("keeps visible attempts submitted in the month (VN time), latest per exam", () => {
    const rows = scoredExamsInMonth(
      [
        item({ attemptId: "1", submittedAt: "2026-12-02T00:00:00Z" }),
        item({ attemptId: "2", submittedAt: "2026-12-05T00:00:00Z" }),
        item({ attemptId: "3", examId: "x", scoreVisible: false, percentage: null }),
        item({ attemptId: "4", examId: "y", submittedAt: "2026-11-30T18:00:00Z" }), // 01/12 giờ Việt Nam
        item({ attemptId: "5", examId: "z", submittedAt: "2026-11-30T10:00:00Z" }),
      ],
      "2026-12",
    );
    expect(rows.map((r) => r.attemptId)).toEqual(["2", "4"]);
  });

  it("lists recent months across years", () => {
    expect(recentMonths("2027-02", 3)).toEqual(["2027-02", "2027-01", "2026-12"]);
  });
});

describe("sortHistory", () => {
  const rows = [
    item({ attemptId: "a", percentage: 80 }),
    item({ attemptId: "b", percentage: 95 }),
    item({ attemptId: "c", scoreVisible: false, percentage: null }),
    item({ attemptId: "d", percentage: 40 }),
    item({ attemptId: "e", status: "IN_PROGRESS", scoreVisible: false, percentage: null }),
  ];
  it("sorts by score with missing scores last", () => {
    expect(sortHistory(rows, "score", true).map((r) => r.attemptId)).toEqual(["b", "a", "d", "c", "e"]);
    expect(sortHistory(rows, "score", false).map((r) => r.attemptId)).toEqual(["d", "a", "b", "c", "e"]);
  });
  it("sorts by evaluation with in-progress lowest", () => {
    expect(sortHistory(rows, "evaluation", true).map((r) => r.attemptId)).toEqual(["b", "a", "d", "c", "e"]);
    expect(sortHistory(rows, "evaluation", false).map((r) => r.attemptId)).toEqual(["e", "c", "d", "a", "b"]);
  });
});

describe("videosForSession", () => {
  it("matches lessons created that day (VN time) or titled with the date", () => {
    const videos = [
      { id: "1", title: "Bài mới", createdAt: "2026-12-12T18:30:00Z" }, // 13/12 giờ Việt Nam
      { id: "2", title: "13/12/2026 - 2K11T1 - Luyện đề", createdAt: "2026-12-20T03:00:00Z" },
      { id: "3", title: "Khác", createdAt: "2026-12-13T18:00:00Z" }, // 14/12
    ];
    expect(videosForSession(videos, "2026-12-13").map((v) => v.id)).toEqual(["1", "2"]);
  });
});

describe("Các đề được giao", () => {
  const now = Date.parse("2026-12-20T00:00:00Z");

  it("năm trạng thái; Cần làm gồm Chưa làm và Đang làm", () => {
    const doing = exam({ usedAttempts: 1, inProgressAttemptId: "a", availability: "IN_PROGRESS" });
    expect(assignedState(exam({}))).toBe("TODO");
    expect(assignedState(doing)).toBe("DOING");
    expect(assignedState(exam({ usedAttempts: 1, latestAttemptId: "x", availability: "ENDED" }))).toBe("DONE");
    expect(assignedState(exam({ availability: "ENDED" }))).toBe("OVERDUE");
    expect(assignedState(exam({ availability: "CLOSED" }))).toBe("OVERDUE");
    expect(assignedState(exam({ availability: "NOT_STARTED" }))).toBe("UPCOMING");
    expect([exam({}), doing, exam({ availability: "NOT_STARTED" }), exam({ availability: "ENDED" })].map(needsAction)).toEqual([true, true, false, false]);
  });

  it("đã nộp phiên bản cũ vẫn là Đã nộp; còn mở thì làm được phiên bản mới", () => {
    const old = exam({ usedAttempts: 0, latestAttemptId: "x" });
    expect(assignedState(old)).toBe("DONE");
    expect(canDoNewVersion(old)).toBe(true);
    expect(canDoNewVersion({ ...old, availability: "ENDED" })).toBe(false);
    expect(canDoNewVersion({ ...old, usedAttempts: 1 })).toBe(false);
    expect(canDoNewVersion(exam({}))).toBe(false);
  });

  it("hạn nộp: cam khi còn phải làm, đỏ khi quá hạn, đề đóng tay ghi Đã đóng", () => {
    const later = "2027-01-30T00:00:00Z";
    const past = "2026-12-01T00:00:00Z";
    expect(dueDisplay(exam({ endAt: later }), now)).toEqual({ kind: "DATE", tone: "warn" });
    expect(dueDisplay(exam({ endAt: past, availability: "ENDED" }), now)).toEqual({ kind: "DATE", tone: "over" });
    expect(dueDisplay(exam({ endAt: past, availability: "CLOSED" }), now)).toEqual({ kind: "DATE", tone: "over" });
    expect(dueDisplay(exam({ endAt: later, availability: "CLOSED" }), now)).toEqual({ kind: "CLOSED", tone: "over" });
    expect(dueDisplay(exam({ availability: "CLOSED" }), now)).toEqual({ kind: "CLOSED", tone: "over" });
    expect(dueDisplay(exam({ usedAttempts: 1, availability: "CLOSED" }), now)).toEqual({ kind: "NONE", tone: null });
    expect(dueDisplay(exam({ usedAttempts: 1, endAt: later }), now)).toEqual({ kind: "DATE", tone: null });
    expect(dueDisplay(exam({ endAt: later, availability: "NOT_STARTED" }), now)).toEqual({ kind: "DATE", tone: null });
  });

  it("sắp theo nhóm; trong nhóm theo mốc thời gian, đề không có mốc nằm cuối", () => {
    const e = (examId: string, over: Partial<StudentExamItem>) => exam({ examId, name: examId, ...over });
    const list = [
      e("nop-2", { usedAttempts: 1 }),
      e("nop-1", { usedAttempts: 1, endAt: "2026-12-01T00:00:00Z" }),
      e("tre-khong-han", { availability: "CLOSED" }),
      e("tre-cu", { availability: "ENDED", endAt: "2026-11-01T00:00:00Z" }),
      e("tre-moi", { availability: "ENDED", endAt: "2026-12-10T00:00:00Z" }),
      e("mo-sau", { availability: "NOT_STARTED", startAt: "2027-02-01T00:00:00Z" }),
      e("mo-truoc", { availability: "NOT_STARTED", startAt: "2027-01-01T00:00:00Z" }),
      e("lam-khong-han", {}),
      e("lam-10-ngay", { endAt: "2026-12-30T00:00:00Z" }),
      e("lam-2-ngay-b", { endAt: "2026-12-22T00:00:00Z" }),
      e("lam-2-ngay-a", { endAt: "2026-12-22T00:00:00Z" }),
      e("dang-lam", { inProgressAttemptId: "x", availability: "IN_PROGRESS" }),
    ];
    expect(sortAssigned(list).map((x) => x.examId)).toEqual([
      "dang-lam", "lam-2-ngay-a", "lam-2-ngay-b", "lam-10-ngay", "lam-khong-han", "mo-truoc", "mo-sau",
      "tre-moi", "tre-cu", "tre-khong-han", "nop-2", "nop-1",
    ]);
  });

  it("tìm theo mã, tên, chuyên đề; không phân biệt hoa thường và cách gõ dấu", () => {
    const target = exam({ code: "DE-01", name: "Khảo sát hàm số", categoryName: "Đại số 10" });
    for (const key of ["", "  ", "de-01", "HÀM SỐ", "đại số", "hàm".normalize("NFD")]) expect(matchesAssigned(target, key)).toBe(true);
    expect(matchesAssigned(target, "hình học")).toBe(false);
    expect(matchesAssigned(exam({ categoryName: null }), "null")).toBe(false);
  });
});

describe("loadAllPages", () => {
  const paged = (items: string[], page: number, totalPages: number): Paged<string> => ({ items, page, pageSize: 2, totalCount: 99, totalPages });

  it("tải tới trang cuối và bỏ dòng trùng", async () => {
    const pages = [["a", "b"], ["b", "c"], ["d"]];
    const load = vi.fn(async (page: number) => paged(pages[page - 1]!, page, 3));
    expect(await loadAllPages(load, (x) => x)).toEqual({ items: ["a", "b", "c", "d"], truncated: false });
    expect(load).toHaveBeenCalledTimes(3);
  });

  it("dừng ở số trang tối đa và báo còn thiếu", async () => {
    const load = vi.fn(async (page: number) => paged([`${page}`], page, 11));
    const result = await loadAllPages(load, (x) => x, 10);
    expect(result.items).toHaveLength(10);
    expect(result.truncated).toBe(true);
  });

  it("một trang lỗi thì cả lần tải lỗi", async () => {
    await expect(loadAllPages(async (page) => {
      if (page === 2) throw new Error("mất mạng");
      return paged(["a"], page, 3);
    }, (x) => x)).rejects.toThrow("mất mạng");
  });
});

describe("rankLabel", () => {
  it("huy chương cho ba hạng đầu, đồng hạng cùng nhãn", () => {
    expect([1, 1, 3, 4, 4].map(rankLabel)).toEqual(["🥇 Hạng 1", "🥇 Hạng 1", "🥉 Hạng 3", "#4", "#4"]);
    expect(rankLabel(2)).toBe("🥈 Hạng 2");
  });
});
