import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { Alert, Button, Card, Col, Form, Nav, Row, Table } from "react-bootstrap";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { payrollApi, timetableApi } from "../../services/api";
import { PageHeader } from "../../components/common/DataTable";
import { ErrorAlert, Loading } from "../../components/common/Feedback";
import { useToast } from "../../components/common/toast";
import { toApiError } from "../../services/apiClient";
import type { MyPayslip, Payslip, TimesheetSheet } from "../../types/api";
import {
  currentYearMonth,
  displayCell,
  formatShifts,
  formatVnd,
  isWeekend,
  mondayOf,
  normalizeCell,
  weekdayShort,
  type YearMonth,
} from "./payrollShared";
import { MonthPicker, StatCard, TimetableGrid, WeekPicker } from "./PayrollWidgets";
import { PayslipBreakdown, SaveBadge } from "./PayrollPage";

/** Giáo viên / trợ giảng xem phiếu lương tháng và lịch dạy của chính mình (D-57). */
export function MyTeachingPage() {
  const [tab, setTab] = useState<"payslip" | "timetable">("payslip");
  return (
    <>
      <PageHeader title="Lịch dạy & lương của tôi" />
      <Nav variant="tabs" activeKey={tab} onSelect={(k) => setTab(k === "timetable" ? "timetable" : "payslip")} className="mb-3">
        <Nav.Item>
          <Nav.Link eventKey="payslip">
            <i className="bi bi-receipt me-1" aria-hidden="true" />
            Phiếu lương
          </Nav.Link>
        </Nav.Item>
        <Nav.Item>
          <Nav.Link eventKey="timetable">
            <i className="bi bi-calendar3-week me-1" aria-hidden="true" />
            Lịch dạy
          </Nav.Link>
        </Nav.Item>
      </Nav>
      {tab === "payslip" ? <MyPayslip /> : <MyTimetable />}
    </>
  );
}

function MyPayslip() {
  const [ym, setYm] = useState<YearMonth>(currentYearMonth);
  const query = useQuery({ queryKey: ["my-payslip", ym.year, ym.month], queryFn: () => payrollApi.mine(ym.year, ym.month), retry: false });

  if (query.error && toApiError(query.error).status === 403) {
    return <Alert variant="info">Tài khoản của bạn chưa có vai trò Giáo viên / Trợ giảng nên chưa có bảng lương.</Alert>;
  }

  const p = query.data?.payslip;
  return (
    <>
      <div className="d-flex justify-content-end mb-3">
        <MonthPicker value={ym} onChange={setYm} />
      </div>
      {query.error ? (
        <ErrorAlert error={query.error} onRetry={() => void query.refetch()} />
      ) : !query.data || !p ? (
        <Loading />
      ) : query.data.canEdit ? (
        <>
          <PayslipStats p={p} />
          {/* key theo tháng: đổi tháng thì bảng và ghi chú nạp lại từ server */}
          <MyTimesheetGrid key={`grid-${ym.year}-${ym.month}`} ym={ym} data={query.data} />
          <MyNoteCard key={`note-${ym.year}-${ym.month}`} ym={ym} note={p.note} />
          <Card className="border-0 shadow-sm">
            <Card.Body>
              <h2 className="h6 mb-3">Bảng lương tháng {ym.month}/{ym.year}</h2>
              <PayslipBreakdown p={p} />
            </Card.Body>
          </Card>
        </>
      ) : (
        <>
          <PayslipStats p={p} />
          <Row className="g-3">
            <Col lg={6}>
              <Card className="border-0 shadow-sm h-100">
                <Card.Body>
                  <h2 className="h6 mb-3">Bảng lương tháng {ym.month}/{ym.year}</h2>
                  <PayslipBreakdown p={p} />
                  {p.note && <div className="small text-secondary mt-2">Ghi chú: {p.note}</div>}
                </Card.Body>
              </Card>
            </Col>
            <Col lg={6}>
              <Card className="border-0 shadow-sm h-100">
                <Card.Body>
                  <h2 className="h6 mb-3">Các ngày có ca dạy</h2>
                  {query.data.days.length === 0 ? (
                    <div className="text-secondary small">Tháng này chưa có ngày nào được chấm công.</div>
                  ) : (
                    <Table size="sm" bordered className="mb-0 small">
                      <thead className="table-light">
                        <tr>
                          <th>Ngày</th>
                          <th className="text-center">THCS</th>
                          <th className="text-center">THPT</th>
                          <th className="text-center">Tăng cường</th>
                        </tr>
                      </thead>
                      <tbody>
                        {query.data.days.map((d) => (
                          <tr key={d.date}>
                            <td>
                              {weekdayShort(d.date)}, {d.date.slice(8)}/{d.date.slice(5, 7)}
                            </td>
                            <td className="text-center">{d.thcs ? displayCell(d.thcs) : ""}</td>
                            <td className="text-center">{d.thpt ? displayCell(d.thpt) : ""}</td>
                            <td className="text-center">{d.tc ? displayCell(d.tc) : ""}</td>
                          </tr>
                        ))}
                      </tbody>
                    </Table>
                  )}
                </Card.Body>
              </Card>
            </Col>
          </Row>
        </>
      )}
    </>
  );
}

