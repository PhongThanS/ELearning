import { useMemo, useState } from "react";
import { Button, Card, Table } from "react-bootstrap";
import { Link } from "react-router";
import { useTranslation } from "react-i18next";
import { useQuery } from "@tanstack/react-query";
import { studentApi, videosApi } from "../../services/api";
import { Empty, ErrorAlert, Loading } from "../../components/common/Feedback";
import { formatNumber, formatWeekdayDate } from "../../utils/format";
import { useAuth } from "../auth/useAuth";
import { formatScoreValue, homeworkLabel, statusLabel, vnDate } from "../attendance/attendanceLogic";
import { MonthlyCommentReportModal } from "../attendance/MonthlyCommentReport";
import { ScoreChart } from "../attendance/MonthlyHistoryView";
import { openLessonInNewTab } from "../videos/VideoWatchPage";
import { PracticeButton } from "../videos/PracticeButton";
import { PracticeAttemptButton } from "../attempts/StudentPages";
import type { AttendanceStatus, AttendanceStudentHistory } from "../../types/api";
import { SpBadge } from "./StudentUi";
import { useMonthHistory, useMonthSummary } from "./studentQueries";
import {
  evaluateScore,
  monthLabel,
  rankLabel,
  recentMonths,
  score10,
  scoredExamsInMonth,
  videosForSession,
  type BadgeTone,
} from "./studentPortalLogic";
import "./student-portal.css";

const MEDALS = ["🥇", "🥈", "🥉"];

const ATTENDANCE_TONE: Record<AttendanceStatus, BadgeTone> = {
  PRESENT: "green",
  LATE: "orange",
  ONLINE: "purple",
  EXCUSED: "blue",
  UNEXCUSED: "red",
};

function initial(name: string): string {
  return (name.trim().split(/\s+/).pop() ?? "?").charAt(0).toUpperCase();
}

/** Thẻ "Điểm tháng" + top 3 lớp ở trang Thông tin (D-75). */
export function MonthScoreSummary({ classId, month }: { classId: string; month: string }) {
  const summary = useMonthSummary(classId, month);
  if (summary.error) return <ErrorAlert error={summary.error} onRetry={() => void summary.refetch()} />;
  const s = summary.data;
  if (!s) return summary.isLoading ? <Loading /> : null;
  return (
    <div className="sp-summary">
      <div className="sp-score">
        <span className="sp-spark" style={{ left: 30, top: 22 }} aria-hidden="true">✦</span>
        <span className="sp-spark" style={{ left: 22, bottom: 18, fontSize: 26 }} aria-hidden="true">✦</span>
        <span className="sp-spark" style={{ right: 24, top: 18, fontSize: 28, color: "rgba(253,186,116,.8)" }} aria-hidden="true">✦</span>
        <span className="sp-spark" style={{ right: 36, bottom: 20 }} aria-hidden="true">✦</span>
        <div className="sp-score-left">
          <h3>ĐIỂM THÁNG</h3>
          <div className="big">{formatNumber(s.monthScore)}</div>
          <p>
            Xếp hạng trong lớp:{" "}
            <b className="text-white">{s.rank != null ? `${s.rank}/${s.studentCount}` : "—"}</b>
          </p>
        </div>
        <div className="sp-score-right">
          <div>Điểm kiểm tra tháng: <b>{formatNumber(s.finalScore)}</b></div>
          <div>Điểm TB ĐGĐG: <b>{formatNumber(s.assessmentAverage)}</b></div>
          <div>Điểm TB BTVN: <b>{formatNumber(s.homeworkAverage)}</b></div>
        </div>
      </div>
      <Card className="sp-top">
        {s.top.length === 0 && <div className="text-secondary py-4 text-center">Lớp chưa có điểm tháng này.</div>}
        {s.top.map((t, i) => (
          <div className="sp-top-row" key={`${t.rank}-${i}`}>
            <div className={`sp-medal m${Math.min(t.rank, 3)}`} aria-hidden="true">{MEDALS[Math.min(t.rank, 3) - 1]}</div>
            <span className="sp-top-label">TOP {t.rank} LỚP:</span>
            <span className="sp-top-score">
              ĐIỂM TB: <b>{formatNumber(t.monthScore)}</b>
            </span>
            <span className="sp-top-name">{t.fullName}</span>
          </div>
        ))}
      </Card>
    </div>
  );
}

