import { useMemo, useState } from "react";
import { Card, Table } from "react-bootstrap";
import { Link } from "react-router";
import { useTranslation } from "react-i18next";
import { useQuery } from "@tanstack/react-query";
import { adminApi, attendanceApi, classesApi } from "../../services/api";
import { ErrorAlert, Loading } from "../../components/common/Feedback";
import { formatDateTime, formatNumber } from "../../utils/format";
import { Permissions } from "../../constants/permissions";
import { useAuth } from "../auth/useAuth";
import { MonthlyReportDialog } from "../attendance/MonthlyReportDialog";
import { DashboardStudentInfo } from "./DashboardStudentInfo";
import type { DashboardInsights, NewStudent, WatchStudent } from "../../types/api";
import "./dashboard.css";

type WatchKey = "name" | "classCode" | "assessmentAverage" | "homeworkAverage" | "monthlyScore" | "absences";
type Opened = { classId: string; userId: string } | null;

/** Số buổi nghỉ từ mức này trở lên được tô cam (thiết kế: nghỉ ≥ 2 buổi / tháng). */
const ABSENCE_WARNING = 2;
const LOW_SCORE = 5;

const pad2 = (n: number) => String(n).padStart(2, "0");
const score = (v: number | null) => (v == null ? "—" : v.toLocaleString("vi-VN", { minimumFractionDigits: 1, maximumFractionDigits: 2 }));
const lastName = (fullName: string) => fullName.trim().split(/\s+/).pop() ?? fullName;

/** 12 tháng gần nhất, mới nhất trước. */
function recentMonths(): { year: number; month: number }[] {
  const now = new Date();
  return Array.from({ length: 12 }, (_, i) => {
    const d = new Date(now.getFullYear(), now.getMonth() - i, 1);
    return { year: d.getFullYear(), month: d.getMonth() + 1 };
  });
}

/**
 * Tổng quan theo tháng (D-73): số liệu chung, học sinh cần chú ý (đánh dấu ở Điểm danh), top theo lớp, học viên mới 30 ngày,
 * và đề thi sắp diễn ra.
 */
export function DashboardPage() {
  const months = useMemo(recentMonths, []);
  const [period, setPeriod] = useState(months[0]!);
  const { hasPermission } = useAuth();
  const canOpen = hasPermission(Permissions.AttendanceTake);
  const [opened, setOpened] = useState<Opened>(null);
  const [student, setStudent] = useState<NewStudent | null>(null);
  const query = useQuery({
    queryKey: ["dashboard-insights", period.year, period.month],
    queryFn: () => adminApi.dashboardInsights(period.year, period.month),
  });

  return (
    <div className="dash">
      <div className="dash-ph">
        <h1>
          <i className="bi bi-grid-1x2" aria-hidden="true" />
          Tổng quan
        </h1>
        <label className="dash-month">
          <i className="bi bi-calendar3" aria-hidden="true" />
          <select
            aria-label="Tháng"
            value={`${period.year}-${period.month}`}
            onChange={(e) => {
              const [y, m] = e.target.value.split("-").map(Number);
              setPeriod({ year: y!, month: m! });
            }}
          >
            {months.map((p) => (
              <option key={`${p.year}-${p.month}`} value={`${p.year}-${p.month}`}>
                Tháng {p.month} / {p.year}
              </option>
            ))}
          </select>
        </label>
      </div>
      {query.error && <ErrorAlert error={query.error} onRetry={() => void query.refetch()} />}
      {query.isLoading && <Loading />}
      {query.data && (
        <>
          <SummaryRow d={query.data} />
          <Watchlist d={query.data} canOpen={canOpen} onOpen={setOpened} />
          <TopByClass d={query.data} canOpen={canOpen} onOpen={setOpened} />
          <NewStudents d={query.data} onOpen={setStudent} />
        </>
      )}
      <UpcomingExams />
      {opened && (
        <MonthlyReportDialog
          classId={opened.classId}
          studentId={opened.userId}
          initialMonth={`${period.year}-${pad2(period.month)}`}
          onHide={() => setOpened(null)}
        />
      )}
      {student && (
        <DashboardStudentInfo
          student={student}
          onHide={() => setStudent(null)}
          onComments={(classId) => {
            setStudent(null);
            setOpened({ classId, userId: student.studentId });
          }}
        />
      )}
    </div>
  );
}

