import { useMemo, useState } from "react";
import { Button, Form, Modal, Spinner } from "react-bootstrap";
import { useToast } from "../../components/common/toast";
import {
  ALL_SCORE_COLUMNS,
  canvasToBlob,
  copyImage,
  downloadImage,
  formatReportDate,
  formatReportScore,
  mergeCommentCells,
  orderReportRows,
  renderDailyReport,
  splitVietnameseName,
  type CommentCell,
  type DailyReportInfo,
  type DailyReportRow,
  REPORT_ATTENDANCE_COLORS,
  reportFullName,
  type ReportColumnOptions,
} from "./dailyReport";
import { statusLabel } from "./attendanceLogic";
import type { AttendanceStatus } from "../../types/api";

const COLUMNS_KEY = "daily-report-columns";

/** Lựa chọn cột điểm lần trước (localStorage); không đọc được thì hiện cả hai cột. */
function loadColumnOptions(): ReportColumnOptions {
  try {
    const saved = JSON.parse(localStorage.getItem(COLUMNS_KEY) ?? "null") as Partial<ReportColumnOptions> | null;
    return {
      showHomework: saved?.showHomework ?? ALL_SCORE_COLUMNS.showHomework,
      showAssessment: saved?.showAssessment ?? ALL_SCORE_COLUMNS.showAssessment,
    };
  } catch {
    return ALL_SCORE_COLUMNS;
  }
}

function saveColumnOptions(options: ReportColumnOptions) {
  try {
    localStorage.setItem(COLUMNS_KEY, JSON.stringify(options));
  } catch {
    // Trình duyệt chặn lưu: chỉ không nhớ được lựa chọn
  }
}

export interface DailyReportStudent {
  studentId: string;
  fullName: string;
  inClass: boolean;
  /** Trạng thái điểm danh buổi này; null = chưa điểm danh (không đưa vào báo cáo). */
  status: AttendanceStatus | null;
  homeworkScore: number | null;
  /** Điểm KTĐG buổi này. */
  assessmentScore?: number | null;
  /** Nhận xét chung của nhóm học sinh thuộc về. */
  groupComment: string | null;
  /** Nhận xét riêng của học sinh. */
  note: string | null;
  /** Phân loại 1..5 (D-47): gộp ô nhận xét chung theo nhóm. */
  level?: number | null;
}

/**
 * Báo cáo học tập ngày (mẫu bảng gửi phụ huynh): nội dung, BTVN, hạn nộp, chú ý + bảng điểm BTVN và nhận xét.
 * Nút máy ảnh cuối mỗi dòng chụp ảnh riêng học sinh đó (kèm phần đầu báo cáo); "Chụp toàn bộ" chụp cả lớp.
 * Ảnh được chép vào bộ nhớ tạm để dán thẳng vào Zalo; trình duyệt không cho chép thì tải file PNG.
 */
