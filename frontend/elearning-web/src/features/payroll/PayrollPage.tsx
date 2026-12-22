import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { Alert, Badge, Button, Col, Form, Modal, Row, Spinner, Table } from "react-bootstrap";
import { Link } from "react-router";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { payrollApi } from "../../services/api";
import { ConfirmDialog, ErrorAlert, Loading } from "../../components/common/Feedback";
import { useToast } from "../../components/common/toast";
import type { Payslip, PayrollTeacher, TimesheetMonth, TimesheetSheet } from "../../types/api";
import {
  ROLE_LABEL,
  TITLE_OPTIONS,
  currentYearMonth,
  displayCell,
  formatShifts,
  formatVnd,
  isWeekend,
  normalizeCell,
  parseMoney,
  roleTitle,
  weekdayShort,
  type YearMonth,
} from "./payrollShared";
import { Avatar, MonthPicker, StatCard } from "./PayrollWidgets";
import { StaffNotes } from "./StaffNotes";
import { TimetablePanel } from "./TimetablePage";
import { Permissions } from "../../constants/permissions";
import { useAuth } from "../auth/useAuth";

type Tab = "summary" | TimesheetSheet | "rates" | "timetable";
const cellKey = (teacherId: string, date: string, sheet: TimesheetSheet) => `${teacherId}|${date}|${sheet}`;
const AUTOSAVE_MS = 700;

/**
 * Bảng chấm công & lương giáo viên (D-57), bố cục theo template "Bảng Chấm Công Giáo Viên — SClass":
 * thẻ số liệu, tab Tổng hợp / Khối THCS / Khối THPT / Tăng cường / Bảng hệ số & đơn giá / Phân công chuyên môn.
 * Ô chấm công tự lưu; số liệu tổng hợp tính ở backend.
 */