function SummaryRow({ d }: { d: DashboardInsights }) {
  const cells: [string, string, number, string, string, string][] = [
    ["bi-mortarboard", "Số lượng học viên", d.activeStudents, "Đang theo học", "#2563eb", "#eff6ff"],
    ["bi-people", "Số lớp học", d.activeClasses, "Lớp đang hoạt động", "#0f766e", "#f0fdfa"],
    ["bi-journal-text", "Số lượng đề thi", d.totalExams, "Tổng số đề đã tạo", "#7c3aed", "#f5f3ff"],
    ["bi-collection", "Số lượng câu hỏi", d.totalQuestions, "Trong ngân hàng câu hỏi", "#ea7a0b", "#fff7ed"],
  ];
  return (
    <section className="dash-sum" aria-label="Số liệu chung">
      {cells.map(([icon, label, value, sub, color, bg]) => (
        <div key={label} className="dash-cell">
          <span className="ic" style={{ color, background: bg }} aria-hidden="true">
            <i className={`bi ${icon}`} />
          </span>
          <div>
            <div className="l">{label}</div>
            <div className="v">{formatNumber(value)}</div>
            <div className="s">{sub}</div>
          </div>
        </div>
      ))}
    </section>
  );
}

/**
 * Mã các lớp cho bộ lọc (AC-110): mọi lớp đang hoạt động có học viên, kể cả lớp chưa có em nào cần chú ý.
 * Danh sách lớp lấy theo quyền đang có; thiếu cả hai quyền thì chỉ còn các lớp trong danh sách cần chú ý.
 */
function useFilterClassCodes(d: DashboardInsights): string[] {
  const { hasPermission } = useAuth();
  const canViewClasses = hasPermission(Permissions.ClassView);
  const all = useQuery({ queryKey: ["classes", "active"], queryFn: () => classesApi.listAll({ isActive: true }), enabled: canViewClasses });
  const own = useQuery({
    queryKey: ["attendance-classes"],
    queryFn: attendanceApi.classes,
    enabled: !canViewClasses && hasPermission(Permissions.AttendanceTake),
  });
  return useMemo(() => {
    const active = (all.data ?? own.data ?? []).filter((c) => c.isActive && c.studentCount > 0).map((c) => c.code);
    return [...new Set([...active, ...d.watchlist.map((w) => w.classCode)])].sort((a, b) => a.localeCompare(b, "vi", { numeric: true }));
  }, [all.data, own.data, d.watchlist]);
}

