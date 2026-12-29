import { useMemo, useState } from "react";
import { Form } from "react-bootstrap";
import { useTranslation } from "react-i18next";
import { AutoGrowTextarea } from "../../components/common/AutoGrowTextarea";
import { ReportFrame, RowMarkButton } from "../../components/report/ReportFrame";
import { useRowRange } from "../../components/report/rowRange";
import type { AttendanceStatus } from "../../types/api";
import {
  ALL_SCORE_COLUMNS,
  REPORT_ATTENDANCE_COLORS,
  formatReportDate,
  formatReportScore,
  mergeCommentCells,
  orderReportRows,
  renderDailyReport,
  reportFullName,
  splitVietnameseName,
  type CommentCell,
  type DailyReportInfo,
  type DailyReportRow,
  type ReportColumnOptions,
} from "./dailyReport";
import { statusLabel } from "./attendanceLogic";
import "./dailyReport.css";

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
  /** Trạng thái điểm danh buổi này; null = chưa điểm danh (vẫn có dòng, ghi "Chưa điểm danh"). */
  status: AttendanceStatus | null;
  homeworkScore: number | null;
  /** Điểm KTĐG buổi này. */
  assessmentScore?: number | null;
  /** Nhận xét chung của nhóm học sinh thuộc về. */
  groupComment: string | null;
  /** Nhận xét riêng được phép in; buổi cũ của học sinh đã chọn nhóm thì màn gọi truyền null (D-55). */
  note: string | null;
  /** Phân loại 1..5 (D-47): gộp ô nhận xét chung theo nhóm. */
  level?: number | null;
}

type SessionNotes = { topic: string; nextHomework: string; deadline: string; parentNote: string };

interface DailyReportProps {
  onHide: () => void;
  className: string;
  date: string;
  notes: SessionNotes;
  onNotes: (patch: Partial<SessionNotes>) => void;
  students: DailyReportStudent[];
}

/**
 * Báo cáo học tập ngày gộp nhóm (D-76, D-77): nội dung, BTVN và bảng điểm, nhận xét. Bấm cột CHỌN để đánh dấu dòng đầu / dòng cuối
 * rồi chụp riêng đoạn đó, hoặc chụp toàn bộ. Ảnh chép vào bộ nhớ tạm để dán vào Zalo; trình duyệt không cho chép thì tải PNG.
 */
export function DailyReportModal({ show, ...props }: DailyReportProps & { show: boolean }) {
  return show ? <DailyReport {...props} /> : null;
}

