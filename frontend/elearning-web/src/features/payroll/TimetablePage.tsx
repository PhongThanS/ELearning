import { useState } from "react";
import { Alert, Button, Col, Form, Modal, Row } from "react-bootstrap";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { timetableApi } from "../../services/api";
import { PageHeader } from "../../components/common/DataTable";
import { ConfirmDialog, ErrorAlert, Loading } from "../../components/common/Feedback";
import { useToast } from "../../components/common/toast";
import { toApiError } from "../../services/apiClient";
import { describeError } from "../../utils/errors";
import { SearchableSelect } from "../../components/common/SearchableSelect";
import { useAllClassrooms } from "../../hooks/useClassrooms";
import type { SchoolLevel, StaffMember, Timetable, TimetableLayout, TimetableShift, TimetableSlot, TimetableSlotInput } from "../../types/api";
import { WEEK_DAYS, addDays, businessToday, dayOfWeekDate, mondayOf, weekRangeLabel } from "./payrollShared";
import { TimetableGrid, WeekPicker, type TimetableFilter } from "./PayrollWidgets";

type Editing = { slot: TimetableSlot | null; day: number; shiftCode: string; room?: string };
type Pending = { title: string; body: string; run: () => Promise<unknown>; done: string };

const sortRooms = (rooms: string[]) => [...rooms].sort((a, b) => a.localeCompare(b, "vi", { numeric: true }));
/** "17:30 – 19:30" ⇄ ["17:30", "19:30"] (giờ khung lưu dạng chuỗi hiển thị). */
const splitTime = (time: string | null): [string, string] => {
  const parts = (time ?? "").match(/\d{1,2}:\d{2}/g) ?? [];
  const pad = (t?: string) => (t ? t.padStart(5, "0") : "");
  return [pad(parts[0]), pad(parts[1])];
};
const joinTime = (start: string, end: string) => (start || end ? `${start} – ${end}`.trim() : "");

const HOURS = Array.from({ length: 24 }, (_, h) => String(h).padStart(2, "0"));
const MINUTES = Array.from({ length: 12 }, (_, m) => String(m * 5).padStart(2, "0"));

/**
 * Một ô giờ hoặc phút: gõ trực tiếp (chỉ nhận số, rời ô thì tự chuẩn hóa về 2 chữ số, quá giới hạn thì lấy giá trị lớn nhất)
 * hoặc bấm mũi tên để chọn trong danh sách.
 */
function TimePart({
  value,
  options,
  max,
  label,
  invalid,
  disabled,
  onCommit,
}: {
  value: string;
  options: string[];
  max: number;
  label: string;
  invalid?: boolean;
  disabled?: boolean;
  onCommit: (v: string) => void;
}) {
  const [draft, setDraft] = useState<string | null>(null);
  const commit = (raw: string) => {
    setDraft(null);
    if (raw === "") return onCommit("");
    const n = Math.min(Number(raw), max);
    onCommit(String(n).padStart(2, "0"));
  };
  return (
    <div className="pr-time-part">
      <Form.Control
        size="sm"
        inputMode="numeric"
        placeholder="--"
        value={draft ?? value}
        maxLength={2}
        aria-label={label}
        isInvalid={invalid}
        disabled={disabled}
        onFocus={(e) => e.target.select()}
        onChange={(e) => {
          const digits = e.target.value.replace(/\D/g, "").slice(0, 2);
          // Gõ đủ 2 số thì nhận luôn, chưa đủ thì chờ rời ô
          if (digits.length === 2) commit(digits);
          else setDraft(digits);
        }}
        onBlur={() => draft !== null && commit(draft)}
        onKeyDown={(e) => e.key === "Enter" && draft !== null && (e.preventDefault(), commit(draft))}
      />
      {/* Danh sách chọn gốc của trình duyệt, chỉ hiện mũi tên */}
      <Form.Select
        size="sm"
        className="pr-time-pick"
        value={options.includes(value) ? value : ""}
        disabled={disabled}
        aria-label={`Chọn ${label}`}
        onChange={(e) => e.target.value && commit(e.target.value)}
      >
        <option value="" disabled hidden>
          {value}
        </option>
        {options.map((x) => (
          <option key={x} value={x}>
            {x}
          </option>
        ))}
      </Form.Select>
    </div>
  );
}

/** Giờ dạng 24h (giờ 00–23, phút 00–59): vừa chọn trong danh sách vừa gõ tay được, không phụ thuộc ngôn ngữ trình duyệt. */
function TimeSelect({ value, label, invalid, onChange }: { value: string; label: string; invalid?: boolean; onChange: (v: string) => void }) {
  const [h = "", m = ""] = value ? value.split(":") : [];
  return (
    <div className="pr-time">
      <TimePart value={h} options={HOURS} max={23} label={`${label} (giờ)`} invalid={invalid} onCommit={(v) => onChange(v ? `${v}:${m || "00"}` : "")} />
      <span>:</span>
      <TimePart value={m} options={MINUTES} max={59} label={`${label} (phút)`} invalid={invalid} disabled={!h} onCommit={(v) => onChange(`${h}:${v || "00"}`)} />
    </div>
  );
}