function Watchlist({ d, canOpen, onOpen }: { d: DashboardInsights; canOpen: boolean; onOpen: (o: Opened) => void }) {
  const [cls, setCls] = useState("");
  const [sort, setSort] = useState<{ key: WatchKey | ""; dir: 1 | -1 }>({ key: "", dir: 1 });
  const classCodes = useFilterClassCodes(d);
  const rows = useMemo(() => {
    const list = d.watchlist.filter((w) => !cls || w.classCode === cls);
    if (!sort.key) return list;
    const key = sort.key;
    const value = (w: WatchStudent): string | number =>
      key === "name" ? `${lastName(w.fullName)} ${w.fullName}` : key === "classCode" ? w.classCode : (w[key] ?? -1);
    return [...list].sort((a, b) => {
      const x = value(a);
      const y = value(b);
      return (typeof x === "string" ? x.localeCompare(String(y), "vi") : x - (y as number)) * sort.dir;
    });
  }, [d.watchlist, cls, sort]);
  // Bấm lần 1: tăng dần, lần 2: giảm dần, lần 3: bỏ sắp xếp
  const th = (key: WatchKey, label: string, cn = "") => (
    <th
      className={`${cn} w-sort ${sort.key === key ? "on" : ""}`}
      title="Bấm để sắp xếp"
      onClick={() => setSort((p) => (p.key === key ? (p.dir > 0 ? { key, dir: -1 } : { key: "", dir: 1 }) : { key, dir: 1 }))}
    >
      {label}
      <span className="w-ar">{sort.key === key ? (sort.dir > 0 ? "▲" : "▼") : "⇅"}</span>
    </th>
  );
  const sc = (v: number | null) => <b className={v != null && v < LOW_SCORE ? "t-red" : ""}>{score(v)}</b>;

  return (
    <section className="dash-card">
      <div className="dash-panel-h">
        <h3 className="watch-ttl">
          <i className="bi bi-exclamation-triangle" aria-hidden="true" />
          HỌC SINH CẦN CHÚ Ý
        </h3>
        <span className="dash-badge b-blue">
          Tháng {d.month}/{d.year}
        </span>
        <span className="dash-badge b-red">{d.watchlist.length} học sinh</span>
        <select className="form-select form-select-sm dash-sel ms-auto" aria-label="Lọc theo lớp" value={cls} onChange={(e) => setCls(e.target.value)}>
          <option value="">Tất cả lớp</option>
          {classCodes.map((c) => (
            <option key={c}>{c}</option>
          ))}
        </select>
      </div>
      <p className="dash-sub">
        Danh sách lấy từ cột <b>Cần chú ý</b> khi trợ giảng điểm danh. Bỏ đánh dấu bên Điểm danh thì học sinh sẽ rời khỏi danh sách.
      </p>
      <div className="dash-tbl">
        <table className="watch-t">
          <thead>
            <tr>
              <th>STT</th>
              {th("name", "Họ và tên", "tl")}
              {th("classCode", "Lớp")}
              {th("assessmentAverage", "Điểm TB ĐGĐG")}
              {th("homeworkAverage", "Điểm TB BTVN")}
              {th("monthlyScore", "Điểm kiểm tra tháng")}
              {th("absences", "Số buổi nghỉ")}
              <th>Nhận xét</th>
            </tr>
          </thead>
          <tbody>
            {rows.length ? (
              rows.map((w, i) => (
                <tr key={`${w.classroomId}-${w.studentId}`}>
                  <td className="stt">{i + 1}</td>
                  <td className="tl">
                    <b>{w.fullName}</b>
                    <div className="code">{w.userName}</div>
                  </td>
                  <td>
                    <span className="dash-cls">{w.classCode}</span>
                  </td>
                  <td>{sc(w.assessmentAverage)}</td>
                  <td>{sc(w.homeworkAverage)}</td>
                  <td>{sc(w.monthlyScore)}</td>
                  <td>
                    <b className={w.absences >= ABSENCE_WARNING ? "t-orange" : ""}>{w.absences}</b>
                  </td>
                  <td>
                    {canOpen ? (
                      <button type="button" className="dash-btn" onClick={() => onOpen({ classId: w.classroomId, userId: w.studentId })}>
                        <i className="bi bi-chat-square-text" aria-hidden="true" />
                        Xem nhận xét
                      </button>
                    ) : (
                      <span className="muted">—</span>
                    )}
                  </td>
                </tr>
              ))
            ) : (
              <tr>
                <td colSpan={8} className="muted py-4">
                  {cls ? `Lớp ${cls} chưa có học sinh nào được đánh dấu.` : "Chưa có học sinh nào được đánh dấu."} Vào <Link to="/admin/attendance">Điểm danh</Link> và tick cột "Cần chú ý".
                </td>
              </tr>
            )}
          </tbody>
        </table>
      </div>
      <div className="dash-foot">Hiển thị {rows.length} học sinh</div>
    </section>
  );
}