export function PayrollPage() {
  const [ym, setYm] = useState<YearMonth>(currentYearMonth);
  const [tab, setTab] = useState<Tab>("summary");
  const [search, setSearch] = useState("");
  const [showStaff, setShowStaff] = useState(false);
  const toast = useToast();
  const queryClient = useQueryClient();
  const { hasPermission } = useAuth();
  const canTimetable = hasPermission(Permissions.TimetableManage);
  const [confirmClear, setConfirmClear] = useState(false);

  const month = useQuery({ queryKey: ["payroll-month", ym.year, ym.month], queryFn: () => payrollApi.month(ym.year, ym.month) });
  const summary = useQuery({ queryKey: ["payroll-summary", ym.year, ym.month], queryFn: () => payrollApi.summary(ym.year, ym.month) });

  const refreshSummary = useCallback(
    () => void queryClient.invalidateQueries({ queryKey: ["payroll-summary", ym.year, ym.month] }),
    [queryClient, ym.year, ym.month],
  );

  const exportFile = useMutation({ mutationFn: () => payrollApi.export(ym.year, ym.month), onError: (e) => toast.error(e) });
  const clear = useMutation({
    mutationFn: () => payrollApi.clearMonth(ym.year, ym.month),
    onSuccess: () => {
      toast.success(`Đã xóa trắng chấm công tháng ${ym.month}/${ym.year}.`);
      setConfirmClear(false);
      void queryClient.invalidateQueries({ queryKey: ["payroll-month"] });
      refreshSummary();
    },
    onError: (e) => toast.error(e),
  });

  const s = summary.data;
  const sum = (pick: (p: Payslip) => number) => (s?.rows ?? []).reduce((total, p) => total + pick(p), 0);
  const thcs = sum((p) => p.thcsShifts);
  const thpt = sum((p) => p.thptShifts);
  const tc = sum((p) => p.tcShifts);
  const sub = sum((p) => p.substituteShifts);
  const tabs: { key: Tab; label: string; icon: string; count?: string; tag?: string }[] = [
    { key: "summary", label: "Tổng hợp", icon: "bi-pie-chart", count: formatShifts(thcs + thpt + tc) },
    { key: "THCS", label: "Khối THCS", icon: "bi-circle-fill", count: formatShifts(thcs) },
    { key: "THPT", label: "Khối THPT", icon: "bi-circle-fill", count: formatShifts(thpt) },
    { key: "TC", label: "Tăng cường", icon: "bi-circle-fill", count: formatShifts(tc) },
    { key: "rates", label: "Bảng hệ số & đơn giá", icon: "bi-sliders", tag: "Admin" },
    ...(canTimetable ? [{ key: "timetable" as Tab, label: "Phân công chuyên môn", icon: "bi-calendar3-week", tag: "Ca / phòng" }] : []),
  ];

  return (
    <div className="pr-page">
      <div className="pr-top">
        <div className="d-flex align-items-center gap-3 me-auto pr-title">
          <span className="pr-head-icon tone-indigo" aria-hidden="true">
            <i className="bi bi-calendar-check" />
          </span>
          <div>
            <h1 className="h5 fw-bold mb-0">Bảng chấm công giáo viên — SClass</h1>
            <div className="small text-secondary">
              <span className="text-success">
                <i className="bi bi-check-circle me-1" aria-hidden="true" />
                Đã lưu tự động
              </span>{" "}
              · {month.data?.teachers.length ?? 0} giáo viên
            </div>
          </div>
        </div>
        <div className="pr-actions">
          <div className="pr-search">
            <i className="bi bi-search" aria-hidden="true" />
            <Form.Control size="sm" type="search" placeholder="Tìm nhanh giáo viên…" value={search} onChange={(e) => setSearch(e.target.value)} />
          </div>
          <MonthPicker value={ym} onChange={setYm} />
          <Button size="sm" variant="outline-secondary" onClick={() => setShowStaff(true)}>
            <i className="bi bi-person-gear me-1" aria-hidden="true" />
            Quản lý GV
          </Button>
          <Button size="sm" variant="outline-danger" onClick={() => setConfirmClear(true)}>
            <i className="bi bi-eraser me-1" aria-hidden="true" />
            Xóa trắng
          </Button>
          <Button size="sm" className="pr-btn-export" disabled={exportFile.isPending} onClick={() => exportFile.mutate()}>
            <i className="bi bi-file-earmark-spreadsheet me-1" aria-hidden="true" />
            {exportFile.isPending ? "Đang xuất…" : "Xuất Excel (.xlsx)"}
          </Button>
        </div>
      </div>

      <Row xs={1} sm={2} xl={4} className="g-3 mb-3">
        <Col>
          <StatCard icon="bi-person-workspace" label="Tổng ca dạy (THCS + THPT)" value={s ? formatShifts(thcs + thpt) : "…"} sub={`${formatShifts(thcs)} THCS · ${formatShifts(thpt)} THPT`} />
        </Col>
        <Col>
          <StatCard
            icon="bi-lightning-charge"
            label="Tăng cường & dạy thay"
            value={s ? formatShifts(tc + sub) : "…"}
            sub={
              <>
                <span className="pr-chip tone-violet">{formatShifts(tc)} TC</span> <span className="pr-chip tone-amber">{formatShifts(sub)} thay</span>
              </>
            }
          />
        </Col>
        <Col>
          <StatCard icon="bi-tags" label="Đơn giá ca mặc định">
            {month.data && <DefaultRateInput key={month.data.defaults.mainRate} month={month.data} onSaved={refreshSummary} />}
          </StatCard>
        </Col>
        <Col>
          <StatCard icon="bi-cash-stack" highlight label="Tổng quỹ lương dự kiến" value={s ? formatVnd(s.totalPayroll) : "…"} />
        </Col>
      </Row>

      <div className="d-flex flex-wrap gap-3 align-items-start mb-3">
        <div className="pr-tabs me-auto">
          {tabs.map((t) => (
            <button key={t.key} type="button" className={`pr-tab ${tab === t.key ? "is-active" : ""} tab-${t.key}`} onClick={() => setTab(t.key)}>
              <i className={`bi ${t.icon} pr-tab-icon`} aria-hidden="true" />
              {t.label}
              {t.count !== undefined && <span className="pr-tab-count">{t.count}</span>}
              {t.tag && <span className="pr-tab-tag">{t.tag}</span>}
            </button>
          ))}
        </div>
        <div className="pr-legend">
          <span className="text-secondary">Quy ước:</span>
          <span className="pr-cell-demo is-normal">1, 1,5, 2</span> Số ca
          <span className="pr-cell-demo is-tc">TC</span> Tăng cường
          <span className="pr-cell-demo is-zero">0</span> Vắng
          <span className="pr-cell-demo is-leave">x</span> Nghỉ phép
        </div>
      </div>

      {tab !== "timetable" && tab !== "rates" && month.data && (
        <StaffNotes month={month.data} teachers={month.data.teachers.filter((t) => matches(t, search))} />
      )}

      {tab === "timetable" ? (
        <TimetablePanel />
      ) : month.error ? (
        <ErrorAlert error={month.error} onRetry={() => void month.refetch()} />
      ) : !month.data ? (
        <Loading />
      ) : tab === "summary" ? (
        <SummaryTab ym={ym} rows={summary.data?.rows ?? null} month={month.data} search={search} onChanged={refreshSummary} onEditRates={() => setTab("rates")} />
      ) : tab === "rates" ? (
        <RatesTab month={month.data} search={search} onChanged={refreshSummary} onBack={() => setTab("summary")} />
      ) : (
        <TimesheetGrid key={`${ym.year}-${ym.month}-${tab}`} ym={ym} month={month.data} sheet={tab} search={search} onSaved={refreshSummary} />
      )}

      <StaffModal show={showStaff} teachers={month.data?.teachers ?? []} onHide={() => setShowStaff(false)} />
      <ConfirmDialog
        show={confirmClear}
        title={`Xóa trắng tháng ${ym.month}/${ym.year}`}
        body="Xóa toàn bộ ô chấm công THCS, THPT, Tăng cường, số ca dạy thay và thưởng của tháng này. Đơn giá và thời khóa biểu giữ nguyên. Không khôi phục được."
        confirmText="Xóa trắng"
        variant="danger"
        busy={clear.isPending}
        onConfirm={() => clear.mutate()}
        onCancel={() => setConfirmClear(false)}
      />
    </div>
  );
}

