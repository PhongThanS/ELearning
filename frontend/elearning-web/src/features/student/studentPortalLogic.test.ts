import { describe, expect, it } from "vitest";
import type { StudentExamItem, StudentHistoryItem } from "../../types/api";
import { assignedState, deadlineNear, evaluateScore, recentMonths, scoredExamsInMonth, sortHistory, videosForSession } from "./studentPortalLogic";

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

  it("classifies assigned exams", () => {
    expect(assignedState(exam({ usedAttempts: 1 }))).toBe("DONE");
    expect(assignedState(exam({ usedAttempts: 1, inProgressAttemptId: "a", availability: "IN_PROGRESS" }))).toBe("TODO");
    expect(assignedState(exam({ availability: "ENDED" }))).toBe("OVERDUE");
    expect(assignedState(exam({ availability: "NOT_STARTED" }))).toBe("UPCOMING");
    expect(deadlineNear("2026-12-21T00:00:00Z", Date.parse("2026-12-20T00:00:00Z"))).toBe(true);
    expect(deadlineNear("2026-12-30T00:00:00Z", Date.parse("2026-12-20T00:00:00Z"))).toBe(false);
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
