import type { Dispatch } from "react";
import { studentApi } from "../../services/api";
import { ApiError } from "../../services/apiClient";
import type { SaveAnswerItem } from "../../types/api";
import { isUnfinishedNumber, isUnsaved, pendingItems, type AnswerDraft, type PlayerAction, type PlayerState } from "./playerState";

const DEBOUNCE_MS = 500;
const BACKOFF_MS = [1000, 2000, 4000, 8000, 15_000];
/** Cộng thêm tối đa 20% để cả phòng thi không gửi lại cùng một lúc. */
const JITTER = 0.2;
const TERMINAL_CODES = new Set(["ATTEMPT_EXPIRED", "ATTEMPT_NOT_IN_PROGRESS", "ATTEMPT_NOT_FOUND"]);
/** 4xx nhưng gửi lại có thể được: hết thời gian chờ, xung đột ghi, quá giới hạn request. */
const RETRIABLE_4XX = new Set([408, 409, 429]);

export interface SaverStatus {
  saving: boolean;
  /** Câu bị server từ chối, đang để riêng cho tới khi học viên sửa hoặc nộp bài. */
  rejectedIds: string[];
  /** Server từ chối cả lô mà không chỉ ra câu nào. */
  refused: boolean;
  /** Lần gửi gần nhất lỗi tạm thời, đang chờ gửi lại. */
  failing: boolean;
}

export interface SaverHost {
  getState: () => PlayerState;
  dispatch: Dispatch<PlayerAction>;
  onStatus: (status: SaverStatus) => void;
  /** Server báo lượt thi đã kết thúc; `lost` là số câu chưa kịp lưu. */
  onFinished: (lost: number) => void;
}

export interface FlushOptions {
  /** Mốc dừng, theo Date.now() của máy. */
  until: number;
  /** Nghỉ sau mỗi lần lỗi tạm thời; hết danh sách thì giữ giá trị cuối. */
  delays: readonly number[];
  /** Số lần lỗi tạm thời thì bỏ cuộc (mặc định: thử tới `until`). */
  maxFailures?: number;
  jitter?: boolean;
}

/** saved: không còn gì để gửi. unsaved: còn câu chưa lưu, hoặc đã có lần flush mới thay thế. finished: lượt thi đã kết thúc. */
export type FlushResult = "saved" | "unsaved" | "finished";

/** rejected: biết câu nào sai; refused: không biết. */
type Outcome = "saved" | "transient" | "rejected" | "refused" | "finished";

const sleep = (ms: number) => new Promise<void>((resolve) => window.setTimeout(resolve, ms));

/** Đợi tối đa `ms`; quá hạn thì trả undefined và không đợi nữa (việc đang chạy vẫn chạy tiếp). */
export function within<T>(promise: Promise<T>, ms: number): Promise<T | undefined> {
  return new Promise((resolve, reject) => {
    const timer = window.setTimeout(() => resolve(undefined), Math.max(0, ms));
    promise.then(resolve, reject).finally(() => window.clearTimeout(timer));
  });
}

const withJitter = (ms: number) => ms * (1 + JITTER * Math.random());

/**
 * Lưu câu trả lời lên server (D-18, D-98, docs/06-frontend.md mục 4.4). Không phụ thuộc React.
 * Luôn chỉ có một bộ hẹn giờ và một request lưu; mọi lần gửi đều qua `send`.
 */
export class AnswerSaver {
  private host: SaverHost | null = null;
  private inFlight: Promise<Outcome> | null = null;
  private timer: number | null = null;
  private failures = 0;
  private stopped = false;
  private flushing = false;
  private flushId = 0;
  private sendRestNow = false;
  /** Seq server đã xác nhận: ghi ngay khi có phản hồi, không chờ React vẽ lại (nếu không sẽ gửi trùng lô vừa lưu). */
  private readonly acked: Record<string, number> = {};
  /** Câu bị từ chối → seq lúc bị từ chối; sửa câu thì seq lớn hơn nên được gửi lại. */
  private readonly rejected = new Map<string, number>();
  /** Cả lô bị từ chối: chỉ gửi lại khi có lần sửa với seq lớn hơn. */
  private refusedSeq = 0;
  private lastStatus = "";

  attach(host: SaverHost) {
    this.host = host;
  }

  /** Rời màn làm bài: hủy hẹn giờ, bỏ kết quả của request đang chạy. */
  detach() {
    this.host = null;
    this.flushId++;
    this.flushing = false;
    this.clearTimer();
  }

  /** Lượt thi đã nộp: không gửi nữa. */
  stop() {
    this.stopped = true;
    this.clearTimer();
  }

  get isStopped() {
    return this.stopped;
  }

  /** Gọi mỗi khi state của màn làm bài đổi. */
  changed() {
    this.emit();
    this.schedule();
  }

  /** Có mạng trở lại: gửi ngay, không chờ hết giãn cách. */
  online() {
    this.failures = Math.min(this.failures, 1);
    if (!this.flushing && !this.inFlight && this.canSend()) {
      void this.send();
    }
  }

  /** Số câu server chưa có bản mới nhất; không tính số đang gõ dở vì có gửi lại cũng không được. */
  unsavedCount(): number {
    const state = this.host?.getState();
    return state ? state.questionIds.filter((id) => this.isPending(state.answers[id]!, id) && !isUnfinishedNumber(state, id)).length : 0;
  }