/** Ô sửa đơn giá ca mặc định ngay trên thẻ số liệu (như template). */
function DefaultRateInput({ month, onSaved }: { month: TimesheetMonth; onSaved: () => void }) {
  const toast = useToast();
  const queryClient = useQueryClient();
  const [text, setText] = useState(month.defaults.mainRate.toLocaleString("vi-VN"));
  const save = useMutation({
    mutationFn: (mainRate: number) => payrollApi.saveDefaults({ mainRate, tcRate: month.defaults.tcRate, applyToAll: false }),
    onSuccess: () => {
      toast.success("Đã lưu đơn giá ca mặc định.");
      void queryClient.invalidateQueries({ queryKey: ["payroll-month"] });
      onSaved();
    },
    onError: (e) => toast.error(e),
  });
  const commit = () => {
    const n = parseMoney(text);
    if (n === null || n < 0) {
      setText(month.defaults.mainRate.toLocaleString("vi-VN"));
      return;
    }
    setText(n.toLocaleString("vi-VN"));
    if (n !== month.defaults.mainRate) save.mutate(n);
  };
  return (
    <div className="d-flex align-items-center gap-2 mt-1">
      <Form.Control
        size="sm"
        className="pr-rate-input"
        value={text}
        aria-label="Đơn giá ca mặc định"
        onChange={(e) => setText(e.target.value)}
        onBlur={commit}
        onKeyDown={(e) => e.key === "Enter" && (e.target as HTMLInputElement).blur()}
      />
      <span className="small text-secondary">đ/ca</span>
    </div>
  );
}

/** "Quản lý GV": giáo viên lấy từ tài khoản có vai trò Giáo viên / Trợ giảng (thêm, khóa ở trang Người dùng). */
function StaffModal({ show, teachers, onHide }: { show: boolean; teachers: PayrollTeacher[]; onHide: () => void }) {
  return (
    <Modal show={show} onHide={onHide} centered scrollable>
      <Modal.Header closeButton>
        <Modal.Title as="h2" className="h5">
          <i className="bi bi-person-gear me-2" aria-hidden="true" />
          Danh sách giáo viên SClass
        </Modal.Title>
      </Modal.Header>
      <Modal.Body>
        <Alert variant="info" className="small py-2">
          Giáo viên / trợ giảng là các <strong>tài khoản</strong> có vai trò Giáo viên hoặc Trợ giảng. Thêm người mới, đổi vai trò hay khóa tài khoản ở
          trang <Link to="/admin/users">Người dùng</Link>.
        </Alert>
        <Table size="sm" className="mb-0 align-middle small">
          <thead className="table-light">
            <tr>
              <th className="text-center">STT</th>
              <th>Họ và tên</th>
              <th className="text-end">Ca chính / TC</th>
            </tr>
          </thead>
          <tbody>
            {teachers.map((t, i) => (
              <tr key={t.id}>
                <td className="text-center text-secondary">{i + 1}</td>
                <td>
                  <div className="d-flex align-items-center gap-2">
                    <Avatar name={t.fullName} index={i} />
                    <div>
                      <div className="fw-semibold">{t.fullName}</div>
                      <div className="text-secondary">
                        {t.roles.map((r) => ROLE_LABEL[r] ?? r).join(", ")}
                        {!t.isActive && " · đã khóa"}
                      </div>
                    </div>
                  </div>
                </td>
                <td className="text-end">
                  {formatVnd(t.mainRate)} / {formatVnd(t.tcRate)}
                </td>
              </tr>
            ))}
          </tbody>
        </Table>
      </Modal.Body>
      <Modal.Footer>
        <Link to="/admin/users" className="btn btn-sm btn-outline-primary me-auto">
          Mở trang Người dùng
        </Link>
        <Button size="sm" variant="secondary" onClick={onHide}>
          Đóng
        </Button>
      </Modal.Footer>
    </Modal>
  );
}

