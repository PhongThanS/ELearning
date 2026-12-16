import { isSlowQuestion } from "../../components/common/QuestionTimeBadge";

/** Dữ liệu tối thiểu của một câu để tổng hợp nhận xét (dùng chung cho học viên và giáo viên). */
export interface FeedbackQuestion {
  order: number;
  /** null = chưa chấm (câu tự luận chờ chấm tay): không tính. */
  isCorrect: boolean | null;
  isVoided: boolean;
  /** false = bỏ trống; undefined = không biết. */
  answered?: boolean;
  timeSpentSeconds?: number | null;
  slowThresholdSeconds?: number | null;
}

export type FeedbackLevel = "excellent" | "good" | "fair" | "weak";

export interface AttemptFeedback {
  /** Câu đúng và trong thời gian gợi ý. */
  good: number[];
  /** Câu sai (kể cả bỏ trống, đúng một phần). */
  wrong: number[];
  /** Câu vượt thời gian gợi ý (đúng hay sai). */
  slow: number[];
  /** Câu vừa làm lâu vừa sai. */
  slowWrong: number[];
  /** Câu bỏ trống (nằm trong `wrong`). */
  blank: number[];
  /** Số câu được tính (bỏ câu bị hủy và câu chưa chấm). */
  graded: number;
  correct: number;
  level: FeedbackLevel | null;
}

/** Tỉ lệ đúng ≥ 85% xuất sắc, ≥ 65% khá tốt, ≥ 50% trung bình, còn lại cần cố gắng. */
export function feedbackLevel(correct: number, graded: number): FeedbackLevel | null {
  if (graded === 0) return null;
  const rate = correct / graded;
  return rate >= 0.85 ? "excellent" : rate >= 0.65 ? "good" : rate >= 0.5 ? "fair" : "weak";
}

/** Tổng hợp nhận xét sau khi làm xong đề: câu làm tốt, câu làm sai, câu làm quá thời gian. */
export function buildAttemptFeedback(questions: FeedbackQuestion[]): AttemptFeedback {
  const counted = [...questions].sort((a, b) => a.order - b.order).filter((q) => !q.isVoided && q.isCorrect !== null);
  const slowSet = new Set(counted.filter((q) => isSlowQuestion(q.timeSpentSeconds, q.slowThresholdSeconds)).map((q) => q.order));
  const correct = counted.filter((q) => q.isCorrect === true);
  const wrong = counted.filter((q) => q.isCorrect === false);
  return {
    good: correct.filter((q) => !slowSet.has(q.order)).map((q) => q.order),
    wrong: wrong.map((q) => q.order),
    slow: [...slowSet],
    slowWrong: wrong.filter((q) => slowSet.has(q.order)).map((q) => q.order),
    blank: wrong.filter((q) => q.answered === false).map((q) => q.order),
    graded: counted.length,
    correct: correct.length,
    level: feedbackLevel(correct.length, counted.length),
  };
}
