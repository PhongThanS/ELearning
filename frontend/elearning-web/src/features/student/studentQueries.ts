import { useQuery, type QueryClient } from "@tanstack/react-query";
import { studentApi } from "../../services/api";
import { loadAllPages } from "./studentPortalLogic";

const PAGE_SIZE = 100;

/** Trang Các đề được giao tải tối đa chừng này đề; nhiều hơn thì trang ghi rõ chỉ hiện các đề đầu. */
export const ASSIGNED_MAX_PAGES = 10;

/**
 * Đề chấm điểm học viên thấy, cộng đề luyện được giao cho mình / lớp mình (D-86), tải đủ mọi trang.
 * Trang Các đề được giao và ô trong Phòng luyện dùng chung để hai số "Cần làm" luôn bằng nhau.
 */
export function useAssignedExams() {
  return useQuery({
    queryKey: ["student-exams", "assigned"],
    queryFn: () =>
      loadAllPages((page) => studentApi.exams({ page, pageSize: PAGE_SIZE, assigned: true }), (e) => e.examId, ASSIGNED_MAX_PAGES),
  });
}

/** Mọi lượt thi của một tháng (yyyy-MM, giờ Việt Nam). Một trang lỗi thì cả truy vấn lỗi, không trả danh sách thiếu. */
export function useMonthHistory(month: string) {
  return useQuery({
    queryKey: ["history", "month-table", month],
    queryFn: () => loadAllPages((page) => studentApi.history({ page, pageSize: PAGE_SIZE, month }), (h) => h.attemptId),
  });
}

/** Thẻ Điểm tháng; báo cáo "Xem nhận xét" đọc cùng truy vấn này để hai nơi cùng số. */
export function useMonthSummary(classId: string, month: string) {
  return useQuery({
    queryKey: ["student-month-summary", classId, month],
    queryFn: () => studentApi.monthSummary(classId, month),
    enabled: classId !== "",
  });
}

/** Vừa bắt đầu hoặc vừa nộp một lượt: các danh sách đang giữ trong bộ nhớ đệm phải tải lại để đổi trạng thái ngay. */
export function refreshExamLists(queryClient: QueryClient): void {
  for (const key of ["student-exams", "student-exam", "student-practice-room", "history", "student-leaderboard", "student-category-scores"]) {
    void queryClient.invalidateQueries({ queryKey: [key] });
  }
}