/** Bảng chấm công một khối (THCS / THPT / Tăng cường): giáo viên × ngày, ô tự lưu sau khi gõ. */
function TimesheetGrid({
  ym,
  month,
  sheet,
  search,
  onSaved,
}: {
  ym: YearMonth;
  month: TimesheetMonth;
  sheet: TimesheetSheet;
  search: string;
  onSaved: () => void;
}) {
  const toast = useToast();
  const queryClient = useQueryClient();
  const initial = useMemo(
    () => Object.fromEntries(month.cells.filter((c) => c.sheet === sheet).map((c) => [cellKey(c.teacherId, c.date, sheet), c.value])),
    [month, sheet],
  );
  const [values, setValues] = useState<Record<string, string>>(initial);
  const [drafts, setDrafts] = useState<Record<string, string>>({});
  const [invalid, setInvalid] = useState<Set<string>>(new Set());
  const [state, setState] = useState<"idle" | "pending" | "saving" | "saved" | "error">("idle");
  const pending = useRef(new Map<string, string>());
  const timer = useRef<number | undefined>(undefined);

  const flush = useCallback(async () => {
    window.clearTimeout(timer.current);
    if (pending.current.size === 0) return;
    const batch = [...pending.current.entries()];
    pending.current.clear();
    setState("saving");
    try {
      const result = await payrollApi.saveCells(
        ym.year,
        ym.month,
        batch.map(([key, value]) => {
          const [teacherId, date] = key.split("|");
          return { teacherId: teacherId!, date: date!, sheet, value };
        }),
      );
      setValues((v) => {
        const next = { ...v };
        result.cells.forEach((c) => {
          const k = cellKey(c.teacherId, c.date, sheet);
          if (c.value) next[k] = c.value;
          else delete next[k];
        });
        return next;
      });
      setState("saved");
      void queryClient.invalidateQueries({ queryKey: ["payroll-month", ym.year, ym.month] });
      onSaved();
    } catch (e) {
      batch.forEach(([k, v]) => pending.current.set(k, v));
      setState("error");
      toast.error(e);
    }
  }, [ym.year, ym.month, sheet, queryClient, onSaved, toast]);

  useEffect(() => () => void flush(), [flush]);

  const commit = (key: string) => {
    const draft = drafts[key];
    if (draft === undefined) return;
    setDrafts((d) => {
      const rest = { ...d };
      delete rest[key];
      return rest;
    });
    const normalized = normalizeCell(draft, sheet);
    if (normalized === null) {
      setInvalid((s) => new Set(s).add(key));
      toast.info(sheet === "TC" ? "Ghi số ca (0 – 10, VD 1 hoặc 1,5) hoặc x (nghỉ)." : "Ghi số ca (0 – 10, VD 1 hoặc 1,5), x (nghỉ) hoặc TC.");
      return;
    }
    setInvalid((s) => {
      const next = new Set(s);
      next.delete(key);
      return next;
    });
    if ((values[key] ?? "") === normalized) return;
    setValues((v) => ({ ...v, [key]: normalized }));
    pending.current.set(key, normalized);
    setState("pending");
    window.clearTimeout(timer.current);
    timer.current = window.setTimeout(() => void flush(), AUTOSAVE_MS);
  };

  const onKey = (e: React.KeyboardEvent<HTMLInputElement>, row: number, col: number) => {
    const moves: Record<string, [number, number]> = { Enter: [1, 0], ArrowDown: [1, 0], ArrowUp: [-1, 0], ArrowRight: [0, 1], ArrowLeft: [0, -1] };
    const move = moves[e.key];
    if (!move) return;
    if ((e.key === "ArrowRight" || e.key === "ArrowLeft") && e.currentTarget.value !== "" && e.currentTarget.selectionStart !== null) {
      const atEdge = e.key === "ArrowRight" ? e.currentTarget.selectionStart === e.currentTarget.value.length : e.currentTarget.selectionStart === 0;
      if (!atEdge) return;
    }
    e.preventDefault();
    const target = document.querySelector<HTMLInputElement>(`input[data-cell="${row + move[0]}-${col + move[1]}"]`);
    target?.focus();
    target?.select();
  };

  const teachers = month.teachers.filter((t) => matches(t, search));
  const total = (teacherId: string) =>
    month.days.reduce((sum, d) => {
      const n = Number(values[cellKey(teacherId, d, sheet)]);
      return Number.isFinite(n) ? sum + n : sum;
    }, 0);
  const sheetLabel = sheet === "TC" ? "Tăng cường" : `Khối ${sheet}`;

  return (
    <div className="pr-card">
      <div className="pr-card-head d-flex flex-wrap align-items-center gap-2">
        <div className="me-auto small text-secondary">
          Ghi số ca (1, 2, 1,5…), <strong>x</strong> = nghỉ phép, <strong>0</strong> = vắng
          {sheet !== "TC" && (
            <>
              , <strong>TC</strong> = 1 ca tăng cường
            </>
          )}
          . Enter / phím mũi tên để di chuyển; tự lưu.
        </div>
        <SaveBadge state={state} />
      </div>
      <div className="table-responsive timesheet-wrap">
        <table className="table table-sm mb-0 timesheet-grid">
          <thead>
            <tr>
              <th rowSpan={2} className="ts-sticky ts-stt text-center">STT</th>
              <th rowSpan={2} className="ts-sticky ts-name">
                Họ và tên GV <span className={`pr-sheet-tag sheet-${sheet}`}>{sheetLabel}</span>
              </th>
              {month.days.map((d) => (
                <th key={d} className={`text-center ts-dow ${isWeekend(d) ? "ts-weekend" : ""}`}>
                  {weekdayShort(d)}
                </th>
              ))}
              <th rowSpan={2} className="text-center ts-total">TỔNG CA</th>
            </tr>
            <tr>
              {month.days.map((d) => (
                <th key={d} className={`text-center ${isWeekend(d) ? "ts-weekend" : ""}`}>
                  {Number(d.slice(8))}
                </th>
              ))}
            </tr>
          </thead>
          <tbody>
            {teachers.length === 0 && (
              <tr>
                <td colSpan={month.days.length + 3} className="text-center text-secondary py-4">
                  {month.teachers.length === 0
                    ? "Chưa có giáo viên / trợ giảng. Gán vai trò Giáo viên hoặc Trợ giảng cho tài khoản ở trang Người dùng."
                    : "Không có giáo viên khớp tìm kiếm."}
                </td>
              </tr>
            )}
            {teachers.map((t, row) => {
              const index = month.teachers.indexOf(t);
              const rowTotal = total(t.id);
              return (
                <tr key={t.id}>
                  <td className="ts-sticky ts-stt text-center text-secondary">{index + 1}</td>
                  <td className="ts-sticky ts-name">
                    <div className="d-flex align-items-center gap-2">
                      <Avatar name={t.fullName} index={index} />
                      <span className="text-truncate" title={t.fullName}>{t.fullName}</span>
                    </div>
                  </td>
                  {month.days.map((d, col) => {
                    const key = cellKey(t.id, d, sheet);
                    const value = drafts[key] ?? displayCell(values[key] ?? "");
                    const stored = values[key] ?? "";
                    const kind = stored === "" ? "" : stored === "X" ? "is-leave" : stored === "TC" ? "is-tc" : stored === "0" ? "is-zero" : Number(stored) >= 2 ? "is-high" : "is-normal";
                    return (
                      <td key={d} className={isWeekend(d) ? "ts-weekend" : undefined}>
                        <input
                          className={`ts-cell ${kind} ${invalid.has(key) ? "is-invalid" : ""}`}
                          data-cell={`${row}-${col}`}
                          value={value}
                          aria-label={`${t.fullName} ngày ${Number(d.slice(8))}`}
                          maxLength={6}
                          onChange={(e) => setDrafts((x) => ({ ...x, [key]: e.target.value }))}
                          onBlur={() => commit(key)}
                          onFocus={(e) => e.currentTarget.select()}
                          onKeyDown={(e) => {
                            if (e.key === "Enter") commit(key);
                            onKey(e, row, col);
                          }}
                        />
                      </td>
                    );
                  })}
                  <td className="text-center ts-total">
                    <span className={`pr-total ${rowTotal > 0 ? "has-value" : ""}`}>{formatShifts(rowTotal)}</span>
                  </td>
                </tr>
              );
            })}
          </tbody>
        </table>
      </div>
    </div>
  );
}

