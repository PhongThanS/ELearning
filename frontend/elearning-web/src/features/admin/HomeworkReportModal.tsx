import { useEffect, useMemo, useRef, useState } from "react";
import { Button, Form, Modal, Spinner } from "react-bootstrap";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { attendanceApi } from "../../services/api";
import { ErrorAlert, Loading } from "../../components/common/Feedback";
import { useToast } from "../../components/common/toast";
import type { HomeworkGrade, HomeworkReport, HomeworkReportStudent } from "../../types/api";
import { currentMonth } from "./ClassScoreReportModal";
import "./homeworkReport.css";

/** Đọc ô KT tháng: trống = xóa; nhận dấu phẩy; 0–10, tối đa 2 chữ số thập phân. Sai → undefined. */
export function parseFinalScore(text: string): number | null | undefined {
  const t = text.trim().replace(",", ".");
  if (t === "") return null;
  if (!/^\d{1,2}(\.\d{1,2})?$/.test(t)) return undefined;
  const value = Number(t);
  return value >= 0 && value <= 10 ? value : undefined;
}

/** Điểm 2 chữ số thập phân, dấu phẩy: 9.5 → "9,50"; null → "—". */
export function formatFixed(value: number | null | undefined): string {
  return value == null ? "—" : value.toFixed(2).replace(".", ",");
}

/** Điểm buổi gọn: 9 → "9", 9.5 → "9,5". */
export function formatShort(value: number): string {
  return String(value).replace(".", ",");
}

/** Tông màu ô điểm buổi: ≥ 8,5 xanh lá, ≥ 7 xanh dương, còn lại vàng; KP (không nộp) đỏ. */
export function scoreTone(value: number | null): "good" | "fair" | "low" | "missing" {
  if (value == null) return "missing";
  if (value >= 8.5) return "good";
  if (value >= 7) return "fair";
  return "low";
}

export const GRADE_LABEL: Record<HomeworkGrade, string> = {
  EXCELLENT: "Xuất sắc",
  GOOD: "Khá",
  PASS: "Đạt",
  WEAK: "Cần cố gắng",
  PENDING: "Chờ KT",
};

const GRADES: HomeworkGrade[] = ["EXCELLENT", "GOOD", "PASS", "WEAK", "PENDING"];

/** Giữ thứ tự dòng hiện có khi lưu KT (dòng đang nhập không nhảy chỗ); dòng mới thêm vào cuối. */
export function keepOrder(students: HomeworkReportStudent[], order: string[]): HomeworkReportStudent[] {
  const index = new Map(order.map((id, i) => [id, i]));
  return [...students].sort((a, b) => (index.get(a.userId) ?? Infinity) - (index.get(b.userId) ?? Infinity));
}

/**
 * Bảng tổng hợp điểm tháng của lớp: điểm BTVN từng buổi (KP = không nộp, tính 0), TB BTVN (1), KT tháng (2) giáo viên nhập ngay
 * trong bảng, TB tháng = ((1) + (2)) ÷ 2, xếp loại và hạng. Xuất Excel cùng bố cục.
 */
