import { useEffect, useRef, useState } from "react";
import { Button, Form, Modal, Spinner } from "react-bootstrap";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { attendanceApi } from "../../services/api";
import { ErrorAlert, Loading } from "../../components/common/Feedback";
import { useToast } from "../../components/common/toast";
import type { HomeworkReport, HomeworkReportStudent } from "../../types/api";
import { averageTone, currentMonth, formatScore10 } from "./ClassScoreReportModal";
import "./classScoreReport.css";

/** yyyy-MM-dd → dd/MM/yyyy. */
function formatDay(date: string): string {
  const [y, m, d] = date.split("-");
  return y && m && d ? `${d}/${m}/${y}` : date;
}

/** Đọc ô điểm cuối tháng: trống = xóa; nhận dấu phẩy; 0–10, tối đa 2 chữ số thập phân. Sai → undefined. */
export function parseFinalScore(text: string): number | null | undefined {
  const t = text.trim().replace(",", ".");
  if (t === "") return null;
  if (!/^\d{1,2}(\.\d{1,2})?$/.test(t)) return undefined;
  const value = Number(t);
  return value >= 0 && value <= 10 ? value : undefined;
}

/**
 * Báo cáo BTVN tháng của lớp: mỗi học sinh một khối (bảng ngày / nội dung / điểm BTVN, ĐTB BTVN), ô điểm cuối tháng giáo viên nhập
 * (lưu khi rời ô hoặc Enter) và điểm tổng kết = (ĐTB BTVN + điểm cuối tháng) ÷ 2. Xếp tổng kết cao → thấp (backend sắp xếp).
 */
export function HomeworkReportModal({ classroomId, classroomName, onHide }: { classroomId: string; classroomName: string; onHide: () => void }) {
  const toast = useToast();
  const [month, setMonth] = useState(currentMonth);
  const [exporting, setExporting] = useState(false);
  const key = ["homework-report", classroomId, month];
  const report = useQuery({
    queryKey: key,
    queryFn: () => attendanceApi.homeworkReport(classroomId, month),
    enabled: /^\d{4}-\d{2}$/.test(month),
  });

  const exportExcel = async () => {
    setExporting(true);
    try {
      await attendanceApi.exportHomeworkReport(classroomId, month);
    } catch (e) {
      toast.error(e);
    } finally {
      setExporting(false);
    }
  };

  const data = report.data;
  const [y, m] = month.split("-");
  const withTotal = data?.students.filter((s) => s.total != null).length ?? 0;

  return (
    <Modal show onHide={onHide} size="xl" scrollable>
      <Modal.Header closeButton>
        <Modal.Title className="h6 mb-0">
          <i className="bi bi-journal-check me-2 text-primary" aria-hidden="true" />
          Báo cáo bài tập về nhà
        </Modal.Title>
      </Modal.Header>
      <Modal.Body className="bg-body-tertiary">
        <div className="d-flex flex-wrap align-items-center gap-2 mb-3">
          <Form.Label htmlFor="homework-report-month" className="mb-0 fw-semibold small">Tháng</Form.Label>
          <Form.Control id="homework-report-month" type="month" size="sm" style={{ width: "11rem" }} value={month} max={currentMonth()} onChange={(e) => setMonth(e.target.value)} />
          <span className="small text-secondary ms-auto">Tổng kết = (ĐTB BTVN + điểm cuối tháng) ÷ 2 · Xếp tổng kết cao → thấp</span>
        </div>

        <div className="score-report">
          <header className="score-report__head">
            <h2 className="score-report__title">Báo cáo bài tập về nhà lớp {data?.classroomName ?? classroomName}</h2>
            <div className="score-report__month">Tháng {m}/{y}</div>
            {data && (
              <div className="score-report__summary">
                <span>Sĩ số: <strong>{data.students.length}</strong></span>
                <span>Đã có tổng kết: <strong>{withTotal}</strong></span>
                <span>Tổng kết TB cả lớp: <strong className={`score-avg ${averageTone(data.classAverage)}`}>{formatScore10(data.classAverage)}</strong></span>
              </div>
            )}
          </header>

          {report.isLoading && <Loading />}
          {report.error && <ErrorAlert error={report.error} />}
          {data && data.students.length === 0 && <div className="text-center text-secondary py-4">Lớp chưa có học sinh.</div>}
          {data?.students.map((s, index) => (
            <StudentBlock key={s.userId} student={s} rank={index + 1} classroomId={classroomId} report={data} queryKey={key} />
          ))}
        </div>
      </Modal.Body>
      <Modal.Footer>
        <span className="small text-secondary me-auto">Nhập điểm cuối tháng rồi bấm Enter hoặc rời ô để lưu. Mở lại báo cáo để xếp lại thứ tự.</span>
        <Button variant="outline-secondary" onClick={onHide}>Đóng</Button>
        <Button variant="success" disabled={!data || exporting} onClick={() => void exportExcel()}>
          {exporting ? <Spinner size="sm" className="me-1" /> : <i className="bi bi-file-earmark-excel me-1" aria-hidden="true" />}
          Xuất Excel
        </Button>
      </Modal.Footer>
    </Modal>
  );
}

