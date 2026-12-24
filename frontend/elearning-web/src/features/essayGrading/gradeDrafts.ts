import { toApiError } from "../../services/apiClient";
import { userSession } from "../../services/userSession";
import { describeError } from "../../utils/errors";
import { parseTwoDecimals } from "../../utils/score";
import type { ManualGradeResult, ManualGradingItem } from "../../types/api";

/** Nội dung trong hai ô của thẻ chấm. */
export interface GradeText {
  score: string;
  comment: string;
}

export type SavedGrade = Pick<ManualGradingItem, "manualScore" | "manualComment" | "manualGradedAt">;

export interface GradeDraft {
  text: GradeText;
  /** Điểm trên server mà nội dung đang gõ dựa vào; giờ chấm của nó được gửi kèm để server phát hiện người khác vừa chấm. */
  saved: SavedGrade;
  /** Nội dung đang gõ khác bản đã lưu. */
  dirty: boolean;
  status: "idle" | "waiting" | "saving" | "saved" | "error" | "conflict";
  error?: string;
  savedAt?: Date;
  result?: ManualGradeResult;
  /** Khi xung đột: điểm đang có trên server; thiếu là chưa tải được. */
  current?: SavedGrade;
}

export interface GradeActions {
  send: (item: ManualGradingItem, score: number, comment: string | null, expectedGradedAt: string | null) => Promise<ManualGradeResult>;
  loadCurrent: (item: ManualGradingItem) => Promise<SavedGrade | null>;
  onSaved: (item: ManualGradingItem, saved: SavedGrade, result: ManualGradeResult, firstGrade: boolean) => void;
  onCurrent: (item: ManualGradingItem, current: SavedGrade) => void;
  onFailed: (item: ManualGradingItem, message: string) => void;
  onConflict: (item: ManualGradingItem) => void;
  /** Rời thẻ khi còn nội dung không gửi được; nội dung vẫn được giữ. */
  onLeftUnsaved: (item: ManualGradingItem) => void;
}

interface Entry {
  view: GradeDraft;
  item: ManualGradingItem;
  actions: GradeActions;
  /** Phiên đăng nhập của người gõ: đổi người thì bỏ, không gửi bằng phiên của người sau. */
  session: number;
  timer?: number;
  /** Có gõ thêm từ lần gửi gần nhất. Lưu lỗi mà không gõ thêm thì không tự gửi lại. */
  touched: boolean;
  /** Đang lưu mà lại tới lượt lưu: lưu tiếp khi xong, không gửi chồng. */
  again: boolean;
  /** Mất phản hồi: không biết server đã ghi hay chưa. */
  uncertain: boolean;
}

const savedOf = (item: SavedGrade): SavedGrade => ({
  manualScore: item.manualScore,
  manualComment: item.manualComment,
  manualGradedAt: item.manualGradedAt,
});
export const textOf = (saved: SavedGrade): GradeText => ({
  score: saved.manualScore == null ? "" : String(saved.manualScore),
  comment: saved.manualComment ?? "",
});
const commentOf = (text: GradeText) => text.comment.trim() || null;

/** Từ 0 đến điểm tối đa, tối đa 2 chữ số thập phân (D-82); null nếu trống hoặc sai. */
export function gradeValue(score: string, maxScore: number): number | null {
  const value = parseTwoDecimals(score);
  return value !== null && value <= maxScore ? value : null;
}

const sameAs = (text: GradeText, saved: SavedGrade) =>
  (text.score.trim() === "" ? null : (parseTwoDecimals(text.score) ?? NaN)) === saved.manualScore && commentOf(text) === (saved.manualComment || null);

const gradedTime = (grade: SavedGrade) => (grade.manualGradedAt ? Date.parse(grade.manualGradedAt) : 0);
export const isNewer = (grade: SavedGrade, than: SavedGrade) => gradedTime(grade) > gradedTime(than);

/** Thẻ đã lưu xong nhưng danh sách vừa tải về có điểm mới hơn: theo danh sách. */
export const isOutdated = (draft: GradeDraft, item: ManualGradingItem) =>
  !draft.dirty && draft.status !== "saving" && isNewer(item, draft.saved);

/**
 * Nội dung chấm chưa lưu xong, giữ ngoài component theo từng câu: đổi trang, đổi bộ lọc hay thẻ bị gỡ thì lần lưu vẫn chạy nốt và
 * nội dung chưa gửi được vẫn còn khi mở lại (D-96). Mỗi câu chỉ có một request lưu tại một thời điểm.
 */
export class GradeDraftStore {
  private readonly entries = new Map<string, Entry>();
  private readonly cards = new Map<string, number>();
  private readonly listeners = new Set<() => void>();
  private guarded = false;

  readonly subscribe = (listener: () => void) => {
    this.listeners.add(listener);
    return () => {
      this.listeners.delete(listener);
    };
  };

  get(id: string): GradeDraft | undefined {
    return this.live(id)?.view;
  }

  mount(id: string) {
    this.cards.set(id, (this.cards.get(id) ?? 0) + 1);
  }

  /** Gỡ thẻ: gửi nốt; không gửi được thì giữ lại và báo. */
  unmount(id: string) {
    const left = (this.cards.get(id) ?? 1) - 1;
    if (left > 0) {
      this.cards.set(id, left);
      return;
    }
    this.cards.delete(id);
    this.flush(id);
    const entry = this.live(id);
    if (!entry || entry.view.status === "saving") return;
    if (entry.view.dirty) entry.actions.onLeftUnsaved(entry.item);
    else this.remove(id);
  }

