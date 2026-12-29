import { useCallback, useEffect, useMemo, useRef, useState, type Dispatch } from "react";
import { studentApi } from "../../services/api";
import { mediaUrlsIn } from "../../components/common/MediaUrls";
import type { AttemptEventType, AttemptQuestion, MediaUrlMap } from "../../types/api";
import { AnswerSaver, type SaverStatus } from "./answerSaver";
import { isUnsaved, pendingItems, remainingMs, saveBackup, type PlayerAction, type PlayerState } from "./playerState";

/** rejected: có câu bị server từ chối; refused: server từ chối cả lô. Hai trạng thái này không tự gửi lại. */
export type SaveStatus = "saved" | "saving" | "unsaved" | "rejected" | "refused";

/** Giữ giá trị mới nhất trong ref, cập nhật sau render (không đọc/ghi ref trong lúc render). */
function useLatest<T>(value: T) {
  const ref = useRef(value);
  useEffect(() => {
    ref.current = value;
  });
  return ref;
}

/**
 * Tự lưu câu trả lời: nối `AnswerSaver` với state của màn làm bài. Mỗi lần state đổi thì ghi bản dự phòng ngay rồi báo cho saver.
 * onFinished được gọi khi server báo lượt thi đã kết thúc, kèm số câu chưa kịp lưu.
 */
export function useAutosave(state: PlayerState, dispatch: Dispatch<PlayerAction>, onFinished: (lost: number) => void) {
  const stateRef = useLatest(state);
  const onFinishedRef = useLatest(onFinished);
  const [saver] = useState(() => new AnswerSaver());
  const [saverStatus, setSaverStatus] = useState<SaverStatus>({ saving: false, rejectedIds: [], refused: false, failing: false });

  useEffect(() => {
    saver.attach({
      getState: () => stateRef.current,
      dispatch,
      onStatus: setSaverStatus,
      onFinished: (lost) => onFinishedRef.current(lost),
    });
    const onOnline = () => {
      dispatch({ type: "online", online: true });
      saver.online();
    };
    const onOffline = () => dispatch({ type: "online", online: false });
    window.addEventListener("online", onOnline);
    window.addEventListener("offline", onOffline);
    return () => {
      saver.detach();
      window.removeEventListener("online", onOnline);
      window.removeEventListener("offline", onOffline);
    };
  }, [saver, dispatch, stateRef, onFinishedRef]);

  useEffect(() => {
    // Lượt thi đã kết thúc thì bản dự phòng vừa bị xóa, không ghi lại
    if (!saver.isStopped) {
      saveBackup(state);
    }
    saver.changed();
  }, [state, saver]);

  // Số gõ dở chưa gửi được vẫn tính là chưa lưu, không báo "đã lưu"
  const allSaved = !Object.values(state.answers).some(isUnsaved);
  // Đang chờ gom thay đổi hoặc đang gửi bình thường là "saving"; chỉ báo "unsaved" khi lần gửi trước lỗi hoặc không có gì gửi được
  const sending = !saverStatus.failing && (saverStatus.saving || pendingItems(state, 1).length > 0);
  const status: SaveStatus = allSaved
    ? "saved"
    : saverStatus.refused
      ? "refused"
      : saverStatus.rejectedIds.length > 0
        ? "rejected"
        : sending
          ? "saving"
          : "unsaved";

  return { status, rejectedIds: saverStatus.rejectedIds, saver };
}

/** Đồng hồ: component gọi hook này render lại mỗi giây (chỉ dùng trong component đồng hồ, không dùng ở cả trang làm bài); tính từ expiredAt + độ lệch với server; gọi onTimeUp đúng một lần. */
export function useCountdown(state: Pick<PlayerState, "expiredAt" | "clockOffsetMs">, onTimeUp: () => void): number {
  const [now, setNow] = useState(() => Date.now());
  const fired = useRef(false);
  const onTimeUpRef = useLatest(onTimeUp);

  useEffect(() => {
    const timer = window.setInterval(() => setNow(Date.now()), 1000);
    return () => window.clearInterval(timer);
  }, []);

  const remaining = remainingMs(state, now);
  useEffect(() => {
    if (remaining <= 0 && !fired.current) {
      fired.current = true;
      onTimeUpRef.current();
    }
  }, [remaining, onTimeUpRef]);

  return remaining;
}

