import type { AccessMode, ReviewPolicy, ScoreVisibility } from "../../types/api";

/**
 * Giá trị mặc định khi tạo đề mới trên giao diện (D-71), dùng chung cho form "Tạo đề thi" và "Nhập đề từ file → tạo đề thi":
 * mọi học viên, 1 lượt, đề tính điểm 50 phút, đạt từ 70%, hiện điểm và cho xem bài & đáp án ngay sau khi nộp
 * (xem đáp án ngay chỉ hợp lệ khi đề tính điểm có 1 lượt — đúng với 1 lượt mặc định).
 */
export const NEW_EXAM_DEFAULTS = {
  accessMode: "PUBLIC" as AccessMode,
  maxAttempts: 1,
  durationMinutes: 50,
  passPercentage: 70,
  scoreVisibility: "IMMEDIATE" as ScoreVisibility,
  reviewPolicy: "AFTER_SUBMIT" as ReviewPolicy,
};