const DIARY_PREVIEW = 4;

/**
 * "Nhật ký học tập & Điểm danh" ở trang Thông tin (D-75): mỗi buổi một dòng, mới nhất trước, mặc định 4 buổi.
 * Cột Đề luyện / Video lấy từ bài giảng của lớp cùng ngày buổi học; "Xem nhận xét" mở báo cáo nhận xét tháng (D-76),
 * ba điểm trong báo cáo lấy từ thẻ Điểm tháng để hai nơi cùng số.
 */
export function StudyDiary({ history, classId, month }: { history: AttendanceStudentHistory; classId: string; month: string }) {
  const { t } = useTranslation();
  const [showAll, setShowAll] = useState(false);
  const [report, setReport] = useState(false);
  const summary = useMonthSummary(classId, month).data;
  const videos = useQuery({
    queryKey: ["student-videos", "diary", classId, month],
    queryFn: () => videosApi.listForStudent({ page: 1, pageSize: 100, classroomId: classId }),
    enabled: classId !== "",
    staleTime: 60_000,
  });
  const sessions = [...history.items].sort((a, b) => b.sessionDate.localeCompare(a.sessionDate));
  const rows = showAll ? sessions : sessions.slice(0, DIARY_PREVIEW);
  const [y, m] = month.split("-");
  return (
    <>
      <div className="sp-panel-h">
        <i className="bi bi-calendar3" aria-hidden="true" />
        <h3>{t("studentPortal.diary")}</h3>
        <SpBadge tone="blue">{t("studentPortal.month", { month: Number(m), year: y })}</SpBadge>
        <Button variant="light" className="sp-btn-cmt" onClick={() => setReport(true)} disabled={sessions.length === 0}>
          <i className="bi bi-chat-left-text me-2" aria-hidden="true" />
          Xem nhận xét
        </Button>
      </div>
      {sessions.length === 0 ? (
        <Empty text="Tháng này chưa có buổi học nào được điểm danh." />
      ) : (
        <>
          <div className="table-card table-stack">
            <Table hover className="align-middle mb-0 sp-table">
              <thead>
                <tr>
                  <th>{t("studentPortal.day")}</th>
                  <th>{t("studentPortal.topic")}</th>
                  <th className="text-center">Điểm danh</th>
                  <th className="text-center">{t("studentPortal.assessment")}</th>
                  <th className="text-center">{t("studentPortal.homework")}</th>
                  <th className="text-center">Đề luyện</th>
                  <th className="text-center">Video bài giảng</th>
                </tr>
              </thead>
              <tbody>
                {rows.map((r) => {
                  const { weekday, day } = formatWeekdayDate(`${r.sessionDate}T05:00:00Z`);
                  const lessons = videosForSession(videos.data?.items ?? [], r.sessionDate);
                  const practice = lessons.find((v) => v.practiceExams?.length);
                  return (
                    <tr key={r.sessionDate}>
                      <td data-label={t("studentPortal.day")} className="text-nowrap sp-cell-title">
                        {weekday}, {day}
                      </td>
                      <td data-label={t("studentPortal.topic")} className="sp-cell-sub">{r.topic || "—"}</td>
                      <td data-label="Điểm danh" className="text-center">
                        {r.status ? <SpBadge tone={ATTENDANCE_TONE[r.status]}>{statusLabel(r.status)}</SpBadge> : "—"}
                      </td>
                      <td data-label={t("studentPortal.assessment")} className="text-center">{r.assessmentScore != null ? formatScoreValue(r.assessmentScore) : "—"}</td>
                      <td data-label={t("studentPortal.homework")} className="text-center">
                        {r.homeworkScore != null ? formatScoreValue(r.homeworkScore) : r.homeworkStatus ? homeworkLabel(r.homeworkStatus) : "—"}
                      </td>
                      <td data-label="Đề luyện" className="text-center">
                        {practice ? <PracticeButton video={practice} variant="light" className="sp-vbtn v-yellow" /> : <span className="text-secondary">—</span>}
                      </td>
                      <td data-label="Video bài giảng" className="text-center">
                        {lessons.length > 0 ? (
                          <div className="d-flex flex-wrap gap-1 justify-content-center">
                            {lessons.map((v) => (
                              <Button
                                key={v.id}
                                size="sm"
                                variant="light"
                                className="sp-vbtn v-red"
                                title={v.title}
                                onClick={() => openLessonInNewTab("/student/videos", v.id)}
                              >
                                ▶ Xem video
                              </Button>
                            ))}
                          </div>
                        ) : (
                          <span className="text-secondary">—</span>
                        )}
                      </td>
                    </tr>
                  );
                })}
              </tbody>
            </Table>
          </div>
          <div className="sp-foot">
            Hiển thị {rows.length} trên {sessions.length} buổi học
            {sessions.length > DIARY_PREVIEW && (
              <>
                {" • "}
                <button type="button" className="btn btn-link p-0 align-baseline" onClick={() => setShowAll((v) => !v)}>
                  {showAll ? "Thu gọn" : `Xem tất cả (${sessions.length})`}
                </button>
              </>
            )}
          </div>
        </>
      )}
      {report && (
        <MonthlyCommentReportModal
          history={history}
          scores={{
            finalScore: summary?.finalScore ?? null,
            assessmentAverage: summary?.assessmentAverage,
            homeworkAverage: summary?.homeworkAverage,
          }}
          tone="teal"
          onHide={() => setReport(false)}
        >
          <ScoreChart history={history} />
        </MonthlyCommentReportModal>
      )}
    </>
  );
}

