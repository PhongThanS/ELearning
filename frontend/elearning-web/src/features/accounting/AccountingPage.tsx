import { useMemo, useState } from "react";
import { Button, Form, Modal } from "react-bootstrap";
import { useTranslation } from "react-i18next";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { accountingApi } from "../../services/api";
import { ErrorAlert, Loading } from "../../components/common/Feedback";
import { useToast } from "../../components/common/toast";
import type { AccountingOverview, AccountingStudent, LedgerKind, TuitionHistory, TuitionLevels, TuitionMonth, TuitionPaymentInput } from "../../types/api";
import { MonthPicker } from "../payroll/PayrollWidgets";
import { currentYearMonth, formatVnd, parseMoney, type YearMonth } from "../payroll/payrollShared";
import { ClassFeeTable, LedgerTable, SummaryCells } from "./AccountingTables";
import { ParentFields } from "./ParentFields";
import { MAX_CONTENT_LENGTH, contentWithClass, defaultEntryDate, isPastMonth } from "./accountingLogic";
import { TUITION_SCOPE, saveLevel, savePayment, saveProfile } from "./tuitionSave";
import "./accounting.css";

type Tab = "fee" | "students" | "book";
type SortKey = "name" | "classes" | "level" | "fee" | "status" | "owed" | "note";

const TABS: { key: Tab; label: string }[] = [
  { key: "fee", label: "Học phí theo lớp" },
  { key: "students", label: "Học viên" },
  { key: "book", label: "Sổ thu – chi" },
];
const LEVELS = [1, 2, 3, 0] as const;
const METHODS = ["Tiền mặt", "Chuyển khoản"];
const levelKey = (level: number) => (["level1", "level2", "level3"] as const)[level - 1];
const levelFee = (levels: TuitionLevels, level: number) => (level === 0 ? 0 : levels[levelKey(level)!]);
const lastName = (fullName: string) => fullName.trim().split(/\s+/).pop() ?? fullName;
const moneyText = (n: number) => n.toLocaleString("vi-VN");
const FREE_TAG_STYLE = { background: "#f1f5f9", color: "#64748b" } as const;

/** Kế toán học phí: học phí theo lớp, danh sách học viên (CK, thu / chưa thu, tháng nợ), sổ thu – chi (D-72). */
export function AccountingPage() {
  const { t } = useTranslation();
  const toast = useToast();
  const [ym, setYm] = useState<YearMonth>(currentYearMonth);
  const [tab, setTab] = useState<Tab>("fee");
  const [showEntry, setShowEntry] = useState(false);
  const [historyId, setHistoryId] = useState<string | null>(null);
  const query = useQuery({ queryKey: ["accounting", ym.year, ym.month], queryFn: () => accountingApi.overview(ym.year, ym.month) });
  const exportFile = useMutation({ mutationFn: () => accountingApi.export(ym.year, ym.month), onError: (e) => toast.error(e) });
  const data = query.data;
  const studentsLabel = `Học viên (${data?.students.length ?? 0})`;

  return (
    <div className="kt">
      <div className="kt-top">
        <h2>
          KẾ TOÁN THÁNG {ym.month}/{ym.year}
        </h2>
        <div className="ms-auto d-flex align-items-center gap-2 flex-wrap">
          <MonthPicker className="kt-month" value={ym} onChange={setYm} />
          <Button size="sm" variant="outline-success" disabled={exportFile.isPending} onClick={() => exportFile.mutate()}>
            <i className="bi bi-file-earmark-excel me-1" />
            {t("accounting.export")}
          </Button>
          <Button size="sm" onClick={() => setShowEntry(true)}>
            <i className="bi bi-plus-lg me-1" />
            Thêm phiếu thu / chi
          </Button>
        </div>
      </div>
      {query.isLoading && <Loading />}
      {query.isError && <ErrorAlert error={query.error} onRetry={() => query.refetch()} />}
      {data && (
        <>
          <SummaryCells data={data} />
          <div className="kt-card">
            <div className="kt-h">
              <i className="bi bi-calculator" />
              <h3>{(tab === "students" ? studentsLabel : TABS.find((x) => x.key === tab)!.label).toUpperCase()}</h3>
              <div className="kt-tabs ms-auto">
                {TABS.map((x) => (
                  <button key={x.key} type="button" className={tab === x.key ? "on" : ""} onClick={() => setTab(x.key)}>
                    {x.key === "students" ? studentsLabel : x.label}
                  </button>
                ))}
              </div>
            </div>
            <div className="table-responsive">
              {tab === "fee" && <ClassFeeTable data={data} />}
              {tab === "students" && <StudentsTable data={data} ym={ym} onOpen={setHistoryId} />}
              {tab === "book" && <LedgerTable data={data} />}
            </div>
          </div>
        </>
      )}
      {showEntry && <LedgerEntryModal ym={ym} classCodes={(data?.classes ?? []).map((c) => c.code)} onClose={() => setShowEntry(false)} />}
      {historyId && <HistoryModal studentId={historyId} ym={ym} onClose={() => setHistoryId(null)} />}
    </div>
  );
}