const matches = (t: { fullName: string; userName: string }, search: string) =>
  !search || `${t.fullName} ${t.userName}`.toLowerCase().includes(search.trim().toLowerCase());

export function SaveBadge({ state }: { state: "idle" | "pending" | "saving" | "saved" | "error" }) {
  if (state === "idle") return null;
  const map = {
    pending: ["secondary", "Chờ lưu…"],
    saving: ["info", "Đang lưu…"],
    saved: ["success", "Đã lưu"],
    error: ["danger", "Lỗi lưu"],
  } as const;
  const [bg, text] = map[state];
  return (
    <Badge bg={bg} className="fw-normal">
      {state === "saving" && <Spinner size="sm" className="me-1" style={{ width: 10, height: 10 }} />}
      {text}
    </Badge>
  );
}

/** Bảng tổng hợp chấm công & tính lương: mỗi giáo viên một dòng; sửa dạy thay / thưởng ngay trên bảng. */
function SummaryTab({
  ym,
  rows,
  month,
  search,
  onChanged,
  onEditRates,
}: {
  ym: YearMonth;
  rows: Payslip[] | null;
  month: TimesheetMonth;
  search: string;
  onChanged: () => void;
  onEditRates: () => void;
}) {
  const toast = useToast();
  const queryClient = useQueryClient();
  const [detail, setDetail] = useState<Payslip | null>(null);
  const adjustments = useMemo(() => new Map(month.adjustments.map((a) => [a.teacherId, a])), [month.adjustments]);
  const order = useMemo(() => new Map(month.teachers.map((t, i) => [t.id, i])), [month.teachers]);
  const titleOf = (r: Payslip) => r.title ?? roleTitle(month.teachers.find((t) => t.id === r.teacherId)?.roles ?? []);

  const save = useMutation({
    mutationFn: (v: { teacherId: string; substituteShifts: number; bonus: number; note: string | null }) =>
      payrollApi.saveAdjustment(ym.year, ym.month, v.teacherId, v),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: ["payroll-month", ym.year, ym.month] });
      onChanged();
    },
    onError: (e) => toast.error(e),
  });

  if (!rows) return <Loading />;
  const shown = rows.filter((r) => matches(r, search));
  const commit = (r: Payslip, patch: Partial<{ substituteShifts: number; bonus: number; note: string | null }>) => {
    const current = adjustments.get(r.teacherId);
    const next = {
      teacherId: r.teacherId,
      substituteShifts: current?.substituteShifts ?? 0,
      bonus: current?.bonus ?? 0,
      note: current?.note ?? null,
      ...patch,
    };
    if (next.substituteShifts === (current?.substituteShifts ?? 0) && next.bonus === (current?.bonus ?? 0) && next.note === (current?.note ?? null)) return;
    save.mutate(next);
  };
  const dim = (n: number) => (n === 0 ? "text-secondary opacity-50" : "fw-semibold");

  return (
    <>
      <div className="pr-rule mb-3">
        <span className="pr-head-icon tone-teal" aria-hidden="true">
          <i className="bi bi-calculator" />
        </span>
        <div className="me-auto">
          <div className="fw-bold">Quy tắc tính tổng lương riêng khối THCS & khối THPT</div>
          <div className="small text-secondary">
            Lương THCS = Ca THCS × Đơn giá | Lương THPT = (Ca THPT + Dạy thay) × Đơn giá | Thực lĩnh = Lương cứng + Lương THCS + Lương THPT + Lương TC + Thưởng
          </div>
        </div>
        <Button size="sm" variant="outline-warning" className="pr-btn-amber" onClick={onEditRates}>
          <i className="bi bi-sliders me-1" aria-hidden="true" />
          Chỉnh sửa bảng hệ số & đơn giá riêng
        </Button>
      </div>

      <div className="pr-card">
        <div className="pr-card-head d-flex flex-wrap align-items-center gap-2">
          <div className="me-auto">
            <div className="fw-bold">Bảng tổng hợp chấm công & tính lương giáo viên</div>
            <div className="small text-secondary">Hiển thị tách riêng tổng lương khối THCS, khối THPT, tăng cường và thưởng tháng</div>
          </div>
          <span className="pr-chip tone-indigo">
            Tháng {ym.month}/{ym.year}
          </span>
        </div>
        <div className="table-responsive">
          <table className="table mb-0 align-middle pr-summary">
            <thead>
              <tr>
                <th className="text-center">STT</th>
                <th>Họ và tên</th>
                <th className="text-center">Ca THCS</th>
                <th className="text-center">Ca THPT</th>
                <th className="text-center" style={{ width: 90 }}>Dạy thay</th>
                <th className="text-end">
                  Lương/ca<div className="pr-th-sub">Ca chính</div>
                </th>
                <th className="text-end col-thcs">
                  Tổng lương<div className="pr-th-sub">Khối THCS</div>
                </th>
                <th className="text-end col-thpt">
                  Tổng lương<div className="pr-th-sub">Khối THPT</div>
                </th>
                <th className="text-center col-tc">Ca TC</th>
                <th className="text-end col-tc">
                  Lương/ca<div className="pr-th-sub">Tăng cường</div>
                </th>
                <th className="text-end col-base">
                  Lương cứng<div className="pr-th-sub">/ tháng</div>
                </th>
                <th className="text-end col-bonus" style={{ width: 140 }}>Thưởng (VNĐ)</th>
                <th className="text-end col-total">Thực lĩnh (VNĐ)</th>
                <th className="text-center">Xem</th>
              </tr>
            </thead>
            <tbody>
              {shown.length === 0 && (
                <tr>
                  <td colSpan={14} className="text-center text-secondary py-4">
                    {rows.length === 0 ? "Chưa có giáo viên / trợ giảng." : "Không có giáo viên khớp tìm kiếm."}
                  </td>
                </tr>
              )}
              {shown.map((r) => {
                const i = order.get(r.teacherId) ?? 0;
                return (
                  <tr key={r.teacherId}>
                    <td className="text-center text-secondary">{i + 1}</td>
                    <td>
                      <div className="d-flex align-items-center gap-2">
                        <Avatar name={r.fullName} index={i} />
                        <div className="min-w-0">
                          <div className="fw-semibold text-truncate">{r.fullName}</div>
                          <div className="small text-secondary">{titleOf(r)}</div>
                        </div>
                      </div>
                    </td>
                    <td className={`text-center ${dim(r.thcsShifts)}`}>{formatShifts(r.thcsShifts)}</td>
                    <td className={`text-center ${dim(r.thptShifts)}`}>{formatShifts(r.thptShifts)}</td>
                    <td>
                      <Form.Control
                        size="sm"
                        className="text-center pr-mini-input"
                        defaultValue={r.substituteShifts ? formatShifts(r.substituteShifts) : ""}
                        key={`sub-${r.teacherId}-${r.substituteShifts}`}
                        placeholder="0"
                        aria-label={`Ca dạy thay của ${r.fullName}`}
                        onBlur={(e) => {
                          const n = Number(e.target.value.replace(",", ".") || 0);
                          if (!Number.isFinite(n) || n < 0) {
                            toast.info("Số ca dạy thay không hợp lệ.");
                            return;
                          }
                          commit(r, { substituteShifts: n });
                        }}
                      />
                    </td>
                    <td className="text-end">{formatVnd(r.mainRate)}</td>
                    <td className={`text-end col-thcs ${dim(r.thcsAmount)}`}>{formatVnd(r.thcsAmount)}</td>
                    <td className={`text-end col-thpt ${dim(r.thptAmount)}`}>{formatVnd(r.thptAmount)}</td>
                    <td className="text-center col-tc">
                      {r.tcShifts > 0 ? <span className="pr-chip tone-violet">{formatShifts(r.tcShifts)}</span> : <span className="text-secondary opacity-50">0</span>}
                    </td>
                    <td className="text-end col-tc text-violet">{formatVnd(r.tcRate)}</td>
                    <td className={`text-end col-base ${dim(r.baseSalary)}`}>{formatVnd(r.baseSalary)}</td>
                    <td className="col-bonus">
                      <Form.Control
                        size="sm"
                        className="text-end pr-mini-input"
                        defaultValue={r.bonus ? r.bonus.toLocaleString("vi-VN") : ""}
                        key={`bonus-${r.teacherId}-${r.bonus}`}
                        placeholder="0 đ"
                        aria-label={`Thưởng của ${r.fullName}`}
                        onBlur={(e) => commit(r, { bonus: parseMoney(e.target.value) ?? 0 })}
                      />
                    </td>
                    <td className={`text-end col-total ${r.total > 0 ? "fw-bold text-success" : "text-secondary"}`}>{formatVnd(r.total)}</td>
                    <td className="text-center">
                      <Button size="sm" variant="light" className="border" aria-label={`Xem phiếu lương ${r.fullName}`} onClick={() => setDetail(r)}>
                        <i className="bi bi-eye" aria-hidden="true" />
                      </Button>
                    </td>
                  </tr>
                );
              })}
            </tbody>
            {shown.length > 0 && (
              <tfoot>
                <tr className="fw-bold">
                  <td colSpan={12} className="text-end">Tổng quỹ lương</td>
                  <td className="text-end col-total text-success">{formatVnd(shown.reduce((s, r) => s + r.total, 0))}</td>
                  <td />
                </tr>
              </tfoot>
            )}
          </table>
        </div>
        <PayslipModal payslip={detail} ym={ym} onHide={() => setDetail(null)} />
      </div>
    </>
  );
}