/** Bảng điểm theo đề ở trang Thông tin: các đề đã được xem điểm, nộp trong tháng (thang 10). */
export function ExamScoreTable({ month }: { month: string }) {
  const { t } = useTranslation();
  const history = useMonthHistory(month);
  const rows = useMemo(() => scoredExamsInMonth(history.data?.items ?? [], month), [history.data, month]);
  return (
    <Card className="sp-panel">
      <div className="sp-panel-h">
        <i className="bi bi-bar-chart-line text-purple" aria-hidden="true" />
        <h3>{t("studentPortal.scoreTable")}</h3>
      </div>
      <p className="sp-panel-sub">{t("studentPortal.scoreTableHint", { month: monthLabel(month).toLowerCase() })}</p>
      {history.error && <ErrorAlert error={history.error} onRetry={() => void history.refetch()} />}
      {history.isLoading && <Loading />}
      {history.data && rows.length === 0 && <Empty text={t("studentPortal.noScored")} />}
      {rows.length > 0 && (
        <div className="table-card table-stack">
          <Table hover className="align-middle mb-0 sp-table">
            <thead>
              <tr>
                <th>{t("studentPortal.examName")}</th>
                <th className="text-center">{t("studentPortal.correctCount")}</th>
                <th className="text-center">{t("result.score")}</th>
                <th className="text-center">{t("studentPortal.evaluation")}</th>
                <th className="text-center">{t("studentPortal.practiceWrong")}</th>
              </tr>
            </thead>
            <tbody>
              {rows.map((h) => {
                const score = score10(h)!;
                const ev = evaluateScore(score);
                return (
                  <tr key={h.attemptId}>
                    <td data-label={t("studentPortal.examName")} className="sp-cell-title">
                      <Link to={`/student/results/${h.attemptId}`} className="sp-exam-link">{h.examName}</Link>
                    </td>
                    <td data-label={t("studentPortal.correctCount")} className="text-center">
                      {h.correctCount != null && h.totalQuestion != null ? t("studentPortal.correctOf", { correct: h.correctCount, total: h.totalQuestion }) : "—"}
                    </td>
                    <td data-label={t("result.score")} className="text-center">{formatNumber(score)}</td>
                    <td data-label={t("studentPortal.evaluation")} className="text-center">
                      <SpBadge tone={ev.tone}>{ev.label}</SpBadge>
                    </td>
                    <td data-label={t("studentPortal.practiceWrong")} className="text-center">
                      {(h.percentage ?? 100) < 100 ? <PracticeAttemptButton attemptId={h.attemptId} className="sp-vbtn v-yellow" icon="bi-pencil-square" /> : <span className="text-success small">{t("studentPortal.allCorrect")}</span>}
                    </td>
                  </tr>
                );
              })}
            </tbody>
          </Table>
        </div>
      )}
    </Card>
  );
}