/** Giờ kết thúc phải sau giờ bắt đầu. */
const invalidTime = (time: string | null) => {
  const [start, end] = splitTime(time);
  return !!start && !!end && end <= start;
};

const roomsKey = (level: SchoolLevel): "thcsRooms" | "thptRooms" => (level === "THCS" ? "thcsRooms" : "thptRooms");

/**
 * Bố cục đang hiển thị = bố cục đã lưu + thứ / phòng của các lớp đã xếp (để lưu bố cục không xóa nhầm lớp).
 * Không có dữ liệu cố định: thứ, phòng, khung giờ đều do người dùng tạo.
 */
function effectiveLayout(data: Timetable): TimetableLayout {
  const roomsOf = (level: SchoolLevel, saved: string[]) => {
    const all = [...saved];
    data.slots
      .filter((s) => s.level === level && s.room)
      .forEach((s) => !all.some((x) => x.toUpperCase() === s.room!.toUpperCase()) && all.push(s.room!));
    return sortRooms(all);
  };
  return {
    days: [...new Set([...data.layout.days, ...data.slots.map((s) => s.dayOfWeek)])].sort((a, b) => a - b),
    thcsRooms: roomsOf("THCS", data.layout.thcsRooms),
    thptRooms: roomsOf("THPT", data.layout.thptRooms),
  };
}

/** Trang riêng "Thời khóa biểu" (người chỉ có quyền Timetable.Manage). */
export function TimetablePage() {
  return (
    <>
      <PageHeader title="Phân công chuyên môn" />
      <TimetablePanel />
    </>
  );
}

/**
 * Tuần trống thì nhờ máy chủ chép lịch tuần trước rồi tải lại (D-88); máy chủ quyết định tuần nào được chép.
 * Luôn tải lại dù máy chủ trả 0: người khác có thể vừa chép xong tuần này.
 */
async function loadWeek(week: string) {
  const timetable = await timetableApi.get(week);
  if (timetable.slots.length > 0) return timetable;
  await timetableApi.startWeek(week).catch(() => 0);
  return timetableApi.get(week);
}

/** Xóa từng lớp, chờ mọi lệnh xong rồi mới báo lỗi đầu tiên. Lớp đã bị xóa từ trước (404) coi như xong, nên bấm lại được. */
async function removeSlots(slots: TimetableSlot[]) {
  const results = await Promise.allSettled(slots.map((s) => timetableApi.remove(s.id)));
  const failed = results.find((r) => r.status === "rejected" && toApiError(r.reason).status !== 404);
  if (failed?.status === "rejected") throw failed.reason;
}

/**
 * Thời khóa biểu phân công chuyên môn (D-57): khối THCS / THPT, xếp theo phòng hoặc theo khung giờ.
 * Người dùng tự tạo thứ, phòng, khung giờ; xóa được từng thứ / phòng / khung giờ hoặc xóa hết lịch.
 */