  /** Lưu nốt mọi câu, gồm cả câu đang để riêng. Trong lúc chạy thì tự lưu nền tạm nghỉ. */
  async flush({ until, delays, maxFailures = Infinity, jitter = false }: FlushOptions): Promise<FlushResult> {
    const id = ++this.flushId;
    this.flushing = true;
    this.clearTimer();
    this.rejected.clear();
    this.refusedSeq = 0;
    let failed = 0;
    try {
      while (id === this.flushId) {
        if (this.stopped) return "finished";
        if (!this.inFlight && !this.canSend()) return this.unsavedCount() === 0 ? "saved" : "unsaved";
        if (Date.now() >= until) return "unsaved";
        const outcome = await within(this.send(), until - Date.now());
        if (id !== this.flushId) break;
        if (outcome === undefined || outcome === "refused") return "unsaved";
        if (outcome === "transient") {
          if (++failed >= maxFailures) return "unsaved";
          const delay = delays[Math.min(failed, delays.length) - 1]!;
          await sleep(Math.min(jitter ? withJitter(delay) : delay, Math.max(0, until - Date.now())));
        }
      }
      return "unsaved";
    } finally {
      if (id === this.flushId) {
        this.flushing = false;
        this.emit();
        this.schedule();
      }
    }
  }

  private isPending(draft: AnswerDraft, id: string) {
    return isUnsaved(draft) && draft.clientSeq > (this.acked[id] ?? 0);
  }

  private items(max?: number): SaveAnswerItem[] {
    const state = this.host?.getState();
    if (!state || latestSeq(state) <= this.refusedSeq) {
      return [];
    }
    return pendingItems(state, max, (id, draft) => this.isPending(draft, id) && this.rejected.get(id) !== draft.clientSeq);
  }

  private canSend() {
    return !this.stopped && this.items(1).length > 0;
  }

  private schedule() {
    if (this.flushing || this.inFlight || !this.host) {
      return;
    }
    if (!this.canSend()) {
      this.clearTimer();
      this.sendRestNow = false;
      return;
    }
    if (this.failures > 0 && this.timer !== null) {
      return; // đang giãn cách: sửa thêm không làm gửi sớm hơn hay muộn hơn
    }
    this.clearTimer();
    const delay = this.sendRestNow
      ? 0
      : this.failures === 0
        ? DEBOUNCE_MS
        : withJitter(BACKOFF_MS[Math.min(this.failures, BACKOFF_MS.length) - 1]!);
    this.sendRestNow = false;
    this.timer = window.setTimeout(() => {
      this.timer = null;
      if (this.canSend()) {
        void this.send();
      }
    }, delay);
  }

  private clearTimer() {
    if (this.timer !== null) {
      window.clearTimeout(this.timer);
      this.timer = null;
    }
  }

  private send(): Promise<Outcome> {
    if (this.inFlight) {
      return this.inFlight;
    }
    this.clearTimer();
    this.sendRestNow = false;
    this.inFlight = this.request().finally(() => {
      this.inFlight = null;
      this.emit();
      this.schedule();
    });
    this.emit();
    return this.inFlight;
  }

  private async request(): Promise<Outcome> {
    const state = this.host!.getState();
    const items = this.items();
    const sentSeq = latestSeq(state);
    try {
      const response = await studentApi.saveAnswers(state.attemptId, items);
      for (const answer of response.answers) {
        this.acked[answer.questionId] = Math.max(this.acked[answer.questionId] ?? 0, answer.clientSeq);
      }
      this.failures = 0;
      this.host?.dispatch({ type: "synced", response, receivedAt: Date.now() });
      return "saved";
    } catch (error) {
      return this.failed(error, items, sentSeq);
    }
  }

  private failed(error: unknown, items: SaveAnswerItem[], sentSeq: number): Outcome {
    const status = error instanceof ApiError ? error.status : 0;
    if (error instanceof ApiError && TERMINAL_CODES.has(error.code)) {
      this.stop();
      this.host?.onFinished(this.unsavedCount());
      return "finished";
    }
    const online = status !== 0;
    if (this.host && this.host.getState().online !== online) {
      this.host.dispatch({ type: "online", online });
    }
    if (error instanceof ApiError && status >= 400 && status < 500 && !RETRIABLE_4XX.has(status)) {
      this.failures = 0;
      const wrong = rejectedItems(error, items);
      if (wrong.length === 0) {
        this.refusedSeq = sentSeq;
        return "refused";
      }
      for (const item of wrong) {
        this.rejected.set(item.questionId, item.clientSeq);
      }
      this.sendRestNow = true;
      return "rejected";
    }
    this.failures++;
    return "transient";
  }

  private emit() {
    const state = this.host?.getState();
    if (!this.host || !state) {
      return;
    }
    const status: SaverStatus = {
      saving: this.inFlight !== null,
      rejectedIds: state.questionIds.filter((id) => this.rejected.get(id) === state.answers[id]!.clientSeq),
      refused: this.refusedSeq > 0 && latestSeq(state) <= this.refusedSeq,
      failing: this.failures > 0,
    };
    const key = JSON.stringify(status);
    if (key !== this.lastStatus) {
      this.lastStatus = key;
      this.host.onStatus(status);
    }
  }
}

const latestSeq = (state: PlayerState) => Math.max(0, ...Object.values(state.answers).map((a) => a.clientSeq));

/** Server chỉ ra câu sai qua `errors[].field` dạng `answers[1].selectedOptions`, số là vị trí trong lô vừa gửi. */
function rejectedItems(error: ApiError, items: SaveAnswerItem[]): SaveAnswerItem[] {
  const indexes = new Set(error.errors.map((e) => /answers\[(\d+)\]/i.exec(e.field ?? "")?.[1]).filter((i) => i !== undefined));
  return items.filter((_, index) => indexes.has(String(index)));
}