function StudentsTable({ data, ym, onOpen }: { data: AccountingOverview; ym: YearMonth; onOpen: (id: string) => void }) {
  const qc = useQueryClient();
  const toast = useToast();
  const [q, setQ] = useState("");
  const [cls, setCls] = useState("all");
  const [sort, setSort] = useState<{ key: SortKey | ""; dir: 1 | -1 }>({ key: "", dir: 1 });

  const refresh = () => qc.invalidateQueries({ queryKey: ["accounting", ym.year, ym.month] });
  const fail = (e: unknown) => toast.error(e);
  const profile = useMutation({
    scope: TUITION_SCOPE,
    mutationFn: (v: { id: string; patch: Parameters<typeof saveProfile>[2]; msg: string }) => saveProfile(v.id, ym, v.patch),
    onSuccess: (_r, v) => {
      toast.success(v.msg);
      return refresh();
    },
    onError: fail,
  });
  const pay = useMutation({
    scope: TUITION_SCOPE,
    mutationFn: (v: { id: string; patch: Partial<TuitionPaymentInput>; msg: string }) => savePayment(v.id, ym, ym, v.patch),
    onSuccess: (_r, v) => {
      toast.success(v.msg);
      return refresh();
    },
    onError: fail,
  });
  const levels = useMutation({
    scope: TUITION_SCOPE,
    mutationFn: (v: { level: number; fee: number }) => saveLevel(ym, { [levelKey(v.level)!]: v.fee }),
    onSuccess: (_r, v) => {
      toast.success(`Đã cập nhật mức ${v.level} = ${formatVnd(v.fee)}`);
      return refresh();
    },
    onError: fail,
  });

  const rows = useMemo(() => {
    const needle = q.trim().toLowerCase();
    const list = data.students.filter(
      (s) => (cls === "all" || s.classCodes.includes(cls)) && (needle === "" || `${s.fullName} ${s.userName}`.toLowerCase().includes(needle)),
    );
    if (!sort.key) return list;
    const value = (s: AccountingStudent): string | number => {
      switch (sort.key) {
        case "name":
          return `${lastName(s.fullName)} ${s.fullName}`;
        case "classes":
          return s.classCodes.join(",");
        case "level":
          return s.discountLevel === 0 ? 4 : s.discountLevel;
        case "fee":
          return s.fee;
        case "status":
          return s.isPaid ? 1 : 0;
        case "owed":
          return s.owedMonths.length * 100 + (s.owedMonths[0] ?? 0);
        default:
          return s.note ?? "~";
      }
    };
    return [...list].sort((a, b) => {
      const x = value(a);
      const y = value(b);
      const c = typeof x === "string" ? x.localeCompare(String(y), "vi") : x - (y as number);
      return c * sort.dir;
    });
  }, [data.students, q, cls, sort]);

  const unpaid = rows.filter((s) => !s.isPaid && s.discountLevel !== 0).length;
  const th = (key: SortKey, label: string, cn = "") => (
    <th className={`${cn} kt-s`} onClick={() => setSort((p) => (p.key === key ? { key, dir: p.dir === 1 ? -1 : 1 } : { key, dir: 1 }))}>
      {label} <span className="kt-ar">{sort.key === key ? (sort.dir > 0 ? "▲" : "▼") : "⇅"}</span>
    </th>
  );
  const commitLevel = (level: number, raw: string) => {
    const n = parseMoney(raw);
    if (n === null || n < 0 || n === levelFee(data.levels, level)) return;
    levels.mutate({ level, fee: n });
  };

  return (
    <>
      <div className="d-flex gap-2 flex-wrap align-items-center mb-2">
        <Form.Control type="search" size="sm" style={{ maxWidth: 280 }} placeholder="Tìm học viên…" value={q} onChange={(e) => setQ(e.target.value)} />
        <Form.Select size="sm" style={{ width: "auto" }} value={cls} onChange={(e) => setCls(e.target.value)} aria-label="Lọc theo lớp">
          <option value="all">Tất cả lớp</option>
          {data.classes.map((c) => (
            <option key={c.code}>{c.code}</option>
          ))}
        </Form.Select>
        <span className="small text-secondary ms-auto">
          {rows.length} học viên · <b className="text-danger">{unpaid}</b> chưa thu tháng {ym.month} · bấm ô Trạng thái để đổi Chưa thu ⇄ Đã thu
        </span>
        <div className="w-100 kt-lv">
          <span>
            Mức CK <i className="bi bi-pencil-square" title="Sửa số tiền rồi bấm Enter" />
          </span>
          {LEVELS.map((k) => (
            <label key={`${k}-${levelFee(data.levels, k)}`} className={`lv${k}`}>
              <b>{k}</b> =
              <input
                defaultValue={moneyText(levelFee(data.levels, k))}
                inputMode="numeric"
                disabled={k === 0}
                aria-label={`Học phí mức ${k}`}
                onBlur={(e) => commitLevel(k, e.target.value)}
                onKeyDown={(e) => e.key === "Enter" && e.currentTarget.blur()}
              />{" "}
              đ
            </label>
          ))}
        </div>
      </div>
      <table className="kt-t">
        <thead>
          <tr>
            <th className="c" style={{ width: 56 }}>
              STT
            </th>
            {th("name", "Học viên")}
            {th("classes", "Lớp", "c")}
            {th("level", "CK", "c")}
            {th("fee", "Học phí", "r")}
            {th("status", "Trạng thái", "c")}
            {th("owed", "Chưa đóng", "c")}
            {th("note", "Ghi chú")}
          </tr>
        </thead>
        <tbody>
          {rows.map((s, j) => (
            <tr key={s.id}>
              <td className="c text-secondary">{j + 1}</td>
              <td>
                <a className="kt-name" role="button" tabIndex={0} onClick={() => onOpen(s.id)} onKeyDown={(e) => e.key === "Enter" && onOpen(s.id)} title="Xem lịch sử đóng học phí">
                  {s.fullName}
                </a>
                <div className="small text-secondary font-monospace">{s.userName}</div>
              </td>
              <td className="c">{s.classCodes.join(", ")}</td>
              <td className="c">
                <Form.Select
                  size="sm"
                  className={`kt-cksel lv${s.discountLevel}`}
                  value={s.discountLevel}
                  title="Mức chiết khấu"
                  aria-label={`Mức CK của ${s.fullName}`}
                  onChange={(e) => {
                    const level = Number(e.target.value);
                    profile.mutate({ id: s.id, patch: { discountLevel: level }, msg: `Đã đổi mức CK — học phí ${formatVnd(levelFee(data.levels, level))}` });
                  }}
                >
                  {LEVELS.map((v) => (
                    <option key={v} value={v}>
                      {v}
                    </option>
                  ))}
                </Form.Select>
              </td>
              <td className="r">
                {s.discountLevel === 0 ? (
                  <span className="text-secondary">0 đ</span>
                ) : (
                  <>
                    <div className={`kt-feebox ${s.feeOverridden ? "man" : ""}`}>
                      <Form.Control
                        key={s.fee}
                        size="sm"
                        className="kt-fee"
                        inputMode="numeric"
                        defaultValue={moneyText(s.fee)}
                        aria-label={`Học phí của ${s.fullName}`}
                        title="Theo mức CK — có thể sửa tay"
                        onBlur={(e) => {
                          const n = parseMoney(e.target.value);
                          if (n === null || n < 0 || n === s.fee) return;
                          pay.mutate({ id: s.id, patch: { feeOverride: n === levelFee(data.levels, s.discountLevel) ? null : n }, msg: `Đã sửa học phí tháng ${ym.month} — ${formatVnd(n)}` });
                        }}
                        onKeyDown={(e) => e.key === "Enter" && e.currentTarget.blur()}
                      />
                      <span>đ</span>
                    </div>
                    {s.feeOverridden && (
                      <a
                        className="kt-reset"
                        role="button"
                        tabIndex={0}
                        title={`Về lại học phí theo CK (${formatVnd(levelFee(data.levels, s.discountLevel))})`}
                        onClick={() => pay.mutate({ id: s.id, patch: { feeOverride: null }, msg: "Đã đặt lại học phí theo CK" })}
                      >
                        sửa tay · về theo CK
                      </a>
                    )}
                  </>
                )}
              </td>
              <td className="c">
                {s.discountLevel === 0 ? (
                  <span className="kt-tag" style={FREE_TAG_STYLE}>
                    Miễn phí
                  </span>
                ) : (
                  <button
                    type="button"
                    className={`kt-tag kt-btn ${s.isPaid ? "ok" : "no"}`}
                    title="Bấm để đổi trạng thái"
                    onClick={() =>
                      pay.mutate({
                        id: s.id,
                        patch: { isPaid: !s.isPaid },
                        msg: s.isPaid ? "Đã chuyển về Chưa thu" : `Đã thu học phí tháng ${ym.month} — ${s.fullName}`,
                      })
                    }
                  >
                    <i className={`bi ${s.isPaid ? "bi-check-circle-fill" : "bi-circle"} me-1`} />
                    {s.isPaid ? "Đã thu" : "Chưa thu"}
                  </button>
                )}
              </td>
              <td className="c">{s.owedMonths.length ? <span className="kt-owe">Tháng {s.owedMonths.join(", ")}</span> : <span className="text-secondary">—</span>}</td>
              <td>
                <Form.Control
                  key={s.note ?? ""}
                  size="sm"
                  className="kt-note"
                  defaultValue={s.note ?? ""}
                  placeholder="Thêm ghi chú…"
                  maxLength={500}
                  aria-label={`Ghi chú của ${s.fullName}`}
                  onBlur={(e) => {
                    const note = e.target.value.trim();
                    if (note !== (s.note ?? "")) profile.mutate({ id: s.id, patch: { note: note || null }, msg: "Đã lưu ghi chú" });
                  }}
                />
              </td>
            </tr>
          ))}
          {rows.length === 0 && (
            <tr>
              <td colSpan={8} className="c text-secondary py-4">
                Không có học viên phù hợp
              </td>
            </tr>
          )}
        </tbody>
      </table>
    </>
  );
}

