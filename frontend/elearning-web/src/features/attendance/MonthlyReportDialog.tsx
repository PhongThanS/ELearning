import { useState, type ReactNode } from "react";
import { Button, Form } from "react-bootstrap";
import { useQuery } from "@tanstack/react-query";
import { attendanceApi } from "../../services/api";
import { ErrorAlert, Loading } from "../../components/common/Feedback";
import { useToast } from "../../components/common/toast";
import { MonthlyCommentReportModal } from "./MonthlyCommentReport";
import { buildMonthlyReport } from "./attendanceLogic";
import { copyTextNow } from "./zaloPerParent";

/**
 * Báo cáo nhận xét tháng của một học sinh, phía quản trị (AC-108): dùng chung cho Tổng quan và Điểm danh.
 * Điểm KT tháng lấy từ bảng điểm lớp cùng tháng để hai nơi luôn khớp; đang tải hoặc lỗi thì không hiện số.
 */
export function MonthlyReportDialog({
  classId,
  studentId,
  initialMonth,
  toolbar,
  onHide,
}: {
  classId: string;
  studentId: string;
  /** Tháng mở sẵn (yyyy-MM). */
  initialMonth: string;
  /** Phần thêm trên hàng công cụ, ví dụ liên hệ phụ huynh. */
  toolbar?: ReactNode;
  onHide: () => void;
}) {
  const toast = useToast();
  const [month, setMonth] = useState(initialMonth);
  const enabled = /^\d{4}-\d{2}$/.test(month);
  const history = useQuery({
    queryKey: ["attendance-history", classId, studentId, month],
    queryFn: () => attendanceApi.history(classId, studentId, month),
    enabled,
  });
  const gradebook = useQuery({
    queryKey: ["gradebook", classId, month],
    queryFn: () => attendanceApi.gradebook(classId, month),
    enabled,
  });
  const error = history.error ?? gradebook.error;
  const data = !error && gradebook.data ? history.data : undefined;
  // Học sinh đã rời lớp không còn trong bảng điểm: để "—"
  const finalScore = gradebook.data?.students.find((s) => s.userId === studentId)?.finalScore ?? null;

  const copy = () => {
    if (!data) return;
    if (copyTextNow(buildMonthlyReport(data))) toast.success("Đã sao chép tổng kết tháng.");
    else toast.info("Trình duyệt không cho sao chép tự động.");
  };

  return (
    <MonthlyCommentReportModal
      history={data}
      scores={{ finalScore }}
      tone="navy"
      withCapture
      onHide={onHide}
      toolbar={
        <div className="d-flex flex-wrap gap-2 align-items-center">
          <Form.Label htmlFor="monthly-report-month" className="mb-0 small fw-semibold">
            Tháng
          </Form.Label>
          <Form.Control
            id="monthly-report-month"
            type="month"
            size="sm"
            value={month}
            onChange={(e) => setMonth(e.target.value)}
            style={{ width: 170 }}
          />
          <Button size="sm" variant="outline-secondary" disabled={!data} onClick={copy}>
            <i className="bi bi-clipboard me-1" aria-hidden="true" />
            Sao chép tổng kết tháng
          </Button>
          {toolbar}
        </div>
      }
      placeholder={
        error ? (
          <ErrorAlert
            error={error}
            onRetry={() => {
              void history.refetch();
              void gradebook.refetch();
            }}
          />
        ) : enabled ? (
          <Loading />
        ) : (
          <span className="text-secondary">Chọn tháng cần xem.</span>
        )
      }
    />
  );
}
