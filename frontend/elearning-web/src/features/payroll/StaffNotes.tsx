import type { PayrollTeacher, TimesheetMonth } from "../../types/api";
import { Avatar } from "./PayrollWidgets";

/** Ghi chú bảng chấm công do giáo viên / trợ giảng tự nhập trong tháng (quản trị chỉ xem). */
export function StaffNotes({ month, teachers }: { month: TimesheetMonth; teachers: PayrollTeacher[] }) {
  const notes = new Map(month.adjustments.map((a) => [a.teacherId, a.note]));
  const withNote = teachers.filter((t) => notes.get(t.id));

  return (
    <section className="pr-card mb-3" aria-labelledby="pr-staff-notes">
      <div className="pr-card-head d-flex align-items-center gap-2 py-2">
        <i className="bi bi-chat-left-text text-secondary" aria-hidden="true" />
        <h2 id="pr-staff-notes" className="h6 fw-bold mb-0 me-auto">
          Ghi chú của giáo viên / trợ giảng — tháng {month.month}/{month.year}
        </h2>
        <span className="pr-chip tone-indigo">{withNote.length}</span>
      </div>
      {withNote.length === 0 ? (
        <div className="small text-secondary px-3 py-2">Chưa có ghi chú nào.</div>
      ) : (
        <ul className="pr-notes list-unstyled mb-0">
          {withNote.map((t) => (
            <li key={t.id} className="d-flex align-items-start gap-2 px-3 py-2">
              <Avatar name={t.fullName} index={month.teachers.indexOf(t)} />
              <div className="min-w-0">
                <div className="fw-semibold small">{t.fullName}</div>
                <div className="small pr-note-text">{notes.get(t.id)}</div>
              </div>
            </li>
          ))}
        </ul>
      )}
    </section>
  );
}