export function DailyReportModal({
  show,
  onHide,
  className,
  date,
  notes,
  onNotes,
  students,
}: {
  show: boolean;
  onHide: () => void;
  className: string;
  date: string;
  notes: { topic: string; nextHomework: string; deadline: string; parentNote: string };
  onNotes: (patch: Partial<{ topic: string; nextHomework: string; deadline: string; parentNote: string }>) => void;
  students: DailyReportStudent[];
}) {
  const toast = useToast();
  const [sortByScore, setSortByScore] = useState(true);
  const [onlyScored, setOnlyScored] = useState(false);
  // Cột điểm hiện trên báo cáo: nhớ theo trình duyệt (lần sau mở lại giữ lựa chọn)
  const [columns, setColumns] = useState<ReportColumnOptions>(loadColumnOptions);
  const setColumn = (patch: Partial<ReportColumnOptions>) =>
    setColumns((prev) => {
      const next = { ...prev, ...patch };
      saveColumnOptions(next);
      return next;
    });
  const [busy, setBusy] = useState<string | null>(null);

  const rows = useMemo<DailyReportRow[]>(() => {
    const base = students
      // Chưa điểm danh thì không ghi vào báo cáo
      .filter((s) => s.inClass && s.status !== null && (!onlyScored || s.homeworkScore !== null))
      .map((s) => {
        const [lastName, firstName] = splitVietnameseName(s.fullName);
        return {
          key: s.studentId,
          order: 0,
          lastName,
          firstName,
          score: s.homeworkScore,
          assessmentScore: s.assessmentScore ?? null,
          attendance: statusLabel(s.status),
          attendanceColor: s.status ? REPORT_ATTENDANCE_COLORS[s.status] : undefined,
          level: s.level ?? null,
          groupComment: s.groupComment ?? "",
          ownComment: s.note ?? "",
        };
      });
    return orderReportRows(base, sortByScore).map((r, i) => ({ ...r, order: i + 1 }));
  }, [students, sortByScore, onlyScored]);
  const commentCells = useMemo(() => mergeCommentCells(rows), [rows]);

  const info: DailyReportInfo = {
    date,
    className,
    topic: notes.topic,
    homework: notes.nextHomework,
    deadline: notes.deadline,
    attention: notes.parentNote,
  };

  const capture = async (target: DailyReportRow | null) => {
    const id = target?.key ?? "all";
    setBusy(id);
    try {
      const canvas = await renderDailyReport(info, target ? [target] : rows, columns);
      const blob = await canvasToBlob(canvas);
      const who = target ? `${target.lastName} ${target.firstName}`.trim() : "cả lớp";
      if (await copyImage(blob)) {
        toast.success(`Đã chụp ảnh ${who} — dán (Ctrl+V) vào Zalo để gửi.`);
      } else {
        downloadImage(blob, fileName(target));
        toast.info(`Trình duyệt không cho chép ảnh, đã tải ảnh ${who} về máy.`);
      }
    } catch (e) {
      toast.error(e);
    } finally {
      setBusy(null);
    }
  };

  const download = async () => {
    setBusy("download");
    try {
      downloadImage(await canvasToBlob(await renderDailyReport(info, rows, columns)), fileName(null));
    } catch (e) {
      toast.error(e);
    } finally {
      setBusy(null);
    }
  };

  const fileName = (target: DailyReportRow | null) =>
    `bao-cao-${date}${target ? `-${`${target.lastName} ${target.firstName}`.trim().replace(/\s+/g, "-")}` : ""}.png`;

  return (
    <Modal show={show} onHide={onHide} size="xl" centered scrollable>
      <Modal.Header closeButton>
        <Modal.Title as="h2" className="h5">
          <i className="bi bi-file-earmark-image me-2" aria-hidden="true" />
          Báo cáo học tập ngày
        </Modal.Title>
      </Modal.Header>
      <Modal.Body className="bg-body-tertiary">
        <div className="d-flex flex-wrap gap-3 align-items-center mb-3">
          <Form.Check id="daily-report-sort" label="Xếp điểm cao → thấp" checked={sortByScore} onChange={(e) => setSortByScore(e.target.checked)} />
          <Form.Check id="daily-report-scored" label="Chỉ học sinh có điểm" checked={onlyScored} onChange={(e) => setOnlyScored(e.target.checked)} />
          <Form.Check
            id="daily-report-show-homework"
            label="Hiển thị cột điểm BTVN"
            checked={columns.showHomework}
            onChange={(e) => setColumn({ showHomework: e.target.checked })}
          />
          <Form.Check
            id="daily-report-show-assessment"
            label="Hiển thị cột điểm KTĐG"
            checked={columns.showAssessment}
            onChange={(e) => setColumn({ showAssessment: e.target.checked })}
          />
          <span className="small text-secondary ms-auto">Sửa trực tiếp các ô nội dung bên dưới; nội dung, BTVN, hạn nộp và chú ý được lưu vào buổi điểm danh.</span>
        </div>

        <div className="daily-report">
          <h3 className="daily-report-title">BÁO CÁO HỌC TẬP NGÀY {formatReportDate(date)}</h3>
          {className && <div className="daily-report-class">Lớp {className}</div>}
          <div className="daily-report-info">
            <label htmlFor="dr-topic" className="text-danger-emphasis">NỘI DUNG:</label>
            <input id="dr-topic" className="daily-report-input is-topic" value={notes.topic} placeholder="VD: Tích vô hướng của hai vector" onChange={(e) => onNotes({ topic: e.target.value })} />
            <label htmlFor="dr-homework">BTVN:</label>
            <input id="dr-homework" className="daily-report-input" value={notes.nextHomework} placeholder="VD: Hoàn thành phiếu bài tập số 5" onChange={(e) => onNotes({ nextHomework: e.target.value })} />
            <label htmlFor="dr-deadline">HẠN NỘP:</label>
            <input id="dr-deadline" className="daily-report-input" value={notes.deadline} placeholder="VD: 18h30 Thứ 7 tuần sau" onChange={(e) => onNotes({ deadline: e.target.value })} />
            <label htmlFor="dr-attention" className="is-green">CHÚ Ý:</label>
            <input id="dr-attention" className="daily-report-input" value={notes.parentNote} placeholder="Ghi chú cho phụ huynh (nếu có)" onChange={(e) => onNotes({ parentNote: e.target.value })} />
          </div>

          <div className="daily-report-table-wrap">
            <table className="daily-report-table">
              <thead>
                <tr>
                  <th style={{ width: 56 }}>STT</th>
                  <th style={{ width: 280 }}>HỌ VÀ TÊN</th>
                  <th style={{ width: 130 }}>ĐIỂM DANH</th>
                  {columns.showHomework && <th style={{ width: 110 }}>ĐIỂM BTVN</th>}
                  {columns.showAssessment && <th style={{ width: 110 }}>ĐIỂM KTĐG</th>}
                  <th>NHẬN XÉT</th>
                  <th style={{ width: 56 }} aria-label="Chụp ảnh dòng" />
                </tr>
              </thead>
              <tbody>
                {rows.length === 0 && (
                  <tr>
                    <td colSpan={5 + Number(columns.showHomework) + Number(columns.showAssessment)} className="text-center text-secondary py-4">
                      Chưa có học sinh nào được điểm danh để báo cáo.
                    </td>
                  </tr>
                )}
                {rows.map((r, index) => (
                  <tr key={r.key}>
                    <td className="text-center fw-bold">{r.order}</td>
                    <td className="fw-bold">{reportFullName(r)}</td>
                    <td className="text-center fw-bold" style={{ color: r.attendanceColor }}>
                      {r.attendance}
                    </td>
                    {columns.showHomework && <td className="text-center fw-bold">{formatReportScore(r.score)}</td>}
                    {columns.showAssessment && <td className="text-center fw-bold">{formatReportScore(r.assessmentScore ?? null)}</td>}
                    {commentCells[index] && <CommentTd cell={commentCells[index]} />}
                    <td className="text-center">
                      <Button
                        size="sm"
                        variant="outline-secondary"
                        className="daily-report-shot"
                        disabled={busy !== null}
                        onClick={() => void capture(r)}
                        title={`Chụp ảnh dòng của ${r.lastName} ${r.firstName}`}
                        aria-label={`Chụp ảnh dòng của ${r.lastName} ${r.firstName}`}
                      >
                        {busy === r.key ? <Spinner size="sm" /> : <i className="bi bi-camera" aria-hidden="true" />}
                      </Button>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </div>
      </Modal.Body>
      <Modal.Footer>
        <span className="small text-secondary me-auto">Ảnh được chép vào bộ nhớ tạm: mở Zalo và nhấn Ctrl+V để gửi.</span>
        <Button variant="outline-secondary" disabled={busy !== null || rows.length === 0} onClick={() => void download()}>
          {busy === "download" ? <Spinner size="sm" className="me-1" /> : <i className="bi bi-download me-1" aria-hidden="true" />}
          Tải ảnh PNG
        </Button>
        <Button disabled={busy !== null || rows.length === 0} onClick={() => void capture(null)}>
          {busy === "all" ? <Spinner size="sm" className="me-1" /> : <i className="bi bi-camera me-1" aria-hidden="true" />}
          Chụp toàn bộ
        </Button>
      </Modal.Footer>
    </Modal>
  );
}

/** Ô nhận xét: gộp nhiều học sinh cùng nhóm (rowSpan) hoặc tách "Nhận xét chung" / "Nhận xét riêng". */
function CommentTd({ cell }: { cell: CommentCell }) {
  return (
    <td rowSpan={cell.rowSpan} className={`daily-report-comment${cell.rowSpan > 1 ? " is-merged" : ""}`}>
      {cell.parts.map((p, i) => (
        <div key={i} className={i > 0 ? "mt-1" : undefined}>
          {p.label && <div className="fw-bold">• {p.label}</div>}
          <div>{p.text}</div>
        </div>
      ))}
    </td>
  );
}