export function TimetablePanel() {
  const toast = useToast();
  const queryClient = useQueryClient();
  const [level, setLevel] = useState<SchoolLevel>("THPT");
  const [viewBy, setViewBy] = useState<"shift" | "room">("room");
  const [filter, setFilter] = useState<TimetableFilter>({ room: "", kind: "all", staffId: "" });
  const [editing, setEditing] = useState<Editing | null>(null);
  const [editingShifts, setEditingShifts] = useState(false);
  const [editingLayout, setEditingLayout] = useState(false);
  const [pending, setPending] = useState<Pending | null>(null);
  const [copying, setCopying] = useState(false);
  const [week, setWeek] = useState(() => mondayOf(businessToday()));
  const data = useQuery({ queryKey: ["timetable", week], queryFn: () => loadWeek(week), placeholderData: (prev) => prev });
  const staff = useQuery({ queryKey: ["timetable-staff"], queryFn: timetableApi.staff, staleTime: 60_000 });
  const run = useMutation({
    mutationFn: (p: Pending) => p.run(),
    onSuccess: (_, p) => {
      toast.success(p.done);
      setPending(null);
    },
    // Lỗi cũng tải lại: có thể đã xóa được một phần
    onSettled: () => void queryClient.invalidateQueries({ queryKey: ["timetable"] }),
  });

  const slots = data.data?.slots ?? [];
  const shifts = data.data?.shifts ?? [];
  const layout: TimetableLayout = data.data ? effectiveLayout(data.data) : { days: [], thcsRooms: [], thptRooms: [] };
  const levelSlots = slots.filter((x) => x.level === level);
  const count = (l: SchoolLevel) => slots.filter((x) => x.level === l).length;
  const rooms = [...layout[roomsKey(level)], ...(levelSlots.some((x) => !x.room) ? [""] : [])];
  const setF = (patch: Partial<TimetableFilter>) => setFilter((f) => ({ ...f, ...patch }));
  const lost = (n: number) =>
    (n > 0 ? ` ${n} lớp tuần này` : " Các lớp") + " xếp ở đây từ tuần này trở đi sẽ bị xóa theo; các tuần trước giữ nguyên.";
  const ask = (p: Pending) => {
    run.reset();
    setPending(p);
  };

  const removeDay = (day: number) => {
    const label = WEEK_DAYS.find((d) => d.value === day)?.label ?? `Thứ ${day}`;
    ask({
      title: `Xóa ${label}`,
      body: `Bỏ cột ${label} khỏi thời khóa biểu (mọi khối)?${lost(slots.filter((s) => s.dayOfWeek === day).length)}`,
      run: () => timetableApi.saveLayout({ ...layout, days: layout.days.filter((d) => d !== day) }, week),
      done: `Đã xóa ${label}.`,
    });
  };
  const removeShift = (sh: TimetableShift) =>
    ask({
      title: `Xóa khung giờ ${sh.label}`,
      body: `Bỏ khung giờ ${sh.label}${sh.time ? ` (${sh.time})` : ""} khỏi mọi phòng, mọi khối?${lost(slots.filter((s) => s.shiftCode === sh.code).length)}`,
      run: () => timetableApi.saveShifts(shifts.filter((x) => x.code !== sh.code), week),
      done: `Đã xóa khung giờ ${sh.label}.`,
    });
  const removeRoom = (room: string) => {
    const inRoom = levelSlots.filter((s) => (s.room ?? "") === room);
    const key = roomsKey(level);
    ask({
      title: room ? `Xóa phòng ${room}` : "Xóa các lớp chưa gán phòng",
      body: room ? `Bỏ phòng ${room} khỏi khối ${level}?${lost(inRoom.length)}` : `Xóa ${inRoom.length} lớp chưa gán phòng của khối ${level}?`,
      run: async () => {
        if (room) await timetableApi.saveLayout({ ...layout, [key]: layout[key].filter((r) => r !== room) }, week);
        else await removeSlots(inRoom);
        if (filter.room === room) setF({ room: "" });
      },
      done: room ? `Đã xóa phòng ${room}.` : "Đã xóa các lớp chưa gán phòng.",
    });
  };
  const clearAll = () =>
    ask({
      title: `Xóa hết lịch khối ${level} tuần ${weekRangeLabel(week)}`,
      body: `Xóa toàn bộ ${count(level)} lớp đã xếp của khối ${level} trong tuần này? Các tuần khác giữ nguyên. Ngày, phòng và khung giờ vẫn giữ để xếp lại. Dữ liệu chấm công không bị ảnh hưởng.`,
      run: () => timetableApi.clear(week, level),
      done: `Đã xóa hết lịch khối ${level} tuần này.`,
    });

  return (
    <div className="pr-card">
      {/* Hàng 1: tên + tuần + thao tác; hàng 2: khối, cách xem, bộ lọc. Gọn để lưới cả tuần vừa một màn hình. */}
      <div className="pr-tt-head">
        <div className="pr-tt-head-row">
          <span className="fw-bold text-nowrap">
            <i className="bi bi-calendar3-week me-1 text-success" aria-hidden="true" />
            Thời khóa biểu
          </span>
          <WeekPicker value={week} onChange={setWeek} />
          {data.isFetching && <span className="spinner-border spinner-border-sm text-secondary" aria-label="Đang tải" />}
          <div className="d-flex flex-wrap gap-1 ms-auto">
            <Button size="sm" variant="outline-secondary" onClick={() => setEditingLayout(true)} disabled={!data.data}>
              <i className="bi bi-calendar-week me-1" aria-hidden="true" />
              Ngày &amp; phòng
            </Button>
            <Button size="sm" variant="outline-secondary" onClick={() => setEditingShifts(true)} disabled={!data.data}>
              <i className="bi bi-clock me-1" aria-hidden="true" />
              Khung giờ
            </Button>
            <Button size="sm" variant="outline-primary" onClick={() => setCopying(true)} disabled={!data.data}>
              <i className="bi bi-copy me-1" aria-hidden="true" />
              Sao chép tuần
            </Button>
            <Button size="sm" variant="outline-danger" onClick={clearAll} disabled={count(level) === 0}>
              <i className="bi bi-trash3 me-1" aria-hidden="true" />
              Xóa hết lịch {level}
            </Button>
            <Button
              size="sm"
              variant="success"
              disabled={!data.data || shifts.length === 0}
              title={shifts.length === 0 ? "Tạo khung giờ trước" : undefined}
              onClick={() => setEditing({ slot: null, day: layout.days[0] ?? 1, shiftCode: shifts[0]?.code ?? "", room: filter.room || undefined })}
            >
              <i className="bi bi-plus-lg me-1" aria-hidden="true" />
              Thêm lịch {level}
            </Button>
          </div>
        </div>
        <div className="pr-tt-head-row">
          <div className="pr-pills">
            {(["THCS", "THPT"] as const).map((l) => (
              <button key={l} type="button" className={`pr-pill ${level === l ? "is-active" : ""}`} onClick={() => { setLevel(l); setF({ room: "" }); }}>
                Khối {l} <span className="pr-pill-count">{count(l)}</span>
              </button>
            ))}
          </div>
          <div className="pr-pills">
            <button type="button" className={`pr-pill ${viewBy === "room" ? "is-active" : ""}`} onClick={() => setViewBy("room")}>
              <i className="bi bi-door-open me-1" aria-hidden="true" />
              Theo phòng
            </button>
            <button type="button" className={`pr-pill ${viewBy === "shift" ? "is-active" : ""}`} onClick={() => setViewBy("shift")}>
              <i className="bi bi-list-ol me-1" aria-hidden="true" />
              Theo khung giờ
            </button>
          </div>
          <div className="d-flex flex-wrap gap-1 ms-auto">
            <Form.Select size="sm" style={{ width: 160 }} value={filter.room} onChange={(e) => setF({ room: e.target.value })} aria-label="Phòng">
              <option value="">Phòng: tất cả ({rooms.length})</option>
              {rooms.map((r) => (
                <option key={r} value={r}>
                  {r || "Chưa gán phòng"}
                </option>
              ))}
            </Form.Select>
            <Form.Select size="sm" style={{ width: 160 }} value={filter.kind} onChange={(e) => setF({ kind: e.target.value as TimetableFilter["kind"] })} aria-label="Loại ca">
              <option value="all">Loại ca: chính + TC</option>
              <option value="main">Chỉ ca chính</option>
              <option value="tc">Chỉ ca tăng cường</option>
            </Form.Select>
            <Form.Select size="sm" style={{ width: 210 }} value={filter.staffId} onChange={(e) => setF({ staffId: e.target.value })} aria-label="Giáo viên / trợ giảng">
              <option value="">GV / trợ giảng: tất cả ({staff.data?.length ?? 0})</option>
              {(staff.data ?? []).map((p) => (
                <option key={p.id} value={p.id}>
                  {p.fullName}
                </option>
              ))}
            </Form.Select>
          </div>
        </div>
      </div>

      {data.error ? (
        <div className="p-3">
          <ErrorAlert error={data.error} onRetry={() => void data.refetch()} />
        </div>
      ) : !data.data ? (
        <Loading />
      ) : (
        <>
          <TimetableGrid
            shifts={shifts}
            slots={slots}
            level={level}
            viewBy={viewBy}
            weekStart={week}
            days={layout.days}
            rooms={rooms}
            filter={filter}
            onSlot={(slot) => setEditing({ slot, day: slot.dayOfWeek, shiftCode: slot.shiftCode })}
            onAdd={(day, shiftCode, room) => setEditing({ slot: null, day, shiftCode, room })}
            onRemoveDay={removeDay}
            onRemoveShift={removeShift}
            onRemoveRoom={removeRoom}
          />
        </>
      )}

      {editing && data.data && (
        <SlotModal
          editing={editing}
          week={week}
          level={level}
          shifts={shifts}
          layout={layout}
          staff={staff.data ?? []}
          onHide={() => setEditing(null)}
        />
      )}
      {editingShifts && data.data && <ShiftsModal shifts={shifts} slots={slots} week={week} onHide={() => setEditingShifts(false)} />}
      {editingLayout && data.data && <LayoutModal layout={layout} slots={slots} level={level} week={week} onHide={() => setEditingLayout(false)} />}
      {copying && <CopyWeekModal week={week} level={level} targetCount={count(level)} onHide={() => setCopying(false)} onDone={setWeek} />}
      <ConfirmDialog
        show={pending !== null}
        title={pending?.title ?? ""}
        body={
          <>
            {pending?.body}
            {run.error && (
              <Alert variant="danger" className="mt-3 mb-0">
                {describeError(run.error)}
              </Alert>
            )}
          </>
        }
        confirmText="Xóa"
        variant="danger"
        busy={run.isPending}
        onConfirm={() => pending && run.mutate(pending)}
        onCancel={() => setPending(null)}
      />
    </div>
  );
}