function PayslipStats({ p }: { p: Payslip }) {
  return (
    <Row xs={1} sm={3} className="g-3 mb-3">
      <Col>
        <StatCard icon="bi-journal-check" label="Ca chính (THCS + THPT)" value={formatShifts(p.thcsShifts + p.thptShifts)} sub={`Dạy thay: ${formatShifts(p.substituteShifts)}`} />
      </Col>
      <Col>
        <StatCard icon="bi-graph-up-arrow" label="Ca tăng cường" value={formatShifts(p.tcShifts)} sub={`Nghỉ phép: ${p.leaveDays} ngày`} />
      </Col>
      <Col>
        <StatCard icon="bi-cash-stack" highlight label="Thực lĩnh dự kiến" value={formatVnd(p.total)} />
      </Col>
    </Row>
  );
}

const AUTOSAVE_MS = 700;
const cellKey = (date: string, sheet: TimesheetSheet) => `${date}|${sheet}`;

const ROWS: { sheet: TimesheetSheet; label: string }[] = [
  { sheet: "THCS", label: "Ca THCS" },
  { sheet: "THPT", label: "Ca THPT" },
  { sheet: "TC", label: "Ca Tăng cường" },
];

/** Các ngày yyyy-MM-dd của tháng. */
function daysOf(ym: YearMonth): string[] {
  const count = new Date(ym.year, ym.month, 0).getDate();
  const mm = String(ym.month).padStart(2, "0");
  return Array.from({ length: count }, (_, i) => `${ym.year}-${mm}-${String(i + 1).padStart(2, "0")}`);
}

/**
 * Bảng chấm công của trợ giảng: cùng kiểu ô với bảng quản trị nhưng chỉ có dòng của chính mình,
 * mỗi bảng (THCS / THPT / Tăng cường) một hàng. Ô tự lưu qua <c>/api/payroll/me/.../cells</c>.
 */