function TopByClass({ d, canOpen, onOpen }: { d: DashboardInsights; canOpen: boolean; onOpen: (o: Opened) => void }) {
  const ranks = [1, 2, 3, 4, 5];
  return (
    <section className="dash-card mt-4">
      <div className="dash-panel-h">
        <i className="bi bi-trophy" style={{ color: "#d97706" }} aria-hidden="true" />
        <h3>TOP THEO LỚP</h3>
        <span className="dash-badge b-blue">
          Tháng {d.month}/{d.year}
        </span>
      </div>
      <p className="dash-sub">Xếp theo điểm tổng kết tháng (ĐTB BTVN và điểm kiểm tra tháng). Bấm tên học sinh để xem nhận xét từng buổi.</p>
      {d.topByClass.length === 0 ? (
        <p className="muted mb-0">Chưa có điểm BTVN nào trong tháng này.</p>
      ) : (
        <div className="dash-tbl">
          <table className="top-t">
            <thead>
              <tr>
                <th className="tl">Lớp</th>
                {ranks.map((k) => (
                  <th key={k} className="tl">
                    <span className={`top-n n${k}`}>{k}</span>
                    {k <= 3 ? `Top ${k}` : `#${k}`}
                  </th>
                ))}
              </tr>
            </thead>
            <tbody>
              {d.topByClass.map((c) => (
                <tr key={c.classroomId}>
                  <td className="tl">
                    <span className="dash-cls">{c.classCode}</span>
                  </td>
                  {ranks.map((k) => {
                    const t = c.top[k - 1];
                    if (!t) return <td key={k} className="tl muted" />;
                    return (
                      <td key={k} className="tl">
                        {canOpen ? (
                          <a
                            className="dash-nm"
                            role="button"
                            tabIndex={0}
                            title="Xem nhận xét từng buổi"
                            onClick={() => onOpen({ classId: c.classroomId, userId: t.studentId })}
                            onKeyDown={(e) => e.key === "Enter" && onOpen({ classId: c.classroomId, userId: t.studentId })}
                          >
                            {t.fullName}
                          </a>
                        ) : (
                          <b>{t.fullName}</b>
                        )}
                        <div className="code">
                          ĐTB <span className="tb">{t.average.toLocaleString("vi-VN", { minimumFractionDigits: 2, maximumFractionDigits: 2 })}</span>
                        </div>
                      </td>
                    );
                  })}
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </section>
  );
}

function NewStudents({ d, onOpen }: { d: DashboardInsights; onOpen: (s: NewStudent) => void }) {
  return (
    <section className="dash-card mt-4">
      <div className="dash-panel-h">
        <i className="bi bi-person-plus" style={{ color: "#16a34a" }} aria-hidden="true" />
        <h3>HỌC VIÊN MỚI</h3>
        <span className="dash-badge b-green">{d.newStudents.length} học viên / 30 ngày</span>
      </div>
      <p className="dash-sub">Tài khoản học viên được tạo trong 30 ngày gần nhất. Bấm tên để xem thông tin học viên.</p>
      <div className="dash-tbl">
        <table>
          <thead>
            <tr>
              <th>STT</th>
              <th className="tl">Họ và tên</th>
              <th>Lớp</th>
              <th>SĐT HS</th>
              <th className="tl">Tên phụ huynh</th>
              <th>SĐT phụ huynh</th>
              <th>Ngày tạo</th>
            </tr>
          </thead>
          <tbody>
            {d.newStudents.length ? (
              d.newStudents.map((s, i) => (
                <tr key={s.studentId}>
                  <td className="stt">{i + 1}</td>
                  <td className="tl">
                    <button type="button" className="dash-nm" title="Xem thông tin học viên" onClick={() => onOpen(s)}>
                      {s.fullName}
                    </button>
                    <div className="code">{s.userName}</div>
                  </td>
                  <td>
                    {s.classCodes.length ? (
                      <span className="d-inline-flex flex-wrap gap-1 justify-content-center">
                        {s.classCodes.map((c) => (
                          <span key={c} className="dash-cls">
                            {c}
                          </span>
                        ))}
                      </span>
                    ) : (
                      <span className="muted">—</span>
                    )}
                  </td>
                  <td className="ph">{s.studentPhone ?? "—"}</td>
                  <td className="tl">{s.parentName ?? "—"}</td>
                  <td className="ph">{s.parentPhone ?? "—"}</td>
                  <td className="small">{formatDateTime(s.createdAt)}</td>
                </tr>
              ))
            ) : (
              <tr>
                <td colSpan={7} className="muted py-4">
                  Không có học viên mới trong 30 ngày gần nhất.
                </td>
              </tr>
            )}
          </tbody>
        </table>
      </div>
      <div className="dash-foot">
        <Link to="/admin/users">Xem tất cả người dùng</Link>
      </div>
    </section>
  );
}

/** Đề thi sắp diễn ra / đang mở (giữ từ trang Tổng quan cũ: không deploy khi có đề đang mở). */
function UpcomingExams() {
  const { t } = useTranslation();
  const query = useQuery({ queryKey: ["dashboard"], queryFn: adminApi.dashboard, refetchInterval: 60_000 });
  const exams = query.data?.upcomingExams ?? [];
  return (
    <Card className="mt-4 dash-card p-0">
      <Card.Body>
        <div className="dash-panel-h">
          <i className="bi bi-calendar-event" style={{ color: "#0284c7" }} aria-hidden="true" />
          <h3>{t("home.upcoming").toUpperCase()}</h3>
        </div>
        <p className="dash-sub">{t("home.upcomingHint")}</p>
        {query.error ? (
          <ErrorAlert error={query.error} onRetry={() => void query.refetch()} />
        ) : exams.length === 0 ? (
          <p className="muted mb-0">{query.isLoading ? "Đang tải…" : t("home.noUpcoming")}</p>
        ) : (
          <div className="table-responsive">
            <Table size="sm" hover className="align-middle mb-0">
              <thead>
                <tr>
                  <th>{t("common.code")}</th>
                  <th>{t("common.name")}</th>
                  <th>Bắt đầu</th>
                  <th>Kết thúc</th>
                  <th>Đang làm</th>
                </tr>
              </thead>
              <tbody>
                {exams.map((e) => (
                  <tr key={e.examId}>
                    <td>
                      <Link to={`/admin/exams/${e.examId}`}>{e.code}</Link>
                    </td>
                    <td>{e.name}</td>
                    <td>{formatDateTime(e.startAt)}</td>
                    <td>{formatDateTime(e.endAt)}</td>
                    <td>{e.inProgressAttempts}</td>
                  </tr>
                ))}
              </tbody>
            </Table>
          </div>
        )}
      </Card.Body>
    </Card>
  );
}