/** Tạo / bỏ các ngày trong tuần và các phòng của khối đang xem. Bỏ ngày / phòng đã có lớp thì lớp đó bị xóa (có cảnh báo). */
function LayoutModal({
  layout,
  slots,
  level,
  week,
  onHide,
}: {
  layout: TimetableLayout;
  slots: TimetableSlot[];
  level: SchoolLevel;
  week: string;
  onHide: () => void;
}) {
  const toast = useToast();
  const queryClient = useQueryClient();
  const key = roomsKey(level);
  const [days, setDays] = useState<number[]>(layout.days);
  const [rooms, setRooms] = useState<string[]>(layout[key]);
  const [newRoom, setNewRoom] = useState("");
  const removed = slots.filter(
    (s) => !days.includes(s.dayOfWeek) || (s.level === level && !!s.room && !rooms.some((r) => r.toUpperCase() === s.room!.toUpperCase())),
  ).length;
  const save = useMutation({
    mutationFn: () => timetableApi.saveLayout({ ...layout, days, [key]: rooms }, week),
    onSuccess: () => {
      toast.success("Đã lưu ngày và phòng.");
      void queryClient.invalidateQueries({ queryKey: ["timetable"] });
      onHide();
    },
  });
  const addRoom = () => {
    const r = newRoom.trim();
    if (r && !rooms.some((x) => x.toUpperCase() === r.toUpperCase())) setRooms((x) => sortRooms([...x, r]));
    setNewRoom("");
  };

  return (
    <Modal show onHide={onHide} centered>
      <Modal.Header closeButton>
        <Modal.Title as="h2" className="h5">
          <i className="bi bi-calendar-week me-2" aria-hidden="true" />
          Ngày &amp; phòng
        </Modal.Title>
      </Modal.Header>
      <Modal.Body>
        <div className="fw-semibold mb-2">Các ngày trong tuần (mọi khối)</div>
        <div className="d-flex flex-wrap gap-3 mb-4">
          {WEEK_DAYS.map((d) => (
            <Form.Check
              key={d.value}
              id={`layout-day-${d.value}`}
              label={d.label}
              checked={days.includes(d.value)}
              onChange={(e) => setDays((x) => (e.target.checked ? [...x, d.value].sort((a, b) => a - b) : x.filter((v) => v !== d.value)))}
            />
          ))}
        </div>
        <div className="fw-semibold mb-2">Phòng khối {level}</div>
        {rooms.length === 0 && <div className="small text-secondary mb-2">Chưa có phòng nào.</div>}
        <div className="d-flex flex-wrap gap-2 mb-3">
          {rooms.map((r) => (
            <span key={r} className="pr-room-chip">
              {r}
              <button type="button" className="pr-tt-remove" aria-label={`Bỏ phòng ${r}`} onClick={() => setRooms((x) => x.filter((v) => v !== r))}>
                <i className="bi bi-x-lg" aria-hidden="true" />
              </button>
            </span>
          ))}
        </div>
        <Form
          className="d-flex gap-2"
          onSubmit={(e) => {
            e.preventDefault();
            addRoom();
          }}
        >
          <Form.Control size="sm" value={newRoom} maxLength={50} placeholder="Tên phòng, VD: P.201" aria-label="Tên phòng mới" onChange={(e) => setNewRoom(e.target.value)} />
          <Button size="sm" type="submit" variant="outline-primary" disabled={!newRoom.trim()} className="text-nowrap">
            <i className="bi bi-plus-lg me-1" aria-hidden="true" />
            Thêm phòng
          </Button>
        </Form>
        {removed > 0 && (
          <Alert variant="warning" className="mt-3 mb-0">
            Sẽ xóa {removed} lớp tuần này (và các tuần sau, nếu có) đã xếp vào ngày / phòng bị bỏ. Các tuần trước giữ nguyên.
          </Alert>
        )}
        {save.error && (
          <Alert variant="danger" className="mt-3 mb-0">
            {describeError(save.error)}
          </Alert>
        )}
      </Modal.Body>
      <Modal.Footer>
        <Button variant="secondary" onClick={onHide}>
          Hủy
        </Button>
        <Button variant={removed > 0 ? "danger" : "primary"} disabled={save.isPending} onClick={() => save.mutate()}>
          {removed > 0 ? `Lưu và xóa ${removed} lớp` : "Lưu"}
        </Button>
      </Modal.Footer>
    </Modal>
  );
}