  edit(item: ManualGradingItem, actions: GradeActions, change: Partial<GradeText>, delayMs: number) {
    const id = item.attemptQuestionId;
    let entry = this.live(id);
    if (!entry || isOutdated(entry.view, item)) {
      window.clearTimeout(entry?.timer);
      entry = {
        view: { text: textOf(item), saved: savedOf(item), dirty: false, status: "idle" },
        item, actions, session: userSession.version(), touched: false, again: false, uncertain: false,
      };
      this.entries.set(id, entry);
    }
    entry.actions = actions;
    entry.touched = true;
    const { view } = entry;
    const text = { ...view.text, ...change };
    const busy = view.status === "saving" || view.status === "conflict";
    const dirty = busy || entry.uncertain || !sameAs(text, view.saved);
    this.update(entry, { text, dirty, status: busy ? view.status : dirty ? "waiting" : view.savedAt ? "saved" : "idle" });
    window.clearTimeout(entry.timer);
    if (dirty && view.status !== "conflict") entry.timer = window.setTimeout(() => this.flush(id), delayMs);
  }

  /** Lưu ngay nếu có thay đổi hợp lệ. `force`: người dùng bấm thử lại. */
  flush(id: string, force = false) {
    const entry = this.live(id);
    if (!entry) return;
    window.clearTimeout(entry.timer);
    if (entry.view.status === "saving") {
      entry.again = true;
      return;
    }
    if (!entry.view.dirty || entry.view.status === "conflict" || (!entry.touched && !force)) return;
    const score = gradeValue(entry.view.text.score, entry.item.maxScore);
    // Chưa có điểm hoặc điểm sai: không bao giờ tự đặt thành 0
    if (score !== null) void this.save(id, entry, score);
  }

  /** Bỏ nội dung đang gõ, hiện lại điểm trên server. */
  discard(id: string) {
    const entry = this.live(id);
    this.remove(id);
    if (!entry?.uncertain) return;
    // Lần gửi trước mất phản hồi, có thể server đã ghi: hỏi lại điểm thật
    void entry.actions.loadCurrent(entry.item).then((current) => current && entry.actions.onCurrent(entry.item, current)).catch(() => undefined);
  }

  /** Đã xem điểm mới của người khác và chọn giữ điểm của mình. */
  overwrite(id: string) {
    const entry = this.live(id);
    if (!entry?.view.current) return;
    this.update(entry, { saved: entry.view.current, current: undefined, status: "waiting" });
    this.flush(id, true);
  }

  async loadCurrent(id: string) {
    const entry = this.live(id);
    if (!entry) return;
    const current = await entry.actions.loadCurrent(entry.item).catch(() => null);
    if (!current || this.live(id) !== entry || entry.view.status !== "conflict") return;
    this.update(entry, { current });
    entry.actions.onCurrent(entry.item, current);
  }

  private async save(id: string, entry: Entry, score: number) {
    const { saved } = entry.view;
    const comment = commentOf(entry.view.text);
    entry.touched = false;
    entry.again = false;
    this.update(entry, { status: "saving", error: undefined });
    try {
      const result = await entry.actions.send(entry.item, score, comment, saved.manualGradedAt);
      if (this.live(id) !== entry) return;
      entry.uncertain = false;
      const next: SavedGrade = { manualScore: score, manualComment: comment, manualGradedAt: result.manualGradedAt };
      const dirty = !sameAs(entry.view.text, next);
      if (!dirty) window.clearTimeout(entry.timer);
      this.update(entry, { saved: next, result, savedAt: new Date(), dirty, status: dirty ? "waiting" : "saved" });
      entry.actions.onSaved(entry.item, next, result, saved.manualScore === null);
    } catch (e) {
      if (this.live(id) !== entry) return;
      const error = toApiError(e);
      if (error.code === "GRADE_CHANGED") {
        window.clearTimeout(entry.timer);
        this.update(entry, { status: "conflict", dirty: true, current: undefined });
        entry.actions.onConflict(entry.item);
        void this.loadCurrent(id);
        return;
      }
      entry.uncertain ||= error.status === 0 || error.status >= 500;
      this.update(entry, { status: "error", error: describeError(error), dirty: entry.uncertain || !sameAs(entry.view.text, saved) });
      entry.actions.onFailed(entry.item, describeError(error));
    }
    if (entry.again || !this.cards.has(id)) this.flush(id);
    if (!this.cards.has(id) && !entry.view.dirty) this.remove(id);
  }

  private live(id: string) {
    const entry = this.entries.get(id);
    return entry?.session === userSession.version() ? entry : undefined;
  }

  private update(entry: Entry, change: Partial<GradeDraft>) {
    entry.view = { ...entry.view, ...change };
    this.changed();
  }

  private remove(id: string) {
    window.clearTimeout(this.entries.get(id)?.timer);
    this.entries.delete(id);
    this.changed();
  }

  private changed() {
    const unsaved = [...this.entries.keys()].some((id) => this.live(id)?.view.dirty);
    if (unsaved !== this.guarded) {
      this.guarded = unsaved;
      const listen = unsaved ? "addEventListener" : "removeEventListener";
      window[listen]("beforeunload", this.warn);
      document[listen]("visibilitychange", this.flushHidden);
    }
    this.listeners.forEach((listener) => listener());
  }

  /** Đóng tab khi còn nội dung chưa lưu: trình duyệt hỏi lại, đồng thời gửi luôn phần gửi được. */
  private readonly warn = (e: Event) => {
    if (![...this.entries.keys()].some((id) => this.live(id)?.view.dirty)) return;
    e.preventDefault();
    this.flushAll();
  };

  /** Điện thoại đóng tab thường không có beforeunload, chỉ báo tab bị ẩn. */
  private readonly flushHidden = () => {
    if (document.visibilityState === "hidden") this.flushAll();
  };

  private flushAll() {
    [...this.entries.keys()].forEach((id) => this.flush(id));
  }
}
