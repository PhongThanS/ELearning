import { useMemo, useState } from "react";
import { Badge, Button, ButtonGroup, Card, Modal, Table } from "react-bootstrap";
import { Link } from "react-router";
import { useQuery } from "@tanstack/react-query";
import { studentApi, videosApi } from "../../services/api";
import { Empty, ErrorAlert, Loading } from "../../components/common/Feedback";
import { PageHeader, SearchBox } from "../../components/common/DataTable";
import { formatDateTime, formatNumber, formatWeekdayDate } from "../../utils/format";
import { useAuth } from "../auth/useAuth";
import { formatScoreValue, homeworkLabel, statusLabel, statusOptions, vnDate } from "../attendance/attendanceLogic";
import { MonthlyHistoryView } from "../attendance/MonthlyHistoryView";
import { openLessonInNewTab } from "../videos/VideoWatchPage";
import { PracticeButton } from "../videos/PracticeButton";
import { PracticeAttemptButton } from "../attempts/StudentPages";
import type { AttendanceStudentHistory, StudentExamItem } from "../../types/api";
import {
  assignedState,
  deadlineNear,
  evaluateScore,
  monthLabel,
  recentMonths,
  score10,
  scoredExamsInMonth,
  videosForSession,
  type AssignedState,
} from "./studentPortalLogic";
import "./student-portal.css";

const MEDALS = ["🥇", "🥈", "🥉"];

function initial(name: string): string {
  return (name.trim().split(/\s+/).pop() ?? "?").charAt(0).toUpperCase();
}