function SlotModal({
  editing,
  week,
  level,
  shifts,
  layout,
  staff,
  onHide,
}: {
  editing: Editing;
  week: string;
  level: SchoolLevel;
  shifts: TimetableShift[];
  layout: TimetableLayout;
  staff: StaffMember[];
  onHide: () => void;
}) {
  const toast = useToast();
  const queryClient = useQueryClient();
  const s = editing.slot;
  const [form, setForm] = useState<TimetableSlotInput>({
    weekStart: s?.weekStart ?? week,
    dayOfWeek: s?.dayOfWeek ?? editing.day,
    shiftCode: s?.shiftCode ?? editing.shiftCode,
    level: s?.level ?? level,
    isTc: s?.isTc ?? false,
    subject: s?.subject ?? "",
    className: s?.className ?? "",
    room: s?.room ?? editing.room ?? "",
    teacherId: s?.teacherId ?? null,
    assistant1Id: s?.assistant1Id ?? null,
    assistant2Id: s?.assistant2Id ?? null,
  });
  const [confirmDelete, setConfirmDelete] = useState(false);
  const set = (patch: Partial<TimetableSlotInput>) => setForm((f) => ({ ...f, ...patch }));
  const done = (message: string) => {
    toast.success(message);
    void queryClient.invalidateQueries({ queryKey: ["timetable"] });
    onHide();
  };

  const save = useMutation({
    mutationFn: () => {
      const body = { ...form, subject: form.subject?.trim() || null, room: form.room?.trim() || null, className: form.className.trim() };
      return s ? timetableApi.update(s.id, body) : timetableApi.create(body);
    },
    onSuccess: (slot) => done(s ? `Đã cập nhật lớp ${slot.className}.` : `Đã xếp lớp ${slot.className}.`),
  });
  const remove = useMutation({ mutationFn: () => timetableApi.remove(s!.id), onSuccess: () => done("Đã xóa lớp khỏi thời khóa biểu.") });

  const classrooms = useAllClassrooms();
  // Lớp: chọn trong danh sách lớp đã có (mục Lớp học); lớp đã lưu nhưng không còn trong danh sách vẫn giữ để hiển thị
  const classOptions = [
    ...(form.className && !(classrooms.data ?? []).some((c) => c.name === form.className) ? [{ value: form.className, label: form.className }] : []),
    ...(classrooms.data ?? []).filter((c) => c.isActive || c.name === form.className).map((c) => ({ value: c.name, label: c.name, code: c.code })),
  ];
  // Phòng: chọn trong danh sách phòng đã khai báo của khối (Ngày & phòng)
  const roomOptions = [...layout[roomsKey(form.level)]];
  if (form.room && !roomOptions.some((r) => r.toUpperCase() === form.room!.toUpperCase())) roomOptions.unshift(form.room);

  // Đứng lớp: chỉ Giáo viên; trợ giảng: chỉ Trợ giảng (backend cũng kiểm)
  const teachers = staff.filter((p) => p.roles.includes("TEACHER"));
  const assistants = staff.filter((p) => p.roles.includes("TEACHING_ASSISTANT"));
  const options = (list: StaffMember[]) =>
    list.map((p) => (
      <option key={p.id} value={p.id}>
        {p.fullName} ({p.userName})
      </option>
    ));

  return (
    <Modal show onHide={onHide} centered size="lg">
      <Form
        onSubmit={(e) => {
          e.preventDefault();
          save.mutate();
        }}
      >
        <Modal.Header closeButton>
          <Modal.Title as="h2" className="h5">
            <i className="bi bi-calendar3-week me-2" aria-hidden="true" />
            {s ? "Sửa lớp trong thời khóa biểu" : `Thêm lịch ${form.level}`}
          </Modal.Title>
        </Modal.Header>
        <Modal.Body>
          <Row className="g-3">
            <Col md={4}>
              <Form.Group controlId="slot-class">
                <Form.Label>Lớp *</Form.Label>
                <SearchableSelect
                  id="slot-class"
                  value={form.className}
                  options={classOptions}
                  loading={classrooms.isLoading}
                  placeholder="-- Chọn lớp --"
                  searchPlaceholder="Nhập mã hoặc tên lớp..."
                  onChange={(v) => set({ className: v })}
                />
                {classrooms.data?.length === 0 && <Form.Text>Chưa có lớp nào. Tạo lớp ở mục Lớp học trước.</Form.Text>}
              </Form.Group>
            </Col>
            <Col md={4}>
              <Form.Group controlId="slot-day">
                <Form.Label>Ngày</Form.Label>
                <Form.Select value={form.dayOfWeek} onChange={(e) => set({ dayOfWeek: Number(e.target.value) })}>
                  {WEEK_DAYS.map((d) => (
                    <option key={d.value} value={d.value}>
                      {d.label} {dayOfWeekDate(form.weekStart, d.value)}
                    </option>
                  ))}
                </Form.Select>
              </Form.Group>
            </Col>
            <Col md={4}>
              <Form.Group controlId="slot-room">
                <Form.Label>Phòng</Form.Label>
                <Form.Select value={form.room ?? ""} onChange={(e) => set({ room: e.target.value })}>
                  <option value="">— Chưa gán phòng —</option>
                  {roomOptions.map((r) => (
                    <option key={r} value={r}>
                      {r}
                    </option>
                  ))}
                </Form.Select>
                {roomOptions.length === 0 && <Form.Text>Chưa khai báo phòng khối {form.level}. Thêm ở “Ngày &amp; phòng”.</Form.Text>}
              </Form.Group>
            </Col>
            <Col md={4}>
              <Form.Group controlId="slot-shift">
                <Form.Label>Khung giờ</Form.Label>
                <Form.Select value={form.shiftCode} onChange={(e) => set({ shiftCode: e.target.value })}>
                  {shifts.map((sh) => (
                    <option key={sh.code} value={sh.code}>
                      {sh.label}
                      {sh.time ? ` · ${sh.time}` : ""}
                    </option>
                  ))}
                </Form.Select>
              </Form.Group>
            </Col>
            <Col md={4}>
              <Form.Group controlId="slot-teacher">
                <Form.Label>Giáo viên</Form.Label>
                <Form.Select value={form.teacherId ?? ""} onChange={(e) => set({ teacherId: e.target.value || null })}>
                  <option value="">— Chưa xếp —</option>
                  {options(teachers)}
                </Form.Select>
              </Form.Group>
            </Col>
            <Col md={4}>
              <Form.Group controlId="slot-ta1">
                <Form.Label>Trợ giảng</Form.Label>
                <Form.Select value={form.assistant1Id ?? ""} onChange={(e) => set({ assistant1Id: e.target.value || null })}>
                  <option value="">— Không —</option>
                  {options(assistants)}
                </Form.Select>
              </Form.Group>
            </Col>
            <Col md={4}>
              <Form.Group controlId="slot-tc">
                <Form.Label>Loại ca</Form.Label>
                <Form.Select value={form.isTc ? "tc" : "main"} onChange={(e) => set({ isTc: e.target.value === "tc" })}>
                  <option value="main">Ca chính</option>
                  <option value="tc">Ca tăng cường</option>
                </Form.Select>
              </Form.Group>
            </Col>
            <Col md={4}>
              <Form.Group controlId="slot-ta2">
                <Form.Label>Trợ giảng 2</Form.Label>
                <Form.Select value={form.assistant2Id ?? ""} onChange={(e) => set({ assistant2Id: e.target.value || null })}>
                  <option value="">— Không —</option>
                  {options(assistants)}
                </Form.Select>
              </Form.Group>
            </Col>
            <Col md={4}>
              <Form.Group controlId="slot-subject">
                <Form.Label>Môn</Form.Label>
                <Form.Control value={form.subject ?? ""} maxLength={100} placeholder="VD: Toán" onChange={(e) => set({ subject: e.target.value })} />
              </Form.Group>
            </Col>
            <Col md={4}>
              <Form.Group controlId="slot-level">
                <Form.Label>Khối</Form.Label>
                <Form.Select value={form.level} onChange={(e) => set({ level: e.target.value as SchoolLevel })}>
                  <option value="THCS">THCS</option>
                  <option value="THPT">THPT</option>
                </Form.Select>
              </Form.Group>
            </Col>
          </Row>
          {(save.error || remove.error) && (
            <Alert variant="danger" className="mt-3 mb-0">
              {describeError(save.error ?? remove.error)}
            </Alert>
          )}
        </Modal.Body>
        <Modal.Footer>
          {s && (
            <Button variant="outline-danger" className="me-auto" onClick={() => setConfirmDelete(true)} disabled={remove.isPending}>
              <i className="bi bi-trash3 me-1" aria-hidden="true" />
              Xóa
            </Button>
          )}
          <Button variant="secondary" onClick={onHide}>
            Hủy
          </Button>
          <Button type="submit" disabled={save.isPending || !form.className.trim()}>
            {save.isPending ? "Đang lưu…" : "Lưu"}
          </Button>
        </Modal.Footer>
      </Form>
      <ConfirmDialog
        show={confirmDelete}
        title="Xóa lớp khỏi thời khóa biểu"
        body={`Xóa lớp ${s?.className ?? ""} khỏi thời khóa biểu? Dữ liệu chấm công đã ghi không bị ảnh hưởng.`}
        confirmText="Xóa"
        variant="danger"
        busy={remove.isPending}
        onConfirm={() => remove.mutate()}
        onCancel={() => setConfirmDelete(false)}
      />
    </Modal>
  );
}