/**
 * Ghi nhận sự kiện rời trang / mất mạng / dán (docs/06-frontend.md mục 4.7). Không chặn thao tác của học viên.
 * Gửi theo lô mỗi 10 giây hoặc khi đủ 20 sự kiện. Phát hiện nhiều tab qua BroadcastChannel.
 */
export function useAttemptEvents(attemptId: string, onMultiTab: () => void) {
  const queue = useRef<{ type: AttemptEventType; clientTime: string; detail?: string }[]>([]);
  const onMultiTabRef = useLatest(onMultiTab);

  useEffect(() => {
    let lastType: AttemptEventType | null = null;
    let lastAt = 0;
    const flush = async () => {
      const batch = queue.current.splice(0, 50);
      if (batch.length > 0) {
        await studentApi.events(attemptId, batch).catch(() => undefined);
      }
    };
    const push = (type: AttemptEventType, detail?: string) => {
      const at = Date.now();
      if (type === lastType && at - lastAt < 1000) {
        return; // gộp sự kiện lặp trong 1 giây
      }
      lastType = type;
      lastAt = at;
      queue.current.push({ type, clientTime: new Date(at).toISOString(), detail });
      if (queue.current.length >= 20) {
        void flush();
      }
    };

    const onVisibility = () => push(document.hidden ? "VISIBILITY_HIDDEN" : "VISIBILITY_VISIBLE");
    const onBlur = () => push("WINDOW_BLUR");
    const onFocus = () => push("WINDOW_FOCUS");
    const onOnline = () => push("ONLINE");
    const onOffline = () => push("OFFLINE");
    const onFullscreen = () => {
      if (!document.fullscreenElement) {
        push("FULLSCREEN_EXIT");
      }
    };
    document.addEventListener("visibilitychange", onVisibility);
    window.addEventListener("blur", onBlur);
    window.addEventListener("focus", onFocus);
    window.addEventListener("online", onOnline);
    window.addEventListener("offline", onOffline);
    document.addEventListener("fullscreenchange", onFullscreen);
    const timer = window.setInterval(() => void flush(), 10_000);

    // Nhiều tab: tab mới hỏi, tab cũ trả lời → cả hai đều cảnh báo
    const channel = typeof BroadcastChannel === "undefined" ? null : new BroadcastChannel(`attempt_${attemptId}`);
    if (channel) {
      channel.onmessage = (event: MessageEvent<string>) => {
        if (event.data === "hello") {
          channel.postMessage("here");
        }
        onMultiTabRef.current();
        push("MULTI_TAB_DETECTED");
      };
      channel.postMessage("hello");
    }

    return () => {
      document.removeEventListener("visibilitychange", onVisibility);
      window.removeEventListener("blur", onBlur);
      window.removeEventListener("focus", onFocus);
      window.removeEventListener("online", onOnline);
      window.removeEventListener("offline", onOffline);
      document.removeEventListener("fullscreenchange", onFullscreen);
      window.clearInterval(timer);
      channel?.close();
      void flush();
    };
  }, [attemptId, onMultiTabRef]);

  const recordPaste = useCallback(() => {
    queue.current.push({ type: "PASTE", clientTime: new Date().toISOString() });
  }, []);

  return { recordPaste };
}

const PRELOAD_AHEAD = 2;