function DailyReport({ onHide, className, date, notes, onNotes, students }: DailyReportProps) {
  const { t } = useTranslation();
  const selection = useRowRange();
  const [sortByScore, setSortByScore] = useState(true);
  const [onlyScored, setOnlyScored] = useState(false);
  const [onlyMarked, setOnlyMarked] = useState(false);
  // Hạn nộp, chú ý chỉ có dòng khi đang có dữ liệu; tính một lần lúc mở để ô không biến mất khi đang xóa chữ
  const [extra] = useState(() => ({ deadline: notes.deadline.trim() !== "", attention: notes.parentNote.trim() !== "" }));
  // Cột điểm hiện trên báo cáo: nhớ theo trình duyệt (lần sau mở lại giữ lựa chọn)
  const [columns, setColumns] = useState<ReportColumnOptions>(loadColumnOptions);
  const setColumn = (patch: Partial<ReportColumnOptions>) => {
    const next = { ...columns, ...patch };
    setColumns(next);
    saveColumnOptions(next);
  };

  const rows = useMemo<DailyReportRow[]>(() => {
    const base = students
      .filter(
        (s) =>
          s.inClass && (!onlyMarked || s.status !== null) && (!onlyScored || s.homeworkScore !== null || s.assessmentScore != null),
      )
      .map((s) => {
        const [lastName, firstName] = splitVietnameseName(s.fullName);
        return {
          key: s.studentId,
          order: 0,
          lastName,
          firstName,
          score: s.homeworkScore,
          assessmentScore: s.assessmentScore ?? null,
          attendance: s.status ? statusLabel(s.status) : "Chưa điểm danh",
          attendanceColor: REPORT_ATTENDANCE_COLORS[s.status ?? "NONE"],
          level: s.level ?? null,
          groupComment: s.groupComment ?? "",
          ownComment: s.note ?? "",
        };
      });
    return orderReportRows(base, sortByScore).map((r, i) => ({ ...r, order: i + 1 }));
  }, [students, sortByScore, onlyScored, onlyMarked]);

  const info: DailyReportInfo = {
    date,
    className,
    topic: notes.topic,
    homework: notes.nextHomework,
    deadline: notes.deadline,
    attention: notes.parentNote,
  };

  const field = (id: string, label: string, key: keyof SessionNotes, maxLength: number, placeholder: string, extraClass = "") => (
    <>
      <label className="k" htmlFor={id}>
        {label}
      </label>
      <AutoGrowTextarea
        id={id}
        rows={1}
        className={`gr-ed ${extraClass}`}
        maxLength={maxLength}
        value={notes[key]}
        placeholder={placeholder}
        // Mỗi ô là một dòng của buổi học: không cho xuống dòng, giống ô nhập ở trang Điểm danh
        onKeyDown={(e) => e.key === "Enter" && e.preventDefault()}
        onChange={(e) => onNotes({ [key]: e.target.value.replace(/\r?\n/g, " ") })}
      />
    </>
  );

  return (
    <ReportFrame
      title="Báo cáo học tập ngày"
      icon="bi-file-earmark-image"
      onHide={onHide}
      selection={selection}
      rowCount={rows.length}
      captureDisabled={rows.length === 0}
      fileName={`bao-cao-hoc-tap-${className.trim().replace(/\s+/g, "-")}-${date}`}
      render={(range) => renderDailyReport(info, range ? rows.slice(range.from, range.to + 1) : rows, columns)}
      hint="Sửa trực tiếp các ô nội dung bên dưới; nội dung và BTVN được lưu vào buổi điểm danh."
      options={
        <>
          <Form.Check
            id="daily-report-sort"
            label="Xếp điểm cao → thấp"
            checked={sortByScore}
            onChange={(e) => {
              setSortByScore(e.target.checked);
              selection.clear();
            }}
          />
          <Form.Check
            id="daily-report-marked"
            label="Chỉ học sinh đã điểm danh"
            checked={onlyMarked}
            onChange={(e) => {
              setOnlyMarked(e.target.checked);
              selection.clear();
            }}
          />
          <Form.Check
            id="daily-report-scored"
            label="Chỉ học sinh có điểm"
            checked={onlyScored}
            onChange={(e) => {
              setOnlyScored(e.target.checked);
              selection.clear();
            }}
          />
          <Form.Check
            id="daily-report-show-assessment"
            label="Hiển thị cột điểm KTĐG"
            checked={columns.showAssessment}
            onChange={(e) => setColumn({ showAssessment: e.target.checked })}
          />
          <Form.Check
            id="daily-report-show-homework"
            label="Hiển thị cột điểm BTVN"
            checked={columns.showHomework}
            onChange={(e) => setColumn({ showHomework: e.target.checked })}
          />
        </>
      }
    >
      {({ preview }) => {
        const shown = preview ? rows.slice(preview.from, preview.to + 1) : rows;
        // Tính ô gộp trên đúng các dòng đang hiện: đoạn xem trước chỉ nêu tên học sinh trong đoạn
        const cells = mergeCommentCells(shown);
        const columnCount = 5 + Number(columns.showHomework) + Number(columns.showAssessment);
        return (
          <>
            <div className="gr-title">
              <h2>BÁO CÁO HỌC TẬP NGÀY {formatReportDate(date)}</h2>
              {className && <div>Lớp {className}</div>}
            </div>
            <div className="gr-info">
              {field("dr-topic", "NỘI DUNG:", "topic", 500, "Nội dung buổi học", "is-topic")}
              {field("dr-homework", "BTVN:", "nextHomework", 1000, "Bài tập về nhà")}
              {extra.deadline && field("dr-deadline", "HẠN NỘP:", "deadline", 200, "VD: 18h30 Thứ 7 tuần sau")}
              {extra.attention && field("dr-attention", "CHÚ Ý:", "parentNote", 1000, "Ghi chú cho phụ huynh (nếu có)")}
            </div>
            <table className="rpt-t gr-t">
              <thead>
                <tr>
                  <th style={{ width: 56 }}>STT</th>
                  <th style={{ width: 230 }}>HỌ VÀ TÊN</th>
                  <th style={{ width: 120 }}>ĐIỂM DANH</th>
                  {columns.showAssessment && <th style={{ width: 110 }}>ĐIỂM KTĐG</th>}
                  {columns.showHomework && <th style={{ width: 110 }}>ĐIỂM BTVN</th>}
                  <th>NHẬN XÉT</th>
                  {!preview && <th style={{ width: 70 }}>{t("report.select").toUpperCase()}</th>}
                </tr>
              </thead>
              <tbody>
                {shown.length === 0 && (
                  <tr>
                    <td colSpan={columnCount} className="text-secondary py-4">
                      Không có học sinh nào khớp lựa chọn.
                    </td>
                  </tr>
                )}
                {shown.map((r, i) => (
                  <tr key={r.key} className={!preview && selection.contains(i) ? "gr-sel" : undefined}>
                    <td>
                      <b>{r.order}</b>
                    </td>
                    <td className="l">
                      <b>{reportFullName(r)}</b>
                    </td>
                    <td>
                      <b style={{ color: r.attendanceColor }}>{r.attendance}</b>
                    </td>
                    {columns.showAssessment && (
                      <td>
                        <b>{formatReportScore(r.assessmentScore ?? null)}</b>
                      </td>
                    )}
                    {columns.showHomework && (
                      <td>
                        <b>{formatReportScore(r.score)}</b>
                      </td>
                    )}
                    {cells[i] && <CommentTd cell={cells[i]} />}
                    {!preview && (
                      <td>
                        <RowMarkButton selection={selection} row={i} />
                      </td>
                    )}
                  </tr>
                ))}
              </tbody>
            </table>
          </>
        );
      }}
    </ReportFrame>
  );
}

/** Ô nhận xét: một mục thì ghi thẳng; nhiều mục thì "Tên: nhận xét riêng" từng em rồi nhận xét chung của nhóm. */
function CommentTd({ cell }: { cell: CommentCell }) {
  return (
    <td rowSpan={cell.rowSpan} className="l note">
      {cell.items.length > 1 ? (
        <ul className="gr-ul">
          {cell.items.map((item, i) => (
            <li key={i}>
              {item.name && <b>{item.name}: </b>}
              {item.text}
            </li>
          ))}
        </ul>
      ) : (
        cell.items[0]?.text
      )}
    </td>
  );
}