function LedgerEntryModal({ ym, classCodes, onClose }: { ym: YearMonth; classCodes: string[]; onClose: () => void }) {
  const { t } = useTranslation();
  const qc = useQueryClient();
  const toast = useToast();
  const [kind, setKind] = useState<LedgerKind>("INCOME");
  const [date, setDate] = useState(() => defaultEntryDate(ym));
  const [content, setContent] = useState("");
  const [amount, setAmount] = useState("");
  const [classCode, setClassCode] = useState("");
  const parsed = parseMoney(amount);
  // Lớp chỉ dùng cho phiếu thu; ghi vào Nội dung, không có cột riêng
  const fullContent = contentWithClass(content, kind === "INCOME" ? classCode : "");
  const tooLong = fullContent.length > MAX_CONTENT_LENGTH;
  const valid = fullContent !== "" && !tooLong && parsed !== null && parsed > 0 && date !== "";
  const save = useMutation({
    mutationFn: () => accountingApi.createLedger({ date, kind, content: fullContent, amount: parsed ?? 0 }),
    onSuccess: async () => {
      toast.success(kind === "INCOME" ? "Đã ghi phiếu thu" : "Đã ghi phiếu chi");
      await qc.invalidateQueries({ queryKey: ["accounting"] });
      onClose();
    },
    onError: (e) => toast.error(e),
  });
  return (
    <Modal show onHide={onClose} centered>
      <Modal.Header closeButton>
        <Modal.Title>Thêm phiếu thu / chi</Modal.Title>
      </Modal.Header>
      <Modal.Body className="d-flex flex-column gap-3">
        <Form.Group controlId="ledger-kind">
          <Form.Label>Loại</Form.Label>
          <Form.Select value={kind} onChange={(e) => setKind(e.target.value as LedgerKind)}>
            <option value="INCOME">Phiếu thu</option>
            <option value="EXPENSE">Phiếu chi</option>
          </Form.Select>
        </Form.Group>
        <Form.Group controlId="ledger-date">
          <Form.Label>Ngày</Form.Label>
          <Form.Control type="date" value={date} onChange={(e) => setDate(e.target.value)} />
        </Form.Group>
        <Form.Group controlId="ledger-content">
          <Form.Label>Nội dung</Form.Label>
          <Form.Control value={content} maxLength={MAX_CONTENT_LENGTH} isInvalid={tooLong} placeholder="VD: Thu học phí tháng 12 — Nguyễn Văn A" onChange={(e) => setContent(e.target.value)} />
          <Form.Control.Feedback type="invalid">
            {t("accounting.contentTooLong", { length: fullContent.length, max: MAX_CONTENT_LENGTH })}
          </Form.Control.Feedback>
        </Form.Group>
        <Form.Group controlId="ledger-amount">
          <Form.Label>Số tiền (đ)</Form.Label>
          <Form.Control value={amount} inputMode="numeric" placeholder="VD: 1.200.000" onChange={(e) => setAmount(e.target.value)} />
        </Form.Group>
        {kind === "INCOME" && (
          <Form.Group controlId="ledger-class">
            <Form.Label>{t("accounting.ledgerClass")}</Form.Label>
            <Form.Select value={classCode} onChange={(e) => setClassCode(e.target.value)}>
              <option value="">—</option>
              {classCodes.map((c) => (
                <option key={c} value={c}>
                  {c}
                </option>
              ))}
            </Form.Select>
          </Form.Group>
        )}
      </Modal.Body>
      <Modal.Footer>
        <Button variant="secondary" onClick={onClose}>
          Hủy
        </Button>
        <Button disabled={!valid || save.isPending} onClick={() => save.mutate()}>
          Lưu phiếu
        </Button>
      </Modal.Footer>
    </Modal>
  );
}

