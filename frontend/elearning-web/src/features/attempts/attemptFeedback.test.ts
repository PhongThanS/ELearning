import { describe, expect, it } from "vitest";
import { buildAttemptFeedback, feedbackLevel } from "./attemptFeedback";

describe("nhận xét bài làm", () => {
  it("chia câu làm tốt / sai / quá thời gian, bỏ câu hủy và câu chưa chấm", () => {
    const f = buildAttemptFeedback([
      { order: 3, isCorrect: true, isVoided: false, timeSpentSeconds: 30, slowThresholdSeconds: 60 },
      { order: 1, isCorrect: true, isVoided: false, timeSpentSeconds: 400, slowThresholdSeconds: 300 },
      { order: 2, isCorrect: false, isVoided: false, answered: false, timeSpentSeconds: 700, slowThresholdSeconds: 600 },
      { order: 4, isCorrect: false, isVoided: false, answered: true },
      { order: 5, isCorrect: false, isVoided: true },
      { order: 6, isCorrect: null, isVoided: false },
    ]);
    expect(f.good).toEqual([3]);
    expect(f.wrong).toEqual([2, 4]);
    expect(f.slow).toEqual([1, 2]);
    expect(f.slowWrong).toEqual([2]);
    expect(f.blank).toEqual([2]);
    expect(f.graded).toBe(4);
    expect(f.correct).toBe(2);
    expect(f.level).toBe("fair");
  });

  it("xếp mức theo tỉ lệ đúng", () => {
    expect(feedbackLevel(17, 20)).toBe("excellent");
    expect(feedbackLevel(13, 20)).toBe("good");
    expect(feedbackLevel(10, 20)).toBe("fair");
    expect(feedbackLevel(9, 20)).toBe("weak");
    expect(feedbackLevel(0, 0)).toBeNull();
  });
});