/** Tải trước hình của 2 câu kế tiếp để bấm sang câu là thấy hình ngay (URL ảnh được trình duyệt cache). */
export function usePreloadImages(questions: Pick<AttemptQuestion, "content" | "options">[], currentIndex: number, media: MediaUrlMap | undefined) {
  const questionsRef = useLatest(questions);
  const loaded = useRef(new Map<string, HTMLImageElement>());
  useEffect(() => {
    const next = questionsRef.current.slice(currentIndex + 1, currentIndex + 1 + PRELOAD_AHEAD);
    for (const url of mediaUrlsIn(next.flatMap((q) => [q.content, ...q.options.map((o) => o.content)]), media ?? {})) {
      if (!loaded.current.has(url)) {
        const image = new Image();
        image.src = url;
        loaded.current.set(url, image);
      }
    }
  }, [currentIndex, media, questionsRef]);
}

const QUESTION_TIME_FLUSH_MS = 15_000;

/**
 * Đo ngầm thời gian từng câu hiện trên màn hình (không hiển thị khi làm bài): cộng giờ cho câu đang mở,
 * tạm dừng khi tab bị ẩn. Gửi tổng cộng dồn (giây) mỗi 15 giây, khi đổi câu, khi rời trang và trước khi nộp;
 * server chỉ nhận khi giá trị tăng nên gửi lại không sao. Chỉ để xem lại bài, không ảnh hưởng điểm.
 */
export function useQuestionTimer(attemptId: string, questions: { id: string; timeSpentSeconds?: number | null }[], currentId: string) {
  const totals = useRef<Record<string, number> | null>(null);
  const sent = useRef<Record<string, number>>({});
  const active = useRef<{ id: string; since: number } | null>(null);
  const questionsRef = useLatest(questions);

  const ensureTotals = useCallback(() => {
    if (totals.current === null) {
      totals.current = {};
      for (const q of questionsRef.current) {
        const ms = (q.timeSpentSeconds ?? 0) * 1000;
        totals.current[q.id] = ms;
        sent.current[q.id] = q.timeSpentSeconds ?? 0;
      }
    }
    return totals.current;
  }, [questionsRef]);

  // Dồn đoạn đang chạy vào tổng; giữ câu đang mở tiếp tục đếm từ bây giờ
  const settle = useCallback(() => {
    const t = ensureTotals();
    const a = active.current;
    if (a) {
      const now = Date.now();
      t[a.id] = (t[a.id] ?? 0) + Math.max(0, now - a.since);
      a.since = now;
    }
    return t;
  }, [ensureTotals]);

  const flush = useCallback(async () => {
    const t = settle();
    const items = Object.entries(t)
      .map(([questionId, ms]) => ({ questionId, seconds: Math.floor(ms / 1000) }))
      .filter((i) => i.seconds > (sent.current[i.questionId] ?? 0));
    if (items.length === 0) return;
    try {
      await studentApi.questionTimes(attemptId, items);
      for (const i of items) sent.current[i.questionId] = Math.max(sent.current[i.questionId] ?? 0, i.seconds);
    } catch {
      // Lỗi mạng: lần gửi sau gửi lại tổng mới hơn
    }
  }, [attemptId, settle]);

  // Đổi câu: chốt thời gian câu cũ, bắt đầu đếm câu mới (nếu tab đang hiện)
  useEffect(() => {
    settle();
    active.current = document.hidden ? null : { id: currentId, since: Date.now() };
    return () => {
      settle();
      active.current = null;
      void flush();
    };
  }, [currentId, settle, flush]);

  useEffect(() => {
    const onVisibility = () => {
      settle();
      if (document.hidden) {
        active.current = null;
        void flush();
      } else {
        active.current = { id: currentId, since: Date.now() };
      }
    };
    const onPageHide = () => void flush();
    document.addEventListener("visibilitychange", onVisibility);
    window.addEventListener("pagehide", onPageHide);
    const timer = window.setInterval(() => void flush(), QUESTION_TIME_FLUSH_MS);
    return () => {
      document.removeEventListener("visibilitychange", onVisibility);
      window.removeEventListener("pagehide", onPageHide);
      window.clearInterval(timer);
    };
  }, [currentId, settle, flush]);

  return useMemo(() => ({ flush }), [flush]);
}
