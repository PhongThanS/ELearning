import { useCallback, useEffect, useRef, useState, useSyncExternalStore } from "react";
import { useToast } from "../../components/common/toast";
import { userSession } from "../../services/userSession";
import type { TimesheetSheet } from "../../types/api";
import { normalizeCell } from "./payrollShared";

export type SaveState = "idle" | "pending" | "saving" | "saved" | "error";
/** [khóa ô, giá trị]; giá trị rỗng = ô trống. */
export type CellEntry = [key: string, value: string];

const AUTOSAVE_MS = 700;

/**
 * Mọi lần lưu ô chấm công nối đuôi nhau, kể cả giữa các bảng (đổi tab, đổi tháng): server ghi đè theo thứ tự xử lý,
 * hai lần lưu cùng lúc có thể để lại số cũ.
 */
let tail: Promise<void> = Promise.resolve();
const enqueue = (task: () => Promise<void>) => {
  tail = tail.then(task);
};

/** Xong khi các lần lưu đã xếp hàng đều có kết quả. */
export const cellSavesSettled = () => tail;

type Cells = Readonly<Record<string, string>>;
const NONE: Cells = {};
/** Số đã gõ mà dữ liệu tải về chưa có. Dùng chung mọi bảng: rời bảng rồi quay lại khi chưa lưu xong vẫn thấy số vừa gõ. */
let typed = NONE;
/** Phiên đăng nhập của người đã gõ `typed`; đổi người thì không hiện nữa. */
let typedSession = 0;
const listeners = new Set<() => void>();
const readTyped = () => (typedSession === userSession.version() ? typed : NONE);
const writeTyped = (next: Cells) => {
  typed = next;
  typedSession = userSession.version();
  listeners.forEach((listener) => listener());
};
const subscribeTyped = (listener: () => void) => {
  listeners.add(listener);
  return () => {
    listeners.delete(listener);
  };
};

/**
 * Ô chấm công tự lưu sau khi gõ. `server` là các ô theo dữ liệu vừa tải (giữ nguyên object khi dữ liệu không đổi),
 * `send` gửi một lô và trả về các ô đúng như server đã lưu, `onSaved` tải lại dữ liệu và xong khi đã có dữ liệu mới.
 */
export function useCellAutosave({
  server,
  send,
  onSaved,
}: {
  server: Cells;
  send: (batch: CellEntry[]) => Promise<CellEntry[]>;
  onSaved: () => Promise<unknown>;
}) {
  const toast = useToast();
  const [saved, setSaved] = useState(server);
  const [loaded, setLoaded] = useState(server);
  if (loaded !== server) {
    // Có dữ liệu mới tải về: bỏ số cũ đang giữ
    setLoaded(server);
    setSaved(server);
  }
  const values: Cells = { ...saved, ...useSyncExternalStore(subscribeTyped, readTyped) };
  const [drafts, setDrafts] = useState<Record<string, string>>({});
  const [invalid, setInvalid] = useState<Set<string>>(new Set());
  const [state, setState] = useState<SaveState>("idle");
  /** Ô chưa gửi, luôn là số gõ sau cùng. */
  const pending = useRef(new Map<string, string>());
  const timer = useRef<number | undefined>(undefined);
  /** Bảng này đã có một lượt chờ trong hàng; lượt đó lấy số mới nhất nên không cần xếp thêm. */
  const queued = useRef(false);
  /** Phiên đăng nhập của người đã gõ các ô trong `pending`. */
  const session = useRef(userSession.version());
  const mounted = useRef(false);

  /** Thôi hiện số đã gõ, trừ ô đã có số mới hơn. */
  const forget = (batch: CellEntry[]) => {
    if (session.current !== userSession.version()) return;
    const done = new Set(batch.filter(([key, value]) => typed[key] === value && !pending.current.has(key)).map(([key]) => key));
    writeTyped(Object.fromEntries(Object.entries(readTyped()).filter(([key]) => !done.has(key))));
  };

  const saveBatch = async () => {
    queued.current = false;
    // Đã đăng xuất hoặc đổi người: bỏ, không gửi số của người trước bằng phiên của người sau
    if (session.current !== userSession.version()) {
      pending.current.clear();
      setState("idle");
      return;
    }
    // Lấy ô lúc tới lượt chứ không phải lúc xếp hàng, để gửi đúng số mới nhất
    const batch = [...pending.current.entries()];
    if (batch.length === 0) return;
    pending.current.clear();
    setState("saving");
    try {
      const result = await send(batch);
      setSaved((v) => ({ ...v, ...Object.fromEntries(result) }));
      // Vừa gõ thêm trong lúc lưu thì vẫn là "Chờ lưu"
      if (pending.current.size === 0) setState("saved");
      // Chờ thêm một nhịp để trang vẽ xong dữ liệu mới, không thì số cũ lóe lên
      void onSaved().then(() => window.setTimeout(() => forget(batch)));
    } catch (e) {
      // Ô đã được gõ số mới hơn thì bỏ số cũ: lần lưu của số mới tự báo kết quả
      const failed = batch.filter(([key]) => !pending.current.has(key));
      if (failed.length === 0) return;
      failed.forEach(([key, value]) => pending.current.set(key, value));
      // Lượt đang chờ gửi lại luôn các ô này và tự báo kết quả
      if (queued.current) return;
      if (!mounted.current) {
        // Đã rời bảng, không còn chỗ bấm "Thử lại": quay lại thì thấy đúng số server đang giữ
        pending.current.clear();
        forget(failed);
      }
      setState("error");
      toast.error(e);
    }
  };

  const latestSave = useRef(saveBatch);
  useEffect(() => {
    latestSave.current = saveBatch;
  });
  const flush = useCallback(() => {
    window.clearTimeout(timer.current);
    if (pending.current.size === 0 || queued.current) return;
    queued.current = true;
    enqueue(() => latestSave.current());
  }, []);

  // Chỉ gửi nốt khi rời bảng; lưu lỗi không tự gửi lại
  useEffect(() => {
    mounted.current = true;
    return () => {
      mounted.current = false;
      flush();
    };
  }, [flush]);

  const setDraft = (key: string, text: string) => setDrafts((d) => ({ ...d, [key]: text }));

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
    writeTyped({ ...readTyped(), [key]: normalized });
    if (session.current !== userSession.version()) {
      pending.current.clear();
      session.current = userSession.version();
    }
    pending.current.set(key, normalized);
    setState("pending");
    window.clearTimeout(timer.current);
    timer.current = window.setTimeout(flush, AUTOSAVE_MS);
  };

  return { values, drafts, setDraft, invalid, state, commit, retry: flush };
}
