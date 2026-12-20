import type { AccountingOverview } from "../../types/api";
import { formatDateOnly } from "../../utils/format";
import { formatVnd } from "../payroll/payrollShared";

/** Bốn ô số liệu đầu trang Kế toán (D-72). */
export function SummaryCells({ data }: { data: AccountingOverview }) {
  const s = data.summary;
  const cells = [
    { icon: "bi-receipt", bg: "#dbeafe", fg: "#1d4ed8", label: "Học phí phải thu", value: formatVnd(s.due), sub: `${s.studentCount} học viên` },
    {
      icon: "bi-wallet2",
      bg: "#dcfce7",
      fg: "#15803d",
      label: "Đã thu",
      value: formatVnd(s.collected),
      color: "#15803d",
      sub: `${s.due > 0 ? Math.round((s.collected / s.due) * 100) : 0}% kế hoạch`,
    },
    {
      icon: "bi-exclamation-circle",
      bg: "#ffe4e6",
      fg: "#be123c",
      label: "Còn phải thu",
      value: formatVnd(s.outstanding),
      color: "#dc2626",
      sub: `${s.debtorCount} học viên còn nợ`,
    },
    { icon: "bi-cash-stack", bg: "#fef3c7", fg: "#b45309", label: "Tổng chi (sổ thu – chi)", value: formatVnd(s.expense), sub: "Các phiếu chi trong tháng" },
  ];
  return (
    <div className="kt-sum">
      {cells.map((c) => (
        <div key={c.label} className="kt-cell">
          <span className="ic" style={{ background: c.bg, color: c.fg }}>
            <i className={`bi ${c.icon}`} />
          </span>
          <div>
            <div className="l">{c.label}</div>
            <div className="v" style={c.color ? { color: c.color } : undefined}>
              {c.value}
            </div>
            <div className="s">{c.sub}</div>
          </div>
        </div>
      ))}
    </div>
  );
}

/** Học phí theo lớp: sĩ số, đã đóng, phải thu, đã thu, còn lại và tỉ lệ thu. */
export function ClassFeeTable({ data }: { data: AccountingOverview }) {
  const s = data.summary;
  const paidTotal = data.students.filter((x) => x.isPaid).length;
  if (data.classes.length === 0) return <p className="text-secondary py-3 mb-0">Chưa có lớp đang hoạt động có học viên.</p>;
  return (
    <table className="kt-t">
      <thead>
        <tr>
          <th>Lớp</th>
          <th className="c">Sĩ số</th>
          <th className="c">Đã đóng</th>
          <th className="r">Phải thu</th>
          <th className="r">Đã thu</th>
          <th className="r">Còn lại</th>
          <th style={{ width: 170 }}>Tỉ lệ thu</th>
        </tr>
      </thead>
      <tbody>
        {data.classes.map((c) => {
          const p = c.studentCount ? c.paidCount / c.studentCount : 0;
          return (
            <tr key={c.code}>
              <td className="fw-bold" title={c.name}>
                {c.code}
              </td>
              <td className="c">{c.studentCount}</td>
              <td className="c">
                {c.paidCount}/{c.studentCount}
              </td>
              <td className="r">{formatVnd(c.due)}</td>
              <td className="r kt-in">{formatVnd(c.collected)}</td>
              <td className={`r ${c.due > c.collected ? "kt-out" : ""}`}>{formatVnd(c.due - c.collected)}</td>
              <td>
                <div className="d-flex align-items-center gap-2">
                  <div className="kt-bar flex-grow-1">
                    <i style={{ width: `${p * 100}%`, background: p >= 0.9 ? "#16a34a" : p >= 0.75 ? "#f59e0b" : "#dc2626" }} />
                  </div>
                  <small className="fw-semibold">{Math.round(p * 100)}%</small>
                </div>
              </td>
            </tr>
          );
        })}
      </tbody>
      <tfoot>
        <tr>
          <td>TỔNG</td>
          <td className="c">{s.studentCount}</td>
          <td className="c">{paidTotal}</td>
          <td className="r">{formatVnd(s.due)}</td>
          <td className="r">{formatVnd(s.collected)}</td>
          <td className="r">{formatVnd(s.outstanding)}</td>
          <td />
        </tr>
      </tfoot>
    </table>
  );
}

/** Sổ thu – chi của tháng. */
export function LedgerTable({ data }: { data: AccountingOverview }) {
  const income = data.ledger.filter((e) => e.kind === "INCOME").reduce((a, e) => a + e.amount, 0);
  const expense = data.ledger.filter((e) => e.kind === "EXPENSE").reduce((a, e) => a + e.amount, 0);
  if (data.ledger.length === 0) return <p className="text-secondary py-3 mb-0">Chưa có phiếu thu / chi nào trong tháng này.</p>;
  return (
    <table className="kt-t">
      <thead>
        <tr>
          <th style={{ width: 110 }}>Ngày</th>
          <th>Nội dung</th>
          <th className="c">Loại</th>
          <th className="r">Số tiền</th>
          <th className="c">Người ghi</th>
        </tr>
      </thead>
      <tbody>
        {data.ledger.map((e) => (
          <tr key={e.id}>
            <td>{formatDateOnly(e.date)}</td>
            <td>{e.content}</td>
            <td className="c">
              <span className={`kt-tag ${e.kind === "INCOME" ? "in" : "out"}`}>{e.kind === "INCOME" ? "Thu" : "Chi"}</span>
            </td>
            <td className={`r ${e.kind === "INCOME" ? "kt-in" : "kt-out"}`}>
              {e.kind === "INCOME" ? "+" : "−"}
              {formatVnd(e.amount)}
            </td>
            <td className="c text-secondary">{e.createdByName ?? "—"}</td>
          </tr>
        ))}
      </tbody>
      <tfoot>
        <tr>
          <td colSpan={3}>CHÊNH LỆCH THU – CHI (sổ tháng {data.month})</td>
          <td className="r" style={{ color: income - expense >= 0 ? "#15803d" : "#dc2626" }}>
            {formatVnd(income - expense)}
          </td>
          <td />
        </tr>
      </tfoot>
    </table>
  );
}