/** Lịch sử đóng học phí của một học viên từ đầu năm học (tháng 9) đến tháng đang xem. */
function HistoryModal({ studentId, ym, onClose }: { studentId: string; ym: YearMonth; onClose: () => void }) {
  const { t } = useTranslation();
  const qc = useQueryClient();
  const toast = useToast();
  const key = ["accounting", "history", studentId, ym.year, ym.month];
  const query = useQuery({ queryKey: key, queryFn: () => accountingApi.history(studentId, ym.year, ym.month) });
  const h = query.data;
  const apply = (next: TuitionHistory) => {
    qc.setQueryData(key, next);
    return qc.invalidateQueries({ queryKey: ["accounting", ym.year, ym.month] });
  };
  const fail = (e: unknown) => toast.error(e);
  const profile = useMutation({
    scope: TUITION_SCOPE,
    mutationFn: (patch: Parameters<typeof saveProfile>[2]) => saveProfile(studentId, ym, patch),
    onSuccess: apply,
    onError: fail,
  });
  const payment = useMutation({
    scope: TUITION_SCOPE,
    mutationFn: (v: { at: YearMonth; patch: Partial<TuitionPaymentInput> }) => savePayment(studentId, v.at, ym, v.patch),
    onSuccess: apply,
    onError: fail,
  });

  const free = h?.discountLevel === 0;
  const owed = h && !free ? h.months.filter((m) => !m.isPaid && m.fee > 0) : [];
  const paid = h && !free ? h.months.filter((m) => m.isPaid).reduce((a, m) => a + m.fee, 0) : 0;
  const debt = owed.reduce((a, m) => a + m.fee, 0);
  const save = (m: TuitionMonth, patch: Partial<TuitionPaymentInput>) => payment.mutate({ at: { year: m.year, month: m.month }, patch });

  return (
    <Modal show onHide={onClose} size="xl" centered scrollable>
      <Modal.Header closeButton>
        <Modal.Title>Lịch sử đóng học phí{h ? ` · ${h.fullName}` : ""}</Modal.Title>
      </Modal.Header>
      <Modal.Body>
        {query.isLoading && <Loading />}
        {query.isError && <ErrorAlert error={query.error} onRetry={() => query.refetch()} />}
        {h && (
          <div className="kh-paper">
            <div className="kh-info">
              <div>
                <span>Học viên</span>
                <b>{h.fullName}</b>
              </div>
              <div>
                <span>Tên đăng nhập</span>
                <b className="font-monospace">{h.userName}</b>
              </div>
              <div>
                <span>Lớp</span>
                <b>{h.classCodes.join(", ")}</b>
              </div>
              <div>
                <span>Mức CK</span>
                <Form.Select
                  size="sm"
                  className={`fw-bold kt-cksel lv${h.discountLevel}`}
                  style={{ width: "auto", margin: "2px 0 0" }}
                  value={h.discountLevel}
                  onChange={(e) => profile.mutate({ discountLevel: Number(e.target.value) })}
                >
                  {LEVELS.map((v) => (
                    <option key={v} value={v}>
                      Mức {v} · {formatVnd(levelFee(h.levels, v))}
                    </option>
                  ))}
                </Form.Select>
              </div>
            </div>
            <ParentFields history={h} historyKey={key} />
            <div className="kh-sum">
              <div>
                <span>Đã đóng</span>
                <b style={{ color: "#15803d" }}>{formatVnd(paid)}</b>
              </div>
              <div>
                <span>Còn nợ</span>
                <b style={{ color: debt ? "#dc2626" : "#0c2363" }}>{formatVnd(debt)}</b>
              </div>
              <div>
                <span>Tháng chưa đóng</span>
                <b style={{ color: owed.length ? "#dc2626" : "#0c2363" }}>{free ? "Miễn phí" : owed.length ? owed.map((m) => m.month).join(", ") : "Không"}</b>
              </div>
            </div>
            <div className="table-responsive">
              <table className="kt-t kh-t">
                <thead>
                  <tr>
                    <th>Tháng</th>
                    <th className="r">Học phí</th>
                    <th className="c">Trạng thái</th>
                    <th className="c">Ngày thu</th>
                    <th className="c">Hình thức</th>
                    <th>Ghi chú</th>
                  </tr>
                </thead>
                <tbody>
                  {[...h.months].reverse().map((m) => (
                    <tr key={`${m.year}-${m.month}`}>
                      <td className="fw-bold text-nowrap">
                        Tháng {m.month}/{m.year}
                      </td>
                      <td className="r">
                        <Form.Control
                          key={`${m.fee}-${free}`}
                          size="sm"
                          className="kh-fee"
                          disabled={free}
                          defaultValue={moneyText(free ? 0 : m.fee)}
                          title="Sửa học phí tháng này"
                          onBlur={(e) => {
                            const n = parseMoney(e.target.value);
                            if (n === null || n < 0 || n === m.fee) return;
                            save(m, { feeOverride: n === levelFee(h.levels, h.discountLevel) ? null : n });
                          }}
                        />
                      </td>
                      <td className="c">
                        {free ? (
                          <span className="kt-tag" style={FREE_TAG_STYLE}>
                            Miễn phí
                          </span>
                        ) : (
                          <button type="button" className={`kt-tag kt-btn ${m.isPaid ? "ok" : "no"}`} title="Bấm để đổi" onClick={() => save(m, { isPaid: !m.isPaid, paidDate: null, method: null })}>
                            <i className={`bi ${m.isPaid ? "bi-check-circle-fill" : "bi-circle"} me-1`} />
                            {m.isPaid ? "Đã thu" : "Chưa thu"}
                          </button>
                        )}
                      </td>
                      <td className="c">
                        <Form.Control
                          key={m.paidDate ?? ""}
                          type="date"
                          size="sm"
                          disabled={free || !m.isPaid}
                          defaultValue={m.paidDate ?? ""}
                          onBlur={(e) => e.target.value !== (m.paidDate ?? "") && save(m, { paidDate: e.target.value || null })}
                        />
                      </td>
                      <td className="c">
                        <Form.Select size="sm" disabled={free || !m.isPaid} value={m.method ?? ""} onChange={(e) => save(m, { method: e.target.value || null })}>
                          <option value="">—</option>
                          {METHODS.map((x) => (
                            <option key={x}>{x}</option>
                          ))}
                        </Form.Select>
                      </td>
                      <td>
                        <Form.Control
                          key={m.note ?? ""}
                          size="sm"
                          aria-label={`Ghi chú tháng ${m.month}/${m.year}`}
                          defaultValue={m.note ?? ""}
                          maxLength={500}
                          placeholder={m.isPaid || free ? "Ghi chú…" : isPastMonth(m) ? t("accounting.overdue") : "Chưa thu"}
                          onBlur={(e) => e.target.value.trim() !== (m.note ?? "") && save(m, { note: e.target.value.trim() || null })}
                        />
                      </td>
                    </tr>
                  ))}
                </tbody>
                <tfoot>
                  <tr>
                    <td className="text-nowrap">TỔNG NĂM HỌC</td>
                    <td className="r">{formatVnd(free ? 0 : h.months.reduce((a, m) => a + m.fee, 0))}</td>
                    <td colSpan={4} />
                  </tr>
                </tfoot>
              </table>
            </div>
            <div className="kh-note">
              <span>Ghi chú học viên (hiện ở cột Ghi chú của bảng)</span>
              <Form.Control
                key={h.note ?? ""}
                size="sm"
                defaultValue={h.note ?? ""}
                maxLength={500}
                placeholder="Thêm ghi chú…"
                onBlur={(e) => e.target.value.trim() !== (h.note ?? "") && profile.mutate({ note: e.target.value.trim() || null })}
              />
            </div>
            <div className="small text-secondary mt-2">
              <i className="bi bi-arrow-repeat me-1" />
              Mọi thay đổi trong popup tự cập nhật sang bảng Học viên, Học phí theo lớp và các ô số liệu.
            </div>
          </div>
        )}
      </Modal.Body>
      <Modal.Footer>
        <Button onClick={onClose}>Xong</Button>
      </Modal.Footer>
    </Modal>
  );
}