export function HomeworkReportModal({ classroomId, classroomName, onHide }: { classroomId: string; classroomName: string; onHide: () => void }) {
  const toast = useToast();
  const [month, setMonth] = useState(currentMonth);
  const [exporting, setExporting] = useState(false);
  const key = useMemo(() => ["homework-report", classroomId, month], [classroomId, month]);
  const report = useQuery({
    queryKey: key,
    queryFn: () => attendanceApi.homeworkReport(classroomId, month),
    enabled: /^\d{4}-\d{2}$/.test(month),
  });
  const data = report.data;

  // Thứ tự hiển thị chốt lúc tải; sau khi nhập KT, bấm "Xếp hạng lại" để theo hạng mới
  const [order, setOrder] = useState<string[] | null>(null);
  useEffect(() => setOrder(null), [month]);
  useEffect(() => {
    if (data && order === null) setOrder(data.students.map((s) => s.userId));
  }, [data, order]);
  const rows = data ? keepOrder(data.students, order ?? data.students.map((s) => s.userId)) : [];
  const reordered = data && order ? data.students.some((s, i) => s.userId !== order[i]) : false;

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

  const [y, m] = month.split("-");
  const done = data?.students.filter((s) => s.finalScore != null).length ?? 0;
  const counts = GRADES.map((g) => [g, data?.students.filter((s) => s.grade === g).length ?? 0] as const);
  const teacher = data?.teacherName ? `GV: ${data.teacherName}${data.teacherUserName ? ` (${data.teacherUserName})` : ""}` : null;

  return (
    <Modal show onHide={onHide} fullscreen="xl-down" dialogClassName="hw-report-dialog" scrollable>
      <Modal.Header closeButton>
        <Modal.Title className="h6 mb-0">
          <i className="bi bi-journal-check me-2 text-primary" aria-hidden="true" />
          Tổng hợp điểm bài tập về nhà
        </Modal.Title>
      </Modal.Header>
      <Modal.Body className="bg-body-tertiary">
        <div className="d-flex flex-wrap align-items-center gap-2 mb-3">
          <Form.Label htmlFor="homework-report-month" className="mb-0 fw-semibold small">Tháng</Form.Label>
          <Form.Control id="homework-report-month" type="month" size="sm" style={{ width: "11rem" }} value={month} max={currentMonth()} onChange={(e) => setMonth(e.target.value)} />
          <span className="small text-secondary ms-auto">
            KP = không nộp (tính 0 điểm) · Xuất sắc ≥ 8,5 · Khá ≥ 7 · Đạt ≥ 5 · Nhập KT tháng rồi Enter hoặc rời ô để lưu
          </span>
        </div>

        <div className="hw-report">
          <header className="hw-report__head">
            <div className="min-w-0">
              <h2 className="hw-report__title">Báo cáo tổng hợp điểm lớp {data?.classroomName ?? classroomName}</h2>
              <div className="hw-report__sub">
                {[`Tháng ${m}/${y}`, teacher, data ? `Hoàn thành KT: ${done}/${data.students.length} HS` : null].filter(Boolean).join(" • ")}
              </div>
            </div>
            <span className="hw-report__badge">Tổng hợp điểm tháng</span>
          </header>

          {data && (
            <div className="hw-report__pills">
              {counts.map(([g, n]) => (
                <span key={g} className={`hw-pill grade-${g.toLowerCase()}`}>{GRADE_LABEL[g]}: {n}</span>
              ))}
              {reordered && (
                <Button size="sm" variant="outline-primary" className="ms-auto" onClick={() => setOrder(data.students.map((s) => s.userId))}>
                  <i className="bi bi-sort-numeric-down me-1" aria-hidden="true" />
                  Xếp hạng lại
                </Button>
              )}
            </div>
          )}

          {report.isLoading && <Loading />}
          {report.error && <ErrorAlert error={report.error} />}
          {data && data.students.length === 0 && <div className="text-center text-secondary py-4">Lớp chưa có học sinh.</div>}
          {data && data.students.length > 0 && (
            <div className="hw-table-wrap">
              <table className="hw-table">
                <thead>
                  <tr>
                    <th rowSpan={2} className="col-rank">Hạng</th>
                    <th rowSpan={2} className="col-student">Học sinh</th>
                    {data.sessions.length > 0 && <th colSpan={data.sessions.length} className="group">Điểm BTVN từng buổi (báo cáo ngày)</th>}
                    <th colSpan={4} className="group is-summary">Tổng hợp cuối tháng</th>
                  </tr>
                  <tr>
                    {data.sessions.map((s, i) => (
                      <th key={s.sessionDate} className="col-session" title={s.topic ?? undefined}>
                        B{i + 1}
                        <small>{s.sessionDate.slice(8, 10)}/{s.sessionDate.slice(5, 7)}</small>
                      </th>
                    ))}
                    <th className="col-sum is-summary">TB BTVN<small>(1)</small></th>
                    <th className="col-kt is-summary">KT Tháng<small>(2)</small></th>
                    <th className="col-sum is-summary">TB Tháng<small>((1)+(2))/2</small></th>
                    <th className="col-grade is-summary">Xếp loại</th>
                  </tr>
                </thead>
                <tbody>
                  {rows.map((s) => (
                    <StudentRow key={s.userId} student={s} sessionCount={data.sessions.length} classroomId={classroomId} report={data} queryKey={key} />
                  ))}
                </tbody>
              </table>
            </div>
          )}
        </div>
      </Modal.Body>
      <Modal.Footer>
        <Button variant="outline-secondary" onClick={onHide}>Đóng</Button>
        <Button
          variant="success"
          disabled={!data || exporting}
          onClick={() => void exportExcel()}
        >
          {exporting ? <Spinner size="sm" className="me-1" /> : <i className="bi bi-file-earmark-excel me-1" aria-hidden="true" />}
          Xuất Excel
        </Button>
      </Modal.Footer>
    </Modal>
  );
}