/** Phiếu lương chi tiết một người. */
function PayslipBreakdown({ p }: { p: Payslip }) {
  const lines: [string, number, number, number][] = [
    ["Ca chính khối THCS", p.thcsShifts, p.mainRate, p.thcsAmount],
    ["Ca chính khối THPT + dạy thay", p.thptShifts + p.substituteShifts, p.mainRate, p.thptAmount],
    ["Ca tăng cường", p.tcShifts, p.tcRate, p.tcAmount],
  ];
  return (
    <Table size="sm" bordered className="mb-0 align-middle">
      <thead className="table-light">
        <tr>
          <th>Khoản mục tính lương</th>
          <th className="text-center">Số ca thực tế</th>
          <th className="text-end">Đơn giá áp dụng</th>
          <th className="text-end">Thành tiền (VNĐ)</th>
        </tr>
      </thead>
      <tbody>
        <tr>
          <td>Lương cứng</td>
          <td className="text-center text-secondary">—</td>
          <td className="text-end text-secondary">/ tháng</td>
          <td className="text-end">{formatVnd(p.baseSalary)}</td>
        </tr>
        {lines.map(([label, shifts, rate, amount]) => (
          <tr key={label}>
            <td>{label}</td>
            <td className="text-center">{formatShifts(shifts)}</td>
            <td className="text-end">{formatVnd(rate)}</td>
            <td className="text-end">{formatVnd(amount)}</td>
          </tr>
        ))}
        <tr>
          <td>Thưởng / khấu trừ</td>
          <td />
          <td />
          <td className="text-end">{formatVnd(p.bonus)}</td>
        </tr>
      </tbody>
      <tfoot>
        <tr className="fw-bold">
          <td colSpan={3} className="text-end">Thực lĩnh</td>
          <td className="text-end text-success">{formatVnd(p.total)}</td>
        </tr>
      </tfoot>
    </Table>
  );
}