function MyTimesheetGrid({ ym, data }: { ym: YearMonth; data: MyPayslip }) {
  const toast = useToast();
  const queryClient = useQueryClient();
  const days = useMemo(() => daysOf(ym), [ym]);
  const [values, setValues] = useState<Record<string, string>>(() => {
    const init: Record<string, string> = {};
    data.days.forEach((d) => {
      if (d.thcs) init[cellKey(d.date, "THCS")] = d.thcs;
      if (d.thpt) init[cellKey(d.date, "THPT")] = d.thpt;
      if (d.tc) init[cellKey(d.date, "TC")] = d.tc;
    });
    return init;
  });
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
      const result = await payrollApi.saveMyCells(
        ym.year,
        ym.month,
        batch.map(([key, value]) => {
          const [date, sheet] = key.split("|") as [string, TimesheetSheet];
          return { date, sheet, value };
        }),
      );
      setValues((v) => {
        const next = { ...v };
        result.cells.forEach((c) => {
          const k = cellKey(c.date, c.sheet);
          if (c.value) next[k] = c.value;
          else delete next[k];
        });
        return next;
      });
      setState("saved");
      void queryClient.invalidateQueries({ queryKey: ["my-payslip", ym.year, ym.month] });
    } catch (e) {
      batch.forEach(([k, v]) => pending.current.set(k, v));
      setState("error");
      toast.error(e);
    }
  }, [ym.year, ym.month, queryClient, toast]);

  useEffect(() => () => void flush(), [flush]);

  const commit = (key: string, sheet: TimesheetSheet) => {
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
    const target = document.querySelector<HTMLInputElement>(`input[data-my-cell="${row + move[0]}-${col + move[1]}"]`);
    target?.focus();
    target?.select();
  };

  const total = (sheet: TimesheetSheet) =>
    days.reduce((sum, d) => {
      const n = Number(values[cellKey(d, sheet)]);
      return Number.isFinite(n) ? sum + n : sum;
    }, 0);

  return (
    <div className="pr-card mb-3">
      <div className="pr-card-head d-flex flex-wrap align-items-center gap-2">
        <div className="me-auto">
          <h2 className="h6 mb-1">
            Bảng chấm công chi tiết tháng {String(ym.month).padStart(2, "0")}/{ym.year}
          </h2>
          <div className="small text-secondary">
            Ghi số ca (1, 2, 1,5…), <strong>x</strong> = nghỉ phép, <strong>0</strong> = vắng, <strong>TC</strong> = 1 ca tăng cường (ở hàng THCS / THPT).
            Enter / phím mũi tên để di chuyển; tự lưu.
          </div>
        </div>
        <SaveBadge state={state} />
      </div>
      <div className="table-responsive timesheet-wrap">
        <table className="table table-sm mb-0 timesheet-grid">
          <thead>
            <tr>
              <th rowSpan={2} className="ts-sticky ts-my-label">Loại ca dạy</th>
              {days.map((d) => (
                <th key={d} className={`text-center ts-dow ${isWeekend(d) ? "ts-weekend" : ""}`}>
                  {weekdayShort(d)}
                </th>
              ))}
              <th rowSpan={2} className="text-center ts-total">TỔNG CA</th>
            </tr>
            <tr>
              {days.map((d) => (
                <th key={d} className={`text-center ${isWeekend(d) ? "ts-weekend" : ""}`}>
                  {Number(d.slice(8))}
                </th>
              ))}
            </tr>
          </thead>
          <tbody>
            {ROWS.map(({ sheet, label }, row) => {
              const rowTotal = total(sheet);
              return (
                <tr key={sheet}>
                  <td className="ts-sticky ts-my-label">
                    <span className={`pr-sheet-tag sheet-${sheet} ms-0`}>{label}</span>
                  </td>
                  {days.map((d, col) => {
                    const key = cellKey(d, sheet);
                    const value = drafts[key] ?? displayCell(values[key] ?? "");
                    const stored = values[key] ?? "";
                    const kind = stored === "" ? "" : stored === "X" ? "is-leave" : stored === "TC" ? "is-tc" : stored === "0" ? "is-zero" : Number(stored) >= 2 ? "is-high" : "is-normal";
                    return (
                      <td key={d} className={isWeekend(d) ? "ts-weekend" : undefined}>
                        <input
                          className={`ts-cell ${kind} ${invalid.has(key) ? "is-invalid" : ""}`}
                          data-my-cell={`${row}-${col}`}
                          value={value}
                          aria-label={`${label} ngày ${Number(d.slice(8))}`}
                          maxLength={6}
                          onChange={(e) => setDrafts((x) => ({ ...x, [key]: e.target.value }))}
                          onBlur={() => commit(key, sheet)}
                          onFocus={(e) => e.currentTarget.select()}
                          onKeyDown={(e) => {
                            if (e.key === "Enter") commit(key, sheet);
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

/** Ghi chú tháng của trợ giảng (VD "7/12 làm thay ca Dung lớp 10T3"); quản trị xem được ở bảng chấm công. */
function MyNoteCard({ ym, note }: { ym: YearMonth; note: string | null }) {
  const toast = useToast();
  const queryClient = useQueryClient();
  const [text, setText] = useState(note ?? "");
  const [saved, setSaved] = useState(note ?? "");
  const save = useMutation({
    mutationFn: () => payrollApi.saveMyNote(ym.year, ym.month, text.trim() === "" ? null : text.trim()),
    onSuccess: (r) => {
      setSaved(r.note ?? "");
      setText(r.note ?? "");
      toast.success("Đã lưu ghi chú.");
      void queryClient.invalidateQueries({ queryKey: ["my-payslip", ym.year, ym.month] });
    },
    onError: (e) => toast.error(e),
  });
  const dirty = text.trim() !== saved.trim();
  return (
    <Card className="border-0 shadow-sm mb-3">
      <Card.Body>
        <Form.Label htmlFor="my-timesheet-note" className="h6 mb-2">
          Ghi chú
        </Form.Label>
        <Form.Control
          id="my-timesheet-note"
          as="textarea"
          rows={3}
          maxLength={500}
          value={text}
          placeholder="VD: 7/12 làm thay ca Dung lớp 10T3"
          onChange={(e) => setText(e.target.value)}
        />
        <div className="d-flex align-items-center gap-2 mt-2">
          <span className="small text-secondary me-auto">{text.length}/500</span>
          <Button size="sm" disabled={!dirty || save.isPending} onClick={() => save.mutate()}>
            {save.isPending ? "Đang lưu…" : "Lưu ghi chú"}
          </Button>
        </div>
      </Card.Body>
    </Card>
  );
}

function MyTimetable() {
  const [week, setWeek] = useState(() => mondayOf(new Date()));
  const query = useQuery({ queryKey: ["my-timetable", week], queryFn: () => timetableApi.mine(week), placeholderData: (prev) => prev });
  if (query.error) return <ErrorAlert error={query.error} onRetry={() => void query.refetch()} />;
  if (!query.data) return <Loading />;
  return (
    <>
      <div className="d-flex flex-wrap align-items-center gap-2 mb-2">
        <WeekPicker value={week} onChange={setWeek} />
        <span className="small text-secondary">Các ca bạn đứng lớp hoặc trợ giảng trong tuần.</span>
      </div>
      <TimetableGrid
        shifts={query.data.shifts}
        slots={query.data.slots}
        level={null}
        viewBy="shift"
        weekStart={week}
        days={[...new Set([...query.data.layout.days, ...query.data.slots.map((s) => s.dayOfWeek)])]}
      />
    </>
  );
}