/** Tạo / sửa / xóa khung giờ (dùng chung cho mọi phòng, mọi khối). Bỏ khung đã có lớp thì lớp đó bị xóa (có cảnh báo). */
function ShiftsModal({ shifts, slots, week, onHide }: { shifts: TimetableShift[]; slots: TimetableSlot[]; week: string; onHide: () => void }) {
  const toast = useToast();
  const queryClient = useQueryClient();
  const [rows, setRows] = useState<TimetableShift[]>(shifts);
  const save = useMutation({
    mutationFn: () => timetableApi.saveShifts(rows.map((r) => ({ ...r, time: r.time?.trim() || null })), week),
    onSuccess: () => {
      toast.success("Đã lưu khung giờ.");
      void queryClient.invalidateQueries({ queryKey: ["timetable"] });
      onHide();
    },
  });
  const removed = slots.filter((s) => !rows.some((r) => r.code === s.shiftCode)).length;
  const set = (i: number, patch: Partial<TimetableShift>) => setRows((r) => r.map((x, j) => (j === i ? { ...x, ...patch } : x)));

  return (
    <Modal show onHide={onHide} centered>
      <Modal.Header closeButton>
        <Modal.Title as="h2" className="h5">
          <i className="bi bi-clock me-2" aria-hidden="true" />
          Khung giờ
        </Modal.Title>
      </Modal.Header>
      <Modal.Body>
        {rows.length === 0 && <div className="small text-secondary mb-2">Chưa có khung giờ nào. Bấm “Thêm khung giờ”.</div>}
        {rows.map((r, i) => (
          <Row key={r.code} className="g-2 mb-2 align-items-center">
            <Col xs={3}>
              <Form.Control size="sm" value={r.label} maxLength={50} aria-label={`Tên ca ${r.code}`} onChange={(e) => set(i, { label: e.target.value })} />
            </Col>
            <Col xs={8}>
              {(() => {
                const [start, end] = splitTime(r.time);
                return (
                  <div className="d-flex align-items-center gap-1">
                    <TimeSelect value={start} label={`Giờ bắt đầu ${r.label}`} onChange={(v) => set(i, { time: joinTime(v, end) })} />
                    <span className="text-secondary">–</span>
                    <TimeSelect
                      value={end}
                      invalid={invalidTime(r.time)}
                      label={`Giờ kết thúc ${r.label}`}
                      onChange={(v) => set(i, { time: joinTime(start, v) })}
                    />
                  </div>
                );
              })()}
            </Col>
            <Col xs={1} className="text-end">
              <Button
                size="sm"
                variant="outline-danger"
                aria-label={`Xóa ${r.label}`}
                onClick={() => setRows((x) => x.filter((_, j) => j !== i))}
              >
                <i className="bi bi-x-lg" aria-hidden="true" />
              </Button>
            </Col>
          </Row>
        ))}
        <Button
          size="sm"
          variant="outline-primary"
          disabled={rows.length >= 10}
          onClick={() => setRows((x) => [...x, { code: `CA_${Date.now().toString(36).toUpperCase()}`.slice(0, 30), label: `Ca ${x.length + 1}`, time: "" }])}
        >
          <i className="bi bi-plus-lg me-1" aria-hidden="true" />
          Thêm khung giờ
        </Button>
        {save.error && (
          <Alert variant="danger" className="mt-3 mb-0">
            {describeError(save.error)}
          </Alert>
        )}
        {removed > 0 && (
          <Alert variant="warning" className="mt-3 mb-0">
            Sẽ xóa {removed} lớp tuần này (và các tuần sau, nếu có) đã xếp vào khung giờ bị bỏ. Các tuần trước giữ nguyên.
          </Alert>
        )}
      </Modal.Body>
      <Modal.Footer>
        <Button variant="secondary" onClick={onHide}>
          Hủy
        </Button>
        <Button variant={removed > 0 ? "danger" : "primary"} disabled={save.isPending || rows.some((r) => !r.label.trim() || invalidTime(r.time))} onClick={() => save.mutate()}>
          {removed > 0 ? `Lưu và xóa ${removed} lớp` : "Lưu"}
        </Button>
      </Modal.Footer>
    </Modal>
  );
}