function StudentBlock({ student: s, rank, classroomId, report, queryKey }: {
  student: HomeworkReportStudent;
  rank: number;
  classroomId: string;
  report: HomeworkReport;
  queryKey: unknown[];
}) {
  const toast = useToast();
  const queryClient = useQueryClient();
  const [text, setText] = useState(s.finalScore == null ? "" : String(s.finalScore).replace(".", ","));
  useEffect(() => setText(s.finalScore == null ? "" : String(s.finalScore).replace(".", ",")), [s.finalScore]);
  const parsed = parseFinalScore(text);
  const save = useMutation({
    mutationFn: (value: number | null) => attendanceApi.setMonthlyScore(classroomId, report.year, report.month, s.userId, value),
    // Cập nhật tại chỗ, không xếp lại để dòng đang nhập không nhảy chỗ
    onSuccess: (updated) =>
      queryClient.setQueryData<HomeworkReport>(queryKey, (old) =>
        old ? { ...old, students: old.students.map((x) => (x.userId === updated.userId ? updated : x)) } : old),
    onError: (e) => toast.error(e),
  });
  // Enter rồi rời ô (ô bị khóa khi đang lưu) gọi commit 2 lần: chỉ gửi mỗi giá trị một lần
  const sent = useRef<number | null | undefined>(s.finalScore);
  useEffect(() => {
    sent.current = s.finalScore;
  }, [s.finalScore]);
  const commit = () => {
    if (parsed === undefined || parsed === sent.current || save.isPending) return;
    sent.current = parsed;
    save.mutate(parsed, { onError: () => (sent.current = s.finalScore) });
  };

  return (
    <section className="score-student">
      <div className="score-student__info">
        <span className="score-student__rank">{rank}</span>
        <div className="min-w-0">
          <div className="score-student__name">{s.fullName}</div>
          <div className="score-student__user">{s.userName}</div>
        </div>
        <div className="score-student__avg">
          <span className="small text-secondary">Tổng kết</span>
          <span className={`score-avg ${averageTone(s.total)}`}>{formatScore10(s.total)}</span>
        </div>
      </div>
      <table className="score-table">
        <thead>
          <tr>
            <th className="col-stt">STT</th>
            <th className="col-date">Ngày</th>
            <th>Nội dung buổi học</th>
            <th className="col-score">Điểm BTVN</th>
          </tr>
        </thead>
        <tbody>
          {s.items.length === 0 && (
            <tr>
              <td colSpan={4} className="score-table__empty">Chưa có điểm BTVN trong tháng</td>
            </tr>
          )}
          {s.items.map((item, i) => (
            <tr key={item.sessionDate}>
              <td className="col-stt">{i + 1}</td>
              <td className="col-date">{formatDay(item.sessionDate)}</td>
              <td>{item.topic || <span className="text-secondary">—</span>}</td>
              <td className="col-score">{formatScore10(item.score)}</td>
            </tr>
          ))}
        </tbody>
        <tfoot>
          <tr>
            <td colSpan={3} className="text-end">ĐTB BTVN: {formatScore10(s.totalHomework)} ÷ {s.items.length} buổi</td>
            <td className="col-score">{formatScore10(s.homeworkAverage)}</td>
          </tr>
          <tr>
            <td colSpan={3} className="text-end">
              <label htmlFor={`final-${s.userId}`} className="mb-0">Điểm cuối tháng (giáo viên nhập)</label>
            </td>
            <td className="col-score">
              <div className="d-flex align-items-center justify-content-center gap-1">
                <Form.Control
                  id={`final-${s.userId}`}
                  size="sm"
                  inputMode="decimal"
                  className="score-final-input"
                  placeholder="0–10"
                  value={text}
                  isInvalid={parsed === undefined}
                  disabled={save.isPending}
                  onChange={(e) => setText(e.target.value)}
                  onBlur={commit}
                  onKeyDown={(e) => { if (e.key === "Enter") { e.preventDefault(); commit(); } }}
                />
                {save.isPending && <Spinner size="sm" />}
              </div>
            </td>
          </tr>
          <tr className="score-total-row">
            <td colSpan={3} className="text-end">Tổng kết = (ĐTB BTVN + điểm cuối tháng) ÷ 2</td>
            <td className="col-score">
              <span className={`score-avg ${averageTone(s.total)}`}>{formatScore10(s.total)}</span>
            </td>
          </tr>
        </tfoot>
      </table>
    </section>
  );
}
