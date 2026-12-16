import { useCallback, useEffect, useRef, useState } from "react";
import { describeError } from "../../utils/errors";

/** Chờ sau lần gõ cuối rồi mới lưu; rời ô nhập (blur) thì nên gọi flush để lưu ngay. */
export const AUTOSAVE_DELAY_MS = 800;

export type AutosaveStatus = { kind: "idle" } | { kind: "saving" } | { kind: "saved"; at: Date } | { kind: "error"; message: string };

/**
 * Tự lưu form (không có nút Lưu): gom thay đổi, gửi sau {@link AUTOSAVE_DELAY_MS} kể từ lần đổi cuối hoặc khi gọi flush;
 * đang lưu mà có thay đổi mới thì lưu tiếp sau khi xong; rời trang thì gửi nốt.
 * `save` nhận giá trị mới nhất; ném lỗi thì trạng thái thành "error" (thay đổi kế tiếp sẽ thử lưu lại).
 * `validate` trả câu báo lỗi thì chưa gửi.
 */
export function useAutoSave<T>({
  save,
  validate,
  enabled,
  delayMs = AUTOSAVE_DELAY_MS,
}: {
  save: (value: T) => Promise<void>;
  validate?: (value: T) => string | null;
  enabled: boolean;
  delayMs?: number;
}) {
  const [status, setStatus] = useState<AutosaveStatus>({ kind: "idle" });
  const latest = useRef<T | null>(null);
  const saveRef = useRef(save);
  const validateRef = useRef(validate);
  const dirty = useRef(false);
  const saving = useRef(false);
  const again = useRef(false);
  const timer = useRef<number | undefined>(undefined);
  useEffect(() => {
    saveRef.current = save;
    validateRef.current = validate;
  });

  const flush = useCallback(async (): Promise<void> => {
    window.clearTimeout(timer.current);
    if (!enabled || !dirty.current || latest.current === null) return;
    if (saving.current) {
      again.current = true;
      return;
    }
    const value = latest.current;
    const invalid = validateRef.current?.(value) ?? null;
    if (invalid) {
      setStatus({ kind: "error", message: invalid });
      return;
    }
    dirty.current = false;
    saving.current = true;
    setStatus({ kind: "saving" });
    try {
      await saveRef.current(value);
      setStatus({ kind: "saved", at: new Date() });
    } catch (e) {
      setStatus({ kind: "error", message: describeError(e) });
    } finally {
      saving.current = false;
      if (again.current) {
        again.current = false;
        void flush();
      }
    }
  }, [enabled]);

  // Rời trang: gửi nốt thay đổi còn chờ
  useEffect(() => () => void flush(), [flush]);

  const schedule = useCallback(
    (value: T) => {
      if (!enabled) return;
      latest.current = value;
      dirty.current = true;
      window.clearTimeout(timer.current);
      timer.current = window.setTimeout(() => void flush(), delayMs);
    },
    [enabled, delayMs, flush],
  );

  return { status, schedule, flush };
}

/** Trạng thái tự lưu ở góc thẻ: đang lưu / đã lưu lúc … / chưa lưu được. */
export function AutosaveIndicator({ status, canEdit }: { status: AutosaveStatus; canEdit: boolean }) {
  if (!canEdit) {
    return <span className="small text-secondary">Chỉ xem</span>;
  }
  switch (status.kind) {
    case "saving":
      return (
        <span className="small text-secondary" role="status">
          <i className="bi bi-arrow-repeat me-1" aria-hidden="true" />
          Đang lưu…
        </span>
      );
    case "saved":
      return (
        <span className="small text-secondary" role="status">
          <i className="bi bi-check2 me-1 text-success" aria-hidden="true" />
          Đã lưu lúc {status.at.toLocaleTimeString("vi-VN", { hour: "2-digit", minute: "2-digit", second: "2-digit" })}
        </span>
      );
    case "error":
      return (
        <span className="small text-danger" role="status" title={status.message}>
          <i className="bi bi-exclamation-circle me-1" aria-hidden="true" />
          Chưa lưu được
        </span>
      );
    default:
      return <span className="small text-secondary">Tự động lưu khi thay đổi</span>;
  }
}
