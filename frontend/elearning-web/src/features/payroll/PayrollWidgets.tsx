import "./payroll.css";
import { Button } from "react-bootstrap";
import type { SchoolLevel, TimetableShift, TimetableSlot } from "../../types/api";
import { WEEK_DAYS, addDays, avatarTone, businessToday, dayOfWeekDate, initials, mondayOf, weekRangeLabel, type YearMonth } from "./payrollShared";

/**
 * Chọn tháng như template: hai ô chọn "Tháng 11" / "2026".
 * <c>className</c> (VD "kt-month", "my-month"): dùng kiểu ô chọn riêng của trang thay cho kiểu .pr-month.
 */
export function MonthPicker({ value, onChange, className }: { value: YearMonth; onChange: (ym: YearMonth) => void; className?: string }) {
  const thisYear = Number(businessToday().slice(0, 4));
  const years = Array.from({ length: 7 }, (_, i) => thisYear - 4 + i);
  if (!years.includes(value.year)) years.push(value.year);
  const select = className ? undefined : "form-select form-select-sm";
  return (
    <div className={className ?? "pr-month d-inline-flex align-items-center gap-1"} role="group" aria-label="Chọn tháng">
      <i className={`bi bi-calendar3 text-secondary ${className ? "" : "ms-2"}`} aria-hidden="true" />
      <select className={select} value={value.month} aria-label="Tháng" onChange={(e) => onChange({ ...value, month: Number(e.target.value) })}>
        {Array.from({ length: 12 }, (_, i) => i + 1).map((m) => (
          <option key={m} value={m}>
            Tháng {m}
          </option>
        ))}
      </select>
      <select className={select} value={value.year} aria-label="Năm" onChange={(e) => onChange({ ...value, year: Number(e.target.value) })}>
        {years.sort().map((y) => (
          <option key={y} value={y}>
            {y}
          </option>
        ))}
      </select>
    </div>
  );
}

/** Ô chữ cái đầu tên có màu (như template). */
export function Avatar({ name, index }: { name: string; index: number }) {
  return (
    <span className={`pr-avatar tone-${avatarTone(index)}`} aria-hidden="true">
      {initials(name)}
    </span>
  );
}

/** Thẻ số liệu đầu trang; <c>highlight</c> = thẻ nền xanh (tổng quỹ lương). */
export function StatCard({
  icon,
  label,
  value,
  sub,
  highlight,
  children,
}: {
  icon: string;
  label: string;
  value?: string;
  sub?: React.ReactNode;
  highlight?: boolean;
  children?: React.ReactNode;
}) {
  return (
    <div className={`pr-kpi ${highlight ? "is-highlight" : ""}`}>
      <div className="min-w-0">
        <div className="pr-kpi-label">{label}</div>
        {children ?? <div className="pr-kpi-value">{value}</div>}
        {sub && <div className="pr-kpi-sub">{sub}</div>}
      </div>
      <span className="pr-kpi-icon" aria-hidden="true">
        <i className={`bi ${icon}`} />
      </span>
    </div>
  );
}

export interface TimetableFilter {
  room: string;
  kind: "all" | "main" | "tc";
  staffId: string;
}

/**
 * Lưới thời khóa biểu tuần, cột Thứ 2 … Chủ nhật.
 * - Theo phòng (như template): mỗi phòng một khối, mỗi ca một dòng; ô trống có nút "+ Ca sáng".
 * - Theo ca: mỗi ca một dòng, các lớp của mọi phòng trong ô.
 * <c>onSlot</c> / <c>onAdd</c> có thì bấm được để sửa / thêm (trang quản trị); không có thì chỉ xem.
 */
