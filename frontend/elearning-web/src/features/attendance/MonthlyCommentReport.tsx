import { useState, type CSSProperties, type ReactNode } from "react";
import { Button, Modal, Spinner } from "react-bootstrap";
import { Trans, useTranslation } from "react-i18next";
import type { AttendanceStudentHistory } from "../../types/api";
import { useImageCapture } from "../../components/report/useImageCapture";
import {
  REPORT_ATTENDANCE,
  buildMonthlyCommentReport,
  formatReportScore,
  formatUpdatedAt,
  isLowScore,
  monthlyReportFileName,
  reportDay,
  reportPills,
  type ColorSet,
  type MonthlyReportScores,
  type MonthlyReportTone,
} from "./commentReportData";
import { renderMonthlyCommentReport } from "./commentReportImage";
import "./commentReport.css";

const pillStyle = (c: ColorSet): CSSProperties => ({ borderColor: c.border, color: c.fg, background: c.bg });

/**
 * Nội dung "BÁO CÁO NHẬN XÉT HỌC TẬP THÁNG" (D-76): đầu báo cáo, sáu nhãn số liệu, bảng 6 cột, buổi mới nhất ở trên.
 * Dùng chung cho Tổng quan, Điểm danh (tông navy) và cổng học viên (tông teal).
 */
export function MonthlyCommentReport({
  history,
  scores,
  tone,
  updatedAt,
  children,
}: {
  history: AttendanceStudentHistory;
  scores: MonthlyReportScores;
  tone: MonthlyReportTone;
  updatedAt: Date;
  /** Phần thêm giữa nhãn số liệu và bảng, ví dụ biểu đồ điểm BTVN ở cổng học viên. */
  children?: ReactNode;
}) {
  const { t } = useTranslation();
  const data = buildMonthlyCommentReport(history, scores);
  return (
    <div className={`rp-report rp-${tone}`}>
      <div className="rp-head">
        <div>
          <h2>{t("monthlyReport.title", { month: history.month, year: history.year })}</h2>
          <p>
            {t("monthlyReport.subtitle", {
              name: history.fullName,
              className: history.classroomName,
              userName: history.userName,
              time: formatUpdatedAt(updatedAt),
            })}
          </p>
        </div>
        <span className="rp-tag">{t("monthlyReport.tag")}</span>
      </div>
      <div className="rp-content">
        <div className="rp-pills">
          {reportPills(data, tone).map((p) => (
            <span key={p.key} style={pillStyle(p.colors)}>
              {t(`monthlyReport.${p.key}`)}: {p.value}
            </span>
          ))}
        </div>
        {children}
        <div className="rp-table-wrap">
          <table className="rp-t">
            <thead>
              <tr>
                <th style={{ width: "12%" }}>{t("monthlyReport.colDate")}</th>
                <th className="l" style={{ width: "24%" }}>{t("monthlyReport.colTopic")}</th>
                <th style={{ width: tone === "navy" ? "13%" : "11%" }}>{t("monthlyReport.colAttendance")}</th>
                <th style={{ width: "9%" }}>{t("monthlyReport.colAssessment")}</th>
                <th style={{ width: "9%" }}>{t("monthlyReport.colHomework")}</th>
                <th className="l">{t("monthlyReport.colComment")}</th>
              </tr>
            </thead>
            <tbody>
              {data.rows.length === 0 && (
                <tr>
                  <td colSpan={6} className="rp-empty">{t("monthlyReport.empty")}</td>
                </tr>
              )}
              {data.rows.map((i, index) => {
                const { day, weekday } = reportDay(i.sessionDate);
                const attendance = REPORT_ATTENDANCE[i.status];
                return (
                  <tr key={i.sessionDate}>
                    <td className="day">
                      <b>{day}</b>
                      <span>{weekday}</span>
                    </td>
                    <td className="l topic">
                      <span className="num">{index + 1}.</span>
                      {i.topic ?? "—"}
                    </td>
                    <td>
                      <span className="rp-att" style={pillStyle(attendance)}>{attendance.label}</span>
                    </td>
                    <td><Score value={i.assessmentScore} /></td>
                    <td><Score value={i.homeworkScore} /></td>
                    <td className="l note">{i.note}</td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>
        <div className="rp-foot">{t("monthlyReport.center")}</div>
      </div>
    </div>
  );
}

function Score({ value }: { value: number | null | undefined }) {
  return <span className={`rp-score${isLowScore(value) ? " is-low" : ""}`}>{formatReportScore(value)}</span>;
}

/**
 * Hộp thoại báo cáo nhận xét tháng; đóng bằng ✕, Esc hoặc bấm nền. `history` undefined: hiện `placeholder` (đang tải / lỗi).
 * `withCapture`: thêm hàng nút Tải ảnh PNG, Chụp ảnh gửi Zalo (chỉ phía quản trị).
 */
export function MonthlyCommentReportModal({
  history,
  scores,
  tone,
  withCapture = false,
  toolbar,
  placeholder,
  onHide,
  children,
}: {
  history: AttendanceStudentHistory | undefined;
  scores: MonthlyReportScores;
  tone: MonthlyReportTone;
  withCapture?: boolean;
  /** Hàng công cụ phía trên báo cáo (chọn tháng...), không lên ảnh. */
  toolbar?: ReactNode;
  placeholder?: ReactNode;
  onHide: () => void;
  children?: ReactNode;
}) {
  const { t } = useTranslation();
  const { busy, capture } = useImageCapture();
  const [openedAt] = useState(() => new Date());
  const run = (mode: "copy" | "download") =>
    history && void capture(() => renderMonthlyCommentReport(history, scores, tone, openedAt), monthlyReportFileName(history), mode);

  return (
    <Modal
      show
      onHide={onHide}
      dialogClassName={`rp-dialog rp-dialog-${tone}`}
      contentClassName="rp-box"
      aria-label={t("monthlyReport.tag")}
      centered
      scrollable
    >
      <button type="button" className={`rp-x rp-x-${tone}`} aria-label={t("common.close")} title={t("common.close")} onClick={onHide}>
        <i className="bi bi-x-lg" aria-hidden="true" />
      </button>
      <Modal.Body className="p-0">
        {toolbar && <div className="rp-toolbar">{toolbar}</div>}
        {history ? (
          <MonthlyCommentReport history={history} scores={scores} tone={tone} updatedAt={openedAt}>
            {children}
          </MonthlyCommentReport>
        ) : (
          <div className="p-4 pe-5">{placeholder}</div>
        )}
      </Modal.Body>
      {withCapture && (
        <Modal.Footer className="rp-actions">
          <span className="me-auto">
            <Trans i18nKey="monthlyReport.actionHint" components={{ b: <b /> }} />
          </span>
          <Button variant="outline-secondary" disabled={!history || busy !== null} onClick={() => run("download")}>
            {busy === "download" ? <Spinner size="sm" className="me-1" /> : <i className="bi bi-download me-1" aria-hidden="true" />}
            {t("report.download")}
          </Button>
          <Button variant="primary" className="fw-semibold" disabled={!history || busy !== null} onClick={() => run("copy")}>
            {busy === "copy" ? <Spinner size="sm" className="me-1" /> : <i className="bi bi-camera me-1" aria-hidden="true" />}
            {t("report.captureZalo")}
          </Button>
        </Modal.Footer>
      )}
    </Modal>
  );
}