function StudentRow({ student: s, sessionCount, classroomId, report, queryKey }: {
  student: HomeworkReportStudent;
  sessionCount: number;
  classroomId: string;
  report: HomeworkReport;
  queryKey: unknown[];
}) {
  const toast = useToast();
  const queryClient = useQueryClient();
  const shown = s.finalScore == null ? "" : String(s.finalScore).replace(".", ",");
  const [text, setText] = useState(shown);
  useEffect(() => setText(shown), [shown]);
  const parsed = parseFinalScore(text);
  // Enter rồi rời ô (ô bị khóa khi đang lưu) gọi commit 2 lần: chỉ gửi mỗi giá trị một lần
  const sent = useRef<number | null | undefined>(s.finalScore);
  useEffect(() => {
    sent.current = s.finalScore;
  }, [s.finalScore]);
  const save = useMutation({
    mutationFn: (value: number | null) => attendanceApi.setMonthlyScore(classroomId, report.year, report.month, s.userId, value),
    onSuccess: (updated) => queryClient.setQueryData<HomeworkReport>(queryKey, updated),
    onError: (e) => {
      sent.current = s.finalScore;
      toast.error(e);
    },
  });
  const commit = () => {
    if (parsed === undefined || parsed === sent.current || save.isPending) return;
    sent.current = parsed;
    save.mutate(parsed);
  };

  const podium = s.total != null && s.rank <= 3;
  const contact = [s.parentName, s.parentPhone].filter(Boolean).join(" - ");
  const grade = s.grade.toLowerCase();

  return (
    <tr className={podium ? "is-podium" : undefined}>
      <td className="col-rank">
        {podium ? (
          <span className={`hw-medal rank-${s.rank}`}>
            <i className="bi bi-award-fill" aria-hidden="true" />
            {s.rank}
          </span>
        ) : (
          <span className="text-secondary">{s.rank}.</span>
        )}
      </td>
      <td className="col-student">
        <div className="hw-name">{s.fullName}</div>
        <div className="hw-meta">
          Nộp {s.submittedCount}/{sessionCount} buổi
          {contact && <> · {contact}</>}
        </div>
      </td>
      {s.scores.map((score, i) => (
        <td key={i} className={`col-session tone-${scoreTone(score)}`} title={score == null ? "Không nộp" : undefined}>
          {score == null ? "KP" : formatShort(score)}
        </td>
      ))}
      <td className={`col-sum is-summary grade-text-${grade}`}>{formatFixed(s.homeworkAverage)}</td>
      <td className="col-kt is-summary">
        <div className="d-flex align-items-center justify-content-center gap-1">
          <Form.Control
            size="sm"
            inputMode="decimal"
            className="hw-kt-input"
            placeholder="—"
            aria-label={`KT tháng của ${s.fullName}`}
            value={text}
            isInvalid={parsed === undefined}
            disabled={save.isPending}
            onChange={(e) => setText(e.target.value)}
            onBlur={commit}
            onKeyDown={(e) => {
              if (e.key === "Enter") {
                e.preventDefault();
                commit();
              }
            }}
          />
          {save.isPending && <Spinner size="sm" />}
        </div>
      </td>
      <td className={`col-sum is-summary hw-total grade-text-${grade}`}>{formatFixed(s.total)}</td>
      <td className={`col-grade is-summary grade-text-${grade}`}>{GRADE_LABEL[s.grade]}</td>
    </tr>
  );
}
