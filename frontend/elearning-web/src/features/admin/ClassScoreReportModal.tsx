import { useState } from "react";
import { Button, Form, Modal, Spinner } from "react-bootstrap";
import { useQuery } from "@tanstack/react-query";
import { classesApi } from "../../services/api";
import { ErrorAlert, Loading } from "../../components/common/Feedback";
import { useToast } from "../../components/common/toast";
import type { ClassScoreStudent } from "../../types/api";
import "./classScoreReport.css";

/** Tháng hiện tại theo giờ máy, dạng yyyy-MM (giá trị của ô chọn tháng). */
export function currentMonth(now = new Date()): string {
  return `${now.getFullYear()}-${String(now.getMonth() + 1).padStart(2, "0")}`;
}

/** Điểm thang 10, 2 chữ số thập phân, dấu phẩy: 8.5 → "8,50". */
export function formatScore10(value: number | null | undefined): string {
  return value == null ? "—" : value.toFixed(2).replace(".", ",");
}

/** yyyy-MM-dd → dd/MM/yyyy. */
function formatDay(date: string): string {
  const [y, m, d] = date.split("-");
  return y && m && d ? `${d}/${m}/${y}` : date;
}

/** Màu ĐTB: ≥ 8 xanh lá, ≥ 6.5 xanh ngọc, ≥ 5 vàng, dưới 5 đỏ. */
export function averageTone(value: number | null): string {
  if (value == null) return "is-none";
  if (value >= 8) return "is-good";
  if (value >= 6.5) return "is-fair";
  if (value >= 5) return "is-mid";
  return "is-low";
}

/**
 * Báo cáo điểm trung bình tháng của lớp: chọn tháng → tiêu đề, tháng; mỗi học sinh một khối (thông tin, bảng ngày / đề / điểm,
 * dòng tổng kết = tổng điểm / số bài). Học sinh xếp ĐTB cao → thấp (backend sắp xếp). Xuất Excel cùng nội dung.
 */
export function ClassScoreReportModal({ classroomId, classroomName, onHide }: { classroomId: string; classroomName: string; onHide: () => void }) {
  const toast = useToast();
  const [month, setMonth] = useState(currentMonth);
  const [exporting, setExporting] = useState(false);
  const report = useQuery({
    queryKey: ["class-score-report", classroomId, month],
    queryFn: () => classesApi.scoreReport(classroomId, month),
    enabled: /^\d{4}-\d{2}$/.test(month),
  });

  const exportExcel = async () => {
    setExporting(true);
    try {
      await classesApi.exportScoreReport(classroomId, month);
    } catch (e) {
      toast.error(e);
    } finally {
      setExporting(false);
    }
  };

  const data = report.data;
  const [y, m] = month.split("-");
  const withScores = data?.students.filter((s) => s.average10 != null).length ?? 0;

  return (
    <Modal show onHide={onHide} size="xl" scrollable>
      <Modal.Header closeButton>
        <Modal.Title className="h6 mb-0">
          <i className="bi bi-bar-chart-line me-2 text-primary" aria-hidden="true" />
          Báo cáo điểm trung bình
        </Modal.Title>
      </Modal.Header>
      <Modal.Body className="bg-body-tertiary">
        <div className="d-flex flex-wrap align-items-center gap-2 mb-3">
          <Form.Label htmlFor="score-report-month" className="mb-0 fw-semibold small">Tháng</Form.Label>
          <Form.Control id="score-report-month" type="month" size="sm" style={{ width: "11rem" }} value={month} max={currentMonth()} onChange={(e) => setMonth(e.target.value)} />
          <span className="small text-secondary ms-auto">Điểm quy về thang 10 · ĐTB = tổng điểm các bài ÷ số bài · Xếp ĐTB cao → thấp</span>
        </div>

        <div className="score-report">
          <header className="score-report__head">
            <h2 className="score-report__title">Báo cáo điểm trung bình lớp {data?.classroomName ?? classroomName}</h2>
            <div className="score-report__month">Tháng {m}/{y}</div>
            {data && (
              <div className="score-report__summary">
                <span>Sĩ số: <strong>{data.students.length}</strong></span>
                <span>Có điểm: <strong>{withScores}</strong></span>
                <span>ĐTB cả lớp: <strong className={`score-avg ${averageTone(data.classAverage10)}`}>{formatScore10(data.classAverage10)}</strong></span>
              </div>
            )}
          </header>

          {report.isLoading && <Loading />}
          {report.error && <ErrorAlert error={report.error} />}
          {data && data.students.length === 0 && <div className="text-center text-secondary py-4">Lớp chưa có học sinh.</div>}
          {data?.students.map((s, index) => <StudentBlock key={s.userId} student={s} rank={index + 1} />)}
        </div>
      </Modal.Body>
      <Modal.Footer>
        <Button variant="outline-secondary" onClick={onHide}>Đóng</Button>
        <Button variant="success" disabled={!data || exporting} onClick={() => void exportExcel()}>
          {exporting ? <Spinner size="sm" className="me-1" /> : <i className="bi bi-file-earmark-excel me-1" aria-hidden="true" />}
          Xuất Excel
        </Button>
      </Modal.Footer>
    </Modal>
  );
}

function StudentBlock({ student: s, rank }: { student: ClassScoreStudent; rank: number }) {
  return (
    <section className="score-student">
      <div className="score-student__info">
        <span className="score-student__rank">{rank}</span>
        <div className="min-w-0">
          <div className="score-student__name">{s.fullName}</div>
          <div className="score-student__user">{s.userName}</div>
        </div>
        <div className="score-student__avg">
          <span className="small text-secondary">ĐTB</span>
          <span className={`score-avg ${averageTone(s.average10)}`}>{formatScore10(s.average10)}</span>
        </div>
      </div>
      <table className="score-table">
        <thead>
          <tr>
            <th className="col-stt">STT</th>
            <th className="col-date">Ngày làm</th>
            <th>Đề thi đã làm</th>
            <th className="col-score">Điểm</th>
          </tr>
        </thead>
        <tbody>
          {s.items.length === 0 && (
            <tr>
              <td colSpan={4} className="score-table__empty">Chưa làm đề nào trong tháng</td>
            </tr>
          )}
          {s.items.map((item, i) => (
            <tr key={item.attemptId}>
              <td className="col-stt">{i + 1}</td>
              <td className="col-date">{formatDay(item.submittedDate)}</td>
              <td>
                {item.examName} <span className="text-secondary small">({item.examCode})</span>
              </td>
              <td className="col-score">
                {item.pendingManual ? (
                  <span className="score-pending" title="Còn câu tự luận chờ chấm: chưa tính vào điểm trung bình">Chờ chấm</span>
                ) : (
                  <span title={`${item.totalScore} / ${item.maxScore} điểm`}>{formatScore10(item.score10)}</span>
                )}
              </td>
            </tr>
          ))}
        </tbody>
        <tfoot>
          <tr>
            <td colSpan={3} className="text-end">
              Tổng kết: {formatScore10(s.totalScore10)} ÷ {s.countedExams} bài
            </td>
            <td className="col-score">
              <span className={`score-avg ${averageTone(s.average10)}`}>{formatScore10(s.average10)}</span>
            </td>
          </tr>
        </tfoot>
      </table>
    </section>
  );
}