/**
 * Sao chép lịch giữa các tuần (khối đang xem): lấy lịch một tuần khác về tuần này, hoặc chép tuần này sang tuần khác.
 * Lịch sẵn có của khối đó ở tuần đích bị thay bằng bản sao (có cảnh báo số lớp).
 */
function CopyWeekModal({
  week,
  level,
  targetCount,
  onHide,
  onDone,
}: {
  week: string;
  level: SchoolLevel;
  targetCount: number;
  onHide: () => void;
  onDone: (week: string) => void;
}) {
  const toast = useToast();
  const queryClient = useQueryClient();
  const [direction, setDirection] = useState<"in" | "out">(targetCount === 0 ? "in" : "out");
  const [other, setOther] = useState(() => addDays(week, targetCount === 0 ? -7 : 7));
  // Khóa riêng: ở đây chỉ đọc, không nhờ máy chủ chép; dùng chung khóa với lưới thì mở tuần đó sau sẽ thấy trống
  const otherData = useQuery({ queryKey: ["timetable", other, "copy"], queryFn: () => timetableApi.get(other) });
  const otherCount = (otherData.data?.slots ?? []).filter((s) => s.level === level).length;
  const [from, to] = direction === "in" ? [other, week] : [week, other];
  const sourceCount = direction === "in" ? otherCount : targetCount;
  const replaced = direction === "in" ? targetCount : otherCount;
  const copy = useMutation({
    mutationFn: () => timetableApi.copyWeek(from, to, level),
    onSuccess: (n) => {
      toast.success(`Đã sao chép ${n} lớp khối ${level} sang tuần ${weekRangeLabel(to)}.`);
      void queryClient.invalidateQueries({ queryKey: ["timetable"] });
      onDone(to);
      onHide();
    },
  });

  return (
    <Modal show onHide={onHide} centered>
      <Modal.Header closeButton>
        <Modal.Title as="h2" className="h5">
          <i className="bi bi-copy me-2" aria-hidden="true" />
          Sao chép lịch khối {level}
        </Modal.Title>
      </Modal.Header>
      <Modal.Body>
        <Form.Check
          type="radio"
          id="copy-in"
          name="copy-direction"
          label={`Lấy lịch từ tuần khác về tuần này (${weekRangeLabel(week)})`}
          checked={direction === "in"}
          onChange={() => setDirection("in")}
        />
        <Form.Check
          type="radio"
          id="copy-out"
          name="copy-direction"
          className="mb-3"
          label={`Chép lịch tuần này (${weekRangeLabel(week)}) sang tuần khác`}
          checked={direction === "out"}
          onChange={() => setDirection("out")}
        />
        <div className="fw-semibold mb-2">{direction === "in" ? "Tuần nguồn" : "Tuần đích"}</div>
        <WeekPicker value={other} onChange={setOther} />
        <div className="small text-secondary mt-3">
          {weekRangeLabel(from)} → {weekRangeLabel(to)}: chép {otherData.isLoading && direction === "in" ? "…" : sourceCount} lớp khối {level}.
        </div>
        {other === week && (
          <Alert variant="warning" className="mt-3 mb-0">
            Chọn một tuần khác tuần đang xem.
          </Alert>
        )}
        {other !== week && sourceCount === 0 && !otherData.isLoading && (
          <Alert variant="warning" className="mt-3 mb-0">
            Tuần nguồn chưa có lớp nào của khối {level}.
          </Alert>
        )}
        {other !== week && replaced > 0 && (
          <Alert variant="warning" className="mt-3 mb-0">
            Tuần đích đang có {replaced} lớp khối {level}, sẽ bị thay bằng bản sao.
          </Alert>
        )}
        {copy.error && (
          <Alert variant="danger" className="mt-3 mb-0">
            {describeError(copy.error)}
          </Alert>
        )}
      </Modal.Body>
      <Modal.Footer>
        <Button variant="secondary" onClick={onHide}>
          Hủy
        </Button>
        <Button
          variant={replaced > 0 ? "danger" : "primary"}
          disabled={copy.isPending || other === week || sourceCount === 0 || otherData.isLoading}
          onClick={() => copy.mutate()}
        >
          {replaced > 0 ? `Sao chép và thay ${replaced} lớp` : "Sao chép"}
        </Button>
      </Modal.Footer>
    </Modal>
  );
}
