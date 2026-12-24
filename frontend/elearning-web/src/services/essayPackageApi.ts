import { downloadFile } from "./api";
import { http } from "./apiClient";
import type { AnswerImage, ManualGradeResult } from "../types/api";

/** Tải bài tự luận về để chữa ngoài hệ thống, rồi nạp lại điểm, nhận xét và ảnh đã chữa (D-95). */

export type PackageStatus = "PENDING" | "ALL";

export interface PackageSummary {
  itemCount: number;
  imageCount: number;
  imageBytes: number;
  partCount: number;
  /** Số câu có bài trong gói mà đề chưa có đáp án / hướng dẫn chấm. */
  questionsWithoutAnswerCount: number;
  /** Nguyên văn HUONG-DAN.md trong gói. */
  guide: string;
}

export type ImportRowStatus = "READY" | "ALREADY_GRADED" | "EMPTY" | "ERROR";

/** Bài làm trong hệ thống ứng với một mã bài. */
export interface ImportItem {
  attemptId: string;
  attemptQuestionId: string;
  userName: string;
  fullName: string;
  attemptNumber: number;
  questionCode: string;
  maxScore: number;
  currentScore: number | null;
  currentGradedAt: string | null;
  answerText: string | null;
  /** Ảnh gốc của học sinh. */
  images: AnswerImage[];
}

export interface ImportRow {
  code: string;
  status: ImportRowStatus;
  fileName: string;
  line: number;
  /** null: không xác định được bài. */
  item: ImportItem | null;
  score: number | null;
  comment: string | null;
  /** `name` là đúng tên đã gửi trong `imageNames`. */
  gradedImages: { name: string; page: number }[];
  errors: string[];
  warnings: string[];
}

export interface ImportPreview {
  rows: ImportRow[];
  unmatchedImages: string[];
  /** File .md không phải file điểm. */
  ignoredFiles: string[];
}

export interface ImportPreviewInput {
  files: { name: string; content: string }[];
  imageNames: string[];
}

export interface GradeWithImagesInput {
  score: number;
  comment: string | null;
  /** Giờ chấm thấy lúc xem trước; null = lúc đó chưa chấm. Khác với hiện tại thì server trả 409 GRADE_CHANGED. */
  expectedGradedAt: string | null;
  images: { page: number; file: File }[];
}

export const essayPackageApi = {
  summary: (examId: string, status: PackageStatus) =>
    http.get<PackageSummary>(`/admin/essay-grading/${examId}/package/summary`, { status }),
  download: (examId: string, status: PackageStatus, part: number) =>
    downloadFile(`/admin/essay-grading/${examId}/package`, { status, part }, `cham-tu-luan_phan-${part}.zip`),
  /** Chỉ đọc file và đối chiếu, không ghi dữ liệu. */
  preview: (examId: string, input: ImportPreviewInput) =>
    http.post<ImportPreview>(`/admin/essay-grading/${examId}/import/preview`, input),
  /** Điểm, nhận xét và ảnh đã chữa của một bài, trong một request. */
  gradeWithImages: (attemptId: string, attemptQuestionId: string, input: GradeWithImagesInput) => {
    const form = new FormData();
    form.append("score", String(input.score));
    if (input.comment) form.append("comment", input.comment);
    if (input.expectedGradedAt) form.append("expectedGradedAt", input.expectedGradedAt);
    for (const image of input.images) {
      form.append("images", image.file, image.file.name);
      form.append("pages", String(image.page));
    }
    return http.post<ManualGradeResult>(`/admin/attempts/${attemptId}/questions/${attemptQuestionId}/manual-grade/with-images`, form);
  },
};