export function TimetableGrid({
  shifts,
  slots,
  level,
  viewBy,
  weekStart,
  days,
  rooms,
  filter,
  onSlot,
  onAdd,
  onRemoveDay,
  onRemoveShift,
  onRemoveRoom,
}: {
  shifts: TimetableShift[];
  slots: TimetableSlot[];
  level: SchoolLevel | null;
  viewBy: "shift" | "room";
  /** Thứ 2 của tuần đang xem: hiện ngày tháng trên tiêu đề cột. */
  weekStart?: string;
  /** Các thứ hiển thị (1 = T2 … 7 = CN), do người dùng tạo. */
  days: number[];
  rooms?: string[];
  filter?: TimetableFilter;
  onSlot?: (slot: TimetableSlot) => void;
  onAdd?: (day: number, shiftCode: string, room?: string) => void;
  /** Có thì hiện nút xóa trên tiêu đề thứ / khung giờ / phòng. */
  onRemoveDay?: (day: number) => void;
  onRemoveShift?: (shift: TimetableShift) => void;
  onRemoveRoom?: (room: string) => void;
}) {
  const visible = slots.filter(
    (s) =>
      (!level || s.level === level) &&
      (!filter || filter.kind === "all" || (filter.kind === "tc") === s.isTc) &&
      (!filter?.staffId || [s.teacherId, s.assistant1Id, s.assistant2Id].includes(filter.staffId)) &&
      (!filter?.room || (s.room ?? "") === filter.room),
  );
  const weekDays = WEEK_DAYS.filter((d) => days.includes(d.value));
  const cols = weekDays.length + 1;
  const shiftLabel = (code: string) => shifts.find((s) => s.code === code)?.label ?? code;
  const removeBtn = (label: string, onClick: () => void) => (
    <button type="button" className="pr-tt-remove" title={label} aria-label={label} onClick={onClick}>
      <i className="bi bi-trash3" aria-hidden="true" />
    </button>
  );
  const shiftHead = (sh: TimetableShift) => (
    <th className="pr-tt-first">
      <div className="d-flex align-items-center justify-content-between gap-1">
        <span className="fw-semibold text-truncate">{sh.label}</span>
        {onRemoveShift && removeBtn(`Xóa khung giờ ${sh.label}`, () => onRemoveShift(sh))}
      </div>
      {sh.time && <div className="pr-tt-time">{sh.time}</div>}
    </th>
  );
  const header = (
    <thead>
      <tr>
        <th className="pr-tt-first">{viewBy === "shift" ? "Khung giờ" : "Phòng / giờ"}</th>
        {weekDays.map((d) => (
          <th key={d.value} className={`text-center ${d.value >= 6 ? "is-weekend" : ""}`}>
            <span className="d-inline-flex align-items-center gap-1">
              {d.short}
              {weekStart && <span className="fw-normal text-secondary">{dayOfWeekDate(weekStart, d.value)}</span>}
              {onRemoveDay && removeBtn(`Xóa ${d.label}`, () => onRemoveDay(d.value))}
            </span>
          </th>
        ))}
      </tr>
    </thead>
  );

  const cell = (day: number, shiftCode: string, room?: string) => {
    const list = visible.filter((s) => s.dayOfWeek === day && s.shiftCode === shiftCode && (room === undefined || (s.room ?? "") === room));
    return (
      <td key={day} className={`pr-tt-cell ${day >= 6 ? "is-weekend" : ""}`}>
        {list.map((s) => (
          <SlotCard key={s.id} slot={s} room={room === undefined ? (s.room ?? "Chưa gán phòng") : undefined} onClick={onSlot ? () => onSlot(s) : undefined} />
        ))}
        {onAdd && list.length === 0 && (
          <button type="button" className="pr-tt-add" aria-label={`Xếp lớp ${shiftLabel(shiftCode)}`} title={`Xếp lớp ${shiftLabel(shiftCode)}`} onClick={() => onAdd(day, shiftCode, room)}>
            <i className="bi bi-plus" aria-hidden="true" />
          </button>
        )}
      </td>
    );
  };

  const empty = (message: string) => (
    <div className="pr-tt">
      <div className="text-center text-secondary py-5 px-3">
        <i className="bi bi-calendar-plus fs-3 d-block mb-2" aria-hidden="true" />
        {message}
      </div>
    </div>
  );
  if (weekDays.length === 0 || shifts.length === 0) {
    const missing = [weekDays.length === 0 && "thứ trong tuần", shifts.length === 0 && "khung giờ"].filter(Boolean).join(" và ");
    return empty(onAdd ? `Chưa có ${missing}. Bấm “Ngày & phòng” / “Khung giờ” để tạo.` : "Chưa có lịch dạy.");
  }

  // Bảng cố định độ rộng cột: 7 ngày vừa một màn hình, không cuộn ngang
  const table = (body: React.ReactNode) => (
    <div className="pr-tt">
      <table className="table mb-0">
        <colgroup>
          <col className="pr-tt-col-first" />
          {weekDays.map((d) => (
            <col key={d.value} />
          ))}
        </colgroup>
        {header}
        <tbody>{body}</tbody>
      </table>
    </div>
  );

  if (viewBy === "shift") {
    return table(
      shifts.map((sh) => (
        <tr key={sh.code}>
          {shiftHead(sh)}
          {weekDays.map((d) => cell(d.value, sh.code))}
        </tr>
      )),
    );
  }

  const roomList = (rooms ?? []).filter((r) => !filter?.room || r === filter.room);
  return table(
    <>
      {roomList.length === 0 && (
        <tr>
          <td colSpan={cols} className="text-center text-secondary py-4">
            Chưa có phòng nào. Bấm “Ngày &amp; phòng” để thêm phòng.
          </td>
        </tr>
      )}
      {roomList.map((room) => {
        const count = visible.filter((s) => (s.room ?? "") === room).length;
        return [
          <tr key={`${room}-head`} className="pr-tt-room">
            <td colSpan={cols}>
              <div className="d-flex align-items-center gap-2">
                <span className="pr-tt-room-badge">
                  <i className="bi bi-door-open me-1" aria-hidden="true" />
                  {room || "Chưa gán phòng"}
                </span>
                <span className="small text-secondary">{count} lớp / tuần</span>
                {onRemoveRoom && (
                  <button type="button" className="pr-tt-room-remove ms-auto" onClick={() => onRemoveRoom(room)}>
                    <i className="bi bi-trash3 me-1" aria-hidden="true" />
                    Xóa phòng
                  </button>
                )}
              </div>
            </td>
          </tr>,
          ...shifts.map((sh) => (
            <tr key={`${room}-${sh.code}`}>
              {shiftHead(sh)}
              {weekDays.map((d) => cell(d.value, sh.code, room))}
            </tr>
          )),
        ];
      })}
    </>,
  );
}