function PayslipModal({ payslip, ym, onHide }: { payslip: Payslip | null; ym: YearMonth; onHide: () => void }) {
  return (
    <Modal show={payslip !== null} onHide={onHide} centered size="lg">
      {payslip && (
        <>
          <Modal.Header closeButton>
            <Modal.Title as="h2" className="h5">
              <i className="bi bi-receipt me-2" aria-hidden="true" />
              Chi tiết chấm công — {payslip.fullName} (tháng {ym.month}/{ym.year})
            </Modal.Title>
          </Modal.Header>
          <Modal.Body>
            <PayslipBreakdown p={payslip} />
            <div className="small text-secondary mt-2">
              Ngày nghỉ phép: {payslip.leaveDays}
              {payslip.note && <> · Ghi chú: {payslip.note}</>}
            </div>
          </Modal.Body>
        </>
      )}
    </Modal>
  );
}

/** Bảng thiết lập hệ số & đơn giá lương riêng (Admin), như template. */
function RatesTab({ month, search, onChanged, onBack }: { month: TimesheetMonth; search: string; onChanged: () => void; onBack: () => void }) {
  const toast = useToast();
  const queryClient = useQueryClient();
  const [main, setMain] = useState(month.defaults.mainRate.toLocaleString("vi-VN"));
  const [tc, setTc] = useState(month.defaults.tcRate.toLocaleString("vi-VN"));
  const [confirmAll, setConfirmAll] = useState(false);

  const invalidate = () => {
    void queryClient.invalidateQueries({ queryKey: ["payroll-month"] });
    onChanged();
  };
  const saveDefaults = useMutation({
    mutationFn: () => payrollApi.saveDefaults({ mainRate: parseMoney(main) ?? 0, tcRate: parseMoney(tc) ?? 0, applyToAll: true }),
    onSuccess: () => {
      toast.success("Đã áp dụng đơn giá cho toàn bộ giáo viên.");
      setConfirmAll(false);
      invalidate();
    },
    onError: (e) => toast.error(e),
  });
  const saveRate = useMutation({
    mutationFn: (v: { teacher: PayrollTeacher; mainRate: number; tcRate: number; baseSalary: number; title: string | null; note: string | null }) =>
      payrollApi.saveRate(v.teacher.id, { mainRate: v.mainRate, tcRate: v.tcRate, baseSalary: v.baseSalary, title: v.title, note: v.note }),
    onSuccess: (t) => {
      toast.success(`Đã lưu đơn giá của ${t.fullName}.`);
      invalidate();
    },
    onError: (e) => toast.error(e),
  });

  const shown = month.teachers.filter((t) => matches(t, search));
  return (
    <div className="pr-card">
      <div className="pr-card-head d-flex flex-wrap gap-3 justify-content-between">
        <div className="d-flex gap-3">
          <span className="pr-head-icon tone-amber" aria-hidden="true">
            <i className="bi bi-sliders" />
          </span>
          <div>
            <div className="fw-bold">Bảng thiết lập hệ số & đơn giá lương riêng (Admin)</div>
            <div className="small text-secondary">Điền mức lương 1 ca trợ giảng (dùng cho THCS, THPT, dạy thay) & 1 ca tăng cường cho từng người.</div>
          </div>
        </div>
        <div className="pr-batch">
          <div className="small fw-semibold mb-1">Áp dụng nhanh tất cả:</div>
          <div className="d-flex flex-wrap gap-2 align-items-center">
            <label className="pr-batch-field tone-sky">
              Trợ giảng:
              <input value={main} onChange={(e) => setMain(e.target.value)} aria-label="Đơn giá ca chính cho tất cả" /> đ
            </label>
            <label className="pr-batch-field tone-violet">
              Tăng cường:
              <input value={tc} onChange={(e) => setTc(e.target.value)} aria-label="Đơn giá ca tăng cường cho tất cả" /> đ
            </label>
            <Button size="sm" variant="dark" disabled={saveDefaults.isPending} onClick={() => setConfirmAll(true)}>
              Áp dụng cho toàn bộ GV
            </Button>
          </div>
        </div>
      </div>
      <div className="table-responsive">
        <table className="table mb-0 align-middle pr-summary">
          <thead>
            <tr>
              <th className="text-center">STT</th>
              <th>Họ và tên giáo viên</th>
              <th className="text-center" style={{ width: 200 }}>Vai trò / chức danh</th>
              <th className="text-end col-thcs" style={{ width: 200 }}>
                Lương / 1 ca trợ giảng<div className="pr-th-sub">(Tính cho THCS, THPT, dạy thay)</div>
              </th>
              <th className="text-end col-tc" style={{ width: 200 }}>
                Lương / 1 ca tăng cường<div className="pr-th-sub">(Tính cho bảng tăng cường & TC)</div>
              </th>
              <th className="text-end col-base" style={{ width: 180 }}>
                Lương cứng<div className="pr-th-sub">(Cố định mỗi tháng)</div>
              </th>
              <th>Ghi chú mức lương</th>
              <th />
            </tr>
          </thead>
          <tbody>
            {shown.map((t) => (
              <RateRow
                key={`${t.id}-${t.mainRate}-${t.tcRate}-${t.baseSalary}-${t.title}`}
                index={month.teachers.indexOf(t)}
                teacher={t}
                busy={saveRate.isPending}
                onSave={(v) => saveRate.mutate({ teacher: t, ...v })}
              />
            ))}
          </tbody>
        </table>
      </div>
      <div className="p-3 small">
        <Button variant="link" size="sm" className="p-0" onClick={onBack}>
          ← Quay về bảng tổng hợp
        </Button>
      </div>

      <ConfirmDialog
        show={confirmAll}
        title="Áp dụng cho toàn bộ giáo viên"
        body={`Đặt ${main} đ / ca trợ giảng và ${tc} đ / ca tăng cường cho mọi giáo viên, trợ giảng (ghi đè đơn giá riêng; dùng làm đơn giá mặc định). Bảng lương các tháng tính lại theo đơn giá mới.`}
        confirmText="Áp dụng"
        busy={saveDefaults.isPending}
        onConfirm={() => saveDefaults.mutate()}
        onCancel={() => setConfirmAll(false)}
      />
    </div>
  );
}

