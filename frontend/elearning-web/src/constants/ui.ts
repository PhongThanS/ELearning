import type { AttemptStatus, ExamAvailability, ExamStatus } from "../types/api";

export const examStatusVariant: Record<ExamStatus, string> = { DRAFT: "secondary", PUBLISHED: "success", CLOSED: "danger" };

export const attemptStatusVariant: Record<AttemptStatus, string> = {
  IN_PROGRESS: "warning",
  SUBMITTED: "success",
  AUTO_SUBMITTED: "info",
  CANCELLED: "secondary",
};

export const availabilityVariant: Record<ExamAvailability, string> = {
  NOT_STARTED: "secondary",
  AVAILABLE: "success",
  IN_PROGRESS: "warning",
  NO_ATTEMPTS_LEFT: "dark",
  ENDED: "dark",
  CLOSED: "dark",
};

/** Màu chữ của nhãn đi cùng `availabilityVariant`: nền vàng cần chữ tối mới đủ tương phản. */
export const availabilityText: Partial<Record<ExamAvailability, "dark">> = { IN_PROGRESS: "dark" };