/** Thẻ lớp gọn: môn + lớp, giáo viên, trợ giảng (và phòng khi xem theo khung giờ). Đầy đủ ở tooltip. */
function SlotCard({ slot, room, onClick }: { slot: TimetableSlot; room?: string; onClick?: () => void }) {
  const assistants = [slot.assistant1Name, slot.assistant2Name].filter(Boolean).join(", ");
  const tooltip = [
    `${slot.subject ? `${slot.subject} · ` : ""}${slot.className}${slot.isTc ? " (TC)" : ""}`,
    room && `Phòng: ${room}`,
    `GV: ${slot.teacherName ?? "chưa xếp"}`,
    assistants && `TG: ${assistants}`,
  ]
    .filter(Boolean)
    .join("\n");
  return (
    <div
      className={`pr-slot ${slot.isTc ? "is-tc" : ""} ${onClick ? "is-clickable" : ""}`}
      title={tooltip}
      role={onClick ? "button" : undefined}
      tabIndex={onClick ? 0 : undefined}
      onClick={onClick}
      onKeyDown={(e) => onClick && (e.key === "Enter" || e.key === " ") && onClick()}
    >
      <div className="pr-slot-line">
        <span className="fw-bold">{slot.className}</span>
        {room && <span className="small text-secondary">· {room}</span>}
        {slot.subject && <span className="pr-slot-subject">{slot.subject}</span>}
        {slot.isTc && <span className="pr-slot-tc">TC</span>}
      </div>
      <div className="pr-slot-line">
        <span className="pr-slot-tag">GV</span>
        {slot.teacherName ?? <span className="text-secondary">Chưa xếp</span>}
      </div>
      {assistants && (
        <div className="pr-slot-line text-secondary">
          <span className="pr-slot-tag">TG</span>
          {assistants}
        </div>
      )}
    </div>
  );
}

/** Nút nhỏ thêm (dùng ở nhiều nơi). */
export function AddButton({ label, onClick }: { label: string; onClick: () => void }) {
  return (
    <Button size="sm" variant="success" onClick={onClick}>
      <i className="bi bi-plus-lg me-1" aria-hidden="true" />
      {label}
    </Button>
  );
}

/** Chọn tuần: ← tuần trước, "Tuần 07/12 – 13/12/2026" (bấm để chọn ngày bất kỳ), tuần sau →, về tuần này. */
export function WeekPicker({ value, onChange }: { value: string; onChange: (weekStart: string) => void }) {
  const thisWeek = mondayOf(businessToday());
  return (
    <div className="pr-week d-inline-flex align-items-center gap-1" role="group" aria-label="Chọn tuần">
      <Button size="sm" variant="outline-secondary" aria-label="Tuần trước" onClick={() => onChange(addDays(value, -7))}>
        <i className="bi bi-chevron-left" aria-hidden="true" />
      </Button>
      <label className="pr-week-label">
        <i className="bi bi-calendar-week me-1" aria-hidden="true" />
        Tuần {weekRangeLabel(value)}
        <input
          type="date"
          className="pr-week-input"
          value={value}
          aria-label="Chọn một ngày trong tuần"
          onClick={(e) => e.currentTarget.showPicker?.()}
          onChange={(e) => e.target.value && onChange(mondayOf(e.target.value))}
        />
      </label>
      <Button size="sm" variant="outline-secondary" aria-label="Tuần sau" onClick={() => onChange(addDays(value, 7))}>
        <i className="bi bi-chevron-right" aria-hidden="true" />
      </Button>
      {value !== thisWeek && (
        <Button size="sm" variant="link" className="text-decoration-none" onClick={() => onChange(thisWeek)}>
          Tuần này
        </Button>
      )}
    </div>
  );
}
