import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { Alert, Button, Card, Form } from "react-bootstrap";
import { useTranslation } from "react-i18next";
import { useMutation, useQueries, useQuery, useQueryClient } from "@tanstack/react-query";
import { payrollApi, timetableApi } from "../../services/api";
import { ErrorAlert, Loading } from "../../components/common/Feedback";
import { useToast } from "../../components/common/toast";
import { toApiError } from "../../services/apiClient";
import type { MyPayslip, Payslip, TimesheetSheet } from "../../types/api";
import {
  businessToday,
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
import { signedVnd, taughtRows, weeksOfMonth } from "./myTeaching";
import { MonthPicker, TimetableGrid, WeekPicker } from "./PayrollWidgets";
import { SaveBadge } from "./PayrollPage";

/** Giáo viên / trợ giảng xem phiếu lương tháng và lịch dạy của chính mình trên một trang (D-57). */
export function MyTeachingPage() {
  const { t } = useTranslation();
  const [ym, setYm] = useState<YearMonth>(currentYearMonth);
  const query = useQuery({ queryKey: ["my-payslip", ym.year, ym.month], queryFn: () => payrollApi.mine(ym.year, ym.month), retry: false });
  const data = query.data;

  return (
    <div className="my">
      {query.error && toApiError(query.error).status === 403 ? (
        <Alert variant="info">{t("myPay.noPayroll")}</Alert>
      ) : (
        <>
          <div className="my-top">
            <h2>{t("myPay.title", { ...ym })}</h2>
            <MonthPicker className="my-month" value={ym} onChange={setYm} />
          </div>
          {data ? (
            <>
              <PayslipStats p={data.payslip} ym={ym} />
              <div className="row g-3 mb-3">
                <div className="col-xl-7">
                  <PayslipCard p={data.payslip} />
                </div>
                <div className="col-xl-5">
                  <TaughtDaysCard ym={ym} days={data.days} />
                </div>
              </div>
              {data.canEdit && (
                <>
                  {/* key theo tháng: đổi tháng thì bảng và ghi chú nạp lại từ server */}
                  <MyTimesheetGrid key={`grid-${ym.year}-${ym.month}`} ym={ym} data={data} />
                  <MyNoteCard key={`note-${ym.year}-${ym.month}`} ym={ym} note={data.payslip.note} />
                </>
              )}
            </>
          ) : query.error ? (
            <ErrorAlert error={query.error} onRetry={() => void query.refetch()} />
          ) : (
            <Loading />
          )}
        </>
      )}
      <MyTimetable />
    </div>
  );
}

function PayslipStats({ p, ym }: { p: Payslip; ym: YearMonth }) {
  const { t } = useTranslation();
  const main = p.thcsShifts + p.thptShifts;
  const cells = [
    { icon: "bi-journal-check", tone: "tone-blue", label: t("myPay.mainShifts"), value: formatShifts(main), sub: t("myPay.substitute", { count: formatShifts(p.substituteShifts) }) },
    { icon: "bi-graph-up-arrow", tone: "tone-amber", label: t("myPay.tcShifts"), value: formatShifts(p.tcShifts), sub: t("myPay.leaveDays", { count: p.leaveDays }) },
    { icon: "bi-collection", tone: "tone-indigo", label: t("myPay.totalShifts"), value: formatShifts(main + p.substituteShifts + p.tcShifts), sub: t("myPay.monthLabel", { ...ym }) },
    { icon: "bi-cash-stack", tone: "tone-green", label: t("myPay.net"), value: signedVnd(p.total), sub: t("myPay.notClosed"), net: true },
  ];
  return (
    <div className="my-sum">
      {cells.map((c) => (
        <div key={c.icon} className="my-cell">
          <span className={`ic ${c.tone}`} aria-hidden="true">
            <i className={`bi ${c.icon}`} />
          </span>
          <div>
            <div className="l">{c.label}</div>
            <div className={`v ${c.net ? "is-net" : ""}`}>{c.value}</div>
            <div className="s">{c.sub}</div>
          </div>
        </div>
      ))}
    </div>
  );
}

/** Bảng lương chi tiết: 6 khoản mục, thưởng âm nằm ở dòng Khấu trừ; Thực lĩnh là số server tính. */
function PayslipCard({ p }: { p: Payslip }) {
  const { t } = useTranslation();
  const rows: { label: string; hint?: string; shifts?: string; rate?: string; amount: string; tone?: "pos" | "neg" }[] = [
    { label: t("myPay.base"), hint: t("myPay.baseHint"), shifts: "—", rate: "—", amount: p.baseSalary === 0 ? "—" : signedVnd(p.baseSalary) },
    { label: t("myPay.thcs"), shifts: formatShifts(p.thcsShifts), rate: formatVnd(p.mainRate), amount: formatVnd(p.thcsAmount) },
    {
      label: t("myPay.thpt"),
      hint: t("myPay.thptHint", { main: formatShifts(p.thptShifts), sub: formatShifts(p.substituteShifts) }),
      shifts: formatShifts(p.thptShifts + p.substituteShifts),
      rate: formatVnd(p.mainRate),
      amount: formatVnd(p.thptAmount),
    },
    { label: t("myPay.tcShifts"), shifts: formatShifts(p.tcShifts), rate: formatVnd(p.tcRate), amount: formatVnd(p.tcAmount) },
    { label: t("myPay.bonus"), amount: signedVnd(Math.max(p.bonus, 0), true), tone: p.bonus > 0 ? "pos" : undefined },
    { label: t("myPay.deduction"), amount: signedVnd(Math.min(p.bonus, 0)), tone: p.bonus < 0 ? "neg" : undefined },
  ];
  return (
    <div className="my-card">
      <div className="my-h">
        <i className="bi bi-receipt" aria-hidden="true" />
        <h3>{t("myPay.detailTitle")}</h3>
      </div>
      <div className="table-responsive">
        <table className="pl-t">
          <thead>
            <tr>
              <th>{t("myPay.colItem")}</th>
              <th className="c">{t("myPay.colShifts")}</th>
              <th className="r">{t("myPay.colRate")}</th>
              <th className="r">{t("myPay.colAmount")}</th>
            </tr>
          </thead>
          <tbody>
            {rows.map((r) => (
              <tr key={r.label}>
                <td className="it">
                  {r.label}
                  {r.hint && <small>{r.hint}</small>}
                </td>
                <td className="c">{r.shifts}</td>
                <td className="r">{r.rate}</td>
                <td className={`r ${r.tone ?? ""}`}>{r.amount}</td>
              </tr>
            ))}
          </tbody>
          <tfoot>
            <tr>
              <td colSpan={3}>{t("myPay.total")}</td>
              <td className="r">{signedVnd(p.total)}</td>
            </tr>
          </tfoot>
        </table>
      </div>
      {p.note && <div className="pl-note pr-note-text">{t("myPay.note", { note: p.note })}</div>}
      <div className="pl-note">
        <i className="bi bi-info-circle me-1" aria-hidden="true" />
        {t("myPay.footnote")}
      </div>
    </div>
  );
}

function TaughtDaysCard({ ym, days }: { ym: YearMonth; days: MyPayslip["days"] }) {
  const { t } = useTranslation();
  const weeks = useQueries({ queries: weeksOfMonth(ym).map((week) => ({ queryKey: ["my-timetable", week], queryFn: () => timetableApi.mine(week) })) });
  const loading = weeks.some((w) => w.isPending);
  const rows = taughtRows(days, weeks.flatMap((w) => (w.data ? [w.data] : [])));
  return (
    <div className="my-card">
      <div className="my-h">
        <i className="bi bi-calendar-check" aria-hidden="true" />
        <h3>{t("myPay.daysTitle")}</h3>
        {!loading && rows.length > 0 && <span className="ms-auto small text-secondary">{t("myPay.daysCount", { count: rows.length })}</span>}
      </div>
      {loading ? (
        <Loading />
      ) : rows.length === 0 ? (
        <div className="text-secondary small">{t("myPay.daysEmpty")}</div>
      ) : (
        <div className="dy-list" tabIndex={0} role="group" aria-label={t("myPay.daysTitle")}>
          {rows.map((r) => (
            <div key={r.key} className="dy">
              <div className="dy-d">
                <b>{r.date.slice(8)}</b>
                <span>Th {r.date.slice(5, 7)}</span>
              </div>
              <div className="dy-i">
                <b>{r.title}</b> · {r.weekday}
                <div>{r.detail}</div>
              </div>
              <span className={`dy-b ${r.kind}`}>{t(`myPay.${r.kind}`)}</span>
            </div>
          ))}
        </div>
      )}
      {weeks.some((w) => w.isError) && <div className="pl-note">{t("myPay.timetableError")}</div>}
    </div>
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
  const { t } = useTranslation();
  const thisWeek = mondayOf(businessToday());
  const [week, setWeek] = useState(thisWeek);
  const query = useQuery({ queryKey: ["my-timetable", week], queryFn: () => timetableApi.mine(week) });
  const data = query.data;
  return (
    <div className="my-card my-schedule">
      <div className="my-h">
        <i className="bi bi-calendar3-week" aria-hidden="true" />
        <h3>{t("myPay.scheduleTitle")}</h3>
        <WeekPicker value={week} onChange={setWeek} />
        {week === thisWeek && <span className="ms-auto small text-secondary">{t("myPay.currentWeek")}</span>}
      </div>
      {!data ? (
        query.error ? (
          <ErrorAlert error={query.error} onRetry={() => void query.refetch()} />
        ) : (
          <Loading />
        )
      ) : data.slots.length === 0 ? (
        <div className="text-center text-secondary py-4">
          <i className="bi bi-calendar-x fs-3 d-block mb-2" aria-hidden="true" />
          {t("myPay.scheduleEmpty")}
        </div>
      ) : (
        <TimetableGrid
          shifts={data.shifts}
          slots={data.slots}
          level={null}
          viewBy="shift"
          weekStart={week}
          days={[...new Set([...data.layout.days, ...data.slots.map((s) => s.dayOfWeek)])]}
        />
      )}
    </div>
  );
}