/** Thẻ "Điểm tháng" + top 3 lớp ở trang Thông tin (D-75). */
export function MonthScoreSummary({ classId, month }: { classId: string; month: string }) {
  const summary = useQuery({
    queryKey: ["student-month-summary", classId, month],
    queryFn: () => studentApi.monthSummary(classId, month),
    enabled: classId !== "",
  });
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
 * Cột Đề luyện / Video lấy từ bài giảng của lớp cùng ngày buổi học; "Xem nhận xét" mở báo cáo tháng (biểu đồ, nhận xét từng buổi).
 */
export function StudyDiary({ history, classId, month }: { history: AttendanceStudentHistory; classId: string; month: string }) {
  const [showAll, setShowAll] = useState(false);
  const [report, setReport] = useState(false);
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
      <div className="d-flex flex-wrap align-items-center gap-2 mb-3">
        <i className="bi bi-calendar-check text-primary fs-5" aria-hidden="true" />
        <h2 className="h5 mb-0">Nhật ký học tập &amp; Điểm danh</h2>
        <Badge bg="primary-subtle" text="primary">Tháng {Number(m)}/{y}</Badge>
        <Button size="sm" variant="outline-primary" className="ms-auto" onClick={() => setReport(true)} disabled={sessions.length === 0}>
          <i className="bi bi-chat-left-text me-1" aria-hidden="true" />
          Xem nhận xét
        </Button>
      </div>
      {sessions.length === 0 ? (
        <Empty text="Tháng này chưa có buổi học nào được điểm danh." />
      ) : (
        <>
          <div className="table-responsive table-stack">
            <Table size="sm" hover className="align-middle mb-0">
              <thead>
                <tr>
                  <th>Thứ ngày tháng</th>
                  <th>Nội dung buổi học</th>
                  <th className="text-center">Điểm danh</th>
                  <th className="text-center">Điểm ĐGĐG</th>
                  <th className="text-center">Điểm BTVN</th>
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
                      <td data-label="Thứ ngày tháng" className="text-nowrap">
                        <span className="fw-semibold">{weekday}</span>, {day}
                      </td>
                      <td data-label="Nội dung buổi học">{r.topic || "—"}</td>
                      <td data-label="Điểm danh" className="text-center">
                        {r.status ? <Badge bg={statusOptions.find((o) => o.value === r.status)?.variant}>{statusLabel(r.status)}</Badge> : "—"}
                      </td>
                      <td data-label="Điểm ĐGĐG" className="text-center fw-semibold">{r.assessmentScore != null ? formatScoreValue(r.assessmentScore) : "—"}</td>
                      <td data-label="Điểm BTVN" className="text-center fw-semibold">
                        {r.homeworkScore != null ? formatScoreValue(r.homeworkScore) : r.homeworkStatus ? homeworkLabel(r.homeworkStatus) : "—"}
                      </td>
                      <td data-label="Đề luyện" className="text-center">
                        {practice ? <PracticeButton video={practice} variant="outline-warning" className="video-link-btn" /> : <span className="text-secondary">—</span>}
                      </td>
                      <td data-label="Video bài giảng" className="text-center">
                        {lessons.length > 0 ? (
                          <div className="d-flex flex-wrap gap-1 justify-content-center">
                            {lessons.map((v) => (
                              <Button
                                key={v.id}
                                size="sm"
                                variant="outline-danger"
                                className="video-link-btn"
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
          <div className="small text-secondary mt-2">
            Hiển thị {rows.length} trên {sessions.length} buổi học
            {sessions.length > DIARY_PREVIEW && (
              <>
                {" • "}
                <button type="button" className="btn btn-link btn-sm p-0 align-baseline" onClick={() => setShowAll((v) => !v)}>
                  {showAll ? "Thu gọn" : `Xem tất cả (${sessions.length})`}
                </button>
              </>
            )}
          </div>
        </>
      )}
      <Modal show={report} onHide={() => setReport(false)} size="xl" centered scrollable>
        <Modal.Header closeButton>
          <Modal.Title as="h2" className="h5">
            Báo cáo nhận xét học tập tháng {Number(m)}/{y}
            <div className="small text-secondary fw-normal mt-1">
              {history.fullName} • {history.classroomName}
            </div>
          </Modal.Title>
        </Modal.Header>
        <Modal.Body>
          <MonthlyHistoryView history={history} />
        </Modal.Body>
      </Modal>
    </>
  );
}

/** Bảng điểm theo đề ở trang Thông tin: các đề đã được xem điểm, nộp trong tháng (thang 10). */
export function ExamScoreTable({ month }: { month: string }) {
  const history = useQuery({
    queryKey: ["history", "month-table"],
    queryFn: () => studentApi.history({ page: 1, pageSize: 100 }),
  });
  const rows = useMemo(() => scoredExamsInMonth(history.data?.items ?? [], month), [history.data, month]);
  return (
    <Card className="mt-4">
      <Card.Body>
        <h2 className="h5 mb-1">
          <i className="bi bi-bar-chart-line me-2 text-primary" aria-hidden="true" />
          Bảng điểm theo đề
        </h2>
        <p className="small text-secondary mb-3">Thang điểm 10 • Chỉ gồm các đề đã được xem điểm, nộp trong {monthLabel(month).toLowerCase()}</p>
        {history.error && <ErrorAlert error={history.error} onRetry={() => void history.refetch()} />}
        {history.isLoading && <Loading />}
        {history.data && rows.length === 0 && <Empty text="Chưa có đề nào được chấm trong tháng này." />}
        {rows.length > 0 && (
          <div className="table-responsive table-stack">
            <Table size="sm" hover className="align-middle mb-0">
              <thead>
                <tr>
                  <th>Tên đề</th>
                  <th className="text-center">Số câu làm đúng</th>
                  <th className="text-center">Điểm</th>
                  <th className="text-center">Đánh giá</th>
                  <th className="text-center">Luyện câu sai</th>
                </tr>
              </thead>
              <tbody>
                {rows.map((h) => {
                  const score = score10(h)!;
                  const ev = evaluateScore(score);
                  return (
                    <tr key={h.attemptId}>
                      <td data-label="Tên đề">
                        <Link to={`/student/results/${h.attemptId}`} className="fw-semibold">{h.examName}</Link>
                      </td>
                      <td data-label="Số câu làm đúng" className="text-center">
                        {h.correctCount != null && h.totalQuestion != null ? `${h.correctCount} / ${h.totalQuestion} câu` : "—"}
                      </td>
                      <td data-label="Điểm" className="text-center fw-semibold">{formatNumber(score)}</td>
                      <td data-label="Đánh giá" className="text-center">
                        <Badge bg={ev.variant} text={ev.variant === "warning" ? "dark" : undefined}>{ev.label}</Badge>
                      </td>
                      <td data-label="Luyện câu sai" className="text-center">
                        {(h.percentage ?? 100) < 100 ? <PracticeAttemptButton attemptId={h.attemptId} /> : <span className="text-success small">Đúng hết</span>}
                      </td>
                    </tr>
                  );
                })}
              </tbody>
            </Table>
          </div>
        )}
      </Card.Body>
    </Card>
  );
}

/** Bảng xếp hạng tháng ở đầu Phòng luyện: top 5 bạn cùng lớp theo số đề đã làm, và thẻ của chính mình (D-75). */
export function PracticeLeaderboard() {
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
              <div className="av" aria-hidden="true">{e.rank <= 3 ? MEDALS[e.rank - 1] : initial(e.fullName)}</div>
              <div className="min-w-0">
                <span className={`pos ${e.rank <= 3 ? "" : "n"}`}>Hạng {e.rank}</span>
                <b className="text-truncate">{e.fullName}</b>
                <small>Đã làm: {e.examCount} đề</small>
                <small>Điểm TB: {formatNumber(e.averageScore)}</small>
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

/** Đề chấm điểm học viên thấy (được giao cho mình / lớp mình hoặc đề công khai), tối đa 100 đề. */
function useAssignedExams() {
  return useQuery({
    queryKey: ["student-exams", "assigned"],
    queryFn: () => studentApi.exams({ page: 1, pageSize: 100 }),
    select: (page) => page.items.filter((e) => (e.kind ?? "GRADED") === "GRADED"),
  });
}

/** Ô "Các đề được giao" trong lưới Phòng luyện. */
export function AssignedExamsCard() {
  const exams = useAssignedExams();
  const list = exams.data ?? [];
  const todo = list.filter((e) => assignedState(e) === "TODO").length;
  return (
    <Card className="h-100 exam-card section-card">
      <Card.Body className="d-flex flex-column">
        <Card.Title as="h2" className="section-card-title">CÁC ĐỀ ĐƯỢC GIAO</Card.Title>
        <div className="sp-assign my-3">
          <p>
            <i className="bi bi-file-earmark-text" aria-hidden="true" />
            Số đề được giao: <b>{exams.data ? `${list.length} đề` : "…"}</b>
          </p>
          <p>
            <i className="bi bi-exclamation-circle text-warning" aria-hidden="true" />
            Cần làm: <b className="text-warning">{exams.data ? `${todo} đề` : "…"}</b>
          </p>
        </div>
        <Link to="/student/exams/assigned" className="btn btn-sm btn-primary mt-auto stretched-link">
          Xem danh sách đề <i className="bi bi-arrow-right ms-1" aria-hidden="true" />
        </Link>
      </Card.Body>
    </Card>
  );
}

const STATE_LABEL: Record<AssignedState, { label: string; bg: string }> = {
  TODO: { label: "Cần làm", bg: "warning" },
  DONE: { label: "Đã nộp", bg: "success" },
  OVERDUE: { label: "Quá hạn", bg: "danger" },
  UPCOMING: { label: "Sắp mở", bg: "secondary" },
};

type Filter = "ALL" | "TODO" | "DONE" | "OVERDUE";

/** Trang "Các đề được giao" (D-75): thống kê, tìm kiếm, lọc theo trạng thái và bảng đề. */
export function AssignedExamsPage() {
  const exams = useAssignedExams();
  const [keyword, setKeyword] = useState("");
  const [filter, setFilter] = useState<Filter>("ALL");
  const list = exams.data ?? [];
  const count = (s: AssignedState) => list.filter((e) => assignedState(e) === s).length;
  const key = keyword.trim().toLowerCase();
  const rows = list.filter(
    (e) => (filter === "ALL" || assignedState(e) === filter) && (!key || `${e.code} ${e.name}`.toLowerCase().includes(key)),
  );
  const stats: { label: string; value: number; icon: string; color: string; bg: string }[] = [
    { label: "Đề được giao", value: list.length, icon: "bi-file-earmark-text", color: "#2563eb", bg: "#dbeafe" },
    { label: "Cần làm", value: count("TODO"), icon: "bi-exclamation-circle", color: "#ea580c", bg: "#ffedd5" },
    { label: "Đã hoàn thành", value: count("DONE"), icon: "bi-check2-circle", color: "#16a34a", bg: "#dcfce7" },
    { label: "Quá hạn", value: count("OVERDUE"), icon: "bi-clock-history", color: "#e11d48", bg: "#ffe4e6" },
  ];
  return (
    <>
      <PageHeader title="Các đề được giao" actions={<Link to="/student/exams" className="btn btn-outline-secondary btn-sm">← Phòng luyện</Link>} />
      <div className="row g-3 mb-3">
        {stats.map((s) => (
          <div className="col-6 col-lg-3" key={s.label}>
            <Card className="sp-stat">
              <div className="ic" style={{ background: s.bg, color: s.color }}>
                <i className={`bi ${s.icon}`} aria-hidden="true" />
              </div>
              <div>
                <b>{exams.data ? s.value : "…"}</b>
                <span>{s.label}</span>
              </div>
            </Card>
          </div>
        ))}
      </div>
      <div className="d-flex flex-wrap gap-2 align-items-center mb-3">
        <div style={{ maxWidth: 360, width: "100%" }}>
          <SearchBox value={keyword} onSearch={setKeyword} placeholder="Tìm theo mã hoặc tên đề..." />
        </div>
        <ButtonGroup size="sm">
          {(["ALL", "TODO", "DONE", "OVERDUE"] as Filter[]).map((f) => (
            <Button key={f} variant={filter === f ? "primary" : "outline-primary"} onClick={() => setFilter(f)}>
              {f === "ALL" ? "Tất cả" : f === "DONE" ? "Đã nộp" : STATE_LABEL[f].label}
            </Button>
          ))}
        </ButtonGroup>
      </div>
      {exams.error && <ErrorAlert error={exams.error} onRetry={() => void exams.refetch()} />}
      {exams.isLoading && <Loading />}
      {exams.data && rows.length === 0 && <Empty text="Không có đề nào." />}
      {rows.length > 0 && (
        <div className="table-card table-responsive table-stack">
          <Table hover className="align-middle mb-0">
            <thead>
              <tr>
                <th className="text-center">STT</th>
                <th>Đề thi</th>
                <th>Hạn nộp</th>
                <th className="text-center">Thời gian</th>
                <th className="text-center">Trạng thái</th>
                <th className="text-center">Điểm</th>
                <th className="text-center">Thao tác</th>
              </tr>
            </thead>
            <tbody>
              {rows.map((e, i) => (
                <AssignedRow key={e.examId} exam={e} index={i + 1} />
              ))}
            </tbody>
          </Table>
        </div>
      )}
    </>
  );
}

function AssignedRow({ exam, index }: { exam: StudentExamItem; index: number }) {
  const state = assignedState(exam);
  const st = STATE_LABEL[state];
  return (
    <tr>
      <td data-label="STT" className="text-center">{index}</td>
      <td data-label="Đề thi">
        <div className="fw-semibold">{exam.name}</div>
        <small className="text-secondary">{exam.code} • {exam.questionCount} câu</small>
      </td>
      <td data-label="Hạn nộp" className={deadlineNear(exam.endAt) && state === "TODO" ? "text-danger fw-semibold" : undefined}>
        {exam.endAt ? formatDateTime(exam.endAt) : "Không giới hạn"}
      </td>
      <td data-label="Thời gian" className="text-center">{exam.durationMinutes} phút</td>
      <td data-label="Trạng thái" className="text-center">
        <Badge bg={st.bg} text={st.bg === "warning" ? "dark" : undefined}>{st.label}</Badge>
      </td>
      <td data-label="Điểm" className="text-center fw-semibold">{formatNumber(exam.officialScore)}</td>
      <td data-label="Thao tác" className="text-center">
        {exam.inProgressAttemptId ? (
          <Link to={`/student/attempts/${exam.inProgressAttemptId}`} className="btn btn-sm btn-warning">Tiếp tục làm bài</Link>
        ) : state === "DONE" && exam.latestAttemptId ? (
          <Link to={`/student/results/${exam.latestAttemptId}`} className="btn btn-sm btn-outline-primary">Xem kết quả</Link>
        ) : state === "OVERDUE" ? (
          <span className="text-secondary small">Đã hết hạn</span>
        ) : (
          <Link to={`/student/exams/${exam.examId}`} className={`btn btn-sm ${state === "TODO" ? "btn-primary" : "btn-outline-secondary"}`}>
            {state === "TODO" ? "Làm bài" : "Xem đề"}
          </Link>
        )}
      </td>
    </tr>
  );
}