/** Bảng xếp hạng tháng ở đầu Phòng luyện: top 5 bạn cùng lớp theo số đề đã làm, và thẻ của chính mình (D-75). */
export function PracticeLeaderboard() {
  const { t } = useTranslation();
  const { user } = useAuth();
  const current = vnDate().slice(0, 7);
  const [month, setMonth] = useState(current);
  const board = useQuery({ queryKey: ["student-leaderboard", month], queryFn: () => studentApi.leaderboard(month) });
  const me = board.data?.me;
  return (
    <section className="sp-rank">
      <div className="bgdeco" aria-hidden="true">🏆</div>
      <div className="sp-rank-main">
        <div className="sp-rank-title">
          <h2>🏆 BẢNG XẾP HẠNG THÁNG</h2>
          <label className="sp-month">
            <i className="bi bi-calendar3" aria-hidden="true" />
            <select aria-label="Tháng xếp hạng" value={month} onChange={(e) => setMonth(e.target.value)}>
              {recentMonths(current).map((m) => (
                <option key={m} value={m}>{monthLabel(m)}</option>
              ))}
            </select>
          </label>
        </div>
        <p>Top các bạn cùng lớp chăm chỉ nhất • xếp theo số đề đã làm trong tháng</p>
        {board.error && <ErrorAlert error={board.error} onRetry={() => void board.refetch()} />}
        {board.data && board.data.top.length === 0 && <div className="text-white-50">Chưa có ai làm đề trong tháng này.</div>}
        <div className="sp-rank-list">
          {board.data?.top.map((e) => (
            <div className="sp-rk" key={e.studentId}>
              <div className="av" aria-hidden="true">{initial(e.fullName)}</div>
              <div className="min-w-0">
                <span className={`pos ${e.rank <= 3 ? "" : "n"}`}>{rankLabel(e.rank)}</span>
                <b title={e.fullName}>{e.fullName}</b>
                <small>{t("studentPortal.rankExams", { value: e.examCount })}</small>
                <small>{t("studentPortal.rankAverage", { score: formatNumber(e.averageScore) })}</small>
              </div>
            </div>
          ))}
        </div>
      </div>
      <div className="sp-me">
        <div className="sp-me-top">
          <div className="sp-avatar" aria-hidden="true">{initial(user?.fullName ?? "?")}</div>
          <div>
            <b>{user?.fullName}</b>
            <span>{me ? `Hạng ${me.rank}` : "Chưa xếp hạng"}</span>
          </div>
        </div>
        <p><i className="bi bi-trophy" aria-hidden="true" />Xếp hạng thứ: <b>{me ? me.rank : "—"}</b></p>
        <p><i className="bi bi-file-earmark-text" aria-hidden="true" />Số đề đã làm trong tháng: <b>{me?.examCount ?? 0}</b></p>
        <p><i className="bi bi-star" aria-hidden="true" />Điểm trung bình: <b>{formatNumber(me?.averageScore)}</b></p>
      </div>
    </section>
  );
}
