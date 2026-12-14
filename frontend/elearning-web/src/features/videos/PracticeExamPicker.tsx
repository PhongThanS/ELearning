import { MultiSelect } from "../../components/common/MultiSelect";
import type { ExamListItem, VideoPracticeExam } from "../../types/api";

/** Giới hạn đề luyện mỗi video (VideoLesson.MaxPracticeExams ở backend). */
const MAX_PRACTICE_EXAMS = 20;

const STATUS_NOTE: Record<string, string> = { DRAFT: " (nháp — chưa mở)", CLOSED: " (đã đóng)" };

/** Đánh dấu nhiều đề luyện một lúc (D-66); thứ tự đề là thứ tự đánh dấu. */
export function PracticeExamPicker({
  id,
  value,
  onChange,
  exams,
  attached,
}: {
  id: string;
  value: string[];
  onChange: (value: string[]) => void;
  exams: ExamListItem[];
  /** Đề đang gắn với video: vẫn hiện tên khi không nằm trong danh sách tải về. */
  attached: VideoPracticeExam[];
}) {
  const options = [
    ...attached.filter((a) => exams.every((e) => e.id !== a.id)).map((a) => ({ value: a.id, code: a.code, label: a.name })),
    ...exams.map((e) => ({ value: e.id, code: e.code, label: `${e.name}${STATUS_NOTE[e.status] ?? ""}` })),
  ];
  const selected = value.map((v) => options.find((o) => o.value === v) ?? { value: v, code: "", label: v });

  return (
    <>
      <MultiSelect
        id={id}
        value={value}
        onChange={(next) => onChange(next.slice(0, MAX_PRACTICE_EXAMS))}
        options={options}
        placeholder="-- Không có đề luyện --"
        searchPlaceholder="Tìm đề luyện theo mã hoặc tên..."
      />
      {selected.length > 0 && (
        <div className="d-flex flex-wrap gap-1 mt-2" aria-live="polite">
          {selected.map((o) => (
            <span key={o.value} className="badge rounded-pill text-bg-primary d-inline-flex align-items-center gap-1 fw-normal">
              {o.code && <span className="opacity-75">{o.code}</span>}
              <span>{o.label}</span>
              <button
                type="button"
                className="btn-close btn-close-white ms-1"
                style={{ fontSize: "0.5rem" }}
                aria-label={`Bỏ đề ${o.label}`}
                onClick={() => onChange(value.filter((v) => v !== o.value))}
              />
            </span>
          ))}
        </div>
      )}
    </>
  );
}