function RateRow({
  index,
  teacher,
  busy,
  onSave,
}: {
  index: number;
  teacher: PayrollTeacher;
  busy: boolean;
  onSave: (v: { mainRate: number; tcRate: number; baseSalary: number; title: string | null; note: string | null }) => void;
}) {
  const [main, setMain] = useState(teacher.mainRate.toLocaleString("vi-VN"));
  const [tc, setTc] = useState(teacher.tcRate.toLocaleString("vi-VN"));
  const [base, setBase] = useState(teacher.baseSalary ? teacher.baseSalary.toLocaleString("vi-VN") : "");
  const [title, setTitle] = useState(teacher.title ?? "");
  const [note, setNote] = useState(teacher.note ?? "");
  const dirty =
    parseMoney(main) !== teacher.mainRate ||
    parseMoney(tc) !== teacher.tcRate ||
    (parseMoney(base) ?? 0) !== teacher.baseSalary ||
    title !== (teacher.title ?? "") ||
    note !== (teacher.note ?? "");
  const options = !title || TITLE_OPTIONS.includes(title) ? TITLE_OPTIONS : [...TITLE_OPTIONS, title];
  return (
    <tr>
      <td className="text-center text-secondary">{index + 1}</td>
      <td>
        <div className="d-flex align-items-center gap-2">
          <Avatar name={teacher.fullName} index={index} />
          <div>
            <div className="fw-semibold">{teacher.fullName}</div>
            <div className="small text-secondary">
              {teacher.roles.map((r) => ROLE_LABEL[r] ?? r).join(", ")}
              {!teacher.hasCustomRate && " · đang dùng đơn giá mặc định"}
            </div>
          </div>
        </div>
      </td>
      <td>
        <Form.Select size="sm" value={title} onChange={(e) => setTitle(e.target.value)} aria-label={`Chức danh ${teacher.fullName}`}>
          <option value="">{roleTitle(teacher.roles)} (theo vai trò)</option>
          {options.map((o) => (
            <option key={o} value={o}>
              {o}
            </option>
          ))}
        </Form.Select>
      </td>
      <td className="col-thcs">
        <div className="pr-money">
          <input value={main} onChange={(e) => setMain(e.target.value)} aria-label={`Lương ca chính ${teacher.fullName}`} />
          <span>đ</span>
        </div>
      </td>
      <td className="col-tc">
        <div className="pr-money tone-violet">
          <input value={tc} onChange={(e) => setTc(e.target.value)} aria-label={`Lương ca TC ${teacher.fullName}`} />
          <span>đ</span>
        </div>
      </td>
      <td className="col-base">
        <div className="pr-money tone-teal">
          <input value={base} placeholder="0" onChange={(e) => setBase(e.target.value)} aria-label={`Lương cứng ${teacher.fullName}`} />
          <span>đ</span>
        </div>
      </td>
      <td>
        <Form.Control size="sm" value={note} maxLength={500} placeholder="VD: Trợ giảng khối 12, tăng cường buổi tối…" onChange={(e) => setNote(e.target.value)} />
      </td>
      <td className="text-end">
        <Button
          size="sm"
          variant={dirty ? "primary" : "outline-secondary"}
          disabled={!dirty || busy}
          onClick={() => {
            const m = parseMoney(main);
            const t = parseMoney(tc);
            const b = parseMoney(base) ?? 0;
            if (m === null || t === null || m < 0 || t < 0 || b < 0) return;
            onSave({ mainRate: m, tcRate: t, baseSalary: b, title: title.trim() || null, note: note.trim() || null });
          }}
        >
          Lưu
        </Button>
      </td>
    </tr>
  );
}
